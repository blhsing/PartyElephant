// The glass of the globe: nearly clear, with a Fresnel sheen that picks up the room, frost on the lower rim, fine scratches and a flash (the Shake).
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, diffuse_lambert, specular_schlick_ggx;

uniform float frost_height = 7.0;
uniform float flash = 0.0;
varying vec3 wp;

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float vnoise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

void vertex() { wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }

void fragment() {
	if (wp.y < 0.05) { discard; }
	float fres = pow(1.0 - clamp(abs(dot(normalize(NORMAL), normalize(VIEW))), 0.0, 1.0), 3.0);
	float az = atan(wp.x, wp.z);
	float frost = smoothstep(frost_height, 0.0, wp.y) * (0.45 + 0.55 * vnoise(vec2(az * 40.0, wp.y * 2.5)));
	frost *= 0.6 + 0.4 * vnoise(vec2(az * 140.0, wp.y * 12.0));
	float scratch = step(0.985, vnoise(vec2(az * 220.0 + wp.y * 3.0, wp.y * 0.4))) * 0.12;
	ALBEDO = mix(vec3(0.82, 0.9, 0.98), vec3(0.95, 0.98, 1.0), frost);
	ALPHA = clamp(0.03 + fres * 0.26 + frost * 0.55 + scratch + flash * 0.25, 0.0, 0.92);
	ROUGHNESS = mix(0.03, 0.5, frost);
	SPECULAR = 1.0;
	METALLIC = 0.0;
	EMISSION = vec3(0.6, 0.7, 1.0) * flash * 0.4;
}
