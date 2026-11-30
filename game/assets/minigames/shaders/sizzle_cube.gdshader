// Sizzle Cube - the steak cube. Vertex COLOR.r = face index / 5 (cube-local faces of the sim: 0 +X, 1 -X, 2 +Y,
// 3 -Y, 4 +Z, 5 -Z), UV = position on that face (0..1). Cook level per face 0..2 (1 = cooked, 2 = burnt) comes in
// through two instance uniforms. Raw: deep red muscle with grain and white fat marbling, wet sheen. Searing: the
// face greys at the edges first, then turns golden-brown with a bumpy Maillard crust and oily glints; burnt: dark
// char. Lit by hand (unshaded mode): wrapped key light, warm bounce from the pan, a wet specular, a little rim.
shader_type spatial;
render_mode unshaded;

uniform vec3 key_dir = vec3(-0.5, 0.8, 0.15);
uniform float detail = 1.0;                   // 0 for tiny cells: no bump
instance uniform vec3 cook_a = vec3(0.0);     // faces 0..2
instance uniform vec3 cook_b = vec3(0.0);     // faces 3..5
instance uniform float flash = 0.0;

varying vec3 wn;
varying vec3 wpos;
varying vec3 wu;
varying vec3 ww;
varying float face;

void vertex() {
	wn = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	face = COLOR.r * 5.0;
	int fi = int(face + 0.5);
	vec3 fn = fi == 0 ? vec3(1, 0, 0) : fi == 1 ? vec3(-1, 0, 0) : fi == 2 ? vec3(0, 1, 0) : fi == 3 ? vec3(0, -1, 0) : fi == 4 ? vec3(0, 0, 1) : vec3(0, 0, -1);
	vec3 u = abs(fn.y) > 0.5 ? vec3(1, 0, 0) : normalize(cross(vec3(0, 1, 0), fn));
	vec3 w = cross(fn, u);
	wu = normalize((MODEL_MATRIX * vec4(u, 0.0)).xyz);
	ww = normalize((MODEL_MATRIX * vec4(w, 0.0)).xyz);
}

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
vec2 grad2(vec2 p) { float a = 6.2831853 * fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); return vec2(cos(a), sin(a)); }
// gradient noise, 0..1 (value noise looked blocky on the big cube faces)
float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	vec2 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
	float a = dot(grad2(i), f), b = dot(grad2(i + vec2(1.0, 0.0)), f - vec2(1.0, 0.0));
	float c = dot(grad2(i + vec2(0.0, 1.0)), f - vec2(0.0, 1.0)), d = dot(grad2(i + vec2(1.0, 1.0)), f - vec2(1.0, 1.0));
	return 0.5 + 0.75 * mix(mix(a, b, u.x), mix(c, d, u.x), u.y);
}
float fbm(vec2 p) { return 0.5 * noise(p) + 0.25 * noise(p * 2.07 + 5.2) + 0.125 * noise(p * 4.3 + 1.3) + 0.0625 * noise(p * 8.9 + 7.7); }

// height of the crust / meat surface (for the bump)
float crust_h(vec2 uv, vec2 fo, float k) {
	float lumpy = fbm(uv * 7.0 + fo) - 0.5;
	float pits = smoothstep(0.72, 0.86, noise(uv * 18.0 + fo * 2.0));
	return mix(0.25 * lumpy, lumpy - 0.35 * pits, smoothstep(0.2, 0.9, k));
}

