// Jingle Pop kart, textured surface (KartWheelModels: one surface per texture set of the shared CC0 library, as Rally's rally_kart_tex).
// COLOR.rgb = the Blender material's albedo colour (linear), COLOR.a = 1 marks the SLOT_BODY paint: it takes the player's slot colour and pattern while the
// paint map keeps its flake and wear, glossy clear coat on top. UV2 = (roughness, metallic) factors of the material, multiplied with the ORM map.
// Instance uniforms shared with pop_kart (same order): flash, ghost (dithered fade), dull (knocked out: grey), glow (ram / boost emission).
shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

instance uniform vec4 color : source_color = vec4(1.0, 0.3, 0.3, 1.0);
instance uniform vec4 color2 : source_color = vec4(1.0);
instance uniform float pattern = 0.0;
instance uniform float flash = 0.0;
instance uniform float ghost = 0.0;
instance uniform float dull = 0.0;
instance uniform vec3 glow : source_color = vec3(0.0);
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
	if (ghost > 0.0) {
		float d = fract(52.9829189 * fract(dot(FRAGCOORD.xy, vec2(0.06711056, 0.00583715))));
		if (d < ghost) { discard; }
	}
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
	// the paint map is mostly light: lift it so the team colour stays saturated, but its flakes and wear still read
	vec3 paint = base * clamp(tex * 1.35, 0.0, 1.4);
	vec3 c = mix(COLOR.rgb * tex, paint, isBody);
	float luma = dot(c, vec3(0.299, 0.587, 0.114));
	c = mix(c, vec3(luma * 0.55), dull);
	ALBEDO = c;
	float rough = UV2.x, metal = UV2.y;
	if (has_orm) {
		vec3 o = texture(orm_tex, UV).rgb;
		AO = o.r; rough *= o.g; metal *= o.b;
	}
	ROUGHNESS = clamp(mix(rough, rough * 0.5, isBody), 0.05, 1.0);
	METALLIC = mix(clamp(metal, 0.0, 1.0), clamp(metal, 0.0, 0.6), isBody);
	SPECULAR = 0.6;
	CLEARCOAT = isBody;
	CLEARCOAT_ROUGHNESS = 0.06;
	if (has_normal) {
		NORMAL_MAP = texture(normal_tex, UV).xyz;
		NORMAL_MAP_DEPTH = 1.0;
	}
	EMISSION = glow + vec3(flash);
}
