// Jingle Rally conveyor belt: a dark rubber belt with glowing chevrons that run at the sim's belt velocity. `clock` is the sim's element
// clock in seconds (set every frame), so the stripes on the TV move exactly as fast as the belt moves a kart: (speed along, cross) in m/s.
shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

uniform float clock = 0.0;
uniform float speed = 6.0;
uniform float cross_speed = 0.0;
uniform float width = 9.0;
uniform vec3 belt : source_color = vec3(0.16, 0.15, 0.2);
uniform vec3 stripe : source_color = vec3(1.0, 0.78, 0.25);
uniform float energy = 1.4;

void fragment() {
	// UV.x: metres from the left edge, UV.y: metres along the road
	vec2 p = vec2(UV.x - width * 0.5, UV.y);
	float sp = max(0.001, length(vec2(speed, cross_speed)));
	vec2 dir = vec2(cross_speed, speed) / sp;          // direction of travel in (x, y) belt coordinates
	vec2 perp = vec2(dir.y, -dir.x);
	float coord = dot(p, dir) - clock * sp - abs(dot(p, perp)) * 0.55 * sign(speed);
	float band = smoothstep(0.38, 0.46, fract(coord / 2.4)) * (1.0 - smoothstep(0.62, 0.7, fract(coord / 2.4)));
	float edge = smoothstep(0.0, 0.5, UV.x) * smoothstep(0.0, 0.5, width - UV.x);
	vec3 c = mix(belt, stripe, band * edge);
	ALBEDO = c;
	ROUGHNESS = mix(0.8, 0.45, band);
	EMISSION = stripe * band * edge * energy * 0.55;
}
