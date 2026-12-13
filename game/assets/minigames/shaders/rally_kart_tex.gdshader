// Jingle Rally kart, textured surface (one per texture set, RallyGlb). COLOR.rgb = the material's albedo colour, COLOR.a = 1 marks the
// SLOT_BODY paint: it takes the player's slot colour and pattern (the paint texture keeps its flake and wear), glossy clear coat kept.
shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

instance uniform vec4 color : source_color = vec4(1.0, 0.3, 0.3, 1.0);
instance uniform vec4 color2 : source_color = vec4(1.0);
instance uniform float pattern = 0.0;
instance uniform float flash = 0.0;
uniform float pattern_scale = 3.0;
uniform sampler2D albedo_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D normal_tex : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D orm_tex : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform bool has_albedo = false;
uniform bool has_normal = false;
uniform bool has_orm = false;

varying vec3 lp;

void vertex() {
	lp = VERTEX;
}

void fragment() {
	vec3 tex = vec3(1.0);
	if (has_albedo) tex = texture(albedo_tex, UV).rgb;
	float isBody = step(0.5, COLOR.a);
	vec3 base = color.rgb;
	float pat = 0.0;
	vec2 pc = lp.xz + lp.y * vec2(0.37, 0.93);
	if (pattern > 1.5) {
		pat = step(0.5, fract((pc.x + pc.y) * pattern_scale * 0.8));
	} else if (pattern > 0.5) {
		vec2 q = fract(pc * pattern_scale + 0.5) - 0.5;
		pat = 1.0 - smoothstep(0.2, 0.24, length(q));
	}
	base = mix(base, color2.rgb, pat);
	// clean glossy paint: the photo albedo only contributes a faint luminance wobble (flake and wear), never its blotchy hue
	float lum = dot(tex, vec3(0.299, 0.587, 0.114));
	vec3 paint = base * mix(1.0, clamp(lum * 1.5, 0.75, 1.15), 0.18);
	vec3 c = mix(COLOR.rgb * tex, paint, isBody);
	ALBEDO = mix(c, vec3(1.0), flash);
	float rough = 1.0, metal = 1.0;
	if (has_orm) {
		vec3 o = texture(orm_tex, UV).rgb;
		AO = o.r; rough = o.g; metal = o.b;
	}
	ROUGHNESS = clamp(mix(rough, mix(0.3, rough * 0.4, 0.2), isBody), 0.05, 1.0);
	METALLIC = mix(metal, 0.45, isBody);
	SPECULAR = 0.6;
	CLEARCOAT = isBody;
	CLEARCOAT_ROUGHNESS = 0.06;
	if (has_normal) {
		NORMAL_MAP = texture(normal_tex, UV).xyz;
		NORMAL_MAP_DEPTH = mix(1.0, 0.12, isBody);
	}
	EMISSION = mix(vec3(0.0), vec3(0.6), flash);
}
