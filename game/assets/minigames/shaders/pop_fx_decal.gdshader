// Jingle Pop: a rendered ground decal (assets/minigames/pop/fx: talent target marks, the mistletoe pull ring) on a horizontal quad, alpha-blended,
// unshaded so it reads on dark asphalt and white snow alike. Per mesh: fade (0..1) and spin (radians about the quad's centre). PopFxArt.Decal.
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;
uniform sampler2D tex : source_color, filter_linear_mipmap, repeat_disable;
instance uniform float fade = 1.0;
instance uniform float spin = 0.0;
void fragment() {
    vec2 q = UV - 0.5;
    float c = cos(spin), s = sin(spin);
    vec4 t = texture(tex, vec2(c * q.x - s * q.y, s * q.x + c * q.y) + 0.5);
    ALBEDO = t.rgb;
    ALPHA = t.a * fade * (1.0 - smoothstep(0.40, 0.49, length(q)));       // round marks: never a square edge on the floor
}
