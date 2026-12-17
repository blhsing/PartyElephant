using PartyElephant.Core.Contracts;

namespace PartyElephant.Core.Minigames;

// Talents in Jingle Rally (button D, one per player, recharged every 40 s): the six of Jingle Pop (KartTalents), made for a race.
// docs/RALLY.md "Talents".
//   Sugar Rush  1.6 s boost at full strength; a kart it runs into is shoved aside (ram flag).
//   Group Hug   the rivals within 14 m steer into the nearest other rival of the hug for 2 s (off their line, into each other); the caster
//               is never a target. A lone rival wobbles. Two of them that touch are knocked apart and wobble.
//   Ice Rink    a 4.5 m ice patch on the road 5 m behind the kart for 8 s: grip x0.25 for every kart but its owner.
//   Tow Hook    the kart directly ahead within 60 m is tethered for 1.2 s: it is held to 75 % of its speed while the tower is pulled up to it;
//               when the tether lets go (time, or the tower got past) the tower slingshots (0.8 s boost). The tower still has to overtake.
//               With nobody to hook (the leader, the next kart too far or already hooked) the slingshot comes at once.
//   Soot Cloud  the rivals within 12 m are sooted for 3 s (a smudge on the TV and their phone; no effect on the physics).
//   Switcheroo  swaps places with the kart directly ahead when it is within 30 m along the road; else (the leader, the next kart too far)
//               a 1 s dash forward. A charged talent always fires.
public partial class JingleRally
{
    public const float RinkRadius = 4.5f, RinkBack = 5f, RinkSeconds = 8f, RinkGrip = 0.25f;
    public const float TowRange = 60f, TowSeconds = 1.2f, TowHold = 0.75f, TowPull = 9f, SlingshotSeconds = 0.8f, SlingshotStrength = 0.9f;
    public const float SwitchRange = 30f;
    /// <summary>The Switcheroo with nobody within <see cref="SwitchRange"/> ahead: a dash forward instead (boost seconds, strength).</summary>
    public const float SwitchDashSeconds = 1f, SwitchDashStrength = 0.9f;
    /// <summary>A talent press while the kart cannot use it (rolling over, falling, carried back) is kept this long (1 s).</summary>
    public const int TalentQueueTicks = 60;
    public const float ShoveSpeed = 7f, ShoveMinInto = 2f;
    public const int ShoveCooldownTicks = 30;
    /// <summary>Group Hug never steers a kart off the road: within this many metres of an edge the driver (or bot) keeps the wheel.</summary>
    public const float HugEdgeMargin = 2.5f, HugLookAhead = 1f;
    /// <summary>Share of the wheel the Group Hug takes in Rally (the rest stays with the driver, so the swerve is a pull, not a takeover).</summary>
    public const float HugPull = 0.6f;

    private sealed class Rink { public int Owner, Age, Life; public float X, Y, Z, R; }
    private readonly List<Rink> _rinks = new();

    private void TalentInit()
    {
        _rinks.Clear();
        var o = Options;
        for (int i = 0; i < N; i++)
        {
            var k = _k[i];
            int ix = o.Talents != null && o.Talents.TryGetValue(P[i].PlayerId, out var t) ? KartTalents.IndexOf(t) : -1;
            k.Talent = ix >= 0 ? ix : (int)(Trait(i, 0x7A1) * KartTalents.Ids.Length) % KartTalents.Ids.Length;     // the same seeded default as Jingle Pop
            k.Paint = o.Paints != null && o.Paints.TryGetValue(P[i].PlayerId, out int pa) && KartPaints.IsValid(pa) ? pa
                : ((P[i].Slot % KartPaints.Count) + KartPaints.Count) % KartPaints.Count;
        }
    }

    /// <summary>Talent timers, once per tick for every kart (ReadInput).</summary>
    private static void TalentTimers(Kart k)
    {
        if (k.TalentCd > 0) k.TalentCd--;
        if (k.RamTicks > 0) k.RamTicks--;
        if (k.Love > 0 && --k.Love == 0) k.HugBy = -1;
        if (k.Wobble > 0) k.Wobble--;
        if (k.HugKnockCd > 0) k.HugKnockCd--;
        if (k.Soot > 0) k.Soot--;
        if (k.ShoveCd > 0) k.ShoveCd--;
    }

