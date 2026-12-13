namespace PartyElephant.Core.Minigames;

/// <summary>Santa's flyover on the wire (TV frame <c>Sa</c>, phone view <c>Sa</c>; null when the sky is empty and no gift lies on the ground).</summary>
/// <param name="I">Pass number (1, 2, ...) of the sleigh in the sky; 0 when only gifts are left.</param>
/// <param name="T0">Start tick of the pass (the sleigh is at the first path point).</param><param name="T1">End tick (at the last point).</param>
/// <param name="P">Path, x y z triples (control points): the sleigh flies their rounded-off curve (<see cref="SantaCurve"/>) at constant speed from T0 to T1. Null when no pass is flying.</param>
/// <param name="G">Gifts that have left the sleigh and are not taken yet, <see cref="SantaSky.GiftWords"/> numbers each: id, x, y, z (landing point on
/// drivable ground), drop tick, land tick (from then on it can be picked up), expire tick (it vanishes).</param>
public sealed record SantaWire(int I, int T0, int T1, float[]? P, float[] G);

/// <summary>The sleigh's path: a polyline of x y z triples flown at constant speed (arc length parameter). Shared by the TV and the phones (JS port in santa.js).</summary>
public static class SantaPath
{
    public static float Length(float[] p)
    {
        float l = 0;
        for (int i = 3; i + 2 < p.Length; i += 3) l += Seg(p, i - 3, i);
        return l;
    }

    private static float Seg(float[] p, int a, int b)
    {
        float dx = p[b] - p[a], dy = p[b + 1] - p[a + 1], dz = p[b + 2] - p[a + 2];
        return MathF.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    /// <summary>The point at fraction <paramref name="u"/> (0..1) of the path's length.</summary>
    public static (float X, float Y, float Z) At(float[] p, float u)
    {
        if (p.Length < 3) return (0, 0, 0);
        if (p.Length < 6) return (p[0], p[1], p[2]);
        float want = Math.Clamp(u, 0f, 1f) * Length(p), acc = 0;
        for (int i = 3; i + 2 < p.Length; i += 3)
        {
            float l = Seg(p, i - 3, i);
            if (acc + l >= want || i + 5 >= p.Length)
            {
                float f = l > 1e-5f ? Math.Clamp((want - acc) / l, 0f, 1f) : 0f;
                return (p[i - 3] + (p[i] - p[i - 3]) * f, p[i - 2] + (p[i + 1] - p[i - 2]) * f, p[i - 1] + (p[i + 2] - p[i - 1]) * f);
            }
            acc += l;
        }
        int n = p.Length - 3;
        return (p[n], p[n + 1], p[n + 2]);
    }

    /// <summary>The fraction of the path whose point is horizontally closest to (x, z) (sampled every 0.5 % of the length).</summary>
    public static float NearestU(float[] p, float x, float z)
    {
        float best = float.MaxValue, bu = 0;
        for (int s = 0; s <= 200; s++)
        {
            float u = s / 200f;
            var (px, _, pz) = At(p, u);
            float d = (px - x) * (px - x) + (pz - z) * (pz - z);
            if (d < best) { best = d; bu = u; }
        }
        return bu;
    }

    /// <summary>Corner-cutting passes of <see cref="Smooth"/>.</summary>
    public const int SmoothPasses = 4;

    /// <summary>The curve the sleigh really flies: the wire's polyline (its control points) rounded off by Chaikin corner cutting (each pass
    /// replaces every corner by two points at a quarter and three quarters of its segments; the ends stay put). Four passes converge on the
    /// quadratic B-spline of the control points (a corner becomes a smooth arc), so the team swings round evenly. JS port: santa.js smoothPath.</summary>
    public static float[] Smooth(float[] p, int passes = SmoothPasses)
    {
        if (p.Length < 9) return p;
        var a = p;
        for (int k = 0; k < passes; k++)
        {
            int n = a.Length / 3;
            var b = new float[(2 * n) * 3];
            int o = 0;
            b[o++] = a[0]; b[o++] = a[1]; b[o++] = a[2];
            for (int i = 0; i + 1 < n; i++)
            {
                if (i > 0) for (int c = 0; c < 3; c++) b[o++] = 0.75f * a[i * 3 + c] + 0.25f * a[i * 3 + 3 + c];
                if (i + 2 < n) for (int c = 0; c < 3; c++) b[o++] = 0.25f * a[i * 3 + c] + 0.75f * a[i * 3 + 3 + c];
            }
            int last = (n - 1) * 3;
            b[o++] = a[last]; b[o++] = a[last + 1]; b[o++] = a[last + 2];
            a = b[..o];
        }
        return a;
    }
}

/// <summary>The flown curve of a pass (<see cref="SantaPath.Smooth"/> of the wire path) with its arc lengths, for posing the sleigh and its
/// team: <see cref="At"/> takes metres along the curve and runs on straight past either end (the reindeer lead the sleigh, so at the end of the
/// pass they are beyond the last point). JS port: santa.js SantaCurve.</summary>
public sealed class SantaCurve
{
    public readonly float[] P;
    private readonly float[] _acc;
    public float Length { get; }

