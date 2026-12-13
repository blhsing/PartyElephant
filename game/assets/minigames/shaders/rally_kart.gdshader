// Jingle Rally kart: the whole Blender car merged into one mesh (RallyGlb). COLOR.a = 1 marks the SLOT_BODY paint, which takes the
// player's slot colour and pattern (DESIGN 6: 0 solid, 1 dots, 2 stripes) and keeps its glossy clear coat; every other vertex keeps
// its own PBR values (UV = roughness, metallic; UV2 = emission, clear coat). Two draws per kart together with the outline hull.
shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

instance uniform vec4 color : source_color = vec4(1.0, 0.3, 0.3, 1.0);
instance uniform vec4 color2 : source_color = vec4(1.0);
instance uniform float pattern = 0.0;
instance uniform float flash = 0.0;
uniform float pattern_scale = 3.0;
uniform float emission_boost = 1.0;

varying vec3 lp;

void vertex() {
	lp = VERTEX;
}

void fragment() {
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
	float isBody = step(0.5, COLOR.a);
	vec3 c = mix(COLOR.rgb, base, isBody);
	ALBEDO = mix(c, vec3(1.0), flash);
	ROUGHNESS = clamp(UV.x, 0.04, 1.0);
	METALLIC = UV.y;
	SPECULAR = 0.6;
	CLEARCOAT = UV2.y;
	CLEARCOAT_ROUGHNESS = 0.06;
	EMISSION = mix(c * UV2.x * emission_boost, vec3(0.6), flash);
}
