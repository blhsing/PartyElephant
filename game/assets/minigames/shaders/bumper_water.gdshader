// Bumper Bash - toy lake water around the rink (unlit): teal gradient, drifting highlight ripples, little ice floes.
shader_type spatial;
render_mode unshaded;

uniform float hole_radius = 8.0;   // foam ring around the ice sheet
uniform float now = 0.0;            // view clock (s) for the ripple sources
uniform vec4 rip[16];              // ripple sources: x, z, start time (same clock as `now`), amplitude (0 = unused)
varying vec2 p;

void vertex() { p = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz; }

float hash(vec2 q) { return fract(sin(dot(q, vec2(127.1, 311.7))) * 43758.5453); }

void fragment() {
	float r = length(p);
	vec3 deep = vec3(0.10, 0.32, 0.62), shallow = vec3(0.16, 0.62, 0.86);
	vec3 col = mix(shallow, deep, smoothstep(hole_radius * 0.3, hole_radius * 2.2, r));
	// ripple highlights
	vec2 q = p * 0.7 + vec2(TIME * 0.12, TIME * 0.05);
	float w = sin(q.x * 2.3 + sin(q.y * 1.7 + TIME * 0.6)) + sin(q.y * 2.9 + sin(q.x * 1.3 - TIME * 0.4));
	float hl = smoothstep(1.55, 1.75, w);
	col = mix(col, vec3(0.75, 0.95, 1.0), hl * 0.55);
	// drifting ice floes
	vec2 g = p * 0.55 + vec2(TIME * 0.03, 0.0);
	vec2 id = floor(g);
	vec2 f = fract(g) - 0.5;
	float h = hash(id);
	vec2 off = (vec2(hash(id + 5.0), hash(id + 9.0)) - 0.5) * 0.5;
	float fl = 1.0 - smoothstep(0.16 + h * 0.12, 0.19 + h * 0.12, length((f - off) * vec2(1.0, 1.0 + h * 0.6)));
	fl *= step(0.74, h);
	col = mix(col, vec3(0.92, 0.97, 1.0), fl);
	col = mix(col, vec3(0.55, 0.80, 0.98), fl * smoothstep(0.0, 0.2, (f - off).y + 0.05) * 0.5);
	// ripples from every splash: expanding, decaying wave packets (a few rings each) that add up where they overlap;
	// shown as a bright crest + slightly darker trough, like light on a moving surface
	float crest = 0.0;
	for (int i = 0; i < 16; i++) {
		vec4 s = rip[i];
		if (s.w <= 0.0) continue;
		float age = now - s.z;
		if (age < 0.0 || age > 4.0) continue;
		float d = length(p - s.xy);
		float x = d - age * 2.4;
		float env = s.w * exp(-age * 1.0) * exp(-x * x * 1.3) / (1.0 + d * 0.35);
		crest += env * cos(x * 6.5);
	}
	// gentle lap against the ice edge
	float lap = exp(-pow(r - hole_radius - 0.35, 2.0) * 4.0) * sin(r * 10.0 - TIME * 2.6 + atan(p.y, p.x) * 3.0) * 0.35;
	crest += lap;
	col = mix(col, vec3(0.86, 0.97, 1.0), clamp(crest, 0.0, 1.0) * 0.6);
	col *= 1.0 - clamp(-crest, 0.0, 1.0) * 0.22;
	// foam ring at the ice edge
	float foam = (1.0 - smoothstep(0.0, 0.5, abs(r - hole_radius - 0.2))) * (0.6 + 0.4 * sin(atan(p.y, p.x) * 24.0 + TIME * 2.0));
	col = mix(col, vec3(1.0), clamp(foam, 0.0, 1.0) * 0.6);
	ALBEDO = col;
}