    public SantaCurve(float[] wirePath)
    {
        P = SantaPath.Smooth(wirePath);
        int n = P.Length / 3;
        _acc = new float[Math.Max(1, n)];
        for (int i = 1; i < n; i++)
        {
            float dx = P[i * 3] - P[i * 3 - 3], dy = P[i * 3 + 1] - P[i * 3 - 2], dz = P[i * 3 + 2] - P[i * 3 - 1];
            _acc[i] = _acc[i - 1] + MathF.Sqrt(dx * dx + dy * dy + dz * dz);
        }
        Length = _acc[^1];
    }

    /// <summary>The point <paramref name="s"/> metres along the curve (before 0 and past the end: straight on along the end segment).</summary>
    public (float X, float Y, float Z) At(float s)
    {
        int n = P.Length / 3;
        if (n < 2) return n == 1 ? (P[0], P[1], P[2]) : (0, 0, 0);
        int i;
        if (s <= 0) i = 1;
        else if (s >= Length) i = n - 1;
        else
        {
            int lo = 0, hi = n - 1;
            while (hi - lo > 1) { int m = (lo + hi) >> 1; if (_acc[m] <= s) lo = m; else hi = m; }
            i = hi;
        }
        float l = _acc[i] - _acc[i - 1];
        float f = l > 1e-5f ? (s - _acc[i - 1]) / l : 0f;
        int a = (i - 1) * 3, b = i * 3;
        return (P[a] + (P[b] - P[a]) * f, P[a + 1] + (P[b + 1] - P[a + 1]) * f, P[a + 2] + (P[b + 2] - P[a + 2]) * f);
    }

    /// <summary>The point at fraction <paramref name="u"/> of the length (0..1, clamped).</summary>
    public (float X, float Y, float Z) AtU(float u) => At(Math.Clamp(u, 0f, 1f) * Length);

    /// <summary>Heading (0 = -Z, clockwise seen from above, the views' yaw) and pitch (up positive) of the curve at <paramref name="s"/>,
    /// from the chord over ±<paramref name="h"/> metres (a light smoothing of the tangent).</summary>
    public (float Yaw, float Pitch) Heading(float s, float h = 3f)
    {
        var (ax, ay, az) = At(s - h);
        var (bx, by, bz) = At(s + h);
        float dx = bx - ax, dy = by - ay, dz = bz - az, horiz = MathF.Sqrt(dx * dx + dz * dz);
        return (horiz > 1e-4f ? MathF.Atan2(dx, -dz) : 0f, MathF.Atan2(dy, MathF.Max(1e-4f, horiz)));
    }

