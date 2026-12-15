// Jingle Pop's debris sprites (PopDebris): camera-facing quads cut from astra's Blender-rendered atlas pop/fx/pop_debris.png (8 x 8 cells of
// 128 px: feathers, gift paper, crumbs, candied fruit, eggnog drops, glass shards, snow chunks, holly, hearts, soot). Lit, alpha-scissored.
// Per instance: INSTANCE_CUSTOM = (cell, spin angle, alpha, unused); COLOR tints. The additive sparks and glints: pop_debris_glow.
shader_type spatial;
render_mode cull_disabled, depth_draw_opaque, shadows_disabled, skip_vertex_transform;
uniform sampler2D atlas : source_color, filter_linear_mipmap, repeat_disable;
varying vec4 cust;
varying vec4 tint;
void vertex() {
    cust = INSTANCE_CUSTOM;
    tint = COLOR;
    float sc = length(MODEL_MATRIX[0].xyz);
    float c = cos(cust.y), s = sin(cust.y);
    vec2 q = vec2(c * VERTEX.x - s * VERTEX.y, s * VERTEX.x + c * VERTEX.y) * sc;
    VERTEX = (VIEW_MATRIX * vec4(MODEL_MATRIX[3].xyz, 1.0)).xyz + vec3(q, 0.0);
    NORMAL = normalize(vec3(q * 0.8, 1.0));   // a rounded card: lit flakes are not flat
}
void fragment() {
    float cell = floor(cust.x + 0.5);
    vec4 t = texture(atlas, (vec2(mod(cell, 8.0), floor(cell / 8.0)) + UV) / 8.0);
    if (t.a * cust.z < 0.5) discard;
    ALBEDO = t.rgb * tint.rgb;
    ROUGHNESS = 0.6;
    SPECULAR = 0.35;
}
