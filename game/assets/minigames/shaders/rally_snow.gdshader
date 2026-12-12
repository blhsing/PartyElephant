// Jingle Rally terrain: lit snow with a procedural look: wind ripples, blue shadows in the hollows, a glitter of ice crystals under
// the sun, tinted by the vertex colour (grass / rock / frozen lake verges). Distance fades to the horizon colour.
shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

uniform vec3 snow : source_color = vec3(0.92, 0.95, 1.0);
uniform vec3 shade : source_color = vec3(0.62, 0.72, 0.90);
uniform float glitter = 1.0;
uniform float tile = 1.0;
varying vec3 wp;

float h21(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float vn(vec2 p) {
	vec2 i = floor(p); vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(h21(i), h21(i + vec2(1, 0)), f.x), mix(h21(i + vec2(0, 1)), h21(i + vec2(1, 1)), f.x), f.y);
}

void vertex() {
	wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 p = wp.xz * tile;
	float big = vn(p * 0.045) * 0.6 + vn(p * 0.13 + 7.0) * 0.4;
	float rip = vn(vec2(p.x * 0.9 + p.y * 0.35, p.y * 0.12) * 1.0);
	vec3 base = mix(shade, snow, 0.55 + 0.45 * big);
	base = mix(base, base * (0.93 + 0.1 * rip), 0.7);
	vec3 tint = COLOR.rgb;
	vec3 c = base * tint;
	// micro bumps: perturb the normal with two noise gradients (view space is fine for such small tilts)
	float e = 0.35;
	float nx = vn((p + vec2(e, 0.0)) * 2.3) - vn((p - vec2(e, 0.0)) * 2.3);
	float nz = vn((p + vec2(0.0, e)) * 2.3) - vn((p - vec2(0.0, e)) * 2.3);
	NORMAL = normalize(NORMAL + vec3(nx, 0.0, nz) * 0.18 * (1.0 - COLOR.a * 0.5));
	// crystals: sparse bright cells that blink as the view moves
	vec2 cell = floor(wp.xz * 9.0);
	float r = h21(cell);
	vec3 vdir = normalize(VIEW);
	float sp = step(0.985, r) * (0.5 + 0.5 * sin(dot(vdir.xz, vec2(7.0, 5.0)) * 11.0 + r * 60.0));
	ALBEDO = c;
	ROUGHNESS = mix(0.55, 0.9, COLOR.a);
	SPECULAR = 0.55;
	EMISSION = vec3(sp * 0.9 * glitter) * step(0.0, 0.95 - length(wp.xz - CAMERA_POSITION_WORLD.xz) / 140.0);
}
