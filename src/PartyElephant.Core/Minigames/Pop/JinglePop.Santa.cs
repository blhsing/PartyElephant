using PartyElephant.Core.Contracts;

namespace PartyElephant.Core.Minigames;

/// <summary>
/// Santa's flyover in Jingle Pop (docs/POP.md "Santa's flyover"): about once a minute (never in practice) the sleigh crosses the arena under the dome
/// and drops gifts onto plain floors. A kart with a free item slot that drives through a landed gift gets an item, exactly like an item box.
/// </summary>
public partial class JinglePop
{
    /// <summary>Sleigh height above the highest floor (m) and its least flying time (s).</summary>
    public const float SantaAltitude = 13f, SantaMinSeconds = 12f, SantaSpeed = 13f;      // a slow, readable pass over the arena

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
        var times = new List<int>();
        float t = 20f + SantaSky.U(Seed, 0x5B01) * 25f;
        for (int j = 0; j < 12; j++)
        {
            if (t * Hz > _limitTicks - (SantaMinSeconds + 10f) * Hz) break;
            times.Add((int)MathF.Round(t * Hz));
            t += 45f + SantaSky.U(Seed, (uint)(0x5B10 + j)) * 15f;
        }
        _santaTimes = times.ToArray();
    }

    private void SantaTick()
    {
        while (_santaNext < _santaTimes.Length && TickNo >= _santaTimes[_santaNext] && !_santa.Flying)
        {
            int pass = ++_santaNext;
            if (Options.SantaAt is not null || _limitTicks - TickNo > (SantaMinSeconds + 10f) * Hz) { SantaBegin(pass); break; }
        }
        _santa.Tick(TickNo, (kind, v) => Emit(kind, -1, v));
        SantaPickups();
    }

    private void SantaBegin(int pass)
    {
        float R = _m.Radius;
        float top = 0f;
        foreach (var f in _m.Floors) top = MathF.Max(top, MathF.Max(f.Y, f.LiftY));
        foreach (var r in _m.Ramps) top = MathF.Max(top, MathF.Max(r.Y0, r.Y1));
        foreach (var s in _m.Spirals) top = MathF.Max(top, MathF.Max(s.Y0, s.Y1));
        float alt = top + SantaAltitude;
        // a chord across the arena, a little off the centre, at a seeded angle
        float ang = SantaSky.U(Seed, (uint)(0x5B20 + pass * 7)) * MathF.Tau;
        float off = (SantaSky.U(Seed, (uint)(0x5B21 + pass * 7)) - 0.5f) * 0.4f * R;
        float dx = MathF.Sin(ang), dz = -MathF.Cos(ang), nx = -dz, nz = dx;
        float half = 0.85f * R;
        const int pts = 9;
        var path = new float[pts * 3];
        for (int j = 0; j < pts; j++)
        {
            float u = j / (float)(pts - 1), a = (u * 2f - 1f) * half;
            path[j * 3] = nx * off + dx * a; path[j * 3 + 1] = alt + 4f * MathF.Sin(MathF.PI * u); path[j * 3 + 2] = nz * off + dz * a;
        }
        int dur = (int)MathF.Round(MathF.Max(SantaMinSeconds, new SantaCurve(path).Length / SantaSpeed) * Hz);
        int t0 = TickNo, t1 = TickNo + dur;

        int n = JingleRally.SantaGiftCount(N);
        var lands = new List<(float X, float Y, float Z)>();
        for (int j = 0; j < n; j++)
        {
            for (int attempt = 0; attempt < 16; attempt++)
            {
                uint salt = (uint)(0x5B30 + pass * 211 + j * 17 + attempt * 3);
                float u = 0.1f + 0.8f * (j + SantaSky.U(Seed, salt)) / n;
                float a = (u * 2f - 1f) * half, side = (SantaSky.U(Seed, salt + 1) - 0.5f) * MathF.Min(30f, 0.8f * R);
                float x = nx * (off + side) + dx * a, z = nz * (off + side) + dz * a;
                int land = t0 + (int)(u * dur) + SantaSky.FallMaxTicks;
                if (SantaLanding(x, z, land, out float y) && !lands.Any(q => (q.X - x) * (q.X - x) + (q.Z - z) * (q.Z - z) < 9f)) { lands.Add((x, y, z)); break; }
            }
        }
        _santa.Begin(pass, t0, t1, path, lands, Seed);
        Emit("santaStart", -1, pass);
        for (int i = 0; i < N; i++) if (_k[i].State is KS.Alive or KS.Gremlin) Haptic(i, Haptics.Bell, 0.45f, false);
    }

    /// <summary>A landing spot: the topmost surface at (x, z) is a plain floor (no lift, no trapdoor, no ice plate, conveyor or other element), clear of solids
    /// and spinning poles, and stays inside the open zone for the gift's whole life.</summary>
    private bool SantaLanding(float x, float z, int landTick, out float y)
    {
        y = 0f;
        float r = MathF.Sqrt(x * x + z * z);
        float open = MathF.Min(_m.Radius, MathF.Min(ClosedRadiusAt(landTick), ClosedRadiusAt(landTick + SantaSky.LifeTicks)));
        if (r > open - 3f) return false;
        var g = _m.GroundAt(x, z, 500f, _dyn);
        if (!g.Has || g.Kind != 0) return false;
        var f = _m.Floors[g.Index];
        if (f.LiftPeriod > 0f || f.TrapPeriod > 0f || !PopGeom.Contains(f, x, z, -1.5f)) return false;
        if (_m.BlockedBelow(x, z, g.Y)) return false;
        for (int s = 0; s < _m.Solids.Length; s++)
        {
            var so = _m.Solids[s];
            if (so.Spin != 0f)
            {
                float rs = MathF.Sqrt(so.X * so.X + so.Z * so.Z);
                if (MathF.Abs(r - rs) < _sbr[s] + 2f) return false;
                continue;
            }
            if (so.Y1 > g.Y + 0.3f && PopGeom.Contains(so, x, z, 1.5f)) return false;
        }
        foreach (var e in _m.Elements)
        {
            if (e.Code is PopEl.Boost or PopEl.Slow) continue;
            float ex = x - e.X, ez = z - e.Z;
            bool near = e.Code is PopEl.Blade or PopEl.Arm or PopEl.Icicle ? ex * ex + ez * ez < e.Reach * e.Reach   // swept circle
                : PopGeom.Contains(e.Data, x, z, 2f);                                                                // footprint (cannons: the body, not the range)
            if (near) return false;
        }
        foreach (var b in _m.Boxes)
        {
            var (bx, bz) = _m.BoxPos(b, _clock);
            if ((bx - x) * (bx - x) + (bz - z) * (bz - z) < 9f) return false;
        }
        y = g.Y;
        return true;
    }

    private void SantaPickups()
    {
        if (_santa.Gifts.Count == 0) return;
        for (int i = 0; i < N; i++)
        {
            var k = _k[i];
            if (k.State != KS.Alive || TickNo < _santaNextTake[i]) continue;
            int slot = k.Item[0] < 0 ? 0 : k.Item[1] < 0 ? 1 : -1;
            if (slot < 0) continue;
            var g = _santa.Touching(TickNo, k.X, k.Y, k.Z);
            if (g is null) continue;
            _santa.Take(g, TickNo);
            _santaNextTake[i] = TickNo + SantaSky.TakeCooldownTicks;
            PickUp(i, -1, slot);
            Emit("santaGift", i, g.Id);
        }
    }

    /// <summary>Dev/test/tool hook: a Santa gift already on the floor at (x, z), ready from now on.</summary>
    public SantaSky.Gift DebugSantaGift(float x, float z, int lifeTicks = SantaSky.LifeTicks)
    {
        var g = _m.GroundAt(x, z, 500f, _dyn);
        return _santa.Place(x, g.Has ? g.Y : 0f, z, TickNo, lifeTicks);
    }
}
