shader_type spatial;
// Fading tyre ruts in the snow: a pooled MultiMesh of quads; instance custom data = (birth time, life, depth, 0).
render_mode blend_mix, depth_draw_never, cull_disabled, diffuse_lambert, specular_disabled, shadows_disabled;

uniform float now = 0.0;
uniform vec3 tint : source_color = vec3(0.42, 0.5, 0.64);
varying float v_a;
varying vec3 v_c;

void vertex() {
	float age = (now - INSTANCE_CUSTOM.x) / max(INSTANCE_CUSTOM.y, 0.1);
	v_a = clamp(1.0 - age, 0.0, 1.0) * smoothstep(0.0, 0.03, age + 0.03) * INSTANCE_CUSTOM.z;
	v_c = COLOR.rgb;
	if (age >= 1.0 || age < 0.0) VERTEX *= 0.0;
}

void fragment() {
	float across = abs(UV.x * 2.0 - 1.0);
	float edge = 1.0 - smoothstep(0.55, 1.0, across);                 // soft sides: a groove, not a stripe
	float groove = 1.0 - smoothstep(0.0, 0.7, across);                // darker in the middle
	float ends = smoothstep(0.0, 0.12, UV.y) * (1.0 - smoothstep(0.88, 1.0, UV.y));
	ALBEDO = v_c * (0.8 + 0.2 * (1.0 - groove));
	ROUGHNESS = 1.0;
	ALPHA = v_a * edge * ends * 0.6;
}
