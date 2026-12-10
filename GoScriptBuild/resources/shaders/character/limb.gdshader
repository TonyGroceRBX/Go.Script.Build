shader_type spatial;
render_mode cull_disabled, diffuse_burley, specular_schlick_ggx;

uniform vec4 albedo : source_color = vec4(1.0);
uniform sampler2D albedo_texture : source_color, filter_linear_mipmap, hint_default_transparent;

// Per-direction panel of the shared 1024x1024 clothing template (offset_x, offset_y, scale_x, scale_y).
// Each body part samples the sub-panel matching its fragment's face-normal direction so artists can
// paint front/back/left/right/top/bottom independently.
uniform vec4 panel_front = vec4(0.0, 0.0, 1.0, 1.0);
uniform vec4 panel_back  = vec4(0.0, 0.0, 1.0, 1.0);
uniform vec4 panel_left  = vec4(0.0, 0.0, 1.0, 1.0);
uniform vec4 panel_right = vec4(0.0, 0.0, 1.0, 1.0);
uniform vec4 panel_top   = vec4(0.0, 0.0, 1.0, 1.0);
uniform vec4 panel_bottom= vec4(0.0, 0.0, 1.0, 1.0);

void fragment() {
	vec3 n = normalize(NORMAL);
	vec4 panel;
	if (abs(n.z) > abs(n.x) && abs(n.z) > abs(n.y)) {
		panel = n.z > 0.0 ? panel_front : panel_back;
	} else if (abs(n.x) > abs(n.y)) {
		panel = n.x > 0.0 ? panel_right : panel_left;
	} else {
		panel = n.y > 0.0 ? panel_top : panel_bottom;
	}
	vec4 sample = texture(albedo_texture, panel.xy + UV * panel.zw);
	ALBEDO = mix(albedo.rgb, sample.rgb, sample.a);
}
