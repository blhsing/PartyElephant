shader_type spatial;
render_mode blend_mix, cull_back, depth_draw_never, diffuse_burley, specular_schlick_ggx;

// SphereMesh, radius 1.75, height 3.5. Use ordinary equirectangular UVs.
// One thin front surface. No screen reads, distortion or changes to the kart.
uniform sampler2D etch : repeat_enable, filter_linear_mipmap;
uniform vec3 glass_tint : source_color = vec3(0.19, 0.78, 0.94);
uniform vec3 rim_tint : source_color = vec3(0.74, 0.98, 1.0);
uniform float cut_strength : hint_range(0.0, 1.0) = 0.42;
uniform float impact : hint_range(0.0, 1.0) = 0.0;

void fragment() {
    vec3 n = normalize(NORMAL);
    vec3 v = normalize(VIEW);
    vec3 ray = reflect(-v,n);
    float grazing = 1.0 - clamp(dot(n,v),0.0,1.0);
    float fresnel = pow(grazing, 2.35);
    float cut = texture(etch, UV).r;
    // Broad soft box and a narrow second reflection keep the globe legible
    // on tracks with no reflection probe. Godot adds the actual environment.
    float highlight = pow(max(0.0,dot(ray,normalize(vec3(-0.55,0.64,0.53)))),24.0);
    float glint = pow(max(0.0,dot(ray,normalize(vec3(0.75,0.41,0.35)))),85.0);
    float shine = 0.67*highlight + 0.93*glint;
    vec3 silver = mix(glass_tint,rim_tint,clamp(fresnel + cut + shine,0.0,1.0));
    ALBEDO = silver * 0.48;
    ROUGHNESS = 0.09 + cut*0.35;
    METALLIC = 0.06;
    SPECULAR = 0.62;
    EMISSION = silver*(0.26+0.56*fresnel+cut*0.34+impact*0.54) + vec3(shine);
    ALPHA = clamp(0.036 + 0.68*fresnel + cut*cut_strength + 0.74*shine
                  + impact*(0.09+0.16*fresnel), 0.0, 0.86);
}
