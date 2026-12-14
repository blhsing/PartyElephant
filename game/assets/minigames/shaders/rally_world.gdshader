// Jingle Rally: lit vertex-colour geometry (road, decks, supports, landmark bodies). COLOR.rgb = linear albedo, COLOR.a = 1 - gloss
// (1 = matt, 0.3 = icy/glossy). When UV.x >= 10 the vertex asks for a texture-array surface (layer = UV.x - 10): the tiled PBR detail
// (albedo relative to the layer mean, normal, roughness, AO, metal) is applied triplanar and fades out with distance.
// World-space noise gives the rest the grain of snow and asphalt. emissive_mix > 0 turns the vertex colour into light.
shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;
#include "rally_surf.gdshaderinc"
#include "rally_occlude.gdshaderinc"

uniform float grain = 0.08;
uniform float emissive_mix = 0.0;
uniform float twinkle = 0.0;
uniform float metallic_amount = 0.0;
varying vec3 wp;
varying vec3 wn;
varying float phase;
varying flat float layer_id;

float h21(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float vn(vec2 p) {
	vec2 i = floor(p); vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(h21(i), h21(i + vec2(1, 0)), f.x), mix(h21(i + vec2(0, 1)), h21(i + vec2(1, 1)), f.x), f.y);
}

void vertex() {
	wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	wn = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	phase = fract(sin(dot(floor(wp * 0.7), vec3(12.9898, 78.233, 37.719))) * 43758.5453);
	layer_id = UV.x >= 9.5 ? floor(UV.x - 9.5) : -1.0;
}

void fragment() {
	if (occlude_on > 0.5 && rally_visible(wp, CAMERA_POSITION_WORLD, FRAGCOORD.xy) < rally_dither(FRAGCOORD.xy)) discard;
	if (occlude_ground > 0.5 && rally_visible_ground(wp, CAMERA_POSITION_WORLD) < rally_dither(FRAGCOORD.xy)) discard;
	vec3 c = COLOR.rgb;
	float n = vn(wp.xz * 1.3) * 0.55 + vn(wp.xz * 6.1 + wp.y) * 0.45;
	c *= 1.0 + (n - 0.5) * grain * 2.0;
	float rough = mix(0.1, 0.92, clamp(COLOR.a, 0.0, 1.0));
	float metal = metallic_amount;
	float ao = 1.0;
	if (layer_id >= 0.0) {
		float fade = surf_fade(wp, CAMERA_POSITION_WORLD);
		if (fade > 0.002) {
			Surf s = surf_sample(int(layer_id + 0.5), wp, wn, fade);
			c *= s.albedo;
			rough = clamp(rough * (0.55 + s.rough * 0.6), 0.04, 1.0);
			metal = max(metal, s.metal);
			ao = s.ao;
			NORMAL = normalize((VIEW_MATRIX * vec4(s.nrm, 0.0)).xyz);
			if ((layer_id > 6.5 && layer_id < 8.5) || (layer_id > 0.5 && layer_id < 1.5)) {
				// worn road: patchy wear at 3 to 12 m, coarse grit, and a scatter of snow crystals and salt that fades with distance
				float macro = vn(wp.xz * 0.33) * 0.55 + vn(wp.xz * 1.6 + 3.0) * 0.45;
				c *= 0.66 + 0.75 * macro;
				float grit = h21(floor(wp.xz * 70.0));
				c *= mix(1.0, 0.9 + 0.2 * grit, fade);
				float fleck = step(0.972, h21(floor(wp.xz * 38.0 + 11.0)));
				c = mix(c, vec3(0.78, 0.82, 0.9), fleck * 0.55 * fade);
				// tyre-polished lanes read glossier, the rest keeps a dry matt grit
				rough = mix(rough, 0.88, 0.35 * fade);
				NORMAL = normalize((VIEW_MATRIX * vec4(normalize(wn + (s.nrm - wn) * 1.6), 0.0)).xyz);
			}
		}
	}
	ALBEDO = c;
	// floor for non-metal gloss: on near-mirror ice (roughness ~0.1) the sun's or moon's GGX highlight spiked into a huge blown-out bloom seen from above
	ROUGHNESS = max(rough, 0.22 * (1.0 - metal));
	METALLIC = metal;
	AO = ao; AO_LIGHT_AFFECT = 0.6;
	SPECULAR = 0.5;
	float tw = 1.0 - twinkle * (0.5 + 0.5 * sin(TIME * (1.0 + phase * 2.0) + phase * 30.0));
	EMISSION = c * emissive_mix * tw;
}
