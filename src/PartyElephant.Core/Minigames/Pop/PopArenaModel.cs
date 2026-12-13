namespace PartyElephant.Core.Minigames;

/// <summary>Shared shape tests of the arena records.</summary>
public static class PopGeom
{
    public static bool Contains(PopAreaBase a, float x, float z, float pad = 0f)
    {
        float dx = x - a.X, dz = z - a.Z;
        switch (a.Shape)
        {
            case "rect":
                {
                    float s = MathF.Sin(a.Heading), c = MathF.Cos(a.Heading);
                    float u = dx * c + dz * s, v = dx * s - dz * c;       // u right, v forward
                    return MathF.Abs(u) <= a.Hx + pad && MathF.Abs(v) <= a.Hz + pad;
                }
            case "ring":
                {
                    float d2 = dx * dx + dz * dz, o = a.R1 + pad, i = MathF.Max(0f, a.R0 - pad);
                    return d2 <= o * o && d2 >= i * i;
                }
            default:
                {
                    float r = a.R + pad;
                    return dx * dx + dz * dz <= r * r;
                }
        }
    }

    /// <summary>Conservative axis-aligned bounds (minX, minZ, maxX, maxZ).</summary>
    public static (float, float, float, float) Bounds(PopAreaBase a)
    {
        float ex, ez;
        switch (a.Shape)
        {
            case "rect":
                { float s = MathF.Abs(MathF.Sin(a.Heading)), c = MathF.Abs(MathF.Cos(a.Heading)); ex = a.Hx * c + a.Hz * s; ez = a.Hx * s + a.Hz * c; break; }
            case "ring": ex = ez = a.R1; break;
            default: ex = ez = a.R; break;
        }
        return (a.X - ex, a.Z - ez, a.X + ex, a.Z + ez);
    }

    public static float Wrap(float a)
    {
        a %= MathF.Tau;
        if (a > MathF.PI) a -= MathF.Tau; else if (a < -MathF.PI) a += MathF.Tau;
        return a;
    }

    public static float Frac(float x) => x - MathF.Floor(x);
}

/// <summary>Mutable state the sim keeps for the arena model: the clock, broken ice plates and the shut gates.</summary>
public sealed class PopDyn
{
    public float T;
    public bool[] PlateBroken = [];
    public bool[] SolidGone = [];
    public bool[] GateShut = [];
}

public readonly record struct PopGround(bool Has, float Y, int Kind, int Index, RallySurface Surface);

public static class PopEl
{
    public const int Other = 0, Conveyor = 1, Disc = 2, Pad = 3, Drum = 4, Boost = 5, Slow = 6, Switch = 7, Ice = 8, Blade = 9, Arm = 10, Cannon = 11, Icicle = 12, Train = 13, Press = 14, Gift = 15;
    public static int Of(string kind) => kind switch
    {
        "conveyor" => Conveyor, "rotatingDisc" => Disc, "launchPad" => Pad, "drum" => Drum, "boostStrip" => Boost, "slowStrip" => Slow, "switchPlate" => Switch, "icePlate" => Ice,
        "spinBlade" => Blade, "swingArm" => Arm, "snowballCannon" => Cannon, "icicle" => Icicle, "train" => Train, "press" => Press, "giftBox" => Gift, _ => Other,
    };
}

/// <summary>An element with its precomputed numbers (the pure functions of Rally's <see cref="RallyElementRt"/> are reused for blades, arms, cannons and icicles).</summary>
public sealed class PopElementRt
{
    public PopElement Data = null!;
    public int Index;
    public string Kind = "";
    public float X, Z, Y;
    public RallyElementRt Rt = null!;
    public int GateIndex = -1;
    /// <summary>Metres from (X, Z) beyond which the element cannot touch a kart (broad phase; 0 = always test).</summary>
    public float Reach;
    /// <summary>Kind as a number (<see cref="PopEl"/>) so the per-tick loops do not switch on strings.</summary>
    public int Code;
}

