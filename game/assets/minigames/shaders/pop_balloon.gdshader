// Latex party balloon (Jingle Pop): instance colour (MultiMesh COLOR) is the latex. Thin latex is darker and deeper where it is thick (the middle, facing
// the viewer) and lighter, more saturated and glowing where light passes through at grazing angles; a hard "window" reflection and a small secondary
// one sell the glossy skin; a faint rubbery noise breaks the perfect sphere. Lit, so it takes the arena's sun and shadows.
shader_type spatial;
render_mode cull_disabled, diffuse_burley, specular_schlick_ggx;

instance uniform vec4 tint : source_color = vec4(1.0);
uniform float gloss = 0.12;
uniform float translucency = 0.55;
// near-camera dissolve (PopBalloonBatch.FadeNear / FadeFar): measured from the balloon's centre minus half its radius, so one balloon dissolves as a whole;
// centre_y = height of the centre in mesh units (0.75 for the balloon, 0 for shreds)
uniform float fade_near = 0.9;
uniform float fade_far = 2.6;
uniform float centre_y = 0.75;

varying vec3 lpos;
varying float near_k;

float hash21(vec2 p) { p = fract(p * vec2(233.34, 851.73)); p += dot(p, p + 23.45); return fract(p.x * p.y); }

void vertex() {
	lpos = VERTEX;
	vec3 c = (MODEL_MATRIX * vec4(0.0, centre_y, 0.0, 1.0)).xyz;
	float r = length(MODEL_MATRIX[0].xyz) * 0.5;
	near_k = smoothstep(fade_near, fade_far, length(c - CAMERA_POSITION_WORLD) - r * 0.5);
}

void fragment() {
	if (near_k < 0.999) {
		// interleaved gradient noise: a fine, stable dither (TAA / FXAA friendly)
		float ign = fract(52.9829189 * fract(dot(FRAGCOORD.xy, vec2(0.06711056, 0.00583715))));
		if (near_k <= ign) discard;
	}
	vec3 n = normalize(NORMAL);
	vec3 v = normalize(VIEW);
	float ndv = clamp(dot(n, v), 0.0, 1.0);
	float edge = pow(1.0 - ndv, 2.2);
	vec3 latex = COLOR.rgb * tint.rgb;
	// pastel slot colours (the Light tone) would read as grey under the warm sun: real pastel latex keeps its hue, so low-saturation colours get more chroma
	float lmax = max(latex.r, max(latex.g, latex.b)), lmin = min(latex.r, min(latex.g, latex.b));
	float sat = (lmax - lmin) / max(lmax, 1e-4);
	float lu = dot(latex, vec3(0.2126, 0.7152, 0.0722));
	latex = max(mix(vec3(lu), latex, 1.0 + 1.2 * clamp(1.0 - sat / 0.75, 0.0, 1.0)), vec3(0.0));
	float noise = hash21(floor(lpos.xz * 90.0 + lpos.y * 40.0)) * 0.03;
	vec3 thick = latex * (0.78 - noise);
	vec3 thin = mix(latex, vec3(1.0), 0.22) * 1.15;
	ALBEDO = mix(thick, thin, edge * 0.8);
	ROUGHNESS = gloss;
	SPECULAR = 0.9;
	CLEARCOAT = 0.8;
	CLEARCOAT_ROUGHNESS = 0.04;
	RIM = 0.3;
	RIM_TINT = 0.7;
	// window reflection in view space: a soft rounded rectangle upper left (soft edged like a real softbox on latex), a small dot lower right
	vec2 q = n.xy;
	vec2 w = abs(q - vec2(-0.36, 0.42)) - vec2(0.115, 0.17);
	float win = 1.0 - smoothstep(-0.03, 0.09, length(max(w, 0.0)) + min(max(w.x, w.y), 0.0));
	win *= smoothstep(0.1, 0.4, n.z);
	float dotl = 1.0 - smoothstep(0.03, 0.07, length(q - vec2(0.42, -0.4)));
	vec3 glowc = latex * edge * translucency * 0.55 + vec3(1.0) * (win * 0.6 + dotl * 0.22);
	EMISSION = glowc;
}
