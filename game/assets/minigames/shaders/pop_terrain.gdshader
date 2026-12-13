// Jingle Pop terrain: one lit PBR shader for the whole landscape. Layers (all CC0 ambientCG textures, see assets/minigames/pop/textures/LICENSES.md):
// packed snow with a powder snow blend, black-clear pond ice, granite on steep faces (triplanar), painted wood decks, gingerbread biscuit.
// Vertex colour selects the layer: R = ice, G = painted wood deck, B = gingerbread biscuit/icing, A = powder (fluffy) snow amount.
// Snow gets glitter, a soft rim (powdery look) and blue-ish shadows; ice is glossy with a clear-coat.
// Powder (same approach as Rally's rally_snow): wind ripples and powder lumps as procedural micro relief on top of the photo normal maps, wrap
// lighting with a blue terminator (light scatters through powder, the shadow side never goes black), and crystals that blink with the view.
shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

uniform sampler2D snow_a : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D snow_n : hint_normal, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D snow_r : hint_default_white, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D pow_a : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D pow_n : hint_normal, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D ice_a : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D ice_n : hint_normal, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D rock_a : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D rock_n : hint_normal, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D rock_r : hint_default_white, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D wood_a : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D wood_n : hint_normal, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D bisc_a : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D bisc_n : hint_normal, repeat_enable, filter_linear_mipmap_anisotropic;

uniform vec3 snow_tint : source_color = vec3(0.93, 0.96, 1.0);
uniform vec3 ice_tint : source_color = vec3(0.30, 0.45, 0.60);
uniform vec3 rock_tint : source_color = vec3(0.78, 0.80, 0.84);
uniform vec3 wood_tint : source_color = vec3(0.80, 0.16, 0.14);
uniform vec3 bisc_tint : source_color = vec3(0.78, 0.46, 0.20);
uniform float snow_scale = 0.22;
uniform float rock_scale = 0.42;     // granite tiles every ~2.4 m (the scan's real size; 0.16 blew it up into smears)
uniform float normal_strength = 1.0;
uniform float glitter = 1.0;
uniform float rock_start = 0.30;
uniform float rock_end = 0.55;
uniform float ripple = 1.0;           // strength of the wind ripples / powder lumps (micro relief)
uniform float wrap = 0.55;            // wrap lighting on snow (0 = plain Lambert)
uniform vec3 scatter_tint : source_color = vec3(0.70, 0.82, 1.0);

varying vec3 wp;
varying vec3 wn;
varying vec4 vc;
varying float snow_w;

float hash21(vec2 p) { p = fract(p * vec2(233.34, 851.73)); p += dot(p, p + 23.45); return fract(p.x * p.y); }

float vnoise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash21(i), hash21(i + vec2(1, 0)), f.x), mix(hash21(i + vec2(0, 1)), hash21(i + vec2(1, 1)), f.x), f.y);
}

// powder micro relief height (metres-ish, scaled by the caller): wind ripples bent by slow noise, and soft lumps
float powder_h(vec2 p) {
	return 0.55 * sin(dot(p, vec2(0.38, 6.9)) + 3.2 * vnoise(p * 0.11)) * (0.35 + 0.65 * vnoise(p * 0.07 + 11.0)) + 0.9 * vnoise(p * 0.85) + 0.45 * vnoise(p * 2.3 + 5.0);
}

vec3 tn(sampler2D s, vec2 uv) { return texture(s, uv).xyz * 2.0 - 1.0; }

void vertex() {
	wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	wn = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	vc = COLOR;
}

