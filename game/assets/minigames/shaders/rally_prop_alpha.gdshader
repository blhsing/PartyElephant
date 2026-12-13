// Glass, ice and smoke of a flattened prop (second surface of the mesh): same inputs as rally_prop, alpha from COLOR.a.
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

uniform float emission_boost = 1.0;

void fragment() {
	vec3 c = COLOR.rgb;
	ALBEDO = c;
	ALPHA = clamp(COLOR.a, 0.0, 1.0);
	ROUGHNESS = clamp(UV.x, 0.04, 1.0);
	METALLIC = UV.y;
	SPECULAR = 0.7;
	EMISSION = c * UV2.x * emission_boost;
}
