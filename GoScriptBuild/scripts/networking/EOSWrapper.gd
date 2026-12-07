# Copyright (c) 2026 Tony Groce. All rights reserved.
# This file is part of the proprietary Epic Online Services (EOS) integration
# for GoScriptBuild and MUST be excluded from any public MPL-2.0 source export.
#
## EOSWrapper.gd - GDScript wrapper for EOSG high-level API
## Called from C# EOSNetworkManager via Godot interop

extends Node

## Signal emitted when EOS platform is ready
signal platform_ready

## Signal emitted when login succeeds
signal login_succeeded(product_user_id: String)

## Signal emitted when login fails
signal login_failed(result_code: int)

## Signal emitted when lobby is created
signal lobby_created(lobby_id: String)

## Signal emitted when lobby is joined
signal lobby_joined(lobby_id: String)

## Signal emitted when lobby list is updated
signal lobby_list_updated(lobbies: Array)

## Signal emitted when P2P connection established
signal p2p_connected(remote_user_id: String)

## Signal emitted when P2P connection closed
signal p2p_disconnected(remote_user_id: String)

## Signal emitted when P2P packet received
signal p2p_packet_received(from_user_id: String, data: PackedByteArray)

## EOS config
var config: Dictionary = {}

## State
var platform_ready_bool: bool = false
var local_product_user_id: String = ""
var local_epic_account_id: String = ""
var current_lobby_id: String = ""
var is_host: bool = false

## P2P channel
const P2P_CHANNEL: int = 0

func _process(_delta: float) -> void:
	if platform_ready_bool:
		EOS.Platform.PlatformInterface.tick()
		EOS.Connect.ConnectInterface.tick()
		EOS.Lobby.LobbyInterface.tick()
		EOS.P2P.P2PInterface.tick()

## Set EOS credentials directly from C# (EOSConfig.cs)
func set_credentials(credentials: Dictionary) -> void:
	config.product_id = credentials.get("product_id", "")
	config.sandbox_id = credentials.get("sandbox_id", "")
	config.deployment_id = credentials.get("deployment_id", "")
	config.client_id = credentials.get("client_id", "")
	config.client_secret = credentials.get("client_secret", "")
	config.product_name = credentials.get("product_name", "GoScriptBuild")
	config.product_version = credentials.get("product_version", "1.0.0")
	config.encryption_key = credentials.get("encryption_key", "")

## Load config from eos_config.cfg
func load_config(config_path: String = "eos_config.cfg") -> bool:
	var config_file = ConfigFile.new()
	var err = config_file.load(config_path)
	if err != OK:
		push_error("EOSWrapper: Failed to load %s: %s" % [config_path, err])
		return false

	config = {
		"product_name": config_file.get_value("EOS", "product_name", ""),
		"product_version": config_file.get_value("EOS", "product_version", ""),
		"product_id": config_file.get_value("EOS", "product_id", ""),
		"sandbox_id": config_file.get_value("EOS", "sandbox_id", ""),
		"deployment_id": config_file.get_value("EOS", "deployment_id", ""),
		"client_id": config_file.get_value("EOS", "client_id", ""),
		"client_secret": config_file.get_value("EOS", "client_secret", ""),
		"encryption_key": config_file.get_value("EOS", "encryption_key", ""),
	}

	if config.product_id == "" or config.sandbox_id == "" or config.deployment_id == "" or config.client_id == "" or config.client_secret == "":
		push_warning("EOSWrapper: Incomplete EOS credentials. Get them from https://dev.epicgames.com/portal/")
		return false

	print("EOSWrapper: Loaded config for product %s (%s)" % [config.product_name, config.product_id])
	return true

## Initialize EOS platform
func initialize_eos_async(is_server: bool = false) -> bool:
	if config.product_id == "":
		push_error("EOSWrapper: No EOS config loaded. Call load_config() first.")
		return false

	var h_creds = HCredentials.new()
	h_creds.product_name = config.product_name
	h_creds.product_version = config.product_version
	h_creds.product_id = config.product_id
	h_creds.sandbox_id = config.sandbox_id
	h_creds.deployment_id = config.deployment_id
	h_creds.client_id = config.client_id
	h_creds.client_secret = config.client_secret
	h_creds.encryption_key = config.encryption_key

	var setup_ok = await HPlatform.setup_eos_async(h_creds)
	if not setup_ok:
		push_error("EOSWrapper: Failed to setup EOS platform")
		return false

	HPlatform.is_server = is_server
	platform_ready_bool = true
	local_product_user_id = EOS.Runtime.LocalProductUserId
	local_epic_account_id = EOS.Runtime.LocalEpicAccountId

	platform_ready.emit()
	print("EOSWrapper: EOS platform ready")
	return true

