using PartyElephant.Core.Contracts;

namespace PartyElephant.Core.Minigames;

// Road pieces and elements of Jingle Rally: a kart is on one piece (the main loop or a shortcut) and changes only in the mouths of a fork or
// rejoin, or by landing after a jump. The elements (pads, rings, belts, discs, platforms, bridges, trapdoors, blades, arms, cannons, icicles,
// gift boxes) act on the karts of their piece; everything moving is a pure function of the clock (RallyElementRt), so it is deterministic.
public partial class JingleRally
{
    // ---------------- changing road piece in the mouths ----------------

    private void UpdatePiece(int i, Kart k)
    {
        if (_pieces.Length < 2 || k.State == KS.Gone || !k.Grounded) return;
        var cur = k.M;
        var tpc = cur.Project(k.X, k.Z, k.Seg);
        float sMaster = cur.MasterS(tpc.S);
        if (MathF.Abs(tpc.D) > tpc.Half && OntoHigherPiece(i, k, cur, tpc)) return;
        if (cur == _m)
        {
            for (int r = 1; r < _pieces.Length; r++)
            {
                var p = _pieces[r];
                if (sMaster < p.FromS - 8f || sMaster > p.FromS + RallyTrackModel.MouthLength) continue;
                if (Consider(i, k, tpc, p)) return;
            }
        }
        else
        {
            if (tpc.S >= cur.Length - 1.2f)
            {
                var tm = _m.Project(k.X, k.Z, -1, k.Y);
                SwitchPiece(i, k, _m, tm, true);
                return;
            }
            if (tpc.S <= RallyTrackModel.MouthLength || tpc.S >= cur.Length - RallyTrackModel.MouthLength) Consider(i, k, tpc, _m);
        }
    }

    /// <summary>A kart on the verge of its piece that is on another piece's road lying a little higher (a shortcut beside the main road, past the
    /// mouth, overlapping its verge) drives on that road: it switches piece instead of sinking under the other road's deck. Only a road within a
    /// step above it counts, so a bridge overhead or a road below never pulls it.</summary>
    private bool OntoHigherPiece(int i, Kart k, RallyTrackModel cur, in TrackPos tpc)
    {
        if (!cur.HasGroundAt(tpc, _t)) return false;
        float gc = cur.GroundHeight(tpc);
        foreach (var p in _pieces)
        {
            if (p == cur) continue;
            var tpo = p.Project(k.X, k.Z, -1, k.Y);
            if (MathF.Abs(tpo.D) > tpo.Half || tpo.Dist > p.MaxVerge || !p.HasGroundAt(tpo, _t)) continue;
            float g = p.GroundHeight(tpo);
            if (g <= gc + 0.03f || g > k.Y + StepUp) continue;
            SwitchPiece(i, k, p, tpo, false);
            return true;
        }
        return false;
    }

    /// <summary>Switch to <paramref name="other"/> when the kart is clearly on its road rather than on the road it is projected on.</summary>
    private bool Consider(int i, Kart k, in TrackPos tpc, RallyTrackModel other)
    {
        var tpo = other.Project(k.X, k.Z, -1, k.Y);
        if (MathF.Abs(tpo.D) > tpo.Half || !other.HasGroundAt(tpo, _t)) return false;
        if (MathF.Abs(other.GroundHeight(tpo) - k.Y) > StepUp) return false;     // a step too tall to drive onto: stay on this road
        float nCur = MathF.Abs(tpc.D) / MathF.Max(tpc.Half, 0.1f), nOther = MathF.Abs(tpo.D) / MathF.Max(tpo.Half, 0.1f);
        if (!(nCur > 1f || nOther + 0.25f < nCur)) return false;
        // in a shortcut's entry mouth the two decks can lie level side by side (Silver Veil): a kart still heading along the shortcut stays on it
        // until it really leaves its road, so a slide toward the main road does not hand it to the main road's line (into the falls' headwall)
        if (k.M != _m && other == _m && tpc.S <= RallyTrackModel.MouthLength && nCur <= 1f)
        {
            float fx = MathF.Sin(k.Psi), fz = -MathF.Cos(k.Psi);
            if (fx * tpc.Tx + fz * tpc.Tz > fx * tpo.Tx + fz * tpo.Tz) return false;
        }
        SwitchPiece(i, k, other, tpo, false);
        return true;
    }

