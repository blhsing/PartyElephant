// Party Elephant - cel shader for the chibi avatars (art module). Use on the single "chibi" surface of every
// res://assets/characters/<id>.glb, with chibi_outline.gdshader as next_pass. Same look as the Blender portraits:
// two flat tones from a fixed key direction (no scene lights needed), painted face never shaded.
shader_type spatial;
render_mode unshaded, cull_disabled;

uniform sampler2D atlas : source_color, filter_linear_mipmap, repeat_disable;
uniform vec3 key_dir = vec3(-0.42, 0.66, 0.62);      // toward the light, in VIEW-independent world space (Y up, +Z front)
uniform vec3 shade_tint : source_color = vec3(0.90, 0.80, 0.95);
uniform float shade_value = 0.80;
uniform float shade_sat = 1.18;
uniform float threshold = -0.10;
uniform float softness = 0.02;
uniform vec4 player_tint : source_color = vec4(1.0, 1.0, 1.0, 0.0);   // rgb + amount: hit flash / team tint
uniform float rim_amount = 0.0;                                         // 0..1 white rim (invulnerable blink, highlight)

varying vec3 world_normal;

void vertex() {
	world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	vec3 base = texture(atlas, UV).rgb;
	vec3 n = normalize(world_normal);
	if (!FRONT_FACING) { n = -n; }
	float ndl = dot(n, normalize(key_dir));
	float lit = smoothstep(threshold - softness, threshold + softness, ndl);
	// the painted face lives in the top three quarters of the atlas (glTF v < 0.75): always fully lit
	lit = max(lit, step(UV.y, 0.748));
	float grey = dot(base, vec3(0.299, 0.587, 0.114));
	vec3 shade = mix(vec3(grey), base, shade_sat) * shade_value * shade_tint;
	vec3 col = mix(shade, base, lit);
	float rim = pow(1.0 - clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0), 3.0) * rim_amount;
	col = mix(col, player_tint.rgb, player_tint.a);
	ALBEDO = col + vec3(rim);
}
