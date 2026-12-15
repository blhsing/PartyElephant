namespace PartyElephant.Core.Minigames;

/// <summary>The element kinds the simulation acts on (docs/RALLY_TRACK.md "Elements"). The wire name is the camelCase text in the track file.</summary>
public enum RallyElementKind
{
    LaunchPad, BoostRing, Conveyor, RotatingDisc, MovingPlatform, Drawbridge, Trapdoor, SpinBlade, SwingArm, SnowballCannon, Icicle, GiftBox, BoostStrip, SlowStrip,
    // critters (RallyCritters.cs): keep them last and together (IsCritter tests the range)
    ReindeerCrossing, SnowmanRoller, PenguinParade, PendulumGate, ToySoldiers, ElfThrower, Yeti,
}

public static class RallyElementKinds
{
    public static readonly IReadOnlyDictionary<string, RallyElementKind> ByName = new Dictionary<string, RallyElementKind>
    {
        ["launchPad"] = RallyElementKind.LaunchPad, ["boostRing"] = RallyElementKind.BoostRing, ["conveyor"] = RallyElementKind.Conveyor,
        ["rotatingDisc"] = RallyElementKind.RotatingDisc, ["movingPlatform"] = RallyElementKind.MovingPlatform,
        ["drawbridge"] = RallyElementKind.Drawbridge, ["trapdoor"] = RallyElementKind.Trapdoor, ["spinBlade"] = RallyElementKind.SpinBlade,
        ["swingArm"] = RallyElementKind.SwingArm, ["snowballCannon"] = RallyElementKind.SnowballCannon, ["icicle"] = RallyElementKind.Icicle,
        ["giftBox"] = RallyElementKind.GiftBox, ["boostStrip"] = RallyElementKind.BoostStrip, ["slowStrip"] = RallyElementKind.SlowStrip,
    }.Concat(RallyCritters.ByName).ToDictionary(kv => kv.Key, kv => kv.Value);

    /// <summary>Kinds that span a stretch of road (u0 &lt; u1); the others sit at u0.</summary>
    public static bool IsZone(RallyElementKind k) => k is RallyElementKind.LaunchPad or RallyElementKind.Conveyor or RallyElementKind.MovingPlatform
        or RallyElementKind.Drawbridge or RallyElementKind.Trapdoor or RallyElementKind.BoostStrip or RallyElementKind.SlowStrip or RallyElementKind.Yeti;

    /// <summary>Kinds whose ground comes and goes (the kart needs the time to know whether there is road).</summary>
    public static bool IsTimedGround(RallyElementKind k) => k is RallyElementKind.MovingPlatform or RallyElementKind.Drawbridge or RallyElementKind.Trapdoor;

    /// <summary>Kinds that hurt a kart that touches them (spin out and slow down).</summary>
    public static bool IsHazard(RallyElementKind k) => k is RallyElementKind.SpinBlade or RallyElementKind.SwingArm or RallyElementKind.SnowballCannon or RallyElementKind.Icicle
        || RallyCritters.IsCritter(k);
}

/// <summary>
/// An element baked onto a road piece: positions, typed numbers and the deterministic motion. Every moving thing is a pure function of the
/// clock <c>t</c> (seconds = tick / 60), so the TV and the phone can animate it from the track data and the frame time without any state.
/// </summary>
public sealed class RallyElementRt
{
    public RallyElement Data = null!;
    public RallyElementKind Kind;
    /// <summary>Index in <see cref="RallyTrack.Elements"/> (stable; seeds the gift box outcomes).</summary>
    public int Index;
    public bool IsZone;
    public float S0, S1, Smid;
    public float CenterX, CenterY, CenterZ, Tx, Tz, Half, LatMin, LatMax, LatMid;
    /// <summary>Heading of the road at the element (0 = north, clockwise).</summary>
    public float Heading;
    /// <summary>How far along the road (m, each way from <see cref="Smid"/>) the element can touch a kart; others are skipped quickly.</summary>
    public float Reach;
    public float Mult = 1f, Dir = 1f;
    public float Period, Phase, Radius, Length, Omega, Amp, Speed, Cross, Down, Open, Warn, Life, Strength, Vy, Height, Clear, BaseAngle, Side, Thick, Seconds;
    public int Arms;
    /// <summary>The baked numbers of a critter kind (null for the other kinds), see <see cref="RallyCritters"/>.</summary>
    public RallyCritter? Critter;

