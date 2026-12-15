namespace PartyElephant.Core.Minigames;

// Critters: the living obstacles of Jingle Rally (docs/RALLY_TRACK.md "Critters"). Each is an element of the track (placed by u like every
// element, mirrored with it), and everything about it is a pure function of the element clock t (seconds = tick / 60), exactly like the blades
// and icicles: where every being is, what it is doing (idle, telegraph, crossing, resting) and which parts of it can hit a kart. The sim, the
// bots, the TV and the phone (web/play/js/rallycritters.js, a verbatim port) all evaluate these functions, so what is drawn is what hits.

/// <summary>What a critter does to a kart that touches it.</summary>
public enum CritterHarm { None = 0, Spin = 1, Slow = 2, Snow = 3 }

/// <summary>One being of a critter at a moment: position on the ground (world), the way it faces, what it is doing and how far its gait has run.</summary>
/// <param name="State">0 idle or resting, 1 telegraph (about to go: pawing, a wind-up, a drum roll, a roar), 2 active (crossing, rolling, throwing, slamming).</param>
/// <param name="Gait">Distance walked (m) or turned (rad) since the start of the cycle, for leg swing and roll.</param>
/// <param name="Lat">Lateral offset from the road centre (m, + right), <param name="Along"/> metres along the road from the element.</param>
public readonly record struct CritterBeing(float X, float Z, float Heading, int State, float Gait, float Lat, float Along, float Height = 0f);

/// <summary>A part of a critter that hits: a circle in plan, between <see cref="Bottom"/> and <see cref="Top"/> metres above the road, moving at (Vx, Vz).</summary>
/// <param name="B">Which being of the critter (the index <see cref="RallyCritters.Beings"/> writes it at; 1 = the elf's present), -1 when it has none.</param>
public readonly record struct CritterBody(float X, float Z, float R, float Bottom, float Top, CritterHarm Harm, float Vx, float Vz, int B = -1);

/// <summary>The baked numbers of one critter element (on <see cref="RallyElementRt.Critter"/>).</summary>
public sealed class RallyCritter
{
    public RallyElementKind Kind;
    /// <summary>Road centre at the element (world), road height there, tangent and right normal, half width.</summary>
    public float Ox, Oy, Oz, Tx, Tz, Nx, Nz, Half;
    public int Count;
    public float Period, Phase, Warn, Speed, Radius, Slant, Hold, Cover, Amp, Length, BeamHeight, Side, Spacing, Wait;
    /// <summary>Yeti only: the stretch of road (local s) the snow slide covers.</summary>
    public float S0, S1;
    /// <summary>Stable index of the element in the track (seeds the elf's throws).</summary>
    public int Index;

    public (float X, float Z) World(float lat, float along) => (Ox + Nx * lat + Tx * along, Oz + Nz * lat + Tz * along);
}

public static class RallyCritters
{
    /// <summary>Wire names of the critter kinds (the <c>kind</c> of an element in the track file).</summary>
    public static readonly IReadOnlyDictionary<string, RallyElementKind> ByName = new Dictionary<string, RallyElementKind>
    {
        ["reindeerCrossing"] = RallyElementKind.ReindeerCrossing, ["snowmanRoller"] = RallyElementKind.SnowmanRoller,
        ["penguinParade"] = RallyElementKind.PenguinParade, ["pendulumGate"] = RallyElementKind.PendulumGate,
        ["toySoldiers"] = RallyElementKind.ToySoldiers, ["elfThrower"] = RallyElementKind.ElfThrower, ["yeti"] = RallyElementKind.Yeti,
    };

    public static bool IsCritter(RallyElementKind k) => k >= RallyElementKind.ReindeerCrossing && k <= RallyElementKind.Yeti;

    /// <summary>Herds that cross the road (reindeer, penguins, toy soldiers).</summary>
    public static bool IsHerd(RallyElementKind k) => k is RallyElementKind.ReindeerCrossing or RallyElementKind.PenguinParade or RallyElementKind.ToySoldiers;

