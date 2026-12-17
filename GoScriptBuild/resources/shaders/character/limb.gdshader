shader_type spatial;
render_mode cull_disabled, diffuse_burley, specular_schlick_ggx, blend_mix, depth_prepass_alpha;

uniform vec4 albedo : source_color = vec4(1.0);
uniform sampler2D albedo_texture : source_color, filter_linear_mipmap, hint_default_transparent, repeat_disable;

// Sampling mode:
//  - false: the clothing UV is read from UV2. GoScriptBuildModel bakes the panel UV
//    from the REST pose into UV2, one panel per triangle, so the GSB map
//    (585x559 logical, 1170x1118 high-res) lines up, never slides while the avatar animates, and never samples the empty space
//    between two panels (that empty space let the skin show at the seams).
//  - true: sample the GLB UV directly (hats, and the head face texture).
uniform bool use_uv_clothing = false;

// Face decal mode (head only). A face PNG is a square picture of a face, so it is
// projected flat onto the FRONT of the head instead of wrapped around the cylinder.
// The projection uses these rest-pose bounds for X (left/right) and Y (top/bottom).
uniform bool face_planar = false;
uniform vec3 face_min = vec3(-0.26, 1.561, -0.26);
uniform vec3 face_max = vec3(0.26, 2.021, 0.26);
// How far the decal fades at the side of the head (0 = hard edge, 1 = soft).
uniform float face_edge = 0.35;

varying vec3 local_normal;
varying vec3 local_pos;

void vertex() {
	local_normal = NORMAL;
	local_pos = VERTEX;
}

// Flat face decal. The avatar looks down +Z, so the front has normal.z > 0.
// The head is not skinned, so local_pos and local_normal stay in the rest pose.
vec4 face_sample(vec3 p, vec3 n) {
	float spanX = max(face_max.x - face_min.x, 0.0001);
	float spanY = max(face_max.y - face_min.y, 0.0001);
	float u = clamp((p.x - face_min.x) / spanX, 0.0, 1.0);
	float v = 1.0 - clamp((p.y - face_min.y) / spanY, 0.0, 1.0);
	// Fade out towards the side and back of the head so the decal never wraps.
	float front = smoothstep(0.02, max(face_edge, 0.03), n.z);
	vec4 c = texture(albedo_texture, vec2(u, v));
	c.a *= front;
	return c;
}

void fragment() {
	vec4 sample;
	if (face_planar) {
		sample = face_sample(local_pos, normalize(local_normal));
	} else if (use_uv_clothing) {
		sample = texture(albedo_texture, UV);
	} else {
		// UV2 holds the clothing panel UV from the rest pose. Godot applies the bone
		// pose to VERTEX and NORMAL before vertex() runs, so a UV built from VERTEX
		// moved over the body during animations; UV2 is a vertex attribute and cannot
		// move. Every triangle keeps its own panel, so a triangle never samples the
		// empty space between two panels.
		// Each face has 32 replicated edge texels in the 2x atlas. Coarser levels cross into other faces.
		vec2 px = UV2 * vec2(textureSize(albedo_texture, 0));
		float footprint = max(length(dFdx(px)), length(dFdy(px)));
		sample = textureLod(albedo_texture, UV2, log2(clamp(footprint, 1.0, 32.0)));
	}
	ALBEDO = mix(albedo.rgb, sample.rgb, sample.a);
	ALPHA = albedo.a;
}
