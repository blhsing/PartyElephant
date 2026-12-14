// Jingle Rally item effects drawn over a kart's body (GeometryInstance3D.material_overlay): mode 0 frost (Blizzard: packed snow on every
// upward face, a pale-blue ice glaze with glints elsewhere), mode 1 Golden Bell (a polished gold sheen that pulses with the ringing),
// mode 2 Shooting Star (a bright rainbow-gold shimmer running over the body). The shell sits a couple of centimetres out along the normal.
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back, diffuse_burley, specular_schlick_ggx;

uniform int mode = 0;
uniform float amount = 1.0;
uniform float inflate = 0.025;

varying vec3 lp;
varying vec3 wn;

void vertex() {
	lp = VERTEX;
	VERTEX += NORMAL * inflate;
	wn = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

float hash(vec3 p) { p = fract(p * 0.3183099 + 0.1); p *= 17.0; return fract(p.x * p.y * p.z * (p.x + p.y + p.z)); }

float noise(vec3 x) {
	vec3 i = floor(x); vec3 f = fract(x); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(mix(hash(i), hash(i + vec3(1, 0, 0)), f.x), mix(hash(i + vec3(0, 1, 0)), hash(i + vec3(1, 1, 0)), f.x), f.y),
		mix(mix(hash(i + vec3(0, 0, 1)), hash(i + vec3(1, 0, 1)), f.x), mix(hash(i + vec3(0, 1, 1)), hash(i + vec3(1, 1, 1)), f.x), f.y), f.z);
}

vec3 hue(float h) { return clamp(abs(fract(h + vec3(0.0, 2.0 / 3.0, 1.0 / 3.0)) * 6.0 - 3.0) - 1.0, 0.0, 1.0); }

void fragment() {
	float fres = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 2.0);
	if (mode == 0) {
		float n = noise(lp * 9.0) * 0.6 + noise(lp * 23.0) * 0.4;
		float top = smoothstep(0.15, 0.6, wn.y + (n - 0.5) * 0.5);
		vec3 ice = vec3(0.62, 0.82, 1.0);
		vec3 snow = vec3(0.96, 0.98, 1.0);
		ALBEDO = mix(ice, snow, top);
		ROUGHNESS = mix(0.08, 0.85, top);
		SPECULAR = 0.9;
		float glint = step(0.93, noise(lp * 40.0 + vec3(TIME * 0.4)));
		EMISSION = vec3(0.25, 0.55, 0.95) * fres * 0.9 + vec3(0.9, 0.97, 1.0) * glint * 1.2;
		ALPHA = clamp(0.42 + top * 0.55 + fres * 0.35, 0.0, 0.95) * amount;
	} else if (mode == 1) {
		float wave = 0.5 + 0.5 * sin(TIME * 9.0 - lp.y * 6.0 - lp.z * 2.0);
		vec3 gold = vec3(1.0, 0.76, 0.22);
		ALBEDO = gold;
		METALLIC = 1.0;
		ROUGHNESS = 0.18;
		EMISSION = gold * (0.35 + fres * 1.6 + wave * 0.5);
		ALPHA = clamp(0.5 + 0.25 * wave + fres * 0.3, 0.0, 0.92) * amount;
	} else {
		float t = TIME * 1.6 + lp.z * 0.8 + lp.y * 0.6;
		vec3 c = mix(hue(fract(t * 0.35)), vec3(1.0, 0.92, 0.45), 0.35);
		float band = 0.5 + 0.5 * sin(lp.z * 10.0 + TIME * 14.0);
		ALBEDO = c;
		ROUGHNESS = 0.2;
		EMISSION = c * (0.9 + band * 1.1 + fres * 1.5);
		ALPHA = clamp(0.45 + band * 0.3 + fres * 0.3, 0.0, 0.9) * amount;
	}
}
