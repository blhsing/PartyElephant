using System;
using System.Collections.Generic;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>One PBR texture set of the shared library (<c>textures/lib</c>): every material that uses it is merged into one surface, its own albedo colour baked into the vertex colours.</summary>
public sealed class TexSet
{
    public string Key = "";
    public Texture2D? Albedo, Normal, Orm, Emission;
    /// <summary>Strength of the emission map (glTF emissive strength), lit lamps and glowing accents of the critters.</summary>
    public float EmissionStrength = 1f;
    public Color Average = new(0.7f, 0.7f, 0.7f);
    public Vector2 UvScale = Vector2.One, UvOffset = Vector2.Zero;
    /// <summary>Alpha-tested cards (fir needles): the albedo alpha cuts the shape out.</summary>
    public bool Cutout;
}

/// <summary>Shader materials of the texture sets (one per set and kind: props with the camera dissolve, karts with the team tint).</summary>
public static class RallyTexMats
{
    private static readonly Dictionary<string, ShaderMaterial> Cache = new();
    public static ShaderMaterial Get(TexSet set, bool kart)
    {
        string key = (kart ? "k|" : "p|") + set.Key;
        if (Cache.TryGetValue(key, out var m)) return m;
        m = Mg.Mat(kart ? "rally_kart_tex" : "rally_tex");
        if (set.Cutout) m.SetShaderParameter("cutout", true);
        if (set.Albedo is not null) m.SetShaderParameter("albedo_tex", set.Albedo);
        if (set.Normal is not null) { m.SetShaderParameter("normal_tex", set.Normal); m.SetShaderParameter("has_normal", true); }
        if (set.Orm is not null) { m.SetShaderParameter("orm_tex", set.Orm); m.SetShaderParameter("has_orm", true); }
        if (set.Emission is not null) { m.SetShaderParameter("emission_tex", set.Emission); m.SetShaderParameter("has_emission", true); m.SetShaderParameter("emission_strength", set.EmissionStrength); m.SetShaderParameter("emission_boost", _boost); Glowing.Add(m); }
        m.SetShaderParameter("has_albedo", set.Albedo is not null);
        Cache[key] = m;
        return m;
    }

    private static readonly List<ShaderMaterial> Glowing = new();
    private static float _boost = 1f;
    /// <summary>The night lamp level for the materials with an emission map (<see cref="RallyProps.SetLampLevel"/>).</summary>
    public static void SetEmissionBoost(float k) { _boost = k; foreach (var m in Glowing) m.SetShaderParameter("emission_boost", k); }
}

/// <summary>A Blender model merged into one opaque surface (and one blended surface when it has glass), see <see cref="RallyGlb"/>.</summary>
public sealed class FlatModel
{
    public ArrayMesh Body = null!;
    public ArrayMesh? Outline;
    /// <summary>Opaque surface count is 1; the optional second surface is the blended glass / ice / smoke.</summary>
    public bool HasGlass;
    public Aabb Bounds;
    public Vector3? Seat, Exhaust;
    public int Vertices;
    /// <summary>A separate wheel: the hub position in model space and the tyre radius (the mesh is built around the hub, the axle is X).</summary>
    public Vector3 Hub;
    public float Radius;
    public bool Front;
    /// <summary>Wheels split off the body (only when loaded with <c>wheels</c>); the body then has none.</summary>
    public readonly List<FlatModel> Wheels = new();
    /// <summary>Named animated parts split off the model (<see cref="RallyGlb.Load"/> with <c>parts</c>): their meshes are built around their own origin, <see cref="Pivot"/> is where that origin sits in the model.</summary>
    public readonly Dictionary<string, FlatModel> Parts = new();
    public Transform3D Pivot = Transform3D.Identity;
    /// <summary>Surfaces of <see cref="Body"/> that carry their own image-textured material (kept as exported). Surface 0 is the flattened one when <see cref="FlatSurface"/> is 0.</summary>
    public readonly List<int> TexturedSurfaces = new();
    /// <summary>The texture set of each entry of <see cref="TexturedSurfaces"/> (albedo, normal, orm of the shared texture library).</summary>
    public readonly List<TexSet> TexSets = new();
    /// <summary>Index of the flattened vertex-colour surface in <see cref="Body"/>, -1 when every material of the model is textured.</summary>
    public int FlatSurface = 0, GlassSurface = -1;
    public bool Textured => TexturedSurfaces.Count > 0;