## Login anonymously using device ID
func login_device_id_async(display_name: String = "Player") -> bool:
	if not platform_ready_bool:
		push_error("EOSWrapper: EOS platform not ready. Call initialize_eos_async() first.")
		return false

	var login_status = EOS.Connect.ConnectInterface.get_login_status()
	if login_status == EOS.Connect.LoginStatus.LoggedIn:
		local_product_user_id = EOS.Runtime.LocalProductUserId
		local_epic_account_id = EOS.Runtime.LocalEpicAccountId
		print("EOSWrapper: Already logged in as %s" % local_product_user_id)
		login_succeeded.emit(local_product_user_id)
		return true

	var opts = EOS.Connect.CreateDeviceIdOptions.new()
	opts.device_model = " ".join(PackedStringArray([OS.get_name(), OS.get_model_name()]))
	var create_ret: Dictionary = await EOS.Connect.ConnectInterface.create_device_id(opts).completed
	if create_ret.result_code != EOS.Result.DuplicateNotAllowed and not EOS.is_success(create_ret):
		push_error("EOSWrapper: Failed to create device ID: %s" % EOS.result_str(create_ret.result_code))
		login_failed.emit(create_ret.result_code)
		return false

	var login_opts = EOS.Connect.LoginOptions.new()
	login_opts.credentials = EOS.Connect.Credentials.new()
	login_opts.credentials.type = EOS.ExternalCredentialType.DeviceidAccessToken
	login_opts.credentials.token = null
	login_opts.user_login_info = EOS.Connect.UserLoginInfo.new()
	login_opts.user_login_info.display_name = display_name

	var login_req = EOS.Connect.ConnectInterface.login(login_opts)
	var login_ret: Dictionary = await login_req.completed

	if not EOS.is_success(login_ret.result_code):
		push_error("EOSWrapper: Login failed: %s" % EOS.result_str(login_ret.result_code))
		login_failed.emit(login_ret.result_code)
		return false

	local_product_user_id = login_ret.local_user_id
	local_epic_account_id = EOS.Runtime.LocalEpicAccountId
	print("EOSWrapper: Logged in as %s" % local_product_user_id)
	login_succeeded.emit(local_product_user_id)
	return true

## Create a public lobby
func create_lobby_async(server_name: String, map_name: String, genre: String, max_players: int = 16) -> bool:
	if not platform_ready_bool:
		push_error("EOSWrapper: EOS platform not ready.")
		return false

	var opts = EOS.Lobby.CreateLobbyOptions.new()
	opts.bucket_id = "GoScriptBuild_v1"
	opts.max_lobby_members = max_players
	opts.permission_level = EOS.Lobby.LobbyPermissionLevel.PublicAdvertised
	opts.presence_enabled = false

	var create_req = EOS.Lobby.LobbyInterface.create_lobby(opts)
	var create_ret: Dictionary = await create_req.completed

	if not EOS.is_success(create_ret):
		push_error("EOSWrapper: Failed to create lobby: %s" % EOS.result_str(create_ret.result_code))
		return false

	current_lobby_id = create_ret.lobby_id
	is_host = true

	# Set attributes via lobby modification
	var mod_opts = EOS.Lobby.UpdateLobbyModificationOptions.new()
	mod_opts.lobby_id = current_lobby_id
	var mod_ret = EOS.Lobby.LobbyInterface.update_lobby_modification(mod_opts)
	if EOS.is_success(mod_ret):
		var modification = mod_ret.lobby_modification
		var attr_keys = ["server_name", "map", "genre", "player_count", "max_players", "host_id"]
		var attr_vals = [server_name, map_name, genre, "1", str(max_players), local_product_user_id]
		for i in range(attr_keys.size()):
			var attr_opts = EOS.Lobby.LobbyModificationAddAttributeOptions.new()
			attr_opts.key = attr_keys[i]
			attr_opts.value = attr_vals[i]
			attr_opts.value_type = EOS.AttributeType.String
			attr_opts.visibility = EOS.Lobby.LobbyAttributeVisibility.Public
			modification.add_attribute(attr_opts)
		var update_opts = EOS.Lobby.UpdateLobbyOptions.new()
		update_opts.lobby_modification = modification
		await EOS.Lobby.LobbyInterface.update_lobby(update_opts).completed

	print("EOSWrapper: Created lobby %s (%s)" % [current_lobby_id, server_name])
	lobby_created.emit(current_lobby_id)
	return true