    /// <summary>Group Hug steering (ReadInput, racing karts): toward the nearest other kart of the same hug; alone or just knocked, a wobble.</summary>
    private void HugSteer(int i, Kart k)
    {
        float rate = (k.Tp.D - k.HugPrevD) * Hz; k.HugPrevD = k.Tp.D;          // sideways speed across the road (m/s)
        if (k.SpinTicks > 0 || k.B.Tumbling || (k.Love <= 0 && k.Wobble <= 0)) return;
        // never over the side (bridges, drops): near an edge, or heading for one within a second, the driver (or bot) keeps the wheel
        float room = k.Tp.Half - HugEdgeMargin;
        if (MathF.Abs(k.Tp.D) > room || MathF.Abs(k.Tp.D + Math.Clamp(rate, -15f, 15f) * HugLookAhead) > room) return;
        if (k.Love > 0)
        {
            int pj = k.Wobble > 0 ? -1 : HugPartner(i);
            if (pj >= 0) k.Steer = k.Steer + (KartTalents.HugSteer(k.Steer, k.Psi, _k[pj].X - k.X, _k[pj].Z - k.Z) - k.Steer) * HugPull;
            else k.Steer = Math.Clamp(k.Steer * 0.4f + KartTalents.Wobble(TickNo, i), -1f, 1f);
        }
        else if (k.Wobble > 0) k.Steer = Math.Clamp(k.Steer * 0.5f + KartTalents.Wobble(TickNo, i) * 0.7f, -1f, 1f);     // shoved by a Sugar Rush
    }

    private int HugPartner(int i)
    {
        var k = _k[i];
        int best = -1; float bd = float.MaxValue;
        for (int j = 0; j < N; j++)
        {
            var o = _k[j];
            if (j == i || o.Love <= 0 || o.HugBy != k.HugBy || o.State != KS.Racing || MathF.Abs(o.Y - k.Y) > 3f) continue;     // same level only (not the road under a bridge)
            float dx = o.X - k.X, dz = o.Z - k.Z, d = dx * dx + dz * dz;
            if (d < bd) { bd = d; best = j; }
        }
        return best;
    }

    /// <summary>A kart that can take part in a talent as the other side: racing, on its wheels, not finished.</summary>
    private static bool Targetable(Kart o) => o.State == KS.Racing && !o.B.Tumbling;

    /// <summary>The kart directly ahead of <paramref name="i"/> in the race (the smallest lead in progress), when it is at most
    /// <paramref name="range"/> metres ahead along the road (and not much farther in a straight line). -1 when there is none in range.</summary>
    private int KartAhead(int i, float range)
    {
        var k = _k[i];
        int best = -1; float bg = float.MaxValue;
        for (int j = 0; j < N; j++)
        {
            if (j == i) continue;
            var o = _k[j];
            if (o.State != KS.Racing) continue;
            float gap = o.Tot - k.Tot;
            if (gap <= 0f || gap >= bg) continue;
            bg = gap; best = j;
        }
        if (best < 0 || bg > range || !Targetable(_k[best])) return -1;
        float dx = _k[best].X - k.X, dz = _k[best].Z - k.Z;
        return dx * dx + dz * dz <= (range + 10f) * (range + 10f) ? best : -1;
    }

    /// <summary>A kart that can use its talent right now: racing and on its wheels.</summary>
    private static bool TalentFree(Kart k) => k.State == KS.Racing && !k.B.Tumbling;

