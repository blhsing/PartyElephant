// Jingle Pop terrain: one lit PBR shader for the whole landscape. Layers (all CC0 ambientCG textures, see assets/minigames/pop/textures/LICENSES.md):
// plowed dark asphalt (the base: every drivable floor), snow (packed + powder) banked at the glass and dusted at the edges, clear glossy ice patches,
// granite on steep faces (triplanar), painted wood decks, gingerbread biscuit.
// Vertex colour selects the layer: R = ice, G = painted wood deck, B = gingerbread biscuit/icing, A = snow cover (0 bare asphalt, 1 full snow).
// Asphalt: two scales of the photo texture against tiling, worn/patched tones, damp patches with a wet sheen, painted arena markings at ground level.
// Ice: see-through (the asphalt shows dark under it), mirror-glossy with a clear-coat, frosted white rims where it thins out at the patch edge.
// Snow keeps the powder look of Rally's rally_snow: micro relief, glitter, wrap lighting with a blue terminator.
shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

uniform sampler2D asph_a : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D asph_n : hint_normal, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D asph_r : hint_default_white, repeat_enable, filter_linear_mipmap_anisotropic;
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

uniform vec3 asph_tint : source_color = vec3(0.36, 0.37, 0.40);
uniform float asph_scale = 0.22;        // 1 / metres per texture tile
uniform vec3 snow_tint : source_color = vec3(0.93, 0.96, 1.0);
uniform vec3 ice_tint : source_color = vec3(0.56, 0.84, 0.92);
uniform vec3 rock_tint : source_color = vec3(0.78, 0.80, 0.84);
uniform vec3 wood_tint : source_color = vec3(0.80, 0.16, 0.14);
uniform vec3 bisc_tint : source_color = vec3(0.78, 0.46, 0.20);
uniform vec3 paint_white : source_color = vec3(0.86, 0.87, 0.85);
uniform vec3 paint_yellow : source_color = vec3(0.92, 0.70, 0.16);
uniform float arena_r = 34.0;           // radius of the glass (the yellow edge line runs just inside it)
uniform float snow_scale = 0.22;
uniform float rock_scale = 0.42;     // granite tiles every ~2.4 m (the scan's real size; 0.16 blew it up into smears)
uniform float normal_strength = 1.0;
uniform float glitter = 1.0;
uniform float rock_start = 0.30;
uniform float rock_end = 0.55;
uniform float ripple = 1.0;           // strength of the wind ripples / powder lumps on the snow (micro relief)
uniform float wrap = 0.55;            // wrap lighting on snow (0 = plain Lambert)
uniform float wet = 1.0;              // amount of damp, glossy patches on the asphalt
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

// a painted ring line of half width hw (m) at radius r; dashed when dash > 0 (dash length in m)
float ring_line(float rr, float ang, float r, float hw, float dash, float aa) {
	float l = 1.0 - smoothstep(hw - aa, hw + aa, abs(rr - r));
	if (dash > 0.0) {
		float s = fract(ang * r / (2.0 * dash));
		l *= smoothstep(0.0, 0.03, s) * (1.0 - smoothstep(0.5, 0.53, s));
	}
	return l;
}

void vertex() {
	wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	wn = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	vc = COLOR;
}

