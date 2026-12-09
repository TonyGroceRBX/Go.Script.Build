extends Node

func _ready():
	var avatar_dir = "res://assets/goscriptbuild/avatar/"
	
	var parts = {
		"Head.tres": "bottom_center_neck",
		"Torso.tres": "center",
		"LeftArm.tres": "top_shoulder",
		"RightArm.tres": "top_shoulder",
		"LeftLeg.tres": "top_hip",
		"RightLeg.tres": "top_hip",
		"claw_thumb.tres": "top_wrist",
		"claw_gripper.tres": "top_wrist",
		"claw_thumb_r.tres": "top_wrist",
		"claw_gripper_r.tres": "top_wrist",
	}
	
	for fname in parts.keys():
		var mode = parts[fname]
		var path = avatar_dir + fname
		var mesh = load(path) as ArrayMesh
		if mesh == null:
			print("FAILED to load ", path)
			continue
			
		var mdt = MeshDataTool.new()
		mdt.create_from_surface(mesh, 0)
		
		var vertex_count = mdt.get_vertex_count()
		var min_v = Vector3(1e9, 1e9, 1e9)
		var max_v = Vector3(-1e9, -1e9, -1e9)
		for i in range(vertex_count):
			var v = mdt.get_vertex(i)
			min_v = min_v.min(v)
			max_v = max_v.max(v)
		var center = (min_v + max_v) / 2
		
		var pivot = Vector3.ZERO
		match mode:
			"bottom_center_neck":
				pivot = Vector3(center.x, min_v.y, center.z)
			"center":
				pivot = center
			"top_shoulder":
				pivot = Vector3(center.x, max_v.y, center.z)
			"top_hip":
				pivot = Vector3(center.x, max_v.y, center.z)
			"top_wrist":
				pivot = Vector3(center.x, max_v.y, center.z)
		
		for i in range(vertex_count):
			mdt.set_vertex(i, mdt.get_vertex(i) - pivot)
		
		mdt.commit_to_surface(mesh)
		ResourceSaver.save(path, mesh, ResourceSaver.FLAG_COMPRESS)
		print("Re-centered ", fname, " mode=", mode, " pivot=", pivot)
	
	print("DONE recentering all avatar meshes")
	get_tree().quit()
