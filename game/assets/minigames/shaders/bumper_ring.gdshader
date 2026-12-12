// Bumper Bash - the slot-colour ring on the ice under each ball (art review item 3): a 6 px band of the slot colour
// with a 3 px plum keyline on each side, constant in screen pixels (1080p design px) whatever the zoom or ring size.
// Vertex / instance colour = slot colour (linear), UV 0..1 over a ground quad.
shader_type spatial;
render_mode unshaded, depth_draw_never, cull_disabled, blend_mix;

uniform float outer = 0.92;           // outer edge of the band as a fraction of the quad half-size
uniform float band_px = 6.0;          // slot-colour band, design px
uniform float line_px = 3.0;          // plum keyline each side, design px
uniform vec4 ink : source_color = vec4(0.227, 0.137, 0.282, 1.0);

void fragment() {
	float d = length(UV - vec2(0.5)) * 2.0;
	float px = max(length(vec2(dFdx(d), dFdy(d))), 0.0005);   // d per screen pixel (isotropic: fwidth() made the band squarish)
	float s = VIEWPORT_SIZE.y / 1080.0;                      // screen pixels per design pixel
	float line = line_px * s * px, band = band_px * s * px;
	float edge = 0.75 * px;
	float o_ink = outer;                                      // outer edge of the keyline
	float o_band = outer - line;
	float i_band = o_band - band;
	float i_ink = i_band - line;
	float a_out = 1.0 - smoothstep(o_ink - edge, o_ink, d);
	float a_in = smoothstep(i_ink, i_ink + edge, d);
	float in_band = smoothstep(i_band - edge, i_band, d) * (1.0 - smoothstep(o_band - edge, o_band, d));
	vec3 col = mix(ink.rgb, COLOR.rgb, in_band);
	ALBEDO = col;
	ALPHA = a_out * a_in * COLOR.a;
}
