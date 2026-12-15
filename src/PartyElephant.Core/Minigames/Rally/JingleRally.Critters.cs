using PartyElephant.Core.Contracts;

namespace PartyElephant.Core.Minigames;

// The critters in the sim (RallyCritters.cs has the motion): a kart that touches a being is spun out or slowed (event "hazard", V = the
// element kind as a number), one that passes close by without a touch has dodged it ("dodge"), and the critters' telegraphs reach the
// broadcast as "critter" (V = kind) when a kart is near enough to see it: the reindeer gather, the snowman winds up, the penguins flap,
// the drums roll, the elf takes aim, the yeti roars ("roar"). Bots see the beings ahead (by skill: how early, how often they act) and
// either steer round them or ease off to let them pass.
public partial class JingleRally
{
    /// <summary>Top speed share inside the yeti's snow slide (a slow-strip effect while the kart is in it).</summary>
    public const float YetiSnowMult = 0.55f;
    /// <summary>A kart that comes this close (m, between the edges of the kart and the being) and passes without a touch has dodged it.</summary>
    public const float DodgeMargin = 1.5f;
    /// <summary>The most a critter hit adds to the kart's velocity (m/s).</summary>
    public const float MaxCritKnock = 7.2f;
    /// <summary>Kart height used against a critter's hit height (m).</summary>
    private const float CritKartHeight = 1.3f;

    private sealed class CritKart
    {
        public RallyElementRt? Near;          // the critter it came close to (a dodge once it is past, unless it was hit)
        public int DodgeCd, SnowCd;
        // the bot's plan to steer round the next critter: target offset at the critter's s on piece Piece, valid until Until
        public RallyTrackModel? Piece; public float S, Off; public int Until = -1;
        public int DecidedFor = -1, DecidedLap = -1; public bool Dodges;
    }
    private CritKart[] _ck = [];
    private static readonly int DebugCritKart = int.TryParse(Environment.GetEnvironmentVariable("RALLY_CRIT_DEBUG"), out int dk) ? dk : -1;
    private readonly Dictionary<RallyElementRt, int> _critPhase = new();

    private CritKart CK(int i)
    {
        if (_ck.Length != N) { var a = new CritKart[N]; for (int j = 0; j < N; j++) a[j] = j < _ck.Length ? _ck[j] : new CritKart(); _ck = a; }
        return _ck[i];
    }

    /// <summary>A kart on the critter's piece and within its reach (called from <see cref="ApplyElements"/> every substep).</summary>
    private void CritterTouch(int i, Kart k, RallyElementRt e, in TrackPos tp, float above)
    {
        var c = e.Critter!;
        var ck = CK(i);
        if (c.Kind == RallyElementKind.Yeti)
        {
            if (k.Grounded && RallyCritters.InSnow(c, _t, tp.S, tp.D, tp.Half))
            {
                if (k.Strip.Touch(YetiSnowMult, SpeedScale)) k.Strip.MarkEvent();
                if (ck.SnowCd == 0) { Emit("hazard", i, (int)e.Kind); Haptic(i, Haptics.Bump, 0.5f); }
                ck.SnowCd = 90;
            }
            PushByKart(i, k, e, above, k.Vx, k.Vz);
            return;
        }
        float kvx = k.Vx, kvz = k.Vz;
        bool hitNow = false;
        Span<CritterBody> bodies = stackalloc CritterBody[8];
        int n = RallyCritters.Bodies(c, _t, bodies);
        for (int b = 0; b < n; b++)
        {
            var body = KnockedBody(e, bodies[b]);
            if (above >= body.Top || above + CritKartHeight <= body.Bottom) continue;
            float dx = k.X - body.X, dz = k.Z - body.Z, r = body.R + KartRadius, d2 = dx * dx + dz * dz;
            if (d2 < r * r)
            {
                if (k.HazardCd == 0 && k.State == KS.Racing && !k.B.Tumbling) { CritterHit(i, k, e, body, dx, dz); hitNow = true; }
                ck.Near = null;
                break;
            }
            float rn = r + DodgeMargin;
            if (d2 < rn * rn && k.HazardCd == 0 && ck.Near is null) ck.Near = e;
        }
        // the kart pushes (and may knock) the beings it touches, by its mass and its speed before the hit (JingleRally.CritterPhysics.cs)
        PushByKart(i, k, e, above, kvx, kvz, hitNow);
    }