    // ---------------- elements ----------------

    private void ApplyElements(int i, Kart k, RallyTrackModel m, in TrackPos tp, float dt)
    {
        var els = m.Elements;
        if (els.Length == 0 || k.State is not (KS.Racing or KS.Finished)) return;
        bool done = k.State == KS.Finished;      // the lap after the flag: the pads and the moving floors still carry it (the cruise reaches the jumps)
        bool hasG = m.HasGroundAt(tp, _t);
        float gy = hasG ? m.GroundHeight(tp) : k.Y;
        float above = k.Y - gy;
        for (int n = 0; n < els.Length; n++)
        {
            var e = els[n];
            if (MathF.Abs(tp.S - e.Smid) > e.Reach) continue;
            if (done && e.Kind is not (RallyElementKind.LaunchPad or RallyElementKind.Conveyor or RallyElementKind.RotatingDisc or RallyElementKind.MovingPlatform)) continue;
            switch (e.Kind)
            {
                case RallyElementKind.LaunchPad:
                    if (k.Grounded && k.PadCd == 0 && e.InZone(tp.S, tp.D, tp.Half))
                    {
                        k.Grounded = false; k.Vy = e.Vy; k.Y += 0.05f; k.AirTicks = 0; k.TrickCharge = 0; k.PadCd = 40;
                        if (k.Drifting) EndDrift(i, false);
                        Boost(k, e.Seconds, e.Strength);
                        Emit("pad", i, e.Index); Haptic(i, Haptics.Boost, 0.8f);
                    }
                    break;
                case RallyElementKind.BoostRing:
                    if (k.RingCd == 0 && MathF.Abs(tp.S - e.S0) < 2.6f)
                    {
                        float dl = tp.D - e.LatMid * tp.Half, dh = above - e.Height;
                        if (dl * dl + dh * dh <= e.Radius * e.Radius)
                        {
                            k.RingCd = 40; Boost(k, e.Seconds, e.Strength);
                            Emit("ring", i, e.Index); Haptic(i, Haptics.Boost, 0.6f);
                        }
                    }
                    break;
                case RallyElementKind.Conveyor:
                    if (k.Grounded && e.InZone(tp.S, tp.D, tp.Half))
                    {
                        float bx = tp.Tx * e.Speed + tp.Nx * e.Cross, bz = tp.Tz * e.Speed + tp.Nz * e.Cross;
                        k.X += bx * dt; k.Z += bz * dt;
                    }
                    break;
                case RallyElementKind.RotatingDisc:
                    if (k.Grounded && e.InCircle(k.X, k.Z, e.Radius))
                    {
                        var (dvx, dvz) = e.DiscVelocity(k.X, k.Z);
                        k.X += dvx * dt; k.Z += dvz * dt;
                    }
                    break;
                case RallyElementKind.MovingPlatform:
                    if (k.Grounded && hasG && tp.S >= e.S0 && tp.S <= e.S1 && MathF.Abs(tp.S - e.PlatformCentre(_t)) <= e.Length * 0.5f)
                    {
                        float v = e.PlatformVelocity(_t);
                        k.X += tp.Tx * v * dt; k.Z += tp.Tz * v * dt;
                    }
                    break;
                case RallyElementKind.SnowballCannon:
                    if (k.HazardCd == 0 && e.Ball(_t, out float bx2, out float bz2, out _))
                    {
                        float dx = k.X - bx2, dz = k.Z - bz2, r = e.Radius + KartRadius;
                        if (dx * dx + dz * dz < r * r && above < 1.8f) Hit(i, k, e);
                    }
                    break;
                case RallyElementKind.Icicle:
                    if (k.HazardCd == 0 && e.IcicleState(_t, out _) == 2 && above < 3f && e.InCircle(k.X, k.Z, e.Radius + 0.4f)) Hit(i, k, e);
                    break;
                case RallyElementKind.BoostStrip:
                case RallyElementKind.SlowStrip:
                    if (k.Grounded && e.InZone(tp.S, tp.D, tp.Half) && SpeedStrips.DirectionMatches(e.Dir, k.Vx, k.Vz, tp.Tx, tp.Tz))
                    {
                        if (k.Strip.Touch(e.Mult, SpeedScale))
                        {
                            k.Strip.MarkEvent();
                            bool up = e.Mult > 1f;
                            Emit("strip", i, up ? SpeedStrips.CodeBoost : SpeedStrips.CodeSlow);
                            if (up) Haptic(i, Haptics.Boost, 0.4f); else Haptic(i, Haptics.Bump, 0.3f);
                        }
                    }
                    break;
                case RallyElementKind.GiftBox:
                    if (_giftReady[e.Index] <= TickNo && k.GiftCd == 0 && above < 1.8f && e.InCircle(k.X, k.Z, e.Radius + KartRadius * 0.6f)) OpenGift(i, k, e);
                    break;
                default:
                    if (e.Critter is not null) CritterTouch(i, k, e, tp, above);      // JingleRally.Critters.cs
                    break;
            }
        }
    }