void fragment() {
	vec3 N = normalize(wn);
	float slope = 1.0 - clamp(N.y, 0.0, 1.0);
	float wRock = smoothstep(rock_start, rock_end, slope);
	float wIceV = clamp(vc.r, 0.0, 1.0);
	float wWood = clamp(vc.g, 0.0, 1.0);
	float wBisc = clamp(vc.b, 0.0, 1.0);
	float dist = length(wp - CAMERA_POSITION_WORLD);
	float macro = vnoise(wp.xz * 0.045) * 0.6 + vnoise(wp.xz * 0.19) * 0.4;
	// snow cover: the vertex amount, broken up by noise so the edge of a bank or a dusting is ragged, not a smooth gradient
	float sn = clamp(vc.a, 0.0, 1.0);
	float brk = vnoise(wp.xz * 0.9) * 0.6 + vnoise(wp.xz * 3.1 + 7.0) * 0.4;
	float wSnow = clamp(smoothstep(0.08, 0.9, sn + (brk - 0.5) * 0.55 * min(sn * 4.0, 1.0) * (1.0 - sn)), 0.0, 1.0);
	// ice: a crisp lobed outline from the soft vertex weight (the patch shape itself is irregular, PopIceShapes), ragged by noise
	// (round zones ramp over 1.6 m, so these move the edge by up to ~0.4 m: small bays and points along the lobes)
	float iceV = wIceV + (vnoise(wp.xz * 0.85) - 0.5) * 0.34 + (vnoise(wp.xz * 2.4 + 1.3) - 0.5) * 0.18 + (vnoise(wp.xz * 6.3 + 4.1) - 0.5) * 0.08;
	float wIce = smoothstep(0.4, 0.6, iceV);
	// frost: feathered, not a ring -- the band is wide in some places and missing in others, breaks into fern-like fingers
	// toward the clear middle, and a few frosted flecks drift inside the patch
	float feather = vnoise(wp.xz * vec2(7.0, 2.6) + 5.0) * 0.5 + vnoise(wp.xz * vec2(2.4, 9.0) + 9.0) * 0.3 + vnoise(wp.xz * 17.0) * 0.2;
	float band = mix(0.52, 0.86, vnoise(wp.xz * 0.5 + 11.0));
	float rimT = iceV + (vnoise(wp.xz * 2.6 + 3.0) - 0.5) * 0.12;     // follows the ragged edge
	float edge = 1.0 - smoothstep(band - 0.16, band, rimT);
	float frost = clamp(edge * 1.4 - (1.0 - feather) * 0.75 * (1.0 - edge * edge), 0.0, 1.0);
	frost = max(frost, smoothstep(0.70, 0.86, vnoise(wp.xz * 0.6 + 31.0)) * smoothstep(0.45, 0.8, feather) * 0.55);
	frost *= wIce;
	wSnow *= 1.0 - max(max(wIce, wWood), wBisc);
	wRock *= (1.0 - max(wWood, wBisc)) * (1.0 - wIce * 0.8);

	// ---- asphalt: the base of every floor
	vec2 au = wp.xz * asph_scale;
	vec3 aT = mix(texture(asph_a, au).rgb, texture(asph_a, au * 0.27 + vec2(0.31, 0.67)).rgb, 0.4);
	float aLum = dot(aT, vec3(0.333));
	// worn and patched tones: lighter worn lanes, darker fresh-tar patches
	float tone = 0.82 + 0.3 * macro + 0.12 * (vnoise(wp.xz * 0.6) - 0.5);
	float patchT = smoothstep(0.72, 0.78, vnoise(wp.xz * 0.07 + 31.0));
	vec3 asph = aT * asph_tint * tone * mix(1.0, 0.62, patchT);
	float aRough = clamp(texture(asph_r, au).r * 0.95, 0.55, 0.95);
	vec3 aN = tn(asph_n, au);
	// damp patches: darker, glossy (wet sheen); the pores stay rough
	float damp = smoothstep(0.52, 0.72, vnoise(wp.xz * 0.055 + 3.0) * 0.7 + vnoise(wp.xz * 0.21) * 0.3) * wet;
	asph *= mix(1.0, 0.62, damp);
	aRough = mix(aRough, mix(0.1, 0.38, smoothstep(0.35, 0.7, aLum)), damp);

	vec3 albedo = asph;
	float rough = aRough;
	vec3 nrm = vec3(aN.xy * mix(1.0, 0.35, damp), 1.0);   // tangent frame of the top projection (x = world x, y = world z)
	float metal = 0.0;
	float spec = mix(0.5, 0.62, damp);
	float sparkle = 0.0;
	float cc = 0.0;

	// ---- painted arena markings (ground level only): a ring round the carousel, a dashed lane, a yellow edge line inside the glass
	float flatGround = (1.0 - smoothstep(0.12, 0.3, abs(wp.y))) * smoothstep(0.97, 0.995, N.y) * (1.0 - max(wWood, wBisc));
	if (flatGround > 0.01) {
		float rr = length(wp.xz);
		float ang = atan(wp.x, -wp.z);
		float aa = max(0.02, fwidth(rr) * 0.75);
		float wl = ring_line(rr, ang, 11.6, 0.14, 0.0, aa) + ring_line(rr, ang, 30.0, 0.12, 1.6, aa);
		if (arena_r > 40.0) wl += ring_line(rr, ang, 46.0, 0.12, 1.6, aa);
		float yl = ring_line(rr, ang, arena_r - 2.4, 0.12, 0.0, aa) + ring_line(rr, ang, arena_r - 2.75, 0.12, 0.0, aa);
		float wear = smoothstep(0.18, 0.5, vnoise(wp.xz * 1.3) * 0.7 + aLum * 0.6);   // the paint is chipped where the grain shows through
		float pm = clamp(wl + yl, 0.0, 1.0) * flatGround * wear * (1.0 - wIce) * (1.0 - wSnow);
		vec3 pc = mix(paint_white, paint_yellow, clamp(yl, 0.0, 1.0)) * (0.85 + 0.25 * aLum);
		albedo = mix(albedo, pc * mix(1.0, 0.8, damp), pm);
		rough = mix(rough, 0.5, pm);
		nrm = mix(nrm, vec3(aN.xy * 0.3, 1.0), pm);
	}

	// ---- snow: banks at the glass and a dusting at the edges (packed + powder)
	vec3 snowN = vec3(0.0, 0.0, 1.0);
	if (wSnow > 0.01) {
		vec2 uv = wp.xz * snow_scale;
		vec3 sA = mix(texture(snow_a, uv).rgb, texture(snow_a, uv * 0.23 + 0.37).rgb, 0.45);
		vec3 pA = texture(pow_a, uv * 0.8).rgb;
		float wPow = clamp(sn * 0.8 + macro * 0.35, 0.0, 1.0);
		vec3 snowCol = mix(sA, pA, wPow) * snow_tint;
		snowCol = mix(snowCol, snowCol * vec3(0.84, 0.90, 1.04), smoothstep(0.35, 0.8, macro) * 0.6);
		// a thin dusting lies in the pores of the asphalt first: grey-white, the grain still shows
		float thin = 1.0 - smoothstep(0.35, 0.85, sn);
		snowCol = mix(snowCol, mix(asph * 1.4, snowCol, 0.45 + 0.55 * (1.0 - aLum)), thin * 0.6);
		float snowRough = mix(texture(snow_r, uv).r, 0.88, wPow);
		snowN = mix(tn(snow_n, uv), tn(pow_n, uv * 0.8), wPow);
		albedo = mix(albedo, snowCol, wSnow);
		rough = mix(rough, clamp(snowRough, 0.55, 1.0), wSnow);
		nrm = mix(nrm, vec3(snowN.xy, 1.0), wSnow);
		spec = mix(spec, 0.45, wSnow);
	}
	// ---- ice patches: clear, glossy; the dark asphalt shows through, frosted rim, fine scratches from the photo normal map
	if (wIce > 0.01) {
		vec2 iu = wp.xz * 0.12;
		vec3 it = mix(texture(ice_a, iu).rgb, texture(ice_a, iu * 0.31 + 0.2).rgb, 0.5);
		float itL = dot(it, vec3(0.333));
		vec3 under = asph * 0.55;                                   // what lies under the clear ice
		vec3 ia = mix(under, ice_tint * (0.32 + 0.55 * itL), 0.78);  // a cool blue-green body with milky streaks
		ia = mix(ia, vec3(0.86, 0.92, 0.98), frost * 0.8);          // frosted rim
		albedo = mix(albedo, ia, wIce);
		rough = mix(rough, mix(0.03 + 0.05 * vnoise(wp.xz * 0.8), 0.55, frost), wIce);
		nrm = mix(nrm, vec3(tn(ice_n, iu).xy * 0.08, 1.0), wIce);
		spec = mix(spec, 0.75, wIce);
		cc = wIce * (1.0 - frost);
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

	// ---- powder micro relief on the snow only: wind ripples and soft lumps (fades with distance: no shimmer)
	{
		float near = 1.0 - smoothstep(35.0, 110.0, dist);
		if (wSnow * near * ripple > 0.01) {
			vec2 q = wp.xz;
			float e = 0.06;
			float h0 = powder_h(q);
			float hx = powder_h(q + vec2(e, 0.0));
			float hz = powder_h(q + vec2(0.0, e));
			vec2 g = vec2(hx - h0, hz - h0) / e;
			float amp = 0.085 * ripple * wSnow * near * (0.6 + 0.6 * sn);
			Nw = normalize(Nw - vec3(g.x, 0.0, g.y) * amp);
			albedo *= mix(1.0, 0.96 + 0.07 * smoothstep(0.6, 1.6, h0), wSnow * near);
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
		vec3 lodgeCol = texture(pow_a, wp.xz * snow_scale * 0.8).rgb * snow_tint;
		vec3 rockCol = mix(ra * rock_tint * 1.1, lodgeCol, lodge * 0.85);
		albedo = mix(albedo, rockCol, wRock);
		rough = mix(rough, clamp(rr, 0.5, 1.0), wRock);
		Nw = normalize(mix(Nw, rn, wRock));
		spec = mix(spec, 0.35, wRock);
		cc *= 1.0 - wRock;
	}

	// ---- glitter on snow: sparse crystal facets that flash when the view lines up with them, plus a slow twinkle
	float snowAmt = wSnow * (1.0 - wRock);
	if (snowAmt > 0.05 && glitter > 0.0) {
		vec3 cell = floor(wp * 11.0);
		float h = fract(sin(dot(cell, vec3(12.9898, 78.233, 37.719))) * 43758.5453);
		vec3 vw = normalize(CAMERA_POSITION_WORLD - wp);
		float facing = 0.5 + 0.5 * sin(dot(vw.xz, vec2(7.0, 5.0)) * 11.0 + h * 60.0);
		float fadeD = 1.0 - smoothstep(50.0, 130.0, dist);
		sparkle = step(0.975, h) * pow(facing, 3.0) * (0.6 + 0.4 * abs(sin(TIME * 0.7 + h * 40.0))) * glitter * snowAmt * fadeD * 1.6;
	}
	snow_w = snowAmt;

	ALBEDO = albedo;
	ROUGHNESS = rough;
	METALLIC = metal;
	SPECULAR = spec;
	NORMAL = normalize((VIEW_MATRIX * vec4(Nw, 0.0)).xyz);
	EMISSION = vec3(0.9, 0.95, 1.0) * sparkle * 0.6;
	RIM = 0.35 * snowAmt;
	RIM_TINT = 0.6;
	AO = mix(1.0, 0.82 + 0.18 * smoothstep(0.0, 0.35, N.y), wRock);
	CLEARCOAT = cc;
	CLEARCOAT_ROUGHNESS = 0.03;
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
