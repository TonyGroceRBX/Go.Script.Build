// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using MemoryPack;
using GoScriptBuild.Attributes;
using GoScriptBuild.Client;
using GoScriptBuild.Client.Networking;
using GoScriptBuild.Client.WebAPI;
using GoScriptBuild.Client.WebAPI.Interfaces;
using GoScriptBuild.Datamodel.Data;
using GoScriptBuild.Networking;
using GoScriptBuild.Networking.Interfaces;
using GoScriptBuild.Networking.RateLimiters;
using GoScriptBuild.Networking.Synchronizers;
using GoScriptBuild.Schemas.API;
using GoScriptBuild.Shared;
using GoScriptBuild.Utils;
using GoScriptBuild.Utils.DTOs;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;


namespace GoScriptBuild.Datamodel.Services;

[ExplorerExclude, SaveIgnore, Internal]
public sealed partial class NetworkService : Instance
{
	private const int PingIntervalMs = 250; // Ping interval
	private const int AuthWaitTimeoutSec = 30; // Time wait before user disconnects due to auth timeout
	private const int HeartbeatIntervalSec = 30; // Server heartbeat interval (30 s keeps website requests low; the site treats 90 s of silence as offline)
	private const int HeartbeatBeforeCheckPlayers = 2; // Server wait before checking players (about 60 s)
	private const float ConnectTimeoutSec = 90; // Timeout kick if player stops loading
	private const float MaxConnectTimeSec = 600;
	private const float LoadProgressIntervalSec = 5;
	private const int NetObjDispatchTimeoutMs = 10000; // Time wait before NetObj dispatch is dropped

	/// <summary>The port this server/client is using (set by CreateServer/CreateClient).</summary>
	public int CurrentPort { get; private set; } = 24221;

	/// <summary>For a client, the address of the server it connected to; null when hosting.</summary>
	public string? ConnectedAddress { get; private set; }

	// TODO: Narrow this down
	private const int MaxBroadcastPacketPerSec = 100;

	public const string TerminationMessage = "Your GoScriptBuild account has been terminated, please visit the website for more info.";
	public const string AuthFailureMessage = "Authentication failure, Please try again.";
	public const string IntegrityFailureMessage = "Integrity failure, please update your client.";
	public const string NetworkModeMismatchMessage = "Network mode mismatch.";
	public const string MultipleDeviceMessage = "Another device is already playing using this account, please leave the game first then try again.";
	public const string OtherDeviceMessage = "This account joined the game from another device.";
	public const string ConnectTimeoutMessage = "Connection timeout";
	public const string ServerFullMessage = "The server is full, please try again later.";
	public const string BannedMessage = "You have been banned from this server.";
	private const int MaxServerPhysicsSteps = 4;

	private static readonly Dictionary<NetworkInstance.NetInstanceErrorEnum, string> _netInstanceErrorMessages = new()
	{
		{ NetworkInstance.NetInstanceErrorEnum.DataChannelConnectFailure, "Couldn't connect to the data channel, please try rejoining" },
		{ NetworkInstance.NetInstanceErrorEnum.NoAnswer, "The server did not answer. It may be offline, or run an older version of GoScriptBuild than you." },
		{ NetworkInstance.NetInstanceErrorEnum.OtherServer, "This is not the server you joined before at this address. Someone may be pretending to be it, so nothing was sent. If you know the server was moved or set up again, you can trust it." },
		{ NetworkInstance.NetInstanceErrorEnum.OtherVersion, "You and this server have different versions of GoScriptBuild. Update your game, or ask the server's owner to update." },
		{ NetworkInstance.NetInstanceErrorEnum.TooManyMessages, "Your game sent too much to the server, so the connection was closed." },
		{ NetworkInstance.NetInstanceErrorEnum.TooManyWaiting, "Too many players from your address are joining at once. Please try again in a moment." }
	};

	public event Action? ServerStarted;
	public event Action? ClientWorldReady;
	public event Action? ClientReady;
	public event Action? ClientConnectedToServer;
	public event Action<string, DisconnectionCodeEnum>? ClientDisconnected;
	public event Action<int>? PeerPreInit;

	public NetworkTransformSync TransformSync { get; private set; } = new();
	public NetworkPropSync PropSync { get; private set; } = new();
	public NetworkReplicateSync ReplicateSync { get; private set; } = new();
	public NetworkScriptSync ScriptSync { get; private set; } = new();

	public NetworkInstance? NetInstance = null;
	public string ServerAccountEndpoint = string.Empty;
	public string ServerAccountSecret = string.Empty;
	public bool LocalAccountMode = false;
	public string ServerDataDir = string.Empty;
	public int MaxPlayers = 32;
	public string ServerName = "LAN Server";
	public string ServerGenre = "Survival";
	public string BanFilePath = string.Empty;

	private LocalAccountService? _localAccounts;
	private LocalFriendService? _localFriends;
	// LAUNCHER-ADD: per-IP connection tracking for LAN sessions (testing).
	private readonly Dictionary<int, string> _peerIps = [];
	public bool IsServer = false;
	public bool IsDisconnected = false;
	public bool IsShuttingDown = false;
	public bool ClientConnected = false;
	private bool _clientReady;
	private readonly Dictionary<int, (int Count, double Time)> _loadProgress = [];


	// Rate limiters
	private readonly Dictionary<int, RateLimiters> _peerRateLimiters = [];
	private readonly Lock _rateLimiterLock = new();
	private readonly GoScriptBuild.Net.LoginGate _loginGate = new();

	private Players _players = null!;
	private sealed class LocalAssetDownload
	{
		public int ChunkCount;
		public byte[][] Chunks = [];
		public int ReceivedCount;
		public int TotalBytes;
		public readonly TaskCompletionSource<byte[]?> Completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
	}
	private readonly ConcurrentDictionary<string, LocalAssetDownload> _localAssetDownloads = [];
	private readonly GoScriptBuild.Projects.LocalAssetSending _localAssetSending = new(); // GSB: paced, once per file
	private LanServerDiscoveryHost? _lanDiscoveryHost;
	private CancellationTokenSource? _directoryCancellation;

	// List of active peer ids
	public List<int> ActivePeerIDs = [];

	public int LocalPeerID = 0;
	public bool IsReplicationDone = false;
	public bool IsPlaceReplicationDone = false;
	public bool IsTransformReplicateDone = false;
	public bool IsClientScriptReplicateDone = false;
	// Is production
	public bool IsProd = false;
	// Only a server the platform started for one join stops once it is empty. A listed
	// server is started by its owner and waits for players, so this stays false for it.
	public bool StopWhenEmpty = false;
	// Started by the website's hosting (GSB_SERVER_ID): it sends its own heartbeat, and players join with website tickets.
	internal bool IsHostedServer;
	internal readonly GoScriptBuild.Net.WorldSending WorldSending = new(); // GSB: sends the world to joining players in parts
	public NetworkModeEnum NetworkMode { get; set; } = NetworkModeEnum.Client;

	/// <summary>Place/world ID this server is hosting (set when server starts via SendServerListen). Null for LAN-only servers.</summary>
	public int? PlaceId { get; private set; }
	internal string? JoinTicket;
	internal string? ServerCertificate; // GSB: what the website says this world's server must show
	private bool _websiteJoin; // GSB: joined with a website ticket, see Net.SecureLink
	private long _siteStartedAt;
	private int _sitePlayersPeak;

	private ulong placeReplicationStartTime = 0;
	private readonly Dictionary<string, List<NetReplicateData>> _pendingReplications = [];
	private Godot.Timer _heartbeatTimer = null!;
	private ulong _heartbeatCount = 0;
	public ClientEntry Entry = null!;

	/// <summary>
	/// Integrity check layer for this network
	/// </summary>
	internal static IIntegrityCheck? IntegrityCheckLayer { get; set; }

	public void Attach(World game)
	{
		game.Network = this;
		Root = game;
		TransformSync.Name = "TransformSync";
		PropSync.Name = "PropSync";
		ReplicateSync.Name = "ReplicateSync";
		ScriptSync.Name = "ScriptSync";

		TransformSync.NetworkParent = this;
		PropSync.NetworkParent = this;
		ReplicateSync.NetworkParent = this;
		ScriptSync.NetworkParent = this;

		TransformSync.NetService = this;
		PropSync.NetService = this;
		ReplicateSync.NetService = this;
		ScriptSync.NetService = this;

		TransformSync.Root = game;
		PropSync.Root = game;
		ReplicateSync.Root = game;
		ScriptSync.Root = game;

		Globals.BeforeQuit += BeforeQuitHandler;
	}

