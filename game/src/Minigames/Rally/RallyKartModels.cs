using System;
using System.Collections.Generic;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>A kart model ready for the TV: one body mesh (slot colour + trim in vertex colours, shader mg_slot) and an optional outline hull.</summary>
public sealed class RallyKartModel
{
    public Mesh Body = null!;
    public Mesh? Outline;
    public Vector3 Seat = new(0, 0.6f, 0.1f), Exhaust = new(0, 0.4f, 1.2f);
    public float HalfWidth = 0.8f, HalfLength = 1.25f;
    public bool FromGlb;
}

/// <summary>
/// The six cars of docs/KART_BROADCAST_PLAN 1.2 for the TV. When <c>res://assets/minigames/rally/car_*.glb</c> (made in Blender,
/// <c>assets-src/rally</c>) imports, each is flattened ONCE into a single mesh: the part called Body (material SLOT_BODY) takes the
/// player's slot colour and pattern (shader mg_slot), the Trim_* parts keep their colours, the inverted-hull outline becomes a
/// second surface; wheels are baked in (they do not spin on the TV). 36 karts are then 72 draw calls, not 1500.
/// A model that is missing or does not load falls back to a primitive kart of the same size.
/// Kart space: forward is -Z, the origin is on the ground at the centre.
/// </summary>
public static class RallyKartModels
{
    /// <summary>Order of <c>RallyCars.All</c> (the <c>car</c> field of a frame).</summary>
    private static readonly string[] Files = ["car_dasher", "car_gingersnap", "car_snowplow", "car_comet_sled", "car_windup", "car_big_stocking"];
    private static readonly RallyKartModel?[] Cache = new RallyKartModel?[6];
    /// <summary>Set false (tests, --rally-primitive-karts) to skip the glb files.</summary>
    public static bool UseGlb = !Args.Has("rally-primitive-karts");

    public static RallyKartModel Get(int car)
    {
        car = Math.Clamp(car, 0, Files.Length - 1);
        if (Cache[car] is { } m) return m;
        RallyKartModel? model = null;
        if (UseGlb)
        {
            try { model = FromGlb(car); }
            catch (Exception e) { Log.Warn("rally", $"car model {Files[car]} failed to load ({e.Message}); using primitives"); }
        }
        if (model is null) Log.Info("rally", $"car {car}: primitive kart");
        return Cache[car] = model ?? Primitive(car);
    }

    // ------------------------------------------------------------------ glb

    private static RallyKartModel? FromGlb(int car)
    {
        string path = $"res://assets/minigames/rally/{Files[car]}.glb";
        if (!ResourceLoader.Exists(path)) return null;
        var scene = ResourceLoader.Load<PackedScene>(path);
        if (scene is null) return null;
        var root = scene.Instantiate<Node3D>();
        var body = new Builder();
        var outline = new Builder();
        Vector3? seat = null, exhaust = null;
        Walk(root, Transform3D.Identity, body, outline, ref seat, ref exhaust);
        root.Free();
        if (body.Count == 0) return null;
        // the glb's front is +Z; ours is -Z. The exhaust sits at the back: if it is on the -Z side the model has to turn round.
        bool turn = exhaust is { Z: < 0 };
        var model = new RallyKartModel
        {
            Body = body.Build(turn),
            Outline = outline.Count > 0 ? outline.Build(turn) : null,
            FromGlb = true,
        };
        if (seat is { } st) model.Seat = turn ? new Vector3(-st.X, st.Y, -st.Z) : st;
        if (exhaust is { } ex) model.Exhaust = turn ? new Vector3(-ex.X, ex.Y, -ex.Z) : ex;
        var aabb = model.Body.GetAabb();
        model.HalfWidth = aabb.Size.X / 2; model.HalfLength = aabb.Size.Z / 2;
        Log.Info("rally", $"car {Files[car]}: {body.Count} vertices, size {aabb.Size.X:0.0} x {aabb.Size.Y:0.0} x {aabb.Size.Z:0.0}, turned={turn}, outline={(model.Outline is null ? 0 : outline.Count)}");
        return model;
    }

