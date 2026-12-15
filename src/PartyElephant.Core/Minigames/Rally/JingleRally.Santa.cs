using PartyElephant.Core.Contracts;

namespace PartyElephant.Core.Minigames;

/// <summary>
/// Santa's flyover in Jingle Rally (docs/RALLY.md "Santa's flyover"): two or three times per race (never in practice) the sleigh flies over a stretch
/// of the main loop ahead of the field and drops gifts onto the road. A kart that drives through a landed gift gets the gift box boost.
/// Pass 1 flies ahead of the middle of the field, pass 2 ahead of the leader, pass 3 ahead of the last kart, so every part of the field gets a chance.
/// </summary>
public partial class JingleRally
{
    /// <summary>Sleigh height above the highest road under it (m) and its speed (m/s). The field drives 40 to 55 m/s: the sleigh flies about 79 m/s,
    /// starting a little behind the kart it flies for, so even an Expert at full speed meets the first gift only after it has landed (it falls 1.5
    /// to 2.5 s), and the last ones still lie there when the back of an Easy field arrives.</summary>
    public const float SantaAltitude = 24f, SantaSpeed = 79f;
    /// <summary>The landing stretch, in metres ahead of the reference kart, and the path's span around it.</summary>
    public const float SantaLandFrom = 430f, SantaLandTo = 790f, SantaPathBack = 36f, SantaPathAhead = 860f;
    /// <summary>No pass starts when the leader has less than this left to the flag, or less than this many seconds of the finish countdown.</summary>
    public const float SantaMinLeft = 630f, SantaMinCountdown = 20f;
    /// <summary>A Santa gift is always the gift box's boost (Santa only brings nice surprises).</summary>
    public const float GiftBoostSeconds = 1.4f, GiftBoostStrength = 0.9f;

    private readonly SantaSky _santa = new();
    private int[] _santaTimes = [];
    private int _santaNext;
    private int[] _santaNextTake = [];

    /// <summary>Santa's sky (tests, TV hooks).</summary>
    public SantaSky Santa => _santa;
    /// <summary>Ticks at which the passes are due (a pass is skipped when the race or match is too close to its end).</summary>
    public IReadOnlyList<int> SantaSchedule => _santaTimes;

    private void SantaInit()
    {
        _santa.Reset(); _santaNext = 0; _santaNextTake = new int[N];
        var o = Options;
        if (o.SantaAt is { } at) { _santaTimes = at.Select(s => Math.Max(1, (int)MathF.Round(s * Hz))).OrderBy(t => t).ToArray(); return; }
        if (Practice || !o.Santa) { _santaTimes = []; return; }
        int passes = SantaSky.U(Seed, 0x5A01) < 0.5f ? 3 : 2;
        float est = _laps * _m.Length / 38f;     // the race's length in seconds, roughly (the field averages about 38 m/s)
        float first = 15f + SantaSky.U(Seed, 0x5A02) * 15f;
        float last = MathF.Max(first + 20f * (passes - 1), est - 30f);     // passes at least 20 s apart, also on a short race
        float step = passes > 1 ? (last - first) / (passes - 1) : 0f;
        var times = new int[passes];
        for (int j = 0; j < passes; j++)
        {
            float jitter = j == 0 ? 0f : (SantaSky.U(Seed, (uint)(0x5A10 + j)) - 0.5f) * step * 0.3f;
            times[j] = (int)MathF.Round((first + step * j + jitter) * Hz);
        }
        _santaTimes = times;
    }

    private void SantaTick()
    {
        while (_santaNext < _santaTimes.Length && TickNo >= _santaTimes[_santaNext] && !_santa.Flying)
        {
            int pass = ++_santaNext;
            if (SantaAllowed()) { SantaBegin(pass); break; }
        }
        _santa.Tick(TickNo, (kind, v) => Emit(kind, -1, v));
        SantaPickups();
    }

    private bool SantaAllowed()
    {
        if (Options.SantaAt is not null) return true;
        if (_endTick >= 0 && (_endTick - TickNo) * Dt < SantaMinCountdown) return false;
        float lead = float.MinValue;
        for (int i = 0; i < N; i++) if (_k[i].State == KS.Racing) lead = MathF.Max(lead, _k[i].Tot);
        return lead > float.MinValue && _laps * _m.Length - lead > SantaMinLeft;
    }

