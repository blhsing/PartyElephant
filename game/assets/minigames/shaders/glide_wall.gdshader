// Glide Academy - a swarm wall: a wrapping-paper disc filling the tunnel with round gaps to fly through.
shader_type spatial;
render_mode unshaded, cull_disabled;

uniform float radius = 8.0;
uniform int gap_count = 0;
uniform vec3 gaps[8];               // x, y, r (metres)
uniform float fade = 1.0;           // 1 solid, 0 gone (dithered)
uniform float xr = 0.0;             // x-ray variant only: strength of the see-through copy
uniform vec3 paper : source_color = vec3(0.95, 0.21, 0.29);
uniform vec3 paper2 : source_color = vec3(0.72, 0.12, 0.23);
uniform vec3 ribbon : source_color = vec3(1.0, 0.79, 0.24);

varying vec2 p;
varying float vz;

void vertex() {
	p = VERTEX.xy * radius;
	VERTEX.xy *= radius;
	vz = -(MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).z;
}

float dither(vec2 frag) {
	return fract(52.9829189 * fract(dot(frag, vec2(0.06711056, 0.00583715))));
}

void fragment() {
	float r = length(p);
	if (r > radius) { discard; }
	float dgap = 1000.0;
	for (int i = 0; i < gap_count; i++) {
		dgap = min(dgap, length(p - gaps[i].xy) - gaps[i].z);
	}
	if (dgap < 0.0) { discard; }
	float appear = 1.0 - smoothstep(70.0, 84.0, vz);
	if (dither(FRAGCOORD.xy) > fade * appear) { discard; }
	// wrapping paper: diagonal candy stripes + polka dots
	float st = step(0.5, fract((p.x + p.y) * 0.35));
	vec3 col = mix(paper, paper2, st);
	vec2 q = fract(p * 0.9 + vec2(0.0, st * 0.5)) - 0.5;
	col = mix(col, vec3(1.0, 0.93, 0.85), (1.0 - smoothstep(0.13, 0.17, length(q))) * 0.9);
	// ribbon cross
	float rb = 1.0 - smoothstep(0.32, 0.36, min(abs(p.x), abs(p.y)));
	col = mix(col, ribbon, rb);
	col = mix(col, ribbon * 0.82, rb * step(0.24, min(abs(p.x), abs(p.y))));
	// gap rims: ink line, gold ring, white sticker edge
	float pulse = 0.75 + 0.25 * sin(TIME * 6.0);
	col = mix(col, vec3(0.227, 0.137, 0.282), 1.0 - smoothstep(0.30, 0.36, dgap));
	col = mix(col, vec3(1.0, 0.86, 0.35) * pulse + vec3(0.25), step(dgap, 0.30));
	col = mix(col, vec3(1.0), step(dgap, 0.10));
	// outer edge
	col = mix(col, vec3(0.227, 0.137, 0.282), smoothstep(radius - 0.12, radius - 0.08, r));
	float far = smoothstep(45.0, 90.0, vz);
	col = mix(col, vec3(0.30, 0.22, 0.50), far * 0.55);
	ALBEDO = col;
}
