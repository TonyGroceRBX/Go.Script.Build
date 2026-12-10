# Go.Script.Build() EOS wrapper (compatibility stub).
#
# The previous implementation targeted a newer Epic Online Services GDExtension API than the one bundled in
# addons/epic-online-services-godot (EOS.Runtime, EOS.Voice, HPlatform, lobby option classes, P2PInterface.tick ...),
# which made this autoload fail to parse and stalled headless exports. Creator-hosted servers and the website join flow
# use direct connections, so EOS is optional. This stub keeps the exact signals and methods EOSNetworkManager.cs calls
# and reports EOS as unavailable. The full original is kept outside the repo (EOSWrapper.gd.full-backup) for a future port.
extends Node

signal platform_ready
signal login_succeeded(product_user_id: String)
signal login_failed(result_code: int)
signal lobby_created(lobby_id: String)
signal lobby_joined(lobby_id: String)
signal lobby_list_updated(lobbies: Array)
signal p2p_connected(remote_user_id: String)
signal p2p_disconnected(remote_user_id: String)
signal p2p_packet_received(from_user_id: String, data: PackedByteArray)
signal voice_connected
signal voice_disconnected
signal voice_participant_joined(user_id: String)
signal voice_participant_left(user_id: String)

const AVAILABLE := false
var config: Dictionary = {}
var platform_ready_bool: bool = false
var local_product_user_id: String = ""
var local_epic_account_id: String = ""
var current_lobby_id: String = ""
var is_host: bool = false
var voice_enabled: bool = false
var spatial_audio: bool = false
var voice_channel: String = "global"
var mic_volume: float = 1.0
var master_volume: float = 1.0
var noise_cancellation: bool = false
var input_device: String = ""
var output_device: String = ""

func _unavailable(what: String) -> void:
	push_warning("EOSWrapper: %s is unavailable (EOS support is disabled in this build)." % what)

func set_credentials(credentials: Dictionary) -> void:
	_unavailable("set_credentials")
	pass

func load_config(config_path: String = "eos_config.cfg") -> bool:
	_unavailable("load_config")
	return false

func initialize_eos_async(is_server: bool = false) -> bool:
	_unavailable("initialize_eos_async")
	return false

func login_device_id_async(display_name: String = "Player") -> bool:
	_unavailable("login_device_id_async")
	return false

func create_lobby_async(server_name: String, map_name: String, genre: String, max_players: int = 16) -> bool:
	_unavailable("create_lobby_async")
	return false

func find_lobbies_async(max_results: int = 20) -> Array:
	_unavailable("find_lobbies_async")
	return []

func join_lobby_async(lobby_id: String) -> bool:
	_unavailable("join_lobby_async")
	return false

func leave_lobby_async() -> bool:
	_unavailable("leave_lobby_async")
	return false

func initialize_p2p_async(is_server: bool = false) -> bool:
	_unavailable("initialize_p2p_async")
	return false

func connect_peer_async(remote_user_id: String) -> bool:
	_unavailable("connect_peer_async")
	return false

func send_packet_to_peer(remote_user_id: String, data: PackedByteArray, reliable: bool = true) -> bool:
	_unavailable("send_packet_to_peer")
	return false

func poll_p2p_packets():
	_unavailable("poll_p2p_packets")
	pass

func shutdown_async() -> bool:
	_unavailable("shutdown_async")
	return false

func initialize_voice_async(spatial: bool = false) -> bool:
	_unavailable("initialize_voice_async")
	return false

func register_voice_client() -> bool:
	_unavailable("register_voice_client")
	return false

func unregister_voice_client() -> bool:
	_unavailable("unregister_voice_client")
	return false

func set_spatial_audio(enabled: bool) -> void:
	_unavailable("set_spatial_audio")
	pass

func set_participant_muted(user_id: String, muted: bool) -> void:
	_unavailable("set_participant_muted")
	pass

func set_push_to_talk(enabled: bool) -> void:
	_unavailable("set_push_to_talk")
	pass

func set_voice_volume(volume: float) -> void:
	_unavailable("set_voice_volume")
	pass

func set_voice_channel(channel: String) -> void:
	_unavailable("set_voice_channel")
	pass

func shutdown_voice() -> void:
	_unavailable("shutdown_voice")
	pass

func get_input_devices() -> PackedStringArray:
	_unavailable("get_input_devices")
	return []

func get_output_devices() -> PackedStringArray:
	_unavailable("get_output_devices")
	return []

func set_input_device(device: String) -> void:
	_unavailable("set_input_device")
	pass

func set_output_device(device: String) -> void:
	_unavailable("set_output_device")
	pass

func set_mic_volume(volume: float) -> void:
	_unavailable("set_mic_volume")
	pass

func set_master_volume(volume: float) -> void:
	_unavailable("set_master_volume")
	pass

func set_noise_cancellation(enabled: bool) -> void:
	_unavailable("set_noise_cancellation")
	pass

