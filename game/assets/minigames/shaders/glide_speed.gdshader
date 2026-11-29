// Glide Academy - full-screen speed lines (canvas item over the 3D view): radial white streaks at the screen edge.
shader_type canvas_item;

uniform float amount = 0.0;      // 0..1
uniform vec3 tint : source_color = vec3(1.0);

float hash(float n) { return fract(sin(n * 127.1) * 43758.5453); }

void fragment() {
	vec2 q = UV - vec2(0.5);
	q.x *= 16.0 / 9.0;
	float r = length(q);
	float an = atan(q.y, q.x);
	float lanes = 90.0;
	float id = floor(an / 6.2831853 * lanes);
	float f = fract(an / 6.2831853 * lanes);
	float h = hash(id);
	float on = step(0.72, hash(id + floor(TIME * (2.0 + h * 3.0)) * 7.0));
	float t = fract(TIME * (1.2 + h * 1.6) + h * 9.0);
	float head = 0.35 + t * 0.9;
	float streak = smoothstep(head - 0.28, head, r) * (1.0 - smoothstep(head, head + 0.02, r));
	float width = 1.0 - smoothstep(0.0, 0.5, abs(f - 0.5) * 2.0);
	float edge = smoothstep(0.38, 0.85, r);
	float a = streak * width * on * edge * amount * 0.7;
	COLOR = vec4(tint, a);
}
