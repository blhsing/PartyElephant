// Jingle Pop: the railway's crushed-stone ballast bed (PopRailway.cs). Gravel (ambientCG Gravel022, CC0) projected from above in world space,
// a light snow dusting on the stone tops: vertex alpha sets how much snow a part of the bed holds (shoulders more, the crown less),
// broken up by noise and the stones' own brightness so the dusting sits on the tops and leaves the gaps dark.
shader_type spatial;

uniform sampler2D grav_a : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D grav_n : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D grav_r : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D snow_a : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec3 grav_tint = vec3(0.78, 0.76, 0.74);
uniform float grav_scale = 0.75;      // texture repeats per metre
uniform float snow_amount = 1.0;

varying vec3 wp;
varying float snowv;

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	vec2 u = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), u.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), u.x), u.y);
}

void vertex() {
	wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	snowv = COLOR.a;
	// the texture is projected along Y: tangent along +X, binormal along +Z
	TANGENT = normalize(vec3(1.0, 0.0, 0.0) - NORMAL * NORMAL.x);
	BINORMAL = normalize(cross(NORMAL, TANGENT));
}

void fragment() {
	vec2 uv = wp.xz * grav_scale;
	// two rotated taps hide the tile repeat round the long ring
	vec2 uv2 = mat2(vec2(0.8, -0.6), vec2(0.6, 0.8)) * wp.xz * grav_scale * 0.83 + 0.37;
	float bl = smoothstep(0.3, 0.7, noise(wp.xz * 0.21));
	vec3 g = mix(texture(grav_a, uv).rgb, texture(grav_a, uv2).rgb, bl) * grav_tint * 1.35;
	float lum = dot(g, vec3(0.333));
	float n = noise(wp.xz * 0.6) * 0.6 + noise(wp.xz * 2.7) * 0.4;
	float s = smoothstep(0.42, 0.78, snowv * snow_amount + (n - 0.5) * 0.55 + (lum - 0.32) * 0.9);
	vec3 snow = texture(snow_a, wp.xz * 0.3).rgb * vec3(0.92, 0.95, 1.0);
	ALBEDO = mix(g, snow, s);
	ROUGHNESS = mix(mix(texture(grav_r, uv).r, texture(grav_r, uv2).r, bl), 0.75, s);
	NORMAL_MAP = mix(mix(texture(grav_n, uv).rgb, texture(grav_n, uv2).rgb, bl), vec3(0.5, 0.5, 1.0), s * 0.6);
	NORMAL_MAP_DEPTH = 1.5;
	SPECULAR = 0.35;
}
