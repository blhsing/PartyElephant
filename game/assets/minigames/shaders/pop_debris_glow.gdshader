// Jingle Pop's glowing debris sprites (PopDebris): firecracker sparks, gold glints, candy sparkles from astra's atlas pop/fx/pop_debris.png,
// camera-facing, unshaded and added. Per instance: INSTANCE_CUSTOM = (cell, spin angle, alpha, unused); COLOR tints.
shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled, skip_vertex_transform;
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
}
void fragment() {
    float cell = floor(cust.x + 0.5);
    vec4 t = texture(atlas, (vec2(mod(cell, 8.0), floor(cell / 8.0)) + UV) / 8.0);
    ALBEDO = t.rgb * tint.rgb * t.a * cust.z * 1.8;
}
