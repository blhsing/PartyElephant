// Jingle Pop: the far mountains and foothills round the arena (PopBackdrop). Snow where the slope lets it lie, wind-blasted rock on the
// steep faces and down gullies, firs speckling the lower slopes of the foothills (COLOR.r = forest), the sun-facing faces warmer.
// Textures are sampled at landscape scale (CC0 rock and snow scans); the scene fog turns them to blue haze with distance.
shader_type spatial;
render_mode diffuse_burley, specular_disabled;

uniform sampler2D rock_a : source_color, repeat_enable, filter_linear_mipmap;
uniform sampler2D snow_a : source_color, repeat_enable, filter_linear_mipmap;
uniform vec3 snow_tint : source_color = vec3(0.95, 0.97, 1.0);
uniform vec3 rock_tint : source_color = vec3(0.34, 0.35, 0.41);
uniform vec3 fir_tint : source_color = vec3(0.10, 0.17, 0.16);
uniform vec3 sun_dir = vec3(-0.83, 0.27, -0.49);

varying vec3 wp;
varying vec3 wn;
varying float forest;

float hash(vec2 p) { p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	vec2 u = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), u.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), u.x), u.y);
}
float fbm(vec2 p) { float s = 0.0, a = 0.5; for (int i = 0; i < 4; i++) { s += a * noise(p); p = p * 2.07 + 5.1; a *= 0.5; } return s; }

void vertex() {
	wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	wn = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	forest = COLOR.r;
}

void fragment() {
	vec3 N = normalize(wn);
	float slope = 1.0 - clamp(N.y, 0.0, 1.0);
	// gullies: streaks running down the fall line break the snow on the faces
	vec2 fall = normalize(N.xz + vec2(1e-4));
	vec2 across = vec2(-fall.y, fall.x);
	float gully = noise(vec2(dot(wp.xz, across) * 0.045, wp.y * 0.004)) * 0.7 + noise(vec2(dot(wp.xz, across) * 0.16, wp.y * 0.02)) * 0.3;
	float lump = fbm(wp.xz * 0.006);
	float snowLine = 0.34 + 0.18 * (lump - 0.5) - 0.3 * (gully - 0.5) + 0.1 * smoothstep(120.0, 380.0, wp.y);
	float wSnow = 1.0 - smoothstep(snowLine - 0.06, snowLine + 0.06, slope);
	// rock: strata and fall-line streaks at landscape scale, the CC0 scan only as fine grain (a stretched scan smears into marbling)
	float strata = noise(vec2(dot(wp.xz, across) * 0.012, wp.y * 0.06));
	vec3 grain = texture(rock_a, wp.xz * 0.004 + wp.y * 0.003).rgb;
	vec3 rock = rock_tint * (0.7 + 0.45 * strata + 0.35 * (gully - 0.5)) * (0.75 + 0.5 * dot(grain, vec3(0.33)));
	vec3 snow = texture(snow_a, wp.xz * 0.02).rgb * snow_tint * 1.05;
	vec3 col = mix(rock, snow, wSnow);
	// firs on the lower foothills: dark clumps with snow between them, thinning with height and on steep ground
	float trees = forest * (1.0 - smoothstep(0.35, 0.6, slope)) * smoothstep(0.38, 0.62, fbm(wp.xz * 0.05) + 0.25 * noise(wp.xz * 0.6));
	vec3 fir = fir_tint * (0.75 + 0.5 * noise(wp.xz * 1.3));
	col = mix(col, fir, trees * 0.9);
	ALBEDO = col;
	ROUGHNESS = 0.9;
	// a touch of the late sun's warmth on the faces turned to it (alpenglow)
	float facing = max(dot(N, normalize(sun_dir)), 0.0);
	EMISSION = vec3(1.0, 0.55, 0.32) * pow(facing, 3.0) * 0.06 * wSnow;
}