	public override void PreDelete()
	{
		IsShuttingDown = true;
		Globals.BeforeQuit -= BeforeQuitHandler;

		if (NetInstance != null)
		{
			NetInstance.PeerConnected -= OnPeerConnected;
			NetInstance.PeerDisconnected -= OnPeerDisconnected;
			NetInstance.ClientConnected -= ConnectedToServer;
			NetInstance.ClientError -= ConnectionFailed;
			NetInstance.ClientDisconnected -= ServerDisconnected;
			NetInstance.MessageReceived -= OnMessageRecv;
			NetInstance.Shutdown();
			NetInstance = null;
		}
		_lanDiscoveryHost?.Dispose();
		_lanDiscoveryHost = null;
		Client.Social.ClientFriendService.Clear();
		_directoryCancellation?.Cancel();
		_directoryCancellation?.Dispose();
		_directoryCancellation = null;

		if (_heartbeatTimer != null && GodotObject.IsInstanceValid(_heartbeatTimer))
		{
			_heartbeatTimer.Timeout -= ServerSendHeartbeat;
			_heartbeatTimer.Stop();
			_heartbeatTimer.QueueFree();
		}

		if (_players != null)
		{
			_players.PlayerAdded.Disconnect(OnPlayerAdded);
			_players.PlayerRemoved.Disconnect(OnPlayerRemoved);
		}

		ActivePeerIDs.Clear();
		foreach (LocalAssetDownload download in _localAssetDownloads.Values)
		{
			download.Completion.TrySetCanceled();
		}
		_localAssetDownloads.Clear();
		_localAssetSending.Clear();
		_pendingReplications.Clear();
		lock (_rateLimiterLock)
		{
			_peerRateLimiters.Clear();
		}

		// Null all events
		ServerStarted = null;
		ClientWorldReady = null;
		ClientReady = null;
		ClientConnectedToServer = null;
		ClientDisconnected = null;
		PeerPreInit = null;

		Root.Network = null!;

		base.PreDelete();
	}

	private void BeforeQuitHandler()
	{
		if (ClientConnected)
		{
			DisconnectSelf();
		}
	}

	private void InitNodes()
	{
		_players = Root.FindChild<Players>("Players")!;
	}

	private void SetupNetwork()
	{
		Root.ListenToNetworkService();
	}

	private void SetupPeer()
	{
		NetInstance?.MessageReceived += OnMessageRecv;
	}

	private static void ValidateAuthority(RpcDispatchEntry entry, NetworkedObject netObj, int originFromPeer, TransferMode tfm, InternalNetMsg.InternalNetMsgPayload netMsg)
	{
		// Check if packet flag matches
		if (entry.TransferMode == TransferMode.Reliable && tfm != TransferMode.Reliable) throw new NetworkException($"Flag mismatch (expected {entry.TransferMode} but got {tfm}) ({entry.Name})");

		if (entry.AuthorMode == AuthorityMode.Server)
		{
			// Check if is server
			if (originFromPeer != 1) throw new NetworkException($"Invalid authority, author mode is Server but is from peer {originFromPeer} ({entry.Name})");
		}
		else if (entry.AuthorMode == AuthorityMode.Authority)
		{
			// Check if is authority
			if (originFromPeer != 1 && originFromPeer != netObj.NetworkAuthority) throw new NetworkException($"Invalid authority, author is {netObj.NetworkAuthority} but is from peer {originFromPeer} ({entry.Name})");
		}
		else if (entry.AuthorMode == AuthorityMode.Any)
		{
			// Check if is authority
			if (originFromPeer != 1 && netMsg.BroadcastAll && entry.AllowToServerOnly) throw new NetworkException($"Broadcast to server only rule violation, from peer {originFromPeer} ({entry.Name})");
		}
	}

	private void OnMessageRecv(int fromPeer, byte[] data, TransferMode tfm)
	{
		if (NetInstance == null) return;
		try
		{
			InternalNetMsg.InternalNetMsgPayload netMsg = SerializeUtils.Deserialize<InternalNetMsg.InternalNetMsgPayload>(data)
				?? throw new NetworkException("Message is invalid");

			NetworkedObject? netObj = null;
			if (netMsg.Target.StartsWith("i:"))
			{
				string networkId = netMsg.Target[2..];
				netObj = Root.GetNetObjectFromID(networkId);
				if (!IsLoggedIn(fromPeer) && netObj != this) return; // nothing else exists for them yet, so don't wait for it either
				if (netObj == null || !netObj.IsPropReady)
				{
					DispatchWhenReady(fromPeer, netMsg, tfm, networkId);
					return;
				}
			}
			else
			{
				netObj = Root.GetNetObj(netMsg.Target);
			}

			if (netObj == null) return;
			DispatchMessage(fromPeer, netMsg, tfm, netObj);
		}
		catch (Exception ex)
		{
			if (OS.IsDebugBuild())
			{
				GSB.PrintErr("Invalid Packet: ", ex);
			}
		}
	}

	/// <summary>On the server: does this connection have a player yet? The server itself always counts.</summary>
	private bool IsLoggedIn(int peerID) => !IsServer || peerID == 1 || _players.GetPlayerFromPeerID(peerID) != null;

	private async void DispatchWhenReady(int fromPeer, InternalNetMsg.InternalNetMsgPayload netMsg, TransferMode tfm, string networkId)
	{
		try
		{
			if (ReplicateSync.IsRemoved(networkId)) return;
			NetworkedObject? netObj = await Root.WaitForNetObjectAsync(networkId, NetObjDispatchTimeoutMs);
			if (netObj != null)
			{
				DispatchMessage(fromPeer, netMsg, tfm, netObj);
			}
			else if (!ReplicateSync.IsRemoved(networkId))
			{
				GD.PushWarning($"Deferred packet dropped, NetworkedObject with ID {networkId} did not exist or was not ready within {NetObjDispatchTimeoutMs}ms of dispatch");
			}
		}
		catch (Exception ex)
		{
			if (OS.IsDebugBuild())
			{
				GSB.PrintErr("Invalid deferred packet: ", ex, "\nOrigin stack trace: ", netMsg.StackTrace);
			}
		}
	}

	private void DispatchMessage(int fromPeer, InternalNetMsg.InternalNetMsgPayload netMsg, TransferMode tfm, NetworkedObject netObj)
	{
		try
		{
			int originFromPeer = (fromPeer == 1 && netMsg.OriginSender != 0) ? netMsg.OriginSender : fromPeer;

			RpcDispatchEntry dispatch = RpcDispatchRegistry.GetEntry(netObj.GetType(), netMsg.TargetMethod);
			ValidateAuthority(dispatch, netObj, originFromPeer, tfm, netMsg);
			if (IsServer && fromPeer != 1 && !(netObj == this ? _loginGate.Allow(fromPeer, IsLoggedIn(fromPeer), dispatch.Name) : IsLoggedIn(fromPeer))) return;

			if (netMsg.BroadcastAll && IsServer)
			{
				bool canSend;

				if (originFromPeer != 1)
				{
					lock (_rateLimiterLock)
					{
						if (!_peerRateLimiters.TryGetValue(originFromPeer, out var rateLimiter)) return;
						if (tfm == TransferMode.Reliable)
						{
							canSend = rateLimiter.Reliable.TryAccept();
						}
						else
						{
							canSend = rateLimiter.Unreliable.TryAccept();
						}
					}
				}
				else
				{
					// Don't apply rate limit if server
					canSend = true;
				}

				netMsg.OriginSender = originFromPeer;

				if (canSend)
				{
					if (Globals.UseLogRPC) GSB.Print($"Broadcast {dispatch.Name} from {originFromPeer} to all");
					NetInstance!.BroadcastMessageExcept(SerializeUtils.Serialize(netMsg), dispatch.TransferMode, dispatch.TransferChannel, originFromPeer);
				}
				else
				{
					if (Globals.UseLogRPC) GSB.Print($"Blocked {dispatch.Name} from {originFromPeer}");
					return;
				}
			}

			if (originFromPeer == LocalPeerID) return;

			netObj.RemoteSenderId = originFromPeer;
			try
			{
				dispatch.InvokeWire(netObj, netMsg.ByteArrays);
			}
			catch (Exception ex)
			{
				if (OS.IsDebugBuild())
				{
					GSB.PrintErr(dispatch.Name, " invoke failure: ", ex);
				}
			}
			finally
			{
				netObj.RemoteSenderId = 0;
			}
		}
		catch (Exception ex)
		{
			if (OS.IsDebugBuild())
			{
				GSB.PrintErr("Invalid Packet: ", ex, "\nOrigin stack trace: ", netMsg.StackTrace);
			}
		}
	}