    /// <summary>The share of its speed a kart keeps when a critter or a hazard hits it: a heavy kart (the Snowplow) shoulders through and keeps
    /// more, a light one (Gingersnap) loses more (by the square root of its mass; mass 1 keeps <paramref name="keep"/>).</summary>
    internal static float HitKeep(RallyCar car, float keep) => 1f - (1f - keep) / MathF.Sqrt(car.Weight_);

    /// <summary>Spin-out ticks of such a hit: shorter for a heavy kart, longer for a light one (mass 1 spins <paramref name="seconds"/>).</summary>
    internal static int HitSpinTicks(RallyCar car, float seconds) => (int)(seconds / MathF.Sqrt(car.Weight_) * Hz);

    private void CritterHit(int i, Kart k, RallyElementRt e, in CritterBody body, float dx, float dz)
    {
        k.HazardCd = HazardCooldownTicks;
        float d = MathF.Max(MathF.Sqrt(dx * dx + dz * dz), 0.01f);
        if (body.Harm == CritterHarm.Spin)
        {
            k.SpinTicks = HitSpinTicks(k.Car, 0.9f); k.SpinRate = k.Om >= 0 ? 9f : -9f;
            float keep = HitKeep(k.Car, 0.55f);
            k.Vx *= keep; k.Vz *= keep; k.BoostTicks = 0; k.BoostStr = 0;
            // the being's own motion knocks the kart along (a reindeer at a trot, the rolling snowball, the swinging bauble), and away from its centre
            // (capped, so a hit near the edge does not throw the kart off the road)
            float kx = body.Vx * 0.45f + dx / d * 4.5f, kz = body.Vz * 0.45f + dz / d * 4.5f, kl = MathF.Sqrt(kx * kx + kz * kz);
            if (kl > MaxCritKnock) { kx *= MaxCritKnock / kl; kz *= MaxCritKnock / kl; }
            k.Vx += kx; k.Vz += kz;
            Haptic(i, Haptics.Hit, 0.9f);
        }
        else
        {
            // a bump and a wobble: penguins scatter, a toy soldier topples (the TV and phone draw that); the kart keeps going, slower
            k.SpinTicks = HitSpinTicks(k.Car, 0.3f); k.SpinRate = k.Om >= 0 ? 4.5f : -4.5f;
            float keep = HitKeep(k.Car, 0.68f);
            k.Vx *= keep; k.Vz *= keep;
            k.Vx += dx / d * 2.2f; k.Vz += dz / d * 2.2f;
            Haptic(i, Haptics.Bump, 0.75f);
        }
        if (k.Drifting) EndDrift(i, false);
        Emit("hazard", i, (int)e.Kind);
    }

