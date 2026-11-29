// CPU particle sprites (MgParticles): camera-facing quads, toy shapes drawn procedurally.
// Instance transform: origin = position, uniform scale = size. INSTANCE_CUSTOM: x shape, y rotation, z alpha.
shader_type spatial;
render_mode unshaded, depth_draw_never, cull_disabled, blend_mix, skip_vertex_transform, fog_disabled;

varying float shape;
varying float alpha;
varying vec2 q;

void vertex() {
	float s = length(MODEL_MATRIX[0].xyz);
	vec3 center = MODEL_MATRIX[3].xyz;
	float a = INSTANCE_CUSTOM.y;
	vec2 p = VERTEX.xy;
	q = p * 2.0;
	vec2 r = vec2(p.x * cos(a) - p.y * sin(a), p.x * sin(a) + p.y * cos(a));
	vec3 world = center + (INV_VIEW_MATRIX[0].xyz * r.x + INV_VIEW_MATRIX[1].xyz * r.y) * s;
	VERTEX = (VIEW_MATRIX * vec4(world, 1.0)).xyz;
	NORMAL = vec3(0.0, 0.0, 1.0);
	shape = INSTANCE_CUSTOM.x;
	alpha = INSTANCE_CUSTOM.z;
}

float star(vec2 p, float points, float inner) {
	float seg = 6.2831853 / points;
	float h = seg * 0.5;
	float a = abs(mod(atan(p.x, p.y) + h, seg) - h);
	float edge = inner * sin(h) / (sin(a) + inner * sin(h - a));
	return 1.0 - smoothstep(edge * 0.94 - 0.05, edge * 0.94, length(p));
}

void fragment() {
	float r = length(q);
	float m = 0.0;
	vec3 col = COLOR.rgb;
	int sh = int(shape + 0.5);
	if (sh == 0) {            // soft puff
		m = 1.0 - smoothstep(0.5, 1.0, r);
		col = mix(col, vec3(1.0), 0.25 * (1.0 - r));
	} else if (sh == 1) {     // 5-point star
		m = star(q, 5.0, 0.45);
	} else if (sh == 2) {     // 4-point sparkle
		vec2 a = abs(q);
		float d = pow(a.x, 0.55) + pow(a.y, 0.55);
		m = 1.0 - smoothstep(0.86, 0.98, d);
	} else if (sh == 3) {     // confetti rectangle
		vec2 a = abs(q);
		m = step(a.x, 0.9) * step(a.y, 0.5);
	} else if (sh == 4) {     // ring shockwave
		m = smoothstep(0.62, 0.72, r) * (1.0 - smoothstep(0.9, 1.0, r));
	} else if (sh == 5) {     // hard dot
		m = 1.0 - smoothstep(0.85, 0.98, r);
	} else {                  // 6: snowflake
		float an = atan(q.y, q.x);
		float arm = abs(sin(an * 3.0));
		m = (1.0 - smoothstep(0.08, 0.2, arm * r)) * (1.0 - smoothstep(0.85, 1.0, r));
		m = max(m, 1.0 - smoothstep(0.15, 0.25, r));
	}
	ALBEDO = col;
	ALPHA = m * alpha * COLOR.a;
}
