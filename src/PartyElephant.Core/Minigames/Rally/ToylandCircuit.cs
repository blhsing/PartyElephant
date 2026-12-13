namespace PartyElephant.Core.Minigames;

/// <summary>
/// "Toyland Circuit" 玩具國賽道, grey-box: only geometry numbers (no art, no moving obstacles yet). Generated from code with a
/// turtle (straights and arcs, 360° of turning in total) so it closes exactly; the free straight and the spiral radius are solved so the
/// loop ends where it began. Eight sections as in KART_BROADCAST_PLAN §2.4. Deterministic: the same on every call.
/// </summary>
public static class ToylandCircuit
{
    public const string Id = "toyland";
    public const float Spacing = 12f;

    private sealed record Seg(bool IsArc, int Section, float Len, float Radius, float Deg, float W0, float W1, float Y0, float Y1, float Bank0, float Bank1, int Free, string Tag, int N);

    private static Seg St(int sec, float len, float w0, float w1, float y0 = 0, float y1 = 0, float b0 = 0, float b1 = 0, int free = 0, string tag = "", int n = 0) =>
        new(false, sec, len, 0, 0, w0, w1, y0, y1, b0, b1, free, tag, n);

    private static Seg Ar(int sec, float r, float deg, float w0, float w1, float y0 = 0, float y1 = 0, float b0 = 0, float b1 = 0, int free = 0) =>
        new(true, sec, MathF.Abs(deg) * MathF.PI / 180f * r, r, deg, w0, w1, y0, y1, b0, b1, free, "", 0);

    /// <param name="walled">true = the original edges (walls, shoulders, one open edge); false (default) = verges everywhere except the open drop in Avalanche Pass.</param>
    public static RallyTrack Create(bool walled = false)
    {
        // The lap is a stadium: the west leg runs north (sections 1 to 3), the top hairpin is the Frozen Lake (4), the east
        // leg runs south (5 to 7) and the bottom turn is the banked spiral around the Great Tree (8), whose last stretch is
        // the star jump back onto the Gift Wrap Straight. Two numbers are solved so that the loop closes: the length of
        // the Toy Train straight (free = 1) and the radius of the spiral (free = 2).
        var segs = new List<Seg>
        {
            St(0, 110, 22, 22),
            St(0, 36, 22, 13),
            Ar(1, 40, 60, 13, 13),
            Ar(1, 40, -60, 13, 13),
            Ar(2, 60, -30, 14, 14),
            Ar(2, 60, 60, 14, 14),
            Ar(2, 60, -30, 14, 14),
            St(3, 12, 14, 22),
            Ar(3, 44, 180, 22, 22),
            St(3, 12, 22, 14),
            St(4, 24, 14, 14),
            Ar(4, 120, 20, 14, 14),
            Ar(4, 120, -20, 14, 14),
            St(4, 60, 14, 14, free: 1),
            St(5, 36, 14, 14),                       // approach
            St(5, 12, 14, 14, tag: "ramp"),          // ramp (4.1 m lip)
            St(5, 16, 14, 14, tag: "gap", n: 2),   // the ravine (16 m)
            St(5, 24, 14, 14),                       // landing
            Ar(6, 70, 45, 13, 13, 0, 1.5f),
            Ar(6, 70, -45, 13, 13, 1.5f, 3),
            St(6, 24, 13, 14, 3, 3),
            Ar(7, 40, 180, 14, 14, 3, 7, -0.22f, -0.22f, free: 2),
            St(7, 24, 14, 14, 7, 7, -0.22f, 0),
            St(7, 15, 14, 14, 7, 7, tag: "star", n: 2),  // star jump: the road ends, the kart lands on the Gift Wrap Straight
        };

        var (b, rb) = SolveFree(segs);
        segs = segs.Select(s => s.Free == 1 ? s with { Len = b } : s.Free == 2 ? s with { Radius = rb, Len = MathF.Abs(s.Deg) * MathF.PI / 180f * rb } : s).ToList();

        var pts = new List<RallyPoint>();
        var starts = new int[8];
        var segStart = new int[segs.Count];
        float x = 0, z = 0, phi = 0;
        for (int si = 0; si < segs.Count; si++)
        {
            var s = segs[si];
            segStart[si] = pts.Count;
            if (si == 0 || segs[si - 1].Section != s.Section) starts[s.Section] = pts.Count;
            float len = s.Len;
            int n = s.N > 0 ? s.N : Math.Max(1, (int)MathF.Round(len / Spacing));
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                float px, pz;
                if (!s.IsArc)
                {
                    px = x + MathF.Sin(phi) * s.Len * t; pz = z - MathF.Cos(phi) * s.Len * t;
                }
                else
                {
                    var arc = s; float sg = MathF.Sign(arc.Deg), r = arc.Radius * sg;
                    float cx = x + MathF.Cos(phi) * r, cz = z + MathF.Sin(phi) * r;
                    float ph = phi + arc.Deg * MathF.PI / 180f * t;
                    px = cx - MathF.Cos(ph) * r; pz = cz - MathF.Sin(ph) * r;
                }
                pts.Add(new RallyPoint
                {
                    X = px, Z = pz,
                    Y = s.Y0 + (s.Y1 - s.Y0) * t,
                    W = s.W0 + (s.W1 - s.W0) * t,
                    Bank = s.Bank0 + (s.Bank1 - s.Bank0) * t,
                });
            }
            if (!s.IsArc) { x += MathF.Sin(phi) * s.Len; z -= MathF.Cos(phi) * s.Len; }
            else
            {
                var arc = s; float sg = MathF.Sign(arc.Deg), r = arc.Radius * sg;
                float cx = x + MathF.Cos(phi) * r, cz = z + MathF.Sin(phi) * r;
                phi += arc.Deg * MathF.PI / 180f;
                x = cx - MathF.Cos(phi) * r; z = cz - MathF.Sin(phi) * r;
            }
        }
        int N = pts.Count;
        // the star jump: the last two intervals are the gap; the lip is at N-2 and the middle point sits halfway down
        pts[N - 1] = pts[N - 1] with { Y = 3.5f, W = 14f };
        pts[N - 2] = pts[N - 2] with { Y = 7f };