    /// <summary>The harm of a kind: reindeer, the snowball, the bauble and the elf's present spin a kart out; penguins and toy soldiers slow it
    /// (a bump and a wobble); the yeti's snow slide is deep snow for as long as it lies.</summary>
    public static CritterHarm HarmOf(RallyElementKind k) => k switch
    {
        RallyElementKind.PenguinParade or RallyElementKind.ToySoldiers => CritterHarm.Slow,
        RallyElementKind.Yeti => CritterHarm.Snow,
        _ => CritterHarm.Spin,
    };

    // ---------------------------------------------------------------- numbers per kind

    /// <summary>Radius (m) of one being's hit circle.</summary>
    public static float BeingRadius(RallyElementKind k) => k switch
    {
        RallyElementKind.ReindeerCrossing => 1.25f, RallyElementKind.PenguinParade => 0.7f, RallyElementKind.ToySoldiers => 0.75f, _ => 1f,
    };
    /// <summary>Height (m) of a being (a kart jumping higher passes over).</summary>
    public static float BeingTop(RallyElementKind k) => k switch
    {
        RallyElementKind.ReindeerCrossing => 2.7f, RallyElementKind.PenguinParade => 1.7f, RallyElementKind.ToySoldiers => 2.5f, _ => 2f,
    };
    /// <summary>How far beyond the road edge a herd waits (m).</summary>
    public static float WaitMargin(RallyElementKind k) => k switch
    {
        RallyElementKind.ReindeerCrossing => 5.5f, RallyElementKind.PenguinParade => 3.2f, _ => 3.4f,
    };

    /// <summary>Snowman stands this far outside the road edge (m); its ball starts 2 m outside the edge and rolls until it is 4 m past the far edge.</summary>
    public const float SnowmanOut = 3.5f, BallStartOut = 2f, BallEndOut = 4f;
    /// <summary>The elf stands this far outside the edge (m) and lobs presents onto lanes within 0.7 of the half width; a present hits for 0.35 s after it lands.</summary>
    public const float ElfOut = 3.2f, ElfLane = 0.7f, ElfImpact = 0.35f, ElfHand = 1.6f;
    /// <summary>The yeti stands this far outside the edge (m); the snow slides in over 0.6 s and melts away over 0.8 s.</summary>
    public const float YetiOut = 5.5f, YetiSlide = 0.6f, YetiMelt = 0.8f;
    /// <summary>The bauble gate's posts stand this far outside the edge (m). A bauble whose bottom is this high over the road misses every kart.</summary>
    public const float GatePostOut = 1.8f, KartTop = 1.45f;

    // ---------------------------------------------------------------- building

    /// <summary>Reads the values of a critter element into <paramref name="rt"/>.Critter (called by <see cref="RallyElementRt.Build"/>).</summary>
    internal static void Init(RallyTrackModel m, RallyElementRt rt)
    {
        var e = rt.Data;
        var k = rt.Kind;
        var c0 = m.PositionAt(rt.Smid, 0);
        var c = new RallyCritter
        {
            Kind = k, Index = rt.Index, Ox = c0.X, Oy = c0.Y, Oz = c0.Z, Tx = c0.Tx, Tz = c0.Tz, Nx = -c0.Tz, Nz = c0.Tx, Half = c0.Half,
            Period = e.V("period", DefaultPeriod(k)), Phase = e.V("phase", 0f), Warn = e.V("warn", DefaultWarn(k)),
            Count = (int)MathF.Round(e.V("count", k switch { RallyElementKind.PenguinParade => 5f, RallyElementKind.ToySoldiers => 6f, _ => 3f })),
            Speed = e.V("speed", k switch { RallyElementKind.ReindeerCrossing => 5.5f, RallyElementKind.PenguinParade => 2.4f, RallyElementKind.ToySoldiers => 2.8f, _ => 10f }),
            Radius = e.V("radius", k == RallyElementKind.PendulumGate ? 1.3f : k == RallyElementKind.ElfThrower ? 1.3f : 1.1f),
            Slant = e.V("slant", 0.25f), Hold = e.V("hold", 3.2f), Cover = e.V("cover", 0.55f), Amp = e.V("amp", 0.95f),
            Length = e.V("length", 7.6f), BeamHeight = e.V("height", 9.2f), Side = e.V("side", 1f) >= 0 ? 1f : -1f,
            Spacing = k switch { RallyElementKind.ReindeerCrossing => 3.5f, RallyElementKind.PenguinParade => 1.9f, _ => 2.1f },
            S0 = rt.S0, S1 = rt.S1,
        };
        c.Wait = c.Half + WaitMargin(k);
        rt.Critter = c;
        rt.Reach = k switch
        {
            RallyElementKind.Yeti => (rt.S1 - rt.S0) * 0.5f + 6f,
            RallyElementKind.SnowmanRoller => MathF.Abs(c.Slant) * (2f * c.Half + 6f) + c.Radius + 6f,
            RallyElementKind.ElfThrower => 12f,
            _ => 8f,
        };
    }

