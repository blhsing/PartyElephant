// The living room beyond the Snow Globe's glass: warm wall with a night-snow window, a fireplace glow, floor lamps, string-light bokeh and dark furniture
// silhouettes, all soft (the camera is far from it). Static (no TIME) so the radiance map used for reflections is built once.
shader_type sky;

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }

float bokeh(vec2 uv, vec2 c, float r) { return 1.0 - smoothstep(r * 0.55, r, length(uv - c)); }

void sky() {
	vec3 d = EYEDIR;
	float h = d.y;
	float az = atan(d.x, -d.z);                 // -pi..pi, 0 = north
	vec3 col;
	// floor / wall / ceiling
	vec3 floor_c = vec3(0.10, 0.060, 0.045);
	vec3 wall_c = vec3(0.34, 0.20, 0.14);
	vec3 ceil_c = vec3(0.20, 0.14, 0.12);
	col = mix(floor_c, wall_c, smoothstep(-0.35, 0.02, h));
	col = mix(col, ceil_c, smoothstep(0.15, 0.75, h));
	// wainscot panelling
	float panel = smoothstep(0.0, 0.01, 0.12 - h) * smoothstep(-0.2, -0.15, h);
	col = mix(col, vec3(0.16, 0.09, 0.06), panel * 0.6);
	// window: a tall bright rectangle with night snow
	float wa = abs(az - 2.6);
	if (wa < 0.55 && h > -0.05 && h < 0.55) {
		float inx = smoothstep(0.55, 0.50, wa) * smoothstep(-0.05, 0.0, h) * smoothstep(0.55, 0.5, h);
		vec3 night = mix(vec3(0.07, 0.10, 0.24), vec3(0.22, 0.30, 0.52), smoothstep(0.0, 0.5, h));
		vec2 g = vec2(az * 55.0, h * 70.0 + az * 3.0);
		float flake = step(0.93, hash(floor(g))) * (1.0 - smoothstep(0.1, 0.45, length(fract(g) - 0.5)));
		night += vec3(flake) * 0.9;
		float mullion = step(abs(fract((az - 2.05) * 3.6) - 0.5), 0.03) + step(abs(h - 0.25), 0.012);
		night = mix(night, vec3(0.45, 0.33, 0.22), clamp(mullion, 0.0, 1.0));
		col = mix(col, night * 1.4, inx);
	}
	// fireplace: low warm glow
	vec2 fp = vec2(az - 1.15, h + 0.03);
	float fire = exp(-dot(fp * vec2(2.3, 5.5), fp * vec2(2.3, 5.5)));
	col += vec3(1.5, 0.55, 0.16) * fire * 1.1;
	col = mix(col, vec3(0.06, 0.04, 0.035), smoothstep(0.30, 0.26, abs(fp.x)) * smoothstep(0.0, -0.01, h - 0.20) * 0.0);
	// floor lamps: soft yellow discs at three bearings
	for (int i = 0; i < 3; i++) {
		float a = -2.3 + float(i) * 2.2 + 0.4 * float(i * i);
		vec2 q = vec2(az - a, h - (0.17 + 0.03 * float(i)));
		float lamp = exp(-dot(q * vec2(7.0, 9.0), q * vec2(7.0, 9.0)));
		col += vec3(1.4, 0.95, 0.5) * lamp * 1.3;
		col += vec3(0.8, 0.5, 0.25) * exp(-dot(q * vec2(2.0, 2.6), q * vec2(2.0, 2.6))) * 0.22;
	}
	// string-light bokeh along the wall
	vec2 g2 = vec2(az * 9.0, h * 14.0);
	vec2 id = floor(g2);
	float rnd = hash(id);
	if (rnd > 0.62 && h > 0.02 && h < 0.7) {
		vec2 c = id + 0.5 + (vec2(hash(id + 3.1), hash(id + 7.7)) - 0.5) * 0.5;
		float b = bokeh(g2, c, 0.28 + 0.18 * hash(id + 1.3));
		vec3 bc = mix(vec3(1.0, 0.6, 0.25), vec3(0.4, 0.8, 1.0), step(0.5, hash(id + 9.1)));
		bc = mix(bc, vec3(1.0, 0.35, 0.4), step(0.8, hash(id + 5.5)));
		col += bc * b * 0.55;
	}
	// dark furniture silhouettes near the horizon (sofa, bookcase, plant)
	float sil = 0.04 + 0.09 * smoothstep(0.35, 0.0, abs(sin(az * 1.5 + 0.4))) + 0.08 * smoothstep(0.8, 1.0, sin(az * 3.7 + 1.0));
	if (h < sil && h > -0.2) col = mix(col, vec3(0.04, 0.025, 0.025), 0.85);
	if (h < -0.25) col = mix(col, vec3(0.05, 0.035, 0.03), 0.4);
	COLOR = col;
}
