// Shared by rally_world and rally_snow: triplanar PBR from three Texture2DArray (albedo / normal GL / ORM) baked from CC0 ambientCG sets
// (see game/assets/minigames/rally/textures/LICENSES.md). Layers: 0 snow, 1 packed snow, 2 ice, 3 planks, 4 cobbles, 5 steel plate,
// 6 gingerbread (cork), 7 asphalt.
uniform sampler2DArray surf_albedo : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2DArray surf_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2DArray surf_orm : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform float surf_strength = 1.0;
uniform float surf_fade_near = 45.0;
uniform float surf_fade_far = 140.0;

float surf_scale(int l) {
	if (l == 0) return 0.22;   // snow, 4.5 m tiles
	if (l == 1) return 0.30;
	if (l == 2) return 0.22;
	if (l == 3) return 0.40;
	if (l == 4) return 0.33;
	if (l == 5) return 0.50;
	if (l == 6) return 0.40;
	return 0.30;
}

struct Surf { vec3 albedo; vec3 nrm; float rough; float metal; float ao; };

// layer: texture layer; wpos/wnrm world space; returns detail relative to the layer's mean colour so vertex colours keep their hue
Surf surf_sample(int layer, vec3 wpos, vec3 wnrm, float fade) {
	float sc = surf_scale(layer);
	vec3 w = pow(abs(wnrm), vec3(4.0));
	w /= (w.x + w.y + w.z + 1e-4);
	float L = float(layer);
	vec3 ax = vec3(wpos.zy * sc, L), ay = vec3(wpos.xz * sc, L), az = vec3(wpos.xy * sc, L);
	vec3 c = texture(surf_albedo, ax).rgb * w.x + texture(surf_albedo, ay).rgb * w.y + texture(surf_albedo, az).rgb * w.z;
	vec3 avg = textureLod(surf_albedo, vec3(0.5, 0.5, L), 10.0).rgb;
	vec3 orm = texture(surf_orm, ax).rgb * w.x + texture(surf_orm, ay).rgb * w.y + texture(surf_orm, az).rgb * w.z;
	vec2 nx = texture(surf_normal, ax).rg * 2.0 - 1.0;
	vec2 ny = texture(surf_normal, ay).rg * 2.0 - 1.0;
	vec2 nz = texture(surf_normal, az).rg * 2.0 - 1.0;
	vec3 pert = vec3(0.0, nx.y, nx.x) * w.x + vec3(ny.x, 0.0, ny.y) * w.y + vec3(nz.x, nz.y, 0.0) * w.z;
	Surf s;
	s.albedo = mix(vec3(1.0), pow(clamp(c / max(avg, vec3(0.03)), vec3(0.25), vec3(2.2)), vec3(1.7)), fade);
	s.nrm = normalize(wnrm + pert * fade * 1.7);
	s.rough = orm.g;
	s.metal = orm.b * fade;
	s.ao = mix(1.0, orm.r, fade * 0.8);
	return s;
}

float surf_fade(vec3 wpos, vec3 cam) {
	float d = length(wpos - cam);
	return surf_strength * (1.0 - smoothstep(surf_fade_near, surf_fade_far, d));
}
