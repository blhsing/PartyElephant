// Bumper Bash - translucent toy capsule ball in the slot colour with the slot pattern (solid / dots / stripes).
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled;

instance uniform vec4 color : source_color = vec4(1.0, 0.3, 0.3, 1.0);
instance uniform vec4 color2 : source_color = vec4(1.0);
instance uniform float pattern = 0.0;     // 0 solid, 1 dots, 2 stripes
instance uniform float glow = 0.0;        // dash / hit flash 0..1
instance uniform float fade = 1.0;

varying vec3 lp;

void vertex() { lp = normalize(VERTEX); }

void fragment() {
	vec3 n = normalize(NORMAL);
	if (!FRONT_FACING) { n = -n; }
	float fres = pow(1.0 - clamp(dot(n, normalize(VIEW)), 0.0, 1.0), 2.2);
	vec3 col = color.rgb;
	float a = 0.08 + fres * 0.7;
	// equator band so the rolling reads
	float band = 1.0 - smoothstep(0.10, 0.13, abs(lp.y));
	float pat = 0.0;
	if (pattern > 1.5) {
		pat = smoothstep(0.42, 0.5, abs(fract((lp.x + lp.y + lp.z) * 2.6) - 0.5) * 2.0 - 0.1);
	} else if (pattern > 0.5) {
		vec3 q = fract(lp * 2.4 + 0.5) - 0.5;
		pat = 1.0 - smoothstep(0.16, 0.2, length(q));
	}
	col = mix(col, color2.rgb, pat * 0.9);
	a = max(a, pat * 0.6);
	col = mix(col, vec3(1.0), band * 0.6);
	a = max(a, band * 0.6);
	// meridian seam
	float seam = 1.0 - smoothstep(0.03, 0.05, abs(lp.x));
	col = mix(col, color.rgb * 0.75, seam * (1.0 - band));
	a = max(a, seam * 0.6);
	// glossy highlight (front faces only)
	if (FRONT_FACING) {
		vec3 hdir = normalize(vec3(-0.70, 0.45, 0.55));
		float hl = smoothstep(0.955, 0.975, dot(normalize((INV_VIEW_MATRIX * vec4(n, 0.0)).xyz), hdir));
		col = mix(col, vec3(1.0), hl);
		a = max(a, hl * 0.9);
	} else {
		a *= 0.3;
	}
	col = mix(col, vec3(1.0), glow * 0.7);
	a = clamp(a + glow * 0.3, 0.0, 1.0);
	ALBEDO = col;
	ALPHA = a * fade;
}
