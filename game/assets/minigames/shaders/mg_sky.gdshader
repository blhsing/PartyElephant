// Sky dome (inverted sphere that follows the camera): vertical gradient, stars, aurora ribbons, soft snow hills.
shader_type spatial;
render_mode unshaded, cull_front, depth_draw_never, fog_disabled;

uniform vec3 top : source_color = vec3(0.10, 0.09, 0.30);
uniform vec3 mid : source_color = vec3(0.29, 0.25, 0.56);
uniform vec3 bottom : source_color = vec3(0.92, 0.96, 1.0);
uniform float horizon = 0.0;
uniform float stars = 1.0;
uniform float aurora = 1.0;
uniform vec3 aurora_a : source_color = vec3(0.15, 0.90, 0.60);
uniform vec3 aurora_b : source_color = vec3(0.54, 0.36, 0.96);

varying vec3 dir;

void vertex() {
	dir = normalize(VERTEX);
}

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }

void fragment() {
	vec3 d = normalize(dir);
	float h = d.y - horizon;
	vec3 col = mix(mid, top, smoothstep(0.0, 0.8, h));
	col = mix(col, bottom, smoothstep(0.0, -0.55, h));
	col = mix(col, mix(mid, bottom, 0.35), (1.0 - smoothstep(0.0, 0.22, abs(h))) * 0.5);
	float az = atan(d.z, d.x);
	if (stars > 0.0 && h > 0.0) {
		vec2 g = vec2(az * 40.0, h * 60.0);
		vec2 id = floor(g);
		vec2 f = fract(g) - 0.5;
		float rnd = hash(id);
		float tw = 0.6 + 0.4 * sin(TIME * (1.0 + rnd * 3.0) + rnd * 40.0);
		float s = (1.0 - smoothstep(0.02, 0.10 + rnd * 0.08, length(f + (vec2(hash(id + 3.1), hash(id + 7.7)) - 0.5) * 0.6))) * step(0.72, rnd);
		col += vec3(1.0, 0.97, 0.85) * s * tw * stars * smoothstep(0.0, 0.25, h);
	}
	if (aurora > 0.0) {
		for (int i = 0; i < 3; i++) {
			float fi = float(i);
			float wave = 0.32 + fi * 0.13 + 0.07 * sin(az * (2.0 + fi) + TIME * 0.12 * (1.0 + fi * 0.4) + fi * 2.1)
				+ 0.03 * sin(az * 7.0 - TIME * 0.2 + fi);
			float band = (1.0 - smoothstep(0.0, 0.16, h - wave)) * smoothstep(-0.02, 0.0, h - wave);
			float streak = 0.65 + 0.35 * sin(az * 60.0 + fi * 11.0 + sin(TIME * 0.3 + az * 9.0));
			col += mix(aurora_a, aurora_b, fract(fi * 0.5 + 0.5 * sin(az * 1.5 + fi))) * band * streak * 0.42 * aurora;
		}
	}
	ALBEDO = col;
}
