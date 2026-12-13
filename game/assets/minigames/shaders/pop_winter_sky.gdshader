// Jingle Pop: the outdoor winter sky over the arena, late afternoon. A cool blue zenith over a pale peach horizon, the low sun (the
// scene's key light, LIGHT0) with its warm glow along the horizon, soft drifting stratocumulus lit from the sun's side, a pale moon
// rising in the east and snowy ground haze below the horizon. Used as the environment's sky, so reflections and ambient follow it.
// `gust` (0..1) whitens the sky during the blizzard whirlwind (the Shake).
shader_type sky;
render_mode use_debanding;

uniform vec3 zenith : source_color = vec3(0.30, 0.45, 0.70);
uniform vec3 upper : source_color = vec3(0.55, 0.66, 0.84);
uniform vec3 horizon : source_color = vec3(0.90, 0.84, 0.82);
uniform vec3 sun_glow : source_color = vec3(1.00, 0.66, 0.40);
uniform vec3 ground : source_color = vec3(0.80, 0.84, 0.92);
uniform vec3 cloud_lit : source_color = vec3(1.00, 0.88, 0.78);
uniform vec3 cloud_shade : source_color = vec3(0.50, 0.56, 0.70);
uniform float cloud_cover : hint_range(0.0, 1.0) = 0.46;
uniform float cloud_speed = 0.006;
uniform vec3 moon_dir = vec3(0.62, 0.36, -0.70);
uniform float sun_energy = 9.0;
uniform float gust : hint_range(0.0, 1.0) = 0.0;

float hash(vec2 p) { p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	vec2 u = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), u.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), u.x), u.y);
}
float fbm(vec2 p) {
	float s = 0.0, a = 0.5;
	mat2 r = mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8));
	for (int i = 0; i < 5; i++) { s += a * noise(p); p = r * p * 2.03 + 11.7; a *= 0.5; }
	return s;
}

void sky() {
	vec3 d = normalize(EYEDIR);
	float h = d.y;
	vec3 L = LIGHT0_ENABLED ? normalize(LIGHT0_DIRECTION) : normalize(vec3(-0.6, 0.3, 0.7));
	float cs = dot(d, L), sd = max(cs, 0.0);
	vec2 az = normalize(d.xz + vec2(1e-4)), lz = normalize(L.xz + vec2(1e-4));
	float toward = max(dot(az, lz), 0.0);          // azimuthal closeness to the sun (for the warm horizon band)

	// gradient: peach horizon, cool blue upper sky
	float hp = max(h, 0.0);
	vec3 col = mix(horizon, upper, smoothstep(0.0, 0.25, hp));
	col = mix(col, zenith, smoothstep(0.18, 0.95, hp));
	// the warm band low over the horizon under the sun, and the halo round it
	float band = (1.0 - smoothstep(0.0, 0.32, hp)) * pow(toward, 2.5);
	col = mix(col, sun_glow, band * 0.62);
	col += sun_glow * (pow(sd, 12.0) * 0.35 + pow(sd, 90.0) * 0.9);

	// clouds: a layer seen through a flattened projection, faded toward the horizon
	if (h > -0.05) {
		vec2 uv = d.xz / (hp + 0.16) * 1.15 + vec2(TIME * cloud_speed, TIME * cloud_speed * 0.4);
		float n = fbm(uv);
		float n2 = fbm(uv + lz * 0.12);              // a step toward the sun: lit edges where the cloud thins that way
		float c = smoothstep(1.0 - cloud_cover - 0.08, 1.0 - cloud_cover + 0.30, n);
		c *= smoothstep(-0.02, 0.14, h) * (1.0 - 0.35 * smoothstep(0.55, 1.0, hp));
		float lit = clamp(0.45 + (n - n2) * 4.0 + pow(sd, 3.0) * 0.5, 0.0, 1.0);
		vec3 cc = mix(cloud_shade, cloud_lit, lit);
		cc = mix(cc, horizon, (1.0 - smoothstep(0.0, 0.2, hp)) * 0.55);   // haze on the distant ones
		cc += sun_glow * pow(sd, 20.0) * 0.6 * c;                          // silver lining near the sun
		col = mix(col, cc, c * 0.88);
	}

	// the sun disc (HDR, so it blooms) and a pale moon
	if (!AT_CUBEMAP_PASS) {
		col += vec3(1.0, 0.86, 0.66) * smoothstep(0.99965, 0.99985, cs) * sun_energy;
		vec3 M = normalize(moon_dir);
		float mc = dot(d, M);
		float disc = smoothstep(0.99955, 0.99972, mc);
		vec2 mp = vec2(dot(d, normalize(cross(M, vec3(0, 1, 0)))), d.y - M.y);
		float mare = noise(mp * 900.0 + 3.0) * 0.18;
		col = mix(col, vec3(0.94, 0.95, 1.0) - mare, disc * 0.85);
		col += vec3(0.6, 0.7, 0.9) * pow(max(mc, 0.0), 400.0) * 0.12;
	}

	// below the horizon: the snow plain in haze
	col = mix(col, ground, smoothstep(0.0, -0.06, h));
	// blizzard: the whole sky whitens and greys
	col = mix(col, mix(horizon, vec3(0.86, 0.9, 0.96), 0.5), gust * 0.7);
	COLOR = col;
}