/// <summary>
/// The baked arena for one player count: filtered objects, a 4 m cell index of every walkable surface, height and surface queries, solids and the navigation grid
/// bots use. Read-only after construction (the changing parts live in <see cref="PopDyn"/>), so it is cached per arena and player count.
/// </summary>
public sealed class PopArenaModel
{
    public const float StepUp = 0.55f;
    public const float CellSize = 4f;
    public PopArena Data { get; }
    public int Players { get; }
    /// <summary>Radius of the arena of this game (the largest ring reached).</summary>
    public float Radius { get; }
    public PopFloor[] Floors { get; }
    public PopRamp[] Ramps { get; }
    public PopSpiral[] Spirals { get; }
    public PopSolid[] Solids { get; }
    public PopSurfaceZone[] Zones { get; }
    public PopElementRt[] Elements { get; }
    public PopBox[] Boxes { get; }
    public PopClosing[] Closings { get; }
    public string[] Gates { get; }
    public PopNav Nav { get; private set; } = null!;
    /// <summary>What kart bodies collide with besides karts and the train (solids, raised ground, landmark footprints).</summary>
    public PopScenery Scenery { get; } = null!;
    /// <summary>The lowest height of any floor (below this minus a margin a kart is lost).</summary>
    public float MinY { get; }
    /// <summary>Radius of the glass rim when it is a wall (the arena radius unless the data gives one).</summary>
    public float RimRadius => Data.Rim.Radius > 0f ? Data.Rim.Radius : Radius;

    private readonly int _w;
    private readonly float _x0, _z0;
    private readonly int[][] _cells;
    private readonly (float X, float Z, float R, float Y, int El)[] _plates;
    private int[] _traps = [];

    public PopArenaModel(PopArena a, int players)
    {
        Data = a; Players = players;
        Radius = a.Rings.Where(r => r.MinPlayers <= players).Select(r => r.R).DefaultIfEmpty(a.Rings.Max(r => r.R)).Max();
        Floors = a.Floors.Where(f => f.MinPlayers <= players).ToArray();
        Ramps = a.Ramps.Where(f => f.MinPlayers <= players).ToArray();
        Spirals = a.Spirals.Where(f => f.MinPlayers <= players).ToArray();
        Solids = a.Solids.Where(f => f.MinPlayers <= players).ToArray();
        Zones = a.SurfaceZones.Where(f => f.MinPlayers <= players).ToArray();
        Boxes = a.ItemBoxes.Where(f => f.MinPlayers <= players).ToArray();
        Closings = a.Closings.Where(c => c.MinPlayers <= players && players <= c.MaxPlayers && c.R < Radius - 0.5f).OrderBy(c => c.At).ToArray();
        MinY = Floors.Length == 0 ? 0f : Floors.Min(f => MathF.Min(f.Y, f.LiftY > 0 || f.LiftPeriod > 0 ? f.LiftY : f.Y));
        Gates = Solids.Where(s => s.Gate != "").Select(s => s.Gate).Concat(a.Elements.Where(e => e.MinPlayers <= players && e.Kind == "switchPlate").Select(e => e.Id)).Distinct().ToArray();
        var els = a.Elements.Where(e => e.MinPlayers <= players).ToArray();
        Elements = new PopElementRt[els.Length];

        // index of the walkable surfaces
        float ext = Radius + 12f;
        _x0 = -ext; _z0 = -ext; _w = (int)MathF.Ceiling(2 * ext / CellSize);
        var lists = new List<int>[_w * _w];
        void Add(int code, float minX, float minZ, float maxX, float maxZ)
        {
            int ax = Math.Clamp((int)MathF.Floor((minX - _x0) / CellSize), 0, _w - 1), bx = Math.Clamp((int)MathF.Floor((maxX - _x0) / CellSize), 0, _w - 1);
            int az = Math.Clamp((int)MathF.Floor((minZ - _z0) / CellSize), 0, _w - 1), bz = Math.Clamp((int)MathF.Floor((maxZ - _z0) / CellSize), 0, _w - 1);
            for (int cz = az; cz <= bz; cz++) for (int cx = ax; cx <= bx; cx++) (lists[cz * _w + cx] ??= new()).Add(code);
        }
        for (int i = 0; i < Floors.Length; i++) { var (a0, b0, c0, d0) = PopGeom.Bounds(Floors[i]); Add(i, a0, b0, c0, d0); }
        for (int i = 0; i < Ramps.Length; i++)
        {
            var r = Ramps[i];
            float s = MathF.Sin(r.Heading), c = MathF.Cos(r.Heading);
            float ex = r.X + s * r.Length, ez = r.Z - c * r.Length, hw = r.Width * 0.5f;
            Add((1 << 20) | i, MathF.Min(r.X, ex) - hw - 0.5f, MathF.Min(r.Z, ez) - hw - 0.5f, MathF.Max(r.X, ex) + hw + 0.5f, MathF.Max(r.Z, ez) + hw + 0.5f);
        }
        for (int i = 0; i < Spirals.Length; i++)
        {
            var sp = Spirals[i]; float o = sp.Radius + sp.Width * 0.5f + 0.5f;
            Add((2 << 20) | i, sp.Cx - o, sp.Cz - o, sp.Cx + o, sp.Cz + o);
        }
        _cells = lists.Select(l => l?.ToArray() ?? []).ToArray();

        var plates = new List<(float, float, float, float, int)>();
        for (int i = 0; i < els.Length; i++)
        {
            var e = els[i];
            var rt = new PopElementRt { Data = e, Index = i, Kind = e.Kind, X = e.X, Z = e.Z, GateIndex = e.Kind == "switchPlate" ? Array.IndexOf(Gates, e.Id) : -1 };
            Elements[i] = rt;
        }
        Zones = Zones.ToArray();
        _plates = [];
        // ground heights of the elements (needs the index), then the rest
        for (int i = 0; i < Elements.Length; i++)
        {
            var rt = Elements[i];
            var e = rt.Data;
            var g = GroundAt(e.X, e.Z, (e.Y ?? 50f) + StepUp, null);
            rt.Y = e.Y ?? (g.Has ? g.Y : 0f);
            rt.Rt = MakeRt(rt);
            rt.Reach = ReachOf(rt);
            rt.Code = PopEl.Of(e.Kind);
            if (e.Kind == "icePlate") plates.Add((e.X, e.Z, e.R > 0 ? e.R : 4f, rt.Y, i));
        }
        _plates = plates.ToArray();
        _traps = Elements.Where(e => e.Kind == "trapdoor").Select(e => e.Index).ToArray();
        Scenery = new PopScenery(this);
        Nav = new PopNav(this);
    }

