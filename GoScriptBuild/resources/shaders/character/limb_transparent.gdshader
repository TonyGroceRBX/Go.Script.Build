shader_type spatial;
render_mode blend_mix, depth_prepass_alpha, cull_disabled, diffuse_burley, specular_schlick_ggx;

uniform vec4 albedo : source_color = vec4(1.0);
uniform sampler2D albedo_texture : source_color, filter_linear_mipmap, hint_default_transparent;

uniform vec2 uv_offset = vec2(0.0);
uniform vec2 uv_scale = vec2(1.0);

void fragment() {
	vec4 sample = texture(albedo_texture, uv_offset + UV * uv_scale);
	ALBEDO = mix(albedo.rgb, sample.rgb, sample.a);
	ALPHA = albedo.a;
}