    /// <summary>Index of the kart the pass flies ahead of: 1 the middle of the field, 2 the leader, 3 the last kart still racing.</summary>
    private int SantaReference(int pass)
    {
        var racing = new List<int>();
        foreach (int i in _order) if (_k[i].State is KS.Racing or KS.Falling or KS.Carried) racing.Add(i);
        if (racing.Count == 0) return _order.Length > 0 ? _order[0] : 0;
        return ((pass - 1) % 3) switch { 0 => racing[racing.Count / 2], 1 => racing[0], _ => racing[^1] };
    }

    private void SantaBegin(int pass)
    {
        var rk = _k[SantaReference(pass)];
        float sRef = rk.M.MasterS(rk.Tp.S);
        // the path: the main loop's centreline sampled every 10 m (and 50 m beyond either end), high above the road (the highest road within
        // 20 m, so hills and bridges stay below), its plan averaged over ±50 m so turns get wide radii (a hairpin is cut across rather than
        // traced), one point every 40 m on the wire (23 over the long path); the flown curve rounds the rest off (SantaCurve)
        const int W = 5, inner = 89, every = 4, raw = inner + 2 * W, pts = (inner - 1) / every + 1;
        var hs = new float[raw];
        var xs = new float[raw];
        var zs = new float[raw];
        for (int j = 0; j < raw; j++)
        {
            float s = sRef - SantaPathBack + (SantaPathBack + SantaPathAhead) * (j - W) / (inner - 1);
            var pl = _m.PositionAt(s, 0f);
            hs[j] = pl.Y; xs[j] = pl.X; zs[j] = pl.Z;
        }
        var path = new float[pts * 3];
        for (int k = 0; k < pts; k++)
        {
            int j = W + k * every;
            float x = 0, z = 0, wsum = 0, h = float.MinValue;
            for (int i = j - W; i <= j + W; i++) { float wt = W + 1 - Math.Abs(i - j); x += xs[i] * wt; z += zs[i] * wt; wsum += wt; }
            for (int i = j - 2; i <= j + 2; i++) h = MathF.Max(h, hs[i]);
            path[k * 3] = x / wsum; path[k * 3 + 1] = h + SantaAltitude; path[k * 3 + 2] = z / wsum;
        }
        int dur = Math.Max(Hz * 4, (int)MathF.Round(new SantaCurve(path).Length / SantaSpeed * Hz));
        int t0 = TickNo, t1 = TickNo + dur;

        int n = SantaGiftCount(N);
        var lands = new List<(float X, float Y, float Z)>();
        float span = SantaLandTo - SantaLandFrom;
        float lane0 = SantaSky.U(Seed, (uint)(0x5A20 + pass * 7));
        for (int j = 0; j < n; j++)
        {
            for (int attempt = 0; attempt < 10; attempt++)
            {
                float s = sRef + SantaLandFrom + span * (j + 0.5f) / n + (SantaSky.U(Seed, (uint)(0x5A30 + pass * 101 + j * 13 + attempt)) - 0.5f) * 12f + attempt * 7f;
                float lane = (lane0 + (j + 1) * 0.618034f + attempt * 0.37f) % 1f;
                if (SantaLanding(s, lane, out var p) && !lands.Any(q => (q.X - p.X) * (q.X - p.X) + (q.Z - p.Z) * (q.Z - p.Z) < 9f)) { lands.Add(p); break; }
            }
        }
        _santa.Begin(pass, t0, t1, path, lands, Seed);
        Emit("santaStart", -1, pass);
        for (int i = 0; i < N; i++) if (_k[i].State != KS.Gone) Haptic(i, Haptics.Bell, 0.45f, false);
    }

    /// <summary>Gifts per pass: 6, one more for every 6 players, at most 12.</summary>
    public static int SantaGiftCount(int players) => Math.Clamp(6 + players / 6, 6, 12);