        var ramp0 = segStart[segs.FindIndex(s => s.Tag == "ramp")];
        var gap0 = segStart[segs.FindIndex(s => s.Tag == "gap")];
        float sec(int i) => starts[i];
        var sections = new RallySection[]
        {
            Sec("giftWrap", "禮物包裝直道", "Gift Wrap Straight", sec(0), sec(1), RallySurface.Road, RallyEdge.Wall, RallyEdge.Wall, walled, null),
            Sec("gingerbread", "薑餅村", "Gingerbread Village", sec(1), sec(2), RallySurface.Road, RallyEdge.Wall, RallyEdge.Wall, walled, null),
            Sec("candyCane", "拐杖糖森林", "Candy Cane Forest", sec(2), sec(3), RallySurface.Road, RallyEdge.Wall, RallyEdge.Wall, walled, null),
            Sec("frozenLake", "冰凍湖", "Frozen Lake", sec(3), sec(4), RallySurface.Ice, RallyEdge.Shoulder, RallyEdge.Shoulder, walled, 24f),
            Sec("toyTrain", "玩具火車平交道", "Toy Train Crossing", sec(4), sec(5), RallySurface.Road, RallyEdge.Wall, RallyEdge.Wall, walled, null),
            Sec("skiJump", "跳台滑雪峽谷", "Ski Jump Ravine", sec(5), sec(6), RallySurface.Road, RallyEdge.Wall, RallyEdge.Wall, walled, 14f),
            Sec("avalanche", "雪崩山道", "Avalanche Pass", sec(6), sec(7), RallySurface.Road, RallyEdge.Wall, RallyEdge.Open, walled, 14f),
            Sec("greatTree", "聖誕大樹", "The Great Tree", sec(7), N, RallySurface.Road, RallyEdge.Wall, RallyEdge.Wall, walled, 14f),
        };

        // start line 100 m into the Gift Wrap Straight (the grid, 96 m long, lies behind it)
        float spacing1 = 110f / MathF.Round(110f / Spacing);
        float startU = 100f / spacing1;

        float U(int sectionIndex, float frac) => sections[sectionIndex].U0 + frac * (sections[sectionIndex].U1 - sections[sectionIndex].U0);
        var zones = new List<RallySurfaceZone>
        {
            new() { U0 = U(1, 0.1f), U1 = U(1, 0.3f), Surface = RallySurface.Icing, LatMin = -0.7f, LatMax = 0.1f },
            new() { U0 = U(1, 0.6f), U1 = U(1, 0.8f), Surface = RallySurface.Icing, LatMin = -0.1f, LatMax = 0.7f },
            new() { U0 = U(2, 0.45f), U1 = U(2, 0.55f), Surface = RallySurface.Snow, LatMin = -1f, LatMax = -0.5f },
            new() { U0 = sections[3].U1 - 1.5f, U1 = sections[3].U1 - 1.0f, Surface = RallySurface.Boost, LatMin = -0.3f, LatMax = 0.3f },
            new() { U0 = U(6, 0.0f), U1 = U(6, 0.6f), Surface = RallySurface.Snow, LatMin = -1f, LatMax = -0.65f },
            // a gritted lane across the frozen lake (no patch closes the whole road: validator rule "clear lane")
            new() { U0 = U(3, 0f), U1 = sections[3].U1, Surface = RallySurface.Road, LatMin = 0.3f, LatMax = 0.8f },
        };

