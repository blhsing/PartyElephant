shader_type spatial;
// Rubber skid marks and ice scuffs: a pooled MultiMesh of short ribbon strips laid along each slipping tyre's path.
// Instance custom data = (birth time, life, intensity 0..1, kind 0 rubber / 1 scuff); instance colour .r = strip length in metres.
// The pattern is procedural: soft sides, fine longitudinal tread grooves, rubber grit and a worn, broken-up texture, so overlapping strips read as one continuous mark.
render_mode blend_mix, depth_draw_never, cull_disabled, diffuse_lambert, specular_disabled, shadows_disabled;

uniform float now = 0.0;
varying float v_a;
varying float v_len;
varying float v_kind;
varying float v_seed;

float hash(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

float vnoise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

void vertex() {
	float age = (now - INSTANCE_CUSTOM.x) / max(INSTANCE_CUSTOM.y, 0.1);
	// laid at full strength, then a slow fade over the last 40 % of its life
	v_a = clamp((1.0 - age) / 0.4, 0.0, 1.0) * smoothstep(0.0, 0.01, age + 0.01) * INSTANCE_CUSTOM.z;
	v_len = COLOR.r;
	v_kind = INSTANCE_CUSTOM.w;
	v_seed = fract(INSTANCE_CUSTOM.x * 7.31);
	if (age >= 1.0 || age < 0.0) VERTEX *= 0.0;
}

void fragment() {
	float across = abs(UV.x * 2.0 - 1.0);
	float side = 1.0 - smoothstep(0.62, 1.0, across);                 // soft edges
	float tread = 0.78 + 0.22 * smoothstep(0.35, 0.65, abs(fract(UV.x * 7.0 + 0.5) - 0.5) * 2.0);   // fine longitudinal grooves
	vec2 np = vec2(UV.x * 9.0, UV.y * v_len * 2.4 + v_seed * 40.0);
	float grit = vnoise(np * 3.0) * 0.5 + vnoise(np * 9.0) * 0.5;      // worn, grainy rubber
	float broken = smoothstep(0.18, 0.55, vnoise(np * 0.7 + 7.0));     // patches where the tyre lifted
	float ends = smoothstep(0.0, 0.06, UV.y) * (1.0 - smoothstep(0.94, 1.0, UV.y));
	float m = side * tread * (0.55 + 0.45 * grit) * (0.45 + 0.55 * broken) * mix(1.0, ends, 0.35);
	if (v_kind < 0.5) {
		ALBEDO = vec3(0.018, 0.017, 0.02) + vec3(0.04) * grit;
		ROUGHNESS = 0.55;
		ALPHA = clamp(v_a * m * 0.92, 0.0, 0.92);
	} else {
		ALBEDO = vec3(0.92, 0.95, 1.0);                                   // a faint pale scuff on ice
		ROUGHNESS = 0.8;
		ALPHA = clamp(v_a * m * 0.4, 0.0, 0.45);
	}
	SPECULAR = 0.3;
}
