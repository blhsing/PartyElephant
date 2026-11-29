// Opaque toy surface in the slot colour of a player with the slot pattern (DESIGN 6): 0 solid, 1 dots, 2 stripes.
// Vertex colour multiplies in (white = slot colour); vertex alpha < 0.5 marks trim parts that keep their own colour.
shader_type spatial;
render_mode unshaded, cull_disabled;

instance uniform vec4 color : source_color = vec4(1.0, 0.3, 0.3, 1.0);
instance uniform vec4 color2 : source_color = vec4(1.0);
instance uniform float pattern = 0.0;
instance uniform float flash = 0.0;
uniform float pattern_scale = 3.0;
uniform vec3 key_dir = vec3(-0.42, 0.66, 0.62);

varying vec3 lp;
varying vec3 wn;

void vertex() {
	lp = VERTEX;
	wn = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	vec3 base = color.rgb;
	float pat = 0.0;
	vec2 pc = lp.xz + lp.y * vec2(0.37, 0.93);
	if (pattern > 1.5) {
		pat = step(0.5, fract((pc.x + pc.y) * pattern_scale * 0.8));
	} else if (pattern > 0.5) {
		vec2 q = fract(pc * pattern_scale + 0.5) - 0.5;
		pat = 1.0 - smoothstep(0.2, 0.24, length(q));
	}
	base = mix(base, color2.rgb, pat);
	base = mix(COLOR.rgb, base * COLOR.rgb, step(0.5, COLOR.a));
	vec3 n = normalize(wn);
	if (!FRONT_FACING) { n = -n; }
	float lit = smoothstep(-0.03, 0.03, dot(n, normalize(key_dir)) + 0.1);
	vec3 col = mix(base * 0.76 * vec3(0.90, 0.80, 0.95), base, lit);
	ALBEDO = mix(col, vec3(1.0), flash);
}