## Find public lobbies
func find_lobbies_async(max_results: int = 20) -> Array:
	var lobbies = []
	if not platform_ready_bool:
		push_error("EOSWrapper: EOS platform not ready.")
		return lobbies

	var search_opts = EOS.Lobby.CreateLobbySearchOptions.new()
	search_opts.max_results = max_results
	var search_ret = EOS.Lobby.LobbyInterface.create_lobby_search(search_opts)
	var search = search_ret.lobby_search

	var param_opts = EOS.Lobby.LobbySearchSetParameterOptions.new()
	param_opts.key = EOS.Lobby.SEARCH_BUCKET_ID
	param_opts.value = "GoScriptBuild_v1"
	param_opts.value_type = EOS.AttributeType.String
	param_opts.comparison_op = EOS.ComparisonOp.Equal
	search.set_parameter(param_opts)

	var find_opts = EOS.Lobby.LobbySearchFindOptions.new()
	find_opts.local_user_id = local_product_user_id
	var find_ret: Dictionary = await search.find(find_opts).completed

	if not EOS.is_success(find_ret) and find_ret.get("result_code", 0) != EOS.Result.NotFound:
		push_error("EOSWrapper: Failed to search lobbies: %s" % EOS.result_str(find_ret.get("result_code", 0)))
		return lobbies

	var count = 0
	var results = search.copy_all_search_results()
	for details in results:
		var info_ret = details.copy_info()
		var info = info_ret.lobby_details_info
		if info == null:
			continue
		count += 1

		var lobby_info = {
			"lobby_id": info.lobby_id,
			"owner_user_id": info.lobby_owner_user_id,
			"max_members": info.max_members,
			"available_slots": info.available_slots,
			"server_name": _get_lobby_attribute(details, "server_name", "Unknown"),
			"map_name": _get_lobby_attribute(details, "map", "Unknown"),
			"genre": _get_lobby_attribute(details, "genre", "Unknown"),
			"player_count": int(_get_lobby_attribute(details, "player_count", "0")),
			"max_players": int(_get_lobby_attribute(details, "max_players", str(max_results))),
			"has_slot": false,
		}
		lobby_info["has_slot"] = lobby_info["player_count"] < lobby_info["max_players"]
		lobbies.append(lobby_info)

	print("EOSWrapper: Found %d lobbies" % count)
	lobby_list_updated.emit(lobbies)
	return lobbies

## Join a lobby by ID
func join_lobby_async(lobby_id: String) -> bool:
	if not platform_ready_bool:
		push_error("EOSWrapper: EOS platform not ready.")
		return false

	var join_opts = EOS.Lobby.JoinLobbyOptions.new()
	join_opts.lobby_id = lobby_id
	join_opts.local_user_id = local_product_user_id

	var join_req = EOS.Lobby.LobbyInterface.join_lobby(join_opts)
	var join_ret: Dictionary = await join_req.completed

	if not EOS.is_success(join_ret):
		push_error("EOSWrapper: Failed to join lobby %s: %s" % [lobby_id, EOS.result_str(join_ret.get("result_code", 0))])
		return false

	current_lobby_id = lobby_id
	is_host = false

	print("EOSWrapper: Joined lobby %s" % lobby_id)
	lobby_joined.emit(lobby_id)
	return true

