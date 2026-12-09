extends Node

func _ready():
    var glb = load("res://assets/goscriptbuild/avatar/gsb_rigged_avatar.glb")
    print("=== GLB RESOURCE TYPE: ", glb.get_class())
    
    # Try to instance it
    var inst = glb.instantiate()
    if inst != null:
        add_child(inst)
        print("=== INSTANTIATED CHILDREN:")
        print_children_recursive(inst, 0)
    
    # Find AnimationPlayer
    var players = get_tree().get_nodes_in_group("__animation_players__") if false else []
    
    # Search for AnimationPlayer nodes
    var anim_players = []
    find_animation_players(inst, anim_players)
    print("=== FOUND ANIMATION PLAYERS: ", anim_players.size())
    for ap in anim_players:
        print("  AnimationPlayer: ", ap.name)
        var names = ap.get_animation_list()
        print("  Animation count: ", names.size())
        for name in names:
            var anim = ap.get_animation(name)
            print("    - ", name, " (length=", anim.length, ", loop=", anim.loop_mode, ")")
    
    # Search for Skeleton3D
    var skeletons = []
    find_skeletons(inst, skeletons)
    print("=== FOUND SKELETONS: ", skeletons.size())
    for sk in skeletons:
        print("  Skeleton3D: ", sk.name)
        print("  Bone count: ", sk.get_bone_count())
        for i in range(sk.get_bone_count()):
            print("    bone[", i, "] = ", sk.get_bone_name(i), " parent=", sk.get_bone_parent(i))
    
    # Search for MeshInstance3D
    var meshes = []
    find_meshes(inst, meshes)
    print("=== FOUND MESHES: ", meshes.size())
    for m in meshes:
        print("  MeshInstance3D: ", m.name, " mesh=", m.mesh.get_name() if m.mesh != null else "null")
    
    get_tree().quit()

func find_animation_players(node, arr):
    if node is AnimationPlayer:
        arr.append(node)
    for child in node.get_children():
        find_animation_players(child, arr)

func find_skeletons(node, arr):
    if node is Skeleton3D:
        arr.append(node)
    for child in node.get_children():
        find_skeletons(child, arr)

func find_meshes(node, arr):
    if node is MeshInstance3D:
        arr.append(node)
    for child in node.get_children():
        find_meshes(child, arr)

func print_children_recursive(node, depth):
    var indent = "  " * depth
    print(indent + node.name + " (" + node.get_class() + ")")
    for child in node.get_children():
        print_children_recursive(child, depth + 1)
