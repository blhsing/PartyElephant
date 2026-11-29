// Glide Academy - scatter balls and giants: toy baubles (unit sphere, instance colour; alpha = fade, dithered).
// INSTANCE_CUSTOM.x: 0 bauble, 1 giant (striped ornament).
shader_type spatial;
render_mode unshaded;

varying vec3 lp;
varying vec3 wn;
varying float vz;
varying float kind;
varying float fade;
varying float xr;

void vertex() {
	xr = INSTANCE_CUSTOM.y;
	lp = VERTEX;
	wn = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	vz = -(MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).z;
	kind = INSTANCE_CUSTOM.x;
	fade = COLOR.a;
}

float dither(vec2 frag) {
	return fract(52.9829189 * fract(dot(frag, vec2(0.06711056, 0.00583715))));
}

void fragment() {
	float appear = 1.0 - smoothstep(72.0, 84.0, vz);
	if (dither(FRAGCOORD.xy) > fade * appear) { discard; }
	vec3 base = COLOR.rgb;
	vec3 n = normalize(wn);
	if (kind > 0.5) {
		float band = step(0.5, fract(lp.y * 2.5 + 0.25));
		base = mix(base, vec3(1.0, 0.95, 0.85), band * 0.9);
		float zig = abs(fract(atan(lp.z, lp.x) / 6.2831853 * 10.0) - 0.5) * 0.5;
		base = mix(base, vec3(0.95, 0.21, 0.29), step(abs(lp.y - 0.05 - zig * 0.5), 0.07));
	} else {
		float cap = smoothstep(0.80, 0.84, lp.y);
		base = mix(base, vec3(1.0, 0.86, 0.35), cap);
		base = mix(base, vec3(1.0), step(abs(lp.y - 0.15), 0.09) * 0.75);
	}
	float ndl = dot(n, normalize(vec3(-0.42, 0.66, 0.62)));
	float lit = smoothstep(-0.03, 0.03, ndl + 0.05);
	vec3 col = mix(base * 0.70 * vec3(0.90, 0.78, 0.95), base, lit);
	col = mix(col, vec3(1.0), smoothstep(0.90, 0.93, ndl) * 0.85);
	// ink rim
	float rim = 1.0 - clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0);
	col = mix(col, vec3(0.227, 0.137, 0.282), smoothstep(0.80, 0.86, rim));
	float far = smoothstep(45.0, 90.0, vz);
	col = mix(col, vec3(0.30, 0.22, 0.50), far * 0.5);
	ALBEDO = col;
}
