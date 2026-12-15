// Jingle Pop: an additive rendered ground glow (assets/minigames/pop/fx/pop_box_glow.png under each item box), drawn on a MultiMesh whose instance
// colour scales it (alpha 0 hides it). Per mesh: spin (radians). PopFxArt.Decal(additive: true).
// The rendered sheet's halo reaches its corners, so a soft round mask fades it out well inside the quad: never a square on the floor.
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled;
uniform sampler2D tex : source_color, filter_linear_mipmap, repeat_disable;
instance uniform float spin = 0.0;
varying vec4 tint;
void vertex() { tint = COLOR; }
void fragment() {
    vec2 q = UV - 0.5;
    float c = cos(spin), s = sin(spin);
    vec4 t = texture(tex, vec2(c * q.x - s * q.y, s * q.x + c * q.y) + 0.5);
    float round_mask = 1.0 - smoothstep(0.36, 0.48, length(q));
    ALBEDO = t.rgb * t.a * tint.rgb * tint.a * round_mask;
}