	public void CreateServer(int port = 24221)
	{
		var world = Root ?? throw new InvalidOperationException("Attach a world before starting the server.");
		CurrentPort = port;
		Engine.MaxPhysicsStepsPerFrame = MaxServerPhysicsSteps;
		SetupNetwork();
		RuntimeHelpers.RunClassConstructor(typeof(PropSyncRegistry).TypeHandle);
		InitNodes();
		Root.ListenToNetworkService();

		if (Root != null && Root.WorldID > 0) PlaceId = Root.WorldID;
		_siteStartedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
		_sitePlayersPeak = 0;

		if (Globals.IsInGDEditor)
		{
			GD.PushWarning("Server");
		}

		NetInstance = new();

		NetInstance.PeerConnected += OnPeerConnected;
		NetInstance.PeerDisconnected += OnPeerDisconnected;

		NetInstance.CreateServer(port);
		if (LocalAccountMode)
		{
			_localFriends ??= new LocalFriendService(ServerDataDir);
		}
		if (world.Entry?.IsLanSession == true)
		{
			string serverName = ServerName;
#if CREATOR
			if (string.IsNullOrWhiteSpace(serverName)) serverName = world.WorldFilePath?.GetFile().GetBaseName() ?? "LAN Server";
#endif
			if (string.IsNullOrWhiteSpace(serverName)) serverName = "LAN Server";
			try
			{
				_lanDiscoveryHost = new(serverName, port, () => (_players.PlayersCount, MaxPlayers, ServerGenre)) { PlaceId = IsProd ? PlaceId ?? 0 : 0 };
			}
			catch (SocketException ex)
			{
				GSB.PrintErr("LAN server discovery could not bind UDP ", LanServerDiscoveryHost.DiscoveryPort, ": ", ex.Message);
			}
		}
		if (LanServerDiscoveryHost.PublicDirectoryEndpoint != null)
		{
			_directoryCancellation = new();
			_ = PublishDirectoryHeartbeatAsync(port, _directoryCancellation.Token);
		}

		SetupPeer();

		LocalPeerID = 1;
		ActivePeerIDs.Add(1);
		IsServer = true;

		if (Globals.IsInGDEditor)
		{
			DisplayServer.WindowSetTitle("GoScriptBuild - Server");
		}

		if (IsProd && !IsHostedServer)
		{
			_heartbeatTimer = new() { OneShot = true };
			Globals.Singleton.AddChild(_heartbeatTimer);
			_heartbeatTimer.Timeout += ServerSendHeartbeat;
			ServerSendHeartbeat();
		}
		world.Players.PlayerAdded.Connect(OnPlayerAdded);
		world.Players.PlayerRemoved.Connect(OnPlayerRemoved);

		OnServerStarted();
		OnSessionStarted();
	}

	public async void CreateClient(string address, int port = 24221)
	{
		CurrentPort = port;
		ConnectedAddress = address;
		SetupNetwork();

		NetInstance = new();

		NetInstance.ClientConnected += ConnectedToServer;
		NetInstance.ClientError += ConnectionFailed;
		NetInstance.ClientDisconnected += ServerDisconnected;

		_websiteJoin = JoinTicket != null || IsProd;
		try
		{
			await NetInstance.CreateClient(address, port, !_websiteJoin, ServerCertificate);
		}
		catch (NetworkException ex)
		{
			DisconnectSelf(ex.Message, DisconnectionCodeEnum.NetInstanceFailure);
			return;
		}

		SetupPeer();
		OnSessionStarted();
	}

		/// <summary>
		/// A listed server (started by its owner with -place-id) must keep waiting for players:
		/// before this rule it quit about a minute after start when nobody had joined yet.
		/// </summary>
		public static bool ShouldStopWhenEmpty(bool stopWhenEmpty, ulong heartbeats, int players) =>
			stopWhenEmpty && heartbeats > HeartbeatBeforeCheckPlayers && players <= 0;

		private async void ServerSendHeartbeat()
		{
			if (IsShuttingDown) return;
			_heartbeatCount++;

			try
			{
				APIHeartbeatResponse res = await GoScriptBuildServerAPI.SendHeartbeat(Root.Players.GetPlayerIDArray());
				if (IsShuttingDown || IsDeleted) return;

				foreach (int r in res.Remove ?? [])
				{
					Player? player = Root.Players.GetPlayerByID(r);
					if (player != null)
					{
						DisconnectPeer(player.PeerID, TerminationMessage, DisconnectionCodeEnum.UserTerminated);
					}
				}

				// Also heartbeat to the website places endpoint so the place shows as live/offline
				if (PlaceId.HasValue && PlaceId.Value > 0)
				{
					try
					{
						var playerIds = Root.Players.GetPlayerIDArray();
						_sitePlayersPeak = Math.Max(_sitePlayersPeak, playerIds.Length);
						await GoScriptBuildAPI.SendPlaceHeartbeat(PlaceId.Value, new APIPlaceHeartbeatRequest
						{
							ActivePlayers = playerIds.Length,
							MaxPlayers = MaxPlayers,
							ServerName = ServerName,
							MapName = ServerName,
							GameMode = ServerGenre,
							ServerVersion = Globals.AppVersion,
							PlayersPeak = _sitePlayersPeak,
							StartedAt = _siteStartedAt,
							ServerCertificate = GoScriptBuild.Net.SecureLink.OwnCertificate is { Length: > 0 } own ? own : null, // GSB: so players reach this server and no other
							ServerPort = CurrentPort, // GSB: the listing follows the port this server really uses
						});
					}
					catch (Exception placeHbEx)
					{
						GSB.PrintErr("Place heartbeat failure: ", placeHbEx);
					}
				}
			}
			catch (Exception ex)
			{
				GSB.PrintErr("Server heartbeat failure: ", ex);
			}
			finally
			{
				if (!IsShuttingDown && GodotObject.IsInstanceValid(_heartbeatTimer))
				{
					_heartbeatTimer.Start(HeartbeatIntervalSec);
				}
			}

			// Check for players in the server
			if (ShouldStopWhenEmpty(StopWhenEmpty, _heartbeatCount, Root.Players.AbsolutePlayersCount))
			{
				GSB.Print("No players, shutting down");
				ShutdownServer();
			}
		}

	private void OnPlayerAdded(Player player)
	{
		if (IsProd)
		{
			Dictionary<string, string> data = new()
			{
				{ "userID", player.UserID.ToString() }
			};
			_ = GoScriptBuildServerAPI.LogServerEvent(ServerEventType.ClientConnected, data);
		}
		OnPlayerChanged();
	}

	private void OnPlayerRemoved(Player player)
	{
		if (IsProd)
		{
			Dictionary<string, string> data = new()
			{
				{ "userID", player.UserID.ToString() }
			};
			_ = GoScriptBuildServerAPI.LogServerEvent(ServerEventType.ClientDisconnected, data);
		}
		OnPlayerChanged();
	}

	private void OnPlayerChanged()
	{
		NetInstance?.AdaptBandwidth(_players.PlayersCount);
	}

	private async void OnPeerConnected(int peerID)
	{
		lock (_rateLimiterLock)
		{
			_peerRateLimiters.Add(peerID, new RateLimiters());
		}

		// LAUNCHER-ADD: remember peer IP for per-IP limiting.
		string? peerIp = NetInstance?.GetPacketPeerFromId(peerID)?.GetRemoteAddress();
		if (!string.IsNullOrEmpty(peerIp)) _peerIps[peerID] = peerIp!;

		bool requireAccount = !string.IsNullOrWhiteSpace(ServerAccountEndpoint) || LocalAccountMode;
		RpcId(peerID, nameof(NetRequestAuth), peerID, requireAccount, ServerAccountEndpoint, LocalAccountMode, GoScriptBuild.Net.SecureLink.OwnCertificate);

		await Globals.Singleton.WaitAsync(requireAccount ? 180 : AuthWaitTimeoutSec);
		if (IsShuttingDown || IsDeleted) return;
		Player? plr = _players.GetPlayerFromPeerID(peerID);
		if (plr == null)
		{
			DisconnectPeer(peerID, "Authentication Timeout", DisconnectionCodeEnum.AuthTimeout);
		}
	}

