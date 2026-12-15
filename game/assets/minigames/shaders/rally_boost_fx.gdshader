// Jingle Rally boost effects (RallyBoostFx): CPU-simulated sprites in one multimesh, drawn from the Blender-rendered sheet
// assets-src/fx/fx_boost.py -> boost_fx.png (8 x 8 cells of 256 px): rows 0-1 FLAME (16 life frames, nozzle at the cell bottom, flow up),
// row 2 BURST (8 life frames), row 3 STREAK (cells 0-3) and CHEVRON (cells 4-7) variants, row 4 SPRAY (8 life frames, real colour).
// row 5 STEAM (8 life frames, real colour). The glowing cells hold a temperature in R (sampled as data) that runs through the source's colour
// ramp (pal_core / pal_mid / pal_edge, linear) and is drawn premultiplied, partly additive (astra: keeps the flame's saturated shoulder over snow);
// SPRAY and STEAM are white densities, tinted and drawn as plain transparency.
// Instance transform: origin = anchor; basis column 0 length = width, column 1 = flow axis x length (RallyBoostFx.Step).
// INSTANCE_CUSTOM: x kind (0 flame, 1 burst, 2 streak, 3 chevron, 4 spray, 5 steam), y life 0..1 (flames: frame / 15), z alpha, w palette index.
shader_type spatial;
render_mode unshaded, depth_draw_never, cull_disabled, blend_premul_alpha, skip_vertex_transform, fog_disabled;

uniform sampler2D sheet : filter_linear_mipmap, repeat_disable;
uniform vec3 pal_core[12];
uniform vec3 pal_mid[12];
uniform vec3 pal_edge[12];
uniform float glow = 1.6;

varying float kind;
varying float life;
varying float alpha;
varying float pal;
varying float variant;
varying vec2 uv_cell;

void vertex() {
	vec3 center = MODEL_MATRIX[3].xyz;
	float w = length(MODEL_MATRIX[0].xyz);
	vec3 ax = MODEL_MATRIX[1].xyz;
	float L = max(length(ax), 1e-4);
	kind = INSTANCE_CUSTOM.x; life = INSTANCE_CUSTOM.y; alpha = INSTANCE_CUSTOM.z; pal = INSTANCE_CUSTOM.w;
	variant = fract(sin(float(INSTANCE_ID) * 12.9898 + 1.7) * 43758.5453);
	vec2 p = VERTEX.xy;                       // quad -0.5 .. 0.5
	uv_cell = vec2(p.x + 0.5, 0.5 - p.y);
	vec3 world;
	bool aligned = kind < 0.5 || (kind > 1.5 && kind < 2.5) || kind > 3.5;     // flame, streak, spray, steam
	if (aligned) {
		// a ribbon along its flow axis, turned about it to face the camera; the nozzle (cell bottom) at the anchor
		vec3 a = ax / L;
		vec3 toc = normalize(CAMERA_POSITION_WORLD - center);
		if (kind < 2.5) {
			// a flame or streak pointing (nearly) at the camera, as from a chase camera behind the kart, would shrink to a dot: lean it into
			// the picture plane (its own on-screen direction, else screen-down) and shorten it a little, so the plume still streams behind
			float al = dot(a, toc);
			vec3 ap = a - toc * al;
			vec3 scr = length(ap) > 0.05 ? normalize(ap) : -INV_VIEW_MATRIX[1].xyz;
			float bend = smoothstep(0.45, 0.95, abs(al));
			a = normalize(mix(a, scr, bend));
			L *= 1.0 - 0.35 * bend;
		}
		vec3 side = cross(a, toc);
		side = length(side) < 1e-3 ? INV_VIEW_MATRIX[0].xyz : normalize(side);
		world = center + side * p.x * w + a * (p.y + 0.5) * L;
	} else {
		// camera-facing, rotated by the axis' screen angle
		world = center + (INV_VIEW_MATRIX[0].xyz * p.x + INV_VIEW_MATRIX[1].xyz * p.y) * w;
	}
	VERTEX = (VIEW_MATRIX * vec4(world, 1.0)).xyz;
	// pull toward the camera a little, so a flame at the tailpipe is not cut by the kart's own body
	float d = -VERTEX.z;
	if (d > 0.01) VERTEX *= max(d - min(w, 0.8), min(d, 0.6)) / d;
	NORMAL = vec3(0.0, 0.0, 1.0);
}

vec4 cell_at(int c, vec2 uv) {
	vec2 cc = vec2(float(c % 8), float(c / 8));
	return texture(sheet, (cc + clamp(uv, vec2(0.006), vec2(0.994))) / 8.0);
}

vec4 frames(int first, int n, vec2 uv) {
	float f = clamp(life, 0.0, 1.0) * float(n - 1);
	int f0 = int(floor(f));
	int f1 = min(f0 + 1, n - 1);
	return mix(cell_at(first + f0, uv), cell_at(first + f1, uv), fract(f));
}

void fragment() {
	int k = int(kind + 0.5);
	vec4 tx;
	if (k == 0) tx = frames(0, 16, uv_cell);
	else if (k == 1) tx = frames(16, 8, uv_cell);
	else if (k == 2) tx = cell_at(24 + min(int(variant * 4.0), 3), uv_cell);
	else if (k == 3) tx = cell_at(28 + min(int(variant * 4.0), 3), uv_cell);
	else if (k == 4) tx = frames(32, 8, uv_cell);
	else tx = frames(40, 8, uv_cell);
	int pi = clamp(int(pal + 0.5), 0, 11);
	float a = clamp(tx.a * alpha * COLOR.a, 0.0, 1.0);
	if (k >= 4) {
		// white powder / vapour: ordinary transparency (premultiplied)
		ALBEDO = tx.rgb * COLOR.rgb * a;
		ALPHA = a;
	} else {
		float t = tx.r;
		vec3 ramp = t < 0.5 ? mix(pal_edge[pi], pal_mid[pi], t * 2.0) : mix(pal_mid[pi], pal_core[pi], (t - 0.5) * 2.0);
		ALBEDO = ramp * glow * a;
		ALPHA = a * 0.72;
	}
}