    /// <summary>A landing point on the main loop at arc length <paramref name="s"/>, lane 0..1 across the road; false when the spot is not
    /// plain drivable road for the gift's whole life (gap or open edge nearby, tunnel, jump ramp, an element, a timed floor, another road above).</summary>
    private bool SantaLanding(float s, float lane, out (float X, float Y, float Z) p)
    {
        p = default;
        s = _m.WrapS(s);
        var c = _m.PositionAt(s, 0f);
        float half = c.Half;
        if (half < 2.5f) return false;
        float d = (lane * 2f - 1f) * (half - 1.4f);
        var pl = _m.PositionAt(s, d);
        if (!pl.HasGround || !_m.PositionAt(s - 3f, d).HasGround || !_m.PositionAt(s + 3f, d).HasGround) return false;
        var tp = _m.Project(pl.X, pl.Z, -1, pl.Y);
        if (MathF.Abs(tp.S - s) > 4f && MathF.Abs(tp.S - s) < _m.Length - 4f) return false;    // projected onto another stretch of road
        if (MathF.Abs(tp.D) > tp.Half - 1f || !_m.HasGround(tp)) return false;
        if (_m.CeilingAt(tp) > 0f) return false;
        if (MathF.Abs(_m.Slope(tp) - _m.RoadSlope(tp)) > 1e-4f) return false;
        foreach (var e in _m.Elements)
        {
            if (e.Kind is RallyElementKind.BoostStrip or RallyElementKind.SlowStrip) continue;
            if (SDist(s, e.Smid) < e.Reach + 4f || (SDist(s, e.S0) < 4f || SDist(s, e.S1) < 4f) || InSpan(s, e.S0 - 4f, e.S1 + 4f)) return false;
        }
        float y = _m.GroundHeight(tp);
        for (int sec = 0; sec <= SantaSky.LifeTicks / Hz + 5; sec++)
            if (!_m.HasGroundAt(tp, _t + sec)) return false;
        // another road above the spot (a bridge or a shortcut's deck): the gift would fall through it
        foreach (var piece in _pieces)
            for (int k = 0; k < piece.Count; k++)
            {
                if (piece.Y[k] < y + 2.5f) continue;
                float dx = piece.X[k] - pl.X, dz = piece.Z[k] - pl.Z, r = piece.Half[k] + 2f;
                if (dx * dx + dz * dz < r * r) return false;
            }
        p = (pl.X, y, pl.Z);
        return true;
    }

    private float SDist(float a, float b)
    {
        float d = MathF.Abs(_m.WrapS(a) - _m.WrapS(b));
        return MathF.Min(d, _m.Length - d);
    }

    private bool InSpan(float s, float a, float b)
    {
        if (b - a >= _m.Length) return true;
        float rel = _m.WrapS(s - a);
        return rel <= b - a;
    }

    private void SantaPickups()
    {
        if (_santa.Gifts.Count == 0) return;
        for (int i = 0; i < N; i++)
        {
            var k = _k[i];
            if (k.State != KS.Racing || TickNo < _santaNextTake[i]) continue;
            var g = _santa.Touching(TickNo, k.X, k.Y, k.Z);
            if (g is null) continue;
            _santa.Take(g, TickNo);
            _santaNextTake[i] = TickNo + SantaSky.TakeCooldownTicks;
            Boost(k, GiftBoostSeconds, GiftBoostStrength);
            Emit("santaGift", i, g.Id);
            Haptic(i, Haptics.Boost, 0.7f);
        }
    }

    /// <summary>Dev/test/tool hook: a Santa gift already on the road at (x, y, z), ready from now on.</summary>
    public SantaSky.Gift DebugSantaGift(float x, float y, float z, int lifeTicks = SantaSky.LifeTicks) => _santa.Place(x, y, z, TickNo, lifeTicks);

    private SantaWire? SantaFrameWire() => _santa.Wire(TickNo);

    /// <summary>Phone view: the pass and the gifts within 250 m of the kart (about 5 s ahead at race speed).</summary>
    private SantaWire? SantaPhoneWire(bool full, float x, float z) => _santa.PhoneWire(TickNo, full, x, z, 250f);
}
