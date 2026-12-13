using System;
using System.Collections.Generic;
using Godot;

namespace PartyElephant.Game.Minigames.Shared;

/// <summary>One Blender prop (or one named part of it) baked into a single mesh, ready to be instanced.</summary>
public sealed class GlbMesh
{
    public ArrayMesh Mesh = null!;
    public Aabb Bounds;
    /// <summary>Where the part sits in the model (identity for the whole model): place the part at <c>model * PartXf</c>.</summary>
    public Transform3D PartXf = Transform3D.Identity;
    public int Vertices, Triangles;
    public int TexturedSurfaces;
}

/// <summary>
/// Loads the art helpers' textured Blender props (<c>res://assets/minigames/rally/*.glb</c>, docs/RALLY_PROPS.md) the way Rally does
/// (<c>RallyGlb</c>): every part is baked into the model's space; every untextured material becomes per-vertex values of ONE surface drawn by
/// <c>rally_prop</c> (COLOR = linear albedo, UV = roughness/metallic, UV2 = emission/clear coat; blended glass/ice in a second <c>rally_prop_alpha</c>
/// surface); every image-textured material (the CC0 photo-scanned sets of <c>rally/textures/lib</c>, also alpha-scissored needle cards) keeps
/// its own material on its own surface. Unlike RallyGlb, cut-out (scissor/hash) textured materials are kept textured, named animated parts can be
/// split off (<paramref name="part"/>) or left out, and the merged mesh gets automatic LODs (meshoptimizer via <see cref="ImporterMesh"/>), so a
/// MultiMesh of far props costs a fraction of the triangles. Shared: Pop uses it; Rally could move to it.
/// </summary>
public static class GlbProp
{
    public const string Dir = "res://assets/minigames/rally/";
    private static readonly Dictionary<string, GlbMesh?> Cache = new();
    private static ShaderMaterial? _flat, _alpha;

    /// <summary>The vertex-coded PBR material (no Rally camera dither: scenes fade props themselves).</summary>
    public static ShaderMaterial FlatMat => _flat ??= Mg.Mat("rally_prop", ("occlude_on", 0f), ("twinkle", 0.25f));
    public static ShaderMaterial AlphaMat => _alpha ??= Mg.Mat("rally_prop_alpha");

    public static bool Exists(string stem) => ResourceLoader.Exists(Dir + stem + ".glb");

    /// <summary>The whole model without the nodes named in <paramref name="without"/> (and their children), or only the node <paramref name="part"/>
    /// (in its own local space; <see cref="GlbMesh.PartXf"/> says where it sits). Null when the glb is missing or empty. Cached.
    /// <paramref name="fold"/>: textured material groups covering less than this share of the model's surface (trims, bulbs, brass, small decals) are
    /// drawn flat-coded with their texture's mean colour in the one vertex-coded surface: one draw (and one shadow draw) less each, no visible change
    /// at TV distance. Cut-out cards are never folded.</summary>
    public static GlbMesh? Load(string stem, string? part = null, string[]? without = null, bool lods = true, float fold = DefaultFold)
    {
        string key = stem + "|" + part + "|" + (without is null ? "" : string.Join(",", without)) + (lods ? "|l" : "") + "|" + fold;
        if (Cache.TryGetValue(key, out var hit)) return hit;
        GlbMesh? res = null;
        try { res = Build(stem, part, without, lods, fold); }
        catch (Exception e) { Log.Warn("props", $"glb {stem}: {e.Message}"); }
        Cache[key] = res;
        return res;
    }

    public const float DefaultFold = 0.06f;