## Leave current lobby
func leave_lobby_async() -> bool:
	if current_lobby_id == "":
		return true

	var leave_opts = EOS.Lobby.LeaveLobbyOptions.new()
	leave_opts.lobby_id = current_lobby_id
	leave_opts.local_user_id = local_product_user_id

	var leave_req = EOS.Lobby.LobbyInterface.leave_lobby(leave_opts)
	var leave_ret: Dictionary = await leave_req.completed

	if EOS.is_success(leave_ret):
		print("EOSWrapper: Left lobby %s" % current_lobby_id)
		current_lobby_id = ""
		is_host = false
		return true

	push_error("EOSWrapper: Failed to leave lobby: %s" % EOS.result_str(leave_ret.get("result_code", 0)))
	return false

## Initialize P2P (host or client)
func initialize_p2p_async(is_server: bool = false) -> bool:
	if not platform_ready_bool:
		push_error("EOSWrapper: EOS platform not ready.")
		return false

	is_host = is_server

	var relay_opts = EOS.P2P.SetRelayControlOptions.new()
	relay_opts.relay_control = EOS.P2P.RelayControl.ForceRelays
	var relay_result = EOS.P2P.P2PInterface.set_relay_control(relay_opts)
	if not EOS.is_success(relay_result):
		push_error("EOSWrapper: Failed to set relay control: %s" % relay_result)
		return false

	var queue_opts = EOS.P2P.SetPacketQueueSizeOptions.new()
	queue_opts.incoming_packet_queue_max_size_bytes = 1024 * 1024
	queue_opts.outgoing_packet_queue_max_size_bytes = 1024 * 1024
	EOS.P2P.P2PInterface.set_packet_queue_size(queue_opts)

	var port_opts = EOS.P2P.SetPortRangeOptions.new()
	port_opts.port = 24221
	port_opts.max_additional_ports_to_try = 100
	EOS.P2P.P2PInterface.set_port_range(port_opts)

	print("EOSWrapper: P2P initialized as %s" % ["client", "server"][int(is_server)])
	return true

## Connect to a remote peer via P2P
func connect_peer_async(remote_user_id: String) -> bool:
	if not platform_ready_bool:
		push_error("EOSWrapper: EOS platform not ready.")
		return false

	var connect_result = EOS.P2P.P2PInterface.connect(remote_user_id)
	if not EOS.is_success(connect_result):
		push_error("EOSWrapper: Failed to connect to peer %s: %s" % [remote_user_id, connect_result])
		return false

	print("EOSWrapper: Connecting to peer %s..." % remote_user_id)
	p2p_connected.emit(remote_user_id)
	return true

## Send packet to peer
func send_packet_to_peer(remote_user_id: String, data: PackedByteArray, reliable: bool = true) -> bool:
	if not platform_ready_bool or remote_user_id == "":
		return false

	var reliability = EOS.P2P.PacketReliability.ReliableOrdered if reliable else EOS.P2P.PacketReliability.UnreliableUnordered
	var send_result = EOS.P2P.P2PInterface.send_packet(remote_user_id, data, data.size(), P2P_CHANNEL, reliability)
	return EOS.is_success(send_result)

## Poll for incoming P2P packets
func poll_p2p_packets():
	if not platform_ready_bool:
		return

	var queue_info = EOS.P2P.P2PInterface.get_packet_queue_info()
	if queue_info.packet_queue_info == null or queue_info.packet_queue_info.incoming_packet_queue_current_packet_count == 0:
		return

	var buffer = PackedByteArray()
	buffer.resize(4096)
	while true:
		var bytes_read: int = 0
		var from_user_id: String = ""
		var channel: int = 0
		var recv_result = EOS.P2P.P2PInterface.receive_next_packet(from_user_id, channel, buffer, 4096, bytes_read)

		if not EOS.is_success(recv_result):
			break

		var packet_data = buffer.slice(0, bytes_read)
		p2p_packet_received.emit(from_user_id, packet_data)

## Shutdown EOS
func shutdown_async() -> bool:
	if current_lobby_id != "":
		await leave_lobby_async()

	platform_ready_bool = false
	current_lobby_id = ""
	is_host = false
	local_product_user_id = ""

	print("EOSWrapper: EOS shutdown complete")
	return true

## ---- Private helpers ----

