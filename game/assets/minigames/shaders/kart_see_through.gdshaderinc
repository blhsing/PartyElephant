// Kart see-through for spray, smoke and puff particles: a sprite that sits in the line of sight from the camera to one of the
// karts the view lists (see_karts: xyz = kart centre, w = radius; set every frame by KartSeeThrough.cs) thins out to see_min,
// so a rooster tail, an exhaust plume or a smoke cloud never hides a kart. Works per camera (split screen included).
uniform vec4 see_karts[16];
uniform int see_n = 0;
uniform float see_min = 0.06;      // low: a dozen overlapping sprites in front of a kart must still leave it clearly visible

// 1 = untouched. c: the sprite centre (world), s: its radius, cam: the camera position (world).
float kart_see_through(vec3 c, float s, vec3 cam) {
	float f = 1.0;
	for (int i = 0; i < see_n; i++) {
		vec3 k = see_karts[i].xyz;
		float kr = see_karts[i].w;
		vec3 v = k - cam;
		float L = length(v);
		if (L < 0.5) continue;
		vec3 dir = v / L;
		vec3 pc = c - cam;
		float t = dot(pc, dir);
		if (t <= 0.0 || t > L + kr * 0.3) continue;      // behind the camera, or behind the kart
		float perp = length(pc - dir * t);
		float cone = kr * t / L + s;                      // the kart's silhouette cone, widened by the sprite's own size
		f = min(f, mix(see_min, 1.0, smoothstep(cone * 0.65, cone * 1.2, perp)));
	}
	return f;
}
