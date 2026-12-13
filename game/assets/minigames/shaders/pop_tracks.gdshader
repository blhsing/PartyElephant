// Jingle Pop tyre tracks: ground-aligned strips (MultiMesh), lit by the scene, fading out over `life` seconds of game time.
// Per instance: COLOR.rgb = tint, COLOR.a = strength; INSTANCE_CUSTOM = (birth time, kind 0 snow track / 1 skid mark or scuff, life scale, -).
// Skid marks (dark rubber on hard floors, white scuffs on ice) take their grain from a CC0 rubber texture sampled in world space, so a long mark is
// streaky and broken up instead of a flat ribbon.
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, specular_disabled;

uniform float now = 0.0;
uniform float life = 20.0;
uniform sampler2D grain : source_color, filter_linear_mipmap, repeat_enable;

varying vec4 tint;
varying float birth;
varying float kind;
varying float lscale;
varying vec2 uv;
varying vec3 wpos;

void vertex() {
	tint = COLOR;
	birth = INSTANCE_CUSTOM.x;
	kind = INSTANCE_CUSTOM.y;
	lscale = max(INSTANCE_CUSTOM.z, 0.02);
	uv = UV;
	vec3 wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	wpos = wp;
	float d = length((VIEW_MATRIX * vec4(wp, 1.0)).xyz);
	VERTEX.y += 0.018 + d * 0.0012;
}

void fragment() {
	float age = now - birth;
	float l = (kind > 0.5 ? life * 0.9 : life) * (kind > 0.5 ? lscale : 1.0);
	float fade = clamp(1.0 - age / l, 0.0, 1.0);
	fade = fade * fade * (3.0 - 2.0 * fade);
	float edge = smoothstep(0.0, 0.22, uv.x) * smoothstep(1.0, 0.78, uv.x);
	if (kind > 0.5) {
		// rubber: a hard edge, a heavier core, speckled by the texture grain
		float g = texture(grain, wpos.xz * 0.55).r;
		float g2 = texture(grain, wpos.xz * 1.7 + 0.37).g;
		float breakup = smoothstep(0.12, 0.62, g * 1.15 + g2 * 0.55);
		float core = smoothstep(0.0, 0.3, uv.x) * smoothstep(1.0, 0.7, uv.x);
		ALBEDO = tint.rgb * (0.75 + 0.5 * g);
		ROUGHNESS = 0.55;
		ALPHA = clamp(core * breakup * tint.a * fade, 0.0, 1.0);
	} else {
		float rib = 0.9 + 0.1 * step(0.5, fract(uv.x * 4.0 + 0.1));
		ALBEDO = tint.rgb;
		ROUGHNESS = 0.9;
		ALPHA = clamp(edge * rib * tint.a * fade, 0.0, 1.0);
	}
}
