// Rounded-rectangle mask for photos and portraits (keeps the texture, cuts the corners, optional ink border, grey-out).
shader_type canvas_item;
uniform vec2 size = vec2(100.0);
uniform float radius = 16.0;
uniform float border = 0.0;
uniform vec4 border_color : source_color = vec4(0.227, 0.137, 0.282, 1.0);
uniform float grey = 0.0;

float sd_box(vec2 p, vec2 b, float r) {
	vec2 q = abs(p) - b + r;
	return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r;
}

void fragment() {
	vec2 p = UV * size;
	float aa = max(fwidth(p.x), 0.0001) * 1.2;
	float d = sd_box(p - size * 0.5, size * 0.5, min(radius, min(size.x, size.y) * 0.5));
	vec4 c = texture(TEXTURE, UV) * COLOR;
	float gr = dot(c.rgb, vec3(0.3, 0.5, 0.2));
	c.rgb = mix(c.rgb, vec3(gr) * 0.85 + vec3(0.06, 0.05, 0.1), grey);
	if (border > 0.0) c = mix(c, vec4(border_color.rgb, 1.0), clamp(0.5 + (d + border) / aa, 0.0, 1.0));
	c.a *= clamp(0.5 - d / aa, 0.0, 1.0);
	COLOR = c;
}
