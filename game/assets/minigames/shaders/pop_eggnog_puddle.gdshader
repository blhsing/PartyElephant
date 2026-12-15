shader_type spatial;
render_mode blend_mix, diffuse_burley, specular_schlick_ggx;

// Puddle mesh only. Supply pop_custard_d, _n, _orm from its imported surface.
uniform sampler2D custard_d : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D custard_n : hint_normal, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D custard_orm : repeat_enable, filter_linear_mipmap_anisotropic;
uniform float opacity : hint_range(0.0, 1.0) = 0.96;
uniform float ripple_strength : hint_range(0.0, 1.0) = 0.42;
instance uniform float fade = 1.0;   // the spill drying up at the end of its life (PopProjectiles)

varying float height_m;

void vertex() {
    height_m = VERTEX.y;
}

uniform float gloss : hint_range(0.0, 2.0) = 1.0;

void fragment() {
    vec2 p = (UV-0.5)*6.0;
    float depth = smoothstep(0.004,0.046,height_m);
    float skim = 1.0-depth;
    float t = TIME*0.83;
    // Long crossing ripples. The liquid moves gently under the scattered spice.
    vec2 slope = vec2(sin(p.x*4.7 + 1.4*sin(p.y*3.1+t) + t),
                      cos(p.y*5.4 + 1.2*cos(p.x*3.7-t) - t*1.31));
    slope += 0.37*sin(p.yx*12.0+p*3.4+t*1.7);
    slope *= ripple_strength*(0.070+0.021*skim);
    vec2 uv = UV + slope*0.011;
    vec3 cream = texture(custard_d,uv).rgb;
    vec3 orm = texture(custard_orm,uv).rgb;
    vec2 detail = texture(custard_n,uv).rg*2.0-1.0;
    vec2 tilt = detail + slope;
    vec3 n = normalize(NORMAL + TANGENT*tilt.x + BINORMAL*tilt.y);
    NORMAL = n;
    float facing = clamp(dot(n,VIEW),0.0,1.0);
    float fresnel = pow(1.0-facing,3.0);
    // Soft sky and window streaks reflected in the curved surface, also visible
    // on shaded track sections without a reflection probe. No screen reads.
    vec3 sky = mat3(INV_VIEW_MATRIX)*reflect(-VIEW,n);
    float band = sky.y + 0.12*sky.x - 0.10*sky.z;
    float wide = exp(-pow(abs(band-0.51)*9.0,2.0));
    float narrow = exp(-pow(abs(band-0.61)*44.0,2.0));
    float top = exp(-pow(abs(band-0.87)*24.0,2.0));
    float gleam = (0.14*wide + 0.62*narrow + 0.31*top)*(0.54+0.46*sky.x*sky.x);
    float rim = smoothstep(0.03,0.48,skim)*(1.0-smoothstep(0.55,1.0,skim));
    vec3 skylight = vec3(0.87,0.95,1.0);
    ALBEDO = cream * mix(vec3(1.0),vec3(0.94,0.79,0.59),skim);
    ROUGHNESS = clamp(orm.g*0.83,0.075,0.24);
    METALLIC = orm.b;
    AO = orm.r;
    SPECULAR = 0.52;
    EMISSION = gloss*skylight*(gleam + 0.37*fresnel + rim*(0.08+0.5*fresnel));
    float edge = skim;
    ALPHA = opacity*(1.0-0.38*edge)*fade;
    ALPHA *= smoothstep(0.004,0.020,height_m)*(0.35+0.65*depth);
}
