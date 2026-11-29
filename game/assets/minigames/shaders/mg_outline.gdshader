// Party Elephant minigames - inverted-hull ink outline for smooth-normal props (next_pass of mg_toon and friends).
shader_type spatial;
render_mode unshaded, cull_front;

uniform vec4 outline_color : source_color = vec4(0.227, 0.137, 0.282, 1.0);
uniform float width = 0.012;
uniform float min_pixels = 1.0;

void vertex() {
	vec4 clip = PROJECTION_MATRIX * (MODELVIEW_MATRIX * vec4(VERTEX + NORMAL * width, 1.0));
	vec3 n_clip = mat3(PROJECTION_MATRIX) * (mat3(MODELVIEW_MATRIX) * NORMAL);
	vec2 off = normalize(n_clip.xy + vec2(1e-6)) / VIEWPORT_SIZE * 2.0 * min_pixels * clip.w;
	clip.xy += off;
	POSITION = clip;
}

void fragment() {
	ALBEDO = outline_color.rgb;
}
