// Jingle Rally: a Blender prop flattened into ONE surface (RallyGlb). Per vertex: COLOR = linear albedo (x instance colour),
// UV = (roughness, metallic), UV2 = (emission strength, clear coat). Lit by the scene's sun, so the PBR look of the glb survives
// the merge. Bulbs (emission > 0.5) twinkle per bulb; the scene glow turns them into fairy lights.
shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;
#include "rally_occlude.gdshaderinc"

uniform float emission_boost = 1.0;
uniform float twinkle = 0.35;
uniform float snow_dust = 0.0;       // 0..1: powder on the upward-facing parts (far LOD and night variants)
varying float phase;
varying vec3 wn;

void vertex() {
	phase = fract(sin(dot(floor(VERTEX * 3.0), vec3(12.9898, 78.233, 37.719))) * 43758.5453);
	wn = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	if (rally_visible((INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz, CAMERA_POSITION_WORLD, FRAGCOORD.xy) < rally_dither(FRAGCOORD.xy)) discard;
	vec3 c = COLOR.rgb;
	float up = clamp(wn.y, 0.0, 1.0);
	c = mix(c, vec3(0.92, 0.95, 1.0), snow_dust * smoothstep(0.55, 0.95, up));
	ALBEDO = c;
	ROUGHNESS = clamp(UV.x, 0.04, 1.0);
	METALLIC = UV.y;
	SPECULAR = 0.5;
	CLEARCOAT = UV2.y;
	CLEARCOAT_ROUGHNESS = 0.08;
	float tw = 1.0 - twinkle * (0.5 + 0.5 * sin(TIME * (1.2 + phase * 2.4) + phase * 40.0)) * step(0.5, UV2.x);
	EMISSION = c * UV2.x * emission_boost * tw;
}
