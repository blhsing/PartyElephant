// Jingle Pop kart, flat surface (KartWheelModels): the untextured parts of a Blender car (chrome, lamps, lenses) and the whole far LOD car, as per-vertex
// PBR values like rally_kart (pbr_from_uv: UV = roughness, metallic; UV2 = emission strength, clear coat). Vertex alpha >= 0.5 = SLOT_BODY paint: it takes
// the player's slot colour and pattern (0 solid, 1 dots, 2 stripes) with a glossy clear coat; alpha < 0.5 keeps its own colour.
// Without pbr_from_uv (primitive fallback karts) it is the lit mg_slot look. Instance uniforms shared with pop_kart_tex (same order):
// flash (white hit flash), ghost (dithered fade), dull (knocked out: grey), glow (ram / boost emission).
shader_type spatial;
render_mode cull_disabled, diffuse_burley, specular_schlick_ggx;

instance uniform vec4 color : source_color = vec4(1.0, 0.3, 0.3, 1.0);
instance uniform vec4 color2 : source_color = vec4(1.0);
instance uniform float pattern = 0.0;
instance uniform float flash = 0.0;
instance uniform float ghost = 0.0;
instance uniform float dull = 0.0;
instance uniform vec3 glow : source_color = vec3(0.0);
uniform float pattern_scale = 3.0;
uniform bool pbr_from_uv = false;

varying vec3 lp;

void vertex() {
	lp = VERTEX;
}

void fragment() {
	if (ghost > 0.0) {
		float d = fract(52.9829189 * fract(dot(FRAGCOORD.xy, vec2(0.06711056, 0.00583715))));
		if (d < ghost) { discard; }
	}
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
	float slot = step(0.5, COLOR.a);
	vec3 c = mix(COLOR.rgb, base * COLOR.rgb, slot);
	float luma = dot(c, vec3(0.299, 0.587, 0.114));
	c = mix(c, vec3(luma * 0.55), dull);
	ALBEDO = c;
	if (pbr_from_uv) {
		ROUGHNESS = clamp(mix(UV.x, min(UV.x, 0.35), slot), 0.04, 1.0);
		METALLIC = UV.y;
		SPECULAR = 0.6;
		CLEARCOAT = max(UV2.y, slot * 0.7);
		CLEARCOAT_ROUGHNESS = 0.06;
		EMISSION = c * UV2.x * (1.0 - dull) + glow + vec3(flash);
	} else {
		ROUGHNESS = mix(0.5, 0.28, slot);
		SPECULAR = 0.55;
		METALLIC = mix(0.0, 0.05, slot);
		CLEARCOAT = slot * 0.7;
		CLEARCOAT_ROUGHNESS = 0.06;
		RIM = 0.25;
		RIM_TINT = 0.5;
		EMISSION = glow + vec3(flash);
	}
}
