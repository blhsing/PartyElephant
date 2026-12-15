// CPU particle sprites (MgParticles): camera-facing quads, toy shapes drawn procedurally.
// Instance transform: origin = position, uniform scale = size. INSTANCE_CUSTOM: x shape, y rotation (drops: angle of
// the on-screen direction of flight), z alpha, w drops: on-screen speed.
shader_type spatial;
render_mode unshaded, depth_draw_never, cull_disabled, blend_mix, skip_vertex_transform, fog_disabled;

uniform float near_fade = 0.0;     // 1: sprites closer than near_full turn see-through (≈ 35 %), and vanish before the near plane
uniform float near_full = 9.0;
uniform float puff_alpha = 1.0;    // cap on soft puffs and drops (the kart games keep their spray and smoke semi-transparent)
// Blender-rendered sprite atlas (assets-src/fx/fx_particles.py: 8 x 8 cells; rows of life frames or random variants, see cell()).
// Off (or no texture): the procedural toy shapes below.
uniform bool use_atlas = false;
uniform sampler2D atlas : source_color, filter_linear_mipmap, repeat_disable;
#include "res://assets/minigames/shaders/kart_see_through.gdshaderinc"

varying float shape;
varying float alpha;
varying float see;
varying vec2 q;
varying float life;
varying float variant;

void vertex() {
	float s = length(MODEL_MATRIX[0].xyz);
	vec3 center = MODEL_MATRIX[3].xyz;
	float a = INSTANCE_CUSTOM.y;
	vec2 p = VERTEX.xy;
	q = p * 2.0;
	vec2 r = vec2(p.x * cos(a) - p.y * sin(a), p.x * sin(a) + p.y * cos(a));
	shape = INSTANCE_CUSTOM.x;
	life = INSTANCE_CUSTOM.w;
	variant = fract(sin(float(INSTANCE_ID) * 12.9898 + 4.1) * 43758.5453);
	bool flat_shape = (shape > 6.5 && shape < 8.5) || (shape > 13.5 && shape < 14.5);
	if (shape > 8.5 && shape < 9.5) {
		// 9: water drop, camera-facing but stretched along its on-screen velocity (worked out on the CPU:
		// INSTANCE_CUSTOM.y = its angle on screen, .w = its on-screen speed)
		vec2 along = vec2(cos(a), sin(a));
		vec2 side = vec2(along.y, -along.x);
		float st = 1.0 + clamp(INSTANCE_CUSTOM.w * 0.09, 0.0, 2.2);
		vec2 v2 = side * p.x * s + along * p.y * s * st;
		vec3 world = center + INV_VIEW_MATRIX[0].xyz * v2.x + INV_VIEW_MATRIX[1].xyz * v2.y;
		VERTEX = (VIEW_MATRIX * vec4(world, 1.0)).xyz;
		float d = -(VIEW_MATRIX * vec4(center, 1.0)).z;
		if (d > 0.01) VERTEX *= max(d - min(s * st, 2.0), min(d, 0.6)) / d;
	} else if (flat_shape) {
		// 7: ground ring, 8: foam patch, 14: splat; lying flat in the XZ plane (shockwaves on a floor; no billboard, so the floor never cuts it)
		vec3 world = center + (vec3(1.0, 0.0, 0.0) * r.x + vec3(0.0, 0.0, 1.0) * r.y) * s;
		VERTEX = (VIEW_MATRIX * vec4(world, 1.0)).xyz;
	} else {
		vec3 world = center + (INV_VIEW_MATRIX[0].xyz * r.x + INV_VIEW_MATRIX[1].xyz * r.y) * s;
		VERTEX = (VIEW_MATRIX * vec4(world, 1.0)).xyz;
		// slide the sprite along the view ray toward the camera by about its size: same picture on screen, but its
		// depth sits in front of a floor or wall it was emitted next to (a burst at ball height is never cut in half)
		float d = -(VIEW_MATRIX * vec4(center, 1.0)).z;
		if (d > 0.01) VERTEX *= max(d - min(s, 2.0), min(d, 0.6)) / d;
	}
	NORMAL = vec3(0.0, 0.0, 1.0);
	alpha = INSTANCE_CUSTOM.z;
	see = 1.0;
	bool soft = shape < 0.5 || (shape > 8.5 && shape < 9.5) || (shape > 12.5 && shape < 13.5);
	if (see_n > 0 && soft) {
		see = kart_see_through(center, s * 0.5, CAMERA_POSITION_WORLD) * puff_alpha;
	} else if (soft) {
		see = puff_alpha;
	}
}

float star(vec2 p, float points, float inner) {
	float seg = 6.2831853 / points;
	float h = seg * 0.5;
	float a = abs(mod(atan(p.x, p.y) + h, seg) - h);
	float edge = inner * sin(h) / (sin(a) + inner * sin(h - a));
	return 1.0 - smoothstep(edge * 0.94 - 0.05, edge * 0.94, length(p));
}

