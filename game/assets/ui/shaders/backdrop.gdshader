// Party Elephant TV backdrop: Midnight -> Twilight gradient, drifting bokeh lights, faint wrapping-paper sparkles,
// warm stage glow and a plum vignette.
shader_type canvas_item;
uniform vec2 size = vec2(1920.0, 1080.0);
uniform vec4 top : source_color = vec4(0.294, 0.247, 0.561, 1.0);
uniform vec4 bottom : source_color = vec4(0.18, 0.149, 0.337, 1.0);
uniform float bokeh = 1.0;
uniform float pattern_alpha = 0.05;
uniform float alpha = 1.0;
uniform vec4 glow : source_color = vec4(1.0, 0.79, 0.24, 0.0);

float hash(float n) { return fract(sin(n * 91.345) * 47453.5453); }

vec3 tint(int i) {
	if (i == 0) return vec3(1.0, 0.79, 0.24);
	if (i == 1) return vec3(0.95, 0.21, 0.29);
	if (i == 2) return vec3(0.22, 0.71, 1.0);
	if (i == 3) return vec3(1.0, 0.44, 0.64);
	return vec3(0.15, 0.7, 0.42);
}

void fragment() {
	vec2 p = UV * size;
	vec3 col = mix(top.rgb, bottom.rgb, smoothstep(0.0, 1.0, UV.y));
	float c = 96.0;
	vec2 g = (p + vec2(TIME * 6.0, TIME * 4.0)) / c;
	g.x += 0.5 * mod(floor(g.y), 2.0);
	vec2 f = fract(g) - 0.5;
	float s = abs(f.x * f.y) * 70.0 + dot(f, f) * 10.0;
	col = mix(col, vec3(1.0), pattern_alpha * clamp((0.55 - s) / 0.12, 0.0, 1.0));
	for (int i = 0; i < 16; i++) {
		float fi = float(i);
		vec2 o = vec2(hash(fi + 1.0), hash(fi + 17.0)) * size;
		o += vec2(sin(TIME * (0.05 + 0.04 * hash(fi + 3.0)) + fi), cos(TIME * (0.04 + 0.05 * hash(fi + 5.0)) + fi * 2.0)) * 70.0;
		float r = 60.0 + 150.0 * hash(fi + 9.0);
		float d = length(p - o) / r;
		float a = (1.0 - smoothstep(0.72, 1.0, d)) * (0.05 + 0.05 * hash(fi + 11.0));
		a *= 0.75 + 0.25 * sin(TIME * (0.6 + hash(fi + 2.0)) + fi * 1.7);
		col += tint(i % 5) * a * bokeh;
	}
	vec2 gc = (UV - vec2(0.5, 1.05)) * vec2(1.0, 1.6);
	col += glow.rgb * glow.a * (1.0 - smoothstep(0.0, 0.9, length(gc)));
	vec2 v = UV - 0.5;
	col = mix(col, vec3(0.227, 0.137, 0.282) * 0.6, 0.38 * smoothstep(0.35, 0.95, length(v * vec2(1.0, 1.15))));
	COLOR = vec4(col, alpha);
}
