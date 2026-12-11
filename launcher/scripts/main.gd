extends Control

const CLIENT_VERSION := "0.1.0"
const BUILDS_ROOT_RES := "res://../builds"

var CREATOR_PATH: String = ""
var BUILDS_ROOT: String = ""
var latest_available_version: String = CLIENT_VERSION
var update_dismissed: bool = false

@onready var status: Label = $VBox/Status
@onready var server_list: ItemList = $VBox/ServerList

func _ready() -> void:
	BUILDS_ROOT = ProjectSettings.globalize_path(BUILDS_ROOT_RES)
	CREATOR_PATH = _resolve_build_binary("GoScriptBuildCreator", CLIENT_VERSION)
	$VBox/Create.pressed.connect(_on_create)
	$VBox/Refresh.pressed.connect(_on_refresh)
	server_list.item_activated.connect(_on_join)
	_on_refresh()

func _on_create() -> void:
	var creator_bin: String = _resolve_build_binary("GoScriptBuildCreator", CLIENT_VERSION)
	if not FileAccess.file_exists(creator_bin):
		status.text = "Creator binary not found at: " + creator_bin
		return
	status.text = "Launching creator (" + CLIENT_VERSION + ")..."
	OS.create_process(creator_bin, [])

func _on_refresh() -> void:
	server_list.clear()
	var servers: Array = _load_server_entries()
	for item in servers:
		if not (item is Dictionary):
			continue
		var entry: Dictionary = item
		var host_str: String = str(entry.get("host", "127.0.0.1"))
		var port_num: int = int(entry.get("port", 25565))
		var ver_str: String = str(entry.get("version", CLIENT_VERSION))
		var label: String = "%s:%d [%s]" % [host_str, port_num, ver_str]
		var idx: int = server_list.add_item(label)
		server_list.set_item_metadata(idx, entry)

	_refresh_update_notice(servers)

func _on_join(idx: int) -> void:
	if idx < 0 or idx >= server_list.item_count:
		return
	var raw_meta: Variant = server_list.get_item_metadata(idx)
	var meta: Dictionary = raw_meta if raw_meta is Dictionary else {}
	var server_ver: String = str(meta.get("version", CLIENT_VERSION))
	var host: String = str(meta.get("host", "127.0.0.1"))
	var port: int = int(meta.get("port", 25565))

	if server_ver != CLIENT_VERSION:
		var versioned_client: String = _resolve_build_binary("GoScriptBuildClient", server_ver)
		if FileAccess.file_exists(versioned_client):
			status.text = "Version mismatch (client %s vs server %s) — launching matching build %s..." % [
				CLIENT_VERSION, server_ver, server_ver
			]
			OS.create_process(versioned_client, ["--connect", "%s:%d" % [host, port]])
			return
		status.text = "Notice: Version mismatch (client %s vs server %s). No local build for %s; connecting with %s anyway." % [
			CLIENT_VERSION, server_ver, server_ver, CLIENT_VERSION
		]
	else:
		status.text = "Joining %s:%d (v%s)..." % [host, port, CLIENT_VERSION]

	var default_client: String = _resolve_build_binary("GoScriptBuildClient", CLIENT_VERSION)
	if FileAccess.file_exists(default_client):
		OS.create_process(default_client, ["--connect", "%s:%d" % [host, port]])

func _load_server_entries() -> Array:
	return [
		{
			"name": "Local Host",
			"host": "127.0.0.1",
			"port": 25565,
			"version": CLIENT_VERSION,
		},
		{
			"name": "Test Mismatch Node",
			"host": "127.0.0.1",
			"port": 25566,
			"version": "0.2.0",
		},
	]

func _refresh_update_notice(servers: Array) -> void:
	latest_available_version = CLIENT_VERSION
	for item in servers:
		if not (item is Dictionary):
			continue
		var entry: Dictionary = item
		var v: String = str(entry.get("version", CLIENT_VERSION))
		if _compare_semver(v, latest_available_version) > 0:
			latest_available_version = v

	if _compare_semver(latest_available_version, CLIENT_VERSION) > 0 and not update_dismissed:
		status.text = "Update available: v%s (current v%s) — side-by-side installs supported. Double-click a server to join." % [
			latest_available_version, CLIENT_VERSION
		]
	else:
		status.text = "Ready (Client v%s) — %d server(s) listed." % [CLIENT_VERSION, servers.size()]

func _resolve_build_binary(base_name: String, version_str: String) -> String:
	var exe_name: String = base_name + (".exe" if OS.get_name() == "Windows" else "")
	var versioned_path: String = BUILDS_ROOT.path_join(version_str).path_join(exe_name)
	if FileAccess.file_exists(versioned_path):
		return versioned_path
	return BUILDS_ROOT.path_join(exe_name)

func _compare_semver(a: String, b: String) -> int:
	var pa: PackedStringArray = a.split(".")
	var pb: PackedStringArray = b.split(".")
	var count: int = max(pa.size(), pb.size())
	for i in range(count):
		var na: int = int(pa[i]) if i < pa.size() and pa[i].is_valid_int() else 0
		var nb: int = int(pb[i]) if i < pb.size() and pb[i].is_valid_int() else 0
		if na > nb:
			return 1
		if na < nb:
			return -1
	return 0
