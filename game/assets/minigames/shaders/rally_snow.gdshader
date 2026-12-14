// Jingle Rally terrain: fresh powder. Two scales of the real snow texture (triplanar, normal-mapped), wrap-lit so the shadow side stays soft
// and a little blue like light bleeding through the snow, a fine glitter of crystals that blinks with the view, and wind-drift lumps.
// Frozen lake verges (vertex alpha < 0.4) use the ice layer. Vertex colour tints (grass / rock / ice).
shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;
#include "rally_surf.gdshaderinc"
#include "rally_occlude.gdshaderinc"

uniform vec3 snow : source_color = vec3(0.93, 0.96, 1.0);
uniform vec3 shade : source_color = vec3(0.62, 0.72, 0.92);
uniform float glitter = 1.0;
uniform float tile = 1.0;
uniform float wrap = 0.5;
varying vec3 wp;
varying vec3 wn;

float h21(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float vn(vec2 p) {
	vec2 i = floor(p); vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(h21(i), h21(i + vec2(1, 0)), f.x), mix(h21(i + vec2(0, 1)), h21(i + vec2(1, 1)), f.x), f.y);
}

void vertex() {
	wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	wn = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	if (rally_visible_ground(wp, CAMERA_POSITION_WORLD) < rally_dither(FRAGCOORD.xy)) discard;
	vec2 p = wp.xz * tile;
	float big = vn(p * 0.045) * 0.6 + vn(p * 0.13 + 7.0) * 0.4;
	float drift = vn(vec2(p.x * 0.55 + p.y * 0.2, p.y * 0.08));
	vec3 base = mix(shade, snow, 0.6 + 0.4 * big);
	base *= 0.96 + 0.08 * drift;
	float isfrozen = 1.0 - smoothstep(0.3, 0.45, COLOR.a);
	vec3 c = base * COLOR.rgb;
	float fade = surf_fade(wp, CAMERA_POSITION_WORLD);
	float rough = mix(0.62, 0.9, COLOR.a);
	vec3 N = wn;
	float L = mix(0.0, 2.0, isfrozen);
	Surf s1 = surf_sample(int(L + 0.5), wp, wn, fade);
	Surf s2 = surf_sample(int(L + 0.5), wp * 0.23 + vec3(13.0, 0.0, 7.0), wn, fade);   // second scale: breaks up the repeat
	c *= mix(vec3(1.0), s1.albedo * s2.albedo, 0.9);
	N = normalize(wn + (s1.nrm - wn) * 0.9 + (s2.nrm - wn) * 0.6);
	rough = mix(rough, s1.rough, 0.25 * fade);
	NORMAL = normalize((VIEW_MATRIX * vec4(N, 0.0)).xyz);
	// crystals: sparse bright cells that blink as the view moves
	vec2 cell = floor(wp.xz * 11.0);
	float r = h21(cell);
	vec3 vdir = normalize(VIEW);
	float sp = step(0.982, r) * (0.5 + 0.5 * sin(dot(vdir.xz, vec2(7.0, 5.0)) * 11.0 + r * 60.0));
	ALBEDO = c;
	ROUGHNESS = isfrozen > 0.5 ? 0.12 : rough;
	SPECULAR = 0.5;
	AO = UV.x; AO_LIGHT_AFFECT = 0.8;
	EMISSION = vec3(sp * 0.9 * glitter) * (1.0 - smoothstep(60.0, 140.0, length(wp.xz - CAMERA_POSITION_WORLD.xz))) * (1.0 - isfrozen);
}

// soft wrap lighting with a blue tint in the terminator: powder snow scatters light, it does not go black on the shadow side
void light() {
	float nl = dot(NORMAL, LIGHT);
	float w = clamp((nl + wrap) / (1.0 + wrap), 0.0, 1.0);
	vec3 tint = mix(vec3(0.72, 0.84, 1.0), vec3(1.0), smoothstep(0.0, 0.6, w));
	DIFFUSE_LIGHT += LIGHT_COLOR * ATTENUATION * w * tint / PI;
	// default specular is replaced by light(): keep a gentle sun sheen
	vec3 h = normalize(LIGHT + VIEW);
	float sh = pow(clamp(dot(NORMAL, h), 0.0, 1.0), 40.0) * max(nl, 0.0);
	SPECULAR_LIGHT += LIGHT_COLOR * ATTENUATION * sh * 0.08;
}
