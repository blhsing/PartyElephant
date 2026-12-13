using System;
using System.Collections.Generic;
using Godot;

namespace PartyElephant.Game.Minigames.Shared;

/// <summary>One wheel of a car model. <see cref="Tyre"/> (tyre + hub trim, vertex alpha 0 = keeps its own colour) and <see cref="Outline"/> are in the wheel's own space:
/// origin on the hub, the axle along X, in the kart's orientation (forward is -Z). Put them under a node at <see cref="Hub"/>; spin the mesh about X
/// (a roll of <c>-distance/Radius</c> turns it forward) and yaw the parent about Y for the front wheels.</summary>
public sealed class KartWheelPart
{
    public string Name = "";
    public bool Front, Left;
    public Vector3 Hub;
    public float Radius = 0.3f, Width = 0.2f;
    public Mesh Tyre = null!;
    public Mesh? Outline;
}

/// <summary>A car split into a body WITHOUT wheels (slot colour in vertex alpha 1, trim alpha 0, same as <see cref="RallyKartModel"/>), its outline hull
/// without wheels, and the four wheels. <see cref="Baked"/> is the flattened model with the wheels baked in, for far-away use (one mesh, no moving parts).</summary>
public sealed class KartWheelModel
{
    public Mesh Body = null!;
    public Mesh? Outline;
    public KartWheelPart[] Wheels = [];
    public RallyKartModel Baked = null!;
    public bool HasWheels => Wheels.Length == 4;
    public Vector3 Seat => Baked.Seat;
    public Vector3 Exhaust => Baked.Exhaust;
    public float HalfWidth => Baked.HalfWidth;
    public float HalfLength => Baked.HalfLength;
    /// <summary>Mean wheel radius (0.3 when there are no wheels).</summary>
    public float Radius { get; internal set; } = 0.3f;
}

/// <summary>
/// Loads <c>res://assets/minigames/rally/car_*.glb</c> with the wheels kept apart (nodes Wheel_FL/FR/RL/RR with their Trim_Hub_* and *_Outline children,
/// Steer_FL/FR pivots; the wheel node's origin is the hub). Generic, so Rally can adopt it later. A glb without the four wheels (or none at all) falls back to
/// the flattened <see cref="RallyKartModels"/> body and <see cref="KartWheelModel.HasWheels"/> is false. Same car order as <c>RallyCars.All</c>.
/// </summary>
public static class KartWheelModels
{
    private static readonly string[] Files = ["car_dasher", "car_gingersnap", "car_snowplow", "car_comet_sled", "car_windup", "car_big_stocking"];
    private static readonly KartWheelModel?[] Cache = new KartWheelModel?[6];

    public static KartWheelModel Get(int car)
    {
        car = Math.Clamp(car, 0, Files.Length - 1);
        if (Cache[car] is { } m) return m;
        var baked = RallyKartModels.Get(car);
        KartWheelModel? model = null;
        if (baked.FromGlb)
        {
            try { model = Split(car, baked); }
            catch (Exception e) { Log.Warn("kart", $"wheel split of {Files[car]} failed ({e.Message}); wheels stay baked"); }
        }
        return Cache[car] = model ?? new KartWheelModel { Body = baked.Body, Outline = baked.Outline, Baked = baked };
    }

