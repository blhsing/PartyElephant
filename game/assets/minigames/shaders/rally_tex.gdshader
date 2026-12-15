// Jingle Rally textured prop surface: one surface per texture set of the shared library (RallyGlb merges every material that uses the set).
// COLOR = the material's own albedo colour (linear) x instance colour; UV2 = (roughness factor, metallic factor); albedo / normal / ORM maps as exported.
shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx, cull_disabled;
#include "rally_occlude.gdshaderinc"

uniform sampler2D albedo_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D normal_tex : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D orm_tex : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform bool has_albedo = false;
uniform bool cutout = false;
uniform bool has_normal = false;
uniform bool has_orm = false;
uniform sampler2D emission_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform bool has_emission = false;
uniform float emission_strength = 1.0;
uniform float emission_boost = 1.0;     // the night lamp level (RallyProps.SetLampLevel)
uniform float normal_strength = 1.0;
uniform float snow_dust = 0.0;
varying vec3 wn;

void vertex() {
	wn = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	if (rally_visible((INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz, CAMERA_POSITION_WORLD, FRAGCOORD.xy) < rally_dither(FRAGCOORD.xy)) discard;
	vec3 c = COLOR.rgb;
	if (has_albedo) {
		vec4 t = texture(albedo_tex, UV);
		if (cutout && t.a < clamp(0.5 - 0.07 * textureQueryLod(albedo_tex, UV).x, 0.22, 0.5)) discard;
		c *= t.rgb;
	}
	float up = clamp(wn.y, 0.0, 1.0);
	c = mix(c, vec3(0.92, 0.95, 1.0), snow_dust * smoothstep(0.55, 0.95, up));
	ALBEDO = c;
	float rough = UV2.x, metal = UV2.y;
	if (has_orm) {
		vec3 o = texture(orm_tex, UV).rgb;
		AO = o.r;
		rough *= o.g;
		metal *= o.b;
	}
	ROUGHNESS = clamp(rough, 0.05, 1.0);
	METALLIC = clamp(metal, 0.0, 1.0);
	SPECULAR = 0.5;
	if (has_normal) {
		NORMAL_MAP = texture(normal_tex, UV).xyz;
		NORMAL_MAP_DEPTH = normal_strength;
	}
	if (has_emission) EMISSION = texture(emission_tex, UV).rgb * emission_strength * emission_boost;
}