    private static float ReachOf(PopElementRt p)
    {
        var e = p.Data; var r = p.Rt;
        switch (e.Kind)
        {
            case "train": return 0f;
            case "spinBlade": case "swingArm": return r.Length + r.Thick + 3f;
            case "snowballCannon": { var (mx, mz, _, _) = r.Muzzle(); return MathF.Sqrt((mx - e.X) * (mx - e.X) + (mz - e.Z) * (mz - e.Z)) + r.Life * r.Speed + r.Radius + 3f; }
            case "icicle": return r.Radius + 3f;
            default:
                {
                    var (a, b, c, d) = PopGeom.Bounds(e);
                    float hx = MathF.Max(MathF.Abs(a - e.X), MathF.Abs(c - e.X)), hz = MathF.Max(MathF.Abs(b - e.Z), MathF.Abs(d - e.Z));
                    return MathF.Sqrt(hx * hx + hz * hz) + 3f;
                }
        }
    }

    private static RallyElementRt MakeRt(PopElementRt p)
    {
        var e = p.Data;
        var rt = new RallyElementRt
        {
            Data = new RallyElement { Kind = e.Kind, Id = e.Id, Values = e.Values },
            Index = p.Index, CenterX = e.X, CenterZ = e.Z, CenterY = p.Y, Heading = e.Heading,
            Tx = MathF.Sin(e.Heading), Tz = -MathF.Cos(e.Heading), Half = e.Hx > 0 ? e.Hx : 4f,
            Period = e.V("period", 3f), Phase = e.V("phase", 0f), Radius = e.V("radius", e.R > 0 ? e.R : 1.3f),
            Length = e.V("length", 5f), Omega = e.V("omega", 2.2f), Amp = e.V("amp", 1f), Speed = e.V("speed", e.Kind == "snowballCannon" ? 16f : 6f),
            Cross = e.V("cross", 0f), Warn = e.V("warn", 1.2f), Life = e.V("life", 1.6f), Vy = e.V("vy", 10f), Height = e.V("height", 3f),
            Clear = e.V("clear", 1.6f), BaseAngle = e.V("baseAngle", e.Kind == "swingArm" ? MathF.PI / 2 : 0f), Side = e.V("side", 1f) >= 0 ? 1f : -1f,
            Thick = e.V("thick", e.Kind == "swingArm" ? 1.1f : 0.6f), Arms = e.Kind == "swingArm" ? 1 : (int)MathF.Round(e.V("arms", 2f)),
            // the shared element maths switch on Kind (ArmAngle swings only for SwingArm) and Open (TrapOpen), as in RallyElementRt.Build
            Down = e.V("down", 0.6f), Open = e.V("open", 0.35f),
        };
        if (RallyElementKinds.ByName.TryGetValue(e.Kind, out var kind)) rt.Kind = kind;
        return rt;
    }