    private static KartWheelModel? Split(int car, RallyKartModel baked)
    {
        string path = $"res://assets/minigames/rally/{Files[car]}.glb";
        if (!ResourceLoader.Exists(path)) return null;
        var scene = ResourceLoader.Load<PackedScene>(path);
        if (scene is null) return null;
        var root = scene.Instantiate<Node3D>();
        try
        {
            Vector3? exhaust = null;
            FindExhaust(root, Transform3D.Identity, ref exhaust);
            bool turn = exhaust is { Z: < 0 };                       // the glb's front is +Z, ours is -Z (same rule as RallyKartModels)
            var fix = turn ? new Transform3D(new Basis(Vector3.Up, Mathf.Pi), Vector3.Zero) : Transform3D.Identity;
            var body = new Builder(); var outline = new Builder();
            var wheels = new Dictionary<string, WheelBuild>();
            Walk(root, fix, body, outline, wheels, null);
            if (wheels.Count != 4 || body.Count == 0) return null;
            var parts = new List<KartWheelPart>();
            foreach (var key in new[] { "FL", "FR", "RL", "RR" })
            {
                if (!wheels.TryGetValue(key, out var w) || w.Tyre.Count == 0) return null;
                var tyre = w.Tyre.Build();
                var aabb = tyre.GetAabb();
                parts.Add(new KartWheelPart
                {
                    Name = key, Front = key[0] == 'F', Left = key[1] == 'L', Hub = w.Hub,
                    Radius = Math.Max(aabb.Size.Y, aabb.Size.Z) / 2f, Width = aabb.Size.X,
                    Tyre = tyre, Outline = w.Outline.Count > 0 ? w.Outline.Build() : null,
                });
            }
            float r = 0; foreach (var p in parts) r += p.Radius;
            return new KartWheelModel { Body = body.Build(), Outline = outline.Count > 0 ? outline.Build() : null, Wheels = parts.ToArray(), Baked = baked, Radius = r / 4f };
        }
        finally { root.Free(); }
    }

    private static void FindExhaust(Node n, Transform3D parent, ref Vector3? exhaust)
    {
        var t = n is Node3D n3 ? parent * n3.Transform : parent;
        if (n.Name == "Exhaust" && n is Node3D) exhaust = t.Origin;
        foreach (var c in n.GetChildren()) FindExhaust(c, t, ref exhaust);
    }

    private sealed class WheelBuild { public Vector3 Hub; public Builder Tyre = new(), Outline = new(); }

    private static string? WheelKey(string name)
    {
        if (!name.StartsWith("Wheel_") || name.EndsWith("_Outline") || name.Length != 8) return null;
        string k = name.Substring(6);
        return k is "FL" or "FR" or "RL" or "RR" ? k : null;
    }

    private static void Walk(Node n, Transform3D parent, Builder body, Builder outline, Dictionary<string, WheelBuild> wheels, WheelBuild? inWheel)
    {
        var t = n is Node3D n3 ? parent * n3.Transform : parent;
        if (inWheel is null && n is Node3D && WheelKey(n.Name) is { } key)
        {
            inWheel = new WheelBuild { Hub = t.Origin };
            wheels[key] = inWheel;
        }
        if (n is MeshInstance3D mi && mi.Mesh is { } mesh)
        {
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                var mat = mi.GetActiveMaterial(s) as BaseMaterial3D ?? mesh.SurfaceGetMaterial(s) as BaseMaterial3D;
                string name = mat?.ResourceName ?? "";
                Color albedo = mat?.AlbedoColor ?? Colors.Gray;
                bool isOutline = name == "OUTLINE" || mi.Name.ToString().EndsWith("_Outline");
                bool isBody = name == "SLOT_BODY";
                var col = isBody ? new Color(1, 1, 1, 1) : new Color(albedo.SrgbToLinear(), 0f);
                if (inWheel is not null)
                {
                    var rel = new Transform3D(Basis.Identity, -inWheel.Hub) * t;      // wheel space: origin on the hub, kart orientation
                    (isOutline ? inWheel.Outline : inWheel.Tyre).AddSurface(mesh.SurfaceGetArrays(s), rel, col);
                }
                else (isOutline ? outline : body).AddSurface(mesh.SurfaceGetArrays(s), t, col);
            }
        }
        foreach (var c in n.GetChildren()) Walk(c, t, body, outline, wheels, inWheel);
    }

    private sealed class Builder
    {
        private readonly List<Vector3> _v = new(), _n = new();
        private readonly List<Color> _c = new();
        private readonly List<int> _i = new();
        public int Count => _v.Count;

        public void AddSurface(Godot.Collections.Array arr, Transform3D t, Color col)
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

        public ArrayMesh Build()
        {
            var a = new Godot.Collections.Array();
            a.Resize((int)Mesh.ArrayType.Max);
            a[(int)Mesh.ArrayType.Vertex] = _v.ToArray();
            a[(int)Mesh.ArrayType.Normal] = _n.ToArray();
            a[(int)Mesh.ArrayType.Color] = _c.ToArray();
            a[(int)Mesh.ArrayType.Index] = _i.ToArray();
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, a);
            return mesh;
        }
    }
}
