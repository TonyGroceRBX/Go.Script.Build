// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Datamodel;
using GoScriptBuild.Networking.Synchronizers;
using GoScriptBuild.Schemas.Debugger;
using GoScriptBuild.Scripting;
using GoScriptBuild.Shared;
using GoScriptBuild.Utils;
using System;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace GoScriptBuild.Client.Debugger;

public class DebugAgent
{
	public bool ClientStarted { get; private set; } = false;
	private TcpClient _client = null!;
	private NetworkStream _stream = null!;
	private readonly SemaphoreSlim _sendLock = new(1, 1);
	private readonly List<KeyValuePair<string, TaskCompletionSource<MessageNewServerResponse>>> _pendingServerInstance = [];

	private string _address = "";

	public async Task Start(string addresss, int port, string? debugID = null)
	{
		if (ClientStarted) return;

		_address = addresss;
		_client = new TcpClient();

		await _client.ConnectAsync(addresss, port);

		_stream = _client.GetStream();

		_ = ReceiveMessages();
		_ = PlayerListLoop();

		ClientStarted = true;

		// Init messages
		int procId = Globals.IsMobileBuild ? 0 : OS.GetProcessId();

		if (debugID != null)
		{
			GSB.Print("Reporting debug ID: ", debugID);
			await SendMessage(new MessageClientData() { DebugID = debugID, ProcessID = procId });
		}
		else
		{
			GSB.Print("No debug ID attached");
			await SendMessage(new MessageClientData() { ProcessID = procId });
		}

		GSB.PrintV($"-- Connected to debug server --");
	}

	private async Task ReceiveMessages()
	{
		while (true)
		{
			if (!_client.Connected) { ClientStarted = false; break; }
			byte[] header = new byte[4];

			try
			{
				await _stream.ReadExactlyAsync(header);
				byte[] buffer = new byte[BitConverter.ToInt32(header)];
				await _stream.ReadExactlyAsync(buffer);

				IDebugMessage? msg = SerializeUtils.Deserialize<IDebugMessage>(buffer);
				if (msg != null)
				{
					OnMessageRecv(msg);
				}
			}
			catch (Exception e)
			{
				GSB.PrintErrV(e);
				GSB.PrintErrV($"Receive error: {e.Message}");
				break;
			}
		}
	}

	private void OnMessageRecv(IDebugMessage msg)
	{
		if (msg is MessageShutdown)
		{
			if (!Globals.IsMobileBuild)
			{
				Globals.Singleton.Quit();
			}
		}
		else if (Globals.IsMobileBuild)
		{
			if (msg is MessageLaunchWorld)
			{
				Node app = Globals.Singleton.SwitchEntry(Globals.AppEntryEnum.Client);
				if (app is ClientEntry ce)
				{
					ClientEntry.ClientEntryData entryData = new()
					{
						ConnectAddress = _address,
						TestIsServer = false,
						TestUserID = 1144
					};
					ce.Entry(entryData);
				}
			}
		}
		else if (msg is MessageNewServerResponse ns)
		{
			foreach (var pair in _pendingServerInstance.ToArray())
			{
				if (pair.Key == ns.WorldPath)
				{
					pair.Value.SetResult(ns);
					_pendingServerInstance.Remove(pair);
				}
			}
		}
		else if (msg is MessageObjPropChange pc)
		{
			if (World.Current == null) return;
			if (!World.Current.Network.IsServer) return;
			NetworkedObject? obj = World.Current.GetObjectFromID(pc.ObjectID);
			if (obj != null)
			{
				PropSyncProp? prop = PropSyncRegistry.GetProp(obj.GetType(), pc.PropertyName);
				if (prop != null)
				{
					object? val = prop.Deserialize(pc.PropertyValue);

					// Call in main thread
					GSB.CallOnMainThread(() =>
					{
						prop.SetValue(obj, val);
					});
				}
			}
		}
		else if (msg is MessageAdminCommand cmd)
		{
			GSB.CallOnMainThread(() =>
			{
				if (World.Current == null || !World.Current.Network.IsServer) return;
				if (cmd.Command == "ban")
				{
					World.Current.Players.AdminBan(cmd.Username, cmd.Reason, cmd.DurationMinutes);
				}
				else if (cmd.Command == "unban")
				{
					World.Current.Players.AdminUnban(cmd.Username);
				}
				else
				{
					World.Current.Players.AdminKick(cmd.Username);
				}
			});
		}
	}

	private async Task PlayerListLoop()
	{
		while (ClientStarted)
		{
			try
			{
				await SendPlayerList();
			}
			catch (Exception e)
			{
				GSB.PrintErrV(e.Message);
			}
			await Task.Delay(2000);
		}
	}

	public async Task SendPlayerList()
	{
		if (!ClientStarted) return;
		if (World.Current == null) return;

		List<PlayerInfo> infos = [];
		foreach (Player plr in World.Current.Players.GetPlayers())
		{
			infos.Add(new PlayerInfo
			{
				Name = plr.Name,
				UserID = plr.UserID,
				PeerID = (int)plr.PeerID,
				Ping = plr.NetworkPing,
				IsAdmin = plr.IsAdmin || plr.IsCreator,
				IsHost = plr.PeerID == 1
			});
		}

		await SendMessage(new MessagePlayerList() { Players = infos });

		List<BanInfo> bans = [];
		foreach ((int userID, string username, string reason, long expiry) in World.Current.Players.GetBans())
		{
			bans.Add(new BanInfo { UserID = userID, Name = username, Reason = reason, Expiry = expiry });
		}
		await SendMessage(new MessageBanList() { Bans = bans });
	}

	public async Task SendMessage(IDebugMessage msg)
	{
		if (!ClientStarted) return;
		byte[] payload = SerializeUtils.Serialize(msg);
		byte[] data = [.. BitConverter.GetBytes(payload.Length), .. payload];
		try
		{
			await _sendLock.WaitAsync();
			try
			{
				await _stream.WriteAsync(data);
			}
			finally
			{
				_sendLock.Release();
			}
		}
		catch (Exception ex)
		{
			GSB.PrintErrV(ex.Message);
		}
	}

	public async Task SendServerReady()
	{
		await SendMessage(new MessageServerReady());
	}

	public async Task SendLogDispatch(LogDispatcher.LogData data)
	{
		await SendMessage(new MessageLogDispatch()
		{
			LogType = data.LogType,
			LogFrom = data.LogFrom,
			Content = data.Content
		});
	}

	public async Task<MessageNewServerResponse> CreateServerInstance(string toPath)
	{
		TaskCompletionSource<MessageNewServerResponse> restsk = new();
		_pendingServerInstance.Add(new(toPath, restsk));
		await SendMessage(new MessageNewServerRequest() { WorldPath = toPath });
		return await restsk.Task;
	}
}