    /// <summary>Button D (a new press): use the talent if it is charged. A charged talent always does something: the Tow Hook and the
    /// Switcheroo with nobody ahead in range sling the kart forward instead (a boost), so the press is never lost. Pressed while the kart is
    /// rolling over, falling or carried back by the elf, it is kept for <see cref="TalentQueueTicks"/> and used once the kart can.</summary>
    private void UseTalent(int i)
    {
        var k = _k[i];
        if (Options.NoTalents || k.TalentCd > 0) return;
        if (!TalentFree(k))
        {
            if (k.State is KS.Racing or KS.Falling or KS.Carried) k.TalentQueue = TalentQueueTicks;
            return;
        }
        k.TalentQueue = 0;
        switch (k.Talent)
        {
            case KartTalents.SugarRush:
                Boost(k, KartTalents.SugarRushSeconds, 1f);
                k.RamTicks = Math.Max(k.RamTicks, (int)(KartTalents.SugarRushSeconds * Hz));
                Haptic(i, Haptics.Boost, 0.8f);
                break;
            case KartTalents.GroupHug:
                for (int j = 0; j < N; j++)
                {
                    var o = _k[j];
                    if (j == i || !Targetable(o) || o.GhostTicks > 0) continue;
                    float dx = o.X - k.X, dz = o.Z - k.Z;
                    if (dx * dx + dz * dz > KartTalents.HugRange * KartTalents.HugRange || MathF.Abs(o.Y - k.Y) > 4f) continue;
                    o.Love = (int)(KartTalents.HugSeconds * Hz); o.HugBy = i; o.Wobble = 0;
                    Haptic(j, Haptics.Warning, 0.5f);
                }
                break;
            case KartTalents.IceRink:
                {
                    float fx = MathF.Sin(k.Psi), fz = -MathF.Cos(k.Psi);
                    float x = k.X - fx * RinkBack, z = k.Z - fz * RinkBack;
                    var tp = k.M.Project(x, z, k.Seg, k.Y);
                    float y = k.M.HasGroundAt(tp, _t) ? k.M.GroundHeight(tp) : k.Y;
                    _rinks.Add(new Rink { Owner = i, X = x, Y = y, Z = z, R = RinkRadius, Life = (int)(RinkSeconds * Hz) });
                    break;
                }
            case KartTalents.TowHook:
                {
                    int t = KartAhead(i, TowRange);
                    if (t < 0 || _k[t].TowedBy >= 0)
                    {
                        // nobody to hook (the leader, the kart ahead too far or already hooked): the hook bites the road ahead and slings
                        // the kart on at once
                        Boost(k, SlingshotSeconds, SlingshotStrength);
                        Emit("slingshot", i);
                        Haptic(i, Haptics.Boost, 0.7f);
                        break;
                    }
                    var o = _k[t];
                    k.TowTarget = t; k.TowTicks = (int)(TowSeconds * Hz);
                    o.TowedBy = i; o.TowCap = MathF.Sqrt(o.Vx * o.Vx + o.Vz * o.Vz) * TowHold;
                    Emit2("tow", i, t);
                    Haptic(t, Haptics.Hit, 0.6f);
                    break;
                }
            case KartTalents.SootCloud:
                for (int j = 0; j < N; j++)
                {
                    var o = _k[j];
                    if (j == i || !Targetable(o)) continue;
                    float dx = o.X - k.X, dz = o.Z - k.Z;
                    if (dx * dx + dz * dz <= KartTalents.SootRange * KartTalents.SootRange && MathF.Abs(o.Y - k.Y) < 4f) o.Soot = (int)(KartTalents.SootSeconds * Hz);
                }
                break;
            case KartTalents.Switcheroo:
                {
                    int t = KartAhead(i, SwitchRange);
                    if (t < 0)
                    {
                        // nobody within reach ahead (the leader, or the next kart too far): a dash forward instead
                        Boost(k, SwitchDashSeconds, SwitchDashStrength);
                        Haptic(i, Haptics.Boost, 0.7f);
                        break;
                    }
                    Swap(i, t);
                    Emit2("switch", i, t);
                    Haptic(t, Haptics.Hit, 0.6f);
                    break;
                }
        }
        k.TalentCd = KartTalents.CooldownTicks;
        Emit("talent", i, k.Talent);       // V = the talent (KartTalents index)
        Haptic(i, Haptics.Dash, 0.6f);
    }

