// Jingle Pop: the centre tree turns see-through where it stands between the broadcast camera and the karts it films. PopView sets the globals every
// frame: pop_see_cam is the camera, pop_see_a / pop_see_b the two karts of the action (a point at balloon height), pop_see_amt their fade (0..1, eased,
// so the window opens and closes smoothly). The window is a cone from the camera to a disc of POP_SEE_R metres round each kart: on screen a soft
// circle the size of the kart and its balloons. Inside it the tree keeps POP_SEE_FLOOR of its pixels (a screen-door dither in the opaque pass: depth
// stays exact, no sorting). Shadow and inset cameras are elsewhere, so the tree's shadow and the picture-in-picture are untouched.
global uniform vec3 pop_see_cam;
global uniform vec3 pop_see_a;
global uniform vec3 pop_see_b;
global uniform vec2 pop_see_amt;

const float POP_SEE_R = 3.4;
const float POP_SEE_FLOOR = 0.3;

float pop_see_cone(vec3 p, vec3 s) {
	vec3 d = s - pop_see_cam;
	float len = max(length(d), 0.001);
	vec3 dir = d / len;
	vec3 q = p - pop_see_cam;
	float t = dot(q, dir);
	if (t < 0.5 || t > len - 1.2) return 1.0;      // only in front of the kart
	float r = POP_SEE_R * max(t / len, 0.35);       // a cone, never thinner than a third of the window (a branch right at the lens)
	float off = length(q - dir * t);
	return smoothstep(r * 0.55, r, off);
}

float pop_see_visible(vec3 wpos, vec3 camw) {
	if (distance(camw, pop_see_cam) > 0.6) return 1.0;
	// branches right in front of the lens (a camera beside or under the skirt) are a ghost too
	float near_v = smoothstep(2.2, 5.0, distance(wpos, pop_see_cam));
	if (pop_see_amt.x + pop_see_amt.y < 0.002) return max(near_v, POP_SEE_FLOOR);
	float va = mix(1.0, pop_see_cone(wpos, pop_see_a), pop_see_amt.x);
	float vb = mix(1.0, pop_see_cone(wpos, pop_see_b), pop_see_amt.y);
	return max(min(min(va, vb), near_v), POP_SEE_FLOOR);
}

float pop_see_dither(vec2 frag) {
	return fract(52.9829189 * fract(dot(frag, vec2(0.06711056, 0.00583715))));
}