    /// <summary>Contact between a kart and an arm (spinBlade, swingArm) of its piece: each arm is a solid capsule at its drawn size
    /// (<see cref="RallyElementRt.ArmRadius"/>, <see cref="RallyElementRt.ArmLength"/>) from the hub, turning at <see cref="RallyElementRt.ArmRate"/>.
    /// A kart it touches is pushed out along the contact normal every tick and takes the arm's velocity there (a shove, a little spin, a bump
    /// haptic); the hazard penalty (<see cref="Hit"/>) comes once per cooldown. Below the arm (<see cref="RallyElementRt.Clear"/>) only.</summary>
    private void ArmCollide(int i, Kart k, ref TrackPos tp)
    {
        var els = k.M.Elements;
        if (els.Length == 0) return;
        for (int n = 0; n < els.Length; n++)
        {
            var e = els[n];
            if (e.Kind is not (RallyElementKind.SpinBlade or RallyElementKind.SwingArm)) continue;
            if (MathF.Abs(tp.S - e.Smid) > e.Reach) continue;
            float rel = k.Y - e.CenterY;
            if (rel >= e.Clear || rel < -1.5f) continue;
            float r = e.ArmRadius, half = e.ArmLength * 0.5f, w = e.ArmRate(_t), a0 = e.Heading + e.ArmAngle(_t);
            for (int a = 0; a < e.Arms; a++)
            {
                float ang = a0 + a * MathF.Tau / Math.Max(1, e.Arms), ux = MathF.Sin(ang), uz = -MathF.Cos(ang);
                float mx = e.CenterX + ux * half, mz = e.CenterZ + uz * half;
                float dx = k.X - mx, dz = k.Z - mz, br = half + r + k.B.Shape.Bound;
                if (dx * dx + dz * dz >= br * br) continue;
                var cap = KartContact.Body.Kinematic(half + r, r, mx, mz, ang, 0f, 0f, 0f);
                cap.R = r; cap.Il = half; cap.Iw = 0f; cap.Bound = half + r;
                var kb = KartContact.Body.Kart(k.B.Shape, 1f, k.X, k.Z, k.Psi, 0f, 0f, 0f);
                if (!KartContact.Manifold(kb, cap, out float nx, out float nz, out float depth, out float px, out float pz)) continue;
                k.X += nx * depth; k.Z += nz * depth;
                tp.D += (nx * tp.Nx + nz * tp.Nz) * depth;
                if (k.HazardCd == 0 && k.State == KS.Racing && !k.B.Tumbling) Hit(i, k, e);
                // the arm's velocity at the contact (w x r) and the kart's velocity into it
                float avx = -(pz - e.CenterZ) * w, avz = (px - e.CenterX) * w;
                float vn = (k.Vx - avx) * nx + (k.Vz - avz) * nz;
                if (vn >= 0f) continue;
                float dv = -vn * (1f + ArmRestitution), dvx = nx * dv, dvz = nz * dv;
                k.Vx += dvx; k.Vz += dvz;
                float dw = Math.Clamp(((px - k.X) * dvz - (pz - k.Z) * dvx) / k.B.Shape.K2Yaw * 0.5f, -2.5f, 2.5f);
                k.Om = k.B.AddContactYaw(k.Om, dw);
                if (-vn >= 1.5f && k.ScrapeCd == 0) { k.ScrapeCd = 14; Haptic(i, Haptics.Bump, Math.Clamp(-vn / 10f, 0.2f, 0.7f)); }
            }
        }
    }

