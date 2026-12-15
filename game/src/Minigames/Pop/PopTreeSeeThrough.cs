using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Game.Minigames.Shared;
using PartyElephant.Game.Pop;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The giant Christmas tree in the middle of the Snow Globe as a camera obstacle: its measured silhouette (<see cref="PopTreeShape"/>, for the cameras'
/// line-of-sight tests and the statistics) and the see-through window that opens in it where it stands between the camera and the karts
/// it films (<c>pop_see.gdshaderinc</c>: the tree's own materials dissolve to a dithered ghost inside a soft circle round each kart, never scaled or hidden).
/// </summary>
public sealed partial class PopArenaScene
{
    /// <summary>The centre tree's silhouette (null when the arena has no tree).</summary>
    public PopTreeShape? Tree { get; private set; }
    private Node3D? _treeNode;
    private int _treeOcc0 = -1, _treeOcc1 = -1;
    private readonly List<OccluderVolume> _noTree = new();

    /// <summary>Test hook <c>--pop-tree-legacy</c>: the tree as it was before the see-through window and the tree-aware cameras (for before/after measurements).</summary>
    public static bool TreeLegacy => Args.Has("pop-tree-legacy");

    /// <summary><see cref="LineClear"/> without the tree's camera solids (the tree is judged by its silhouette instead, see <see cref="Tree"/>).</summary>
    public bool LineClearBesidesTree(Vector3 a, Vector3 b)
    {
        var near = NearVolumes(a, b, 0.5f);
        if (_treeOcc0 < 0) return CameraClearance.LineClear(ToN(a), ToN(b), HeightAt, near, 1.0f, 0.15f);
        _noTree.Clear();
        foreach (var v in near) if (!IsTreeVolume(v)) _noTree.Add(v);
        return CameraClearance.LineClear(ToN(a), ToN(b), HeightAt, _noTree, 1.0f, 0.15f);
    }

    /// <summary>The surface a camera at (<paramref name="x"/>, <paramref name="z"/>) must stay above: the terrain, or the top of a solid prop it is over.
    /// The tree's camera solids do not count (a lens may stand under its lowest branches; <see cref="KeepOutOfTree"/> keeps it out of them).</summary>
    public float SurfaceBesidesTree(float x, float z)
    {
        float y = HeightAt(x, z);
        var p = new Vector3(x, 0, z);
        foreach (var v in NearVolumes(p, p, 0.5f))
            if ((_treeOcc0 < 0 || !IsTreeVolume(v)) && v.Contains(new System.Numerics.Vector3(x, v.CenterY, z))) y = MathF.Max(y, v.Y1);
        return y;
    }

    /// <summary>True when a camera at <paramref name="p"/> would sit inside the tree's real silhouette (or within <paramref name="pad"/> of it). Under the
    /// lowest branches only the trunk counts.</summary>
    public bool InsideTree(Vector3 p, float pad = 0.8f)
    {
        if (Tree is not { } t || TreeLegacy) return false;
        float dx = p.X - t.X, dz = p.Z - t.Z;
        float r = MathF.Max(t.RadiusAt(p.Y), MathF.Max(t.RadiusAt(p.Y + pad), t.RadiusAt(p.Y - pad)));
        return dx * dx + dz * dz < (r + pad) * (r + pad);
    }

    /// <summary>The last guard of every TV camera: a camera inside the tree's silhouette goes out to its surface (plus <paramref name="pad"/>)
    /// horizontally, or, when it is just under the lowest branches, down below them. The old camera solids of the tree are thinner than its skirt.</summary>
    public Vector3 KeepOutOfTree(Vector3 p, float pad = 0.8f)
    {
        if (Tree is not { } t || TreeLegacy || !InsideTree(p, pad)) return p;
        float under = t.CanopyBottom() - pad;
        float dx = p.X - t.X, dz = p.Z - t.Z, h = MathF.Sqrt(dx * dx + dz * dz);
        // just under the skirt and clear of the trunk: drop below the branches (a short move) rather than out through them
        if (p.Y - under < 1.2f && under > HeightAt(p.X, p.Z) + 1.2f && h > t.RadiusAt(under) + pad) return new Vector3(p.X, under, p.Z);
        if (h < 1e-3f) { dx = 0; dz = 1; h = 1; }
        float r = MathF.Max(t.RadiusAt(p.Y), MathF.Max(t.RadiusAt(p.Y + pad), t.RadiusAt(p.Y - pad))) + pad + 0.01f;
        return new Vector3(t.X + dx / h * r, p.Y, t.Z + dz / h * r);
    }

    private bool IsTreeVolume(in OccluderVolume v)
    {
        for (int i = _treeOcc0; i < _treeOcc1; i++)
        {
            var t = _occ[i];
            if (t.Round == v.Round && t.X == v.X && t.Z == v.Z && t.Hx == v.Hx && t.Y0 == v.Y0 && t.Y1 == v.Y1) return true;
        }
        return false;
    }

    private void MeasureTree(Node3D tree)
    {
        _treeNode = tree;
        var pts = new List<System.Numerics.Vector3>();
        int surfaces = 0;
        var mats = new List<string>();
        foreach (var mi in Descend(tree).OfType<MeshInstance3D>())
        {
            if (mi.Mesh is not { } mesh) continue;
            // the tree is not in the scene tree yet: compose the local transforms up to the tree's root (whose parent sits at the origin)
            var xf = mi.Transform;
            for (var p = mi.GetParent() as Node3D; p is not null && p != tree; p = p.GetParent() as Node3D) xf = p.Transform * xf;
            xf = tree.Transform * xf;
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                surfaces++;
                var m = mi.MaterialOverride ?? mi.GetSurfaceOverrideMaterial(s) ?? mesh.SurfaceGetMaterial(s);
                mats.Add(m switch { ShaderMaterial sm => "shader:" + (sm.Shader?.ResourcePath ?? "?"), BaseMaterial3D bm => $"std({bm.Transparency},{(bm.AlbedoTexture is null ? "flat" : "tex")})", null => "none", _ => m.GetType().Name });
                var arr = mesh.SurfaceGetArrays(s);
                if (arr[(int)Mesh.ArrayType.Vertex].As<Vector3[]>() is not { } verts) continue;
                // points spread over every triangle (about every 0.4 m), not only its corners: a big cone face has vertices at its apex and rim only
                var idx = arr[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.PackedInt32Array ? arr[(int)Mesh.ArrayType.Index].AsInt32Array() : null;
                int tris = idx is not null ? idx.Length / 3 : verts.Length / 3;
                for (int k = 0; k < tris; k++)
                {
                    var a = xf * verts[idx is not null ? idx[3 * k] : 3 * k];
                    var b = xf * verts[idx is not null ? idx[3 * k + 1] : 3 * k + 1];
                    var c3 = xf * verts[idx is not null ? idx[3 * k + 2] : 3 * k + 2];
                    float edge = Mathf.Max(a.DistanceTo(b), Mathf.Max(b.DistanceTo(c3), c3.DistanceTo(a)));
                    int n = Math.Clamp((int)MathF.Ceiling(edge / 0.4f), 1, 40);
                    for (int u = 0; u <= n; u++)
                        for (int v = 0; v <= n - u; v++)
                        {
                            var w = a + (b - a) * (u / (float)n) + (c3 - a) * (v / (float)n);
                            pts.Add(new System.Numerics.Vector3(w.X, w.Y, w.Z));
                        }
                }
            }
        }
        var c = tree.Position;
        Tree = PopTreeShape.FromPoints(pts, c.X, c.Z);
        Log.Info("pop", $"  tree silhouette: {pts.Count} surface samples in {surfaces} surfaces [{string.Join(", ", mats)}], y {Tree.Y0:0.0}..{Tree.Y1:0.0}, radius by band " +
            string.Join(" ", Tree.Radii.Where((_, i) => i % 4 == 0).Select(r => r.ToString("0.0"))) + $" (every metre), lowest branches at {Tree.CanopyBottom():0.0} m");
    }

    // ---- the see-through window (pop_see.gdshaderinc)

    public const string SeeInclude = "res://assets/minigames/shaders/pop_see.gdshaderinc";
    private static bool _seeGlobals;
    private static readonly Dictionary<ulong, Material> SeeMats = new();

    /// <summary>Registers the see-through globals (once per run) and parks them (no window).</summary>
    public static void EnsureSeeGlobals()
    {
        if (_seeGlobals) return;
        _seeGlobals = true;
        RenderingServer.GlobalShaderParameterAdd("pop_see_cam", RenderingServer.GlobalShaderParameterType.Vec3, new Vector3(1e6f, 1e6f, 1e6f));
        RenderingServer.GlobalShaderParameterAdd("pop_see_a", RenderingServer.GlobalShaderParameterType.Vec3, Vector3.Zero);
        RenderingServer.GlobalShaderParameterAdd("pop_see_b", RenderingServer.GlobalShaderParameterType.Vec3, Vector3.Zero);
        RenderingServer.GlobalShaderParameterAdd("pop_see_amt", RenderingServer.GlobalShaderParameterType.Vec2, Vector2.Zero);
    }

    /// <summary>Per frame from the view: the camera, the two karts of the action and how open each window is (0 shut .. 1 open).</summary>
    public static void SetSee(Vector3 cam, Vector3 a, Vector3 b, Vector2 amt)
    {
        EnsureSeeGlobals();
        RenderingServer.GlobalShaderParameterSet("pop_see_cam", cam);
        RenderingServer.GlobalShaderParameterSet("pop_see_a", a);
        RenderingServer.GlobalShaderParameterSet("pop_see_b", b);
        RenderingServer.GlobalShaderParameterSet("pop_see_amt", amt);
    }

    /// <summary>
    /// Gives every surface of the tree (needles, trunk, ornaments, garlands, star, glass baubles) a copy of its own material with the see-through window
    /// added: the material's shader code (a ShaderMaterial's, or the code Godot generated for a StandardMaterial3D) gets the include and one
    /// dithered discard at the top of <c>fragment()</c>; every parameter is copied over. Nothing is scaled or hidden; a surface whose code cannot be
    /// patched keeps its material (and the camera logic still steers clear of the tree).
    /// </summary>
    private void MakeTreeSeeThrough(Node3D tree)
    {
        EnsureSeeGlobals();
        int done = 0, kept = 0;
        foreach (var mi in Descend(tree).OfType<MeshInstance3D>())
        {
            if (mi.Mesh is not { } mesh) continue;
            if (mi.MaterialOverride is { } mo)
            {
                // the procedural tree: one material per part, as an override
                if (SeeMaterial(mo) is { } so) { mi.MaterialOverride = so; done += mesh.GetSurfaceCount(); } else kept += mesh.GetSurfaceCount();
                continue;
            }
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                var m = mi.GetSurfaceOverrideMaterial(s) ?? mesh.SurfaceGetMaterial(s);
                if (m is null) { kept++; continue; }
                var see = SeeMaterial(m);
                if (see is null) { kept++; continue; }
                mi.SetSurfaceOverrideMaterial(s, see);
                done++;
            }
        }
        Log.Info("pop", $"  tree see-through: {done} surfaces patched, {kept} kept");
    }

    private static Material? SeeMaterial(Material m)
    {
        ulong id = m.GetInstanceId();
        if (SeeMats.TryGetValue(id, out var hit)) return hit;
        Material? res = null;
        try
        {
            if (m is BaseMaterial3D bm) res = StdSee(bm);
            else if (m is ShaderMaterial sm && sm.Shader is { } src)
            {
                string? dir = src.ResourcePath is { Length: > 0 } rp ? rp[..(rp.LastIndexOf('/') + 1)] : null;
                if (Patch(src.Code, dir) is { } patched)
                {
                    var sh = new Shader { Code = patched };
                    var nm = new ShaderMaterial { Shader = sh, RenderPriority = m.RenderPriority };
                    foreach (var u in sh.GetShaderUniformList())
                    {
                        var name = u.AsGodotDictionary()["name"].AsStringName();
                        var v = sm.GetShaderParameter(name);
                        if (v.VariantType != Variant.Type.Nil) nm.SetShaderParameter(name, v);
                    }
                    res = nm;
                }
            }
        }
        catch (Exception e) { Log.Warn("pop", $"tree see-through: material {m.ResourceName}: {e.Message}"); }
        SeeMats[id] = res!;
        return res;
    }

    /// <summary>The shader code with the see-through include and the dithered discard at the top of <c>fragment()</c> (null when it has no fragment function).</summary>
    public static string? Patch(string code, string? dir)
    {
        if (code.Contains("pop_see_visible")) return code;
        int st = code.IndexOf("shader_type spatial;", StringComparison.Ordinal);
        if (st < 0) return null;
        // a runtime shader has no path: relative includes are made absolute (to the original shader's folder)
        if (dir is not null) code = System.Text.RegularExpressions.Regex.Replace(code, "#include \"(?!res://)([^\"]+)\"", mm => $"#include \"{dir}{mm.Groups[1].Value}\"");
        var f = System.Text.RegularExpressions.Regex.Match(code, @"void\s+fragment\s*\(\s*\)\s*\{");
        if (!f.Success) return null;
        int at = f.Index + f.Length;
        code = code[..at] + "\n\tif (pop_see_visible((INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz, CAMERA_POSITION_WORLD) < pop_see_dither(FRAGCOORD.xy)) discard;\n" + code[at..];
        // the include goes after the header (shader_type and render_mode)
        int head = code.IndexOf(';', code.IndexOf("shader_type spatial;", StringComparison.Ordinal)) + 1;
        var rm = System.Text.RegularExpressions.Regex.Match(code, @"render_mode[^;]*;");
        if (rm.Success && rm.Index < f.Index) head = Math.Max(head, rm.Index + rm.Length);
        return code[..head] + $"\n#include \"{SeeInclude}\"\n" + code[head..];
    }

    /// <summary>
    /// A ShaderMaterial that draws like the textured StandardMaterial3D <paramref name="m"/> (the CC0 needle cards, bark and ornament sets the glb keeps as
    /// their own surfaces: albedo texture times colour and vertex colour, alpha scissor with alpha to coverage, normal, roughness, metallic and ambient
    /// occlusion maps, emission) with the see-through window. Godot cannot hand out the code it generates for a StandardMaterial3D at run time, so the
    /// features the props use are written out here.
    /// </summary>
    private static ImageTexture? _white, _black;
    private static ImageTexture White => _white ??= Solid(Colors.White);
    private static ImageTexture Black => _black ??= Solid(Colors.Black);
    private static ImageTexture Solid(Color c) { var im = Image.CreateEmpty(1, 1, false, Image.Format.Rgba8); im.Fill(c); return ImageTexture.CreateFromImage(im); }

    private static ShaderMaterial StdSee(BaseMaterial3D m)
    {
        bool scissor = m.Transparency == BaseMaterial3D.TransparencyEnum.AlphaScissor;
        bool blend = m.Transparency is BaseMaterial3D.TransparencyEnum.Alpha or BaseMaterial3D.TransparencyEnum.AlphaDepthPrePass;
        string cull = m.CullMode switch { BaseMaterial3D.CullModeEnum.Disabled => "cull_disabled", BaseMaterial3D.CullModeEnum.Front => "cull_front", _ => "cull_back" };
        bool atc = scissor && m.AlphaAntialiasingMode == BaseMaterial3D.AlphaAntiAliasing.AlphaToCoverage;
        bool normal = m.NormalEnabled && m.NormalTexture is not null;
        bool ao = m.AOEnabled && m.AOTexture is not null;
        bool emit = m.EmissionEnabled;
        bool vcol = m.VertexColorUseAsAlbedo;
        bool tri = m.Uv1Triplanar, triWorld = m.Uv1WorldTriplanar;
        bool coat = m.ClearcoatEnabled;
        string filter = m.TextureFilter switch
        {
            BaseMaterial3D.TextureFilterEnum.Nearest => "filter_nearest",
            BaseMaterial3D.TextureFilterEnum.Linear => "filter_linear",
            BaseMaterial3D.TextureFilterEnum.NearestWithMipmaps => "filter_nearest_mipmap",
            BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps => "filter_linear_mipmap",
            BaseMaterial3D.TextureFilterEnum.NearestWithMipmapsAnisotropic => "filter_nearest_mipmap_anisotropic",
            _ => "filter_linear_mipmap_anisotropic",
        };
        string rep = m.TextureRepeat ? "repeat_enable" : "repeat_disable";
        var sb = new System.Text.StringBuilder();
        sb.Append("shader_type spatial;\n");
        sb.Append($"render_mode blend_mix, depth_draw_opaque, {cull}, diffuse_burley, specular_schlick_ggx;\n");
        sb.Append($"#include \"{SeeInclude}\"\n");
        sb.Append($"uniform vec4 albedo : source_color;\nuniform sampler2D texture_albedo : source_color, {filter}, {rep};\n");
        sb.Append("uniform float alpha_scissor_threshold;\nuniform float roughness;\nuniform sampler2D texture_roughness : hint_roughness_r, " + filter + ", " + rep + ";\nuniform vec4 roughness_channel;\n");
        sb.Append("uniform float metallic;\nuniform float specular;\nuniform sampler2D texture_metallic : hint_default_white, " + filter + ", " + rep + ";\nuniform vec4 metallic_channel;\n");
        if (normal) sb.Append($"uniform sampler2D texture_normal : hint_roughness_normal, {filter}, {rep};\nuniform float normal_scale;\n");
        if (ao) sb.Append($"uniform sampler2D texture_ao : hint_default_white, {filter}, {rep};\nuniform vec4 ao_channel;\nuniform float ao_light_affect;\n");
        if (emit) sb.Append($"uniform vec4 emission : source_color;\nuniform float emission_energy;\nuniform sampler2D texture_emission : source_color, hint_default_black, {filter}, {rep};\n");
        sb.Append("uniform vec3 uv1_scale;\nuniform vec3 uv1_offset;\nuniform float uv1_blend_sharpness;\n");
        if (coat) sb.Append("uniform float clearcoat;\nuniform float clearcoat_roughness;\n");
        if (tri)
        {
            // Godot's own triplanar mapping (BaseMaterial3D), world or object space, normal maps with the fixed triplanar tangent frame
            sb.Append("varying vec3 uv1_power_normal;\nvarying vec3 uv1_triplanar_pos;\n");
            sb.Append("vec4 smp(sampler2D s, vec2 uv) {\n\tvec4 r = texture(s, uv1_triplanar_pos.xy) * uv1_power_normal.z;\n\tr += texture(s, uv1_triplanar_pos.xz) * uv1_power_normal.y;\n\tr += texture(s, uv1_triplanar_pos.zy * vec2(-1.0, 1.0)) * uv1_power_normal.x;\n\treturn r;\n}\n");
            sb.Append("void vertex() {\n");
            if (normal) sb.Append("\tTANGENT = normalize(vec3(0.0, 0.0, -1.0) * abs(NORMAL.x) + vec3(1.0, 0.0, 0.0) * abs(NORMAL.y) + vec3(1.0, 0.0, 0.0) * abs(NORMAL.z));\n\tBINORMAL = normalize(vec3(0.0, 1.0, 0.0) * abs(NORMAL.x) + vec3(0.0, 0.0, -1.0) * abs(NORMAL.y) + vec3(0.0, 1.0, 0.0) * abs(NORMAL.z));\n");
            sb.Append(triWorld
                ? "\tuv1_power_normal = pow(abs(mat3(MODEL_MATRIX) * NORMAL), vec3(uv1_blend_sharpness));\n\tuv1_triplanar_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz * uv1_scale + uv1_offset;\n"
                : "\tuv1_power_normal = pow(abs(NORMAL), vec3(uv1_blend_sharpness));\n\tuv1_triplanar_pos = VERTEX * uv1_scale + uv1_offset;\n");
            sb.Append("\tuv1_power_normal /= dot(uv1_power_normal, vec3(1.0));\n\tuv1_triplanar_pos *= vec3(1.0, -1.0, 1.0);\n");
        }
        else
        {
            sb.Append("vec4 smp(sampler2D s, vec2 uv) { return texture(s, uv); }\n");
            sb.Append("void vertex() {\n\tUV = UV * uv1_scale.xy + uv1_offset.xy;\n");
        }
        if (vcol && m.VertexColorIsSrgb) sb.Append("\tCOLOR.rgb = mix(pow((COLOR.rgb + vec3(0.055)) * (1.0 / (1.0 + 0.055)), vec3(2.4)), COLOR.rgb * (1.0 / 12.92), lessThan(COLOR.rgb, vec3(0.04045)));\n");
        sb.Append("}\n");
        sb.Append("void fragment() {\n");
        sb.Append("\tif (pop_see_visible((INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz, CAMERA_POSITION_WORLD) < pop_see_dither(FRAGCOORD.xy)) discard;\n");
        sb.Append("\tvec4 a = albedo * smp(texture_albedo, UV);\n");
        if (vcol) sb.Append("\ta *= COLOR;\n");
        sb.Append("\tALBEDO = a.rgb;\n");
        if (scissor) sb.Append("\tALPHA = a.a;\n\tALPHA_SCISSOR_THRESHOLD = alpha_scissor_threshold;\n" + (atc ? "\tALPHA_ANTIALIASING_EDGE = alpha_scissor_threshold;\n\tALPHA_TEXTURE_COORDINATE = UV * vec2(textureSize(texture_albedo, 0));\n" : ""));
        else if (blend) sb.Append("\tALPHA = a.a;\n");
        sb.Append("\tROUGHNESS = roughness * dot(smp(texture_roughness, UV), roughness_channel);\n");
        sb.Append("\tMETALLIC = metallic * dot(smp(texture_metallic, UV), metallic_channel);\n\tSPECULAR = specular;\n");
        if (normal) sb.Append("\tNORMAL_MAP = smp(texture_normal, UV).rgb;\n\tNORMAL_MAP_DEPTH = normal_scale;\n");
        if (ao) sb.Append("\tAO = dot(smp(texture_ao, UV), ao_channel);\n\tAO_LIGHT_AFFECT = ao_light_affect;\n");
        if (emit) sb.Append("\tEMISSION = (emission.rgb + smp(texture_emission, UV).rgb) * emission_energy;\n");
        if (coat) sb.Append("\tCLEARCOAT = clearcoat;\n\tCLEARCOAT_ROUGHNESS = clearcoat_roughness;\n");
        sb.Append("}\n");
        var mat = new ShaderMaterial { Shader = new Shader { Code = sb.ToString() }, RenderPriority = m.RenderPriority };
        static Vector4 Ch(BaseMaterial3D.TextureChannel c) => c switch
        {
            BaseMaterial3D.TextureChannel.Green => new(0, 1, 0, 0), BaseMaterial3D.TextureChannel.Blue => new(0, 0, 1, 0),
            BaseMaterial3D.TextureChannel.Alpha => new(0, 0, 0, 1), BaseMaterial3D.TextureChannel.Grayscale => new(0.333333f, 0.333333f, 0.333333f, 0), _ => new(1, 0, 0, 0),
        };
        mat.SetShaderParameter("albedo", m.AlbedoColor);
        mat.SetShaderParameter("texture_albedo", m.AlbedoTexture ?? White);
        mat.SetShaderParameter("alpha_scissor_threshold", m.AlphaScissorThreshold);
        mat.SetShaderParameter("roughness", m.Roughness);
        mat.SetShaderParameter("texture_roughness", m.RoughnessTexture ?? White);
        mat.SetShaderParameter("roughness_channel", Ch(m.RoughnessTextureChannel));
        mat.SetShaderParameter("metallic", m.Metallic);
        mat.SetShaderParameter("specular", m.MetallicSpecular);
        mat.SetShaderParameter("texture_metallic", m.MetallicTexture ?? White);
        mat.SetShaderParameter("metallic_channel", Ch(m.MetallicTextureChannel));
        if (normal) { mat.SetShaderParameter("texture_normal", m.NormalTexture); mat.SetShaderParameter("normal_scale", m.NormalScale); }
        if (ao) { mat.SetShaderParameter("texture_ao", m.AOTexture); mat.SetShaderParameter("ao_channel", Ch(m.AOTextureChannel)); mat.SetShaderParameter("ao_light_affect", m.AOLightAffect); }
        if (emit) { mat.SetShaderParameter("emission", m.Emission); mat.SetShaderParameter("emission_energy", m.EmissionEnergyMultiplier); mat.SetShaderParameter("texture_emission", m.EmissionTexture ?? Black); }
        mat.SetShaderParameter("uv1_scale", m.Uv1Scale);
        mat.SetShaderParameter("uv1_offset", m.Uv1Offset);
        mat.SetShaderParameter("uv1_blend_sharpness", m.Uv1TriplanarSharpness);
        if (coat) { mat.SetShaderParameter("clearcoat", m.Clearcoat); mat.SetShaderParameter("clearcoat_roughness", m.ClearcoatRoughness); }
        if (m.DetailEnabled || m.HeightmapEnabled || m.RimEnabled || m.SubsurfScatterEnabled)
            Log.Info("pop", $"  tree see-through: material {m.ResourceName} uses features the see-through copy leaves out (detail/height/rim/subsurface)");
        return mat;
    }
}
