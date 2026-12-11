shader_type spatial;
render_mode cull_disabled, diffuse_burley, specular_schlick_ggx, blend_mix, depth_prepass_alpha;

uniform vec4 albedo : source_color = vec4(1.0);
uniform sampler2D albedo_texture : source_color, filter_linear_mipmap, hint_default_transparent, repeat_disable;

// When true, sample albedo_texture directly at mesh UV (baked UV-space clothing texture).
// When false, use per-direction panel remap (legacy 1024x1024 panel template workflow).
uniform bool use_uv_clothing = false;

// Per-direction panel of the shared 1024x1024 clothing template (offset_x, offset_y, scale_x, scale_y).
// Each body part samples the sub-panel matching its fragment's face-normal direction so artists can
// paint front/back/left/right/top/bottom independently. Only used when use_uv_clothing = false.
uniform vec4 panel_front = vec4(0.0, 0.0, 1.0, 1.0);
uniform vec4 panel_back  = vec4(0.0, 0.0, 1.0, 1.0);
uniform vec4 panel_left  = vec4(0.0, 0.0, 1.0, 1.0);
uniform vec4 panel_right = vec4(0.0, 0.0, 1.0, 1.0);
uniform vec4 panel_top   = vec4(0.0, 0.0, 1.0, 1.0);
uniform vec4 panel_bottom= vec4(0.0, 0.0, 1.0, 1.0);

// Half-texel inset (1024px template) so mip/bilinear sampling never bleeds into
// an adjacent panel at panel boundaries.
const float PANEL_INSET = 0.0005;

// Model-space normal passed from vertex shader. Using view-space NORMAL in fragment caused
// panel selection to rotate with the camera (flicker + UV misalignment).
varying vec3 local_normal;

void vertex() {
	local_normal = NORMAL;
}

// Select a panel from the dominant axis of the model-space normal. A small epsilon deadzone
// keeps panel selection stable at dominant-axis boundaries (grazing normals on curved surfaces)
// instead of chattering between adjacent panels.
vec4 select_panel(vec3 n) {
	n = normalize(n);
	vec3 an = abs(n);
	// Deadzone: require the dominant axis to exceed the runner-up by at least PANEL_INSET
	// before committing to a panel; otherwise keep the previously-implied axis order.
	if (an.z > an.x + PANEL_INSET && an.z > an.y + PANEL_INSET) {
		return n.z > 0.0 ? panel_front : panel_back;
	} else if (an.x > an.y + PANEL_INSET) {
		return n.x > 0.0 ? panel_right : panel_left;
	} else {
		return n.y > 0.0 ? panel_top : panel_bottom;
	}
}

void fragment() {
	vec4 sample;
	if (use_uv_clothing) {
		// Baked UV-space clothing texture: sample directly at mesh UV.
		sample = texture(albedo_texture, UV);
	} else {
		// Legacy panel-template workflow: select panel by face normal, then remap UV.
		vec4 panel = select_panel(local_normal);
		// Clamp the mapped UV inside the panel by a half-texel inset so filtering can't
		// sample the neighboring panel at edges.
		vec2 panelUV = UV * panel.zw + panel.xy;
		panelUV = clamp(panelUV, panel.xy + PANEL_INSET, panel.xy + panel.zw - PANEL_INSET);
		sample = texture(albedo_texture, panelUV);
	}
	ALBEDO = mix(albedo.rgb, sample.rgb, sample.a);
	ALPHA = albedo.a;
}
