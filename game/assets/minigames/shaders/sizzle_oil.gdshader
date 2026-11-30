// Sizzle Cube - the film of hot oil on the pan floor (a disc in pan-local space, y = oil level). Transparent amber,
// glossy: environment reflection + sharp key-light glints on a rippling surface, tiny bubbles everywhere and a
// boiling ring around the cube that is most violent while a raw face sears (`sizzle`), ripples from impacts and
// tosses (`agitation`), oil pooling toward the low side when the pan tilts (`pool`), the cube's contact shadow.
shader_type spatial;
render_mode unshaded, blend_premul_alpha, depth_draw_never, cull_disabled;

uniform vec3 key_dir = vec3(-0.5, 0.8, 0.15);
uniform float radius = 0.48;
uniform vec3 back_dir = vec3(0.1, 0.75, -0.65);           // a lamp behind the pan: the glints on the oil
uniform float detail = 1.0;                       // 0 for tiny cells: no small bubbles
instance uniform vec4 cube = vec4(0.0, 0.0, 0.0, 0.48);    // cube x, z (pan local), height of its base, size
instance uniform float sizzle = 0.0;              // 0..1 searing activity under the cube
instance uniform float agitation = 0.0;           // 0..1 recent impacts / toss
instance uniform vec2 pool = vec2(0.0);           // downhill direction × amount (pan tilt)

varying vec3 lp;
varying vec3 wpos;

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
vec2 hash2(vec2 p) { return vec2(hash(p), hash(p + 19.19)); }
float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x), f.y);
}

// bubbles: one per cell, each with its own life cycle; returns (ring brightness, dark centre)
vec2 bubbles(vec2 p, float scale, float density, float speed) {
	vec2 g = p * scale;
	vec2 id = floor(g);
	vec2 res = vec2(0.0);
	for (int y = -1; y <= 1; y++)
	for (int x = -1; x <= 1; x++) {
		vec2 c = id + vec2(float(x), float(y));
		vec2 h = hash2(c);
		if (h.x > density) continue;
		float life = fract(TIME * speed * (0.6 + h.y) + h.x * 7.0);
		float rad = 0.18 + 0.22 * h.y;
		rad *= smoothstep(0.0, 0.25, life) * (1.0 - smoothstep(0.85, 1.0, life));
		vec2 o = c + 0.2 + 0.6 * hash2(c + 3.3);
		float d = length(g - o);
		float ring = smoothstep(rad, rad - 0.08, d) * smoothstep(rad - 0.2, rad - 0.06, d);
		res.x = max(res.x, ring);
		res.y = max(res.y, smoothstep(rad - 0.05, rad - 0.15, d) * step(0.01, rad));
	}
	return res;
}

// a dim kitchen around the pan: a big window to the upper left, a lamp behind, the warm hob below
vec3 env(vec3 r) {
	float up = r.y;
	float a = atan(r.x, r.z);
	vec3 c = mix(vec3(0.05, 0.045, 0.05), vec3(0.24, 0.23, 0.25), smoothstep(-0.4, 0.3, up));
	c = mix(c, vec3(0.42, 0.40, 0.40), smoothstep(0.65, 0.98, up));
	c += vec3(0.8, 0.77, 0.72) * smoothstep(0.5, 0.15, abs(a + 1.0)) * smoothstep(0.05, 0.35, up) * smoothstep(0.95, 0.65, up);
	c += vec3(0.5, 0.46, 0.40) * smoothstep(0.22, 0.12, abs(a - 2.75)) * smoothstep(0.55, 0.68, up) * smoothstep(0.93, 0.82, up);
	c += vec3(0.20, 0.11, 0.06) * smoothstep(0.0, -0.4, up);
	return c;
}