	private void OnPeerDisconnected(int peerID)
	{
		ActivePeerIDs.Remove(peerID);
		_peerIps.Remove(peerID); // LAUNCHER-ADD
		lock (_rateLimiterLock)
		{
			_peerRateLimiters.Remove(peerID);
		}
		TransformSync.ForgetPeer(peerID);
		_loginGate.Forget(peerID);
		_localAssetSending.Forget(peerID);

		Player? plr = _players.GetPlayerFromPeerID(peerID);
		if (plr != null)
		{
			// Remove from peer ID
			_players.PeerIDToPlayer.Remove(peerID);

			_players.InvokePlayerRemoved(plr);
			plr.ForceDelete();

			foreach (NetworkedObject obj in Root.NetworkObjects.Values)
			{
				if (obj is Physical p && p.NetTransformAuthority == peerID)
				{
					p.SetNetworkAuthority(null);
				}
			}
		}
	}

	internal async void DisconnectPeer(int peerID, string reason = "", DisconnectionCodeEnum code = DisconnectionCodeEnum.Kicked)
	{
		RpcId(peerID, nameof(NetRecvDisconnect), reason, (int)code);
		await Globals.Singleton.WaitAsync(3);
		if (IsShuttingDown || IsDeleted) return;
		NetInstance?.DisconnectPeer(peerID, true);
	}

	[NetRpc(AuthorityMode.Server, TransferMode = TransferMode.Reliable)]
	private void NetRecvDisconnect(string reason, int code)
	{
		DisconnectSelf(reason, (DisconnectionCodeEnum)code);
	}

	internal void DisconnectSelf(string reason = "", DisconnectionCodeEnum code = DisconnectionCodeEnum.Unknown)
	{
		if (IsDisconnected) return;
		GSB.Print("Shutting down network instance.");
		GoScriptBuild.Projects.HiddenWorld.Show(); // GSB: if this was still loading
		GoScriptBuild.Net.NearFirst.Stop();
		IsDisconnected = true;
		IsShuttingDown = true;
		NetInstance?.Shutdown();
		Callable.From(() =>
		{
			ClientDisconnected?.Invoke(reason, code);
		}).CallDeferred();
	}

	private void OnTimeoutTimer()
	{
		if (!IsPlaceReplicationDone)
		{
			DisconnectSelf("Connection Timeout", DisconnectionCodeEnum.ConnectionTimeout);
		}
	}

	[NetRpc(AuthorityMode.Server, TransferMode = TransferMode.Reliable)]
	private void NetRequestAuth(int peerID, bool requireServerAccount, string serverAccountEndpoint, bool localAccount, string certificate)
	{
		LocalPeerID = peerID;
		GoScriptBuild.Net.SecureLink.Learn(ConnectedAddress, CurrentPort, certificate, _websiteJoin); // GSB

		if (Globals.IsInGDEditor)
		{
			GD.PushWarning($"Client ({peerID})");
		}

		ClientPlatformEnum platform = ClientPlatformEnum.Desktop;

		if (Globals.IsMobileBuild)
		{
			platform = ClientPlatformEnum.Mobile;
		}

		string platformName = Globals.ResolveCurrentPlatform();

		byte[] pk = GoScriptBuild.Net.AppFit.Hello(); // GSB: the server refuses an app older than itself

		if (IntegrityCheckLayer != null)
		{
			pk = IntegrityCheckLayer.Generate(platformName);
		}

		if (requireServerAccount && JoinTicket != null)
		{
			DisconnectSelf(AuthFailureMessage, DisconnectionCodeEnum.AuthFailure);
			return;
		}
		if (requireServerAccount && Entry.GuestOnly)
		{
			DisconnectSelf("This game asks for a login. Games on your Wi-Fi are joined as a guest only, so your password is safe.", DisconnectionCodeEnum.AuthFailure);
			return;
		}
		if (requireServerAccount)
		{
			Entry.PromptServerAccount(serverAccountEndpoint, localAccount, token =>
				RpcId(1, nameof(NetAuthResponse), Entry.TestUserID, string.Empty, (int)NetworkMode, (int)platform, platformName, pk, token));
			return;
		}
		string ticket = Globals.IsJoinTicket(JoinTicket) ? JoinTicket! : string.Empty;
		JoinTicket = null;
		RpcId(1, nameof(NetAuthResponse), Entry.TestUserID, ticket, (int)NetworkMode, (int)platform, platformName, pk, string.Empty);
	}

	[NetRpc(AuthorityMode.Any, TransferMode = TransferMode.Reliable)]
	private void NetLocalAuthRequest(string username, string password, bool register)
	{
		if (!IsServer) return;
		if (RemoteSenderId != 1 && NetInstance?.Guard.TryPassword(RemoteSenderId, Time.GetTicksUsec() / 1e6) != true)
		{
			RpcId(RemoteSenderId, nameof(NetLocalAuthResponse), false, string.Empty, "Too many tries. Wait a minute, then try again.");
			return;
		}
		_localAccounts ??= new LocalAccountService(ServerDataDir);

		LocalAccountService.AuthResult res = register
			? _localAccounts.Register(username, password)
			: _localAccounts.Login(username, password);
		RpcId(RemoteSenderId, nameof(NetLocalAuthResponse), res.Ok, res.Token, res.Message);
	}

	[NetRpc(AuthorityMode.Any, TransferMode = TransferMode.Reliable)]
	private void NetLocalAuthResponse(bool ok, string token, string message)
	{
		if (ok)
		{
			Entry.OnLocalAuthSuccess(token);
		}
		else
		{
			Entry.OnLocalAuthFailure(message);
		}
	}

	[NetRpc(AuthorityMode.Any, TransferMode = TransferMode.Reliable)]
	private void NetSetBio(string bio)
	{
		if (!IsServer) return;
		Player? plr = _players.GetPlayerFromPeerID(RemoteSenderId);
		if (plr == null) return;
		if (bio.Length > 200) bio = bio[..200];
		plr.Bio = bio;
		if (LocalAccountMode && _localAccounts != null)
		{
			_localAccounts.SetBio(plr.UserID, bio);
		}
	}

	public void SetMyBio(string bio)
	{
		RpcId(1, nameof(NetSetBio), bio);
	}

		// LAUNCHER-ADD: per-IP connection check for LAN sessions.
		private bool CheckIpAllowed(int peerID, string username, out string reason)
		{
			reason = "This IP already has the maximum number of players connected.";
			string? ip = NetInstance?.GetPacketPeerFromId(peerID)?.GetRemoteAddress();
			if (string.IsNullOrEmpty(ip)) return true;
			bool isLoopback = ip is "127.0.0.1" or "::1" or "localhost";
			// The admin account may only be used from the host machine (host IP).
			if (username.Equals("admin", StringComparison.OrdinalIgnoreCase) && !isLoopback)
			{
				reason = "The admin account may only be used from the host machine.";
				return false;
			}
			// Server owner (loopback) is exempt so they can join their own server.
			if (isLoopback) return true;
			int current = 0;
			foreach (string v in _peerIps.Values)
			{
				if (v == ip) current++;
			}
			return current < MaxPlayers;
		}

	private void SendFriendListToPeer(int peerID, int userID)
	{
		if (_localFriends == null) return;
		List<int> friends = _localFriends.GetFriends(userID);
		List<int> pending = _localFriends.GetPendingFor(userID);
		RpcId(peerID, nameof(NetFriendList), friends.ToArray(), pending.ToArray());
	}

	private void PushFriendLists(int aPeer, int aID, int bPeer, int bID)
	{
		SendFriendListToPeer(aPeer, aID);
		if (bPeer != aPeer) SendFriendListToPeer(bPeer, bID);
	}

	[NetRpc(AuthorityMode.Any, TransferMode = TransferMode.Reliable)]
	private void NetFriendAction(int action, int targetID)
	{
		if (!IsServer || _localFriends == null) return;
		Player? from = _players.GetPlayerFromPeerID(RemoteSenderId);
		if (from == null) return;
		Player? to = _players.GetPlayerByID(targetID);
		if (to == null && action != 3) return;

		switch (action)
		{
			case 0: // request
				if (to != null)
				{
					_localFriends.SendRequest(from.UserID, to.UserID);
					RpcId(to.PeerID, nameof(NetFriendRequestNotify), from.UserID, from.Name);
				}
				break;
			case 1: // accept (from = accepter, to = original requester)
				if (to != null && _localFriends.AcceptRequest(to.UserID, from.UserID))
				{
					PushFriendLists(from.PeerID, from.UserID, to.PeerID, to.UserID);
				}
				break;
			case 2: // decline
				if (to != null) _localFriends.DeclineRequest(to.UserID, from.UserID);
				break;
			case 3: // remove friend
				if (to != null)
				{
					_localFriends.RemoveFriend(from.UserID, to.UserID);
					PushFriendLists(from.PeerID, from.UserID, to.PeerID, to.UserID);
				}
				break;
		}
	}

