shader_type spatial;
render_mode blend_mix, depth_prepass_alpha, cull_disabled, diffuse_burley, specular_schlick_ggx;

uniform vec4 albedo : source_color = vec4(1.0);
uniform sampler2D albedo_texture : source_color, filter_linear_mipmap, hint_default_transparent, repeat_disable;
uniform bool use_uv_clothing = false;

// GSB clothing panel for each face (offset_x, offset_y, scale_x, scale_y).
uniform vec4 panel_front = vec4(0.0, 0.0, 1.0, 1.0);
uniform vec4 panel_back  = vec4(0.0, 0.0, 1.0, 1.0);
uniform vec4 panel_left  = vec4(0.0, 0.0, 1.0, 1.0);
uniform vec4 panel_right = vec4(0.0, 0.0, 1.0, 1.0);
uniform vec4 panel_top   = vec4(0.0, 0.0, 1.0, 1.0);
uniform vec4 panel_bottom= vec4(0.0, 0.0, 1.0, 1.0);

uniform vec3 part_min = vec3(-1.0);
uniform vec3 part_max = vec3(1.0);

// Face decal mode (head only). A face PNG is projected flat onto the front of
// the head, so it stays centred, upright and undistorted.
uniform bool face_planar = false;
uniform vec3 face_min = vec3(-0.26, 1.561, -0.26);
uniform vec3 face_max = vec3(0.26, 2.021, 0.26);
uniform float face_edge = 0.35;

const float PANEL_INSET = 0.0009;

varying vec3 local_normal;
varying vec3 local_pos;

void vertex() {
	local_normal = NORMAL;
	local_pos = VERTEX;
}

vec4 select_panel(vec3 n) {
	vec3 an = abs(n);
	if (an.z >= an.x && an.z >= an.y) return n.z > 0.0 ? panel_front : panel_back;
	if (an.x >= an.y) return n.x > 0.0 ? panel_right : panel_left;
	return n.y > 0.0 ? panel_top : panel_bottom;
}

vec2 face_uv(vec3 t, vec3 n) {
	vec3 an = abs(n);
	if (an.z >= an.x && an.z >= an.y) {
		return n.z > 0.0 ? vec2(t.x, 1.0 - t.y) : vec2(1.0 - t.x, 1.0 - t.y);
	}
	if (an.x >= an.y) {
		return n.x > 0.0 ? vec2(1.0 - t.z, 1.0 - t.y) : vec2(t.z, 1.0 - t.y);
	}
	return n.y > 0.0 ? vec2(t.x, t.z) : vec2(t.x, 1.0 - t.z);
}

vec4 face_sample(vec3 p, vec3 n) {
	float spanX = max(face_max.x - face_min.x, 0.0001);
	float spanY = max(face_max.y - face_min.y, 0.0001);
	float u = clamp((p.x - face_min.x) / spanX, 0.0, 1.0);
	float v = 1.0 - clamp((p.y - face_min.y) / spanY, 0.0, 1.0);
	float front = smoothstep(0.02, max(face_edge, 0.03), n.z);
	vec4 c = texture(albedo_texture, vec2(u, v));
	c.a *= front;
	return c;
}

void fragment() {
	if (face_planar) {
		vec4 face = face_sample(local_pos, normalize(local_normal));
		ALBEDO = mix(albedo.rgb, face.rgb, face.a);
		ALPHA = albedo.a;
		return;
	}
	vec4 panel = select_panel(local_normal);
	vec3 extent = max(part_max - part_min, vec3(0.0001));
	vec3 t = clamp((local_pos - part_min) / extent, vec3(0.0), vec3(1.0));
	vec2 panelUV = panel.xy + face_uv(t, local_normal) * panel.zw;
	panelUV = clamp(panelUV, panel.xy + PANEL_INSET, panel.xy + panel.zw - PANEL_INSET);
	vec4 sample = texture(albedo_texture, use_uv_clothing ? UV : panelUV);
	ALBEDO = mix(albedo.rgb, sample.rgb, sample.a);
	ALPHA = albedo.a;
}
