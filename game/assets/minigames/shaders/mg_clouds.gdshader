// Soft toy cloud sea below floating stages (unlit plane): pastel puffs drifting.
shader_type spatial;
render_mode unshaded;

uniform vec3 base : source_color = vec3(0.55, 0.52, 0.86);
uniform vec3 puff : source_color = vec3(1.0, 1.0, 1.0);
uniform float scale = 0.08;
uniform vec2 offset = vec2(0.0);
uniform vec3 far_color : source_color = vec3(0.61, 0.55, 0.91);
uniform float far_start = 150.0;
uniform float far_end = 600.0;
varying vec2 p;
varying float vd;

void vertex() {
	p = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz + offset;
	vd = length((MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz);
}

float hash(vec2 q) { return fract(sin(dot(q, vec2(127.1, 311.7))) * 43758.5453); }

float blobs(vec2 q) {
	vec2 g = floor(q), f = fract(q);
	float m = 0.0;
	for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) {
		vec2 o = vec2(float(x), float(y));
		float h = hash(g + o);
		vec2 c = o + vec2(h, hash(g + o + 4.7)) - f;
		m = max(m, 1.0 - smoothstep(0.25 + h * 0.3, 0.42 + h * 0.3, length(c)));
	}
	return m;
}

void fragment() {
	vec2 q = p * scale + vec2(TIME * 0.01, 0.0);
	float a = blobs(q);
	float b = blobs(q * 2.1 + 3.7 + vec2(TIME * 0.016, 0.0));
	vec3 col = mix(base, mix(base, puff, 0.55), b * 0.7);
	col = mix(col, puff, a);
	col = mix(col, base * 1.05, a * (1.0 - smoothstep(0.0, 0.6, blobs(q + vec2(0.06, 0.08)))) * 0.25);
	ALBEDO = mix(col, far_color, smoothstep(far_start, far_end, vd));
}