	public void SendFriendRequest(int targetUserID) => RpcId(1, nameof(NetFriendAction), 0, targetUserID);
	public void AcceptFriendRequest(int fromUserID) => RpcId(1, nameof(NetFriendAction), 1, fromUserID);
	public void DeclineFriendRequest(int fromUserID) => RpcId(1, nameof(NetFriendAction), 2, fromUserID);
	public void RemoveFriend(int targetUserID) => RpcId(1, nameof(NetFriendAction), 3, targetUserID);

	[NetRpc(AuthorityMode.Server, TransferMode = TransferMode.Reliable)]
	private void NetFriendList(int[] friends, int[] pending)
	{
		Client.Social.ClientFriendService.ApplyServerList(friends, pending, id => Root.Players.GetPlayerByID(id)?.Name ?? "Player");
	}

	[NetRpc(AuthorityMode.Server, TransferMode = TransferMode.Reliable)]
	private void NetFriendRequestNotify(int fromUserID, string fromName)
	{
		Root.CoreUI.CoreUI.NotificationCenter.FireMessage(fromName + " wants to be your friend!", "Friend Request");
		Client.Social.ClientFriendService.Pending[fromUserID] = fromName;
		Client.Social.ClientFriendService.NotifyChanged();
	}


	[NetRpc(AuthorityMode.Any, TransferMode = TransferMode.Reliable)]
	private async void NetAuthResponse(int testUserID, string userToken, int networkMode, int platform, string platformStr, byte[] pk, string serverAccountToken)
	{
		if (NetInstance == null) return;
		int peerID = RemoteSenderId;

		if (IntegrityCheckLayer != null)
		{
			try
			{
				if (!IntegrityCheckLayer.Validate(pk, platformStr))
				{
					throw new Exception();
				}
			}
			catch
			{
				DisconnectPeer(peerID, IntegrityFailureMessage, DisconnectionCodeEnum.IntegrityFail);
				return;
			}
		}
		else if (peerID != 1 && GoScriptBuild.Net.AppFit.Refuse(pk, Globals.AppVersion) is { } tooOld) // GSB
		{
			GSB.Print("Refused a player whose app is older than this server.");
			DisconnectPeer(peerID, tooOld, DisconnectionCodeEnum.AuthFailure);
			return;
		}

		if (networkMode != (int)NetworkMode)
		{
			// Network type mismatch, kick
			DisconnectPeer(peerID, NetworkModeMismatchMessage, DisconnectionCodeEnum.NetworkModeMismatch);
			return;
		}

		APIValidateResponse validateRes;
		APIUserInfo userData;
		try
		{
			validateRes = new() { CanChat = true, UserID = testUserID, IsCreator = false, IsAgeRestricted = false, VoiceChat = true };
			if (IsHostedServer)
			{
				validateRes = await GoScriptBuildServerAPI.ValidatePlayer(userToken, PlaceId);
				userData = await GoScriptBuildAPI.GetUserFromID(validateRes.UserID);
			}
			else if (LocalAccountMode)
			{
				_localAccounts ??= new LocalAccountService(ServerDataDir);
				if (!_localAccounts.VerifyToken(serverAccountToken, out int localUserID, out string localUsername))
					throw new InvalidOperationException("Local account login failed.");
				validateRes.UserID = localUserID;
				userData = new() { Username = localUsername, Id = localUserID, IsStaff = false };
			}
			else if (!string.IsNullOrWhiteSpace(ServerAccountEndpoint))
			{
				ServerAccountIdentity? identity = await VerifyServerAccountToken(serverAccountToken);
				if (identity == null) throw new InvalidOperationException("Server account login failed.");
				validateRes.UserID = identity.Value.UserID;
				userData = new() { Username = identity.Value.Username, Id = identity.Value.UserID, IsStaff = false };
			}
			else if (IsProd && PlaceId is > 0)
			{
				// Listed servers also use the LAN transport. Never downgrade a failed ticket to a guest.
				if (!Globals.IsJoinTicket(userToken)) { GSB.Print("Refused a player without a website join ticket."); DisconnectPeer(peerID, GoScriptBuild.Hosting.ListedJoin.NeedsTicketMessage, DisconnectionCodeEnum.AuthFailure); return; }
				validateRes = await GoScriptBuildServerAPI.ValidatePlayer(userToken, PlaceId);
				userData = await GoScriptBuildAPI.GetUserFromID(validateRes.UserID);
			}
			else if (Root.Entry?.IsLanSession == true)
			{
				int lanUserID = 1_000_000_000 + peerID;
				validateRes.UserID = lanUserID;
				if (peerID == 1)
				{
					// The host player (server's own peer) is named "Host" and is
					// treated as a creator so it can kick/ban other players.
					userData = new() { Username = "Host", Id = lanUserID, IsStaff = true };
					validateRes.IsCreator = true;
				}
				else
				{
					if (GoScriptBuild.Networking.GuestPolicy.Blocks(Root)) { DisconnectPeer(peerID, GoScriptBuild.Networking.GuestPolicy.BlockedMessage, DisconnectionCodeEnum.AuthFailure); return; }
					userData = new() { Username = "Guest " + peerID.ToString(), Id = lanUserID, IsStaff = false };
				}
			}
			else if (OS.HasFeature("offline") || (Root.Entry != null && Root.Entry.IsSoloTest))
			{
				// Offline data
				validateRes.IsCreator = true;
				userData = new() { Username = "Player" + testUserID.ToString(), Id = testUserID, IsStaff = false };
			}
			else if (IsProd)
			{
				validateRes = await GoScriptBuildServerAPI.ValidatePlayer(userToken, PlaceId);
				userData = await GoScriptBuildAPI.GetUserFromID(validateRes.UserID);
			}
			else
			{
				userData = await GoScriptBuildAPI.GetUserFromID(validateRes.UserID);
			}

			if (Root.Entry?.IsLanSession != true && Root.WorldInfo.HasValue)
			{
				if (Root.WorldInfo.Value.Creator.Type == "guild")
				{
					APIGuildInfo guildInfo = await GoScriptBuildAPI.GetGuildFromID(Root.WorldInfo.Value.Creator.Id);
					validateRes.IsCreator = guildInfo.Creator.Id == userData.Id ? true : false;
				}
			}
		}
		catch (Exception e)
		{
			GSB.PrintErr("Auth failure: ", e);
			DisconnectPeer(peerID, AuthFailureMessage, DisconnectionCodeEnum.AuthFailure);
			return; // Exit early if authentication failed
		}

		// If no longer in the game after authentication, stop here
		if (IsShuttingDown || IsDeleted || NetInstance == null || !NetInstance.IsPeerConnected(peerID)) return;

		string username = userData.Username;

		// LAUNCHER-ADD: per-IP limit for LAN sessions (testing).
		// Normally 1 player per IP; the server owner (loopback) is exempt so
		// they can join their own server; the "admin" account is host-only.
		if (Root.Entry?.IsLanSession == true && !CheckIpAllowed(peerID, username, out string ipReject))
		{
			DisconnectPeer(peerID, ipReject, DisconnectionCodeEnum.Kicked);
			return;
		}

		// Check for existing player
		if (_players.GetPlayerFromPeerID(peerID) != null)
		{
			DisconnectPeer(peerID, MultipleDeviceMessage, DisconnectionCodeEnum.MultipleDeviceNotAllowed);
			return;
		}

		if (_players.GetPlayer(username) is Player existing)
		{
			DisconnectPeer(existing.PeerID, OtherDeviceMessage, DisconnectionCodeEnum.MultipleDeviceNotAllowed);
			OnPeerDisconnected(existing.PeerID);
		}

		// Reject banned players (host is never banned)
		if (peerID != 1 && _players.IsBanned(validateRes.UserID, out string banReason))
		{
			DisconnectPeer(peerID, string.IsNullOrWhiteSpace(banReason) ? BannedMessage : BannedMessage + " " + banReason, DisconnectionCodeEnum.Banned);
			return;
		}

		// Enforce the host-configured max player limit (host is always allowed)
		if (peerID != 1 && _players.AbsolutePlayersCount >= MaxPlayers)
		{
			DisconnectPeer(peerID, ServerFullMessage, DisconnectionCodeEnum.ServerFull);
			return;
		}

		// Create player based on auth data

		Player plr = Globals.LoadInstance<Player>(Root)!;

		// Add to peer id lookup
		_players.PeerIDToPlayer.TryAdd(peerID, plr);
		NetInstance.Guard.LoggedIn(peerID); // GSB: from here on a player's allowance

		plr.PeerID = peerID;
		plr.UserID = userData.Id;
		plr.Name = username;
		if (LocalAccountMode && _localAccounts != null && _localAccounts.GetBio(validateRes.UserID, out string plrBio))
		{
			plr.Bio = plrBio;
		}
		plr.IsAdmin = userData.IsStaff;
		plr.UserRoleClass = userData.UserRoleClass ?? "";
		plr.UserRole = userData.Role ?? "";
		plr.PassTier = userData.PassTier ?? 0;
		// Apply validation data
		plr.IsCreator = validateRes.IsCreator;
		plr.IsAgeRestricted = validateRes.IsAgeRestricted;
		plr.VoiceAllowed = validateRes.VoiceChat; // voice chat (proprietary)
		plr.CanChat = validateRes.CanChat;

		plr.UserPlatform = (ClientPlatformEnum)platform;

		if (plr.IsAdmin)
		{
			// Admin chat color
			plr.ChatColor = Color.FromHtml("#DD5555");
		}
		else if (Root.PlayerDefaults.ChatColorsEnabled)
		{
			plr.ChatColor = Player.ChatColorFromUserID(userData.Id);
		}
		else
		{
			// Default chat color
			plr.ChatColor = Root.PlayerDefaults.ChatColor;
		}

		// Assign network authorties
		plr.SetNetworkAuthority(peerID, true);
		plr.NetTransformAuthority = peerID;
		if (!_players.UseServerAuthority)
		{
			// Assign property ownership if server authority mode is off
			plr.NetPropAuthority = peerID;
		}

		// Insert default character on client
		if (NetworkMode == NetworkModeEnum.Client)
		{
			Root.Insert.InitializeDefaultNPC(plr);
		}

		plr.Parent = _players;
		GoScriptBuild.Guilds.GuildTeams.OnJoined(plr, validateRes.Guilds); // guild teams (proprietary)

		if (LocalAccountMode && _localFriends != null)
		{
			SendFriendListToPeer(peerID, plr.UserID);
		}

		plr.Anchored = true;
		plr.IsReady = false;

		// Copy instances from player default
		foreach (Instance item in Root.PlayerDefaults.GetChildren())
		{
			if (item is Inventory) continue;
			NetworkedObject a = item.Clone();
			if (a is Instance i)
			{
				i.Parent = plr;
			}
		}

		PeerPreInit?.Invoke(peerID);
		ReplicateSync.SyncPlaceToPlayer(plr);
		SendModelPlaces(plr);

		// Connection timeout
		double start = World.LocalClock;
		_loadProgress[peerID] = (0, start);
		while (true)
		{
			await Globals.Singleton.WaitAsync(LoadProgressIntervalSec);
			if (IsShuttingDown || IsDeleted || plr.IsDeleted || plr.IsReady || !_loadProgress.TryGetValue(peerID, out var progress)) break;
			double now = World.LocalClock;
			if (now - progress.Time > ConnectTimeoutSec || now - start > MaxConnectTimeSec)
			{
				DisconnectPeer(peerID, ConnectTimeoutMessage, DisconnectionCodeEnum.ConnectTimeout);
				plr.ForceDelete();
				break;
			}
		}
		_loadProgress.Remove(peerID);
	}

