// Bumper Bash: the crown of a splash. An open cylinder (CylinderMesh, no caps, y -0.5..0.5) scaled to the crown's
// radius and height: a thin translucent sheet of water that rises from a ring at the impact, flares outward as it
// climbs, and whose rim breaks up into fingers (the drops they shed are particles) before it falls back.
// Per instance: t = life 0..1, seed = finger pattern.
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, fog_disabled;

instance uniform float t = 0.0;
instance uniform float seed = 0.0;
uniform vec3 water : source_color = vec3(0.56, 0.82, 0.96);
uniform vec3 foam : source_color = vec3(0.97, 0.99, 1.0);

varying float h;
varying float ang;

void vertex() {
	h = VERTEX.y + 0.5;
	ang = atan(VERTEX.z, VERTEX.x);
	// the sheet leans outward more the higher it gets, and more as the crown opens
	float flare = 0.15 + 0.45 * t;
	VERTEX.xz *= 1.0 + flare * pow(h, 1.6);
}

void fragment() {
	// rim fingers: narrow spikes (a few taller than others) standing above a rim that sinks between them as it breaks up
	float n = pow(0.5 + 0.5 * sin(ang * 13.0 + seed), 6.0) * (0.7 + 0.3 * sin(ang * 5.0 - seed * 1.7));
	float edge = 1.0 - (0.12 + 0.38 * t) * (1.0 - n);
	if (h > edge) discard;
	float rim = 1.0 - abs(dot(normalize(NORMAL), normalize(VIEW)));
	// thin sheet: clear low down, whiter and thicker toward the breaking rim
	ALBEDO = mix(water, foam, smoothstep(0.35, 1.0, h / edge));
	float fade = 1.0 - smoothstep(0.6, 1.0, t);
	ALPHA = clamp((0.12 + 0.6 * h * h) * (0.45 + 0.55 * rim) * smoothstep(0.0, 0.12, h) * fade, 0.0, 0.85);
}
