// Party Elephant - cel shader for the chibi avatars (art module). Use on the single "chibi" surface of every
// res://assets/characters/<id>.glb, with chibi_outline.gdshader as next_pass. Same look as the Blender portraits:
// two flat tones from a fixed key direction (no scene lights needed), painted face never shaded.
//
// Expressions (AvatarActor sets these; with face_on = false the baked neutral face of the atlas is shown):
// the face area of the atlas (512x384 px) is rebuilt from layers - faceless base and eyes from the avatar's own
// sheet (face_tex, faces/<id>.webp), brows / mouth / overlay and the special eyes from the shared sheet
// (face_shared, faces/_shared.webp). Cell positions are pixels in those sheets (faces/faces.json).
shader_type spatial;
render_mode unshaded, cull_disabled;

uniform sampler2D atlas : source_color, filter_linear_mipmap, repeat_disable;
uniform vec3 key_dir = vec3(-0.42, 0.66, 0.62);      // toward the light, in VIEW-independent world space (Y up, +Z front)
uniform vec3 shade_tint : source_color = vec3(0.90, 0.80, 0.95);
uniform float shade_value = 0.80;
uniform float shade_sat = 1.18;
uniform float threshold = -0.10;
uniform float softness = 0.02;
uniform vec4 player_tint : source_color = vec4(1.0, 1.0, 1.0, 0.0);   // rgb + amount: hit flash / team tint
uniform float rim_amount = 0.0;                                         // 0..1 white rim (invulnerable blink, highlight)

uniform bool face_on = false;
uniform sampler2D face_tex : source_color, filter_linear_mipmap, repeat_disable;
uniform sampler2D face_shared : source_color, filter_linear_mipmap, repeat_disable;
uniform vec2 face_tex_size = vec2(1024.0, 1296.0);
uniform vec2 face_shared_size = vec2(2048.0, 2048.0);
uniform vec3 eyes_cell = vec3(512.0, 0.0, 0.0);      // 512x216 cell; z > 0.5: in face_shared, else in face_tex
uniform vec2 over_cell = vec2(-1.0, -1.0);           // glasses / eye-patch layer in face_tex (x < 0: none)
uniform vec3 brow_cell = vec3(0.0, 1368.0, 40.0);    // 512x80 cell in face_shared; z = destination top row (px)
uniform vec2 mouth_cell = vec2(0.0, 768.0);          // 256x128 cell in face_shared
uniform vec2 fx_cell = vec2(-1.0, -1.0);             // 512x384 overlay in face_shared (x < 0: none)

varying vec3 world_normal;

void vertex() {
	world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

vec4 cell_tex(sampler2D tex, vec2 tex_size, vec2 cell, vec2 q, vec2 cell_size, vec2 gx, vec2 gy) {
	vec2 uv = (cell + clamp(q, vec2(0.75), cell_size - vec2(0.75))) / tex_size;
	return textureGrad(tex, uv, gx / tex_size, gy / tex_size);
}

void fragment() {
	vec3 base = texture(atlas, UV).rgb;
	// the painted face lives in the top three quarters of the atlas (glTF v < 0.75)
	float is_face = step(UV.y, 0.748);
	if (face_on && is_face > 0.5) {
		vec2 p = UV * 512.0;
		vec2 gx = dFdx(p);
		vec2 gy = dFdy(p);
		base = textureGrad(face_tex, p / face_tex_size, gx / face_tex_size, gy / face_tex_size).rgb;
		vec2 q = vec2(p.x, p.y - 60.0);
		if (q.y >= 0.0 && q.y < 216.0) {
			vec4 c;
			if (eyes_cell.z > 0.5) {
				c = cell_tex(face_shared, face_shared_size, eyes_cell.xy, q, vec2(512.0, 216.0), gx, gy);
			} else {
				c = cell_tex(face_tex, face_tex_size, eyes_cell.xy, q, vec2(512.0, 216.0), gx, gy);
			}
			base = mix(base, c.rgb, c.a);
			if (over_cell.x >= 0.0) {
				c = cell_tex(face_tex, face_tex_size, over_cell, q, vec2(512.0, 216.0), gx, gy);
				base = mix(base, c.rgb, c.a);
			}
		}
		q = vec2(p.x, p.y - brow_cell.z);
		if (q.y >= 0.0 && q.y < 80.0) {
			vec4 c = cell_tex(face_shared, face_shared_size, brow_cell.xy, q, vec2(512.0, 80.0), gx, gy);
			base = mix(base, c.rgb, c.a);
		}
		q = p - vec2(128.0, 252.0);
		if (q.x >= 0.0 && q.x < 256.0 && q.y >= 0.0 && q.y < 128.0) {
			vec4 c = cell_tex(face_shared, face_shared_size, mouth_cell, q, vec2(256.0, 128.0), gx, gy);
			base = mix(base, c.rgb, c.a);
		}
		if (fx_cell.x >= 0.0) {
			vec4 c = cell_tex(face_shared, face_shared_size, fx_cell, p, vec2(512.0, 384.0), gx, gy);
			base = mix(base, c.rgb, c.a);
		}
	}
	vec3 n = normalize(world_normal);
	if (!FRONT_FACING) { n = -n; }
	float ndl = dot(n, normalize(key_dir));
	float lit = smoothstep(threshold - softness, threshold + softness, ndl);
	lit = max(lit, is_face);               // faces are always fully lit
	float grey = dot(base, vec3(0.299, 0.587, 0.114));
	vec3 shade = mix(vec3(grey), base, shade_sat) * shade_value * shade_tint;
	vec3 col = mix(shade, base, lit);
	float rim = pow(1.0 - clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0), 3.0) * rim_amount;
	col = mix(col, player_tint.rgb, player_tint.a);
	ALBEDO = col + vec3(rim);
}
