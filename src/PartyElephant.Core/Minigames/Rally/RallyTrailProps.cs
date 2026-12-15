using System.Runtime.CompilerServices;

namespace PartyElephant.Core.Minigames;

/// <summary>What a trailside prop is: the art (<see cref="RallyTrailProps.Art"/>) and how the sim treats it.</summary>
public enum RallyTrailKind : byte { Log, Stones, Fence, Marker, Reeds }

/// <summary>
/// One prop along an unpaved shortcut (docs/RALLY.md "Loose props"): (X, Y, Z) its ground centre, <see cref="Yaw"/> about +Y in the Godot sense
/// (local +X, the long axis of a log or a fence bay, points along (cos yaw, -sin yaw) in x, z), <see cref="Scale"/> the uniform scale of its art,
/// <see cref="Piece"/> the road piece it lines.
/// </summary>
public readonly record struct RallyTrailProp(RallyTrailKind Kind, float X, float Y, float Z, float Yaw, float Scale, int Piece);

/// <summary>
/// The props that line the unpaved shortcuts (fallen logs and field stones on the dirt lanes, marker poles on the snowmobile run, frozen reeds and
/// stones on the creek banks, split-rail fences on the gravel and dirt lanes), placed in Core so the sim, the TV and the phone use the same spots.
/// The placement is the TV's old one (RallyTrackScene.BuildTrailProps, same random streams), so the scenery did not move: what changed is that a
/// prop on ground a kart can reach is now solid. Logs and stones are loose bodies (<see cref="RallyLooseProps"/>), fences and marker poles fixed
/// solids (<see cref="RallyObstacles"/>), reeds stay soft (a kart drives through them). A mirrored track gets the plain list mirrored.
/// Read-only after construction (thread safe).
/// </summary>
public static class RallyTrailProps
{
    /// <summary>The art (glb under game/assets/minigames/rally) of each kind.</summary>
    public static string Art(RallyTrailKind k) => k switch
    {
        RallyTrailKind.Log => "wk_trail_log", RallyTrailKind.Stones => "wk_trail_stones", RallyTrailKind.Fence => "wk_trail_fence",
        RallyTrailKind.Marker => "wk_trail_marker", _ => "wk_trail_reeds",
    };

    /// <summary>Kinds a kart drives through (soft vegetation): the only props allowed on drivable ground without a collider.</summary>
    public static bool IsSoft(RallyTrailKind k) => k == RallyTrailKind.Reeds;

    /// <summary>Footprint radius (m) the placement keeps clear of the main road, measured from the art (half its larger plan size).</summary>
    private static float PlanRadius(RallyTrailKind k) => k switch
    {
        RallyTrailKind.Log => 2.40f, RallyTrailKind.Stones => 0.91f, RallyTrailKind.Fence => 2.29f, RallyTrailKind.Marker => 0.31f, _ => 0.46f,
    };

    private static readonly ConditionalWeakTable<RallyTrackModel, RallyTrailProp[]> Cache = new();

    /// <summary>The trail props of the track a main-loop model was baked from (cached per model).</summary>
    public static RallyTrailProp[] Of(RallyTrackModel main) => Cache.GetValue(main, Build);

    private static RallyTrailProp[] Build(RallyTrackModel main)
    {
        if (IsMirrored(main.Data.Id))
        {
            var plain = Generate(new RallyTrackModel(main.Data.Mirrored()));
            var m = new RallyTrailProp[plain.Length];
            for (int i = 0; i < plain.Length; i++) { var p = plain[i]; m[i] = p with { X = -p.X, Yaw = MirrorYaw(p.Yaw) }; }
            return m;
        }
        return Generate(main);
    }

    /// <summary>True for a mirrored track's id (an odd number of "-mirror" suffixes: the plain model a mirrored one is built from carries two).</summary>
    public static bool IsMirrored(string id)
    {
        int n = 0;
        while (id.EndsWith("-mirror", StringComparison.Ordinal)) { id = id[..^7]; n++; }
        return n % 2 == 1;
    }

    /// <summary>The yaw of a prop on the mirrored track (x negated): its long axis (cos yaw, -sin yaw) becomes (-cos yaw, -sin yaw).</summary>
    public static float MirrorYaw(float yaw) => RallyTrackModel.Wrap(MathF.PI - yaw);