    /// <summary>Once per tick: dodges (a kart that came close is now past the critter untouched), cooldowns, and the telegraph events.</summary>
    private void CritterTick()
    {
        CritterPhysicsTick();
        bool any = false;
        foreach (var p in _pieces) foreach (var e in p.Elements) if (e.Critter is not null) { any = true; break; }
        if (!any) return;
        for (int i = 0; i < N; i++)
        {
            var ck = CK(i); var k = _k[i];
            if (ck.DodgeCd > 0) ck.DodgeCd--;
            if (ck.SnowCd > 0) ck.SnowCd--;
            if (ck.Near is { } e)
            {
                if (k.State != KS.Racing || k.HazardCd > 0) { ck.Near = null; continue; }
                var m = k.M;
                if (!m.Elements.Contains(e)) { ck.Near = null; continue; }
                float ds = k.Tp.S - e.Smid;
                if (!m.IsOpen) ds -= MathF.Round(ds / m.Length) * m.Length;
                if (ds > e.Critter!.Radius + 4f && ds < 72f)
                {
                    ck.Near = null;
                    if (ck.DodgeCd == 0 && Speed(k) > 14f) { ck.DodgeCd = 3 * Hz; Emit("dodge", i, (int)e.Kind); }
                }
                else if (MathF.Abs(ds) > 108f) ck.Near = null;
            }
        }
        // telegraphs: when a critter starts to warn and a kart is within 216 m before it (or 36 m past), tell the broadcast who is about to meet it
        foreach (var p in _pieces)
            foreach (var e in p.Elements)
            {
                if (e.Critter is not { } c || c.Kind == RallyElementKind.PendulumGate) continue;
                int ph = RallyCritters.Phase(c, _t, out _);
                _critPhase.TryGetValue(e, out int was);
                _critPhase[e] = ph;
                if (ph != 1 || was == 1) continue;
                int best = -1; float bd = 999f;
                for (int i = 0; i < N; i++)
                {
                    var k = _k[i];
                    if (k.State != KS.Racing || k.M != p) continue;
                    float ds = e.Smid - k.Tp.S;
                    if (!p.IsOpen) ds -= MathF.Round(ds / p.Length) * p.Length;
                    if (ds > -36f && ds < 216f && ds < bd) { bd = ds; best = i; }
                }
                if (best >= 0) Emit(c.Kind == RallyElementKind.Yeti ? "roar" : "critter", best, (int)e.Kind);
            }
    }

    // ---------------------------------------------------------------- bots

