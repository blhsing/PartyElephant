// Jingle Pop snowball (thrown and orbiting): packed snow, not a glowing white sphere. The mesh is a lumpy sphere (PopProjectileLayer.SnowballMesh); here the
// CC0 snow texture (object-space triplanar, so it rolls with the ball) gives grain and the albedo variation, a 3D value-noise bump adds the hand-packed
// dents and crumbs, and the albedo stays below 0.8 so the scene's exposure keeps detail in it. Dissolves (dither) inside fade_near .. fade_far m of the camera.
shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

uniform sampler2D snow_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform bool has_tex = false;
uniform vec3 tint : source_color = vec3(0.80, 0.84, 0.90);
uniform float tex_scale = 1.4;
uniform float bump = 1.0;
uniform float fade_near = 0.8;
uniform float fade_far = 2.5;

varying vec3 op;
varying vec3 onrm;

float h3(vec3 p) { p = fract(p * 0.3183099 + 0.1); p *= 17.0; return fract(p.x * p.y * p.z * (p.x + p.y + p.z)); }
float n3(vec3 x) {
	vec3 i = floor(x); vec3 f = fract(x); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(mix(h3(i), h3(i + vec3(1, 0, 0)), f.x), mix(h3(i + vec3(0, 1, 0)), h3(i + vec3(1, 1, 0)), f.x), f.y),
	           mix(mix(h3(i + vec3(0, 0, 1)), h3(i + vec3(1, 0, 1)), f.x), mix(h3(i + vec3(0, 1, 1)), h3(i + vec3(1, 1, 1)), f.x), f.y), f.z);
}
float relief(vec3 p) { return n3(p * 7.0) * 0.6 + n3(p * 19.0) * 0.3 + n3(p * 47.0) * 0.1; }

void vertex() {
	op = VERTEX;
	onrm = NORMAL;
}

void fragment() {
	float d = length(VERTEX);
	float k = smoothstep(fade_near, fade_far, d);
	if (k < 0.999) {
		float ign = fract(52.9829189 * fract(dot(FRAGCOORD.xy, vec2(0.06711056, 0.00583715))));
		if (k <= ign) discard;
	}
	vec3 p = op;
	vec3 an = abs(normalize(onrm));
	an = pow(an, vec3(4.0)); an /= (an.x + an.y + an.z);
	float g = 1.0;
	if (has_tex) {
		vec3 tx = texture(snow_tex, p.yz * tex_scale).rgb, ty = texture(snow_tex, p.xz * tex_scale).rgb, tz = texture(snow_tex, p.xy * tex_scale).rgb;
		vec3 t = tx * an.x + ty * an.y + tz * an.z;
		g = dot(t, vec3(0.333)) / 0.72;          // the photo is mid-light grey: use it as grain around 1
	}
	float r = relief(p);
	// object-space bump gradient -> view space
	float e = 0.012;
	vec3 grad = vec3(relief(p + vec3(e, 0, 0)) - relief(p - vec3(e, 0, 0)), relief(p + vec3(0, e, 0)) - relief(p - vec3(0, e, 0)), relief(p + vec3(0, 0, e)) - relief(p - vec3(0, 0, e))) / (2.0 * e);
	vec3 gv = (VIEW_MATRIX * (MODEL_MATRIX * vec4(grad, 0.0))).xyz;
	NORMAL = normalize(NORMAL - (gv - NORMAL * dot(gv, NORMAL)) * bump * 0.06);
	vec3 c = tint * clamp(g, 0.75, 1.15) * (0.9 + 0.12 * r);
	ALBEDO = min(c, vec3(0.86));
	ROUGHNESS = 0.82 - 0.2 * smoothstep(0.7, 0.9, r);  // a few icy, packed crumbs glint
	SPECULAR = 0.4;
	AO = 0.75 + 0.25 * r;
	AO_LIGHT_AFFECT = 0.3;
}
