shader_type spatial;
// Soft lit billboard particles for the kart spray (powder, dust, mud, ice glitter). Puffy sphere shading from a fake normal,
// wrap light from the sun, ragged edge from a noise texture, soft intersection with the ground and kart, and fade near the camera.
render_mode blend_mix, depth_draw_never, cull_disabled, diffuse_lambert, specular_disabled, shadows_disabled;

uniform sampler2D noise_tex : repeat_enable, filter_linear;
uniform sampler2D depth_tex : hint_depth_texture, repeat_disable, filter_nearest;
uniform float soft_dist = 0.7;
uniform float cam_near = 1.2;
uniform float cam_far = 8.0;      // the chase camera rides 7 m behind a kart, inside its rooster tail: spray thins out well before the lens
uniform float lit_amount = 1.0;
uniform float glow = 0.0;          // ice glitter shines
uniform float edge_noise = 0.5;
uniform float max_alpha = 0.6;
#include "res://assets/minigames/shaders/kart_see_through.gdshaderinc"
varying float v_age;
varying float v_see;
varying float v_seed;

void vertex() {
	float sc = length(MODEL_MATRIX[0].xyz);
	mat4 w = mat4(INV_VIEW_MATRIX[0], INV_VIEW_MATRIX[1], INV_VIEW_MATRIX[2], MODEL_MATRIX[3]);
	float a = INSTANCE_CUSTOM.x;
	w = w * mat4(vec4(cos(a), -sin(a), 0.0, 0.0), vec4(sin(a), cos(a), 0.0, 0.0), vec4(0.0, 0.0, 1.0, 0.0), vec4(0.0, 0.0, 0.0, 1.0));
	MODELVIEW_MATRIX = VIEW_MATRIX * w;
	VERTEX *= sc;
	v_age = INSTANCE_CUSTOM.y;
	v_seed = fract(MODEL_MATRIX[3].x * 0.713 + MODEL_MATRIX[3].z * 1.371);
	v_see = kart_see_through(MODEL_MATRIX[3].xyz, sc * 0.5, CAMERA_POSITION_WORLD);
}

void fragment() {
	vec2 p = UV * 2.0 - 1.0;
	float r2 = dot(p, p);
	if (r2 > 1.0) discard;
	float n = texture(noise_tex, UV * 0.9 + vec2(v_seed, v_seed * 1.7)).r;
	float shape = 1.0 - r2;
	shape = clamp((shape - edge_noise * n * 0.7) * 1.6, 0.0, 1.0);
	shape = shape * shape * (3.0 - 2.0 * shape);
	// puffy sphere normal (view space)
	NORMAL = normalize(vec3(p.x, -p.y, sqrt(max(1.0 - r2, 0.02))));
	// soft against the scene
	float d = texture(depth_tex, SCREEN_UV).x;
	vec3 ndc = vec3(SCREEN_UV * 2.0 - 1.0, d);
	vec4 vw = INV_PROJECTION_MATRIX * vec4(ndc, 1.0);
	vw.xyz /= vw.w;
	float soft = clamp((-vw.z - (-VERTEX.z)) / soft_dist, 0.0, 1.0);
	float camf = smoothstep(cam_near, cam_far, -VERTEX.z);
	ALBEDO = COLOR.rgb;
	ROUGHNESS = 1.0;
	EMISSION = COLOR.rgb * glow;
	ALPHA = clamp(COLOR.a * shape * soft * camf, 0.0, max_alpha) * v_see;
}

void light() {
	float nl = dot(NORMAL, LIGHT) * 0.5 + 0.5;
	DIFFUSE_LIGHT += ATTENUATION * LIGHT_COLOR * nl * nl * lit_amount / PI;
}