    private static int SeedOf(string id)
    {
        while (id.EndsWith("-mirror", StringComparison.Ordinal)) id = id[..^7];
        int h = 17;
        foreach (char c in id) h = unchecked(h * 31 + c);
        return h & 0x7FFFFFFF;
    }

    /// <summary>The footprint of a prop as a capsule: half the axis (along its local X) and the radius round it.</summary>
    private static (float Half, float R) Capsule(RallyTrailProp t) => t.Kind switch
    {
        RallyTrailKind.Log => (2.0f * t.Scale, 0.5f * t.Scale),
        RallyTrailKind.Fence => (2.1f * t.Scale, 0.3f * t.Scale),
        RallyTrailKind.Stones => (0.3f * t.Scale, 0.65f * t.Scale),
        _ => (0f, PlanRadius(t.Kind) * t.Scale),
    };

    private static bool Overlap(RallyTrailProp a, RallyTrailProp b)
    {
        var (ha, ra) = Capsule(a); var (hb, rb) = Capsule(b);
        float ax = MathF.Cos(a.Yaw), az = -MathF.Sin(a.Yaw), bx = MathF.Cos(b.Yaw), bz = -MathF.Sin(b.Yaw);
        // closest distance between the two axis segments, sampled finely (a handful of props: no need for the closed form)
        float best = float.MaxValue;
        for (int i = 0; i <= 8; i++)
        {
            float ta = -ha + 2f * ha * i / 8f, px = a.X + ax * ta, pz = a.Z + az * ta;
            float tb = Math.Clamp((px - b.X) * bx + (pz - b.Z) * bz, -hb, hb);
            float dx = px - (b.X + bx * tb), dz = pz - (b.Z + bz * tb);
            best = MathF.Min(best, dx * dx + dz * dz);
        }
        float need = ra + rb + 0.3f;
        return best < need * need;
    }

    private static float UAtS(RallyTrackModel m, float s)
    {
        s = m.WrapS(s);
        int lo = 0, hi = m.Count - 1;
        while (hi - lo > 1) { int mid = (lo + hi) / 2; if (m.S[mid] <= s) lo = mid; else hi = mid; }
        float span = m.S[lo + 1] - m.S[lo];
        float t = span > 1e-6f ? (s - m.S[lo]) / span : 0;
        return m.U[lo] + (m.U[lo + 1] - m.U[lo]) * Math.Clamp(t, 0, 1);
    }

