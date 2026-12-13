// Jingle Rally boost pad (a boost surface zone): the road's own asphalt (texture layer 7) with glowing chevrons that run in the driving
// direction and a soft lit rim, instead of flat yellow paint. UV.x = metres across from the pad's centre line, UV.y = metres along the pad
// from its start; UV2.x = half width, UV2.y = length (m).
shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;
#include "rally_surf.gdshaderinc"

uniform vec3 asphalt : source_color = vec3(0.29, 0.30, 0.36);
uniform vec3 glow : source_color = vec3(1.0, 0.72, 0.18);
uniform vec3 core : source_color = vec3(1.0, 0.95, 0.72);
uniform float run_speed = 1.1;     // m/s the chevrons drift forward (slow: readable, no strobing)
uniform float period = 2.2;        // m between chevrons
uniform float energy = 2.4;
varying vec3 wp;
varying vec3 wn;
varying vec2 sz;

void vertex() {
	wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	wn = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	sz = UV2;
}

float h21(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }

void fragment() {
	float half_w = max(sz.x, 0.5);
	float len = max(sz.y, 0.5);
	vec2 p = UV;
	float ax = abs(p.x) / half_w;                       // 0 centre .. 1 edge
	// asphalt, a shade darker and smoother than the open road (a resurfaced pad), with the road's texture detail
	vec3 c = asphalt * 0.82;
	float rough = 0.62;
	vec3 n = wn;
	float ao = 1.0;
	float fade = surf_fade(wp, CAMERA_POSITION_WORLD);
	if (fade > 0.002) {
		Surf s = surf_sample(7, wp, wn, fade);
		c *= s.albedo;
		rough = clamp(rough * (0.6 + s.rough * 0.5), 0.05, 1.0);
		n = s.nrm;
		ao = s.ao;
	}
	// chevrons: arrow heads pointing forward (+y), running at run_speed, inset from the rim
	float y = p.y - abs(p.x) * 0.75 - TIME * run_speed;
	float f = fract(y / period);
	float band = smoothstep(0.0, 0.06, f) * (1.0 - smoothstep(0.30, 0.36, f));
	float inset = 1.0 - smoothstep(0.78, 0.86, ax);
	float ends = smoothstep(0.0, 0.6, p.y) * smoothstep(0.0, 0.6, len - p.y);
	float chev = band * inset * ends;
	// a bright core inside each chevron, and a slow, gentle breathing of the glow (about 0.4 Hz)
	float coreBand = smoothstep(0.08, 0.12, f) * (1.0 - smoothstep(0.22, 0.26, f)) * inset * ends;
	float pulse = 0.85 + 0.15 * sin(TIME * 2.4 - p.y * 0.5);
	// the rim: a thin lit line along both sides and the ends, a faint warm wash inward
	float rim = smoothstep(0.9, 0.94, ax) * (1.0 - smoothstep(0.985, 1.0, ax));
	float endRim = (1.0 - smoothstep(0.08, 0.16, p.y)) + (1.0 - smoothstep(0.08, 0.16, len - p.y));
	float edge = clamp(rim * ends + endRim * (1.0 - smoothstep(0.86, 0.95, ax)) * 0.8, 0.0, 1.0);
	vec3 lit = mix(glow, core, coreBand);
	c = mix(c, lit * 0.9, chev * 0.92);
	c = mix(c, glow * 0.8, edge * 0.7);
	float grit = h21(floor(wp.xz * 60.0));
	c *= 0.95 + 0.1 * grit;
	ALBEDO = c;
	ROUGHNESS = mix(rough, 0.3, max(chev, edge));
	METALLIC = 0.0;
	SPECULAR = 0.5;
	AO = ao; AO_LIGHT_AFFECT = 0.5;
	NORMAL = normalize((VIEW_MATRIX * vec4(normalize(mix(n, wn, max(chev, edge) * 0.8)), 0.0)).xyz);
	EMISSION = lit * chev * energy * pulse + glow * edge * energy * 0.45 + glow * 0.04 * (1.0 - ax) * ends;
}
