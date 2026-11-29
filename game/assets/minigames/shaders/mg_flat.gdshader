// Unlit vertex-colour shader (blob shadows, glows, rings). alpha from COLOR.a * tint.a.
shader_type spatial;
render_mode unshaded, depth_draw_never, cull_disabled, blend_mix;

uniform vec4 tint : source_color = vec4(1.0);
uniform float soft = 0.0;      // > 0: radial soft falloff using UV (0..1 quad)
uniform float ring = 0.0;      // > 0: ring with this inner radius fraction

void fragment() {
	vec4 c = COLOR * tint;
	float a = c.a;
	if (soft > 0.0 || ring > 0.0) {
		float d = length(UV - vec2(0.5)) * 2.0;
		float m = 1.0 - smoothstep(1.0 - max(soft, 0.04), 1.0, d);
		if (ring > 0.0) { m *= smoothstep(ring - 0.06, ring, d); }
		a *= m;
	}
	ALBEDO = c.rgb;
	ALPHA = a;
}