    /// <summary>Sets <paramref name="flat"/> (and <paramref name="glass"/>) on the flattened surfaces; textured surfaces keep their own material.</summary>
    public void ApplyMaterials(Material flat, Material? glass, bool kart = false)
    {
        if (FlatSurface >= 0) Body.SurfaceSetMaterial(FlatSurface, flat);
        if (GlassSurface >= 0 && glass is not null) Body.SurfaceSetMaterial(GlassSurface, glass);
        for (int i = 0; i < TexturedSurfaces.Count; i++) Body.SurfaceSetMaterial(TexturedSurfaces[i], RallyTexMats.Get(TexSets[i], kart));
    }
    public Color AverageColor = new(0.8f, 0.85f, 0.9f);
    public Color TopColor = new(0.9f, 0.95f, 1f);
}

/// <summary>
/// Flattens a glb into one mesh: every part is baked into the root's space and every material becomes per-vertex values, so a whole kart,
/// fir tree or cottage is one draw call (two with glass) however many materials the Blender file has:
/// COLOR = linear albedo (alpha: 1 = player-paint body when <c>slot</c>, otherwise the opacity of glass), UV = (roughness, metallic),
/// UV2 = (emission strength, clear coat). The shaders <c>rally_kart</c>, <c>rally_prop</c> and <c>rally_prop_alpha</c> read them back.
/// </summary>
public static class RallyGlb
{
    public const string Dir = "res://assets/minigames/rally/";

    public static bool Exists(string stem) => ResourceLoader.Exists(Dir + stem + ".glb");

    /// <summary>Loads <c>res://assets/minigames/rally/{stem}.glb</c>. <paramref name="kart"/>: SLOT_BODY is marked for the slot colour and glass stays opaque.</summary>
    public static FlatModel? Load(string stem, bool kart = false, bool splitWheels = false, bool flatOnly = false, string[]? parts = null)
    {
        _flatOnly = flatOnly;
        _dumpMats = DumpStem is not null && (DumpStem == stem || DumpStem == "all");
        _partNames = parts is { Length: > 0 } ? new HashSet<string>(parts) : null;
        _partSink = _partNames is null ? null : new Dictionary<string, FlatModel>();
        string path = Dir + stem + ".glb";
        if (!ResourceLoader.Exists(path)) return null;
        PackedScene? scene;
        try { scene = ResourceLoader.Load<PackedScene>(path); }
        catch (Exception e) { Log.Warn("rally", $"glb {stem}: {e.Message}"); return null; }
        if (scene is null) return null;
        var root = scene.Instantiate<Node3D>();
        var opaque = new Builder(); var glass = new Builder(); var outline = new Builder();
        var tex = new Dictionary<string, TexBuilder>();
        Vector3? seat = null, exhaust = null;
        var wheels = splitWheels && kart ? new List<FlatModel>() : null;
        _wheelSink = wheels;
        Walk(root, Transform3D.Identity, opaque, glass, outline, tex, kart, ref seat, ref exhaust);
        if (kart && exhaust is { Z: < 0 })
        {
            // the glb's front is +Z; a kart's is -Z. The exhaust sits at the back: when it is on the -Z side the model turns half round.
            opaque = new Builder(); glass = new Builder(); outline = new Builder(); tex.Clear(); seat = null; exhaust = null; wheels?.Clear();
            Walk(root, new Transform3D(new Basis(Vector3.Up, Mathf.Pi), Vector3.Zero), opaque, glass, outline, tex, kart, ref seat, ref exhaust);
        }
        root.Free();
        _wheelSink = null;
        var m = Finish(opaque, glass, outline, tex, kart, seat, exhaust);
        if (m is not null && wheels is not null) m.Wheels.AddRange(wheels);
        if (_partSink is not null)
        {
            if (m is null && _partSink.Count > 0) m = new FlatModel { Body = new ArrayMesh(), FlatSurface = -1, Bounds = default };   // everything is a part
            if (m is not null) foreach (var (k, v) in _partSink) m.Parts[k] = v;
            _partSink = null; _partNames = null;
        }
        return m;
    }

