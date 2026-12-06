// EOSG Network Manager - C# wrapper around GDScript EOSWrapper
// Provides: Anonymous device ID login, lobby-based server discovery, P2P relayed multiplayer

#nullable enable
using Godot;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace GoScriptBuild.Networking;

/// <summary>
/// C# wrapper for EOSG networking. All heavy lifting is done by EOSWrapper.gd.
/// Provides:
/// 1. Anonymous device ID login (no login prompt)
/// 2. Server discovery via EOS lobbies (cross-platform, no port forwarding)
/// 3. Relayed game traffic via EOS P2P (NAT punchthrough + relay)
/// </summary>
public partial class EOSNetworkManager : Node
{
	// Signals
	[Signal] public delegate void PlatformReadyEventHandler();
	[Signal] public delegate void LoginSucceededEventHandler(string productUserId);
	[Signal] public delegate void LoginFailedEventHandler(long resultCode);
	[Signal] public delegate void LobbyCreatedEventHandler(string lobbyId);
	[Signal] public delegate void LobbyJoinedEventHandler(string lobbyId);
	[Signal] public delegate void LobbyListUpdatedEventHandler(Godot.Collections.Array lobbies);
	[Signal] public delegate void P2PConnectionEstablishedEventHandler(string remoteUserId);
	[Signal] public delegate void P2PConnectionClosedEventHandler(string remoteUserId);
	[Signal] public delegate void P2PPacketReceivedEventHandler(string fromUserId, byte[] data);

	private Node? _wrapper;
	private bool _platformReady = false;

	public override void _Ready()
	{
		var tree = GetTree();
		if (tree == null) return;

		var root = tree.Root;
		if (root == null) return;

		_wrapper = root.GetNodeOrNull("EOSWrapper");
		if (_wrapper == null)
		{
			_wrapper = GetNodeOrNull("/root/EOSWrapper");
		}

		if (_wrapper == null)
		{
			GD.PushWarning("EOSNetworkManager: EOSWrapper not found in scene tree. Add it as an autoload or child node.");
		}
		else
		{
			// Connect GDScript signals to C# signals
			_wrapper.Connect("platform_ready", Callable.From(OnPlatformReady));
			_wrapper.Connect("login_succeeded", Callable.From<string>(OnLoginSucceeded));
			_wrapper.Connect("login_failed", Callable.From<long>(OnLoginFailed));
			_wrapper.Connect("lobby_created", Callable.From<string>(OnLobbyCreated));
			_wrapper.Connect("lobby_joined", Callable.From<string>(OnLobbyJoined));
			_wrapper.Connect("lobby_list_updated", Callable.From<Godot.Collections.Array>(OnLobbyListUpdated));
			_wrapper.Connect("p2p_connected", Callable.From<string>(OnP2PConnected));
			_wrapper.Connect("p2p_disconnected", Callable.From<string>(OnP2PDisconnected));
			_wrapper.Connect("p2p_packet_received", Callable.From<string, Godot.Collections.Array<byte>>(OnP2PPacketReceived));
		}
	}

	public override void _Process(double delta)
	{
		if (_platformReady && _wrapper != null)
		{
			_wrapper.Call("poll_p2p_packets");
		}
	}

	/// <summary>
	/// Load EOS credentials from eos_config.cfg
	/// </summary>
	public bool LoadConfig(string configPath = "eos_config.cfg")
	{
		if (_wrapper == null) return false;
		var result = _wrapper.Call("load_config", configPath).AsBool();
		GD.Print($"EOSNetworkManager: LoadConfig result: {result}");
		return result;
	}

	/// <summary>
	/// Initialize EOS platform. Must be called before any other EOS operation.
	/// </summary>
	public async Task<bool> InitializeEOSAsync(bool isServer = false)
	{
		if (_wrapper == null) return false;
		var callable = _wrapper.GetCallable("initialize_eos_async");
		var task = callable.CallAsync(isServer);
		var result = await task;
		_platformReady = result.AsBool();
		return _platformReady;
	}

	/// <summary>
	/// Login anonymously using device ID. No login prompt shown to user.
	/// </summary>
	public async Task<bool> LoginDeviceIdAsync(string displayName = "Player")
	{
		if (_wrapper == null) return false;
		var callable = _wrapper.GetCallable("login_device_id_async");
		var task = callable.CallAsync(displayName);
		var result = await task;
		return result.AsBool();
	}

	/// <summary>
	/// Create a public lobby that other players can find and join.
	/// </summary>
	public async Task<bool> CreateLobbyAsync(string serverName, string mapName, string genre, int maxPlayers = 16)
	{
		if (_wrapper == null) return false;
		var callable = _wrapper.GetCallable("create_lobby_async");
		var task = callable.CallAsync(serverName, mapName, genre, maxPlayers);
		var result = await task;
		return result.AsBool();
	}

	/// <summary>
	/// Search for public lobbies. Returns list of available servers.
	/// </summary>
	public async Task<List<LobbyInfo>> FindLobbiesAsync(int maxResults = 20)
	{
		var lobbies = new List<LobbyInfo>();
		if (_wrapper == null) return lobbies;

		var callable = _wrapper.GetCallable("find_lobbies_async");
		var task = callable.CallAsync(maxResults);
		var result = await task;
		var array = result.AsGodotArray();

		foreach (Variant v in array)
		{
			var dict = v.AsGodotDictionary();
			lobbies.Add(new LobbyInfo
			{
				LobbyId = dict.Get("lobby_id", "").AsString(),
				OwnerUserId = dict.Get("owner_user_id", "").AsString(),
				ServerName = dict.Get("server_name", "Unknown").AsString(),
				MapName = dict.Get("map_name", "Unknown").AsString(),
				Genre = dict.Get("genre", "Unknown").AsString(),
				PlayerCount = (int)dict.Get("player_count", 0).AsInt64(),
				MaxPlayers = (int)dict.Get("max_players", 16).AsInt64(),
				HasSlot = (bool)dict.Get("has_slot", false).AsBool(),
			});
		}

		return lobbies;
	}

