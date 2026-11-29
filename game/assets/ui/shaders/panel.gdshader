// Party Elephant UI kit: resolution-independent "gift-box" panel / candy button (SDF rounded box with ink border,
// white inner ring, wrapping-paper pattern, soft plum shadow, optional candy underside and gloss band).
// Drawn by PartyElephant.Game.Ui.PanelBox on a rect that is `margin` px larger than the control on every side.
shader_type canvas_item;

uniform vec2 size = vec2(100.0);
uniform float margin = 28.0;
uniform float radius = 32.0;
uniform vec4 fill_top : source_color = vec4(1.0);
uniform vec4 fill_bottom : source_color = vec4(1.0);
uniform vec4 border_color : source_color = vec4(0.227, 0.137, 0.282, 1.0);
uniform float border = 6.0;
uniform vec4 ring_color : source_color = vec4(1.0, 1.0, 1.0, 0.8);
uniform float ring = 3.0;
uniform int pattern = 0;            // 0 none, 1 dots, 2 stripes, 3 diamonds, 4 sparkles, 5 snow
uniform vec4 pattern_color : source_color = vec4(1.0, 1.0, 1.0, 0.08);
uniform float pattern_scale = 48.0;
uniform vec2 pattern_scroll = vec2(0.0);
uniform vec4 shadow_color : source_color = vec4(0.227, 0.137, 0.282, 0.35);
uniform vec2 shadow_offset = vec2(0.0, 8.0);
uniform float shadow_blur = 14.0;
uniform float underside = 0.0;      // px of darker slab below the face (candy buttons)
uniform vec4 underside_color : source_color = vec4(0.72, 0.12, 0.23, 1.0);
uniform float press = 0.0;          // px the face is pushed down (<= underside)
uniform float gloss = 0.0;          // alpha of the top highlight band
uniform float sticker = 0.0;        // px of white die-cut edge outside the ink border
uniform float dim = 0.0;            // 0..1 desaturate + darken (disabled)

float sd_box(vec2 p, vec2 b, float r) {
	r = min(r, min(b.x, b.y));
	vec2 q = abs(p) - b + r;
	return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r;
}
float cov(float d, float aa) { return clamp(0.5 - d / aa, 0.0, 1.0); }
float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }

float pat(vec2 q, float aa) {
	float c = pattern_scale;
	if (pattern == 1) {
		vec2 g = q / c; g.x += 0.5 * mod(floor(g.y), 2.0);
		return cov(length(fract(g) - 0.5) - 0.2, aa / c);
	} else if (pattern == 2) {
		float v = fract((q.x + q.y) / c);
		return cov(abs(v - 0.5) - 0.22, aa / c);
	} else if (pattern == 3) {
		float u = (q.x + q.y * 0.62) / c;
		float v = (q.x - q.y * 0.62) / c;
		return mod(floor(u) + floor(v), 2.0);
	} else if (pattern == 4) {
		vec2 g = q / c; g.x += 0.5 * mod(floor(g.y), 2.0);
		vec2 f = fract(g) - 0.5;
		float s = abs(f.x * f.y) * 60.0 + dot(f, f) * 9.0;
		return clamp((0.55 - s) / 0.12, 0.0, 1.0);
	} else if (pattern == 5) {
		vec2 g = q / c; vec2 id = floor(g);
		vec2 f = fract(g) - 0.5 - (vec2(hash(id), hash(id + 7.3)) - 0.5) * 0.5;
		return cov(length(f) - 0.06 - 0.12 * hash(id + 3.1), aa / c);
	}
	return 0.0;
}

void fragment() {
	vec2 full = size + 2.0 * margin;
	vec2 p = UV * full - margin;
	vec2 h = size * 0.5;
	vec2 c = p - h;
	float aa = max(fwidth(p.x), 0.0001) * 1.2;

	// shadow
	float ds = sd_box(c - shadow_offset - vec2(0.0, underside), h + sticker, radius + sticker);
	float sh = shadow_color.a * (1.0 - smoothstep(-shadow_blur, shadow_blur, ds));
	vec4 col = vec4(shadow_color.rgb, sh);

	// sticker edge
	if (sticker > 0.0) {
		float dd = min(sd_box(c, h, radius), sd_box(c - vec2(0.0, underside), h, radius)) - sticker;
		float a = cov(dd, aa);
		col = vec4(mix(col.rgb, vec3(1.0), a), max(col.a, a));
	}
	// underside slab
	if (underside > 0.0) {
		float du = sd_box(c - vec2(0.0, underside), h, radius);
		float a = cov(du, aa);
		vec3 uc = mix(border_color.rgb, underside_color.rgb, cov(du + border, aa));
		col = vec4(mix(col.rgb, uc, a), max(col.a, a));
	}
	// face
	vec2 cf = c - vec2(0.0, press);
	float d = sd_box(cf, h, radius);
	float t = clamp((cf.y + h.y) / size.y, 0.0, 1.0);
	vec4 fill = mix(fill_top, fill_bottom, t);
	if (pattern != 0) fill.rgb = mix(fill.rgb, pattern_color.rgb, pattern_color.a * pat(p + pattern_scroll, aa));
	if (gloss > 0.0) {
		float inset = border + 4.0;
		vec2 gh = vec2(h.x - inset, (h.y - inset) * 0.46);
		float dg = sd_box(cf - vec2(0.0, -h.y + inset + gh.y), gh, max(radius - inset, 2.0));
		fill.rgb = mix(fill.rgb, vec3(1.0), gloss * cov(dg, aa));
	}
	if (ring > 0.0) {
		float dr = abs(d + border + ring * 0.5 + 3.0) - ring * 0.5;
		fill.rgb = mix(fill.rgb, ring_color.rgb, ring_color.a * cov(dr, aa));
	}
	if (border > 0.0) {
		float b = 1.0 - cov(d + border, aa);
		fill = mix(fill, vec4(border_color.rgb, 1.0), b * border_color.a);
	}
	float fa = cov(d, aa) * fill.a;
	col = vec4(mix(col.rgb, fill.rgb, fa), col.a + fa * (1.0 - col.a));
	if (dim > 0.0) {
		float g = dot(col.rgb, vec3(0.3, 0.5, 0.2));
		col.rgb = mix(col.rgb, vec3(g) * 0.8 + vec3(0.08, 0.06, 0.12), dim);
	}
	COLOR = vec4(col.rgb, col.a * COLOR.a);
}