    [ThreadStatic] private static List<FlatModel>? _wheelSink;
    [ThreadStatic] private static bool _flatOnly;
    private static readonly string? DumpStem = Args.Value("rally-dump-mats");
    [ThreadStatic] private static bool _dumpMats;
    [ThreadStatic] private static HashSet<string>? _partNames;
    [ThreadStatic] private static Dictionary<string, FlatModel>? _partSink;
    [ThreadStatic] private static bool _inPart;
    private static readonly Dictionary<string, Color> AvgCache = new();

    /// <summary>Mean colour of a texture (linear), from a 1x1 mip of its image; cached.</summary>
    private static Color TexAverage(Texture2D? t)
    {
        if (t is null) return Colors.White;
        string key = t.ResourcePath;
        if (key.Length > 0 && AvgCache.TryGetValue(key, out var c)) return c;
        c = new Color(0.6f, 0.6f, 0.6f);
        try
        {
            var img = t.GetImage();
            if (img is not null)
            {
                if (img.IsCompressed()) img.Decompress();
                img.Convert(Image.Format.Rgba8);
                img.Resize(8, 8, Image.Interpolation.Lanczos);
                float r = 0, g = 0, b = 0, w = 0;
                for (int y = 0; y < 8; y++)
                    for (int x = 0; x < 8; x++) { var px = img.GetPixel(x, y); r += px.R * px.A; g += px.G * px.A; b += px.B * px.A; w += px.A; }       // transparent texels (needle cards) do not count
                c = w > 0.01f ? new Color(r / w, g / w, b / w).SrgbToLinear() : img.GetPixel(0, 0).SrgbToLinear();
            }
        }
        catch (Exception) { }
        if (key.Length > 0) AvgCache[key] = c;
        return c;
    }

    private static FlatModel? Finish(Builder opaque, Builder glass, Builder outline, Dictionary<string, TexBuilder> tex, bool kart, Vector3? seat, Vector3? exhaust)
    {
        int texV = 0; foreach (var tb in tex.Values) texV += tb.Count;
        if (opaque.Count + glass.Count + texV == 0) return null;
        var m = new FlatModel { Seat = seat, Exhaust = exhaust, Vertices = opaque.Count + glass.Count + texV };
        m.Body = new ArrayMesh();
        m.FlatSurface = opaque.AddTo(m.Body) ? m.Body.GetSurfaceCount() - 1 : -1;
        if (glass.Count > 0 && glass.AddTo(m.Body)) m.GlassSurface = m.Body.GetSurfaceCount() - 1;
        foreach (var (_, tb) in tex) { tb.AddTo(m.Body); m.TexturedSurfaces.Add(m.Body.GetSurfaceCount() - 1); m.TexSets.Add(tb.Set); }
        m.HasGlass = glass.Count > 0 && !kart;
        if (outline.Count > 0) { m.Outline = new ArrayMesh(); outline.AddTo(m.Outline); }
        m.Bounds = m.Body.GetAabb();
        m.AverageColor = opaque.Average();
        m.TopColor = opaque.TopAverage();
        if (tex.Count > 0)
        {
            // textured parts count into the average colour too (far proxies of textured props)
            float r = 0, g = 0, b = 0, w = 0;
            if (opaque.Count > 0) { r += m.AverageColor.R * opaque.Count; g += m.AverageColor.G * opaque.Count; b += m.AverageColor.B * opaque.Count; w += opaque.Count; }
            foreach (var tb in tex.Values) { var c = tb.AverageTint(); r += c.R * tb.Count; g += c.G * tb.Count; b += c.B * tb.Count; w += tb.Count; }
            if (w > 0) { m.AverageColor = new Color(r / w, g / w, b / w); m.TopColor = m.AverageColor.Lightened(0.15f); }
        }
        return m;
    }

