// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Datamodel.Creator;
using GoScriptBuild.Schemas.Debugger;
using GoScriptBuild.Shared;
using GoScriptBuild.Utils;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace GoScriptBuild.Creator.Debugger;

public class DebugServer
{
	private static readonly TimeSpan WorldServerAllocTimeout = TimeSpan.FromSeconds(30);
	public int Port { get; private set; } = 24111;
	public bool ServerStarted { get; private set; } = false;
	private TcpListener _server = null!;

	private readonly List<TcpClient> _tcpClients = [];
	private readonly Dictionary<TcpClient, ClientData> _clientToData = [];
	private readonly Dictionary<string, TcpClient> _idToClient = [];

	private readonly Dictionary<string, TaskCompletionSource> _pendingServerInstance = [];

	private readonly Dictionary<string, List<PlayerInfo>> _playerLists = [];

	public event Action<string, IReadOnlyList<PlayerInfo>>? PlayerListReceived;
	public event Action<string, IReadOnlyList<BanInfo>>? BanListReceived;

	public void Start()
	{
		if (ServerStarted) return;
		IPAddress localAddr = IPAddress.Parse("127.0.0.1");
		_server = new TcpListener(localAddr, Port);
		_server.Start();
		_ = Task.Run(ServerMainLoop);
		ServerStarted = true;

		GSB.Print($"-- Debug server started at {localAddr}:{Port} --");
	}

	private async Task ServerMainLoop()
	{
		while (ServerStarted)
		{
			TcpClient client = await _server.AcceptTcpClientAsync();
			GSB.Print("Debug client connected");
			_ = HandleClient(client);
		}
	}

	private async Task HandleClient(TcpClient client)
	{
		_tcpClients.Add(client);
		try
		{
			NetworkStream stream = client.GetStream();
			byte[] header = new byte[4];

			while (ServerStarted)
			{
				await stream.ReadExactlyAsync(header);
				byte[] buffer = new byte[BitConverter.ToInt32(header)];
				await stream.ReadExactlyAsync(buffer);
				if (Globals.IsExiting) break;

				IDebugMessage? msg = SerializeUtils.Deserialize<IDebugMessage>(buffer);
				if (msg != null)
				{
					try
					{
						await OnMessageRecv(client, msg);
					}
					catch (Exception ex)
					{
						GSB.PrintErr(ex);
					}
				}
			}
		}
		finally
		{
			client.Close();
			GSB.Print("Debug client disconnected");
			if (_clientToData.Remove(client, out var data))
			{
				// Cleanup local test process
				CreatorService.Singleton.LocalTestProcesses.Remove(data.ProcessID);
				_playerLists.Remove(data.DebugID);
			}
			_tcpClients.Remove(client);
			foreach ((string id, TcpClient c) in _idToClient)
			{
				if (c == client)
				{
					_idToClient.Remove(id);
					break;
				}
			}
		}
	}

	private async Task OnMessageRecv(TcpClient from, IDebugMessage msg)
	{
		if (msg is MessageClientData data)
		{
			_clientToData.Add(from, new()
			{
				DebugID = data.DebugID,
				ProcessID = data.ProcessID,
			});
			if (!string.IsNullOrWhiteSpace(data.DebugID))
			{
				_idToClient[data.DebugID] = from;
			}

			if (data.ProcessID != 0)
			{
				CreatorService.Singleton.LocalTestProcesses.Add(data.ProcessID);
			}
		}
		else if (msg is MessageLogDispatch log)
		{
			GSB.DispatchLog(new() { Content = log.Content, LogFrom = log.LogFrom, LogType = log.LogType });
		}
		else if (msg is MessageNewServerRequest req)
		{
			if (_clientToData.TryGetValue(from, out ClientData cdata))
			{
				CreatorSession session = CreatorService.LocalTestIDToSession[cdata.DebugID];
				GSB.Print("Server start request: ", req.WorldPath);
				string worldPath = req.WorldPath;
				string originPlacePath = worldPath;

				// Fix .gsb extension
				if (!worldPath.EndsWith(".gsb")) worldPath += ".gsb";

				// call on main thread
				GSB.CallOnMainThread(async () =>
				{
					try
					{
						int port = GD.RandRange(20000, 30000);

						TaskCompletionSource tcs = new();

						_pendingServerInstance.Add(cdata.DebugID, tcs);

						await CreatorService.Singleton.StartLocalTestOnEntry(session.ProjectFolderPath, worldPath, cdata.DebugID, port, true);

						GSB.Print($"Awaiting server start.. ({worldPath})");
						await tcs.Task.WaitAsync(WorldServerAllocTimeout);
						GSB.Print("New server started!");

						SendMessage(from, new MessageNewServerResponse() { WorldPath = originPlacePath, Address = "127.0.0.1", Port = port, DebugID = cdata.DebugID });
					}
					catch (Exception ex)
					{
						OS.Alert(ex.Message);
					}
				});
			}
			else
			{
				GSB.PrintErr("World join failure: no client data");
			}
		}
		else if (msg is MessageServerReady serverReady)
		{
			if (_clientToData.TryGetValue(from, out ClientData cdata))
			{
				if (_pendingServerInstance.TryGetValue(cdata.DebugID, out TaskCompletionSource? tcs))
				{
					GSB.Print("Server start resolved");
					tcs.SetResult();
				}
			}
		}
		else if (msg is MessagePlayerList playerList)
		{
			if (_clientToData.TryGetValue(from, out ClientData cdata) && !string.IsNullOrWhiteSpace(cdata.DebugID))
			{
				_playerLists[cdata.DebugID] = playerList.Players;
				PlayerListReceived?.Invoke(cdata.DebugID, playerList.Players);
			}
		}
		else if (msg is MessageBanList banList)
		{
			if (_clientToData.TryGetValue(from, out ClientData cdata) && !string.IsNullOrWhiteSpace(cdata.DebugID))
			{
				BanListReceived?.Invoke(cdata.DebugID, banList.Bans);
			}
		}
	}

	public void SendAdminCommand(string debugID, string command, string username, string reason, long durationMinutes = 0)
	{
		if (string.IsNullOrWhiteSpace(debugID)) return;
		if (_idToClient.TryGetValue(debugID, out TcpClient? client) && client.Connected)
		{
			SendMessage(client, new MessageAdminCommand()
			{
				Command = command,
				Username = username,
				Reason = reason,
				DurationMinutes = durationMinutes
			});
		}
	}

	public async void BroadcastMessage(IDebugMessage msg)
	{
		byte[] payload = SerializeUtils.Serialize(msg);
		byte[] data = [.. BitConverter.GetBytes(payload.Length), .. payload];
		foreach (TcpClient client in _tcpClients)
		{
			NetworkStream stream = client.GetStream();
			await stream.WriteAsync(data);
		}
	}

	private static async void SendMessage(TcpClient client, IDebugMessage msg)
	{
		byte[] payload = SerializeUtils.Serialize(msg);
		byte[] data = [.. BitConverter.GetBytes(payload.Length), .. payload];
		NetworkStream stream = client.GetStream();
		await stream.WriteAsync(data);
	}

	public void SendTerminateProgram()
	{
		BroadcastMessage(new MessageShutdown());
	}

	private struct ClientData
	{
		public string DebugID;
		public int ProcessID;
	}
}
