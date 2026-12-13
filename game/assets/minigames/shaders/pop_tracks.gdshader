// Jingle Pop tyre tracks: ground-aligned strips (MultiMesh), lit by the scene, fading out over `life` seconds of game time.
// Per instance: COLOR.rgb = tint of the compressed snow, COLOR.a = strength; INSTANCE_CUSTOM.x = birth time.
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, specular_disabled;

uniform float now = 0.0;
uniform float life = 20.0;

varying vec4 tint;
varying float birth;
varying vec2 uv;

void vertex() {
	tint = COLOR;
	birth = INSTANCE_CUSTOM.x;
	uv = UV;
	// lift over the ground a little more the further away it is (no z-fighting at range)
	vec3 wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	float d = length((VIEW_MATRIX * vec4(wp, 1.0)).xyz);
	VERTEX.y += 0.018 + d * 0.0012;
}

void fragment() {
	float age = now - birth;
	float fade = clamp(1.0 - age / life, 0.0, 1.0);
	fade = fade * fade * (3.0 - 2.0 * fade);
	// soft edges across the strip, a faint tread rib along it
	float edge = smoothstep(0.0, 0.22, uv.x) * smoothstep(1.0, 0.78, uv.x);
	float rib = 0.9 + 0.1 * step(0.5, fract(uv.x * 4.0 + 0.1));
	ALBEDO = tint.rgb;
	ROUGHNESS = 0.9;
	ALPHA = clamp(edge * rib * tint.a * fade, 0.0, 1.0);
}