    public const float KartR = JingleRally.KartRadius;

    public static float Cycle(float t, float period, float phase)
    {
        float x = t / MathF.Max(period, 0.05f) + phase;
        return x - MathF.Floor(x);
    }

    // ----- timed ground -----

    /// <summary>Drawbridge: true while the deck lies flat (a kart can cross).</summary>
    public bool DeckDown(float t) => Cycle(t, Period, Phase) < Down;
    /// <summary>Seconds until the drawbridge lifts (0 when it is up or already lifting). For the warning lights.</summary>
    public float DeckLiftsIn(float t)
    {
        float c = Cycle(t, Period, Phase);
        return c < Down ? (Down - c) * Period : 0f;
    }
    /// <summary>Seconds until the deck is down again (0 when it is down).</summary>
    public float DeckDownIn(float t)
    {
        float c = Cycle(t, Period, Phase);
        return c < Down ? 0f : (1f - c) * Period;
    }
    /// <summary>Trapdoor: true while the floor is open (no ground).</summary>
    public bool TrapOpen(float t) => Cycle(t, Period, Phase) < Open;
    /// <summary>Seconds until the trapdoor opens (0 when it is open already).</summary>
    public float TrapOpensIn(float t)
    {
        float c = Cycle(t, Period, Phase);
        return c < Open ? 0f : (1f - c) * Period;
    }
    /// <summary>Moving platform: centre (local road s) at time t.</summary>
    public float PlatformCentre(float t) => Smid + (S1 - S0 - Length) * 0.5f * MathF.Sin(MathF.Tau * (t / MathF.Max(Period, 0.05f) + Phase));
    public float PlatformVelocity(float t) => (S1 - S0 - Length) * 0.5f * MathF.Tau / MathF.Max(Period, 0.05f) * MathF.Cos(MathF.Tau * (t / MathF.Max(Period, 0.05f) + Phase));

    // ----- blades and arms -----

    /// <summary>Angle of the first arm relative to the road direction (clockwise positive) at time t.</summary>
    public float ArmAngle(float t) => Kind == RallyElementKind.SwingArm
        ? BaseAngle + Amp * MathF.Sin(MathF.Tau * (t / MathF.Max(Period, 0.05f) + Phase))
        : BaseAngle + Omega * t + MathF.Tau * Phase;

    /// <summary>World end point of arm <paramref name="arm"/> at time t.</summary>
    public (float X, float Z) ArmEnd(float t, int arm)
    {
        float a = Heading + ArmAngle(t) + arm * MathF.Tau / MathF.Max(1, Arms);
        return (CenterX + MathF.Sin(a) * Length, CenterZ - MathF.Cos(a) * Length);
    }

    /// <summary>Radius (m) of an arm's solid capsule, the size it is drawn at: a candy cane (spinBlade) of radius 0.55 x thick with a 0.75 x thick
    /// tip ball, Santa's sleeve (swingArm) of radius 0.62 to 0.9 x thick with a mitten.</summary>
    public float ArmRadius => Kind == RallyElementKind.SwingArm ? Thick * 0.85f : Thick * 0.6f;
    /// <summary>Length (m) of an arm's solid capsule axis from the hub: the cane's hook or the mitten's fingers past <see cref="Length"/>.</summary>
    public float ArmLength => Kind == RallyElementKind.SwingArm ? Length + 0.25f : Length + Thick * 1.2f;
    /// <summary>Hub post: the static part at the centre (radius m), solid like a trunk (<see cref="RallyObstacles"/>).</summary>
    public float PostRadius => Thick + 0.5f;
    /// <summary>Turn rate of the arms (rad/s, clockwise positive) at time t.</summary>
    public float ArmRate(float t) => Kind == RallyElementKind.SwingArm
        ? Amp * MathF.Tau / MathF.Max(Period, 0.05f) * MathF.Cos(MathF.Tau * (t / MathF.Max(Period, 0.05f) + Phase))
        : Omega;

