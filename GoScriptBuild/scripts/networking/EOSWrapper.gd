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

	# Create device ID if needed
	var create_opts = EOS.Connect.CreateDeviceIdOptions.new()
	var create_req = EOS.Connect.ConnectInterface.create_device_id(create_opts)
	var create_ret = await create_req.completed
	if not EOS.is_success(create_ret.result_code):
		push_error("EOSWrapper: Failed to create device ID: %s" % EOS.result_str(create_ret.result_code))
		return false

	# Login with device ID
	var login_opts = EOS.Connect.LoginOptions.new()
	var creds = EOS.Connect.Credentials.new()
	creds.token = local_product_user_id
	creds.type = EOS.ExternalCredentialType.DeviceidAccessToken
	login_opts.credentials = creds

	var login_req = EOS.Connect.ConnectInterface.login(login_opts)
	var login_ret = await login_req.completed

	if login_ret.result_code == EOS.Result.InvalidUser:
		# User doesn't exist, create them
		var create_user_opts = EOS.Connect.CreateUserOptions.new()
		var create_user_req = EOS.Connect.ConnectInterface.create_user(create_user_opts)
		var create_user_ret = await create_user_req.completed
		if not EOS.is_success(create_user_ret.result_code):
			push_error("EOSWrapper: Failed to create user: %s" % EOS.result_str(create_user_ret.result_code))
			return false
		local_product_user_id = create_user_ret.local_user_id
	elif not EOS.is_success(login_ret.result_code):
		push_error("EOSWrapper: Login failed: %s" % EOS.result_str(login_ret.result_code))
		login_failed.emit(login_ret.result_code)
		return false
	else:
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

	var create_opts = EOS.Lobby.CreateLobbyOptions.new()
	var mod = EOS.Lobby.LobbyModification.new()
	mod.set_permission_level(EOS.Lobby.LobbyPermissionLevel.PublicAdvertised)
	mod.set_max_members(max_players)
	mod.set_invites_allowed(true)
	mod.set_allowed_platform_ids([0])
	mod.add_attribute("server_name", server_name, EOS.Lobby.LobbyAttributeVisibility.Public)
	mod.add_attribute("map", map_name, EOS.Lobby.LobbyAttributeVisibility.Public)
	mod.add_attribute("genre", genre, EOS.Lobby.LobbyAttributeVisibility.Public)
	mod.add_attribute("player_count", "0", EOS.Lobby.LobbyAttributeVisibility.Public)
	mod.add_attribute("max_players", str(max_players), EOS.Lobby.LobbyAttributeVisibility.Public)
	mod.add_attribute("host_id", local_product_user_id, EOS.Lobby.LobbyAttributeVisibility.Public)
	create_opts.lobby_modification = mod

	var create_req = EOS.Lobby.LobbyInterface.create_lobby(create_opts)
	var create_ret = await create_req.completed

	if not EOS.is_success(create_ret.result_code):
		push_error("EOSWrapper: Failed to create lobby: %s" % EOS.result_str(create_ret.result_code))
		return false

	current_lobby_id = create_ret.lobby_id
	is_host = true

	# Set initial player count
	await update_lobby_attribute("player_count", "1")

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
	var search = EOS.Lobby.LobbyInterface.create_lobby_search(search_opts)
	search.set_max_results(max_results)
	search.set_parameter("server_name", "", EOS.Lobby.ComparisonOp.Exists)
	search.set_parameter("map", "", EOS.Lobby.ComparisonOp.Exists)
	search.set_parameter("genre", "", EOS.Lobby.ComparisonOp.Exists)

	var find_req = search.find()
	var find_ret = await find_req.completed

	if not EOS.is_success(find_ret.result_code):
		push_error("EOSWrapper: Failed to search lobbies: %s" % EOS.result_str(find_ret.result_code))
		return lobbies

	var count = search.get_search_result_count()
	print("EOSWrapper: Found %d lobbies" % count)

	for i in range(count):
		var copy_ret = search.copy_search_result_by_index(i)
		var details = copy_ret.lobby_details
		if details == null:
			continue

		var info = details.copy_info()
		var lobby_info = {
			"lobby_id": info.lobby_details.lobby_id,
			"owner_user_id": info.lobby_details.lobby_owner_user_id,
			"max_members": info.lobby_details.max_members,
			"available_slots": info.lobby_details.available_slots,
			"server_name": _get_lobby_attribute(details, "server_name", "Unknown"),
			"map_name": _get_lobby_attribute(details, "map", "Unknown"),
			"genre": _get_lobby_attribute(details, "genre", "Unknown"),
			"player_count": int(_get_lobby_attribute(details, "player_count", "0")),
			"max_players": int(_get_lobby_attribute(details, "max_players", str(max_results))),
			"has_slot": False,
		}
		lobby_info["has_slot"] = lobby_info["player_count"] < lobby_info["max_players"]
		lobbies.append(lobby_info)

	lobby_list_updated.emit(lobbies)
	return lobbies

