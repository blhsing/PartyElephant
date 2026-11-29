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

	// danger wedge
	if (mode > 0.5 && show > 0.0) {
		float m = (1.0 - smoothstep(-0.02, 0.02, arc)) * show;
		float pulse = 0.5 + 0.5 * sin(TIME * mix(5.0, 22.0, heat));
		vec3 hot = mix(vec3(1.0, 0.70, 0.10), vec3(0.98, 0.16, 0.22), clamp(mode - 1.0, 0.0, 1.0) * (0.55 + 0.45 * heat));
		float fill = mode > 1.5 ? 0.74 + 0.22 * pulse * (0.4 + 0.6 * heat) : 0.62 + 0.10 * pulse;
		// spotlight streaks from the pillar
		fill *= 0.86 + 0.14 * sin(d * 60.0 - TIME * 3.0);
		col = mix(col, hot, m * fill);
		// seams glow inside the wedge
		col = mix(col, vec3(1.0, 0.92, 0.6), m * (1.0 - smoothstep(0.03, 0.09, seam)) * (0.5 + 0.5 * heat));
		// the tiles in the wedge rattle (flicker per tile) harder as the countdown runs out
		if (mode > 1.5 && mode < 2.5) { col *= 1.0 + 0.12 * heat * m * sin(TIME * 45.0 + id * 5.3); }
		// hazard stripe border
		float border = (1.0 - smoothstep(0.26, 0.30, abs(arc + 0.16))) * show;
		float stripe = step(0.5, fract((r + arc * 0.0) * 1.6 + d * 0.0));
		vec3 hz = mix(vec3(0.227, 0.137, 0.282), vec3(1.0, 0.79, 0.24), stripe);
		col = mix(col, hz, border * step(arc, 0.14) * step(-0.46, arc));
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
