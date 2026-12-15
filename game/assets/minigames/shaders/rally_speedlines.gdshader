shader_type canvas_item;

// Screen-space radial speed lines for a camera chasing a boosting kart (RallySpeedLines). The strip (speedlines.png, rendered in
// Blender by assets-src/fx/fx_boost.py) is polar: u = angle round the screen centre, v = 0 at the centre to 1 at the viewport edge.
uniform sampler2D lines : filter_linear, repeat_enable;
uniform float amount = 0.0;
uniform float aspect = 1.7778;
uniform vec3 tint = vec3(1.0);
uniform float spin = 0.0;

void fragment() {
	vec2 d = UV * 2.0 - 1.0;
	float angle = atan(d.y, d.x * aspect);
	float v = max(abs(d.x), abs(d.y));
	float u = fract(angle / TAU);
	// two layers at stepped offsets so the lines flicker like wind rushing past instead of standing still
	float a = texture(lines, vec2(u + spin, v)).a;
	float b = texture(lines, vec2(u * 1.0 - spin * 1.7 + 0.37, v)).a;
	float m = max(a, b * 0.7);
	COLOR = vec4(tint, m * amount);
}
