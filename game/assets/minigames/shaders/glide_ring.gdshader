// Glide Academy - ribbon rings of the tunnel (candy stripes) and obstacle depth rings. Instance colour = stripe colour.
shader_type spatial;
render_mode unshaded;

uniform float stripes = 24.0;
varying vec3 lp;
varying float vz;
varying vec3 wn;

void vertex() {
	lp = VERTEX;
	vz = -(MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).z;
	wn = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	float an = atan(lp.y, lp.x);
	float s = step(0.5, fract(an / 6.2831853 * stripes));
	vec3 col = mix(vec3(1.0), COLOR.rgb, s);
	float lit = smoothstep(-0.03, 0.03, dot(normalize(wn), normalize(vec3(-0.42, 0.66, 0.62))) + 0.25);
	col = mix(col * 0.72 * vec3(0.90, 0.80, 0.95), col, lit);
	float far = smoothstep(60.0, 115.0, vz);
	col = mix(col, vec3(0.20, 0.17, 0.42), far * 0.9);
	ALBEDO = col;
}
