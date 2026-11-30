// Sizzle Cube - the stainless frying pan (body, rolled rim, handle). Lit by hand (unshaded mode, same key light as
// the rest of the minigame): a soft "kitchen" environment reflection with a window highlight, an anisotropic
// highlight stretched across the circular spin-brushing (the radial streak of a real spun steel pan), Fresnel rim,
// a seasoned / heat-tinted cooking surface and a sooty underside, and the cube's soft contact shadow.
// Vertex COLOR.r: 0 = cooking surface (inside), ~0.2 = rim, 1 = outside / handle steel. Local Y up, pan floor at y = 0.
shader_type spatial;
render_mode unshaded;

uniform vec3 key_dir = vec3(-0.5, 0.8, 0.15);
uniform float floor_r = 0.44;
uniform vec3 back_dir = vec3(0.1, 0.75, -0.65);   // a lamp behind the pan (the bright radial streak on the floor)
uniform float detail = 1.0;                       // 0 for tiny split-screen cells: skip the fine brushing
instance uniform vec4 shadow = vec4(0.0, 0.0, 0.0, 0.0);   // cube x, z (pan local), height of its base, size
instance uniform float heat = 1.0;

varying vec3 lp;
varying vec3 wpos;
varying vec3 wn;
varying vec3 wt;
varying float part;

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x), f.y);
}
float fbm(vec2 p) { return 0.5 * noise(p) + 0.25 * noise(p * 2.03 + 1.7) + 0.125 * noise(p * 4.1 + 3.1); }

void vertex() {
	lp = VERTEX;
	wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	wn = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	vec2 c = VERTEX.xz;
	vec3 tl = length(c) > 1e-4 ? normalize(vec3(-c.y, 0.0, c.x)) : vec3(1.0, 0.0, 0.0);
	wt = normalize((MODEL_MATRIX * vec4(tl, 0.0)).xyz);
	part = COLOR.r;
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

void fragment() {
	vec3 n = normalize(wn);
	if (!FRONT_FACING) n = -n;
	vec3 v = normalize(CAMERA_POSITION_WORLD - wpos);
	vec3 l = normalize(key_dir);
	vec3 t = normalize(wt - n * dot(wt, n));
	vec3 b = cross(n, t);
	float r = length(lp.xz);
	float ang = atan(lp.z, lp.x);
	bool inside = part < 0.1;
	bool outside = part > 0.6;
	// circular spin-brushing: fine concentric streaks
	float brush = 0.5;
	if (detail > 0.5) brush = noise(vec2(r * 700.0, ang * 3.0)) * 0.6 + noise(vec2(r * 190.0, ang * 1.5)) * 0.4;
	vec3 steel = vec3(0.60, 0.61, 0.63) * (0.9 + 0.2 * brush);
	// the cooking surface: seasoned centre (browned patina), a golden-blue heat tint ring toward the wall
	if (inside) {
		float pat = fbm(lp.xz * 9.0) * smoothstep(floor_r + 0.02, 0.05, r);
		steel = mix(steel, vec3(0.26, 0.21, 0.17), (0.35 + 0.5 * pat) * heat * smoothstep(floor_r + 0.02, floor_r - 0.1, r));
		float ring = smoothstep(floor_r - 0.12, floor_r - 0.02, r) * smoothstep(floor_r + 0.12, floor_r + 0.03, r);
		vec3 tint = mix(vec3(0.66, 0.56, 0.42), vec3(0.46, 0.45, 0.58), smoothstep(floor_r - 0.04, floor_r + 0.08, r));
		steel = mix(steel, tint * (0.85 + 0.2 * brush), 0.18 * ring * heat);
		steel *= 0.82;
	}
	if (outside) {
		float soot = smoothstep(0.08, -0.03, lp.y);
		steel = mix(steel, vec3(0.20, 0.19, 0.19), soot * 0.8);
	}
	float nv = max(dot(n, v), 0.0);
	float fres = 0.08 + 0.92 * pow(1.0 - nv, 5.0);
	vec3 rf = reflect(-v, n);
	vec3 e = env(rf);
	float diff = max(dot(n, l), 0.0);
	// anisotropic highlight (Ward): rough across the brushing, sharp along it -> a radial streak
	vec3 hv = normalize(l + v);
	float ht = dot(hv, t) / 0.06, hb = dot(hv, b) / 0.55, hn = max(dot(hv, n), 0.05);
	float aniso = exp(-(ht * ht + hb * hb) / (hn * hn)) * step(0.0, dot(n, l));
	vec3 hb2 = normalize(normalize(back_dir) + v);
	float bt = dot(hb2, t) / 0.04, bb = dot(hb2, b) / 0.25, bn2 = max(dot(hb2, n), 0.05);
	float aniso2 = exp(-(bt * bt + bb * bb) / (bn2 * bn2)) * step(0.0, dot(n, normalize(back_dir)));
	// the seasoned floor is less of a mirror than the polished wall
	float mirror = inside ? mix(0.16, 0.55, smoothstep(floor_r - 0.05, floor_r + 0.06, r)) : 0.55;
	vec3 col = steel * (0.16 + 0.32 * diff) + e * steel * mix(mirror, 1.0, fres) + vec3(1.0, 0.97, 0.92) * (aniso * 0.5 + aniso2 * 0.3) * (inside ? mix(0.3, 1.0, smoothstep(floor_r - 0.05, floor_r + 0.06, r)) : 1.0);
	col += e * fres * 0.35;
	// the cube's soft shadow on the floor (offset away from the key light by the cube's height)
	if (inside && shadow.w > 0.0) {
		vec2 sc = shadow.xy - l.xz / max(l.y, 0.3) * shadow.z * 0.6;
		float d = length(max(abs(lp.xz - sc) - vec2(shadow.w * 0.42), 0.0));
		float sh = smoothstep(0.05 + shadow.z * 0.5, 0.0, d) * mix(0.7, 0.25, clamp(shadow.z * 2.0, 0.0, 1.0));
		col *= 1.0 - sh;
	}
	ALBEDO = min(col, vec3(1.15));
}
