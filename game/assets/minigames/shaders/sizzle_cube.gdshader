// Sizzle Cube - the toy steak die. Vertex COLOR.r = face index / 5 (cube-local faces of the sim: 0 +X, 1 -X, 2 +Y,
// 3 -Y, 4 +Z, 5 -Z), UV = position on that face (0..1). Cook level per face 0..2 (1 = cooked, 2 = burnt) comes in
// through two instance uniforms. Raw pink with fat marbling -> seared caramel with grill marks -> check stamp -> char.
shader_type spatial;
render_mode unshaded;

instance uniform vec3 cook_a = vec3(0.0);     // faces 0..2
instance uniform vec3 cook_b = vec3(0.0);     // faces 3..5
instance uniform float flash = 0.0;

varying vec3 wn;
varying float face;

void vertex() {
	wn = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	face = COLOR.r * 5.0;
}

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x), f.y);
}

float seg(vec2 p, vec2 a, vec2 b) {
	vec2 pa = p - a, ba = b - a;
	return length(pa - ba * clamp(dot(pa, ba) / dot(ba, ba), 0.0, 1.0));
}

void fragment() {
	int fi = int(face + 0.5);
	float cook = fi == 0 ? cook_a.x : fi == 1 ? cook_a.y : fi == 2 ? cook_a.z : fi == 3 ? cook_b.x : fi == 4 ? cook_b.y : cook_b.z;
	vec2 uv = UV;
	vec2 fo = vec2(float(fi) * 3.7, float(fi) * 1.3);
	// raw meat: pink with white fat marbling
	vec3 raw = vec3(0.98, 0.50, 0.55);
	float marb = noise(uv * vec2(3.0, 9.0) + fo) + 0.5 * noise(uv * vec2(7.0, 17.0) + fo * 2.0);
	raw = mix(raw, vec3(1.0, 0.86, 0.84), smoothstep(0.95, 1.1, marb));
	raw = mix(raw, vec3(0.90, 0.36, 0.44), smoothstep(0.55, 0.3, marb) * 0.5);
	// seared: caramel brown, darker speckle
	vec3 seared = mix(vec3(0.80, 0.47, 0.22), vec3(0.62, 0.33, 0.15), noise(uv * 6.0 + fo));
	vec3 burnt = mix(vec3(0.26, 0.17, 0.17), vec3(0.16, 0.11, 0.13), noise(uv * 8.0 + fo));
	float k = smoothstep(0.05, 1.0, cook);
	vec3 col = mix(raw, seared, k);
	// grill marks: diagonal bars that darken as the face cooks
	float bars = 1.0 - smoothstep(0.10, 0.16, abs(fract((uv.x + uv.y) * 2.5 + 0.25) - 0.5));
	col = mix(col, vec3(0.30, 0.16, 0.12), bars * smoothstep(0.35, 0.9, cook) * 0.9);
	col = mix(col, burnt, smoothstep(1.3, 2.0, cook) * 0.92);
	// done stamp: cream sticker with a gold star (reads the same whichever way the face is turned)
	float done = step(0.995, cook) * (1.0 - smoothstep(1.5, 1.9, cook) * 0.6);
	vec2 c = uv - vec2(0.5);
	float disc = 1.0 - smoothstep(0.26, 0.28, length(c));
	float ring = (1.0 - smoothstep(0.30, 0.32, length(c))) - disc;
	float sg = 6.2831853 / 5.0;
	float sa = abs(mod(atan(c.x, -c.y) + sg * 0.5, sg) - sg * 0.5);
	float se = 0.45 * sin(sg * 0.5) / (sin(sa) + 0.45 * sin(sg * 0.5 - sa));
	float star = 1.0 - smoothstep(se * 0.21 - 0.012, se * 0.21, length(c));
	col = mix(col, vec3(0.227, 0.137, 0.282), ring * done);
	col = mix(col, vec3(1.0, 0.97, 0.90), disc * done);
	col = mix(col, vec3(1.0, 0.72, 0.16), star * done);
	// rounded edge darkening (sticker ink feel) and toon light
	vec2 e = abs(uv - 0.5) * 2.0;
	float edge = smoothstep(0.86, 1.0, max(e.x, e.y));
	col = mix(col, col * 0.62, edge);
	float lit = smoothstep(-0.03, 0.03, dot(normalize(wn), normalize(vec3(-0.42, 0.66, 0.62))) + 0.1);
	col = mix(col * 0.76 * vec3(0.92, 0.82, 0.95), col, lit);
	ALBEDO = mix(col, vec3(1.0), flash);
}