    /// <summary>Bounce of a kart off an arm (the arm keeps moving: the kart leaves at the arm's speed plus this share of its speed into it).</summary>
    public const float ArmRestitution = 0f;

    /// <summary>Seconds a gift box element is gone after a kart opens it (element value <c>respawn</c> when it has none): back as fast as an item
    /// box, so the karts close behind get their surprise too.</summary>
    public const float GiftRespawnSeconds = 1f;

    /// <summary>Ticks after opening a gift box in which a kart opens none: one spun out or taped on the box is not surprised again when it comes back.</summary>
    public const int GiftKartCooldownTicks = 2 * Hz;

    private void Hit(int i, Kart k, RallyElementRt e)
    {
        k.HazardCd = HazardCooldownTicks;
        k.SpinTicks = HitSpinTicks(k.Car, 0.9f); k.SpinRate = k.Om >= 0 ? 9f : -9f;
        float keep = HitKeep(k.Car, 0.55f);
        k.Vx *= keep; k.Vz *= keep; k.BoostTicks = 0; k.BoostStr = 0;
        if (k.Drifting) EndDrift(i, false);
        Emit("hit", i, (int)e.Kind);
        Haptic(i, Haptics.Hit, 0.9f);
    }

    /// <summary>A gift box: a deterministic surprise (seeded by the box, the kart and how many it opened): 40 % boost, 30 % spin out, 30 % sticky tape.</summary>
    private void OpenGift(int i, Kart k, RallyElementRt e)
    {
        _giftReady[e.Index] = TickNo + (int)(e.Data.V("respawn", GiftRespawnSeconds) * Hz);
        k.GiftCd = GiftKartCooldownTicks;
        float r = Trait(i, (uint)(0xA11CE + e.Index * 31 + k.GiftCount * 7));
        k.GiftCount++;
        int outcome = r < 0.4f ? 1 : r < 0.7f ? 2 : 3;
        if (outcome == 1) { Boost(k, 1.4f, 0.9f); Haptic(i, Haptics.Boost, 0.7f); }
        else if (outcome == 2) { k.SpinTicks = (int)(0.8f * Hz); k.SpinRate = k.Om >= 0 ? 9f : -9f; k.Vx *= 0.7f; k.Vz *= 0.7f; if (k.Drifting) EndDrift(i, false); Haptic(i, Haptics.Hit, 0.7f); }
        else { k.StickyTicks = (int)(2.2f * Hz); Haptic(i, Haptics.Bump, 0.6f); }
        Emit("gift", i, outcome);
    }

    /// <summary>The state of every moving element at the current clock, for tests and tools: kind, index, and a phase number.</summary>
    public RallyElementRt[] ElementsOn(int piece) => _pieces[piece].Elements;
}