    /// <summary>The fraction of the curve whose point is horizontally closest to (x, z) (sampled every 0.5 % of the length).</summary>
    public float NearestU(float x, float z)
    {
        float best = float.MaxValue, bu = 0;
        for (int k = 0; k <= 200; k++)
        {
            float u = k / 200f;
            var (px, _, pz) = AtU(u);
            float d = (px - x) * (px - x) + (pz - z) * (pz - z);
            if (d < best) { best = d; bu = u; }
        }
        return bu;
    }
}

/// <summary>
/// Santa's flyover, shared by Jingle Rally and Jingle Pop: a few times per race or match the sleigh flies a seeded sky path and drops gifts
/// that fall for 1.5 to 2.5 s, land on drivable ground and wait 20 s for a kart to pick them up. The games decide when, where and what a gift does
/// (<c>JingleRally.Santa.cs</c>, <c>JinglePop.Santa.cs</c>); this class keeps the pass and the gifts, emits the drop and end events and builds the wire form.
/// Everything is a function of the seed, the tick and the game state, so the sim stays deterministic.
/// </summary>
public sealed class SantaSky
{
    public const int GiftWords = 7;
    public const int LifeTicks = 20 * SimBase.Hz;
    public const int FallMinTicks = 90, FallMaxTicks = 150;
    /// <summary>A kart picks a landed gift up within this horizontal distance (m) and height difference.</summary>
    public const float PickRadius = 1.9f, PickHeight = 1.8f;
    /// <summary>After taking a gift a kart cannot take another for this long (3 s), so one kart cannot sweep a whole drop.</summary>
    public const int TakeCooldownTicks = 3 * SimBase.Hz;

    public sealed class Gift
    {
        public int Id, Pass;
        public float X, Y, Z;
        public int DropTick, LandTick, ExpireTick;
        public bool Dropped;
        public bool Ready(int tick) => tick >= LandTick && tick < ExpireTick;
    }

    private readonly List<Gift> _gifts = new();
    private int _nextId = 1;

    /// <summary>Number of the pass in the sky (or the last one), 0 before the first.</summary>
    public int Pass { get; private set; }
    public int T0 { get; private set; }
    public int T1 { get; private set; } = -1;
    /// <summary>The path of the pass in the sky; null when the sky is empty.</summary>
    public float[]? Path { get; private set; }
    /// <summary>Gifts on their way down or on the ground (not taken, not expired), plus the ones still in the sack (not dropped yet).</summary>
    public IReadOnlyList<Gift> Gifts => _gifts;
    public bool Flying => Path is not null;
    /// <summary>Tick of the last change the phones must hear about (a pass began or ended, a gift dropped, was taken or vanished).</summary>
    public int ChangedTick { get; private set; } = -1000;

    public void Reset() { _gifts.Clear(); _nextId = 1; Pass = 0; T0 = 0; T1 = -1; Path = null; ChangedTick = -1000; }

    /// <summary>A deterministic 0..1 value from the match seed and a salt (the same mixer as SimBase.Trait, without a player).</summary>
    public static float U(int seed, uint salt)
    {
        uint h = (uint)seed * 0x9E3779B1u ^ salt * 0xC2B2AE3Du ^ 0x5A17A5u;
        h ^= h >> 16; h *= 0x7FEB352Du; h ^= h >> 15; h *= 0x846CA68Bu; h ^= h >> 16;
        return (h % 10000) / 10000f;
    }

    public static float R2(float v) => MathF.Round(v * 100f) / 100f;

    /// <summary>Starts pass <paramref name="pass"/>: the sleigh flies <paramref name="path"/> from tick <paramref name="t0"/> to <paramref name="t1"/> and drops one
    /// gift over each landing point (the drop happens when the sleigh is closest to it; the fall time is seeded). Landing points are rounded to the wire's
    /// centimetres so every copy of the sim (phones included) sees the same numbers.</summary>
    public void Begin(int pass, int t0, int t1, float[] path, IReadOnlyList<(float X, float Y, float Z)> landings, int seed)
    {
        Pass = pass; T0 = t0; T1 = t1; ChangedTick = t0;
        Path = path.Select(R2).ToArray();
        var curve = new SantaCurve(Path);
        var list = new List<Gift>();
        for (int j = 0; j < landings.Count; j++)
        {
            var (x, y, z) = landings[j];
            float u = curve.NearestU(x, z);
            int fall = FallMinTicks + (int)(U(seed, (uint)(0xFA11 + pass * 131 + j * 17)) * (FallMaxTicks - FallMinTicks));
            int drop = t0 + (int)MathF.Round(u * (t1 - t0));
            if (drop + fall > t1 - 6) drop = t1 - 6 - fall;
            drop = Math.Max(t0 + 1, drop);
            list.Add(new Gift { Id = _nextId++, Pass = pass, X = R2(x), Y = R2(y), Z = R2(z), DropTick = drop, LandTick = drop + fall, ExpireTick = drop + fall + LifeTicks });
        }
        list.Sort((a, b) => a.DropTick != b.DropTick ? a.DropTick.CompareTo(b.DropTick) : a.Id.CompareTo(b.Id));
        _gifts.AddRange(list);
    }

