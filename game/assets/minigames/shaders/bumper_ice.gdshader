// Bumper Bash - the frozen pond rink. A disc of the start radius; everything beyond `radius` is gone, the band
// that breaks off next (radius_next..radius) cracks and pulses.
shader_type spatial;
render_mode unshaded;

uniform float radius = 8.0;
uniform float radius_next = 7.5;
uniform float radius0 = 8.0;

varying vec2 p;

void vertex() { p = VERTEX.xz; }

float hash(vec2 q) { return fract(sin(dot(q, vec2(127.1, 311.7))) * 43758.5453); }
vec2 hash2(vec2 q) { return vec2(hash(q), hash(q + 17.3)); }

// distance to the nearest cell border of a jittered grid (cracks)
float crack(vec2 q) {
	vec2 g = floor(q), f = fract(q);
	float d1 = 8.0, d2 = 8.0;
	for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) {
		vec2 o = vec2(float(x), float(y));
		vec2 c = o + hash2(g + o) * 0.8 + 0.1 - f;
		float d = dot(c, c);
		if (d < d1) { d2 = d1; d1 = d; } else if (d < d2) { d2 = d; }
	}
	return sqrt(d2) - sqrt(d1);
}

void fragment() {
	float r = length(p);
	if (r > radius) { discard; }
	float an = atan(p.y, p.x);
	vec3 ice_a = vec3(0.62, 0.86, 1.0), ice_b = vec3(0.80, 0.94, 1.0);
	// soft concentric bands + skate arcs
	float band = smoothstep(0.45, 0.55, fract(r * 0.5));
	vec3 col = mix(ice_a, ice_b, band * 0.6 + 0.2);
	float arcs = 0.0;
	for (int i = 0; i < 3; i++) {
		float fi = float(i);
		vec2 c = vec2(sin(fi * 2.4 + 1.0), cos(fi * 3.7)) * radius0 * 0.9;
		float d = abs(length(p - c) - radius0 * (0.7 + 0.25 * fi));
		arcs = max(arcs, 1.0 - smoothstep(0.02, 0.07, d));
	}
	col = mix(col, vec3(1.0), arcs * 0.55);
	// centre emblem: six-armed snowflake
	float rr = r / max(radius0 * 0.28, 0.5);
	float arm = abs(sin(an * 3.0));
	float flake = (1.0 - smoothstep(0.10, 0.14, arm * rr)) * (1.0 - smoothstep(0.9, 1.0, rr));
	flake = max(flake, (1.0 - smoothstep(0.03, 0.06, abs(rr - 1.05))) );
	flake = max(flake, (1.0 - smoothstep(0.05, 0.08, abs(fract(rr * 2.5 + 0.5) - 0.5) + arm * 0.6)) * step(rr, 0.9) * step(0.25, rr));
	col = mix(col, vec3(0.30, 0.62, 0.98), flake * 0.08);      // art review: the spokes under the ice at 8 %
	// glossy sparkles
	vec2 sg = p * 3.0;
	float sp = step(0.985, hash(floor(sg))) * (0.5 + 0.5 * sin(TIME * 3.0 + hash(floor(sg)) * 30.0));
	col += vec3(sp) * 0.5 * (1.0 - smoothstep(0.0, 0.35, length(fract(sg) - 0.5)));
	// the band that breaks off next
	if (r > radius_next) {
		float k = clamp((r - radius_next) / max(radius - radius_next, 0.001), 0.0, 1.0);
		float c = crack(p * 2.2);
		float line = 1.0 - smoothstep(0.02, 0.09, c);
		float pulse = 0.6 + 0.4 * sin(TIME * 9.0);
		col = mix(col, vec3(1.0, 0.78, 0.62), 0.35 + 0.25 * pulse * k);
		col = mix(col, vec3(0.95, 0.21, 0.29), line * (0.55 + 0.45 * pulse));
		float edge = 1.0 - smoothstep(0.0, 0.07, abs(r - radius_next));
		col = mix(col, vec3(1.0, 0.54, 0.12), edge * pulse);
	}
	// frosted rim + ink line
	float rim = smoothstep(radius - 0.28, radius - 0.2, r);
	col = mix(col, vec3(1.0), rim * 0.85);
	col = mix(col, vec3(0.227, 0.137, 0.282), smoothstep(radius - 0.07, radius - 0.04, r));
	ALBEDO = col;
}