    public static float DefaultPeriod(RallyElementKind k) => k switch
    {
        RallyElementKind.ReindeerCrossing => 11f, RallyElementKind.PenguinParade => 17f, RallyElementKind.ToySoldiers => 16f, RallyElementKind.SnowmanRoller => 5.5f,
        RallyElementKind.PendulumGate => 3.6f, RallyElementKind.ElfThrower => 3.4f, RallyElementKind.Yeti => 13f, _ => 8f,
    };
    public static float DefaultWarn(RallyElementKind k) => k switch
    {
        RallyElementKind.SnowmanRoller => 1.3f, RallyElementKind.ElfThrower => 1.25f, RallyElementKind.Yeti => 1.7f, RallyElementKind.PenguinParade => 1.5f, _ => 1.6f,
    };

    // ---------------------------------------------------------------- timeline

    /// <summary>Which cycle (an integer, for the herds' direction and the elf's aim) and the seconds into it at clock t.</summary>
    public static (long N, float T) CycleAt(RallyCritter c, float t)
    {
        float p = MathF.Max(c.Period, 0.2f);
        double x = t / (double)p + c.Phase;
        double n = Math.Floor(x);
        return ((long)n, (float)((x - n) * p));
    }

    /// <summary>Seconds a herd needs from the first step until the last one is as far past the far edge as the leader started before the near one.</summary>
    public static float CrossTime(RallyCritter c) => (2f * c.Wait + (Math.Max(1, c.Count) - 1) * c.Spacing) / MathF.Max(c.Speed, 0.3f);
    /// <summary>Seconds the snowball rolls (from the bank to 4 m past the far edge).</summary>
    public static float RollTime(RallyCritter c) => (2f * c.Half + BallStartOut + BallEndOut) / MathF.Max(c.Speed, 0.3f);

    /// <summary>The phase of the critter as a whole at clock t: 0 idle, 1 telegraph, 2 active, with the seconds into that phase. The broadcast and the
    /// sounds key off this (a roar, a drum roll, the snowman's wind-up).</summary>
    public static int Phase(RallyCritter c, float t, out float into)
    {
        var (_, tc) = CycleAt(c, t);
        into = tc;
        if (c.Kind == RallyElementKind.PendulumGate) return 2;
        if (tc < c.Warn) return 1;
        into = tc - c.Warn;
        float active = c.Kind switch
        {
            RallyElementKind.SnowmanRoller => RollTime(c),
            RallyElementKind.ElfThrower => ElfImpact + 0.3f,
            RallyElementKind.Yeti => YetiSlide + c.Hold + YetiMelt,
            _ => CrossTime(c),
        };
        return into < active ? 2 : 0;
    }

    // ---------------------------------------------------------------- beings (what the TV and the phone draw)

    /// <summary>Number of beings <see cref="Beings"/> writes for this critter.</summary>
    public static int BeingCount(RallyCritter c) => IsHerd(c.Kind) ? Math.Max(1, c.Count) : 1;