	private async Task<ServerAccountIdentity?> VerifyServerAccountToken(string accountToken)
	{
		if (string.IsNullOrWhiteSpace(accountToken) || string.IsNullOrWhiteSpace(ServerAccountSecret) ||
			!Uri.TryCreate(ServerAccountEndpoint, UriKind.Absolute, out Uri? endpoint) || endpoint.Scheme != Uri.UriSchemeHttps)
		{
			return null;
		}

		using System.Net.Http.HttpClient client = new() { Timeout = TimeSpan.FromSeconds(15) };
		string body = System.Text.Json.JsonSerializer.Serialize(new
		{
			action = "verify",
			token = accountToken,
			serverSecret = ServerAccountSecret
		});
		using StringContent content = new(body, Encoding.UTF8, "application/json");
		using HttpResponseMessage response = await client.PostAsync(endpoint, content);
		if (!response.IsSuccessStatusCode) return null;
		using System.Text.Json.JsonDocument json = await System.Text.Json.JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
		System.Text.Json.JsonElement root = json.RootElement;
		if (!root.TryGetProperty("ok", out System.Text.Json.JsonElement ok) || !ok.GetBoolean() ||
			!root.TryGetProperty("userId", out System.Text.Json.JsonElement userId) || !userId.TryGetInt32(out int parsedUserId) || parsedUserId < 1 ||
			!root.TryGetProperty("username", out System.Text.Json.JsonElement username)) return null;
		string safeName = username.GetString()?.Trim() ?? string.Empty;
		if (safeName.Length is < 1 or > 24) return null;
		return new(parsedUserId, safeName);
	}

	private readonly record struct ServerAccountIdentity(int UserID, string Username);

	[NetRpc(AuthorityMode.Any, TransferMode = TransferMode.Reliable)]
	private void NetLoadProgress(int count)
	{
		if (_loadProgress.TryGetValue(RemoteSenderId, out var progress) && count > progress.Count)
		{
			_loadProgress[RemoteSenderId] = (count, World.LocalClock);
		}
	}

	private async void SendLoadProgress()
	{
		while (!_clientReady && ClientConnected && !IsShuttingDown && !IsDeleted)
		{
			RpcId(1, nameof(NetLoadProgress), Root.NetworkObjects.Count + (NetInstance?.ProcessedMessages ?? 0));
			await Globals.Singleton.WaitAsync(LoadProgressIntervalSec);
		}
	}

	private void ConnectedToServer()
	{
		GSB.Print("Connected to server");
		ClientConnected = true;
		ClientConnectedToServer?.Invoke();
		GoScriptBuild.Voice.VoiceClient.Attach(Root); // voice chat (proprietary)
		placeReplicationStartTime = Time.GetTicksMsec();
		SendLoadProgress();
	}

	private void ConnectionFailed(NetworkInstance.NetInstanceErrorEnum netInstanceError)
	{
		GSB.Print("NetInstance Failure");
		string errMsg = "Network Instance Failure";
		if (_netInstanceErrorMessages.TryGetValue(netInstanceError, out var preMsg))
		{
			errMsg = preMsg;
		}
		if (netInstanceError == NetworkInstance.NetInstanceErrorEnum.OtherServer && _websiteJoin)
		{
			// GSB: the website decides here, so there is nothing for the player to trust
			DisconnectSelf(GoScriptBuild.Net.WebsiteServer.OtherServerMessage, DisconnectionCodeEnum.NetInstanceFailure);
			return;
		}
		DisconnectSelf(errMsg, netInstanceError == NetworkInstance.NetInstanceErrorEnum.OtherServer ? DisconnectionCodeEnum.OtherServer : DisconnectionCodeEnum.NetInstanceFailure);
	}

	private void ServerDisconnected()
	{
		ClientConnected = false;
		// wait one frame in case of disconnected due to other reasons
		Callable.From(() =>
		{
			if (!IsDisconnected)
			{
				GSB.Print("Disconnected from server");
				DisconnectSelf("Disconnected from server", DisconnectionCodeEnum.Unknown);
			}
		}).CallDeferred();
	}

	private void OnServerStarted()
	{
		GSB.Print("GoScriptBuild Server Started");
		if (IsProd)
		{
			_ = GoScriptBuildServerAPI.LogServerEvent(ServerEventType.ServerStarted);
		}
		ServerStarted?.Invoke();
	}

	public async void ShutdownServer()
	{
		if (IsShuttingDown) return;
		IsShuttingDown = true;

		try
		{
			if (IsProd)
			{
				await GoScriptBuildServerAPI.LogServerEvent(ServerEventType.ServerStopped);
			}
		}
		catch (Exception ex)
		{
			GSB.PrintErr("Failed to report server shutdown: ", ex);
		}
		finally
		{
			Globals.Singleton.Quit();
		}
	}

