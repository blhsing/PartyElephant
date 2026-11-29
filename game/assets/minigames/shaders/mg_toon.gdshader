// Party Elephant minigames - flat two-tone toy shader for props (unlit, same key direction as the chibis).
// Colour = vertex colour (linear) * tint; MultiMesh instance colours multiply in through COLOR.
shader_type spatial;
render_mode unshaded;

uniform vec4 tint : source_color = vec4(1.0);
uniform vec3 key_dir = vec3(-0.42, 0.66, 0.62);
uniform float shade_value = 0.74;
uniform float rim_amount = 0.0;
uniform vec3 emission : source_color = vec3(0.0);
instance uniform vec4 inst_tint : source_color = vec4(1.0);
uniform float twinkle = 0.0;            // > 0: string-light bulbs, two-frame brightness swap staggered per instance
instance uniform float flash = 0.0;

varying vec3 wn;
varying float tw;

void vertex() {
	tw = step(0.5, fract(float(INSTANCE_ID) * 0.618034 + TIME * 0.7));
	wn = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	vec3 base = COLOR.rgb * tint.rgb * inst_tint.rgb;
	vec3 n = normalize(wn);
	float ndl = dot(n, normalize(key_dir));
	float lit = smoothstep(-0.03, 0.03, ndl + 0.08);
	float grey = dot(base, vec3(0.299, 0.587, 0.114));
	vec3 sh = mix(vec3(grey), base, 1.15) * shade_value * vec3(0.90, 0.80, 0.95);
	vec3 col = mix(sh, base, lit);
	col += base * 0.10 * smoothstep(0.75, 0.95, ndl);
	float rim = pow(1.0 - clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0), 3.0) * rim_amount;
	col *= mix(1.0, 0.55 + 0.75 * tw, twinkle);
	col = mix(col + vec3(rim) + emission, vec3(1.0), flash);
	ALBEDO = col;
}