    private static void Walk(Node n, Transform3D parent, Builder body, Builder outline, ref Vector3? seat, ref Vector3? exhaust)
    {
        var t = parent;
        if (n is Node3D n3) t = parent * n3.Transform;
        if (n.Name == "Seat" && n is Node3D) seat = t.Origin;
        if (n.Name == "Exhaust" && n is Node3D) exhaust = t.Origin;
        if (n is MeshInstance3D mi && mi.Mesh is { } mesh)
        {
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                var mat = mi.GetActiveMaterial(s) as BaseMaterial3D ?? mesh.SurfaceGetMaterial(s) as BaseMaterial3D;
                string name = mat?.ResourceName ?? "";
                Color albedo = mat?.AlbedoColor ?? Colors.Gray;
                bool isOutline = name == "OUTLINE" || mi.Name.ToString().EndsWith("_Outline");
                bool isBody = name == "SLOT_BODY";
                (isOutline ? outline : body).AddSurface(mesh.SurfaceGetArrays(s), t, isBody ? new Color(1, 1, 1, 1) : new Color(albedo.SrgbToLinear(), 0f), raw: true);
            }
        }
        foreach (var c in n.GetChildren()) Walk(c, t, body, outline, ref seat, ref exhaust);
    }

    private sealed class Builder
    {
        private readonly List<Vector3> _v = new(), _n = new();
        private readonly List<Color> _c = new();
        private readonly List<int> _i = new();
        public int Count => _v.Count;

        /// <summary>Appends a surface; <paramref name="col"/> is stored as given (already linear) when <paramref name="raw"/>.</summary>
        public void AddSurface(Godot.Collections.Array arr, Transform3D t, Color col, bool raw)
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
            }
            if (idx is not null) foreach (int k in idx) _i.Add(start + k);
            else for (int k = 0; k < verts.Length; k++) _i.Add(start + k);
        }

        public ArrayMesh Build(bool turn)
        {
            var v = _v.ToArray(); var n = _n.ToArray();
            var ids = _i.ToArray();
            if (turn)
            {
                // a half turn about Y: (x, y, z) -> (-x, y, -z); the winding is kept (it is a rotation)
                for (int k = 0; k < v.Length; k++) { v[k] = new Vector3(-v[k].X, v[k].Y, -v[k].Z); n[k] = new Vector3(-n[k].X, n[k].Y, -n[k].Z); }
            }
            var a = new Godot.Collections.Array();
            a.Resize((int)Mesh.ArrayType.Max);
            a[(int)Mesh.ArrayType.Vertex] = v;
            a[(int)Mesh.ArrayType.Normal] = n;
            a[(int)Mesh.ArrayType.Color] = _c.ToArray();
            a[(int)Mesh.ArrayType.Index] = ids;
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, a);
            return mesh;
        }
    }

    // ------------------------------------------------------------------ primitives

    private static RallyKartModel Primitive(int car)
    {
        var m = new MgMesh();
        var body = new Color(1, 1, 1, 1);                      // alpha 1 = slot colour (mg_slot)
        Color Trim(string hex) => new(new Color(hex), 0f);     // alpha 0 = keeps its own colour
        var dark = Trim("2A2140"); var gold = Trim("FFC93C"); var cream = Trim("FFF6E5");
        float len = 2.4f, wid = 1.4f, h = 0.5f;
        switch (car)
        {
            case 1: len = 2.1f; wid = 1.3f; break;                       // gingersnap: small biscuit
            case 2: len = 2.7f; wid = 1.7f; h = 0.7f; break;             // snowplow: heavy
            case 3: len = 2.8f; wid = 1.1f; h = 0.4f; break;             // comet sled: long and low
            case 4: len = 2.1f; wid = 1.4f; break;
            case 5: len = 2.5f; wid = 1.7f; h = 0.6f; break;             // big stocking: big wheels
        }
        float wr = car == 5 ? 0.55f : 0.36f;
        m.Box(new Vector3(wid, h, len), new Vector3(0, wr + h / 2, 0), body);
        m.Box(new Vector3(wid * 0.7f, h * 0.9f, len * 0.4f), new Vector3(0, wr + h + h * 0.35f, len * 0.1f), body);
        m.Box(new Vector3(wid * 0.9f, 0.12f, 0.2f), new Vector3(0, wr + 0.2f, -len / 2 - 0.05f), gold);
        m.Box(new Vector3(wid * 0.5f, 0.18f, 0.5f), new Vector3(0, wr + h + 0.05f, len * 0.42f), car == 3 ? Trim("F2364B") : cream);
        if (car == 2) m.Box(new Vector3(wid * 1.15f, 0.7f, 0.25f), new Vector3(0, wr + 0.4f, -len / 2 - 0.2f), gold);
        foreach (float sx in new[] { -1f, 1f })
            foreach (float sz in new[] { -1f, 1f })
                m.Cyl(wr, wr, 0.3f, new Vector3(sx * (wid / 2 + 0.05f), wr, sz * len * 0.33f), dark, 14, new Vector3(0, 0, 90));
        return new RallyKartModel
        {
            Body = m.Build(),
            Seat = new Vector3(0, wr + h + 0.3f, len * 0.1f),
            Exhaust = new Vector3(0, wr + 0.3f, len / 2),
            HalfWidth = wid / 2 + 0.2f, HalfLength = len / 2,
        };
    }
}