    /// <summary>Switcheroo: the two karts trade places on the road (position, heading, motion, road piece and race progress); nothing else changes.</summary>
    private void Swap(int a, int b)
    {
        var ka = _k[a]; var kb = _k[b];
        if (ka.Drifting) EndDrift(a, false);
        if (kb.Drifting) EndDrift(b, false);
        (ka.X, kb.X) = (kb.X, ka.X); (ka.Y, kb.Y) = (kb.Y, ka.Y); (ka.Z, kb.Z) = (kb.Z, ka.Z);
        (ka.Psi, kb.Psi) = (kb.Psi, ka.Psi); (ka.Om, kb.Om) = (kb.Om, ka.Om);
        (ka.Vx, kb.Vx) = (kb.Vx, ka.Vx); (ka.Vz, kb.Vz) = (kb.Vz, ka.Vz); (ka.Vy, kb.Vy) = (kb.Vy, ka.Vy);
        (ka.Grounded, kb.Grounded) = (kb.Grounded, ka.Grounded); (ka.VyG, kb.VyG) = (kb.VyG, ka.VyG); (ka.AirTicks, kb.AirTicks) = (kb.AirTicks, ka.AirTicks);
        (ka.M, kb.M) = (kb.M, ka.M); (ka.Seg, kb.Seg) = (kb.Seg, ka.Seg); (ka.Tp, kb.Tp) = (kb.Tp, ka.Tp); (ka.PrevS, kb.PrevS) = (kb.PrevS, ka.PrevS);
        (ka.Tot, kb.Tot) = (kb.Tot, ka.Tot); (ka.LapsDone, kb.LapsDone) = (kb.LapsDone, ka.LapsDone); (ka.NextCp, kb.NextCp) = (kb.NextCp, ka.NextCp);
        (ka.Surface, kb.Surface) = (kb.Surface, ka.Surface);
        ka.Strip.Clear(); kb.Strip.Clear();
        ka.B.Reset(); kb.B.Reset();
        ka.StuckRef = ka.Tot; kb.StuckRef = kb.Tot; ka.StuckTicks = kb.StuckTicks = 0; ka.WrongWay = kb.WrongWay = 0;
    }

    /// <summary>Grip share of the ice rinks under a grounded kart (1 = none; its own rink never counts).</summary>
    private float RinkGripAt(int i, Kart k)
    {
        if (_rinks.Count == 0 || !k.Grounded) return 1f;
        foreach (var r in _rinks)
        {
            if (r.Owner == i || MathF.Abs(k.Y - r.Y) > 1f) continue;
            float dx = k.X - r.X, dz = k.Z - r.Z;
            if (dx * dx + dz * dz < r.R * r.R) return RinkGrip;
        }
        return 1f;
    }

    /// <summary>After the physics substeps: the tow tethers and the rinks' lives.</summary>
    private void TalentsAfterStep()
    {
        for (int i = 0; i < N; i++)
        {
            var k = _k[i];
            if (k.TowTicks <= 0) continue;
            int t = k.TowTarget;
            var o = t >= 0 && t < N ? _k[t] : null;
            bool hold = o != null && k.State == KS.Racing && o.State == KS.Racing && o.TowedBy == i && k.Tot < o.Tot;
            if (hold)
            {
                float dx = o!.X - k.X, dz = o.Z - k.Z, d = MathF.Sqrt(dx * dx + dz * dz);
                if (d > TowRange + 15f) hold = false;
                else
                {
                    // the target is held back to a share of its speed when hooked (on the ground only: a kart in the air keeps the speed
                    // it needs to clear its jump, and on the run-up to a jump the hold never goes below the speed that clears it)
                    float sp = MathF.Sqrt(o.Vx * o.Vx + o.Vz * o.Vz), cap = MathF.Max(o.TowCap, JumpFloor(o, o.M, o.Tp.S));
                    if (o.Grounded && sp > cap && sp > 1e-3f) { float f = cap / sp; o.Vx *= f; o.Vz *= f; }
                    // the tower is reeled forward (its top speed lifted a little while it is): on the ground only, and only the part of
                    // the rope that points ahead of it, so the rope never drags it sideways off the road
                    if (d > 1f && k.Grounded)
                    {
                        float fx = MathF.Sin(k.Psi), fz = -MathF.Cos(k.Psi), along = (dx * fx + dz * fz) / d;
                        if (along > 0f) { k.Vx += fx * along * TowPull * Dt; k.Vz += fz * along * TowPull * Dt; }
                    }
                    if (k.Grounded && k.BoostTicks < 2) { k.BoostTicks = 2; k.BoostStr = MathF.Max(k.BoostStr, 0.5f); }
                }
            }
            if (!hold || --k.TowTicks <= 0) ReleaseTow(i, k, slingshot: k.State == KS.Racing);
        }
        for (int n = _rinks.Count - 1; n >= 0; n--)
            if (++_rinks[n].Age >= _rinks[n].Life) _rinks.RemoveAt(n);
    }

