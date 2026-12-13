// Closing zone of Jingle Pop: hot cocoa. mode 0 = the liquid (a disc that discards everything inside the open radius), 1 = the warning ring at the next
// radius (emissive orange, pulsing), 2 = the steam wall at the edge (a cylinder with scrolling noise).
shader_type spatial;
render_mode blend_mix, cull_disabled, depth_draw_opaque, diffuse_burley, specular_schlick_ggx;

uniform int mode = 0;
uniform float open_r = 100.0;
uniform float warn_r = 0.0;
uniform float warn_amt = 0.0;
uniform float pulse = 0.0;
uniform float outer_r = 100.0;

varying vec3 wp;

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float vnoise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}
float fbm(vec2 p) { return vnoise(p) * 0.55 + vnoise(p * 2.1 + 7.3) * 0.3 + vnoise(p * 4.3 + 1.7) * 0.15; }

void vertex() {
	wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	if (mode == 0) {
		float w = (fbm(wp.xz * 0.35 + TIME * 0.12) - 0.5) * 0.12 + sin(length(wp.xz) * 1.4 - TIME * 1.1) * 0.025;
		VERTEX.y += w;
	}
}

void fragment() {
	float r = length(wp.xz);
	if (mode == 0) {
		if (r < open_r) { discard; }
		float edge = r - open_r;
		vec2 q = wp.xz * 0.5;
		float e = 0.06;
		float h0 = fbm(q + TIME * 0.06), hx = fbm(q + vec2(e, 0) + TIME * 0.06), hz = fbm(q + vec2(0, e) + TIME * 0.06);
		vec3 n = normalize(vec3((h0 - hx) * 3.0, 1.0, (h0 - hz) * 3.0));
		NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);
		vec3 deep = vec3(0.075, 0.032, 0.016), light = vec3(0.30, 0.15, 0.07);
		vec3 c = mix(deep, light, smoothstep(0.35, 0.75, h0) * 0.6);
		float foam = smoothstep(2.4, 0.0, edge) * (0.35 + 0.65 * vnoise(wp.xz * 1.7 + TIME * 0.3));
		c = mix(c, vec3(0.78, 0.55, 0.38), foam * 0.7);
		ALBEDO = c;
		ROUGHNESS = mix(0.12, 0.5, foam);
		SPECULAR = 0.9;
		RIM = 0.25; RIM_TINT = 0.5;
		EMISSION = vec3(0.45, 0.14, 0.03) * (0.35 + 0.8 * smoothstep(3.0, 0.0, edge)) * (0.7 + 0.3 * pulse);
	} else if (mode == 1) {
		float d = abs(r - warn_r);
		float a = smoothstep(0.8, 0.0, d) * warn_amt;
		float dash = 0.55 + 0.45 * sin(atan(wp.x, wp.z) * 60.0 + TIME * 3.0);
		ALBEDO = vec3(1.0, 0.45, 0.1);
		EMISSION = vec3(1.0, 0.4, 0.08) * (1.4 + 1.4 * pulse) * a;
		ALPHA = a * (0.35 + 0.5 * pulse) * (0.6 + 0.4 * dash);
		if (a < 0.01) { discard; }
	} else {
		float ang = atan(wp.x, wp.z);
		float y = wp.y;
		float n = fbm(vec2(ang * 14.0, y * 0.9 - TIME * 0.5)) ;
		float fade = smoothstep(0.0, 0.7, y) * smoothstep(5.0, 1.2, y);
		ALBEDO = vec3(1.0, 0.92, 0.85);
		ALPHA = clamp(n * 1.2 - 0.25, 0.0, 1.0) * fade * 0.28;
		EMISSION = vec3(0.25, 0.12, 0.06) * ALPHA;
	}
}
