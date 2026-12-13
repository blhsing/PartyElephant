using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Core.Minigames;
using PartyElephant.Game.Minigames.Shared;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The Snow Globe on the TV: a lit PBR landscape built from the same <see cref="PopArenaModel"/> the sim drives on (terrain heightfield, ledges, bridge,
/// lift, landmarks, dressing, every element animated from the element clock Ck), the glass dome on a walnut mantelpiece with a living room behind it,
/// item boxes, the closing cocoa and the Shake. Partial class: PopTerrain (ground), PopEnvironment (light, dome, room), PopLandmarks (big props, dressing),
/// PopElementsScene (animated elements, boxes), PopZoneFx (cocoa, warning ring, hand), PopArenaModels (procedural stand-ins registered in ModelRegistry).
/// All meshes are on <see cref="PopLayers.World"/>.
/// </summary>
public sealed partial class PopArenaScene
{
    public Node3D Root { get; } = new() { Name = "PopArena" };
    public PopArenaModel Model { get; }
    public float Radius { get; }
    public Godot.Environment Env { get; private set; } = null!;
    public DirectionalLight3D Sun { get; private set; } = null!;
    public Snowfall Snow { get; private set; } = null!;
    public int DrawStats { get; private set; }
    public IReadOnlyList<Vector3> CameraSpots => _spots;
    /// <summary>Every camera solid (landmarks, walls, mound, carousel posts, and the dressing and terrain taller than ~1 m) for ray tests and camera push-out.</summary>
    public IReadOnlyList<OccluderVolume> Occluders => _occ;
    public IReadOnlyList<(string Name, Vector3 Pos)> Landmarks => _landmarks;
    public double BuildMs { get; private set; }

    private readonly Node3D _geo = new() { Name = "Geo" };
    private readonly List<Vector3> _spots = new();
    private readonly List<OccluderVolume> _occ = new();
    private readonly OccluderFade _fade = new();
    private ulong _occLast;
    private readonly List<(string, Vector3)> _landmarks = new();
    private readonly List<Action<PopFrame, double, double>> _updaters = new();
    private readonly int _players;
    private float _shakeAmt;
    private double _clock;

    public PopArenaScene(PopArenaModel model, int players)
    {
        double t0 = Log.Now;
        Model = model; _players = players; Radius = model.Radius;
        PopArenaModels.RegisterAll();
        Root.AddChild(_geo);
        double ts = Log.Now;
        void Stage(string n) { double t = Log.Now; Log.Info("pop", $"  stage {n}: {(t - ts) * 1000:0} ms, mesh nodes so far {DrawStats}"); ts = t; }
        BuildEnvironment(); Stage("environment");
        BuildTerrain(); Stage("terrain");
        BuildLandmarks(); BuildFloorSolids(); Stage("landmarks");
        PlanCameraSpots(); Stage("spots");
        BuildDressing(); Stage("dressing");
        BuildElements(); Stage("elements");
        BuildBoxes(); Stage("boxes"); FreeModelCache();
        RecheckCameraSpots(); Stage("spot recheck");
        BuildZoneFx(); Stage("zone");
        Snow = new Snowfall(Radius > 70 ? 6500 : 4800, 700, 80f) { Layers = PopLayers.World };
        Root.AddChild(Snow);
        BuildMs = (Log.Now - t0) * 1000;
        LogBreakdown();
        Log.Info("pop", $"arena scene for {players} players (radius {Radius:0}): {BuildMs:0} ms, {DrawStats} mesh nodes, {_updaters.Count} animated parts");
    }

    private void LogBreakdown()
    {
        var d = new Dictionary<string, int>();
        foreach (var ch in _geo.GetChildren())
        {
            int c = CountMeshes(ch);
            if (c == 0) continue;
            string k = System.Text.RegularExpressions.Regex.Replace(ch.Name.ToString(), @"[\d_@]+$", "");
            d[k] = d.GetValueOrDefault(k) + c;
        }
        Log.Info("pop", "  mesh nodes by group: " + string.Join(", ", d.OrderByDescending(x => x.Value).Select(x => $"{x.Key}={x.Value}")));
        // surfaces (draws in the colour pass) and shadow-casting surfaces (drawn again per shadow split) by group
        var sd = new Dictionary<string, (int S, int Sh)>();
        void Walk(Node n, string k)
        {
            if (n is GeometryInstance3D g && g.Visible)
            {
                Mesh? m = g is MeshInstance3D mi ? mi.Mesh : g is MultiMeshInstance3D mm ? mm.Multimesh?.Mesh : null;
                int s = m?.GetSurfaceCount() ?? 0;
                var o = sd.GetValueOrDefault(k);
                bool cast = g.CastShadow != GeometryInstance3D.ShadowCastingSetting.Off;
                sd[k] = (o.S + (g.CastShadow == GeometryInstance3D.ShadowCastingSetting.ShadowsOnly ? 0 : s), o.Sh + (cast ? s : 0));
            }
            foreach (var c in n.GetChildren()) Walk(c, k);
        }
        static string Key(Node ch)
        {
            // unnamed holders (Prop() copies) are keyed by their first named descendant
            string nm = ch.Name.ToString();
            for (Node c = ch; nm.StartsWith('@') && c.GetChildCount() > 0;) { c = c.GetChild(0); nm = c.Name.ToString(); }
            return System.Text.RegularExpressions.Regex.Replace(nm, @"[\d_@]+$", "");
        }
        foreach (var ch in _geo.GetChildren()) Walk(ch, Key(ch));
        Log.Info("pop", $"  surfaces (shadow casters) by group, total {sd.Values.Sum(v => v.S)} ({sd.Values.Sum(v => v.Sh)}): " + string.Join(", ", sd.OrderByDescending(x => x.Value.S + 2 * x.Value.Sh).Take(30).Select(x => $"{x.Key}={x.Value.S}({x.Value.Sh})")));
    }

    public void ApplyTo(Camera3D cam)
    {
        cam.Environment = Env;
        cam.Far = Math.Max(cam.Far, HillsEnd + 350f);   // the far mountains (PopBackdrop)
    }

    private static MeshInstance3D Mi(string name, Mesh mesh, Material mat, bool shadow = true) => new()
    {
        Name = name, Mesh = mesh, MaterialOverride = mat,
        CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
        Layers = PopLayers.World,
    };

    private MeshInstance3D AddMi(Node parent, string name, Mesh mesh, Material mat, bool shadow = true)
    {
        var m = Mi(name, mesh, mat, shadow);
        parent.AddChild(m);
        DrawStats++;
        return m;
    }

    private MultiMeshInstance3D AddMulti(Node parent, string name, Mesh mesh, Material? mat, int count, bool shadow = true)
    {
        var mm = Mg.Multi(mesh, count, mat!, name);
        mm.Layers = PopLayers.World;
        mm.CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;
        parent.AddChild(mm);
        DrawStats++;
        return mm;
    }

    // ---- the contract the view calls ----

    public void Update(PopFrame f, double age, double dt)
    {
        _clock = f.Ck;
        foreach (var u in _updaters) u(f, age, dt);
    }

    public Vector3 ElementPos(int index)
    {
        if (index < 0 || index >= Model.Elements.Length) return Vector3.Zero;
        var e = Model.Elements[index];
        return new Vector3(e.X, e.Y + ReliefAt(e.X, e.Z), e.Z);
    }

    public void OnEvent(FrameEvent e, Vector3 worldPos)
    {
        switch (e.K)
        {
            case "plateCrack": if (e.V is { } c) _plateCrack[(int)c < _plateCrack.Length ? (int)c : 0]++; break;
            case "drum": if (e.V is { } d) _drumKick[(int)d] = _clock; break;
            case "pad": if (e.V is { } p) _drumKick[(int)p] = _clock; break;
            case "gift": _giftOpenAt = _clock; _giftPos = worldPos; break;
            case "shake": _shakeAmt = 1f; break;
            case "bang": break;
        }
    }

    private void PlanCameraSpots()
    {
        float R = Radius;
        var cand = new List<Vector3>();
        int n = R > 70 ? 14 : 10;
        for (int i = 0; i < n; i++)
        {
            float a = MathF.Tau * i / n, r = R * 0.82f;
            float x = MathF.Sin(a) * r, z = -MathF.Cos(a) * r;
            cand.Add(new Vector3(x, 7f + (i % 3) * 2.5f + HeightAt(x, z), z));
        }
        int m = 8;
        for (int i = 0; i < m; i++)
        {
            float a = MathF.Tau * (i + 0.5f) / m, r = R * 0.45f;
            float x = MathF.Sin(a) * r, z = -MathF.Cos(a) * r;
            cand.Add(new Vector3(x, 9f + HeightAt(x, z), z));
        }
        cand.Add(new Vector3(0, 16, 12)); cand.Add(new Vector3(-14, 8, 20)); cand.Add(new Vector3(14, 8, -20));
        foreach (var f in Model.Floors)
            if (f.Y >= 4f && f.Support is "terrain" or "rock" or "stack" or "ice") cand.Add(new Vector3(f.X, f.Y + 5.5f, f.Z + 7f));

        // keep spots that are outside every solid, above the ground, and see the centre ring
        var ring = new List<Vector3>();
        float ringR = MathF.Min(14f, R * 0.25f);
        for (int k = 0; k < 6; k++)
        {
            float a = MathF.Tau * k / 6f;
            float x = MathF.Sin(a) * ringR, z = -MathF.Cos(a) * ringR;
            ring.Add(new Vector3(x, HeightAt(x, z) + 1f, z));
        }
        foreach (var c in cand)
        {
            var p = c;
            if (CameraClearance.InsideAny(ToN(p), _occ, 1.5f)) continue;
            if (p.Y < CameraSafeY(p.X, p.Z)) p.Y = CameraSafeY(p.X, p.Z);
            int clear = 0;
            foreach (var q in ring) if (LineClear(p, q) && ConeClear(p, q, 1.2f)) clear++;
            if (clear >= 4) _spots.Add(p);
        }
        int kept = _spots.Count;
        if (kept < 6)
            foreach (var c in cand) if (!_spots.Contains(c)) _spots.Add(PushOut(c, Vector3.Zero, 1.5f));
        Log.Info("pop", $"  camera spots: {kept} of {cand.Count} candidates have a clear view of the centre ring");
    }

    /// <summary>True when (x,z) is inside the near cone of a camera spot: 3 m around it and a 6 m wide corridor toward the arena centre.</summary>
    private bool NearSpot(float x, float z)
    {
        foreach (var s in _spots)
        {
            float dx = x - s.X, dz = z - s.Z;
            if (dx * dx + dz * dz < 9f) return true;
            float len2 = s.X * s.X + s.Z * s.Z;
            if (len2 < 1f) continue;
            float t = Math.Clamp((dx * -s.X + dz * -s.Z) / len2, 0f, 1f);
            float cx = s.X * (1f - t) - x, cz = s.Z * (1f - t) - z;
            if (cx * cx + cz * cz < 9f) return true;
        }
        return false;
    }

    private static System.Numerics.Vector3 ToN(Vector3 v) => new(v.X, v.Y, v.Z);
    private static Vector3 FromN(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);

    // ---- camera support: clearance and occluder fade ----

    /// <summary>The lowest y a camera may have at (x,z): above the terrain, ledges and any solid it is over.</summary>
    public float CameraSafeY(float x, float z) { var p = new Vector3(x, 0, z); return CameraClearance.SafeY(x, z, HeightAt, NearVolumes(p, p, 1.5f), 1.6f); }

    /// <summary>Pushes a camera out of terrain, solids and the dome, then pulls it toward <paramref name="subject"/> until nothing blocks the view.</summary>
    public Vector3 PushOut(Vector3 camPos, Vector3 subject, float radius)
        => FromN(CameraClearance.PushOut(ToN(camPos), ToN(subject), radius, HeightAt, CeilingAt, NearVolumes(camPos, subject, radius + 8f).ToList(), Radius - 1.5f));

    /// <summary>Segment test against the terrain and every solid (landmarks, walls, and the dressing taller than ~1 m: trees, rocks, drifts, shelves).</summary>
    public bool LineClear(Vector3 a, Vector3 b) => CameraClearance.LineClear(ToN(a), ToN(b), HeightAt, NearVolumes(a, b, 0.5f), 1.0f, 0.15f);

    /// <summary>Per frame: fade every prop within ~3 m of a camera or between a camera and a subject (main, inset and split-screen cells together).</summary>
    public void SetOcclusion(IReadOnlyList<Vector3> cams, IReadOnlyList<Vector3> subjects)
    {
        ulong now = Time.GetTicksMsec();
        double dt = _occLast == 0 ? 0.016 : Math.Min(0.1, (now - _occLast) / 1000.0);
        _occLast = now;
        _fade.Update(cams, subjects, dt);
    }
    public int OcclusionFaded => _fade.FadedNodes + _fade.FadedInstances;
}