    private void ReleaseTow(int i, Kart k, bool slingshot)
    {
        if (k.TowTarget >= 0 && k.TowTarget < N && _k[k.TowTarget].TowedBy == i) _k[k.TowTarget].TowedBy = -1;
        k.TowTicks = 0; k.TowTarget = -1;
        if (!slingshot) return;
        Boost(k, SlingshotSeconds, SlingshotStrength);
        Emit("slingshot", i);
        Haptic(i, Haptics.Boost, 0.7f);
    }

    /// <summary>Talent side of a kart-kart contact (Collide, every contact): the Sugar Rush shove and the Group Hug knock.</summary>
    private void TalentContact(in KartContact.Contact c)
    {
        int a = c.A, b = c.B;
        var ka = _k[a]; var kb = _k[b];
        // Sugar Rush: the rammer shoves the kart it runs into aside (n points from B to A)
        if (ka.RamTicks > 0 && c.AInto > ShoveMinInto && kb.ShoveCd == 0) Shove(a, b, -c.Nx, -c.Nz, c.Closing);
        else if (kb.RamTicks > 0 && c.BInto > ShoveMinInto && ka.ShoveCd == 0) Shove(b, a, c.Nx, c.Nz, c.Closing);
        // Group Hug: two karts of the same hug knock each other off their line
        if (ka.Love > 0 && kb.Love > 0 && ka.HugBy == kb.HugBy && ka.HugBy >= 0 && c.Closing > KartTalents.HugKnockMin && ka.HugKnockCd == 0 && kb.HugKnockCd == 0)
        {
            ka.HugKnockCd = kb.HugKnockCd = KartTalents.HugKnockCooldown;
            ka.Wobble = kb.Wobble = KartTalents.HugWobbleTicks;
            ka.Vx += c.Nx * KartTalents.HugShove; ka.Vz += c.Nz * KartTalents.HugShove;
            kb.Vx -= c.Nx * KartTalents.HugShove; kb.Vz -= c.Nz * KartTalents.HugShove;
            if (ka.Drifting) EndDrift(a, false);
            if (kb.Drifting) EndDrift(b, false);
            Emit2("hugBump", a, b);
            Haptic(a, Haptics.Bump, 0.5f); Haptic(b, Haptics.Bump, 0.5f);
        }
    }

    private void Shove(int rammer, int victim, float nx, float nz, float closing)
    {
        var v = _k[victim];
        v.ShoveCd = ShoveCooldownTicks;
        v.Vx += nx * ShoveSpeed; v.Vz += nz * ShoveSpeed;
        v.Wobble = Math.Max(v.Wobble, 20);
        if (v.Drifting) EndDrift(victim, false);
        Emit2("shove", victim, rammer, R2(closing));
        Haptic(victim, Haptics.Hit, 0.8f);
        Haptic(rammer, Haptics.Bump, 0.5f);
    }

    /// <summary>Wire status bits (KartTalents.Fx*), null = none.</summary>
    private static int? TalentFx(Kart k)
    {
        int b = (k.Love > 0 ? KartTalents.FxLove : 0) | (k.Soot > 0 ? KartTalents.FxSoot : 0) | (k.TowTicks > 0 ? KartTalents.FxTow : 0)
            | (k.RamTicks > 0 ? KartTalents.FxRam : 0) | (k.TowedBy >= 0 ? KartTalents.FxTowed : 0);
        return b == 0 ? null : b;
    }

    private RallyRink[]? RinkWire()
    {
        if (_rinks.Count == 0) return null;
        var a = new RallyRink[_rinks.Count];
        for (int n = 0; n < a.Length; n++)
        {
            var r = _rinks[n];
            a[n] = new RallyRink(P[r.Owner].PlayerId, R2(r.X), R2(r.Y), R2(r.Z), R2(r.R), R2(r.Age / (float)r.Life));
        }
        return a;
    }