    /// <summary>True when a kart centre at (x,z) touches an arm (spinBlade, swingArm).</summary>
    public bool ArmHits(float t, float x, float z)
    {
        float reach = Thick + KartR;
        for (int a = 0; a < Arms; a++)
        {
            var (ex, ez) = ArmEnd(t, a);
            if (DistPointSegment(x, z, CenterX, CenterZ, ex, ez) < reach) return true;
        }
        return false;
    }

    // ----- cannon, icicle -----

    /// <summary>Muzzle of a snowball cannon (world) and the unit flight direction (across the road).</summary>
    public (float X, float Z, float Dx, float Dz) Muzzle()
    {
        float nx = -Tz, nz = Tx;     // right of the road direction
        float off = Half + 1.6f;
        return (CenterX + nx * Side * off, CenterZ + nz * Side * off, -nx * Side, -nz * Side);
    }

    /// <summary>The snowball in flight at time t (world position), if there is one.</summary>
    public bool Ball(float t, out float x, out float z, out float age)
    {
        x = z = age = 0;
        float p = MathF.Max(Period, 0.2f);
        float rel = t - Phase * p;
        if (rel < 0) return false;
        float n = MathF.Floor(rel / p);
        age = rel - n * p;
        if (age > Life) return false;
        var (mx, mz, dx, dz) = Muzzle();
        x = mx + dx * Speed * age; z = mz + dz * Speed * age;
        return true;
    }

    /// <summary>Icicle phase: 0 idle, 1 warning (the shadow grows, <paramref name="f"/> 0..1), 2 falling (hits).</summary>
    public int IcicleState(float t, out float f)
    {
        float ts = Cycle(t, Period, Phase) * Period;
        if (ts < Warn) { f = ts / MathF.Max(Warn, 0.05f); return 1; }
        if (ts < Warn + 0.3f) { f = (ts - Warn) / 0.3f; return 2; }
        f = 0; return 0;
    }

    public static float DistPointSegment(float px, float pz, float ax, float az, float bx, float bz)
    {
        float dx = bx - ax, dz = bz - az, l2 = dx * dx + dz * dz;
        float t = l2 > 1e-9f ? Math.Clamp(((px - ax) * dx + (pz - az) * dz) / l2, 0f, 1f) : 0f;
        float qx = ax + dx * t - px, qz = az + dz * t - pz;
        return MathF.Sqrt(qx * qx + qz * qz);
    }

    /// <summary>Whether the world point is in a disc/circle of this element (plan view).</summary>
    public bool InCircle(float x, float z, float radius)
    {
        float dx = x - CenterX, dz = z - CenterZ;
        return dx * dx + dz * dz <= radius * radius;
    }

    /// <summary>Surface velocity of a rotating disc at (x,z) in m/s (world), clockwise seen from above when <c>omega</c> is positive.</summary>
    public (float Vx, float Vz) DiscVelocity(float x, float z) => (-(z - CenterZ) * Omega, (x - CenterX) * Omega);