    /// <summary>Every being of the critter at clock t (herds: each animal or soldier; the snowman, the elf, the yeti, the gate's bauble: one).</summary>
    public static int Beings(RallyCritter c, float t, Span<CritterBeing> out_)
    {
        var (n, tc) = CycleAt(c, t);
        switch (c.Kind)
        {
            case RallyElementKind.ReindeerCrossing:
            case RallyElementKind.PenguinParade:
            case RallyElementKind.ToySoldiers:
                {
                    // The herd walks as one file: the leader starts at the near side (Wait outside the edge), the others queue behind it further out,
                    // and the file walks until the last one is past the far side, where they rest until the next cycle brings them back (even cycles
                    // cross left to right, odd ones right to left; the file order flips so no being ever jumps).
                    int cnt = Math.Min(out_.Length, Math.Max(1, c.Count));
                    float dir = (n & 1) == 0 ? 1f : -1f;
                    float start = -dir * c.Wait;
                    float total = 2f * c.Wait + (cnt - 1) * c.Spacing;
                    float run = tc < c.Warn ? 0f : MathF.Min((tc - c.Warn) * c.Speed, total);
                    int st = tc < c.Warn ? 1 : run < total ? 2 : 0;
                    float across = MathF.Atan2(c.Nx * dir, -c.Nz * dir);
                    for (int b = 0; b < cnt; b++)
                    {
                        int j = dir > 0 ? b : cnt - 1 - b;                     // place in the file this cycle
                        float lat = start + dir * (run - j * c.Spacing);
                        float along = Stagger(c.Kind, b);
                        // walking: face the way across; telegraph: face it too (pawing, flapping, a drum roll); resting: face back toward the road, a little askew
                        float h = st == 0 ? across + MathF.PI + (b % 2 == 0 ? 0.35f : -0.3f) : across;
                        var (x, z) = c.World(lat, along);
                        out_[b] = new CritterBeing(x, z, h, st, run, lat, along);
                    }
                    return cnt;
                }
            case RallyElementKind.SnowmanRoller:
                {
                    // the snowman on the bank; its ball is the body (Bodies)
                    var (x, z) = c.World(c.Side * (c.Half + SnowmanOut), 0f);
                    float face = MathF.Atan2(-c.Nx * c.Side, c.Nz * c.Side);  // faces across the road
                    int st = Phase(c, t, out float into);
                    out_[0] = new CritterBeing(x, z, face, st, into, c.Side * (c.Half + SnowmanOut), 0f);
                    return 1;
                }
            case RallyElementKind.ElfThrower:
                {
                    var (x, z) = c.World(c.Side * (c.Half + ElfOut), 0f);
                    float face = MathF.Atan2(-c.Nx * c.Side, c.Nz * c.Side);
                    int st = Phase(c, t, out float into);
                    out_[0] = new CritterBeing(x, z, face, st, into, c.Side * (c.Half + ElfOut), 0f, 1.2f);
                    return 1;
                }
            case RallyElementKind.Yeti:
                {
                    var (x, z) = c.World(c.Side * (c.Half + YetiOut), 0f);
                    float face = MathF.Atan2(-c.Nx * c.Side, c.Nz * c.Side);
                    int st = Phase(c, t, out float into);
                    out_[0] = new CritterBeing(x, z, face, st, into, c.Side * (c.Half + YetiOut), 0f, 0.6f);
                    return 1;
                }
            case RallyElementKind.PendulumGate:
                {
                    var (lat, hgt, _) = Bauble(c, t);
                    var (x, z) = c.World(lat, 0f);
                    out_[0] = new CritterBeing(x, z, MathF.Atan2(c.Tx, -c.Tz), 2, PendulumAngle(c, t), lat, 0f, hgt);
                    return 1;
                }
        }
        return 0;
    }

    /// <summary>A herd does not walk in a perfect line: reindeer stagger along the road, penguins and soldiers keep a file.</summary>
    private static float Stagger(RallyElementKind k, int j) => k == RallyElementKind.ReindeerCrossing ? (j % 3 == 0 ? 0f : j % 3 == 1 ? 1.3f : -1.2f) : 0f;

