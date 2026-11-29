// Party Elephant - inverted-hull ink outline for the chibi avatars (next_pass of chibi_toon.gdshader).
shader_type spatial;
render_mode unshaded, cull_front;

uniform vec4 outline_color : source_color = vec4(0.17, 0.10, 0.19, 1.0);
uniform float width = 0.0065;            // model units (character is about 1.0 tall)
uniform float min_pixels = 1.2;          // keeps the line visible when 36 characters are small on screen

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
