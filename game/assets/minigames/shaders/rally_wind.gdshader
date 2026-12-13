// Jingle Rally wind on an unpaved shortcut (a conveyor element over a trail): no belt, just spindrift, thin wisps of loose snow
// streaming over the ground at the sim's push velocity. `clock` is the sim's element clock in seconds, so the wisps on the TV move as fast as
// the wind pushes a kart: (speed along, cross) in m/s. UV.x: metres from the left edge, UV.y: metres along the road.
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, shadows_disabled;     // lit: faint in a dark tunnel, bright under the sky

uniform float clock = 0.0;
uniform float speed = 6.0;
uniform float cross_speed = 0.0;
uniform float width = 9.0;
uniform vec3 snow : source_color = vec3(0.93, 0.96, 1.0);
uniform float strength = 0.2;

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float vnoise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

void fragment() {
	vec2 p = vec2(UV.x - width * 0.5, UV.y);
	float sp = max(0.001, length(vec2(speed, cross_speed)));
	vec2 dir = vec2(cross_speed, speed) / sp;
	vec2 perp = vec2(dir.y, -dir.x);
	float along = dot(p, dir) - clock * sp, across = dot(p, perp);
	// long thin streaks: noise stretched along the wind, two layers drifting at slightly different speeds
	float a = vnoise(vec2(across * 4.2, along * 0.12));
	float b = vnoise(vec2(across * 6.3 + 13.0, (along + clock * sp * 0.25) * 0.24));
	float wisp = smoothstep(0.7, 0.92, a) * 0.8 + smoothstep(0.78, 0.96, b) * 0.6;
	// broken up in gusts, faded at the sides of the road
	float gust = smoothstep(0.25, 0.75, vnoise(vec2(across * 0.25, along * 0.05) + 7.0));
	float edge = smoothstep(0.0, 1.2, UV.x) * smoothstep(0.0, 1.2, width - UV.x);
	ALBEDO = snow;
	ROUGHNESS = 1.0;
	SPECULAR = 0.0;
	ALPHA = clamp(wisp * gust * edge * strength, 0.0, 0.28);
}