    // ---------------- ground ----------------

    private float Lift(PopFloor f, float t)
    {
        if (f.LiftPeriod <= 0f) return f.Y;
        float c = PopGeom.Frac(t / f.LiftPeriod + f.LiftPhase);
        float tri = c < 0.5f ? c * 2f : (1f - c) * 2f;
        float d = Math.Clamp(f.LiftDwell, 0f, 0.45f);
        float s = Math.Clamp((tri - d) / (1f - 2f * d), 0f, 1f);
        s = s * s * (3f - 2f * s);
        return f.Y + (f.LiftY - f.Y) * s;
    }

    public bool TrapIsOpen(PopFloor f, float t) => f.TrapPeriod > 0f && PopGeom.Frac(t / f.TrapPeriod + f.TrapPhase) < f.TrapOpen;
    public float FloorY(int index, float t) => Lift(Floors[index], t);

    private bool RampHeight(PopRamp r, float x, float z, out float y)
    {
        float s = MathF.Sin(r.Heading), c = MathF.Cos(r.Heading);
        float dx = x - r.X, dz = z - r.Z;
        float v = dx * s - dz * c, u = dx * c + dz * s;
        y = 0;
        if (v < 0f || v > r.Length || MathF.Abs(u) > r.Width * 0.5f) return false;
        y = r.Y0 + (r.Y1 - r.Y0) * (v / r.Length);
        return true;
    }

    private bool SpiralHeight(PopSpiral sp, float x, float z, out float y)
    {
        float dx = x - sp.Cx, dz = z - sp.Cz;
        float rho = MathF.Sqrt(dx * dx + dz * dz);
        y = 0;
        if (MathF.Abs(rho - sp.Radius) > sp.Width * 0.5f) return false;
        float ang = MathF.Atan2(dx, -dz);
        float rel = sp.Sweep >= 0 ? PopGeom.Wrap(ang - sp.A0) : PopGeom.Wrap(sp.A0 - ang);
        if (rel < 0) rel += MathF.Tau;
        float f = rel / MathF.Abs(sp.Sweep);
        if (f > 1f) return false;
        y = sp.Y0 + (sp.Y1 - sp.Y0) * f;
        return true;
    }