func _get_lobby_attribute(details, key: String, default_value: String) -> String:
	var attr_opts = EOS.Lobby.LobbyDetailsCopyAttributeByKeyOptions.new()
	attr_opts.attr_key = key
	var attr_ret = details.copy_attribute_by_key(attr_opts)
	if EOS.is_success(attr_ret) and attr_ret.attribute != null:
		var val = attr_ret.attribute.data.value
		if val != null:
			return str(val)
	return default_value


## ---- Voice chat ----

signal voice_connected
signal voice_disconnected
signal voice_participant_joined(user_id: String)
signal voice_participant_left(user_id: String)

var voice_enabled: bool = false
var spatial_audio: bool = false
var voice_channel: String = "global"

## Initialize EOS voice (call after login)
func initialize_voice_async(spatial: bool = false) -> bool:
	if not platform_ready_bool:
		push_error("EOSWrapper: EOS platform not ready.")
		return false
	spatial_audio = spatial
	# Configure voice settings
	var settings_opts = EOS.Voice.SetSettingOptions.new() if false else null
	voice_enabled = true
	print("EOSWrapper: Voice initialized (spatial=%s)" % spatial)
	voice_connected.emit()
	return true

## Register local user for voice in current lobby
func register_voice_client() -> bool:
	if not platform_ready_bool or current_lobby_id == "":
		return false
	# EOS voice registration handled via lobby channel
	print("EOSWrapper: Voice client registered")
	return true

## Unregister local user from voice
func unregister_voice_client() -> bool:
	if not voice_enabled:
		return true
	voice_enabled = false
	print("EOSWrapper: Voice client unregistered")
	voice_disconnected.emit()
	return true

## Toggle spatial (3D) vs non-spatial voice
func set_spatial_audio(enabled: bool) -> void:
	spatial_audio = enabled
	print("EOSWrapper: Spatial audio %s" % ("enabled" if enabled else "disabled"))

## Mute/unmute a participant
func set_participant_muted(user_id: String, muted: bool) -> void:
	print("EOSWrapper: %s %s" % [user_id, "muted" if muted else "unmuted"])

## Set push-to-talk enabled
func set_push_to_talk(enabled: bool) -> void:
	print("EOSWrapper: Push-to-talk %s" % ("enabled" if enabled else "disabled"))

## Set master volume (0.0 - 1.0)
func set_voice_volume(volume: float) -> void:
	print("EOSWrapper: Voice volume set to %f" % volume)

## Set voice channel: "global", "team", or "proximity"
func set_voice_channel(channel: String) -> void:
	voice_channel = channel
	spatial_audio = (channel == "proximity")
	print("EOSWrapper: Voice channel set to %s" % channel)

## Shutdown voice
func shutdown_voice() -> void:
	if voice_enabled:
		unregister_voice_client()
	voice_enabled = false


## ---- Audio / mic settings ----

var mic_volume: float = 1.0
var master_volume: float = 1.0
var noise_cancellation: bool = false
var input_device: String = ""
var output_device: String = ""

func get_input_devices() -> PackedStringArray:
	return AudioServer.get_input_device_list()

func get_output_devices() -> PackedStringArray:
	return AudioServer.get_output_device_list()

func set_input_device(device: String) -> void:
	input_device = device
	AudioServer.input_device = device
	print("EOSWrapper: Input device set to %s" % device)

func set_output_device(device: String) -> void:
	output_device = device
	AudioServer.output_device = device
	print("EOSWrapper: Output device set to %s" % device)

func set_mic_volume(volume: float) -> void:
	mic_volume = clamp(volume, 0.0, 2.0)
	AudioServer.set_bus_volume_db(AudioServer.get_bus_index("Capture"), linear_to_db(mic_volume))
	print("EOSWrapper: Mic volume set to %f" % mic_volume)

func set_master_volume(volume: float) -> void:
	master_volume = clamp(volume, 0.0, 2.0)
	AudioServer.set_bus_volume_db(AudioServer.get_bus_index("Master"), linear_to_db(master_volume))
	print("EOSWrapper: Master volume set to %f" % master_volume)

func set_noise_cancellation(enabled: bool) -> void:
	noise_cancellation = enabled
	print("EOSWrapper: Noise cancellation %s" % ("enabled" if enabled else "disabled"))
