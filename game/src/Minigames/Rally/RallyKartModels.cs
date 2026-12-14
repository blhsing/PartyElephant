using System;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>A kart model ready for the TV: one body mesh (slot colour + trim in vertex colours; shader rally_kart for the glb cars, mg_slot for the primitives) and an optional outline hull.</summary>
public sealed class RallyKartModel
{
    public Mesh Body = null!;
    public Mesh? Outline;
    public Vector3 Seat = new(0, 0.6f, 0.1f), Exhaust = new(0, 0.4f, 1.2f);
    public float HalfWidth = 0.8f, HalfLength = 1.25f;
    public bool FromGlb;
    /// <summary>The glb carries image-textured parts: the mesh keeps per-surface materials instead of one override.</summary>
    public bool Textured;
    /// <summary>How far the model reaches below its origin (wheels): the kart is lifted by this much so the tyres rest on the road.</summary>
    public float Lift;
    /// <summary>Near version of the body without its wheels, plus the four wheels as their own meshes (they spin and steer). Null for primitive karts; beyond <see cref="NearRange"/> the full <see cref="Body"/> (wheels baked in) is drawn instead.</summary>
    public Mesh? BodyNear;
    public RallyWheel[] Wheels = [];
    /// <summary>Flat (one-surface) versions of the four wheels for the far body, which then has its wheels removed, so wheels spin at every distance. Empty: the far body has them baked in.</summary>
    public RallyWheel[] FarWheels = [];
    public const float NearRange = 38f;
}

/// <summary>One wheel of a glb kart: a mesh built around its hub (axle along X).</summary>
public sealed class RallyWheel
{
    public Mesh Mesh = null!;
    public Vector3 Hub;
    public float Radius, HalfWidth;
    public bool Front;
}

/// <summary>
/// The six cars of docs/KART_BROADCAST_PLAN 1.2 for the TV. When <c>res://assets/minigames/rally/car_*.glb</c> (made in Blender,
/// <c>assets-src/rally</c>) imports, each is merged ONCE by <see cref="RallyGlb"/> into a single surface that keeps the PBR values of every
/// Blender material per vertex (paint with clear coat, chrome, emissive lamps, dark glass, fixed livery); the part called Body (material
/// SLOT_BODY) takes the player's slot colour and pattern (shader rally_kart), the inverted-hull outline is a second mesh, wheels are baked in the far
/// version (beyond 38 m) and separate meshes in the near one (they spin and steer). 36 karts are then 72 draw calls, not 1500 (23 to 29 materials per car).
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
        var kartMat = Mg.Mat("rally_kart");
        // near: the textured car (one surface per texture set of the shared library) without its wheels, plus the four wheels as their own meshes
        var near = RallyGlb.Load(Files[car], kart: true, splitWheels: true);
        if (near is null) return null;
        // far: the _lod model (or the full one) flattened to vertex colours: one draw call
        var far = RallyGlb.Exists(Files[car] + "_lod") ? RallyGlb.Load(Files[car] + "_lod", kart: true, splitWheels: true, flatOnly: true) : null;
        far ??= RallyGlb.Load(Files[car], kart: true, splitWheels: true, flatOnly: true);
        if (far is null) return null;
        // the far wheels are only split off when both versions give four (otherwise the far body keeps them baked in)
        if (far.Wheels.Count > 0 && (far.Wheels.Count != 4 || near.Wheels.Count != 4))
        {
            far = (RallyGlb.Exists(Files[car] + "_lod") ? RallyGlb.Load(Files[car] + "_lod", kart: true, flatOnly: true) : null) ?? RallyGlb.Load(Files[car], kart: true, flatOnly: true);
            if (far is null) return null;
        }
        far.ApplyMaterials(kartMat, null, kart: true);
        var model = new RallyKartModel { Body = far.Body, Outline = near.Outline ?? far.Outline, FromGlb = true, Textured = false };
        if (near.Seat is { } st) model.Seat = st;
        if (near.Exhaust is { } ex) model.Exhaust = ex;
        if (near.Wheels.Count == 4)
        {
            near.ApplyMaterials(kartMat, null, kart: true);
            model.BodyNear = near.Body;
            var ws = new RallyWheel[4];
            for (int i = 0; i < 4; i++)
            {
                var w = near.Wheels[i];
                w.ApplyMaterials(kartMat, null, kart: true);
                ws[i] = new RallyWheel { Mesh = w.Body, Hub = w.Hub, Radius = Math.Max(0.15f, w.Radius), HalfWidth = KartFit.SideReach(w.Bounds.Position.X, w.Bounds.End.X), Front = w.Hub.Z < 0 };
            }
            model.Wheels = ws;
            if (far.Wheels.Count == 4)
            {
                var fw = new RallyWheel[4];
                for (int i = 0; i < 4; i++)
                {
                    var w = far.Wheels[i];
                    w.ApplyMaterials(kartMat, null, kart: true);
                    fw[i] = new RallyWheel { Mesh = w.Body, Hub = w.Hub, Radius = Math.Max(0.15f, w.Radius), HalfWidth = KartFit.SideReach(w.Bounds.Position.X, w.Bounds.End.X), Front = w.Hub.Z < 0 };
                }
                model.FarWheels = fw;
            }
        }
        var aabb = far.Bounds;
        model.HalfWidth = aabb.Size.X / 2; model.HalfLength = aabb.Size.Z / 2;
        model.Lift = Math.Max(0f, -aabb.Position.Y - 0.05f);
        Log.Info("rally", $"car {Files[car]}: near {near.Vertices} vertices in {near.Body.GetSurfaceCount()} surfaces + {near.Wheels.Count} wheels, far {far.Vertices} vertices + {model.FarWheels.Length} wheels, size {aabb.Size.X:0.0} x {aabb.Size.Y:0.0} x {aabb.Size.Z:0.0}, seat {model.Seat}");
        return model;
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