    // ---------------- bots ----------------

    /// <summary>Whether a bot presses its talent now (not Easy bots; a simple rule per talent, no randomness so the bots' other choices do not change).</summary>
    private bool BotWantsTalent(int i, Kart k)
    {
        if (k.TalentCd > 0 || !k.Grounded || k.B.Tumbling || k.SpinTicks > 0 || TickNo < 3 * Hz || (TickNo + i) % 15 != 0) return false;
        float sp = MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz);
        int Near(float r)
        {
            int c = 0;
            for (int j = 0; j < N; j++)
            {
                if (j == i || !Targetable(_k[j]) || _k[j].GhostTicks > 0) continue;
                float dx = _k[j].X - k.X, dz = _k[j].Z - k.Z;
                if (dx * dx + dz * dz < r * r) c++;
            }
            return c;
        }
        switch (k.Talent)
        {
            case KartTalents.SugarRush:
                return sp > 14f && MathF.Abs(k.M.LineCurvature(k.Tp.S + 25f)) < 1f / 220f && MathF.Abs(k.M.LineCurvature(k.Tp.S + 50f)) < 1f / 220f;
            case KartTalents.GroupHug: return Near(KartTalents.HugRange - 1f) >= 2;
            case KartTalents.IceRink:
                for (int j = 0; j < N; j++) { var o = _k[j]; if (j != i && Targetable(o) && k.Tot - o.Tot is > 2f and < 16f) return true; }
                return false;
            case KartTalents.TowHook: { int t = KartAhead(i, TowRange - 5f); return t >= 0 && _k[t].Tot - k.Tot > 10f && _k[t].TowedBy < 0; }
            case KartTalents.SootCloud: return Near(KartTalents.SootRange - 1f) >= 2;
            case KartTalents.Switcheroo: { int t = KartAhead(i, SwitchRange - 2f); return t >= 0 && _k[t].Tot - k.Tot > 8f; }
        }
        return false;
    }

    // ---------------- read-out for tests and tools ----------------

    /// <summary>Talent read-out of one kart: its talent id, the recharge seconds left, and the effects on it.</summary>
    public RallyTalentInfo TalentInfo(int playerId)
    {
        int i = Index[playerId]; var k = _k[i];
        int partner = k.Love > 0 ? HugPartner(i) : -1;
        return new RallyTalentInfo(KartTalents.IdOf(k.Talent), k.TalentCd * Dt, k.Love > 0, k.HugBy >= 0 ? P[k.HugBy].PlayerId : -1,
            partner >= 0 ? P[partner].PlayerId : -1, k.Soot > 0, k.TowTicks > 0, k.TowTarget >= 0 ? P[k.TowTarget].PlayerId : -1, k.TowedBy >= 0, k.RamTicks > 0, k.Paint);
    }

    /// <summary>Ice rinks on the road now (owner id, centre, radius).</summary>
    public IReadOnlyList<RallyRink> Rinks => RinkWire() ?? [];

    public void DebugSetTalent(int playerId, string talent) => _k[Index[playerId]].Talent = Math.Max(0, KartTalents.IndexOf(talent));
    public void DebugTalentCooldown(int playerId, int ticks) => _k[Index[playerId]].TalentCd = ticks;
    /// <summary>Dev/test only: press the talent button of a kart now (same as a new press of D).</summary>
    public void DebugUseTalent(int playerId) => UseTalent(Index[playerId]);
    /// <summary>Dev/test only: the kart falls off the road now (the elf carries it back after the fall).</summary>
    public void DebugFall(int playerId) { int i = Index[playerId]; StartFall(i, _k[i], _k[i].Tp); }
}

/// <summary>Talent read-out of a Jingle Rally kart (tests, tools). HugBy / HugPartner / TowTarget are player ids (-1 none).</summary>
public readonly record struct RallyTalentInfo(string Talent, float CooldownSeconds, bool Hugging, int HugBy, int HugPartner, bool Sooty, bool Towing, int TowTarget,
    bool Towed, bool Ram, int Paint);
