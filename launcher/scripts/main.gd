extends Control

var CREATOR_PATH: String = ""

@onready var status: Label = $VBox/Status
@onready var server_list: ItemList = $VBox/ServerList

func _ready():
    CREATOR_PATH = ProjectSettings.globalize_path("res://../builds/GoScriptBuildCreator")
    $VBox/Create.pressed.connect(_on_create)
    $VBox/Refresh.pressed.connect(_on_refresh)
    server_list.item_activated.connect(_on_join)
    _on_refresh()

func _on_create():
    status.text = "Launching creator..."
    OS.create_process(CREATOR_PATH, [])

func _on_refresh():
    status.text = "Server browser: connect to a host IP manually for now."
    server_list.clear()
    server_list.add_item("localhost:25565 (local)")

func _on_join(idx: int):
    status.text = "Joining " + server_list.get_item_text(idx) + "..."
