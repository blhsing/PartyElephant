// Jingle Rally: lit vertex-colour geometry (road, decks, supports, landmark bodies). COLOR.rgb = linear albedo, COLOR.a = 1 - gloss
// (1 = matt, 0.3 = icy/glossy). World-space noise gives the grain of snow and asphalt so big flat areas do not look like plastic.
// emissive_mix > 0 turns the vertex colour into light (lamp heads, windows, fairy bulbs) for the scene glow.
shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

uniform float grain = 0.08;
uniform float emissive_mix = 0.0;
uniform float twinkle = 0.0;
uniform float metallic_amount = 0.0;
varying vec3 wp;
varying float phase;

float h21(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float vn(vec2 p) {
	vec2 i = floor(p); vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(h21(i), h21(i + vec2(1, 0)), f.x), mix(h21(i + vec2(0, 1)), h21(i + vec2(1, 1)), f.x), f.y);
}

void vertex() {
	wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	phase = fract(sin(dot(floor(wp * 0.7), vec3(12.9898, 78.233, 37.719))) * 43758.5453);
}

void fragment() {
	vec3 c = COLOR.rgb;
	float n = vn(wp.xz * 1.3) * 0.55 + vn(wp.xz * 6.1 + wp.y) * 0.45;
	c *= 1.0 + (n - 0.5) * grain * 2.0;
	ALBEDO = c;
	ROUGHNESS = mix(0.1, 0.92, clamp(COLOR.a, 0.0, 1.0));
	METALLIC = metallic_amount;
	SPECULAR = 0.5;
	float tw = 1.0 - twinkle * (0.5 + 0.5 * sin(TIME * (1.0 + phase * 2.0) + phase * 30.0));
	EMISSION = c * emissive_mix * tw;
}
