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
    public static FlatModel? Load(string stem, bool kart = false)
    {
        string path = Dir + stem + ".glb";
        if (!ResourceLoader.Exists(path)) return null;
        PackedScene? scene;
        try { scene = ResourceLoader.Load<PackedScene>(path); }
        catch (Exception e) { Log.Warn("rally", $"glb {stem}: {e.Message}"); return null; }
        if (scene is null) return null;
        var root = scene.Instantiate<Node3D>();
        var opaque = new Builder(); var glass = new Builder(); var outline = new Builder();
        Vector3? seat = null, exhaust = null;
        Walk(root, Transform3D.Identity, opaque, glass, outline, kart, ref seat, ref exhaust);
        if (kart && exhaust is { Z: < 0 })
        {
            // the glb's front is +Z; a kart's is -Z. The exhaust sits at the back: when it is on the -Z side the model turns half round.
            opaque = new Builder(); glass = new Builder(); outline = new Builder(); seat = null; exhaust = null;
            Walk(root, new Transform3D(new Basis(Vector3.Up, Mathf.Pi), Vector3.Zero), opaque, glass, outline, kart, ref seat, ref exhaust);
        }
        root.Free();
        if (opaque.Count + glass.Count == 0) return null;
        var m = new FlatModel { Seat = seat, Exhaust = exhaust, Vertices = opaque.Count + glass.Count };
        m.Body = opaque.Build(glass.Count > 0 ? glass : null);
        m.HasGlass = glass.Count > 0 && !kart;
        if (outline.Count > 0) m.Outline = outline.Build(null);
        m.Bounds = m.Body.GetAabb();
        m.AverageColor = opaque.Average();
        m.TopColor = opaque.TopAverage();
        return m;
    }

    private static void Walk(Node n, Transform3D parent, Builder opaque, Builder glass, Builder outline, bool kart, ref Vector3? seat, ref Vector3? exhaust)
    {
        var t = parent;
        if (n is Node3D n3) t = parent * n3.Transform;
        string name = n.Name;
        if (name == "Seat" && n is Node3D) seat = t.Origin;
        if (name == "Exhaust" && n is Node3D) exhaust = t.Origin;
        if (n is MeshInstance3D mi && mi.Mesh is { } mesh)
        {
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                var mat = mi.GetActiveMaterial(s) as BaseMaterial3D ?? mesh.SurfaceGetMaterial(s) as BaseMaterial3D;
                string mname = mat?.ResourceName ?? "";
                bool isOutline = mname == "OUTLINE" || name.EndsWith("_Outline");
                var arr = mesh.SurfaceGetArrays(s);
                if (isOutline) { outline.Add(arr, t, new Color(1, 1, 1, 1), 1, 0, 0, 0); continue; }
                Describe(mat, mname, out var col, out float rough, out float metal, out float emit, out float coat, out bool blend);
                bool body = kart && mname == "SLOT_BODY";
                if (body) col = new Color(1, 1, 1, 1);
                else if (kart) col.A = 0;                               // kart: alpha 0 = keeps its own colour
                if (blend && kart) { col = new Color(col.R * 0.5f, col.G * 0.55f, col.B * 0.6f, 0); rough = 0.05f; metal = 0.2f; blend = false; }
                (blend ? glass : opaque).Add(arr, t, col, rough, metal, emit, coat);
            }
        }
        foreach (var c in n.GetChildren()) Walk(c, t, opaque, glass, outline, kart, ref seat, ref exhaust);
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

        private void AddTo(ArrayMesh mesh)
        {
            if (_v.Count == 0) return;
            var a = new Godot.Collections.Array();
            a.Resize((int)Mesh.ArrayType.Max);
            a[(int)Mesh.ArrayType.Vertex] = _v.ToArray();
            a[(int)Mesh.ArrayType.Normal] = _n.ToArray();
            a[(int)Mesh.ArrayType.Color] = _c.ToArray();
            a[(int)Mesh.ArrayType.TexUV] = _uv.ToArray();
            a[(int)Mesh.ArrayType.TexUV2] = _uv2.ToArray();
            a[(int)Mesh.ArrayType.Index] = _i.ToArray();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, a);
        }
    }
}
