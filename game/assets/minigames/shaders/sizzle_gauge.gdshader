// Sizzle Cube - ring gauge on the stove top around the pan: six segments, one per cube face. `done` segments are
// gold, the next one fills with the cooking progress of the face on the pan, and glows when it is time to flip.
shader_type spatial;
render_mode unshaded, depth_draw_never, blend_mix;

instance uniform float done = 0.0;        // 0..6
instance uniform float progress = 0.0;    // 0..1 of the face on the pan (0 when that face is already counted)
instance uniform float cue = 0.0;         // 1 = flip now
instance uniform float heat = 0.0;        // 0..1 burner glow

void fragment() {
	vec2 q = (UV - vec2(0.5)) * 2.0;
	float r = length(q);
	float an = atan(q.x, -q.y);                         // 0 at the camera side, clockwise
	float t = fract(an / 6.2831853 + 0.5);
	float s = t * 6.0;
	float id = floor(s);
	float f = fract(s);
	float inner = 0.74, outer = 0.97;
	float band = smoothstep(inner - 0.01, inner + 0.01, r) * (1.0 - smoothstep(outer - 0.01, outer + 0.01, r));
	float gap = smoothstep(0.0, 0.05, f) * (1.0 - smoothstep(0.95, 1.0, f));
	vec3 empty = vec3(0.30, 0.22, 0.38);
	vec3 gold = vec3(1.0, 0.79, 0.24);
	vec3 hot = mix(vec3(1.0, 0.54, 0.12), vec3(0.95, 0.21, 0.29), 0.5 + 0.5 * sin(TIME * 14.0));
	vec3 col = empty;
	float filled = step(id + 0.5, done);
	col = mix(col, gold, filled);
	float cur = step(abs(id - done), 0.25) * (1.0 - filled);
	col = mix(col, mix(vec3(1.0, 0.54, 0.12), hot, cue), cur * step(f, max(progress, cue)));
	// ink edges
	float ink = 1.0 - smoothstep(0.0, 0.025, min(abs(r - inner), abs(r - outer)));
	col = mix(col, vec3(0.227, 0.137, 0.282), max(ink, 1.0 - gap));
	// burner glow inside the ring
	float glow = (1.0 - smoothstep(0.35, 0.74, r)) * heat;
	vec3 g = mix(vec3(1.0, 0.45, 0.10), vec3(1.0, 0.85, 0.35), 0.5 + 0.5 * sin(TIME * 9.0 + r * 20.0));
	float a = max(band, glow * 0.85);
	ALBEDO = mix(g, col, band);
	ALPHA = a;
}
