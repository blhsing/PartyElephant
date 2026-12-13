// Kart fire and smoke billboards (KartFireSmoke.cs): an 8 x 8 flipbook rendered from Blender Mantaflow simulations
// (assets-src/fx/build_flipbooks.py), played once over the particle's life with frame blending; soft against the scene depth;
// FIRE: the sheet is glow on black; drawn unshaded and HDR with its brightness as coverage, so it reads on bright snow by day and blooms at
// night (the smoke of a fireball is separate dark-smoke particles);
// otherwise lit smoke (straight alpha, wrapped diffuse, a little back light), tinted by the particle colour.
render_mode depth_draw_never, cull_disabled, shadows_disabled, skip_vertex_transform;
#ifdef FIRE
render_mode blend_mix, unshaded;
#else
render_mode blend_mix, diffuse_lambert_wrap, specular_disabled;
#endif

uniform sampler2D sheet : source_color, filter_linear_mipmap, repeat_disable;
uniform sampler2D depth_tex : hint_depth_texture, filter_nearest;
uniform float frames = 8.0;
uniform float grow = 2.0;          // size at the end of life (x the emitted size)
uniform float soft = 0.6;          // metres of soft fade into geometry
uniform float intensity = 1.0;     // fire: HDR multiplier; smoke: opacity multiplier
uniform float near_fade = 1.2;     // gone when the camera is closer than this (m)
uniform float near_full = 7.0;     // thinned out (to near_min) inside this distance, so a cloud at the lens never fills the frame
uniform float near_min = 0.25;
uniform float max_alpha = 0.35;    // smoke and puffs stay faint and see-through
uniform float fire_alpha = 0.55;   // flames stay a subtle lick, never a solid glowing sheet
#include "res://assets/minigames/shaders/kart_see_through.gdshaderinc"

varying float v_age;
varying vec4 v_col;
varying float v_cam;
varying float v_see;
#ifdef AGE_TINT
// AGE_TINT (train_smoke.gdshader): the colour drifts over the particle's life towards age_tint.rgb (by age_tint.a), e.g. dark coal smoke
// at the stack turning into white steam, and the puff thins out over the last fade_out of its life (the sheets end fully grown).
uniform vec4 age_tint = vec4(1.0, 1.0, 1.0, 0.0);
uniform float fade_out = 0.0;
#endif

void vertex() {
	v_age = clamp(INSTANCE_CUSTOM.y, 0.0, 0.999);
	v_col = COLOR;
	float g = mix(1.0, grow, 1.0 - pow(1.0 - v_age, 2.0));
	float sx = length(MODEL_MATRIX[0].xyz) * g;
	float c = cos(INSTANCE_CUSTOM.x), s = sin(INSTANCE_CUSTOM.x);
	vec2 p = mat2(vec2(c, s), vec2(-s, c)) * VERTEX.xy * sx;
	vec4 centre = VIEW_MATRIX * vec4(MODEL_MATRIX[3].xyz, 1.0);
	v_cam = -centre.z;
	v_see = kart_see_through(MODEL_MATRIX[3].xyz, sx * 0.5, CAMERA_POSITION_WORLD);
	VERTEX = centre.xyz + vec3(p, 0.0);
	NORMAL = vec3(0.0, 0.0, 1.0);
}

vec4 cell(float f, vec2 uv) {
	float fx = mod(f, frames), fy = floor(f / frames);
	return texture(sheet, (uv + vec2(fx, fy)) / frames);
}

void fragment() {
	float n = frames * frames;
	float f = v_age * (n - 1.0);
	float f0 = floor(f);
	vec4 t = mix(cell(f0, UV), cell(min(f0 + 1.0, n - 1.0), UV), f - f0);
	float round_edge = 1.0 - smoothstep(0.28, 0.5, length(UV - 0.5));   // no square sprite edges, whatever the frame holds
	float depth = texture(depth_tex, SCREEN_UV).r;
	vec4 world = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, depth, 1.0);
	float scene_z = -world.z / world.w;
	float k = clamp((scene_z - (-VERTEX.z)) / soft, 0.0, 1.0) * clamp((v_cam - 0.3) / near_fade, 0.0, 1.0) * mix(near_min, 1.0, smoothstep(near_fade, near_full, v_cam)) * v_see;
#ifdef FIRE
	float lum = max(max(t.r, t.g), t.b);
	ALBEDO = t.rgb / max(lum, 0.02) * mix(0.9, intensity, lum) * v_col.rgb;
	ALPHA = clamp(lum * 1.4, 0.0, fire_alpha) * k * v_col.a * round_edge;
#else
	ALBEDO = t.rgb * v_col.rgb;
	ALPHA = clamp(t.a * intensity * v_col.a, 0.0, max_alpha) * k * round_edge;
	BACKLIGHT = vec3(0.35) * v_col.rgb;
#ifdef AGE_TINT
	vec3 tint = mix(v_col.rgb, age_tint.rgb, smoothstep(0.0, 0.85, v_age) * age_tint.a);
	ALBEDO = t.rgb * tint;
	BACKLIGHT = vec3(0.35) * tint;
	if (fade_out > 0.0) ALPHA *= 1.0 - smoothstep(1.0 - fade_out, 1.0, v_age);
#endif
#endif
}
