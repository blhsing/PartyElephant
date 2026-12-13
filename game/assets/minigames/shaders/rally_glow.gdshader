// Jingle Rally: glowing vertex-colour parts (lamp heads, window panes, fairy bulbs, tunnel strips, pad chevrons). Unlit, emissive, so the
// scene glow blooms them; alpha < 1 in COLOR.a blends (halos).
shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_opaque;

uniform float energy = 2.2;
uniform float twinkle = 0.0;
uniform float pulse = 0.0;
varying float phase;

void vertex() {
	phase = fract(sin(dot(floor(VERTEX * 0.9 + vec3(MODEL_MATRIX[3].xyz) * 0.13), vec3(12.9898, 78.233, 37.719))) * 43758.5453);
}

void fragment() {
	float tw = 1.0 - twinkle * (0.5 + 0.5 * sin(TIME * (1.4 + phase * 2.8) + phase * 40.0));
	float pl = 1.0 - pulse * (0.5 + 0.5 * sin(TIME * 1.0 + VERTEX.z * 0.5));
	ALBEDO = COLOR.rgb * energy * tw * pl;
}