    // ---------------------------------------------------------------- the pendulum

    /// <summary>Swing angle of the bauble (rad, + = toward the right of the road).</summary>
    public static float PendulumAngle(RallyCritter c, float t) => c.Amp * MathF.Sin(MathF.Tau * (t / MathF.Max(c.Period, 0.2f) + c.Phase));

    /// <summary>The bauble's centre: lateral offset (m), height of its centre over the road (m), and its lateral speed (m/s).</summary>
    public static (float Lat, float Height, float VLat) Bauble(RallyCritter c, float t)
    {
        float th = PendulumAngle(c, t);
        float w = MathF.Tau / MathF.Max(c.Period, 0.2f);
        float thDot = c.Amp * w * MathF.Cos(MathF.Tau * (t / MathF.Max(c.Period, 0.2f) + c.Phase));
        return (c.Length * MathF.Sin(th), c.BeamHeight - c.Length * MathF.Cos(th), c.Length * MathF.Cos(th) * thDot);
    }

    // ---------------------------------------------------------------- snowball, present, snow slide

    /// <summary>The snowball while it rolls: lateral offset, metres along the road, how far it has rolled (m). False when there is none.</summary>
    public static bool Snowball(RallyCritter c, float t, out float lat, out float along, out float rolled)
    {
        lat = along = rolled = 0f;
        var (_, tc) = CycleAt(c, t);
        float tau = tc - c.Warn;
        if (tau < 0f || tau > RollTime(c)) return false;
        rolled = tau * c.Speed;
        lat = c.Side * (c.Half + BallStartOut) - c.Side * rolled;
        along = c.Slant * rolled;
        return true;
    }

    /// <summary>Where the elf's present of cycle <paramref name="n"/> lands: lateral offset and metres along the road (seeded by the element and the cycle).</summary>
    public static (float Lat, float Along) ElfTarget(RallyCritter c, long n)
    {
        uint h = unchecked((uint)(c.Index * 2654435761u) ^ (uint)((n + 7) * 40503));
        h ^= h >> 15; h *= 0x2c1b3c6d; h ^= h >> 12; h *= 0x297a2d39; h ^= h >> 15;
        float a = (h & 0xffff) / 65535f, b = ((h >> 16) & 0xffff) / 65535f;
        return ((a * 2f - 1f) * ElfLane * c.Half, (b * 2f - 1f) * 3.5f + 1f);
    }

    /// <summary>The elf's present: <paramref name="f"/> is 0..1 through its flight (state 1), then it lands (state 2: it hits) and sits until it bursts (state 3).
    /// Returns 0 when no present is out. Position = the target (the TV draws the arc from the elf's hand).</summary>
    public static int Present(RallyCritter c, float t, out float lat, out float along, out float f)
    {
        var (n, tc) = CycleAt(c, t);
        (lat, along) = ElfTarget(c, n);
        float fly = MathF.Min(c.Warn, 0.95f);
        if (tc < c.Warn - fly) { f = 0f; return 0; }
        if (tc < c.Warn) { f = 1f - (c.Warn - tc) / fly; return 1; }
        if (tc < c.Warn + ElfImpact) { f = (tc - c.Warn) / ElfImpact; return 2; }
        if (tc < c.Warn + ElfImpact + 0.3f) { f = (tc - c.Warn - ElfImpact) / 0.3f; return 3; }
        f = 0f; return 0;
    }

    /// <summary>The yeti's snow slide: the share of the road width it covers now (0..cover), measured from the yeti's edge.</summary>
    public static float SnowCover(RallyCritter c, float t)
    {
        var (_, tc) = CycleAt(c, t);
        float tau = tc - c.Warn;
        if (tau < 0f) return 0f;
        if (tau < YetiSlide) return c.Cover * tau / YetiSlide;
        if (tau < YetiSlide + c.Hold) return c.Cover;
        if (tau < YetiSlide + c.Hold + YetiMelt) return c.Cover * (1f - (tau - YetiSlide - c.Hold) / YetiMelt);
        return 0f;
    }