    /// <summary>The highest surface at (x, z) that is not above <paramref name="yMax"/> (a kart passes <c>y + StepUp</c>).</summary>
    public PopGround GroundAt(float x, float z, float yMax, PopDyn? dyn)
    {
        int cx = (int)MathF.Floor((x - _x0) / CellSize), cz = (int)MathF.Floor((z - _z0) / CellSize);
        if (cx < 0 || cz < 0 || cx >= _w || cz >= _w) return default;
        float best = float.NegativeInfinity; int kind = -1, idx = -1; var surf = RallySurface.Road;
        float t = dyn?.T ?? 0f;
        foreach (int code in _cells[cz * _w + cx])
        {
            int k = code >> 20, i = code & 0xFFFFF;
            float y; RallySurface s;
            if (k == 0)
            {
                var f = Floors[i];
                if (!PopGeom.Contains(f, x, z)) continue;
                if (f.TrapPeriod > 0f && TrapIsOpen(f, t)) continue;
                y = Lift(f, t); s = f.Surface;
            }
            else if (k == 1) { if (!RampHeight(Ramps[i], x, z, out y)) continue; s = Ramps[i].Surface; }
            else { if (!SpiralHeight(Spirals[i], x, z, out y)) continue; s = Spirals[i].Surface; }
            if (y > yMax || y <= best) continue;
            best = y; kind = k; idx = i; surf = s;
        }
        if (kind < 0) return default;
        if (dyn != null && _plates.Length > 0)
            foreach (var p in _plates)
            {
                // a broken plate is cracked, slippery ice, never a hole: the kart stays on the ground
                if (!dyn.PlateBroken[p.El] || MathF.Abs(best - p.Y) > 0.6f) continue;
                float dx = x - p.X, dz = z - p.Z;
                if (dx * dx + dz * dz <= p.R * p.R) { surf = RallySurface.Ice; break; }
            }
        if (dyn != null)
            foreach (int ti in _traps)
            {
                var tr = Elements[ti];
                if (MathF.Abs(best - tr.Y) > 0.6f || !tr.Rt.TrapOpen(dyn.T) || !PopGeom.Contains(tr.Data, x, z)) continue;
                return default;
            }
        return new PopGround(true, best, kind, idx, surf);
    }

    /// <summary>True when a block floor above the kart (a fort, a stage) covers this spot: a kart on a lower level cannot drive here.</summary>
    public bool BlockedBelow(float x, float z, float y)
    {
        foreach (var f in Floors)
            if (f.Block && f.Y > y + 0.8f && PopGeom.Contains(f, x, z)) return true;
        return false;
    }

    /// <summary>The surface the kart drives on at (x, z, y): a zone that lies over it wins.</summary>
    public RallySurface SurfaceAt(float x, float z, float y, in PopGround g)
    {
        var s = g.Has ? g.Surface : RallySurface.Road;
        foreach (var z0 in Zones)
            if (y >= z0.YMin && y <= z0.YMax && PopGeom.Contains(z0, x, z)) s = z0.Surface;
        return s;
    }

    /// <summary>The position of a solid at time t (spinning ones turn about the arena centre).</summary>
    public (float X, float Z, float Heading) SolidPose(PopSolid s, float t)
    {
        if (s.Spin == 0f) return (s.X, s.Z, s.Heading);
        float a = s.Spin * t, c = MathF.Cos(a), sn = MathF.Sin(a);
        return (s.X * c - s.Z * sn, s.X * sn + s.Z * c, s.Heading + a);
    }

    public (float X, float Z) BoxPos(PopBox b, float t)
    {
        if (b.Spin == 0f) return (b.X, b.Z);
        float a = b.Spin * t, c = MathF.Cos(a), s = MathF.Sin(a);
        return (b.X * c - b.Z * s, b.X * s + b.Z * c);
    }

    /// <summary>Nearest closing stage radius active at this fraction of the time limit (the closed region is farther than the returned radius); Radius when none yet.</summary>
    public float ClosedRadius(float fraction)
    {
        float r = Radius;
        foreach (var c in Closings) if (fraction >= c.At) r = MathF.Min(r, c.R);
        return r;
    }

    /// <summary>Spawn point and heading of slot <paramref name="i"/> of <paramref name="n"/> on the ring facing the centre.</summary>
    public (float X, float Z, float Heading) Spawn(int i, int n)
    {
        float ang = MathF.Tau * i / MathF.Max(n, 1) + 0.3f;
        float r = Radius - Data.SpawnInset;
        float x = MathF.Sin(ang) * r, z = -MathF.Cos(ang) * r;
        return (x, z, MathF.Atan2(-x, z));        // heading toward the centre: velocity direction (-x, -z) = (sin h, -cos h)
    }
}