	private static void OnSessionStarted()
	{
		GSB.Print("GoScriptBuild Network session started");
	}

	public static Task<APIValidateResponse> AuthenticatePlayer(string ticket, int placeId) =>
		GoScriptBuildServerAPI.ValidatePlayer(ticket, placeId);

	/// <summary>
	/// Called by World Replication when transform is ready
	/// </summary>
	internal void NetWorldSyncd()
	{
		if (IsPlaceReplicationDone)
		{
			return;
		}
		IsPlaceReplicationDone = true;

		InitNodes();

		GSB.Print("[Client] World Replicated");
		RpcId(1, nameof(NetReqAllTransform));
	}

	/// <summary>
	/// Called by TransformSync when transform is ready
	/// </summary>
	internal void NetTransformSyncd()
	{
		if (IsTransformReplicateDone)
		{
			return;
		}
		IsTransformReplicateDone = true;
		GSB.Print("[Client] Transform Replicated");

		// Request for Localplayer
		if (_players != null)
		{
			RpcId(1, nameof(NetReqAllScripts));
		}
		else
		{
			DisconnectSelf("INTERNAL BUG: Players not found, at transform sync flow", DisconnectionCodeEnum.PlayersNotFound);
		}
	}

	/// <summary>
	/// Called by ClientScriptSync when scripts is ready
	/// </summary>
	internal async void NetScriptSyncd()
	{
		if (IsClientScriptReplicateDone)
		{
			return;
		}
		IsClientScriptReplicateDone = true;

		IsReplicationDone = true;

		GSB.Print("[Client] Script Replicated");
		ClientWorldReady?.Invoke();

		GSB.Print("[Client] Replication done in: ", (Time.GetTicksMsec() - placeReplicationStartTime) / 1000, "s");

		// Give freshly-replicated world geometry a moment to finish initializing its collision
		// before the local player is spawned and unanchored, otherwise the character can fall
		// through the baseplate/terrain during the first frames.
		await GoScriptBuild.Projects.WorldAssetsWait.UntilLoaded(); // GSB: also waits for every mesh and picture in sight
		if (IsShuttingDown || IsDeleted) return;
		GoScriptBuild.Net.NearFirst.Enter(Root, () => RpcId(1, nameof(NetHasAllFiles)));

		// Request for Localplayer
		if (_players != null)
		{
			_players.ReqLocalPlayer();
		}
		else
		{
			DisconnectSelf("INTERNAL BUG: Players not found, at script sync flow", DisconnectionCodeEnum.PlayersNotFound);
		}
	}

	[NetRpc(AuthorityMode.Any, TransferMode = TransferMode.Reliable)]
	private void NetHasAllFiles()
	{
		if (IsServer && _players.GetPlayerFromPeerID(RemoteSenderId) is { } plr) plr.HasAllFiles = true;
	}

	// GSB: the size and place of each model, again while models are still loading on this server
	private async void SendModelPlaces(Player plr)
	{
		try
		{
			for (int i = 0; i < 40; i++)
			{
				var (places, all) = await GoScriptBuild.Net.ModelPlaces.Look(Root);
				if (IsShuttingDown || IsDeleted || plr.IsDeleted || plr.HasAllFiles) return;
				RpcId(plr.PeerID, nameof(NetRecvModelPlaces), GoScriptBuild.Net.ModelPlaces.Pack(places));
				if (all) return;
				await Globals.Singleton.WaitAsync(3);
				if (IsShuttingDown || IsDeleted || plr.IsDeleted) return;
			}
		}
		catch (Exception ex) { GSB.PrintErr("[Server] Could not measure the models; this player waits for every file: ", ex); }
	}

	[NetRpc(AuthorityMode.Server, TransferMode = TransferMode.Reliable)]
	private void NetRecvModelPlaces(byte[] packed)
	{
		try { GoScriptBuild.Net.NearFirst.Receive(packed); }
		catch (Exception ex) { GSB.PrintWarn("Could not read the model list, waiting for every file instead: ", ex.Message); }
	}

	[NetRpc(AuthorityMode.Any, TransferMode = TransferMode.Reliable)]
	private void NetReqAllTransform()
	{
		TransformSync.SyncAllTransformToPeer(RemoteSenderId);
	}

	[NetRpc(AuthorityMode.Any, TransferMode = TransferMode.Reliable)]
	private void NetReqAllScripts()
	{
		ScriptSync.SyncScriptsToPeer(RemoteSenderId);
	}

	// Emit when localplayer is ready
	public void OnLocalPlayerReady()
	{
		if (Globals.IsInGDEditor)
		{
			DisplayServer.WindowSetTitle($"GoScriptBuild - Client [{LocalPeerID}]");
		}

		Rpc(nameof(NetPlayerReportReady));
	}

	// Emit when player reports itself as ready
	[NetRpc(AuthorityMode.Any, TransferMode = TransferMode.Reliable, CallLocal = true, AllowToServerOnly = false)]
	private void NetPlayerReportReady()
	{
		int peerID = RemoteSenderId;
		Player? plr = Root.Players.GetPlayerFromPeerID(peerID);

		if (plr != null && !plr.IsReady)
		{
			ActivePeerIDs.Remove(peerID);
			ActivePeerIDs.Add(peerID);

			if (IsServer)
			{
				plr.IsReady = true;
				plr.Anchored = false;
				plr.Respawn();
				Root.Players.InvokePlayerAdded(plr);
				RpcId(peerID, nameof(NetRecvReportReady));
			}
		}
	}

	[NetRpc(AuthorityMode.Server, TransferMode = TransferMode.Reliable)]
	private void NetRecvReportReady()
	{
		_clientReady = true;
		ClientReady?.Invoke();

		// Dispatch run client scripts
		try
		{
			Root.DispatchClientScriptRun();
		}
		catch (Exception ex)
		{
			GSB.PrintErr(ex);
		}
	}

	// Check authority (if is server/authority, return true)
	public static bool CheckAuthority(int peerID, int authorityID)
	{
		if (Globals.CurrentAppEntry != Globals.AppEntryEnum.Client) { return true; }
		return peerID == 1 || peerID == authorityID;
	}

	[MemoryPackable]
	public partial struct NetReplicateData()
	{
		[JsonInclude] public string Name = null!;
		[JsonInclude] public string ClassName = null!;
		[JsonInclude] public string ParentNodePath = null!;
		[JsonInclude] public string ParentNodeID = null!;
		[JsonInclude] public int Authority;
		[JsonInclude] public string NetworkID = "";
		[JsonInclude] public NetPropReplicateData[] Props = [];
		[JsonInclude] public bool IsSyncOnce = false;
		[JsonInclude] public int Index = 0;
		[JsonInclude] public int Sequence = 0;
		[JsonInclude] public byte[]? Transform;

		public override readonly bool Equals(object? obj)
		{
			return obj is NetReplicateData n && n.NetworkID == NetworkID;
		}

		public override readonly int GetHashCode()
		{
			return NetworkID.GetHashCode();
		}

		public static bool operator ==(NetReplicateData left, NetReplicateData right)
		{
			return left.Equals(right);
		}

		public static bool operator !=(NetReplicateData left, NetReplicateData right)
		{
			return !(left == right);
		}
	}

	[MemoryPackable]
	public partial struct NetPropReplicateData()
	{
		[JsonInclude] public ushort Index;
		[JsonInclude] public byte[] ValueRaw = null!;
		[JsonInclude] public long Sequence = 0;
	}

	[MemoryPackable]
	public partial class NetPropNetworkedObjectRef
	{
		[JsonInclude] public string NetID = null!;
		[MemoryPackIgnore]
		[JsonIgnore]
		public PropSyncProp? TargetProp;
	}

	[MemoryPackable]
	public partial struct NetBatchTransformData()
	{
		[JsonInclude]
		public string NetID = null!;
		[JsonInclude]
		public byte[] Value = null!;
	}

	[MemoryPackable]
	public partial struct NetBatchScriptData()
	{
		[JsonInclude]
		public string NetID = null!;
		[JsonInclude]
		public string Source = null!;
	}