    /// <summary>Whether a road point (local s on the element's piece, d metres right) lies under the snow slide now.</summary>
    public static bool InSnow(RallyCritter c, float t, float s, float d, float half)
    {
        if (s < c.S0 || s > c.S1) return false;
        float cov = SnowCover(c, t);
        if (cov <= 0f) return false;
        float inner = c.Side * half * (1f - 2f * cov);                // the slide reaches from the yeti's edge to here
        return c.Side > 0 ? d >= inner : d <= inner;
    }

    // ---------------------------------------------------------------- bodies (what hits)

    /// <summary>The parts of the critter that hit a kart at clock t (the snow slide is not a body: see <see cref="InSnow"/>).</summary>
    public static int Bodies(RallyCritter c, float t, Span<CritterBody> out_)
    {
        int n = 0;
        var harm = HarmOf(c.Kind);
        switch (c.Kind)
        {
            case RallyElementKind.ReindeerCrossing:
            case RallyElementKind.PenguinParade:
            case RallyElementKind.ToySoldiers:
                {
                    Span<CritterBeing> b = stackalloc CritterBeing[Math.Max(1, c.Count)];
                    int cnt = Beings(c, t, b);
                    float r = BeingRadius(c.Kind), top = BeingTop(c.Kind);
                    var (cn, _) = CycleAt(c, t);
                    float dir = (cn & 1) == 0 ? 1f : -1f;
                    for (int j = 0; j < cnt && n < out_.Length; j++)
                    {
                        // a being counts where a kart can reach it: on the road or on the verge beside it
                        if (MathF.Abs(b[j].Lat) > c.Half + 3f) continue;
                        float v = b[j].State == 2 ? c.Speed * dir : 0f;
                        out_[n++] = new CritterBody(b[j].X, b[j].Z, r, 0f, top, harm, c.Nx * v, c.Nz * v, j);
                    }
                    break;
                }
            case RallyElementKind.SnowmanRoller:
                if (Snowball(c, t, out float bl, out float ba, out _) && out_.Length > 0)
                {
                    var (x, z) = c.World(bl, ba);
                    float vl = -c.Side * c.Speed, va = c.Slant * c.Speed;
                    out_[n++] = new CritterBody(x, z, c.Radius, 0f, 2f * c.Radius, harm, c.Nx * vl + c.Tx * va, c.Nz * vl + c.Tz * va, 1);
                }
                break;
            case RallyElementKind.PendulumGate:
                {
                    var (lat, h, vl) = Bauble(c, t);
                    if (h - c.Radius < KartTop && out_.Length > 0)
                    {
                        var (x, z) = c.World(lat, 0f);
                        out_[n++] = new CritterBody(x, z, c.Radius, h - c.Radius, h + c.Radius, harm, c.Nx * vl, c.Nz * vl, 0);
                    }
                    break;
                }
            case RallyElementKind.ElfThrower:
                if (Present(c, t, out float pl, out float pa, out _) == 2 && out_.Length > 0)
                {
                    var (x, z) = c.World(pl, pa);
                    out_[n++] = new CritterBody(x, z, c.Radius, 0f, 2.5f, harm, 0f, 0f, 1);
                }
                break;
        }
        return n;
    }

    /// <summary>Largest number of bodies a critter can have at once.</summary>
    public static int MaxBodies(RallyCritter c) => IsHerd(c.Kind) ? Math.Max(1, c.Count) : 1;

