shader_type spatial;
render_mode blend_mix, depth_draw_never, diffuse_burley, specular_schlick_ggx;

// Horizontal 16 x 16 m PlaneMesh with unscaled UVs. Rink edge is 7.5 m on average.
uniform sampler2D rink_d : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D rink_n : hint_normal, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D rink_orm : repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D rink_mask : repeat_disable, filter_linear_mipmap_anisotropic;
uniform float clarity : hint_range(0.0, 1.0) = 0.68;
instance uniform float coverage = 1.0;   // per rink: melts it away at the end (PopProjectiles)

void fragment() {
    vec3 mask = texture(rink_mask,UV).rgb;
    if (mask.r < 0.003) {
        discard;
    }
    vec2 uv = UV*2.0;
    vec3 ice = texture(rink_d,uv).rgb;
    vec3 orm = texture(rink_orm,uv).rgb;
    float frost = mask.g;
    float bevel = mask.b;
    float fresnel = pow(1.0 - clamp(dot(normalize(NORMAL),normalize(VIEW)),0.0,1.0), 2.4);
    vec3 snow = vec3(0.80,0.94,1.0);
    vec3 tint = mix(ice*vec3(0.58,0.78,1.0),snow,frost);
    NORMAL_MAP = texture(rink_n,uv).rgb;
    NORMAL_MAP_DEPTH = 0.54 + frost*0.7;
    AO = orm.r;
    ROUGHNESS = mix(orm.g*0.72,0.68,frost);
    METALLIC = orm.b;
    SPECULAR = 0.58;
    ALBEDO = tint;
    EMISSION = snow*(0.14*frost+0.26*bevel+0.13*fresnel);
    float alpha = mix(0.85-0.61*clarity+0.29*fresnel,0.93,frost);
    ALPHA = mask.r*coverage*clamp(alpha+0.12*bevel,0.0,1.0);
}
