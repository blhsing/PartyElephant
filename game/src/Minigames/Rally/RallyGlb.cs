using System;
using System.Collections.Generic;
using Godot;

namespace PartyElephant.Game.Minigames;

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
    /// <summary>Surfaces of <see cref="Body"/> that carry their own image-textured material (kept as exported). Surface 0 is the flattened one when <see cref="FlatSurface"/> is 0.</summary>
    public readonly List<int> TexturedSurfaces = new();
    /// <summary>Index of the flattened vertex-colour surface in <see cref="Body"/>, -1 when every material of the model is textured.</summary>
    public int FlatSurface = 0, GlassSurface = -1;
    public bool Textured => TexturedSurfaces.Count > 0;

    /// <summary>Sets <paramref name="flat"/> (and <paramref name="glass"/>) on the flattened surfaces; textured surfaces keep their own material.</summary>
    public void ApplyMaterials(Material flat, Material? glass)
    {
        if (FlatSurface >= 0) Body.SurfaceSetMaterial(FlatSurface, flat);
        if (GlassSurface >= 0 && glass is not null) Body.SurfaceSetMaterial(GlassSurface, glass);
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
    public static FlatModel? Load(string stem, bool kart = false, bool splitWheels = false)
    {
        string path = Dir + stem + ".glb";
        if (!ResourceLoader.Exists(path)) return null;
        PackedScene? scene;
        try { scene = ResourceLoader.Load<PackedScene>(path); }
        catch (Exception e) { Log.Warn("rally", $"glb {stem}: {e.Message}"); return null; }
        if (scene is null) return null;
        var root = scene.Instantiate<Node3D>();
        var opaque = new Builder(); var glass = new Builder(); var outline = new Builder();
        var tex = new Dictionary<Material, TexBuilder>();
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
        return m;
    }

    [ThreadStatic] private static List<FlatModel>? _wheelSink;

    private static FlatModel? Finish(Builder opaque, Builder glass, Builder outline, Dictionary<Material, TexBuilder> tex, bool kart, Vector3? seat, Vector3? exhaust)
    {
        int texV = 0; foreach (var tb in tex.Values) texV += tb.Count;
        if (opaque.Count + glass.Count + texV == 0) return null;
        var m = new FlatModel { Seat = seat, Exhaust = exhaust, Vertices = opaque.Count + glass.Count + texV };
        m.Body = new ArrayMesh();
        m.FlatSurface = opaque.AddTo(m.Body) ? m.Body.GetSurfaceCount() - 1 : -1;
        if (glass.Count > 0 && glass.AddTo(m.Body)) m.GlassSurface = m.Body.GetSurfaceCount() - 1;
        foreach (var (mat, tb) in tex) { tb.AddTo(m.Body); m.Body.SurfaceSetMaterial(m.Body.GetSurfaceCount() - 1, mat); m.TexturedSurfaces.Add(m.Body.GetSurfaceCount() - 1); }
        m.HasGlass = glass.Count > 0 && !kart;
        if (outline.Count > 0) { m.Outline = new ArrayMesh(); outline.AddTo(m.Outline); }
        m.Bounds = m.Body.GetAabb();
        m.AverageColor = opaque.Average();
        m.TopColor = opaque.TopAverage();
        return m;
    }

    private static void Walk(Node n, Transform3D parent, Builder opaque, Builder glass, Builder outline, Dictionary<Material, TexBuilder> tex, bool kart, ref Vector3? seat, ref Vector3? exhaust)
    {
        var t = parent;
        if (n is Node3D n3) t = parent * n3.Transform;
        string name = n.Name;
        if (name == "Seat" && n is Node3D) seat = t.Origin;
        if (name == "Exhaust" && n is Node3D) exhaust = t.Origin;
        if (n is MeshInstance3D mi && mi.Mesh is { } mesh)
        {
            if (kart && Args.Has("rally-dump-nodes")) Log.Info("rally", $"node {n.Name} at {t.Origin} mesh aabb {mesh.GetAabb()} surfaces {mesh.GetSurfaceCount()}");
            var opaque0 = opaque; var glass0 = glass; var outline0 = outline; var tex0 = tex; var t0 = t;
            bool wheel = kart && _wheelSink is not null && name.StartsWith("Wheel_");
            if (wheel) { opaque = new Builder(); glass = new Builder(); outline = new Builder(); tex = new Dictionary<Material, TexBuilder>(); t = new Transform3D(t.Basis, Vector3.Zero); }
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                var mat = mi.GetActiveMaterial(s) as BaseMaterial3D ?? mesh.SurfaceGetMaterial(s) as BaseMaterial3D;
                string mname = mat?.ResourceName ?? "";
                bool isOutline = mname == "OUTLINE" || name.EndsWith("_Outline");
                var arr = mesh.SurfaceGetArrays(s);
                if (isOutline) { outline.Add(arr, t, new Color(1, 1, 1, 1), 1, 0, 0, 0); continue; }
                // image-textured materials (photo-scanned PBR sets) keep their maps: one surface per material instead of vertex colours
                if (mat is not null && mname != "SLOT_BODY" && (mat.AlbedoTexture is not null || mat.NormalTexture is not null) && mat.Transparency == BaseMaterial3D.TransparencyEnum.Disabled)
                {
                    if (!tex.TryGetValue(mat, out var tb)) tex[mat] = tb = new TexBuilder();
                    tb.Add(arr, t);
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
        private readonly List<Vector3> _v = new(), _n = new();
        private readonly List<Vector2> _uv = new(), _uv2 = new();
        private readonly List<float> _tan = new();
        private readonly List<int> _i = new();
        private bool _hasTan = true;
        public int Count => _v.Count;

        public void Add(Godot.Collections.Array arr, Transform3D t)
        {
            var verts = arr[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var norms = arr[(int)Mesh.ArrayType.Normal].VariantType == Variant.Type.PackedVector3Array ? arr[(int)Mesh.ArrayType.Normal].AsVector3Array() : null;
            var uvs = arr[(int)Mesh.ArrayType.TexUV].VariantType == Variant.Type.PackedVector2Array ? arr[(int)Mesh.ArrayType.TexUV].AsVector2Array() : null;
            var uvs2 = arr[(int)Mesh.ArrayType.TexUV2].VariantType == Variant.Type.PackedVector2Array ? arr[(int)Mesh.ArrayType.TexUV2].AsVector2Array() : null;
            var tans = arr[(int)Mesh.ArrayType.Tangent].VariantType == Variant.Type.PackedFloat32Array ? arr[(int)Mesh.ArrayType.Tangent].AsFloat32Array() : null;
            var idx = arr[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.PackedInt32Array ? arr[(int)Mesh.ArrayType.Index].AsInt32Array() : null;
            if (tans is null || tans.Length != verts.Length * 4) _hasTan = false;
            int start = _v.Count;
            var nb = t.Basis.Inverse().Transposed();
            for (int k = 0; k < verts.Length; k++)
            {
                _v.Add(t * verts[k]);
                _n.Add(norms is not null ? (nb * norms[k]).Normalized() : Vector3.Up);
                _uv.Add(uvs is not null ? uvs[k] : Vector2.Zero);
                _uv2.Add(uvs2 is not null && uvs2.Length == verts.Length ? uvs2[k] : Vector2.Zero);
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
            if (_hasTan) a[(int)Mesh.ArrayType.Tangent] = _tan.ToArray();
            a[(int)Mesh.ArrayType.Index] = _i.ToArray();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, a);
        }
    }
}
