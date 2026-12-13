// Jingle Pop status auras (Bauble Shield bubble, Mirror Star halo): additive fresnel shell with a slow pulse and drifting sparkles.
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_back, fog_disabled;

uniform vec4 col : source_color = vec4(0.5, 0.8, 1.0, 1.0);
uniform float power = 2.4;
uniform float strength = 1.0;
uniform float pulse = 1.0;

varying vec3 lp;
void vertex() { lp = VERTEX; }

void fragment() {
	float f = pow(1.0 - clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0), power);
	float s = 0.75 + 0.25 * sin(TIME * 3.0 * pulse + lp.y * 4.0);
	float bands = 0.7 + 0.3 * sin(lp.y * 18.0 + lp.x * 5.0 + TIME * 2.0);
	vec3 c = col.rgb * (f * 1.6 + 0.08) * s * bands * strength;
	ALBEDO = c;
	ALPHA = clamp(f * 0.9 + 0.05, 0.0, 1.0) * strength;
}