    /// <summary>Test and tool hook: a gift that is already on the ground at (x, y, z) from <paramref name="landTick"/> on.</summary>
    public Gift Place(float x, float y, float z, int landTick, int lifeTicks = LifeTicks)
    {
        var g = new Gift { Id = _nextId++, X = R2(x), Y = R2(y), Z = R2(z), DropTick = landTick - FallMinTicks, LandTick = landTick, ExpireTick = landTick + lifeTicks, Dropped = true };
        _gifts.Add(g);
        ChangedTick = landTick;
        return g;
    }

    /// <summary>Once per tick: drops (event <c>giftDrop</c>, value = gift id), expiry, and the end of the pass (event <c>santaEnd</c>, value = pass).</summary>
    public void Tick(int tick, Action<string, float> emit)
    {
        foreach (var g in _gifts)
            if (!g.Dropped && tick >= g.DropTick) { g.Dropped = true; ChangedTick = tick; emit("giftDrop", g.Id); }
        if (_gifts.RemoveAll(g => tick >= g.ExpireTick) > 0) ChangedTick = tick;
        if (Path is not null && tick >= T1) { Path = null; ChangedTick = tick; emit("santaEnd", Pass); }
    }

    /// <summary>The first gift on the ground (in drop order) that a kart at (x, y, z) touches at <paramref name="tick"/>, or null.</summary>
    public Gift? Touching(int tick, float x, float y, float z)
    {
        foreach (var g in _gifts)
        {
            if (!g.Ready(tick)) continue;
            float dx = x - g.X, dz = z - g.Z;
            if (dx * dx + dz * dz < PickRadius * PickRadius && MathF.Abs(y - g.Y) < PickHeight) return g;
        }
        return null;
    }

    public void Take(Gift g, int tick) { _gifts.Remove(g); ChangedTick = tick; }

    /// <summary>Ticks after a change during which every phone message carries the sky; otherwise only full messages and every 12th tick do.</summary>
    public const int PhoneRepeatTicks = 20, PhoneRefreshTicks = 12;

    /// <summary>The phone form: the wire (gifts within <paramref name="range"/> m) on full messages, every 12th tick and for 20 ticks after a change;
    /// null otherwise (the phone keeps what it has). An empty wire (I 0, no path, no gifts) tells the phone the sky and the road are clear.</summary>
    public SantaWire? PhoneWire(int tick, bool full, float cx, float cz, float range)
    {
        bool send = full || tick - ChangedTick <= PhoneRepeatTicks || tick % PhoneRefreshTicks == 0;
        if (!send) return null;
        var w = Wire(tick, cx, cz, range);
        if (w is not null) return w;
        return ChangedTick >= 0 && (full || tick - ChangedTick <= PhoneRepeatTicks + PhoneRefreshTicks) ? new SantaWire(0, 0, 0, null, []) : null;
    }

    /// <summary>The wire form at <paramref name="tick"/>; gifts within <paramref name="range"/> m of (cx, cz) only when range is above 0. Null when there is nothing to show.</summary>
    public SantaWire? Wire(int tick, float cx = 0, float cz = 0, float range = 0)
    {
        int n = 0;
        foreach (var g in _gifts) if (g.Dropped && In(g)) n++;
        if (Path is null && n == 0) return null;
        var a = new float[n * GiftWords];
        int o = 0;
        foreach (var g in _gifts)
        {
            if (!g.Dropped || !In(g)) continue;
            a[o++] = g.Id; a[o++] = g.X; a[o++] = g.Y; a[o++] = g.Z; a[o++] = g.DropTick; a[o++] = g.LandTick; a[o++] = g.ExpireTick;
        }
        return new SantaWire(Path is null ? 0 : Pass, T0, T1, Path, a);

        bool In(Gift g) => range <= 0 || (g.X - cx) * (g.X - cx) + (g.Z - cz) * (g.Z - cz) <= range * range;
    }
}