    /// <summary>Builds the runtime record on piece <paramref name="m"/> (arrays must be complete).</summary>
    internal static RallyElementRt Build(RallyTrackModel m, RallyElement e, int index)
    {
        var kind = RallyElementKinds.ByName[e.Kind];
        var rt = new RallyElementRt { Data = e, Kind = kind, Index = index, IsZone = RallyElementKinds.IsZone(kind) };
        float u1 = rt.IsZone ? e.U1 : e.U0;
        rt.S0 = m.SAtU(e.U0); rt.S1 = rt.IsZone ? m.SAtU(u1) : rt.S0; rt.Smid = (rt.S0 + rt.S1) * 0.5f;
        rt.LatMin = e.LatMin; rt.LatMax = e.LatMax; rt.LatMid = (e.LatMin + e.LatMax) * 0.5f;
        var pl = m.PositionAt(rt.Smid, 0);
        rt.Half = pl.Half; rt.Tx = pl.Tx; rt.Tz = pl.Tz; rt.Heading = MathF.Atan2(pl.Tx, -pl.Tz);
        var pc = m.PositionAt(rt.Smid, rt.LatMid * pl.Half);
        rt.CenterX = pc.X; rt.CenterY = pc.Y; rt.CenterZ = pc.Z;
        rt.Period = e.V("period", 3f); rt.Phase = e.V("phase", 0f);
        rt.Radius = e.V("radius", kind switch { RallyElementKind.GiftBox => 1.3f, RallyElementKind.Icicle => 2.2f, RallyElementKind.RotatingDisc => 7f, RallyElementKind.BoostRing => 3f, RallyElementKind.SnowballCannon => 0.9f, _ => 3f });
        rt.Length = e.V("length", kind switch { RallyElementKind.MovingPlatform => 10f, _ => 5f });
        rt.Omega = e.V("omega", kind == RallyElementKind.RotatingDisc ? 0.5f : 2.2f);
        rt.Amp = e.V("amp", 1f);
        rt.Speed = e.V("speed", kind == RallyElementKind.SnowballCannon ? 16f : 6f);
        rt.Cross = e.V("cross", 0f);
        rt.Down = e.V("down", 0.6f); rt.Open = e.V("open", 0.35f); rt.Warn = e.V("warn", kind == RallyElementKind.Icicle ? 1.2f : 1f);
        rt.Life = e.V("life", 1.6f);
        rt.Strength = e.V("boost", kind == RallyElementKind.LaunchPad ? 0.5f : 0.9f);
        rt.Seconds = e.V("boostSec", kind == RallyElementKind.BoostRing ? 1.2f : 0.8f);
        rt.Vy = e.V("vy", 18f); rt.Height = e.V("height", 3f); rt.Clear = e.V("clear", 1.6f);
        rt.BaseAngle = e.V("baseAngle", kind == RallyElementKind.SwingArm ? MathF.PI / 2 : 0f);
        rt.Side = e.V("side", 1f) >= 0 ? 1f : -1f;
        rt.Thick = e.V("thick", kind == RallyElementKind.SwingArm ? 1.1f : 0.6f);
        rt.Mult = e.V("mult", SpeedStrips.DefaultMult(e.Kind)); rt.Dir = e.V("dir", 1f);
        rt.Arms = (int)MathF.Round(e.V("arms", 2f));
        if (kind == RallyElementKind.SwingArm) rt.Arms = 1;
        rt.Reach = kind switch
        {
            RallyElementKind.SpinBlade or RallyElementKind.SwingArm => rt.Length + 4f,
            RallyElementKind.SnowballCannon => rt.Half * 2f + 10f,
            RallyElementKind.RotatingDisc => rt.Radius + 4f,
            _ => (rt.S1 - rt.S0) * 0.5f + rt.Radius + 6f,
        };
        if (RallyCritters.IsCritter(kind)) RallyCritters.Init(m, rt);
        return rt;
    }

    /// <summary>True when a point at road coordinates (s local, d metres right) lies in the zone of a zone kind.</summary>
    public bool InZone(float s, float d, float half)
    {
        if (s < S0 || s > S1) return false;
        float lat = d / MathF.Max(half, 0.01f);
        return lat >= LatMin - 0.001f && lat <= LatMax + 0.001f;
    }
}