    private static GlbMesh? Build(string stem, string? part, string[]? without, bool lods, float fold)
    {
        string path = Dir + stem + ".glb";
        if (!ResourceLoader.Exists(path)) return null;
        var scene = ResourceLoader.Load<PackedScene>(path);
        if (scene is null) return null;
        var root = scene.Instantiate<Node3D>();
        var flat = new Acc(); var alpha = new Acc();
        var tex = new Dictionary<string, List<(Godot.Collections.Array Arr, Transform3D T, BaseMaterial3D Mat)>>();
        var mats = new Dictionary<string, Material>();
        var texArea = new Dictionary<string, float>();
        float totalArea = 0f;
        var order = new List<string>();
        Transform3D partXf = Transform3D.Identity;
        bool found = part is null;
        void Walk(Node n, Transform3D parent, bool inPart)
        {
            var t = parent;
            if (n is Node3D n3) t = parent * n3.Transform;
            string name = n.Name;
            if (without is not null && Array.IndexOf(without, name) >= 0) return;
            if (part is not null && !inPart && name == part) { inPart = true; found = true; partXf = t; t = Transform3D.Identity; }
            if ((part is null || inPart) && n is MeshInstance3D mi && mi.Mesh is { } mesh && mi.Visible)
            {
                for (int s = 0; s < mesh.GetSurfaceCount(); s++)
                {
                    var mat = mi.GetActiveMaterial(s) as BaseMaterial3D ?? mesh.SurfaceGetMaterial(s) as BaseMaterial3D;
                    var arr = mesh.SurfaceGetArrays(s);
                    if (mat is not null && (mat.AlbedoTexture is not null || mat.NormalTexture is not null))
                    {
                        // materials that share a texture set (the art's trim sheets) become one surface; their tints go into the vertex colours
                        string key = TexKey(mat);
                        if (!tex.TryGetValue(key, out var lst)) { tex[key] = lst = new(); order.Add(key); mats[key] = Merged(mat); if (Args.Has("gal-probe")) Log.Info("props", $"  {stem} surface {mat.ResourceName}: {key}"); }
                        lst.Add((arr, t, mat));
                        float a = Area(arr, t); texArea[key] = texArea.GetValueOrDefault(key) + a; totalArea += a;
                        continue;
                    }
                    var (col, pbr, pbr2, blend) = Describe(mat);
                    (blend ? alpha : flat).Add(arr, t, (col, pbr, pbr2));
                    totalArea += Area(arr, t);
                }
            }
            foreach (var c in n.GetChildren()) Walk(c, t, inPart);
        }
        Walk(root, Transform3D.Identity, false);
        root.Free();
        if (!found) { Log.Warn("props", $"glb {stem}: no part named {part}"); return null; }
        // small textured groups go flat (mean texture colour x tint); the rest keep their texture set on their own surface
        var keep = new List<(string Key, Acc Acc)>();
        int folded = 0;
        foreach (var k in order)
        {
            var src = (BaseMaterial3D)mats[k];
            bool card = src.Transparency != BaseMaterial3D.TransparencyEnum.Disabled;
            if (!card && fold > 0f && texArea.GetValueOrDefault(k) < fold * totalArea)
            {
                foreach (var (arr, t, mat) in tex[k])
                {
                    var mean = MeanColor(mat.AlbedoTexture);
                    var a = mat.AlbedoColor;
                    var col = new Color(a.R * mean.R, a.G * mean.G, a.B * mean.B, 1f).SrgbToLinear();
                    flat.Add(arr, t, (col, new Vector2(Math.Clamp(mat.Roughness * 0.85f, 0.05f, 1f), mat.Metallic), new Vector2(0f, mat.ClearcoatEnabled ? mat.Clearcoat : 0f)));
                }
                folded++;
                continue;
            }
            var acc = new Acc();
            foreach (var (arr, t, mat) in tex[k]) acc.Add(arr, t, null, mat.AlbedoColor);
            keep.Add((k, acc));
        }
        var surfaces = new List<(Godot.Collections.Array Arr, Material Mat)>();
        if (flat.Count > 0) surfaces.Add((flat.Arrays(true), FlatMat));
        foreach (var (k, acc) in keep) surfaces.Add((acc.Arrays(false), mats[k]));
        if (alpha.Count > 0) surfaces.Add((alpha.Arrays(true), AlphaMat));
        if (surfaces.Count == 0) return null;
        ArrayMesh mesh;
        int verts = 0, tris = 0;
        foreach (var s in surfaces) { verts += s.Arr[(int)Godot.Mesh.ArrayType.Vertex].AsVector3Array().Length; tris += s.Arr[(int)Godot.Mesh.ArrayType.Index].AsInt32Array().Length / 3; }
        if (lods && tris > 600)
        {
            var im = new ImporterMesh();
            foreach (var s in surfaces) im.AddSurface(Godot.Mesh.PrimitiveType.Triangles, s.Arr, null, null, s.Mat);
            im.GenerateLods(25f, 60f, new Godot.Collections.Array());
            mesh = im.GetMesh();
            for (int i = 0; i < surfaces.Count && i < mesh.GetSurfaceCount(); i++) mesh.SurfaceSetMaterial(i, surfaces[i].Mat);
        }
        else
        {
            mesh = new ArrayMesh();
            foreach (var s in surfaces) { mesh.AddSurfaceFromArrays(Godot.Mesh.PrimitiveType.Triangles, s.Arr); mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, s.Mat); }
        }
        if (Args.Has("gal-probe")) Log.Info("props", $"  {stem}: {keep.Count} textured surfaces kept, {folded} folded flat (fold {fold:0.00})");
        return new GlbMesh { Mesh = mesh, Bounds = mesh.GetAabb(), PartXf = partXf, Vertices = verts, Triangles = tris, TexturedSurfaces = keep.Count };
    }

    private static float Area(Godot.Collections.Array arr, Transform3D t)
    {
        var v = arr[(int)Godot.Mesh.ArrayType.Vertex].AsVector3Array();
        int[] idx = arr[(int)Godot.Mesh.ArrayType.Index].VariantType == Variant.Type.PackedInt32Array ? arr[(int)Godot.Mesh.ArrayType.Index].AsInt32Array() : [];
        float s = 0f;
        if (idx.Length == 0) for (int k = 0; k + 2 < v.Length; k += 3) s += (t * v[k + 1] - t * v[k]).Cross(t * v[k + 2] - t * v[k]).Length();
        else for (int k = 0; k + 2 < idx.Length; k += 3) s += (t * v[idx[k + 1]] - t * v[idx[k]]).Cross(t * v[idx[k + 2]] - t * v[idx[k]]).Length();
        return s * 0.5f;
    }

    private static readonly Dictionary<string, Color> Means = new();

    /// <summary>The mean (sRGB) colour of a texture: halved down to one texel (box filter at every step).</summary>
    private static Color MeanColor(Texture2D? tex)
    {
        if (tex is null) return Colors.White;
        string key = Id(tex);
        if (Means.TryGetValue(key, out var c)) return c;
        c = new Color(0.6f, 0.6f, 0.6f);
        try
        {
            var img = tex.GetImage();
            if (img is not null)
            {
                if (img.IsCompressed()) img.Decompress();
                if (img.HasMipmaps()) img.ClearMipmaps();
                img.Convert(Image.Format.Rgba8);
                for (int g = 0; g < 16 && img.GetWidth() > 1 && img.GetHeight() > 1; g++) img.ShrinkX2();
                if (img.GetWidth() > 1 || img.GetHeight() > 1) img.Resize(1, 1, Image.Interpolation.Bilinear);
                c = img.GetPixel(0, 0);
            }
        }
        catch (Exception e) { Log.Warn("props", $"mean colour {key}: {e.Message}"); }
        return Means[key] = c;
    }

    private static string Id(Resource? r) => r is null ? "-" : (r.ResourcePath.Length > 0 ? r.ResourcePath : r.GetInstanceId().ToString());

    /// <summary>What must be equal for two textured materials to share one surface (the tint may differ: it is baked per vertex).</summary>
    private static string TexKey(BaseMaterial3D m) => string.Join("|", Id(m.AlbedoTexture), Id(m.NormalTexture), Id(m.RoughnessTexture), Id(m.MetallicTexture),
        Id(m.EmissionTexture), Id(m.AOTexture), m.Transparency, m.CullMode, MathF.Round(m.Roughness * 10), MathF.Round(m.Metallic * 10), m.EmissionEnabled ? m.Emission.ToHtml() : "",
        m.Uv1Scale, m.Uv1Offset, m.Uv1Triplanar, m.NormalScale, m.ClearcoatEnabled, m.AlbedoTextureForceSrgb);

    private static readonly Dictionary<string, Material> MergedCache = new();

    /// <summary>A copy of the material that takes its tint from the vertex colours (and the MultiMesh instance colour); cut-out cards are
    /// drawn alpha-scissored in the opaque pass (cheaper than depth-prepass blending, sharp edges, correct shadows).</summary>
    private static Material Merged(BaseMaterial3D src)
    {
        string key = TexKey(src);
        if (MergedCache.TryGetValue(key, out var hit)) return hit;
        var m = (BaseMaterial3D)src.Duplicate();
        m.AlbedoColor = new Color(1, 1, 1, src.AlbedoColor.A);
        m.VertexColorUseAsAlbedo = true;
        m.VertexColorIsSrgb = true;
        if (m.Transparency is BaseMaterial3D.TransparencyEnum.AlphaDepthPrePass or BaseMaterial3D.TransparencyEnum.Alpha && m.AlbedoTexture is not null)
        {
            m.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor;
            m.AlphaScissorThreshold = 0.42f;
            m.AlphaAntialiasingMode = BaseMaterial3D.AlphaAntiAliasing.AlphaToCoverage;
        }
        return MergedCache[key] = m;
    }

    private static (Color Col, Vector2 Pbr, Vector2 Pbr2, bool Blend) Describe(BaseMaterial3D? mat)
    {
        if (mat is null) return (new Color(0.7f, 0.7f, 0.75f, 1), new Vector2(0.6f, 0), Vector2.Zero, false);
        var a = mat.AlbedoColor;
        var col = new Color(a.SrgbToLinear(), a.A);
        float emit = 0;
        if (mat.EmissionEnabled)
        {
            var em = mat.Emission;
            if (em.R * 0.3f + em.G * 0.59f + em.B * 0.11f > 0.02f)
            {
                var el = em.SrgbToLinear();
                col = new Color(Math.Max(col.R * 0.25f, el.R), Math.Max(col.G * 0.25f, el.G), Math.Max(col.B * 0.25f, el.B), col.A);
                emit = Math.Clamp(mat.EmissionEnergyMultiplier, 0.6f, 4f);
            }
        }
        float coat = mat.ClearcoatEnabled ? Math.Clamp(mat.Clearcoat, 0, 1) : 0;
        bool blend = mat.Transparency != BaseMaterial3D.TransparencyEnum.Disabled && a.A < 0.97f;
        return (col, new Vector2(mat.Roughness, mat.Metallic), new Vector2(emit, coat), blend);
    }

    /// <summary>Vertices of one output surface, baked into the model (or part) space.</summary>
    private sealed class Acc
    {
        private readonly List<Vector3> _v = new(), _n = new();
        private readonly List<Color> _c = new();
        private readonly List<Vector2> _uv = new(), _uv2 = new();
        private readonly List<float> _tan = new();
        private readonly List<int> _i = new();
        private bool _hasTan = true, _hasUv2;
        public int Count => _v.Count;

        public void Add(Godot.Collections.Array arr, Transform3D t, (Color Col, Vector2 Pbr, Vector2 Pbr2)? coded, Color? tint = null)
        {
            var verts = arr[(int)Godot.Mesh.ArrayType.Vertex].AsVector3Array();
            Vector3[]? norms = arr[(int)Godot.Mesh.ArrayType.Normal].VariantType == Variant.Type.PackedVector3Array ? arr[(int)Godot.Mesh.ArrayType.Normal].AsVector3Array() : null;
            Vector2[]? uvs = arr[(int)Godot.Mesh.ArrayType.TexUV].VariantType == Variant.Type.PackedVector2Array ? arr[(int)Godot.Mesh.ArrayType.TexUV].AsVector2Array() : null;
            Vector2[]? uvs2 = arr[(int)Godot.Mesh.ArrayType.TexUV2].VariantType == Variant.Type.PackedVector2Array ? arr[(int)Godot.Mesh.ArrayType.TexUV2].AsVector2Array() : null;
            float[]? tans = arr[(int)Godot.Mesh.ArrayType.Tangent].VariantType == Variant.Type.PackedFloat32Array ? arr[(int)Godot.Mesh.ArrayType.Tangent].AsFloat32Array() : null;
            Color[]? cols = arr[(int)Godot.Mesh.ArrayType.Color].VariantType == Variant.Type.PackedColorArray ? arr[(int)Godot.Mesh.ArrayType.Color].AsColorArray() : null;
            int[]? idx = arr[(int)Godot.Mesh.ArrayType.Index].VariantType == Variant.Type.PackedInt32Array ? arr[(int)Godot.Mesh.ArrayType.Index].AsInt32Array() : null;
            if (coded is null && (tans is null || tans.Length != verts.Length * 4)) _hasTan = false;
            if (uvs2 is not null && uvs2.Length == verts.Length) _hasUv2 = true;
            int start = _v.Count;
            var nb = t.Basis.Inverse().Transposed();
            bool flip = t.Basis.Determinant() < 0;
            for (int k = 0; k < verts.Length; k++)
            {
                _v.Add(t * verts[k]);
                _n.Add(norms is not null ? (nb * norms[k]).Normalized() : Vector3.Up);
                if (coded is { } c)
                {
                    _c.Add(c.Col);
                    _uv.Add(c.Pbr); _uv2.Add(c.Pbr2);
                }
                else
                {
                    _c.Add(tint ?? (cols is not null && cols.Length == verts.Length ? cols[k] : Colors.White));
                    _uv.Add(uvs is not null ? uvs[k] : Vector2.Zero);
                    _uv2.Add(uvs2 is not null && uvs2.Length == verts.Length ? uvs2[k] : Vector2.Zero);
                    if (tans is not null && tans.Length == verts.Length * 4)
                    {
                        var tt = (t.Basis * new Vector3(tans[k * 4], tans[k * 4 + 1], tans[k * 4 + 2])).Normalized();
                        _tan.Add(tt.X); _tan.Add(tt.Y); _tan.Add(tt.Z); _tan.Add(tans[k * 4 + 3] * (flip ? -1f : 1f));
                    }
                    else { _tan.Add(1); _tan.Add(0); _tan.Add(0); _tan.Add(1); }
                }
            }
            if (idx is not null)
            {
                for (int k = 0; k + 2 < idx.Length; k += 3)
                {
                    if (flip) { _i.Add(start + idx[k]); _i.Add(start + idx[k + 2]); _i.Add(start + idx[k + 1]); }
                    else { _i.Add(start + idx[k]); _i.Add(start + idx[k + 1]); _i.Add(start + idx[k + 2]); }
                }
            }
            else for (int k = 0; k < verts.Length; k++) _i.Add(start + k);
        }

        public Godot.Collections.Array Arrays(bool coded)
        {
            var a = new Godot.Collections.Array();
            a.Resize((int)Godot.Mesh.ArrayType.Max);
            a[(int)Godot.Mesh.ArrayType.Vertex] = _v.ToArray();
            a[(int)Godot.Mesh.ArrayType.Normal] = _n.ToArray();
            a[(int)Godot.Mesh.ArrayType.Color] = _c.ToArray();
            a[(int)Godot.Mesh.ArrayType.TexUV] = _uv.ToArray();
            if (coded || _hasUv2) a[(int)Godot.Mesh.ArrayType.TexUV2] = _uv2.ToArray();
            if (!coded && _hasTan) a[(int)Godot.Mesh.ArrayType.Tangent] = _tan.ToArray();
            a[(int)Godot.Mesh.ArrayType.Index] = _i.ToArray();
            return a;
        }
    }

    /// <summary>One line per mesh surface of a glb (material kind, textures, transparency, size) for the log: what the art really contains.</summary>
    public static void Probe(string stem)
    {
        string path = Dir + stem + ".glb";
        if (!ResourceLoader.Exists(path)) { Log.Info("props", $"probe {stem}: missing"); return; }
        var root = ResourceLoader.Load<PackedScene>(path).Instantiate<Node3D>();
        void Walk(Node n, Transform3D parent, string ind)
        {
            var t = parent; if (n is Node3D n3) t = parent * n3.Transform;
            string info = "";
            if (n is MeshInstance3D mi && mi.Mesh is { } mesh)
            {
                var bb = t * mesh.GetAabb();
                info = $" mesh surf={mesh.GetSurfaceCount()} aabb=({bb.Position.X:0.0},{bb.Position.Y:0.0},{bb.Position.Z:0.0})+({bb.Size.X:0.0},{bb.Size.Y:0.0},{bb.Size.Z:0.0})";
                for (int s = 0; s < mesh.GetSurfaceCount(); s++)
                {
                    var m = mi.GetActiveMaterial(s) as BaseMaterial3D;
                    info += $" [{m?.ResourceName} a={(m?.AlbedoTexture is not null ? 1 : 0)} n={(m?.NormalTexture is not null ? 1 : 0)} tr={m?.Transparency} col={m?.AlbedoColor.ToHtml(false)}]";
                }
            }
            Log.Info("props", $"probe {stem}: {ind}{n.Name} ({n.GetType().Name}) at ({t.Origin.X:0.0},{t.Origin.Y:0.0},{t.Origin.Z:0.0}){info}");
            foreach (var c in n.GetChildren()) Walk(c, t, ind + "  ");
        }
        Walk(root, Transform3D.Identity, "");
        root.Free();
    }
}