	private async Task PublishDirectoryHeartbeatAsync(int port, CancellationToken cancellationToken)
	{
		string serverId = Guid.NewGuid().ToString("N");
		string serverName = ServerName;
		string mapName = serverName;
#if CREATOR
		if (string.IsNullOrWhiteSpace(serverName)) serverName = Root.WorldFilePath?.GetFile().GetBaseName() ?? "GoScriptBuild Server";
		mapName = Root.WorldFilePath?.GetFile().GetBaseName() ?? serverName;
#endif
		if (string.IsNullOrWhiteSpace(serverName)) serverName = "GoScriptBuild Server";
		while (!cancellationToken.IsCancellationRequested)
		{
			try
			{
				await LanServerDiscoveryHost.PublishHeartbeatAsync(serverId, serverName, port, _players.PlayersCount, MaxPlayers, mapName, Globals.AppVersion, ServerGenre, cancellationToken);
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
			{
				return;
			}
			catch (Exception ex)
			{
				if (!cancellationToken.IsCancellationRequested)
				{
					GSB.PrintErr("Could not publish server directory heartbeat: ", ex.Message);
				}
			}

			try
			{
				await Task.Delay(TimeSpan.FromSeconds(30), cancellationToken);
			}
			catch (OperationCanceledException)
			{
				return;
			}
		}
	}

	/// <summary>A project file from the server, or null when <paramref name="have"/> (our copy's fingerprint) is current.</summary>
	internal async Task<byte[]?> DownloadLocalAssetAsync(string relativePath, string have = "")
	{
		if (IsServer)
		{
			return Root.IO.ReadBytesFromPath(relativePath) ?? throw new FileNotFoundException("Local asset is missing from the hosted project", relativePath);
		}
		if (!ClientConnected || NetInstance == null)
		{
			throw new InvalidOperationException("Local project assets can only be downloaded after connecting to a server.");
		}

		string requestId = Guid.NewGuid().ToString("N");
		LocalAssetDownload download = new() { ChunkCount = 0, Chunks = [] };
		if (!_localAssetDownloads.TryAdd(requestId, download))
		{
			throw new InvalidOperationException("Could not register local asset download.");
		}

		try
		{
			RpcId(1, nameof(NetRequestLocalAsset), requestId, relativePath, have);
			return await download.Completion.Task.WaitAsync(TimeSpan.FromSeconds(90));
		}
		finally
		{
			_localAssetDownloads.TryRemove(requestId, out _);
		}
	}

	[NetRpc(AuthorityMode.Any, TransferMode = TransferMode.Reliable)]
	private async void NetRequestLocalAsset(string requestId, string relativePath, string have)
	{
		int peerID = RemoteSenderId;
		if (!IsServer || _players.GetPlayerFromPeerID(peerID) == null || requestId.Length != 32) return;

		if (!_localAssetSending.Allow(peerID, relativePath, World.LocalClock)) // GSB: each file once free, repeats limited
		{
			RpcId(peerID, nameof(NetRecvLocalAssetFailure), requestId, "Too many local asset requests.");
			return;
		}

		string normalized = relativePath.Replace('\\', '/');
		if (normalized.Length > 240 || !normalized.StartsWith("assets/local/", StringComparison.Ordinal) || normalized.Split('/').Any(part => part is "" or "." or ".."))
		{
			RpcId(peerID, nameof(NetRecvLocalAssetFailure), requestId, "Invalid local asset path.");
			return;
		}

		byte[]? fileBytes;
		try
		{
			// GSB: the big ones are read beside the game, or everybody stands still while one player joins
			fileBytes = IOService.MayRead(normalized) ? await GoScriptBuild.Projects.ProjectFileStore.ReadAside(Root, normalized) : null;
			if (IsDeleted || NetInstance == null || _players.GetPlayerFromPeerID(peerID) == null) return;
			fileBytes ??= Root.IO.ReadBytesFromPath(normalized);
		}
		catch (Exception ex)
		{
			RpcId(peerID, nameof(NetRecvLocalAssetFailure), requestId, ex.Message);
			return;
		}
		if (fileBytes == null || fileBytes.Length > 32 * 1024 * 1024)
		{
			RpcId(peerID, nameof(NetRecvLocalAssetFailure), requestId, fileBytes == null ? "Local asset was not included in the hosted project." : "Local asset exceeds the 32 MB transfer limit.");
			return;
		}

		// GSB: the player still has this file from an earlier visit
		if (have is { Length: 64 }) // a hostile game may send null
		{
			bool same = await Task.Run(() => GoScriptBuild.Projects.LocalAssetCache.Fingerprint(fileBytes) == have);
			if (IsDeleted || NetInstance == null || _players.GetPlayerFromPeerID(peerID) == null) return;
			if (same)
			{
				RpcId(peerID, nameof(NetRecvLocalAssetUnchanged), requestId);
				return;
			}
		}

		const int chunkSize = 16 * 1024;
		int chunkCount = Math.Max(1, (fileBytes.Length + chunkSize - 1) / chunkSize);
		RpcId(peerID, nameof(NetRecvLocalAssetStart), requestId, chunkCount, fileBytes.Length);
		_localAssetSending.Queue(peerID, fileBytes, (index, chunk) => RpcId(peerID, nameof(NetRecvLocalAssetChunk), requestId, index, chunk)); // GSB: sent a piece per frame
	}

	[NetRpc(AuthorityMode.Server, TransferMode = TransferMode.Reliable)]
	private void NetRecvLocalAssetUnchanged(string requestId)
	{
		if (!IsServer && _localAssetDownloads.TryGetValue(requestId, out LocalAssetDownload? download)) download.Completion.TrySetResult(null);
	}

	[NetRpc(AuthorityMode.Server, TransferMode = TransferMode.Reliable)]
	private void NetRecvLocalAssetStart(string requestId, int chunkCount, int totalBytes)
	{
		if (IsServer || !_localAssetDownloads.TryGetValue(requestId, out LocalAssetDownload? download)) return;
		if (chunkCount is < 1 or > 2048 || totalBytes is < 0 or > 32 * 1024 * 1024)
		{
			download.Completion.TrySetException(new InvalidDataException("Invalid local asset transfer size."));
			return;
		}
		download.ChunkCount = chunkCount;
		download.Chunks = new byte[chunkCount][];
		download.TotalBytes = totalBytes;
	}

	[NetRpc(AuthorityMode.Server, TransferMode = TransferMode.Reliable)]
	private void NetRecvLocalAssetChunk(string requestId, int index, byte[] chunk)
	{
		if (IsServer || !_localAssetDownloads.TryGetValue(requestId, out LocalAssetDownload? download)) return;
		if (index < 0 || index >= download.ChunkCount || chunk.Length > 16 * 1024 || download.Chunks[index] != null) return;
		download.Chunks[index] = chunk;
		if (++download.ReceivedCount != download.ChunkCount) return;

		int byteCount = download.Chunks.Sum(part => part.Length);
		if (byteCount > 32 * 1024 * 1024)
		{
			download.Completion.TrySetException(new InvalidDataException("Local asset transfer exceeded the size limit."));
			return;
		}
		byte[] result = new byte[byteCount];
		int offset = 0;
		foreach (byte[] part in download.Chunks)
		{
			part.CopyTo(result, offset);
			offset += part.Length;
		}
		if (byteCount != download.TotalBytes)
		{
			download.Completion.TrySetException(new InvalidDataException("Local asset transfer was incomplete."));
			return;
		}
		download.Completion.TrySetResult(result);
	}

	[NetRpc(AuthorityMode.Server, TransferMode = TransferMode.Reliable)]
	private void NetRecvLocalAssetFailure(string requestId, string reason)
	{
		if (!IsServer && _localAssetDownloads.TryGetValue(requestId, out LocalAssetDownload? download))
		{
			download.Completion.TrySetException(new IOException(reason));
		}
	}

	public enum DisconnectionCodeEnum
	{
		Unknown,
		ConnectionFailure,
		ConnectionTimeout,
		Kicked,
		UserTerminated,
		AuthFailure,
		MultipleDeviceNotAllowed,
		NetworkModeMismatch,
		PlayerNotFound,
		PlayersNotFound,
		DatamodelGone,
		StatusFetchFailure,
		Teleport,
		AuthTimeout,
		AFK,
		ConnectTimeout,
		IntegrityFail,
		NetInstanceFailure,
		ServerFull,
		Banned,
		OtherServer
	}

	public enum NetworkModeEnum
	{
		Client,
		Creator,
		Renderer
	}

	[ScriptEnum]
	public enum ClientPlatformEnum
	{
		Desktop,
		Mobile,
		VR
	}

	private class RateLimiters
	{
		public SlidingWindowRateLimiter Reliable = new(MaxBroadcastPacketPerSec, TimeSpan.FromSeconds(1));
		public SlidingWindowRateLimiter Unreliable = new(MaxBroadcastPacketPerSec, TimeSpan.FromSeconds(1));
	}
}
