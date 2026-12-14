// Jingle Pop's Eggnog Slick spill (PopEggnog.cs): a thin film of eggnog on the ground. UV.x: 0 centre .. 1 edge of the liquid .. 1.15 outer edge
// of the damp halo. Cream with a warm tint, more saturated where the edge rises into a meniscus; slow ripples bend the wet highlights and a fake
// sky reflection (fresnel) plus a sun glint keep it reading as liquid from the high broadcast camera, where real specular rarely lines up.
// The albedo is more saturated than eggnog looks: the arena's blue ambient light and ACES grey it down to a pale butter cream on screen.
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

uniform vec3 cream : source_color = vec3(0.98, 0.82, 0.38);
uniform vec3 warm : source_color = vec3(0.90, 0.60, 0.22);
uniform vec3 damp : source_color = vec3(0.62, 0.62, 0.66);
uniform vec3 sky_top : source_color = vec3(0.92, 0.94, 1.0);
uniform vec3 sky_low : source_color = vec3(1.0, 0.97, 0.92);
uniform vec3 sun_dir = vec3(-0.45, 0.75, -0.5);
uniform float ripple = 0.35;
instance uniform float fade = 1.0;

varying vec2 lp;
varying float edge;

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float vnoise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}
// octaves turned against each other so no grid shows in the ripples
float waves(vec2 p, float t) {
	const mat2 r1 = mat2(vec2(0.8, -0.6), vec2(0.6, 0.8));
	const mat2 r2 = mat2(vec2(0.28, -0.96), vec2(0.96, 0.28));
	return vnoise(p * 1.4 + vec2(t * 0.11, t * 0.07)) * 0.55 + vnoise(r1 * p * 2.9 - vec2(t * 0.05, -t * 0.13)) * 0.3
		+ vnoise(r2 * p * 6.3 + t * 0.2) * 0.15;
}

void vertex() {
	lp = VERTEX.xz;
	edge = UV.x;
}

void fragment() {
	float t = edge;
	if (t > 1.0) {
		// damp snow just past the liquid: a darker, slightly glossy soaked band that fades out
		float a = 1.0 - smoothstep(1.0, 1.15, t);
		ALBEDO = damp;
		ROUGHNESS = 0.35;
		SPECULAR = 0.5;
		ALPHA = a * a * 0.32 * fade;
	} else {
		float e = 0.05;
		float h0 = waves(lp, TIME), hx = waves(lp + vec2(e, 0.0), TIME), hz = waves(lp + vec2(0.0, e), TIME);
		float amp = ripple * (1.0 - 0.6 * smoothstep(0.85, 1.0, t));
		vec3 wn = normalize(vec3((h0 - hx) / e * amp * 0.1, 1.0, (h0 - hz) / e * amp * 0.1));
		vec3 wv = (VIEW_MATRIX * vec4(wn.x, 0.0, wn.z, 0.0)).xyz;
		vec3 n = normalize(NORMAL + wv);
		NORMAL = n;
		float men = smoothstep(0.84, 0.96, t);
		vec3 col = mix(cream, warm, 0.18 + 0.45 * men);
		// faint swirls of the custard where it was poured (froth thinning into the film)
		float sw = vnoise(lp * 0.9 + vec2(sin(length(lp) * 2.2) * 0.8, 0.0));
		col = mix(col, col * vec3(1.03, 1.0, 0.95), sw * 0.5);
		ALBEDO = col;
		ROUGHNESS = 0.03;
		SPECULAR = 0.6;
		CLEARCOAT = 0.5;
		CLEARCOAT_ROUGHNESS = 0.02;
		// fake environment: reflect the view about the rippled normal (world space)
		vec3 nw = normalize((INV_VIEW_MATRIX * vec4(n, 0.0)).xyz);
		vec3 vw = normalize((INV_VIEW_MATRIX * vec4(VIEW, 0.0)).xyz);
		vec3 r = reflect(-vw, nw);
		float fres = 0.08 + 0.92 * pow(1.0 - clamp(dot(nw, vw), 0.0, 1.0), 5.0);
		vec3 sky = mix(sky_low, sky_top, clamp(r.y, 0.0, 1.0));
		float glint = pow(max(dot(r, normalize(sun_dir)), 0.0), 220.0) * 2.5 + pow(max(dot(r, normalize(sun_dir)), 0.0), 24.0) * 0.18;
		// broad soft sheens drifting over the film (the sky caught in the slow swell) and streaks where small ripples face it
		float sheen = smoothstep(0.6, 0.82, waves(lp * 0.45 + vec2(3.7, 1.3), TIME * 0.6));
		float streak = smoothstep(0.58, 0.78, h0) * 0.1;
		// the meniscus: a bright rim on the side of the edge that faces the light, a thin warm shadow line along the very edge
		vec2 outw = normalize(lp + vec2(1e-4));
		float rimband = smoothstep(0.88, 0.95, t) * (1.0 - smoothstep(0.965, 0.99, t));
		float rimlit = rimband * clamp(dot(outw, -normalize(sun_dir.xz)) * 0.8 + 0.35, 0.0, 1.0);
		float lip = smoothstep(0.972, 0.99, t);
		ALBEDO = mix(col, warm * 0.78, lip * 0.7);
		EMISSION = sky * (fres * 0.3 + sheen * 0.1 + streak * 0.6) + vec3(1.0, 0.98, 0.94) * (glint + rimlit * 0.3);
		// opaque custard (a hair of see-through in the middle), a crisp antialiased outer edge
		float aa = 1.0 - smoothstep(0.975, 1.0, t);
		ALPHA = mix(0.97, 1.0, men) * aa * fade;
	}
}
