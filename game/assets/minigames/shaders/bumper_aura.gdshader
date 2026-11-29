// Bumper Bash charge aura: a camera-facing halo around a charging ball (MultiMesh, one instance per ball).
// Instance colour = slot colour, alpha = strength; instance scale = halo diameter. Alpha-blended (additive vanished on the white ice), drawn without depth test so the floor does not cut it.
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, depth_test_disabled, cull_disabled;

uniform float inner = 0.42;    // halo starts at this fraction of the radius (the ball silhouette)

void vertex() {
	// billboard that keeps the instance scale
	float s = length(MODEL_MATRIX[0].xyz);
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0] * s, INV_VIEW_MATRIX[1] * s, INV_VIEW_MATRIX[2] * s, MODEL_MATRIX[3]);
}

void fragment() {
	float d = length(UV - vec2(0.5)) * 2.0;
	float halo = smoothstep(inner - 0.1, inner + 0.04, d) * (1.0 - smoothstep(inner + 0.25, 1.0, d)) * 1.3;
	float fill = 0.1 * (1.0 - smoothstep(0.0, inner + 0.1, d));
	// little rays turning round the halo
	float an = atan(UV.y - 0.5, UV.x - 0.5);
	float rays = 0.5 + 0.5 * sin(an * 8.0 + TIME * 5.0);
	float m = halo * (0.75 + 0.35 * rays) + fill;
	// saturated slot colour with a white inner rim at the ball silhouette
	float rim = smoothstep(inner - 0.1, inner, d) * (1.0 - smoothstep(inner + 0.02, inner + 0.14, d));
	ALBEDO = mix(COLOR.rgb, vec3(1.0), 0.6 * rim);
	ALPHA = clamp(m * COLOR.a, 0.0, 1.0);
}
