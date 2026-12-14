// Camera occlusion for the rally scene: scenery between the TV camera and the subject (and anything right in front of the lens) dissolves in a
// screen-door dither, so a tree or lamp never fills the frame. rally_cam / rally_subject are global uniforms the view sets every frame; the
// light cameras of the shadow pass do not match rally_cam, so shadows stay intact.
global uniform vec3 rally_cam;
global uniform vec3 rally_subject;
uniform float occlude_on = 1.0;
// lower bound of the line-of-sight fade: 0 dissolves the core of the sight line completely; tunnel hills and portals use 0.28 (semi-transparent, never gone)
uniform float occlude_floor = 0.0;

float rally_visible(vec3 wpos, vec3 camw, vec2 frag) {
	if (occlude_on < 0.5 || distance(camw, rally_cam) > 0.6) return 1.0;
	vec3 d = rally_subject - rally_cam;
	float len = max(length(d), 0.001);
	vec3 dir = d / len;
	vec3 p = wpos - rally_cam;
	float t = dot(p, dir);
	float near_fade = smoothstep(2.5, 8.0, length(p));
	float line_fade = 1.0;
	if (t > 0.5 && t < len - 1.5) {
		float off = length(p - dir * t);
		line_fade = max(smoothstep(2.4, 5.0, off), occlude_floor);
	}
	return min(near_fade, line_fade);
}

float rally_dither(vec2 frag) {
	return fract(52.9829189 * fract(dot(frag, vec2(0.06711056, 0.00583715))));
}

// Ground (the terrain, road decks and verges): it never dissolves where it lies below the sight line (the road the kart drives on, the snow
// in front of the lens), only where it rises above the line from the lens to the subject (a crest, a drift, another road's deck or verge
// over the kart), and then only to semi-transparent (occlude_floor of 0.28 at most), never gone. Off (0) on every other material.
uniform float occlude_ground = 0.0;

float rally_visible_ground(vec3 wpos, vec3 camw) {
	if (occlude_ground < 0.5 || distance(camw, rally_cam) > 0.6) return 1.0;
	vec3 d = rally_subject - rally_cam;
	float len = max(length(d), 0.001);
	vec3 dir = d / len;
	vec3 p = wpos - rally_cam;
	float t = dot(p, dir);
	if (t < 0.5 || t > len - 0.8) return 1.0;
	vec3 on_line = dir * t;
	float above = smoothstep(0.1, 0.45, p.y - on_line.y);
	float off = length(p - on_line);
	return mix(1.0, max(smoothstep(2.0, 4.5, off), 0.28), above);
}