    /// <summary>The bot's plan for the critters ahead: steer round the beings that will be on its line when it gets there (a coin per critter and lap,
    /// weighted by skill; the better ones look further ahead), and the speed to keep when there is no way round (it eases off and lets them pass).</summary>
    private float CritterSpeed(Kart k, RallyTrackModel m, float s, float v, float vt, RallyElementRt e, float skill)
    {
        var c = e.Critter!;
        int i = k.BotSeed;
        var ck = CK(i);
        float d = e.Smid - s;
        if (!m.IsOpen) d -= MathF.Round(d / m.Length) * m.Length;
        float look = 29f + 61f * Math.Clamp(skill, 0f, 1f);
        if (d < -4f || d > look + 36f) return vt;
        // decide once per critter and lap whether this bot reacts at all (the weaker ones often do not)
        if (ck.DecidedFor != e.Index || ck.DecidedLap != k.LapsDone)
        {
            ck.DecidedFor = e.Index; ck.DecidedLap = k.LapsDone;
            ck.Dodges = Trait(i, (uint)(0xC417 + e.Index * 131 + k.LapsDone * 977)) < 0.3f + 0.65f * Math.Clamp(skill, 0f, 1f);
        }
        if (!ck.Dodges || d > look) return vt;
        float ta = MathF.Max(0f, d) / MathF.Max(v, 11f);
        float baseOff = BotOffset(k, m, e.Smid, true);
        float half = c.Half, lim = half - 1.9f;
        // blocked lateral spans at the critter around the arrival time
        Span<(float Lo, float Hi)> blocked = stackalloc (float, float)[24];
        int nb = 0;
        Span<CritterBody> bodies = stackalloc CritterBody[8];
        for (float dt = -0.5f; dt <= 0.51f && nb < blocked.Length - 8; dt += 0.25f)
        {
            float t2 = _t + MathF.Max(0f, ta + dt);
            if (c.Kind == RallyElementKind.Yeti)
            {
                if (RallyCritters.SnowCover(c, t2) > 0f || RallyCritters.Phase(c, t2, out _) == 1)
                {
                    float inner = c.Side * half * (1f - 2f * c.Cover);
                    blocked[nb++] = c.Side > 0 ? (inner - 1.2f, half + 2f) : (-half - 2f, inner + 1.2f);
                }
                continue;
            }
            int n = RallyCritters.Bodies(c, t2, bodies);
            for (int b = 0; b < n && nb < blocked.Length; b++)
            {
                var body = bodies[b];
                if (body.Bottom > CritKartHeight + 0.2f) continue;
                float dx = body.X - c.Ox, dz = body.Z - c.Oz;
                float along = dx * c.Tx + dz * c.Tz;
                if (MathF.Abs(along) > body.R + 4f) continue;
                float lat = dx * c.Nx + dz * c.Nz, w = body.R + KartRadius + 0.9f;
                blocked[nb++] = (lat - w, lat + w);
            }
        }
        // where the kart will really be: it lags its line, so close in it is nearer where it is now than where the line says
        float lag = Math.Clamp(d / 54f, 0f, 1f);
        var at = m.PositionAt(s, 0);
        float here = (k.X - at.X) * -at.Tz + (k.Z - at.Z) * at.Tx;
        float lo = MathF.Min(baseOff, here + (baseOff - here) * lag), hi = MathF.Max(baseOff, here + (baseOff - here) * lag);
        bool planLive = ck.Until >= TickNo && ck.Piece == m && MathF.Abs(ck.S - e.Smid) < 1f;
        if (planLive) { lo = MathF.Min(lo, ck.Off); hi = MathF.Max(hi, ck.Off); }
        bool hit = false;
        for (int b = 0; b < nb; b++) if (hi > blocked[b].Lo && lo < blocked[b].Hi) { hit = true; break; }
        if (DebugCritKart == i) Console.WriteLine($"[crit] t={_t:F2} k{i} {e.Data.Id} d={d:F1} v={v:F1} base={baseOff:F1} D={k.Tp.D:F1} hit={hit} nb={nb} plan={(planLive ? ck.Off : float.NaN):F1}");
        if (!hit) { if (planLive) return vt; ck.Until = -1; return vt; }
        // a live swerve whose offset is still clear is kept (no dithering from side to side)
        if (planLive)
        {
            bool still = true;
            for (int b = 0; b < nb; b++) if (ck.Off > blocked[b].Lo && ck.Off < blocked[b].Hi) { still = false; break; }
            if (still) { ck.Until = TickNo + 30; return vt; }
        }
        // the nearest free offset on the road, if there is one
        float from = here + (baseOff - here) * lag;
        float bestOff = float.NaN, bestCost = 1e9f;
        for (float o = -lim; o <= lim; o += 0.5f)
        {
            bool free = true;
            for (int b = 0; b < nb; b++) if (o > blocked[b].Lo && o < blocked[b].Hi) { free = false; break; }
            if (!free) continue;
            float cost = MathF.Abs(o - from);
            if (cost < bestCost) { bestCost = cost; bestOff = o; }
        }
        // a swerve wider than the road allows at this distance is not taken: ease off instead
        float room = MathF.Max(d, 1f) * (0.35f + 0.25f * skill);
        if (!float.IsNaN(bestOff) && bestCost <= room + 1f)
        {
            ck.Piece = m; ck.S = e.Smid; ck.Off = bestOff; ck.Until = TickNo + 30;
            return vt;
        }
        float dare = DebugPlainBots ? 0f : 5.4f * k.Pers.Risk;
        return MathF.Min(vt, d < 22f ? 9f + dare : 18f + dare);
    }

    /// <summary>Whether the bot has a live swerve round a critter on this piece.</summary>
    private bool CritterSwerving(Kart k, RallyTrackModel m)
    {
        int i = k.BotSeed;
        return i >= 0 && i < _ck.Length && _ck[i].Until >= TickNo && _ck[i].Piece == m;
    }

    /// <summary>The sideways bend of the bot's line toward its critter swerve at <paramref name="s"/> (0 when it has none): eased in over the 54 m before
    /// the critter, held across it, eased out over 29 m after.</summary>
    private float CritterBend(Kart k, RallyTrackModel m, float s, float off)
    {
        if (_ck.Length == 0) return off;
        int i = k.BotSeed;
        if (i < 0 || i >= _ck.Length) return off;
        var ck = _ck[i];
        if (ck.Until < TickNo || ck.Piece != m) return off;
        float d = ck.S - s;
        if (!m.IsOpen) d -= MathF.Round(d / m.Length) * m.Length;
        float w = d > 54f ? 0f : d > 11f ? 1f - (d - 11f) / 43f : d > -7f ? 1f : d > -36f ? 1f - (-7f - d) / 29f : 0f;
        if (w <= 0f) return off;
        w = w * w * (3f - 2f * w);
        return off + (ck.Off - off) * w;
    }
}
