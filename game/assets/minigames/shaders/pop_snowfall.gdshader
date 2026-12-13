// Soft, fluffy falling snow: every flake is a camera-facing quad whose position is a pure function of time and its instance id, wrapped into a box
// around the camera (CAMERA_POSITION_WORLD), so the same MultiMesh works in the main view, the replay camera, the inset and every split-screen cell.
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, fog_disabled, skip_vertex_transform;

uniform vec3 box = vec3(70.0, 40.0, 70.0);
uniform float fall = 1.25;
uniform float size = 0.14;
uniform vec3 wind = vec3(0.55, 0.0, 0.2);
uniform vec3 tint : source_color = vec3(0.97, 0.985, 1.0);
uniform float opacity = 0.9;
uniform float shake = 0.0;

varying float vfade;
varying float vsoft;

float h(float n) { return fract(sin(n * 91.3458) * 47453.5453); }

void vertex() {
	float id = float(INSTANCE_ID);
	vec3 r = vec3(h(id), h(id + 1.7), h(id + 3.1));
	float sp = 0.55 + 0.9 * h(id + 5.3);
	vec3 p = r * box + wind * TIME * (0.4 + 0.6 * h(id + 2.0)) - vec3(0.0, fall * sp * TIME, 0.0);
	p.x += sin(TIME * (0.7 + h(id + 9.0)) + id) * 0.45;
	p.z += cos(TIME * (0.6 + h(id + 4.0)) + id * 1.3) * 0.45;
	p.y += sin(TIME * 2.3 + id) * 0.06;
	vec3 cam = CAMERA_POSITION_WORLD;
	vec3 rel = mod(p - cam + box * 0.5, box) - box * 0.5;
	vec3 world = cam + rel;
	float d = length(rel);
	vfade = (1.0 - smoothstep(box.x * 0.30, box.x * 0.5, d)) * smoothstep(0.6, 2.5, d);
	float s = size * (0.45 + 1.1 * h(id + 7.7));
	vsoft = 0.5 + 0.5 * h(id + 8.8);
	vec3 right = INV_VIEW_MATRIX[0].xyz;
	vec3 up = INV_VIEW_MATRIX[1].xyz;
	float rot = id * 2.399 + TIME * (h(id + 6.0) - 0.5);
	vec2 q = vec2(cos(rot) * VERTEX.x - sin(rot) * VERTEX.y, sin(rot) * VERTEX.x + cos(rot) * VERTEX.y);
	world += (right * q.x + up * q.y) * s;
	POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(world, 1.0);
}

void fragment() {
	vec2 c = UV * 2.0 - 1.0;
	float d = length(c);
	float core = smoothstep(0.55, 0.0, d);
	float halo = smoothstep(1.0, 0.1, d) * 0.5;
	float a = mix(core, core + halo, vsoft);
	ALBEDO = tint;
	ALPHA = clamp(a, 0.0, 1.0) * opacity * vfade;
}