void fragment() {
	vec3 N = normalize(wn);
	float slope = 1.0 - clamp(N.y, 0.0, 1.0);
	float wRock = smoothstep(rock_start, rock_end, slope);
	float wIce = clamp(vc.r, 0.0, 1.0);
	float wWood = clamp(vc.g, 0.0, 1.0);
	float wBisc = clamp(vc.b, 0.0, 1.0);
	float wPow = clamp(vc.a, 0.0, 1.0);
	float wSnow = clamp(1.0 - max(max(wIce, wWood), wBisc), 0.0, 1.0);
	wRock *= (1.0 - max(wWood, wBisc)) * (1.0 - wIce * 0.8);

	// ---- snow: two scales of packed snow, blended with powder where the data says so (anti-tiling + variation)
	vec2 uv = wp.xz * snow_scale;
	float macro = vnoise(wp.xz * 0.045) * 0.6 + vnoise(wp.xz * 0.19) * 0.4;
	vec3 sA = mix(texture(snow_a, uv).rgb, texture(snow_a, uv * 0.23 + 0.37).rgb, 0.45);
	vec3 pA = texture(pow_a, uv * 0.8).rgb;
	vec3 snowCol = mix(sA, pA, clamp(wPow + macro * 0.35, 0.0, 1.0)) * snow_tint;
	snowCol = mix(snowCol, snowCol * vec3(0.84, 0.90, 1.04), smoothstep(0.35, 0.8, macro) * 0.6);
	float snowRough = mix(texture(snow_r, uv).r, 0.88, wPow);
	vec3 snowN = mix(tn(snow_n, uv), tn(pow_n, uv * 0.8), wPow);

	vec3 albedo = snowCol;
	float rough = clamp(snowRough, 0.55, 1.0);
	vec3 nrm = vec3(snowN.x, snowN.y, 1.0);   // tangent frame of the top projection (x = world x, y = world z)
	float metal = 0.0;
	float spec = 0.45;
	float sparkle = 0.0;

	// ---- pond / glacier ice
	if (wIce > 0.01) {
		vec2 iu = wp.xz * 0.12;
		vec3 ia = mix(texture(ice_a, iu).rgb, texture(ice_a, iu * 0.31 + 0.2).rgb, 0.5) * ice_tint * 2.4;
		albedo = mix(albedo, ia, wIce);
		rough = mix(rough, 0.3 + 0.14 * vnoise(wp.xz * 0.5), wIce);
		nrm = mix(nrm, vec3(tn(ice_n, iu).xy * 0.16, 1.0), wIce);
		spec = mix(spec, 0.5, wIce);
	}
	// ---- painted wood decks (carousel, bridges) and biscuit
	if (wWood > 0.01) {
		vec2 wu = wp.xz * 0.35;
		vec3 wa = texture(wood_a, wu).rgb * wood_tint * 2.0;
		albedo = mix(albedo, wa, wWood);
		rough = mix(rough, 0.42, wWood);
		nrm = mix(nrm, vec3(tn(wood_n, wu).xy, 1.0), wWood);
		spec = mix(spec, 0.6, wWood);
	}
	if (wBisc > 0.01) {
		vec2 bu = wp.xz * 0.5;
		vec3 ba = texture(bisc_a, bu).rgb * bisc_tint * 1.6;
		float icing = smoothstep(0.52, 0.62, vnoise(wp.xz * 0.9 + 4.0));
		ba = mix(ba, vec3(0.96, 0.94, 0.9), icing * 0.9);
		albedo = mix(albedo, ba, wBisc);
		rough = mix(rough, mix(0.7, 0.3, icing), wBisc);
		nrm = mix(nrm, vec3(tn(bisc_n, bu).xy, 1.0), wBisc);
	}
	// perturbed world normal of the flat (top projection) layers
	vec3 Nw = normalize(N + vec3(nrm.x, 0.0, nrm.y) * 0.9 * normal_strength);

	// ---- powder micro relief: wind ripples (long, wavy crests across the prevailing wind) and soft lumps, as a height field h(x,z)
	// whose gradient tilts the normal; fades with distance (no shimmer) and off the snow
	{
		float sW = (1.0 - max(max(wIce, wWood), wBisc));
		float dist = length(wp - CAMERA_POSITION_WORLD);
		float near = 1.0 - smoothstep(35.0, 110.0, dist);
		if (sW * near * ripple > 0.01) {
			vec2 q = wp.xz;
			float e = 0.06;
			// ripples: crests ~0.9 m apart, bent by a slow noise; lumps: two octaves of value noise
			float h0 = powder_h(q);
			float hx = powder_h(q + vec2(e, 0.0));
			float hz = powder_h(q + vec2(0.0, e));
			vec2 g = vec2(hx - h0, hz - h0) / e;
			float amp = 0.085 * ripple * sW * near * (0.6 + 0.6 * wPow);
			// drifts: 3-6 m swells of wind-packed powder (a slower height field, visible further away)
			vec2 qd = q * 0.21;
			float d0 = vnoise(qd) + 0.5 * vnoise(qd * 2.3 + 7.0);
			float dx = vnoise(qd + vec2(0.05, 0.0)) + 0.5 * vnoise((qd + vec2(0.05, 0.0)) * 2.3 + 7.0);
			float dz = vnoise(qd + vec2(0.0, 0.05)) + 0.5 * vnoise((qd + vec2(0.0, 0.05)) * 2.3 + 7.0);
			vec2 gd = vec2(dx - d0, dz - d0) / 0.05 * 0.21;
			float far = 1.0 - smoothstep(70.0, 160.0, dist);
			Nw = normalize(Nw - vec3(g.x, 0.0, g.y) * amp - vec3(gd.x, 0.0, gd.y) * 0.55 * ripple * sW * far);
			// hollows hold a cool blue, crests and lumps are bright (powder catches the light)
			albedo *= mix(vec3(1.0), mix(vec3(0.87, 0.92, 1.0), vec3(1.03), smoothstep(0.45, 1.15, d0)), sW * far * 0.8);
			albedo *= mix(1.0, 0.96 + 0.07 * smoothstep(0.6, 1.6, h0), sW * near);
		}
	}

	// ---- granite on steep faces: triplanar, whiteout-blended normals
	if (wRock > 0.01) {
		vec3 w = pow(abs(N), vec3(5.0));
		w /= (w.x + w.y + w.z);
		vec2 ux = wp.zy * rock_scale, uy = wp.xz * rock_scale, uz = wp.xy * rock_scale;
		vec3 ra = texture(rock_a, ux).rgb * w.x + texture(rock_a, uy).rgb * w.y + texture(rock_a, uz).rgb * w.z;
		// a coarse octave (rotated, ~9 m) breaks the tiling into strata and boulders of different tone
		float cs = 0.27;
		vec3 rc = texture(rock_a, ux.yx * cs + 0.31).rgb * w.x + texture(rock_a, uy.yx * cs + 0.57).rgb * w.y + texture(rock_a, uz.yx * cs + 0.13).rgb * w.z;
		ra *= mix(0.78, 1.22, clamp(dot(rc, vec3(0.333)) * 1.6 - 0.3, 0.0, 1.0));
		float rr = texture(rock_r, ux).r * w.x + texture(rock_r, uy).r * w.y + texture(rock_r, uz).r * w.z;
		vec3 tx = tn(rock_n, ux), ty = tn(rock_n, uy), tz = tn(rock_n, uz);
		tx = vec3(tx.xy + N.zy, abs(tx.z) * N.x);
		ty = vec3(ty.xy + N.xz, abs(ty.z) * N.y);
		tz = vec3(tz.xy + N.xy, abs(tz.z) * N.z);
		vec3 rn = normalize(tx.zyx * w.x + ty.xzy * w.y + tz.xyz * w.z);
		// snow lodged on the ledges of the face (upward-facing facets of the detail normal)
		float lodge = smoothstep(0.55, 0.8, rn.y) * smoothstep(0.35, 0.6, vnoise(wp.xz * 1.3 + wp.y * 0.7));
		vec3 rockCol = mix(ra * rock_tint * 1.1, snowCol, lodge * 0.85);
		albedo = mix(albedo, rockCol, wRock);
		rough = mix(rough, clamp(rr, 0.5, 1.0), wRock);
		Nw = normalize(mix(Nw, rn, wRock));
		spec = mix(spec, 0.35, wRock);
	}

	// ---- glitter on snow: sparse crystal facets that flash when the view lines up with them (Rally's rally_snow crystals), plus a slow twinkle
	float snowAmt = wSnow * (1.0 - wRock);
	if (snowAmt > 0.05 && glitter > 0.0) {
		vec3 cell = floor(wp * 11.0);
		float h = fract(sin(dot(cell, vec3(12.9898, 78.233, 37.719))) * 43758.5453);
		vec3 vw = normalize(CAMERA_POSITION_WORLD - wp);
		float facing = 0.5 + 0.5 * sin(dot(vw.xz, vec2(7.0, 5.0)) * 11.0 + h * 60.0);
		float fadeD = 1.0 - smoothstep(50.0, 130.0, length(wp - CAMERA_POSITION_WORLD));
		sparkle = step(0.975, h) * pow(facing, 3.0) * (0.6 + 0.4 * abs(sin(TIME * 0.7 + h * 40.0))) * glitter * snowAmt * fadeD * 1.6;
	}
	snow_w = snowAmt;

	ALBEDO = albedo;
	ROUGHNESS = rough;
	METALLIC = metal;
	SPECULAR = spec;
	NORMAL = normalize((VIEW_MATRIX * vec4(Nw, 0.0)).xyz);
	EMISSION = vec3(0.9, 0.95, 1.0) * sparkle * 0.6;
	RIM = 0.35 * snowAmt * (0.4 + wPow);
	RIM_TINT = 0.6;
	AO = mix(1.0, 0.82 + 0.18 * smoothstep(0.0, 0.35, N.y), wRock);
	if (wIce > 0.5) { CLEARCOAT = 0.15; CLEARCOAT_ROUGHNESS = 0.3; }
}

// wrap lighting on the snow (soft, blue-tinted terminator: powder scatters light), standard Burley/GGX-like response elsewhere
void light() {
	float nl = dot(NORMAL, LIGHT);
	float w = mix(0.0, wrap, snow_w);
	float d = clamp((nl + w) / (1.0 + w), 0.0, 1.0);
	vec3 tint = mix(scatter_tint, vec3(1.0), mix(1.0, smoothstep(0.0, 0.55, d), snow_w));
	DIFFUSE_LIGHT += LIGHT_COLOR * ATTENUATION * d * tint / PI;
	vec3 h = normalize(LIGHT + VIEW);
	float r = clamp(ROUGHNESS, 0.05, 1.0);
	float a2 = r * r * r * r;
	float nh = clamp(dot(NORMAL, h), 0.0, 1.0);
	float dn = nh * nh * (a2 - 1.0) + 1.0;
	float D = a2 / (PI * dn * dn);
	float spec = D * max(nl, 0.0) * 0.25 * mix(1.0, 0.4, snow_w);
	SPECULAR_LIGHT += LIGHT_COLOR * ATTENUATION * spec * SPECULAR_AMOUNT;
}