    /// <summary>The ground a critter needs off the road, as circles (x, z, r) in plan: a herd's queue on both banks (where it waits and walks),
    /// the snowman, the elf, the yeti and the gate's posts with room round them. Solid roadside props (<see cref="RallyObstacles"/>) and the TV's
    /// dressing keep out of it, so no being walks through a tree.</summary>
    public static IEnumerable<(float X, float Z, float R)> Footprint(RallyCritter c)
    {
        if (IsHerd(c.Kind))
        {
            float reach = c.Wait + (Math.Max(1, c.Count) - 1) * c.Spacing + 1.5f, r = BeingRadius(c.Kind) + 1.6f + (c.Kind == RallyElementKind.ReindeerCrossing ? 1.3f : 0f);
            for (float lat = c.Half; lat <= reach + 0.01f; lat += 1.5f)
                foreach (int sd in new[] { -1, 1 }) { var (x, z) = c.World(sd * lat, 0f); yield return (x, z, r); }
            yield break;
        }
        switch (c.Kind)
        {
            case RallyElementKind.SnowmanRoller:
                { var (x, z) = c.World(c.Side * (c.Half + SnowmanOut), 0f); yield return (x, z, 3.2f); var (bx, bz) = c.World(c.Side * (c.Half + BallStartOut), 0f); yield return (bx, bz, c.Radius + 1.5f); break; }
            case RallyElementKind.ElfThrower:
                { var (x, z) = c.World(c.Side * (c.Half + ElfOut), 0f); yield return (x, z, 2.6f); break; }
            case RallyElementKind.Yeti:
                { var (x, z) = c.World(c.Side * (c.Half + YetiOut), 0f); yield return (x, z, 4f); break; }
            case RallyElementKind.PendulumGate:
                foreach (int sd in new[] { -1, 1 }) { var (x, z) = c.World(sd * (c.Half + GatePostOut), 0f); yield return (x, z, 2.4f); }
                break;
        }
    }

    // ---------------------------------------------------------------- validation

    /// <summary>Value ranges of the critter kinds (validator rule 23, see docs/RALLY_TRACK.md "Critters").</summary>
    public static void ValidateValues(RallyElementKind kind, RallyElement el, string at, Action<string> err)
    {
        void Rng(string key, float lo, float hi, float def)
        {
            float v = el.V(key, def);
            if (!(v >= lo && v <= hi)) err($"{at}.values.{key}: {v} outside {lo}..{hi}");
        }
        float period = el.V("period", DefaultPeriod(kind)), warn = el.V("warn", DefaultWarn(kind));
        switch (kind)
        {
            case RallyElementKind.ReindeerCrossing: Rng("count", 1, 5, 3); Rng("period", 6, 30, 11); Rng("speed", 2, 9, 5.5f); Rng("warn", 0.8f, 3, 1.6f); break;
            case RallyElementKind.PenguinParade: Rng("count", 2, 8, 5); Rng("period", 8, 40, 17); Rng("speed", 1.2f, 4, 2.4f); Rng("warn", 0.8f, 3, 1.5f); break;
            case RallyElementKind.ToySoldiers: Rng("count", 2, 8, 6); Rng("period", 8, 40, 16); Rng("speed", 1.5f, 5, 2.8f); Rng("warn", 0.8f, 3, 1.6f); break;
            case RallyElementKind.SnowmanRoller:
                Rng("period", 3, 14, 5.5f); Rng("warn", 0.6f, 3, 1.3f); Rng("speed", 5, 16, 10); Rng("radius", 0.8f, 1.6f, 1.1f); Rng("slant", -0.6f, 0.6f, 0.25f);
                if (MathF.Abs(el.V("side", 1f)) < 0.5f) err($"{at}.values.side: 1 (rolls from the right) or -1");
                break;
            case RallyElementKind.PendulumGate:
                {
                    Rng("period", 2.5f, 8, 3.6f); Rng("amp", 0.4f, 1.2f, 0.95f); Rng("length", 4, 9, 7.6f); Rng("height", 7, 12, 9.2f); Rng("radius", 0.8f, 1.8f, 1.3f);
                    float h = el.V("height", 9.2f), l = el.V("length", 7.6f), r = el.V("radius", 1.3f);
                    if (h - l - r < 0.15f) err($"{at}: the bauble scrapes the road (height - length - radius = {h - l - r:F2} m, at least 0.15)");
                    if (h - l * MathF.Cos(el.V("amp", 0.95f)) - r < KartTop) err($"{at}: the bauble never rises over a kart (swing it wider or hang it shorter)");
                    break;
                }
            case RallyElementKind.ElfThrower:
                Rng("period", 2, 10, 3.4f); Rng("warn", 0.8f, 3, 1.25f); Rng("radius", 0.8f, 2, 1.3f);
                if (MathF.Abs(el.V("side", 1f)) < 0.5f) err($"{at}.values.side: 1 (the elf stands on the right) or -1");
                break;
            case RallyElementKind.Yeti:
                Rng("period", 6, 30, 13); Rng("warn", 1, 3, 1.7f); Rng("hold", 1, 8, 3.2f); Rng("cover", 0.2f, 0.7f, 0.55f);
                if (MathF.Abs(el.V("side", 1f)) < 0.5f) err($"{at}.values.side: 1 (the yeti lives on the right) or -1");
                if (period < warn + YetiSlide + el.V("hold", 3.2f) + YetiMelt + 1f) err($"{at}.values.period: at least warn + hold + 2.4 s (the road must clear between slides)");
                break;
        }
        if (kind is RallyElementKind.SnowmanRoller or RallyElementKind.ElfThrower && warn > period - 0.8f) err($"{at}.values.warn: at most period - 0.8 s");
    }