    private static void Walk(Node n, Transform3D parent, Builder opaque, Builder glass, Builder outline, Dictionary<string, TexBuilder> tex, bool kart, ref Vector3? seat, ref Vector3? exhaust)
    {
        var t = parent;
        if (n is Node3D n3) t = parent * n3.Transform;
        string name = n.Name;
        if (_partNames is not null && !_inPart && n is Node3D pn && _partNames.Contains(name))
        {
            // an animated part: its whole subtree becomes its own model around the node's origin
            _inPart = true;
            var po = new Builder(); var pg = new Builder(); var pou = new Builder(); var ptex = new Dictionary<string, TexBuilder>();
            Vector3? ps = null, pe = null;
            Walk(n, pn.Transform.Inverse(), po, pg, pou, ptex, kart, ref ps, ref pe);
            _inPart = false;
            var fm = Finish(po, pg, pou, ptex, kart, null, null);
            if (fm is not null) { fm.Pivot = t; _partSink![name] = fm; }
            return;
        }
        if ((name == "Seat" || name == "DriverSeat") && n is Node3D) seat = t.Origin;
        if (name == "Exhaust" && n is Node3D) exhaust = t.Origin;
        if (n is MeshInstance3D mi && mi.Mesh is { } mesh)
        {
            if (kart && Args.Has("rally-dump-nodes")) Log.Info("rally", $"node {n.Name} at {t.Origin} mesh aabb {mesh.GetAabb()} surfaces {mesh.GetSurfaceCount()}");
            var opaque0 = opaque; var glass0 = glass; var outline0 = outline; var tex0 = tex; var t0 = t;
            bool wheel = kart && _wheelSink is not null && name.StartsWith("Wheel_");
            if (wheel) { opaque = new Builder(); glass = new Builder(); outline = new Builder(); tex = new Dictionary<string, TexBuilder>(); t = new Transform3D(t.Basis, Vector3.Zero); }
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                var mat = mi.GetActiveMaterial(s) as BaseMaterial3D ?? mesh.SurfaceGetMaterial(s) as BaseMaterial3D;
                string mname = mat?.ResourceName ?? "";
                if (_dumpMats) Log.Info("rally", $"mat {name}/{s} '{mname}' tr={mat?.Transparency} a={mat?.AlbedoColor} cull={mat?.CullMode} tex={mat?.AlbedoTexture?.ResourcePath} scissor={mat?.AlphaScissorThreshold} emis={mat?.EmissionEnabled}/{mat?.Emission} rough={mat?.Roughness}");
                bool isOutline = mname == "OUTLINE" || name.EndsWith("_Outline");
                var arr = mesh.SurfaceGetArrays(s);
                if (isOutline) { outline.Add(arr, t, new Color(1, 1, 1, 1), 1, 0, 0, 0); continue; }
                // image-textured materials (the shared PBR library) keep their maps: one surface per texture SET (albedo, normal, orm), the material's own
                // albedo colour baked into the vertex colours, so a 30-material car is a handful of draws instead of 30
                bool cutout = mat is not null && mat.AlbedoTexture is not null && mat.Transparency is BaseMaterial3D.TransparencyEnum.AlphaScissor or BaseMaterial3D.TransparencyEnum.AlphaDepthPrePass or BaseMaterial3D.TransparencyEnum.AlphaHash;
                bool texd = mat is not null && (mat.AlbedoTexture is not null || mat.NormalTexture is not null) && (mat.Transparency == BaseMaterial3D.TransparencyEnum.Disabled || cutout)
                            && !(mat.EmissionEnabled && mat.Emission.Luminance > 0.05f && mat.EmissionTexture is null);      // an emission MAP stays textured (rally_tex: emission_tex)
                if (texd && !_flatOnly)
                {
                    var orm = (mat!.OrmTexture ?? mat.RoughnessTexture) as Texture2D;
                    var emTex = mat.EmissionEnabled ? mat.EmissionTexture as Texture2D : null;
                    string key = $"{(cutout ? "cut|" : "")}{mat.AlbedoTexture?.ResourcePath}|{mat.NormalTexture?.ResourcePath}|{orm?.ResourcePath}|{emTex?.ResourcePath}|{mat.Uv1Scale.X:0.###},{mat.Uv1Scale.Y:0.###}";
                    if (!tex.TryGetValue(key, out var tb))
                    {
                        tex[key] = tb = new TexBuilder { Set = new TexSet { Key = key, Albedo = mat.AlbedoTexture, Normal = mat.NormalTexture, Orm = orm, Emission = emTex, EmissionStrength = emTex is null ? 1f : Math.Clamp(mat.EmissionEnergyMultiplier * mat.Emission.Luminance, 0.2f, 4f), UvScale = new Vector2(mat.Uv1Scale.X, mat.Uv1Scale.Y), UvOffset = new Vector2(mat.Uv1Offset.X, mat.Uv1Offset.Y), Cutout = cutout, Average = TexAverage(mat.AlbedoTexture) } };
                    }
                    var lin = mat.AlbedoColor.SrgbToLinear();
                    bool isBody = kart && mname == "SLOT_BODY";
                    tb.Add(arr, t, new Color(lin.R, lin.G, lin.B, isBody ? 1f : 0f), mat.Roughness, mat.Metallic);
                    continue;
                }
                if (texd && _flatOnly)
                {
                    // far LOD: no maps, the albedo colour times the mean of the texture, in the flat vertex-colour surface
                    var lin = mat!.AlbedoColor.SrgbToLinear(); var avg = TexAverage(mat.AlbedoTexture);
                    bool isBody = kart && mname == "SLOT_BODY";
                    var fc = new Color(lin.R * avg.R, lin.G * avg.G, lin.B * avg.B, isBody ? 1f : 0f);
                    float rr = mat.OrmTexture is null && mat.RoughnessTexture is null ? mat.Roughness : Math.Clamp(mat.Roughness * 0.55f, 0.2f, 1f);
                    opaque.Add(arr, t, isBody ? new Color(1, 1, 1, 1) : fc, rr, Math.Clamp(mat.Metallic * 0.5f, 0f, 1f), 0, 0);
                    continue;
                }
                Describe(mat, mname, out var col, out float rough, out float metal, out float emit, out float coat, out bool blend);
                bool body = kart && mname == "SLOT_BODY";
                if (body) col = new Color(1, 1, 1, 1);
                else if (kart) col.A = 0;                               // kart: alpha 0 = keeps its own colour
                if (blend && kart) { col = new Color(col.R * 0.5f, col.G * 0.55f, col.B * 0.6f, 0); rough = 0.05f; metal = 0.2f; blend = false; }
                (blend ? glass : opaque).Add(arr, t, col, rough, metal, emit, coat);
            }
            if (wheel)
            {
                var wm = Finish(opaque, glass, outline, tex, kart, null, null);
                if (wm is not null)
                {
                    wm.Hub = t0.Origin; var ab = wm.Bounds;
                    wm.Radius = Math.Max(ab.Size.Y, ab.Size.Z) / 2;
                    _wheelSink!.Add(wm);
                }
                opaque = opaque0; glass = glass0; outline = outline0; tex = tex0; t = t0;
            }
        }
        foreach (var c in n.GetChildren()) Walk(c, t, opaque, glass, outline, tex, kart, ref seat, ref exhaust);
    }

    private static void Describe(BaseMaterial3D? mat, string name, out Color col, out float rough, out float metal, out float emit, out float coat, out bool blend)
    {
        if (mat is null) { col = new Color(0.7f, 0.7f, 0.75f, 1); rough = 0.6f; metal = 0; emit = 0; coat = 0; blend = false; return; }
        var a = mat.AlbedoColor;
        col = new Color(a.SrgbToLinear(), a.A);
        rough = mat.Roughness; metal = mat.Metallic;
        emit = 0;
        if (mat.EmissionEnabled)
        {
            var em = mat.Emission;
            float lum = em.R * 0.3f + em.G * 0.59f + em.B * 0.11f;
            if (lum > 0.02f)
            {
                var el = em.SrgbToLinear();
                col = new Color(Math.Max(col.R * 0.25f, el.R), Math.Max(col.G * 0.25f, el.G), Math.Max(col.B * 0.25f, el.B), col.A);
                emit = Math.Clamp(mat.EmissionEnergyMultiplier, 0.6f, 4f);
            }
        }
        coat = mat.ClearcoatEnabled ? Math.Clamp(mat.Clearcoat, 0, 1) : 0;
        blend = mat.Transparency != BaseMaterial3D.TransparencyEnum.Disabled && a.A < 0.97f;
        _ = name;
    }

    private sealed class Builder
    {
        private readonly List<Vector3> _v = new(), _n = new();
        private readonly List<Color> _c = new();
        private readonly List<Vector2> _uv = new(), _uv2 = new();
        private readonly List<int> _i = new();
        public int Count => _v.Count;

        public void Add(Godot.Collections.Array arr, Transform3D t, Color col, float rough, float metal, float emit, float coat)
        {
            var verts = arr[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var norms = arr[(int)Mesh.ArrayType.Normal].VariantType == Variant.Type.PackedVector3Array ? arr[(int)Mesh.ArrayType.Normal].AsVector3Array() : null;
            var idx = arr[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.PackedInt32Array ? arr[(int)Mesh.ArrayType.Index].AsInt32Array() : null;
            int start = _v.Count;
            var nb = t.Basis.Inverse().Transposed();
            for (int k = 0; k < verts.Length; k++)
            {
                _v.Add(t * verts[k]);
                _n.Add(norms is not null ? (nb * norms[k]).Normalized() : Vector3.Up);
                _c.Add(col);
                _uv.Add(new Vector2(rough, metal));
                _uv2.Add(new Vector2(emit, coat));
            }
            if (idx is not null) foreach (int k in idx) _i.Add(start + k);
            else for (int k = 0; k < verts.Length; k++) _i.Add(start + k);
        }

        public Color Average()
        {
            if (_c.Count == 0) return new Color(0.8f, 0.85f, 0.9f);
            float r = 0, g = 0, b = 0;
            foreach (var c in _c) { r += c.R; g += c.G; b += c.B; }
            float k = 1f / _c.Count;
            return new Color(r * k, g * k, b * k);
        }

        /// <summary>Average colour of the vertices that face up (snow caps, tree tops).</summary>
        public Color TopAverage()
        {
            float r = 0, g = 0, b = 0; int n = 0;
            for (int i = 0; i < _c.Count; i++) if (_n[i].Y > 0.6f) { r += _c[i].R; g += _c[i].G; b += _c[i].B; n++; }
            return n == 0 ? Average() : new Color(r / n, g / n, b / n);
        }

        /// <summary>One surface; with <paramref name="second"/> a second (blended) surface is appended.</summary>
        public ArrayMesh Build(Builder? second)
        {
            var mesh = new ArrayMesh();
            AddTo(mesh);
            second?.AddTo(mesh);
            return mesh;
        }

        public bool AddTo(ArrayMesh mesh)
        {
            if (_v.Count == 0) return false;
            var a = new Godot.Collections.Array();
            a.Resize((int)Mesh.ArrayType.Max);
            a[(int)Mesh.ArrayType.Vertex] = _v.ToArray();
            a[(int)Mesh.ArrayType.Normal] = _n.ToArray();
            a[(int)Mesh.ArrayType.Color] = _c.ToArray();
            a[(int)Mesh.ArrayType.TexUV] = _uv.ToArray();
            a[(int)Mesh.ArrayType.TexUV2] = _uv2.ToArray();
            a[(int)Mesh.ArrayType.Index] = _i.ToArray();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, a);
            return true;
        }
    }

    /// <summary>Geometry of one image-textured material, baked into the model space with its UVs and tangents.</summary>
    private sealed class TexBuilder
    {
        public TexSet Set = null!;
        private readonly List<Vector3> _v = new(), _n = new();
        private readonly List<Color> _c = new();
        private readonly List<Vector2> _uv = new(), _uv2 = new();
        private readonly List<float> _tan = new();
        private readonly List<int> _i = new();
        private bool _hasTan = true;
        public int Count => _v.Count;

        /// <summary>Mean of the vertex tints times the texture average: the colour of the whole part seen from far.</summary>
        public Color AverageTint()
        {
            float r = 0, g = 0, b = 0;
            foreach (var c in _c) { r += c.R; g += c.G; b += c.B; }
            float k = _c.Count > 0 ? 1f / _c.Count : 1f;
            return new Color(r * k * Set.Average.R, g * k * Set.Average.G, b * k * Set.Average.B);
        }

        public void Add(Godot.Collections.Array arr, Transform3D t, Color tint, float rough, float metal)
        {
            var verts = arr[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var norms = arr[(int)Mesh.ArrayType.Normal].VariantType == Variant.Type.PackedVector3Array ? arr[(int)Mesh.ArrayType.Normal].AsVector3Array() : null;
            var uvs = arr[(int)Mesh.ArrayType.TexUV].VariantType == Variant.Type.PackedVector2Array ? arr[(int)Mesh.ArrayType.TexUV].AsVector2Array() : null;
            var tans = arr[(int)Mesh.ArrayType.Tangent].VariantType == Variant.Type.PackedFloat32Array ? arr[(int)Mesh.ArrayType.Tangent].AsFloat32Array() : null;
            var idx = arr[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.PackedInt32Array ? arr[(int)Mesh.ArrayType.Index].AsInt32Array() : null;
            if (tans is null || tans.Length != verts.Length * 4) _hasTan = false;
            int start = _v.Count;
            var nb = t.Basis.Inverse().Transposed();
            for (int k = 0; k < verts.Length; k++)
            {
                _v.Add(t * verts[k]);
                _n.Add(norms is not null ? (nb * norms[k]).Normalized() : Vector3.Up);
                var u = uvs is not null ? uvs[k] : Vector2.Zero;
                _uv.Add(new Vector2(u.X * Set.UvScale.X + Set.UvOffset.X, u.Y * Set.UvScale.Y + Set.UvOffset.Y));
                _uv2.Add(new Vector2(rough, metal));
                _c.Add(tint);
                if (tans is not null && tans.Length == verts.Length * 4)
                {
                    var tt = (t.Basis * new Vector3(tans[k * 4], tans[k * 4 + 1], tans[k * 4 + 2])).Normalized();
                    _tan.Add(tt.X); _tan.Add(tt.Y); _tan.Add(tt.Z); _tan.Add(tans[k * 4 + 3]);
                }
                else { _tan.Add(1); _tan.Add(0); _tan.Add(0); _tan.Add(1); }
            }
            if (idx is not null) foreach (int k in idx) _i.Add(start + k);
            else for (int k = 0; k < verts.Length; k++) _i.Add(start + k);
        }

        public void AddTo(ArrayMesh mesh)
        {
            var a = new Godot.Collections.Array();
            a.Resize((int)Mesh.ArrayType.Max);
            a[(int)Mesh.ArrayType.Vertex] = _v.ToArray();
            a[(int)Mesh.ArrayType.Normal] = _n.ToArray();
            a[(int)Mesh.ArrayType.TexUV] = _uv.ToArray();
            a[(int)Mesh.ArrayType.TexUV2] = _uv2.ToArray();
            a[(int)Mesh.ArrayType.Color] = _c.ToArray();
            if (_hasTan) a[(int)Mesh.ArrayType.Tangent] = _tan.ToArray();
            a[(int)Mesh.ArrayType.Index] = _i.ToArray();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, a);
        }
    }
}