## Join a lobby by ID
func join_lobby_async(lobby_id: String) -> bool:
	if not platform_ready_bool:
		push_error("EOSWrapper: EOS platform not ready.")
		return false

	var join_opts = EOS.Lobby.JoinLobbyOptions.new()
	join_opts.lobby_id = lobby_id

	var join_req = EOS.Lobby.LobbyInterface.join_lobby(join_opts)
	var join_ret = await join_req.completed

	if not EOS.is_success(join_ret.result_code):
		push_error("EOSWrapper: Failed to join lobby %s: %s" % [lobby_id, EOS.result_str(join_ret.result_code)])
		return false

	current_lobby_id = lobby_id
	is_host = false

	# Update player count
	var count = _get_player_count_in_lobby(lobby_id)
	await update_lobby_member_attribute("player_count", str(count))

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
	var leave_ret = await leave_req.completed

	if EOS.is_success(leave_ret.result_code):
		print("EOSWrapper: Left lobby %s" % current_lobby_id)
		current_lobby_id = ""
		is_host = false
		return true

	push_error("EOSWrapper: Failed to leave lobby: %s" % EOS.result_str(leave_ret.result_code))
	return false

## Initialize P2P (host or client)
func initialize_p2p_async(is_server: bool = false) -> bool:
	if not platform_ready_bool:
		push_error("EOSWrapper: EOS platform not ready.")
		return false

	is_host = is_server

	# Allow relays for NAT traversal
	var relay_opts = EOS.P2P.SetRelayControlOptions.new()
	relay_opts.relay_control = EOS.P2P.RelayControl.AllowRelays
	var relay_result = EOS.P2P.P2PInterface.set_relay_control(relay_opts)
	if not EOS.is_success(relay_result):
		push_error("EOSWrapper: Failed to set relay control: %s" % relay_result)
		return false

	# Set packet queue size
	var queue_opts = EOS.P2P.SetPacketQueueSizeOptions.new()
	queue_opts.incoming_packet_queue_max_size_bytes = 1024 * 1024
	queue_opts.outgoing_packet_queue_max_size_bytes = 1024 * 1024
	EOS.P2P.P2PInterface.set_packet_queue_size(queue_opts)

	# Set port range
	var port_opts = EOS.P2P.SetPortRangeOptions.new()
	port_opts.port = 24221
	port_opts.max_additional_ports_to_try = 100
	EOS.P2P.P2PInterface.set_port_range(port_opts)

	print("EOSWrapper: P2P initialized as %s" % ["client", "server"][is_server.to_int()])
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

		var packet_data = buffer[:bytes_read]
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

func update_lobby_attribute(key: String, value: String) -> bool:
	if current_lobby_id == "":
		return false

	var mod_opts = EOS.Lobby.UpdateLobbyModificationOptions.new()
	mod_opts.local_user_id = local_product_user_id
	mod_opts.lobby_id = current_lobby_id

	var mod_ret = EOS.Lobby.LobbyInterface.update_lobby_modification(mod_opts)
	var mod_handle = mod_ret.lobby_modification
	if mod_handle == null:
		return false

	mod_handle.add_attribute(key, value, EOS.Lobby.LobbyAttributeVisibility.Public)

	var update_opts = EOS.Lobby.UpdateLobbyOptions.new()
	update_opts.lobby_modification = mod_handle

	var update_req = EOS.Lobby.LobbyInterface.update_lobby(update_opts)
	var update_ret = await update_req.completed
	return EOS.is_success(update_ret.result_code)

func update_lobby_member_attribute(key: String, value: String) -> bool:
	if current_lobby_id == "":
		return false

	var mod_opts = EOS.Lobby.UpdateLobbyModificationOptions.new()
	mod_opts.local_user_id = local_product_user_id
	mod_opts.lobby_id = current_lobby_id

	var mod_ret = EOS.Lobby.LobbyInterface.update_lobby_modification(mod_opts)
	var mod_handle = mod_ret.lobby_modification
	if mod_handle == null:
		return false

	mod_handle.add_member_attribute(key, value, EOS.Lobby.LobbyAttributeVisibility.Public)

	var update_opts = EOS.Lobby.UpdateLobbyOptions.new()
	update_opts.lobby_modification = mod_handle

	var update_req = EOS.Lobby.LobbyInterface.update_lobby(update_opts)
	var update_ret = await update_req.completed
	return EOS.is_success(update_ret.result_code)

func _get_player_count_in_lobby(lobby_id: String) -> int:
	# Simplified - count members from lobby details
	return 1

func _get_lobby_attribute(details: EOS.Lobby.LobbyDetails, key: String, default_value: String) -> String:
	var attr_ret = details.copy_attribute_by_key(key)
	if attr_ret.attribute != null:
		var val = attr_ret.attribute.data.value
		if val != null:
			return str(val)
	return default_value