    /// <summary>Checks that need the baked road: a herd has the time to cross and rest, the snowball crosses before the next one, the snow slide leaves a lane.</summary>
    public static void ValidateBaked(RallyTrack t, RallyTrackModel p, RallyElementRt e, string at, Action<string> err)
    {
        var c = e.Critter!;
        if (IsHerd(c.Kind) && c.Period < c.Warn + CrossTime(c) + 1f)
            err($"{at}: the herd needs {c.Warn + CrossTime(c) + 1f:F1} s to gather, cross and rest (period {c.Period:F1} s)");
        if (c.Kind == RallyElementKind.SnowmanRoller && c.Period < c.Warn + RollTime(c) + 0.5f)
            err($"{at}: a snowball rolls for {RollTime(c):F1} s; the period must leave the wind-up and 0.5 s more ({c.Warn + RollTime(c) + 0.5f:F1} s)");
        if (c.Kind == RallyElementKind.Yeti && (1f - c.Cover) * 2f * c.Half < RallyTrackValidator.MinClearLane)
            err($"{at}: the snow slide leaves {(1f - c.Cover) * 2f * c.Half:F1} m of road; leave at least {RallyTrackValidator.MinClearLane:F1} m (lower cover)");
        if (c.Kind == RallyElementKind.PendulumGate && c.Length * MathF.Sin(c.Amp) > c.Half + GatePostOut - c.Radius - 0.2f)
            err($"{at}: the bauble swings into its posts (reach {c.Length * MathF.Sin(c.Amp):F1} m; the posts stand {c.Half + GatePostOut:F1} m out)");
        foreach (var o in p.Elements)
        {
            if (o == e || o.Critter is null) continue;
            if (MathF.Abs(o.Smid - e.Smid) < 30f) { err($"{at}: stands {MathF.Abs(o.Smid - e.Smid):F0} m from critter '{o.Data.Id}' (keep 30 m between them, one puzzle at a time)"); break; }
        }
        foreach (var g in p.Data.Gaps)
        {
            float g0 = p.SAtU(g.U0), g1 = p.SAtU(g.U1);
            if (g1 > e.S0 - 10f && g0 < e.S1 + 10f) { err($"{at}: a critter needs solid road within 10 m (no gap)"); break; }
        }
    }

    /// <summary>The time a critter costs on average (seconds; for the shortcut fairness estimate): a skilled driver times or dodges it.</summary>
    public static float ExpectedCost(RallyElementRt e, bool skilled) => e.Critter is null ? 0f : HarmOf(e.Kind) switch
    {
        CritterHarm.Snow => skilled ? 0.3f : 0.9f,
        CritterHarm.Slow => skilled ? 0.3f : 0.8f,
        _ => skilled ? 0.35f : 0.8f,
    };
}