void vertex() {
	lp = VERTEX;
	wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 p = lp.xz;
	float r = length(p);
	vec2 cp = cube.xy;
	float half_s = cube.w * 0.5;
	// distance to the cube's footprint (axis-aligned approximation, rounded)
	vec2 dq = abs(p - cp) - vec2(half_s * 0.92);
	float dbox = length(max(dq, 0.0)) + min(max(dq.x, dq.y), 0.0);
	float near = cube.z < 0.05 ? smoothstep(0.16, 0.0, dbox) : 0.0;
	// surface: slow swell + ripples (stronger when agitated), a ring wave around the searing cube
	float t = TIME;
	float amp = 0.12 + 0.45 * agitation;
	vec2 grad = vec2(0.0);
	grad += amp * 0.6 * vec2(cos(p.x * 23.0 + t * 1.7), cos(p.y * 19.0 - t * 1.3));
	grad += amp * 0.4 * vec2(cos((p.x + p.y) * 41.0 - t * 4.1), cos((p.x - p.y) * 37.0 + t * 3.3));
	float dc = length(p - cp);
	grad += (p - cp) / max(dc, 1e-3) * sin(dc * 90.0 - t * 18.0) * near * (0.6 + 1.4 * sizzle);
	vec3 n = normalize(vec3(-grad.x * 0.03, 1.0, -grad.y * 0.03));
	n = normalize((MODEL_MATRIX * vec4(n, 0.0)).xyz);
	vec3 v = normalize(CAMERA_POSITION_WORLD - wpos);
	vec3 l = normalize(key_dir);
	float nv = max(dot(n, v), 0.0);
	float fres = 0.04 + 0.96 * pow(1.0 - nv, 5.0);
	vec3 refl = env(reflect(-v, n));
	float spec = pow(max(dot(reflect(-l, n), v), 0.0), 220.0);
	float spec2 = pow(max(dot(reflect(-l, n), v), 0.0), 30.0);
	vec3 lb = normalize(back_dir);
	float glint = pow(max(dot(reflect(-lb, n), v), 0.0), 400.0) * 3.0 + pow(max(dot(reflect(-lb, n), v), 0.0), 40.0) * 0.12;
	// bubbles: sparse fine ones all over (hot oil), a dense boiling rim around the cube while it sears
	vec2 bz = vec2(0.0);
	if (detail > 0.5) bz = bubbles(p, 40.0, 0.02 + 0.2 * agitation, 0.9) * 0.6;
	float ring_zone = smoothstep(0.06, 0.01, dbox) * step(0.005, dbox) * (0.25 + 0.75 * sizzle) * (cube.z < 0.03 ? 1.0 : 0.0);
	vec2 bn = ring_zone > 0.001 ? bubbles(p + vec2(3.7, 1.3), 85.0, 0.8, 1.6 + 2.0 * sizzle) : vec2(0.0);
	float bub = max(bz.x, bn.x * ring_zone);
	float bubDark = max(bz.y * 0.5, bn.y * ring_zone);
	// contact shadow of the cube
	vec2 sc = cp - l.xz / max(l.y, 0.3) * cube.z * 0.6;
	vec2 sq = abs(p - sc) - vec2(half_s * 0.85);
	float sd = length(max(sq, 0.0));
	float sh = smoothstep(0.05 + cube.z * 0.5, 0.0, sd) * mix(0.55, 0.2, clamp(cube.z * 2.0, 0.0, 1.0));

	float edge = smoothstep(radius, radius - 0.05, r);
	// premultiplied: the film dims and tints the steel under it (more where it pools), and adds its reflection,
	// sharp glints and the bubbles on top
	float pooled = clamp(0.5 + dot(p, pool) * 3.0, 0.0, 1.0);
	float film = (0.2 + 0.12 * pooled + 0.2 * near * sizzle) * edge;
	vec3 amber = vec3(0.95, 0.66, 0.18);
	vec3 col = amber * film * 0.3 * (1.0 - sh);
	// the meniscus where the oil meets the wall: a thin bright line
	float men = smoothstep(radius - 0.035, radius - 0.012, r) * smoothstep(radius, radius - 0.012, r);
	col += vec3(1.0, 0.9, 0.62) * men * 0.35;
	col += refl * fres * 0.45 * edge;
	col += vec3(1.0, 0.97, 0.9) * (spec * 3.0 + spec2 * 0.12 + glint) * edge * (1.0 - sh * 0.7);
	col += vec3(1.0, 0.93, 0.75) * bub * 0.3 * edge;
	col *= 1.0 - bubDark * 0.3;
	ALBEDO = col;
	ALPHA = clamp(film + bubDark * 0.15 * edge + sh * 0.5 * edge + men * 0.2, 0.0, 1.0);
}