// atlas cell range of a shape: (row, first column, cells, 1 = frames over its life / 0 = random variants)
ivec4 cell(int sh) {
	if (sh == 0) return ivec4(0, 0, 8, 1);    // snow puff
	if (sh == 1) return ivec4(2, 0, 8, 0);    // star
	if (sh == 2) return ivec4(3, 0, 8, 1);    // sparkle (glow on black)
	if (sh == 3) return ivec4(4, 0, 4, 0);    // confetti
	if (sh == 4) return ivec4(7, 0, 2, 1);    // ring
	if (sh == 5) return ivec4(5, 0, 4, 0);    // snow chunk
	if (sh == 6) return ivec4(6, 0, 4, 0);    // snowflake
	if (sh == 7) return ivec4(7, 2, 2, 1);    // ground ring
	if (sh == 9) return ivec4(7, 4, 2, 0);    // drop
	if (sh == 10) return ivec4(4, 4, 4, 0);   // feather
	if (sh == 11) return ivec4(5, 4, 4, 0);   // shard
	if (sh == 12) return ivec4(6, 4, 4, 0);   // heart
	if (sh == 13) return ivec4(1, 0, 8, 1);   // smoke / steam
	return ivec4(7, 6, 2, 0);                 // 8 foam, 14 splat
}

vec4 atlas_at(int row, int c, vec2 uv) {
	return texture(atlas, (vec2(float(c), float(row)) + uv) / 8.0);
}

void fragment() {
	float r = length(q);
	float m = 0.0;
	vec3 col = COLOR.rgb;
	int sh = int(shape + 0.5);
	if (use_atlas) {
		ivec4 ce = cell(sh);
		vec2 uv = clamp(q * vec2(0.5, -0.5) + 0.5, vec2(0.006), vec2(0.994));
		vec4 tx;
		if (ce.w == 1) {
			float f = clamp(sh == 9 ? 0.0 : life, 0.0, 1.0) * float(ce.z - 1);
			int f0 = int(floor(f));
			int f1 = min(f0 + 1, ce.z - 1);
			tx = mix(atlas_at(ce.x, ce.y + f0, uv), atlas_at(ce.x, ce.y + f1, uv), fract(f));
		} else {
			tx = atlas_at(ce.x, ce.y + min(int(variant * float(ce.z)), ce.z - 1), uv);
		}
		col = COLOR.rgb * tx.rgb;
		m = tx.a;
	} else if (sh == 0 || sh == 13 || sh == 14) {            // soft puff
		m = 1.0 - smoothstep(0.5, 1.0, r);
		col = mix(col, vec3(1.0), 0.25 * (1.0 - r));
	} else if (sh == 1 || sh == 12) {     // 5-point star (and the heart's stand-in)
		m = star(q, 5.0, 0.45);
	} else if (sh == 2) {     // 4-point sparkle
		vec2 a = abs(q);
		float d = pow(a.x, 0.55) + pow(a.y, 0.55);
		m = 1.0 - smoothstep(0.86, 0.98, d);
	} else if (sh == 3 || sh == 10) {     // confetti rectangle (and the feather's stand-in)
		vec2 a = abs(q);
		m = step(a.x, 0.9) * step(a.y, 0.5);
	} else if (sh == 4) {     // ring shockwave
		m = smoothstep(0.62, 0.72, r) * (1.0 - smoothstep(0.9, 1.0, r));
	} else if (sh == 5 || sh == 11) {     // hard dot (and the shard's stand-in)
		m = 1.0 - smoothstep(0.85, 0.98, r);
	} else if (sh == 7) {     // ground shockwave: bright rim, faint inside
		m = smoothstep(0.6, 0.74, r) * (1.0 - smoothstep(0.9, 1.0, r)) + 0.18 * (1.0 - smoothstep(0.3, 0.75, r)) * step(r, 1.0);
		col = mix(col, vec3(1.0), 0.35 * smoothstep(0.7, 0.85, r) * (1.0 - smoothstep(0.85, 0.95, r)));
	} else if (sh == 9) {     // water drop: round head leading (+y), tapering tail; darker blue rim, white glint
		vec2 h = q - vec2(0.0, 0.38);
		float head = length(h) / 0.6;
		float hw = 0.6 * clamp((q.y + 1.0) / 1.38, 0.0, 1.0);
		float tail = q.y < 0.38 ? abs(q.x) / max(hw, 1e-3) : 2.0;
		float dd = min(head, tail);
		m = 1.0 - smoothstep(0.82, 1.0, dd);
		col = mix(col, col * vec3(0.5, 0.72, 0.95), smoothstep(0.45, 0.95, dd));
		col = mix(col, vec3(1.0), 0.9 * (1.0 - smoothstep(0.0, 0.22, length(h - vec2(-0.2, 0.18)))));
	} else if (sh == 8) {     // foam patch on water: soft blotchy white disc
		float blot = 0.6 + 0.4 * sin(q.x * 9.0 + q.y * 3.0) * sin(q.y * 8.0 - q.x * 2.0);
		m = (1.0 - smoothstep(0.45, 1.0, r)) * blot;
	} else {                  // 6: snowflake
		float an = atan(q.y, q.x);
		float arm = abs(sin(an * 3.0));
		m = (1.0 - smoothstep(0.08, 0.2, arm * r)) * (1.0 - smoothstep(0.85, 1.0, r));
		m = max(m, 1.0 - smoothstep(0.15, 0.25, r));
	}
	ALBEDO = col;
	float nf = 1.0;
	if (near_fade > 0.0) {
		float dpt = -VERTEX.z;
		nf = 0.35 * smoothstep(0.8, 2.5, dpt) + 0.65 * smoothstep(near_full - 2.0, near_full, dpt);
		nf = mix(1.0, nf, near_fade);
	}
	ALPHA = m * alpha * COLOR.a * nf * see;
}
