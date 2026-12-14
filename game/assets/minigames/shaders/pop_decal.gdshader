// Flat floor dressings of Jingle Pop: boost chevrons, slow puddles (syrup, tape, jelly, oil, slush), conveyor belts, switch plates.
// kind: 0 boost chevrons (animated emissive), 1 glossy translucent puddle, 2 conveyor belt (ribs and scrolling chevrons), 3 oil (rainbow sheen), 4 pressure plate.
shader_type spatial;
render_mode blend_mix, depth_draw_never, diffuse_burley, specular_schlick_ggx;

uniform int kind = 0;
uniform vec3 base : source_color = vec3(1.0, 0.8, 0.2);
uniform vec3 accent : source_color = vec3(1.0, 1.0, 1.0);
uniform vec2 size = vec2(6.0, 16.0);      // metres (x across, y along)
uniform float speed = 0.0;                // belt/chevron scroll (m/s along)
uniform float alpha = 0.92;
uniform float wobble = 0.0;

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float vnoise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

float chevron(vec2 p, float period) {
	float y = p.y + (speed < 0.0 ? -1.0 : 1.0) * abs(p.x) * 0.9;     // the tip points the way the pattern scrolls (the strip's travel direction)
	float f = fract(y / period);
	return smoothstep(0.0, 0.08, f) * (1.0 - smoothstep(0.42, 0.5, f));
}

void fragment() {
	vec2 p = (UV - 0.5) * size;      // metres from the centre; y = along (UV.y 0 is the far end)
	p.y = -p.y;
	vec2 e = abs(UV - 0.5) * 2.0;
	if (kind == 0) {
		float c = chevron(vec2(p.x, p.y - speed * TIME), 2.6);
		float edge = smoothstep(1.0, 0.82, max(e.x, e.y));
		float stripe = smoothstep(0.96, 0.9, e.x);
		ALBEDO = mix(vec3(0.07, 0.08, 0.075), base, c * stripe);
		EMISSION = base * c * stripe * (1.2 + 0.4 * sin(TIME * 2.0 - p.y * 0.5));
		ALPHA = alpha * edge * (0.55 + 0.45 * c);
		ROUGHNESS = 0.35;
	} else if (kind == 1 || kind == 3) {
		vec2 q = p * 0.35;
		float blob = vnoise(q + wobble * TIME * 0.4) * 0.7 + vnoise(q * 2.3 - 3.1) * 0.3;
		// lobed, per-patch outline (seeded by where the puddle sits) so it never reads as a disc
		vec2 v = (UV - 0.5) * 2.0;
		float ang = atan(v.x, v.y);
		float sd = fract(sin(dot(NODE_POSITION_WORLD.xz, vec2(12.9898, 78.233))) * 43758.5453) * 6.2832;
		float lobe = 0.08 * sin(2.0 * ang + sd) + 0.055 * sin(3.0 * ang + sd * 1.7) + 0.035 * sin(5.0 * ang + sd * 2.3) + 0.02 * sin(9.0 * ang + sd * 3.1);
		float shape = smoothstep(1.0, 0.55, length(v) * (0.92 + 0.3 * blob) / (0.9 + lobe));
		vec3 col = base * (0.7 + 0.5 * blob);
		if (kind == 3) col += 0.35 * vec3(0.5 + 0.5 * sin(blob * 18.0), 0.5 + 0.5 * sin(blob * 18.0 + 2.1), 0.5 + 0.5 * sin(blob * 18.0 + 4.2)) * 0.6;
		ALBEDO = col;
		ALPHA = alpha * shape;
		ROUGHNESS = 0.04;
		SPECULAR = 1.0;
		METALLIC = kind == 3 ? 0.4 : 0.0;
		EMISSION = base * 0.06;
		vec3 nn = normalize(vec3((blob - vnoise(q + vec2(0.1, 0.0))) * 1.2, 1.0, (blob - vnoise(q + vec2(0.0, 0.1))) * 1.2));
		NORMAL = normalize((VIEW_MATRIX * vec4(nn, 0.0)).xyz);
	} else if (kind == 2) {
		float rib = 0.5 + 0.5 * sin((p.y - speed * TIME) * 9.0);
		float c = chevron(vec2(p.x, p.y - speed * TIME), 2.2);
		vec3 rubber = vec3(0.045) * (0.8 + 0.4 * rib);
		float stripe = smoothstep(0.92, 0.86, e.x);
		ALBEDO = mix(rubber, accent, c * stripe * 0.9);
		ROUGHNESS = 0.85;
		ALPHA = 1.0;
	} else {
		float ring = smoothstep(0.9, 0.84, length(e)) ;
		float arrow = step(abs(p.x), 0.5 - (p.y + 0.6) * 0.3) * step(-0.8, p.y) * step(p.y, 0.7);
		ALBEDO = mix(base, vec3(0.1), arrow * 0.8) * ring;
		ROUGHNESS = 0.3; METALLIC = 0.3;
		EMISSION = base * 0.15 * ring;
		ALPHA = ring;
	}
}