	/// <summary>
	/// Join a lobby by its ID.
	/// </summary>
	public async Task<bool> JoinLobbyAsync(string lobbyId)
	{
		if (_wrapper == null) return false;
		var callable = _wrapper.GetCallable("join_lobby_async");
		var task = callable.CallAsync(lobbyId);
		var result = await task;
		return result.AsBool();
	}

	/// <summary>
	/// Leave the current lobby.
	/// </summary>
	public async Task<bool> LeaveLobbyAsync()
	{
		if (_wrapper == null) return true;
		var callable = _wrapper.GetCallable("leave_lobby_async");
		var task = callable.CallAsync();
		var result = await task;
		return result.AsBool();
	}

	/// <summary>
	/// Initialize P2P connection as server (host) or client.
	/// Uses EOS P2P with NAT punchthrough and relay (no port forwarding needed).
	/// </summary>
	public async Task<bool> InitializeP2PAsync(bool isServer)
	{
		if (_wrapper == null) return false;
		var callable = _wrapper.GetCallable("initialize_p2p_async");
		var task = callable.CallAsync(isServer);
		var result = await task;
		return result.AsBool();
	}

	/// <summary>
	/// Connect to a remote user via P2P.
	/// </summary>
	public async Task<bool> ConnectPeerAsync(string remoteUserId)
	{
		if (_wrapper == null) return false;
		var callable = _wrapper.GetCallable("connect_peer_async");
		var task = callable.CallAsync(remoteUserId);
		var result = await task;
		return result.AsBool();
	}

	/// <summary>
	/// Send a reliable packet to a remote peer.
	/// </summary>
	public bool SendPacketToPeer(string remoteUserId, byte[] data, bool reliable = true)
	{
		if (_wrapper == null || string.IsNullOrEmpty(remoteUserId)) return false;
		var packed = new Godot.Collections.Array<byte>(data);
		var result = _wrapper.Call("send_packet_to_peer", remoteUserId, packed, reliable).AsBool();
		return result;
	}

	/// <summary>
	/// Poll for incoming P2P packets. Call this each frame (done automatically in _Process).
	/// </summary>
	public void PollP2PPackets()
	{
		if (_wrapper == null || !_platformReady) return;
		_wrapper.Call("poll_p2p_packets");
	}

	/// <summary>
	/// Shutdown EOS platform and P2P connections.
	/// </summary>
	public async Task<bool> ShutdownAsync()
	{
		if (_wrapper == null) return true;
		var callable = _wrapper.GetCallable("shutdown_async");
		var task = callable.CallAsync();
		var result = await task;
		_platformReady = false;
		return result.AsBool();
	}

	// ---- Signal handlers ----

	private void OnPlatformReady()
	{
		_platformReady = true;
		EmitSignal(SignalName.PlatformReady);
		GD.Print("EOSNetworkManager: Platform ready signal received");
	}

	private void OnLoginSucceeded(string productUserId)
	{
		GD.Print($"EOSNetworkManager: Login succeeded: {productUserId}");
		EmitSignal(SignalName.LoginSucceeded, productUserId);
	}

	private void OnLoginFailed(long resultCode)
	{
		GD.PushError($"EOSNetworkManager: Login failed: {resultCode}");
		EmitSignal(SignalName.LoginFailed, resultCode);
	}

	private void OnLobbyCreated(string lobbyId)
	{
		GD.Print($"EOSNetworkManager: Lobby created: {lobbyId}");
		EmitSignal(SignalName.LobbyCreated, lobbyId);
	}

	private void OnLobbyJoined(string lobbyId)
	{
		GD.Print($"EOSNetworkManager: Lobby joined: {lobbyId}");
		EmitSignal(SignalName.LobbyJoined, lobbyId);
	}

	private void OnLobbyListUpdated(Godot.Collections.Array lobbies)
	{
		GD.Print($"EOSNetworkManager: Lobby list updated: {lobbies.Count} lobbies");
		EmitSignal(SignalName.LobbyListUpdated, lobbies);
	}

	private void OnP2PConnected(string remoteUserId)
	{
		GD.Print($"EOSNetworkManager: P2P connected: {remoteUserId}");
		EmitSignal(SignalName.P2PConnectionEstablished, remoteUserId);
	}

	private void OnP2PDisconnected(string remoteUserId)
	{
		GD.Print($"EOSNetworkManager: P2P disconnected: {remoteUserId}");
		EmitSignal(SignalName.P2PConnectionClosed, remoteUserId);
	}

	private void OnP2PPacketReceived(string fromUserId, Godot.Collections.Array<byte> data)
	{
		var byteArray = new byte[data.Count];
		for (int i = 0; i < data.Count; i++)
			byteArray[i] = data[i];
		EmitSignal(SignalName.P2PPacketReceived, fromUserId, byteArray);
	}

	/// <summary>
	/// Information about a discovered lobby/server.
	/// </summary>
	public class LobbyInfo
	{
		public string LobbyId = "";
		public string OwnerUserId = "";
		public string ServerName = "";
		public string MapName = "";
		public string Genre = "";
		public int PlayerCount = 0;
		public int MaxPlayers = 16;
		public bool HasSlot => PlayerCount < MaxPlayers;
		public string DisplayString => $"{ServerName} ({PlayerCount}/{MaxPlayers}) - {MapName}";
	}
}