void fragment() {
	int fi = int(face + 0.5);
	float cook = fi == 0 ? cook_a.x : fi == 1 ? cook_a.y : fi == 2 ? cook_a.z : fi == 3 ? cook_b.x : fi == 4 ? cook_b.y : cook_b.z;
	vec2 uv = UV;
	vec2 fo = vec2(float(fi) * 3.7, float(fi) * 1.3);
	// the grain runs along one axis of the cube (faces 0/1 and 4/5 show it as stripes, 2/3 as end grain dots)
	bool endGrain = fi == 2 || fi == 3;
	vec2 g = endGrain ? uv * 7.0 : vec2(uv.x * 3.0 + noise(uv * 4.0 + fo) * 1.2, uv.y * 8.0 + noise(uv * 3.0 + fo + 5.0) * 2.0);
	// ---- raw meat ----
	float fib = noise(g + fo) * 0.6 + noise(g * 2.1 + fo) * 0.4;
	vec3 raw = mix(vec3(0.30, 0.025, 0.04), vec3(0.47, 0.06, 0.075), fib);
	// marbling: thin branching fat veins
	float m = abs(fbm(uv * vec2(3.0, 4.5) + fo * 0.7) - 0.5);
	float vein = smoothstep(0.025, 0.002, m) * smoothstep(0.5, 0.72, noise(uv * 3.0 + fo + 9.0)) * 0.45;
	float fleck = smoothstep(0.7, 0.82, noise(uv * 17.0 + fo * 3.0)) * 0.12;
	raw = mix(raw, vec3(0.78, 0.52, 0.48), clamp(vein + fleck, 0.0, 1.0));
	// ---- searing: a patchy front from the edges inward ----
	vec2 e = abs(uv - 0.5) * 2.0;
	float edge = max(e.x, e.y);
	float local = cook + (fbm(uv * 6.0 + fo) - 0.5) * 0.35 + edge * 0.12;
	vec3 grey = vec3(0.30, 0.15, 0.12);
	vec3 golden = mix(vec3(0.45, 0.17, 0.035), vec3(0.60, 0.27, 0.065), noise(uv * 6.0 + fo));
	vec3 crust = mix(vec3(0.33, 0.12, 0.028), vec3(0.18, 0.06, 0.014), smoothstep(0.3, 0.7, fbm(uv * 5.0 + fo)));
	float speck = smoothstep(0.72, 0.84, noise(uv * 38.0 + fo * 5.0)) * 0.5;
	crust = mix(crust, vec3(0.07, 0.03, 0.012), speck * 0.6);
	vec3 col = raw;
	col = mix(col, grey, smoothstep(0.05, 0.35, local));
	col = mix(col, golden, smoothstep(0.3, 0.7, local));
	col = mix(col, crust, smoothstep(0.65, 1.05, local));
	col *= 1.0 - 0.25 * smoothstep(0.75, 1.0, edge) * smoothstep(0.6, 1.0, local);
	// fat that rendered: lighter golden streaks in the crust
	col = mix(col, vec3(0.62, 0.36, 0.12), vein * smoothstep(0.5, 1.0, local) * 0.5);
	// burnt: char
	float burn = smoothstep(1.2, 1.9, local);
	vec3 charc = mix(vec3(0.05, 0.028, 0.02), vec3(0.015, 0.012, 0.012), smoothstep(0.4, 0.7, fbm(uv * 9.0 + fo)));
	col = mix(col, charc, burn);
	// ---- lighting ----
	vec3 n = normalize(wn);
	if (detail > 0.5 && edge < 0.9) {
		float h0 = crust_h(uv, fo, local), eps = 0.01;
		float hx = crust_h(uv + vec2(eps, 0.0), fo, local), hy = crust_h(uv + vec2(0.0, eps), fo, local);
		float bump = mix(0.25, 0.9, smoothstep(0.2, 1.0, local));
		n = normalize(n - (wu * (hx - h0) - ww * (hy - h0)) / eps * 0.03 * bump);
	}
	vec3 l = normalize(key_dir);
	vec3 v = normalize(CAMERA_POSITION_WORLD - wpos);
	float ndl = dot(n, l);
	float wrap = clamp((ndl + 0.15) / 1.15, 0.0, 1.0);
	vec3 lit = col * (0.16 + 0.95 * wrap + 0.22 * max(dot(n, v), 0.0));
	// warm bounce from the hot pan below, cool sky fill from above
	lit += col * vec3(0.30, 0.17, 0.08) * clamp(-n.y, 0.0, 1.0);
	lit += col * vec3(0.06, 0.06, 0.09) * clamp(n.y, 0.0, 1.0);
	// wet / oily sheen: raw meat is moist, the crust has oily glints
	vec3 hv = normalize(l + v);
	float gloss = mix(60.0, 90.0, smoothstep(0.4, 1.0, local));
	float sheen = mix(0.3, 0.9 * smoothstep(0.45, 0.8, noise(uv * 16.0 + fo)), smoothstep(0.3, 0.9, local)) * (1.0 - burn * 0.8);
	lit += vec3(1.0, 0.96, 0.9) * pow(max(dot(n, hv), 0.0), gloss) * sheen * 1.6;
	float rim = pow(1.0 - max(dot(n, v), 0.0), 3.0);
	lit += col * rim * 0.25;
	ALBEDO = mix(lit, vec3(1.0, 0.92, 0.7), flash);
}
