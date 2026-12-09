// Copyright (c) 2026 Tony Groce. All rights reserved.
// This file is part of the proprietary Epic Online Services (EOS) networking
// integration for GoScriptBuild and MUST be excluded from any public MPL-2.0 source export.
//
// EOSG Network Manager - C# wrapper around GDScript EOSWrapper
// Provides: Anonymous device ID login, lobby-based server discovery, P2P relayed multiplayer

#nullable enable
using Godot;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GoScriptBuild;
using GoScriptBuild.Datamodel;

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
	[Signal] public delegate void VoiceConnectedEventHandler();
	[Signal] public delegate void VoiceDisconnectedEventHandler();
	[Signal] public delegate void VoiceParticipantJoinedEventHandler(string userId);
	[Signal] public delegate void VoiceParticipantLeftEventHandler(string userId);

	private ColorRect? _micBarFill;
	private ColorRect? _micBarBg;
	private AudioStreamPlayer? _micPlayer;
	private AudioEffectCapture? _micCapture;
	private Node? _wrapper;
	private bool _platformReady = false;

	// TaskCompletionSource for bridging GDScript signals to C# Tasks
	private TaskCompletionSource<bool>? _initTcs;
	private TaskCompletionSource<bool>? _loginTcs;
	private TaskCompletionSource<bool>? _createLobbyTcs;
	private TaskCompletionSource<bool>? _findLobbiesTcs;
	private TaskCompletionSource<bool>? _joinLobbyTcs;
	private TaskCompletionSource<bool>? _leaveLobbyTcs;
	private TaskCompletionSource<bool>? _initP2PTcs;
	private TaskCompletionSource<bool>? _connectPeerTcs;
	private Godot.Collections.Array? _pendingLobbies;

	public override void _Input(InputEvent @event)
	{
		if (@event is InputEventKey keyEvent && keyEvent.Keycode == Key.V)
		{
			if (keyEvent.Pressed)
			{
				SetPushToTalk(true);
				IsSpeaking = true;
				CurrentMicLevel = 1f;
				if (VoiceEnabled) SetParticipantMuted("", false);
			}
			else
			{
				SetPushToTalk(false);
				IsSpeaking = false;
				CurrentMicLevel = 0f;
				if (VoiceEnabled) SetParticipantMuted("", true);
			}
		}
	}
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
			// Load live EOS credentials from EOSConfig.cs and pass to GDScript wrapper
			_wrapper.Call("set_credentials", new Godot.Collections.Dictionary
			{
				{ "product_id", EOSConfig.ProductId },
				{ "sandbox_id", EOSConfig.SandboxId },
				{ "deployment_id", EOSConfig.DeploymentId },
				{ "client_id", EOSConfig.ClientId },
				{ "client_secret", EOSConfig.ClientSecret },
				{ "product_name", "GoScriptBuild" },
				{ "product_version", "1.0.0" },
			});
			GD.Print("EOSNetworkManager: EOS credentials loaded from EOSConfig.cs");

			// Connect GDScript signals to C# handlers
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

		// Mic capture setup
		var micBusIdx = AudioServer.GetBusIndex("MicCapture");
		if (micBusIdx < 0)
		{
			AudioServer.AddBus();
			micBusIdx = AudioServer.BusCount - 1;
			AudioServer.SetBusName(micBusIdx, "MicCapture");
			AudioServer.SetBusMute(micBusIdx, true);
			var capture = new AudioEffectCapture();
			AudioServer.AddBusEffect(micBusIdx, capture);
		}
		_micCapture = AudioServer.GetBusEffect(micBusIdx, 0) as AudioEffectCapture;

		_micPlayer = new AudioStreamPlayer { Stream = new AudioStreamMicrophone(), Bus = "MicCapture" };
		AddChild(_micPlayer);
		_micPlayer.Play();

		// Corner HUD mic indicator (visual green level bar)
		var micCanvas = new CanvasLayer();
		_micBarBg = new ColorRect { Color = new Color(0.2f, 0.2f, 0.2f, 0.5f), Size = new Vector2(60, 8), Position = new Vector2(16, 16) };
		_micBarFill = new ColorRect { Color = new Color(0.2f, 0.8f, 0.2f, 0.9f), Size = new Vector2(0, 8), Position = new Vector2(16, 16) };
		micCanvas.AddChild(_micBarBg);
		micCanvas.AddChild(_micBarFill);
		AddChild(micCanvas);
	}

	public override void _Process(double delta)
	{
		if (_platformReady && _wrapper != null)
		{
			_wrapper.Call("poll_p2p_packets");
		}

		// Live mic capture: feed CurrentMicLevel every frame when mic is unmuted
		// (works in solo Creator Playtest even without EOS voice lobby connected)
		if (_micCapture != null && !IsMicMuted)
		{
			var frames = _micCapture.GetFramesAvailable();
			if (frames > 0)
			{
				var data = _micCapture.GetBuffer(frames);
				float peak = 0f;
				for (int i = 0; i < data.Length; i++)
				{
					float v = Mathf.Abs(data[i].X);
					if (v > peak) peak = v;
				}
				CurrentMicLevel = Mathf.Clamp(peak * 2f, 0f, 1f);
			}
		}
		else
		{
			CurrentMicLevel = 0f;
		}

		// Push-to-talk (V key) for voice transmission
		bool wasSpeaking = IsSpeaking;
		if (Input.IsKeyPressed(Key.V))
		{
			IsSpeaking = CurrentMicLevel > 0.05f;
			if (!string.IsNullOrEmpty(LocalPlayerName))
			{
				RpcId(1, nameof(ReportVoiceLevel), LocalPlayerName, LevelToInt(CurrentMicLevel, IsSpeaking));
			}
		}
		else
		{
			IsSpeaking = false;
			if (!string.IsNullOrEmpty(LocalPlayerName) && wasSpeaking)
			{
				RpcId(1, nameof(ReportVoiceLevel), LocalPlayerName, 0);
			}
		}

		// Wire Idle Talking to local player's GoScriptBuildModel
		if (IsSpeaking != wasSpeaking)
		{
			var localModel = GetLocalPlayerModel();
			if (localModel != null)
				localModel.SetVoiceActive(IsSpeaking);
		}

		if (_micBarFill != null)
		{
			_micBarFill.Size = new Vector2(60f * CurrentMicLevel, 8f);
			_micBarFill.Visible = CurrentMicLevel > 0.01f;
		}
	}

	private GoScriptBuildModel? GetLocalPlayerModel()
	{
		try
		{
			var world = World.Current;
			if (world == null) return null;
			var localPlayer = world.Players.LocalPlayer;
			if (localPlayer == null) return null;
			return localPlayer.Character as GoScriptBuildModel;
		}
		catch
		{
			return null;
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

		_initTcs = new TaskCompletionSource<bool>();
		_wrapper.Call("initialize_eos_async", isServer);

		// Timeout after 30 seconds
		using var cts = new System.Threading.CancellationTokenSource(30000);
		cts.Token.Register(() => _initTcs?.TrySetCanceled());

		return await _initTcs.Task;
	}

	/// <summary>
	/// Login anonymously using device ID. No login prompt shown to user.
	/// </summary>
	public async Task<bool> LoginDeviceIdAsync(string displayName = "Player")
	{
		if (_wrapper == null) return false;

		_loginTcs = new TaskCompletionSource<bool>();
		_wrapper.Call("login_device_id_async", displayName);

		using var cts = new System.Threading.CancellationTokenSource(30000);
		cts.Token.Register(() => _loginTcs?.TrySetCanceled());

		return await _loginTcs.Task;
	}

	/// <summary>
	/// Create a public lobby that other players can find and join.
	/// </summary>
	public async Task<bool> CreateLobbyAsync(string serverName, string mapName, string genre, int maxPlayers = 16)
	{
		if (_wrapper == null) return false;

		_createLobbyTcs = new TaskCompletionSource<bool>();
		_wrapper.Call("create_lobby_async", serverName, mapName, genre, maxPlayers);

		using var cts = new System.Threading.CancellationTokenSource(30000);
		cts.Token.Register(() => _createLobbyTcs?.TrySetCanceled());

		return await _createLobbyTcs.Task;
	}

	/// <summary>
	/// Search for public lobbies. Returns list of available servers.
	/// </summary>
	public async Task<List<LobbyInfo>> FindLobbiesAsync(int maxResults = 20)
	{
		var lobbies = new List<LobbyInfo>();
		if (_wrapper == null) return lobbies;

		_findLobbiesTcs = new TaskCompletionSource<bool>();
		_pendingLobbies = new Godot.Collections.Array();
		_wrapper.Call("find_lobbies_async", maxResults);

		using var cts = new System.Threading.CancellationTokenSource(30000);
		cts.Token.Register(() => _findLobbiesTcs?.TrySetCanceled());

		await _findLobbiesTcs.Task;

		if (_pendingLobbies != null)
		{
			foreach (Variant v in _pendingLobbies)
			{
				var dict = v.AsGodotDictionary();
				lobbies.Add(new LobbyInfo
				{
					LobbyId = dict["lobby_id"].AsString(),
					OwnerUserId = dict["owner_user_id"].AsString(),
					ServerName = dict["server_name"].AsString(),
					MapName = dict["map_name"].AsString(),
					Genre = dict["genre"].AsString(),
					PlayerCount = (int)dict["player_count"].AsInt64(),
					MaxPlayers = (int)dict["max_players"].AsInt64(),
				});
			}
			_pendingLobbies = null;
		}

		return lobbies;
	}

	/// <summary>
	/// Join a lobby by its ID.
	/// </summary>
	public async Task<bool> JoinLobbyAsync(string lobbyId)
	{
		if (_wrapper == null) return false;

		_joinLobbyTcs = new TaskCompletionSource<bool>();
		_wrapper.Call("join_lobby_async", lobbyId);

		using var cts = new System.Threading.CancellationTokenSource(30000);
		cts.Token.Register(() => _joinLobbyTcs?.TrySetCanceled());

		return await _joinLobbyTcs.Task;
	}

	/// <summary>
	/// Leave the current lobby.
	/// </summary>
	public async Task<bool> LeaveLobbyAsync()
	{
		if (_wrapper == null) return true;

		_leaveLobbyTcs = new TaskCompletionSource<bool>();
		_wrapper.Call("leave_lobby_async");

		using var cts = new System.Threading.CancellationTokenSource(30000);
		cts.Token.Register(() => _leaveLobbyTcs?.TrySetCanceled());

		return await _leaveLobbyTcs.Task;
	}

	/// <summary>
	/// Initialize P2P connection as server (host) or client.
	/// Uses EOS P2P with NAT punchthrough and relay (no port forwarding needed).
	/// </summary>
	public async Task<bool> InitializeP2PAsync(bool isServer)
	{
		if (_wrapper == null) return false;

		_initP2PTcs = new TaskCompletionSource<bool>();
		_wrapper.Call("initialize_p2p_async", isServer);

		using var cts = new System.Threading.CancellationTokenSource(30000);
		cts.Token.Register(() => _initP2PTcs?.TrySetCanceled());

		return await _initP2PTcs.Task;
	}

	/// <summary>
	/// Connect to a remote user via P2P.
	/// </summary>
	public async Task<bool> ConnectPeerAsync(string remoteUserId)
	{
		if (_wrapper == null) return false;

		_connectPeerTcs = new TaskCompletionSource<bool>();
		_wrapper.Call("connect_peer_async", remoteUserId);

		using var cts = new System.Threading.CancellationTokenSource(30000);
		cts.Token.Register(() => _connectPeerTcs?.TrySetCanceled());

		return await _connectPeerTcs.Task;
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
		var result = await LeaveLobbyAsync();
		_platformReady = false;
		return result;
	}

	// ---- Signal handlers ----

	private void OnPlatformReady()
	{
		_platformReady = true;
		_initTcs?.TrySetResult(true);
		_initTcs = null;
		EmitSignal(SignalName.PlatformReady);
		GD.Print("EOSNetworkManager: Platform ready signal received");

		// Auto-login via EOS Connect Device ID (zero Epic login popup)
		_ = LoginDeviceIdAsync("Player");
	}

	private void OnLoginSucceeded(string productUserId)
	{
		GD.Print($"EOSNetworkManager: Login succeeded: {productUserId}");
		_loginTcs?.TrySetResult(true);
		_loginTcs = null;
		EmitSignal(SignalName.LoginSucceeded, productUserId);
	}

	private void OnLoginFailed(long resultCode)
	{
		GD.PushError($"EOSNetworkManager: Login failed: {resultCode}");
		_loginTcs?.TrySetResult(false);
		_loginTcs = null;
		EmitSignal(SignalName.LoginFailed, resultCode);
	}

	private void OnLobbyCreated(string lobbyId)
	{
		GD.Print($"EOSNetworkManager: Lobby created: {lobbyId}");
		_createLobbyTcs?.TrySetResult(true);
		_createLobbyTcs = null;
		EmitSignal(SignalName.LobbyCreated, lobbyId);
	}

	private void OnLobbyJoined(string lobbyId)
	{
		GD.Print($"EOSNetworkManager: Lobby joined: {lobbyId}");
		_joinLobbyTcs?.TrySetResult(true);
		_joinLobbyTcs = null;
		EmitSignal(SignalName.LobbyJoined, lobbyId);
	}

	private void OnLobbyListUpdated(Godot.Collections.Array lobbies)
	{
		GD.Print($"EOSNetworkManager: Lobby list updated: {lobbies.Count} lobbies");
		_pendingLobbies = lobbies;
		_findLobbiesTcs?.TrySetResult(true);
		_findLobbiesTcs = null;
		EmitSignal(SignalName.LobbyListUpdated, lobbies);
	}

	private void OnP2PConnected(string remoteUserId)
	{
		GD.Print($"EOSNetworkManager: P2P connected: {remoteUserId}");
		_connectPeerTcs?.TrySetResult(true);
		_connectPeerTcs = null;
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

	// ---- Voice chat ----

	public bool SpatialAudio { get; private set; } = false;
	public bool VoiceEnabled { get; private set; } = false;
	public bool IsMicMuted { get; private set; } = false;
	public bool HasMicEnabled { get; private set; } = false;
	public float CurrentMicLevel { get; private set; } = 0f;
	public bool IsSpeaking { get; private set; } = false;

	// Per-player voice level sync (0 = silent, 1 = .!, 2 = .!!, 3 = .!!!)
	private readonly Dictionary<string, int> _voiceLevels = new();
	public string LocalPlayerName { get; set; } = "Local";

	public int GetPlayerVoiceLevel(string playerName)
	{
		if (string.IsNullOrEmpty(playerName)) return 0;
		if (playerName == LocalPlayerName) return LevelToInt(CurrentMicLevel, IsSpeaking);
		return _voiceLevels.GetValueOrDefault(playerName, 0);
	}

	// Clients report their voice level to the host (peer 1)
	[Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true)]
	public void ReportVoiceLevel(string playerName, int level)
	{
		if (Multiplayer.GetUniqueId() != 1) return;
		_voiceLevels[playerName] = level;
		Rpc(nameof(SetPlayerVoiceLevel), playerName, level);
	}

	[Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true)]
	public void SetPlayerVoiceLevel(string playerName, int level)
	{
		_voiceLevels[playerName] = level;
	}

	private static int LevelToInt(float level, bool speaking)
	{
		if (!speaking || level <= 0.05f) return 0;
		if (level >= 0.66f) return 3;
		if (level >= 0.33f) return 2;
		return 1;
	}

	public async Task<bool> InitializeVoiceAsync(bool spatial = false)
	{
		SpatialAudio = spatial;
		_wrapper?.Call("initialize_voice_async", spatial);
		VoiceEnabled = true;
		EmitSignal(SignalName.VoiceConnected);
		await Task.CompletedTask;
		return true;
	}

	public void RegisterVoiceClient() => _wrapper?.Call("register_voice_client");
	public void UnregisterVoiceClient()
	{
		_wrapper?.Call("unregister_voice_client");
		VoiceEnabled = false;
		EmitSignal(SignalName.VoiceDisconnected);
	}
	public void SetSpatialAudio(bool enabled) { SpatialAudio = enabled; _wrapper?.Call("set_spatial_audio", enabled); }
	public void SetParticipantMuted(string userId, bool muted) => _wrapper?.Call("set_participant_muted", userId, muted);
	public void SetPushToTalk(bool enabled) => _wrapper?.Call("set_push_to_talk", enabled);
	public void SetVoiceVolume(float volume) => _wrapper?.Call("set_voice_volume", volume);
	public void SetVoiceChannel(string channel) => _wrapper?.Call("set_voice_channel", channel);
	public string[] GetInputDevices() => _wrapper?.Call("get_input_devices").AsStringArray() ?? Array.Empty<string>();
	public string[] GetOutputDevices() => _wrapper?.Call("get_output_devices").AsStringArray() ?? Array.Empty<string>();
	public void SetInputDevice(string device) => _wrapper?.Call("set_input_device", device);
	public void SetOutputDevice(string device) => _wrapper?.Call("set_output_device", device);
	public void SetMicVolume(float volume) => _wrapper?.Call("set_mic_volume", volume);
	public void SetMasterVolume(float volume) => _wrapper?.Call("set_master_volume", volume);
	public void SetNoiseCancellation(bool enabled) => _wrapper?.Call("set_noise_cancellation", enabled);

	private string MicLevelDots()
	{
		if (CurrentMicLevel >= 0.66f) return ".!!!";
		if (CurrentMicLevel >= 0.33f) return ".!!";
		return ".!";
	}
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