    private static RallyTrailProp[] Generate(RallyTrackModel main)
    {
        var outList = new List<RallyTrailProp>();
        int seed = SeedOf(main.Data.Id);
        foreach (var m in main.Pieces)
        {
            var data = m.Data;
            for (int si = 0; si < data.Sections.Length; si++)
            {
                var sec = data.Sections[si];
                if (sec.Trail == "" || sec.Ceiling > 0) continue;
                float uEnd = m.IsOpen ? data.Points.Length - 1 : data.Points.Length;
                float sA = m.SAtU(sec.U0), sB = m.SAtU(si == data.Sections.Length - 1 ? uEnd : Math.Min(sec.U1, uEnd));
                var rng = new Random(unchecked(seed + m.PieceIndex * 613 + si * 29));
                bool Free(float x, float y, float z, float r)
                {
                    if (m.Parent is null) return true;
                    var tp = main.Project(x, z, -1, y);
                    return !(MathF.Abs(tp.D) < tp.Half + 2.5f + r && MathF.Abs(main.PositionAt(tp.S, tp.D).Y - y) < 4f);
                }
                bool OnJump(float s)
                {
                    float u = UAtS(m, s);
                    foreach (var r in data.Ramps) if (u > r.U0 - 0.3f && u < r.U1 + 0.6f) return true;
                    foreach (var g in data.Gaps) if (u > g.U0 - 0.5f && u < g.U1 + 0.5f) return true;
                    return false;
                }
                void Place(RallyTrailKind kind, float s, int side, float beyond, float yawOff, float scale, bool along)
                {
                    var pl = m.PositionAt(s, 0);
                    float d = side * (pl.Half + beyond);
                    var p = m.PositionAt(s, d);
                    float y = p.Y + ((m.Parent is null ? 0f : 0.035f) - 0.04f);
                    if (!Free(p.X, y, p.Z, PlanRadius(kind) * scale) || OnJump(s)) return;
                    float yaw = along ? MathF.Atan2(-pl.Tz, pl.Tx) : MathF.Atan2(-pl.Tx, -pl.Tz);
                    if (along && side < 0) yaw += MathF.PI;
                    var prop = new RallyTrailProp(kind, p.X, y, p.Z, yaw + yawOff, scale, m.PieceIndex);
                    // a fence bay or a stone cluster never runs through a log or a stone cluster placed before it (the old layout put a fence
                    // through the Sugar lane's log); the random stream is the same either way
                    if (kind is RallyTrailKind.Fence or RallyTrailKind.Stones)
                        foreach (var q in outList)
                            if (q.Piece == prop.Piece && q.Kind is RallyTrailKind.Log or RallyTrailKind.Stones && Overlap(prop, q)) return;
                    outList.Add(prop);
                }
                float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
                switch (sec.Trail)
                {
                    case "dirt":
                        for (float s = sA + R(4f, 10f); s < sB - 3f; s += R(9f, 15f))
                        {
                            int side = rng.Next(2) == 0 ? -1 : 1;
                            double r = rng.NextDouble();
                            if (r < 0.38) Place(RallyTrailKind.Log, s, side, R(1.4f, 2.6f), R(-0.25f, 0.25f), R(0.85f, 1.15f), true);
                            else if (r < 0.75) Place(RallyTrailKind.Stones, s, side, R(0.5f, 1.8f), R(0f, 6.28f), R(0.7f, 1.2f), false);
                            else Place(RallyTrailKind.Stones, s, -side, R(0.6f, 1.6f), R(0f, 6.28f), R(0.5f, 0.8f), false);
                        }
                        // a broken split-rail fence along part of one side, a couple of rails missing
                        {
                            int side = rng.Next(2) == 0 ? -1 : 1;
                            float f0 = sA + (sB - sA) * R(0.15f, 0.35f), f1 = Math.Min(sB - 4f, f0 + R(18f, 30f));
                            for (float s = f0; s < f1; s += 4.1f) if (rng.NextDouble() > 0.15) Place(RallyTrailKind.Fence, s + 2f, side, R(2.6f, 3.1f), R(-0.06f, 0.06f), 1f, true);
                        }
                        break;
                    case "gravel":
                        for (float s = sA + 3f; s < sB - 3f; s += 4.1f) Place(RallyTrailKind.Fence, s + 2f, 1, 2.4f, R(-0.04f, 0.04f), 1f, true);
                        for (float s = sA + R(5f, 10f); s < sB - 3f; s += R(10f, 16f)) Place(RallyTrailKind.Stones, s, -1, R(0.5f, 1.5f), R(0f, 6.28f), R(0.6f, 1.1f), false);
                        break;
                    case "snowmobile":
                        {
                            int side = 1;
                            for (float s = sA + R(6f, 10f); s < sB - 4f; s += R(16f, 21f)) { Place(RallyTrailKind.Marker, s, side, R(0.9f, 1.3f), R(-0.2f, 0.2f), R(0.95f, 1.1f), false); side = -side; }
                            for (float s = sA + R(8f, 14f); s < sB - 4f; s += R(18f, 30f)) Place(RallyTrailKind.Stones, s, rng.Next(2) == 0 ? -1 : 1, R(1.2f, 2.5f), R(0f, 6.28f), R(0.5f, 0.9f), false);
                        }
                        break;
                    case "creek":
                        for (float s = sA + R(1f, 4f); s < sB - 2f; s += R(3.5f, 6.5f))
                            Place(RallyTrailKind.Reeds, s, rng.Next(2) == 0 ? -1 : 1, R(0.2f, 1.6f), R(0f, 6.28f), R(0.8f, 1.3f), false);
                        for (float s = sA + R(4f, 9f); s < sB - 3f; s += R(8f, 14f))
                            Place(RallyTrailKind.Stones, s, rng.Next(2) == 0 ? -1 : 1, R(0.4f, 1.4f), R(0f, 6.28f), R(0.6f, 1.2f), false);
                        break;
                }
            }
        }
        return outList.ToArray();
    }
}
