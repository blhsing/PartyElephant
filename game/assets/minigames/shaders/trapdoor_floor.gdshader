// Trapdoor Twirl - the ring floor of 24 wooden toy tiles with the sweeping danger wedge(s).
// Angles follow the sim: atan2(z_sim, x) with z_sim = -z in Godot.
shader_type spatial;
render_mode unshaded;

uniform float ri = 2.2;
uniform float ro = 8.0;
uniform float angle = 0.0;       // centre of the first sector
uniform float width = 1.57;      // sector width (rad)
uniform int sectors = 1;
uniform float mode = 0.0;        // 0 rest, 1 sweep, 2 countdown, 3 open
uniform float heat = 0.0;        // 0..1 during the countdown (1 = about to drop)
uniform float show = 1.0;        // sector visibility 0..1
uniform float safe_glow = 0.0;   // 1: most of the ring is trap, so the safe remainder glows green
uniform float blur = 0.0;        // signed smear (rad) behind the wedge while it spins fast (roulette streaks)

varying vec2 p;

void vertex() { p = vec2(VERTEX.x, -VERTEX.z); }

float hash(float n) { return fract(sin(n * 91.345) * 47453.5453); }

void fragment() {
	float r = length(p);
	float an = atan(p.y, p.x);
	// distance (rad) to the nearest sector centre
	float seg = 6.2831853 / float(sectors);
	float d = abs(mod(an - angle + seg * 0.5, seg) - seg * 0.5);
	float inside = d - width * 0.5;      // < 0 inside
	float arc = inside * r;              // metres to the sector edge
	if (mode > 2.5 && arc < 0.0) { discard; }

	// tiles
	float tiles = 24.0;
	float ta = (an + 3.14159265) / 6.2831853 * tiles;
	float id = floor(ta);
	float tf = fract(ta);
	vec3 wood_a = vec3(0.96, 0.76, 0.50), wood_b = vec3(0.86, 0.60, 0.38);
	vec3 col = mix(wood_a, wood_b, mod(id, 2.0));
	col *= 0.94 + 0.10 * hash(id * 3.1 + floor(r * 1.4));
	// plank grain along the radius
	col *= 0.97 + 0.03 * sin(tf * 40.0 + hash(id) * 6.0);
	// two decorative rings
	float mid = (ri + ro) * 0.5;
	float ring = 1.0 - smoothstep(0.03, 0.06, abs(r - mid));
	col = mix(col, vec3(0.72, 0.42, 0.26), ring * 0.8);
	// seams
	float seam = min(tf, 1.0 - tf) * r * 6.2831853 / tiles;
	col = mix(col, vec3(0.42, 0.24, 0.20), 1.0 - smoothstep(0.02, 0.05, seam));
	// little star stamp per tile
	vec2 q = vec2((tf - 0.5) * r * 6.2831853 / tiles, r - mix(ri, ro, 0.75));
	float st = 1.0 - smoothstep(0.10, 0.13, length(q));
	col = mix(col, mix(vec3(1.0, 0.79, 0.24), vec3(0.95, 0.21, 0.29), mod(id, 3.0) * 0.5), st * 0.55);

	// danger wedge: saturated, striped and moving; the safe floor dims so the contrast is unmistakable
	if (mode > 0.5 && show > 0.0) {
		float m = 1.0 - smoothstep(-0.02, 0.02, arc);
		float sharp = 1.0 - smoothstep(0.12, 0.5, abs(blur));
		if (abs(blur) > 0.02) {
			// motion streak: the wedge smeared back along its path, fading out
			float acc = m;
			for (int i = 1; i <= 6; i++) {
				float off = blur * float(i) / 6.0;
				float di = abs(mod(an - angle + off + seg * 0.5, seg) - seg * 0.5);
				acc += (1.0 - smoothstep(-0.02, 0.02, (di - width * 0.5) * r)) * (1.0 - float(i) / 7.0);
			}
			m = clamp(max(m, acc / 4.0), 0.0, 1.0);
		}
		m *= show;
		float counting = clamp(mode - 1.0, 0.0, 1.0);
		col *= mix(1.0, mix(0.80, 0.55, counting), (1.0 - m) * show * (1.0 - safe_glow));
		if (safe_glow > 0.0) {
			// glowing safe zone: pine green, soft rays and sparkles, bright rim at its edges
			float sz = (1.0 - m) * show * safe_glow;
			vec3 safe = mix(vec3(0.15, 0.70, 0.42), vec3(0.62, 0.95, 0.70), 0.5 + 0.5 * sin(r * 2.2 - TIME * 3.0));
			col = mix(col, safe, sz * 0.78);
			vec2 sg = vec2(an * r * 1.6, r * 1.6);
			float sh = fract(sin(dot(floor(sg), vec2(127.1, 311.7))) * 43758.5453);
			float spk = step(0.86, sh) * (1.0 - smoothstep(0.08, 0.3, length(fract(sg) - 0.5))) * (0.5 + 0.5 * sin(TIME * 5.0 + sh * 40.0));
			col = mix(col, vec3(1.0), spk * sz);
			col = mix(col, vec3(1.0, 1.0, 0.85), (1.0 - smoothstep(0.0, 0.35, arc)) * step(0.0, arc) * sz);
		}
		float pulse = 0.5 + 0.5 * sin(TIME * mix(5.0, 22.0, heat));
		vec3 hot = mix(vec3(1.0, 0.46, 0.04), vec3(0.96, 0.08, 0.16), counting);
		vec3 hot2 = mix(vec3(1.0, 0.74, 0.16), vec3(1.0, 0.36, 0.30), counting);
		// bands running outward from the pillar
		float bands = step(0.5, fract(r * 0.75 - TIME * mix(1.2, 3.0, heat)));
		vec3 fillc = mix(hot, hot2, bands * 0.55);
		fillc = mix(fillc, vec3(1.0, 0.95, 0.75), counting * pulse * heat * 0.35);
		if (mode > 1.5 && mode < 2.5) { fillc *= 1.0 + 0.12 * heat * sin(TIME * 45.0 + id * 5.3); }
		col = mix(col, fillc, m * 0.94);
		col = mix(col, vec3(1.0, 0.95, 0.7), m * (1.0 - smoothstep(0.02, 0.07, seam)) * 0.6);
		// marching hazard border just inside both edges + white outer line
		float border = step(arc, 0.0) * step(-0.42, arc) * show * sharp;
		float dash = step(0.5, fract(r * 1.3 - TIME * 2.0));
		col = mix(col, mix(vec3(0.227, 0.137, 0.282), vec3(1.0, 0.86, 0.2), dash), border);
		col = mix(col, vec3(1.0), (1.0 - smoothstep(0.0, 0.07, abs(arc - 0.06))) * show * sharp);
	}
	if (mode > 2.5) {
		// rim of the open hole
		float edge = 1.0 - smoothstep(0.0, 0.12, arc);
		col = mix(col, vec3(0.227, 0.137, 0.282), edge * 0.8);
	}
	// inner / outer trims
	col = mix(col, vec3(0.95, 0.21, 0.29), 1.0 - smoothstep(0.10, 0.13, r - ri));
	col = mix(col, vec3(1.0, 0.79, 0.24), smoothstep(ro - 0.22, ro - 0.19, r));
	col = mix(col, vec3(0.227, 0.137, 0.282), smoothstep(ro - 0.05, ro - 0.03, r));
	ALBEDO = col;
}