        var checkpoints = new[]
        {
            U(1, 0.5f), U(2, 0.0f), U(2, 0.55f), U(3, 0.0f), U(3, 0.55f), U(4, 0.0f), U(4, 0.9f), U(5, 0.0f), U(6, 0.0f), U(6, 0.55f),
            U(7, 0.0f), U(7, 0.5f), startU - 1.5f,
        }.Select(u => new RallyCheckpoint { U = u }).OrderBy(c => c.U).ToArray();

        var respawns = new List<RallyRespawn>();
        float[] respawnU =
        [
            startU, U(1, 0.0f), U(1, 0.5f), U(2, 0.0f), U(2, 0.5f), U(3, 0.0f), U(3, 0.6f), U(4, 0.0f), U(4, 0.8f),
            U(5, 0.0f), U(5, 0f) + 6.5f, U(6, 0.0f), U(6, 0.5f), U(7, 0.0f), U(7, 0.5f),
        ];
        foreach (float u in respawnU) respawns.Add(new RallyRespawn { U = u });

        var boxes = new List<RallyItemBox>();
        foreach (var (sIdx, frac) in new[] { (0, 0.9f), (1, 0.4f), (2, 0.2f), (2, 0.8f), (3, 0.5f), (4, 0.5f), (5, 0.2f), (6, 0.5f), (7, 0.15f) })
            foreach (float lat in new[] { -0.5f, 0f, 0.5f })
                boxes.Add(new RallyItemBox { U = U(sIdx, frac), Lateral = lat });
        boxes.Add(new RallyItemBox { U = U(1, 0.5f), Lateral = 0.9f, Risky = true });

        return new RallyTrack
        {
            Id = Id,
            NameZh = "玩具國賽道",
            NameEn = "Toyland Circuit",
            Points = pts.ToArray(),
            Sections = sections,
            SurfaceZones = zones.ToArray(),
            StartU = startU,
            Grid = new RallyGrid(),
            Checkpoints = checkpoints,
            Respawns = respawns.ToArray(),
            ItemBoxes = boxes.ToArray(),
            Ramps = [new RallyRamp { U0 = ramp0, U1 = ramp0 + 1, Pitch = 0.34f }],
            Gaps = [new RallyGap { U0 = gap0, U1 = gap0 + 2 }, new RallyGap { U0 = N - 2, U1 = N }],
        };
    }

    // walled = the old edges as given; otherwise every wall or shoulder becomes a verge (an open edge stays a drop)
    private static RallySection Sec(string id, string zh, string en, float u0, float u1, RallySurface surf, RallyEdge left, RallyEdge right, bool walled, float? vergeLimit) =>
        new() { Id = id, NameZh = zh, NameEn = en, U0 = u0, U1 = u1, Surface = surf, ShoulderWidth = 7f,
            LeftEdge = walled || left == RallyEdge.Open ? left : RallyEdge.Verge, RightEdge = walled || right == RallyEdge.Open ? right : RallyEdge.Verge,
            VergeLimit = walled ? null : vergeLimit };

    // End position of the turtle for a given length of the free straight and radius of the free arc.
    private static (float X, float Z) End(List<Seg> segs, float b, float rb)
    {
        float x = 0, z = 0, phi = 0;
        foreach (var s0 in segs)
        {
            var s = s0.Free == 1 ? s0 with { Len = b } : s0.Free == 2 ? s0 with { Radius = rb } : s0;
            if (!s.IsArc) { x += MathF.Sin(phi) * s.Len; z -= MathF.Cos(phi) * s.Len; }
            else
            {
                float sg = MathF.Sign(s.Deg), r = s.Radius * sg;
                float cx = x + MathF.Cos(phi) * r, cz = z + MathF.Sin(phi) * r;
                phi += s.Deg * MathF.PI / 180f;
                x = cx - MathF.Cos(phi) * r; z = cz - MathF.Sin(phi) * r;
            }
        }
        return (x, z);
    }

    // The end is linear in both unknowns: solve end(b, rb) = start.
    private static (float B, float Rb) SolveFree(List<Seg> segs)
    {
        var e0 = End(segs, 0, 0);
        var eb = End(segs, 1, 0); var er = End(segs, 0, 1);
        float bx = eb.X - e0.X, bz = eb.Z - e0.Z, rx = er.X - e0.X, rz = er.Z - e0.Z;
        float det = bx * rz - bz * rx;
        float B = (-e0.X * rz + e0.Z * rx) / det, Rb = (-bx * e0.Z + bz * e0.X) / det;
        return (B, Rb);
    }
}
