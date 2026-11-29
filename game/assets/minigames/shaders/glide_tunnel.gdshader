// Glide Academy - the ice tunnel wall seen from inside: translucent candy-cane spiral stripes rushing past.
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_front, fog_disabled;

uniform float scroll = 0.0;         // metres flown
uniform float radius = 8.0;
uniform vec3 stripe_a : source_color = vec3(1.0, 1.0, 1.0);
uniform vec3 stripe_b : source_color = vec3(0.56, 0.82, 1.0);
uniform float danger = 0.0;

varying vec3 lp;
varying float vz;

void vertex() {
	lp = VERTEX;
	vz = -(MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).z;
}

void fragment() {
	float an = atan(lp.y, lp.x);
	float z = lp.z - scroll;        // the pattern moves toward +z (the camera) as the flock flies toward -z
	float spiral = fract(an / 6.2831853 * 6.0 + z * 0.045);
	float s = smoothstep(0.0, 0.04, spiral) * (1.0 - smoothstep(0.5, 0.54, spiral));
	// frost sparkle
	vec2 g = vec2(an * radius * 0.8, z * 0.8);
	float h = fract(sin(dot(floor(g), vec2(127.1, 311.7))) * 43758.5453);
	float sp = step(0.93, h) * (1.0 - smoothstep(0.1, 0.3, length(fract(g) - 0.5)));
	vec3 col = mix(stripe_b, stripe_a, s);
	float a = mix(0.10, 0.46, s) + sp * 0.5;
	float far = smoothstep(55.0, 110.0, vz);
	float near = smoothstep(2.0, 9.0, vz);
	ALBEDO = mix(col, vec3(1.0, 0.45, 0.4), danger * 0.4);
	ALPHA = a * (1.0 - far) * near;
}
