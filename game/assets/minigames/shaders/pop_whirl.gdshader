// Jingle Pop: the blizzard whirlwind (the Shake). Translucent walls of blown snow on a funnel round the arena: streaks of spindrift
// sheared along the turn and rising, thinning toward the ground, the top and the near camera. `amount` fades the whole whirl in and out.
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, fog_disabled;

uniform float amount : hint_range(0.0, 1.0) = 0.0;
uniform vec3 tint : source_color = vec3(0.93, 0.96, 1.0);

varying float wall;
varying vec3 wpos;

float hash(vec2 p) { p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	vec2 u = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), u.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), u.x), u.y);
}
float fbm(vec2 p) { float s = 0.0, a = 0.5; for (int i = 0; i < 4; i++) { s += a * noise(p); p = p * 2.1 + 7.3; a *= 0.5; } return s; }

void vertex() {
	wall = COLOR.a;
	wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 uv = UV;
	float t = TIME;
	// streaks: stretched along the turn, sheared upward, scrolling
	vec2 q = vec2(uv.x * 18.0 + uv.y * 6.0 - t * (0.9 + wall * 0.5), uv.y * 3.2 - t * 0.35);
	float n = fbm(q) * 0.7 + fbm(q * vec2(0.35, 2.6) + 4.0) * 0.5;
	float streak = smoothstep(0.42, 0.85, n);
	float v = uv.y;
	float edge = smoothstep(0.0, 0.18, v) * (1.0 - smoothstep(0.7, 1.0, v));
	// thin where the camera is close (the near wall must not wipe out the shot)
	float d = length(wpos - CAMERA_POSITION_WORLD);
	float nearFade = smoothstep(6.0, 30.0, d);
	// grazing walls read denser, face-on ones are seen through
	float graze = 1.0 - abs(dot(NORMAL, VIEW));
	float a = streak * edge * nearFade * (0.25 + 0.55 * graze) * amount * (0.9 - wall * 0.25);
	ALBEDO = tint * (0.92 + 0.08 * n);
	ALPHA = clamp(a, 0.0, 0.75);
}
