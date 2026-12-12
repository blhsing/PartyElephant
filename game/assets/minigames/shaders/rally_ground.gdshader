// Jingle Rally: the snow field under the circuit. Flat toy snow with a faint tile pattern; gaps (ravines) are cut out of it
// so the pit boxes built under them show through. Gap i = box in the plane: centre (xz), unit tangent (xz), half length, half width.
shader_type spatial;
render_mode unshaded, cull_disabled;

uniform vec3 snow : source_color = vec3(0.90, 0.95, 1.0);
uniform vec3 snow_far : source_color = vec3(0.74, 0.84, 0.96);
uniform vec4 gap_a[4];          // cx, cz, tx, tz
uniform vec4 gap_b[4];          // half length, half width, 0, 0
uniform int gap_count = 0;
uniform float fade_dist = 500.0;

varying vec3 wp;

void vertex() {
	wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	for (int i = 0; i < 4; i++) {
		if (i >= gap_count) { break; }
		vec2 d = wp.xz - gap_a[i].xy;
		float along = dot(d, gap_a[i].zw);
		float across = dot(d, vec2(-gap_a[i].w, gap_a[i].z));
		if (abs(along) < gap_b[i].x && abs(across) < gap_b[i].y) { discard; }
	}
	vec2 g = floor(wp.xz / 6.0);
	float chk = mod(g.x + g.y, 2.0);
	vec3 col = snow * (1.0 - 0.035 * chk);
	float far = smoothstep(120.0, fade_dist, length(wp.xz - vec2(0.0)));
	ALBEDO = mix(col, snow_far, far * 0.6);
}
