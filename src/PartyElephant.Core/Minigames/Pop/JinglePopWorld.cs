using PartyElephant.Core.Contracts;

namespace PartyElephant.Core.Minigames;

// The living arena of Jingle Pop: hazards and floor elements (all pure functions of the clock or of counted state, so deterministic), the closing zones,
// the Shake, item boxes and the gremlin phase.
public partial class JinglePop
{
    private int[] _giftReady = [], _pressHit = [];

    // ---------------- closing zones and the Shake ----------------

    /// <summary>Radius of the open zone at <paramref name="tick"/>: everything farther from the centre is closed.</summary>
    private float ClosedRadiusAt(int tick)
    {
        float r = _m.Radius;
        if (Practice) return r;
        foreach (var c in _closings) if (tick >= c.At) r = MathF.Min(r, c.R);
        return r;
    }

    /// <summary>Seconds until the next closing (-1 none) and the radius it closes to.</summary>
    private float NextCloseSeconds(out float radius)
    {
        radius = 0f;
        if (Practice) return -1f;
        foreach (var c in _closings)
            if (c.At > TickNo) { radius = c.R; return R2((c.At - TickNo) * Dt); }
        return -1f;
    }

    private void UpdateWorldPre()
    {
        for (int n = 0; n < _m.Solids.Length; n++) if (_m.Solids[n].Spin != 0f) { var (px, pz, ph) = _m.SolidPose(_m.Solids[n], _clock); _sx[n] = px; _sz[n] = pz; _sh[n] = ph; }
        if (!Practice)
        {
            if (_shakeTicks > 0)
            {
                _shakeTicks--;
                if (_shakeTicks == 0) Emit("shakeEnd");
            }
            else if (_nextShake < _shakeAt.Length && TickNo >= _shakeAt[_nextShake] && _celebEnd < 0)
            {
                _nextShake++;
                _shakeTicks = (int)(_m.Data.ShakeSeconds * Hz);
                for (int b = 0; b < _boxReady.Length; b++) _boxReady[b] = 0;
                Emit("shake", -1, _m.Data.ShakeSeconds);
                for (int i = 0; i < N; i++) if (_k[i].State is KS.Alive or KS.Gremlin) Haptic(i, Haptics.Warning, 0.8f);
            }
            foreach (var c in _closings)
            {
                if (TickNo == c.At - c.Warn) Emit("zoneWarn", -1, c.R);
                if (TickNo == c.At) Emit("zone", -1, c.R);
            }
        }
        for (int g = 0; g < _gateUntil.Length; g++)
        {
            bool shut = TickNo < _gateUntil[g];
            if (shut != _dyn.GateShut[g]) { _dyn.GateShut[g] = shut; Emit(shut ? "gateShut" : "gateOpen", -1, g); }
        }
    }

    private void UpdateWorldPost()
    {
        float closed = ClosedRadiusAt(TickNo);
        for (int i = 0; i < N; i++)
        {
            var k = _k[i];
            if (k.State == KS.Alive && !Practice)
            {
                float r = MathF.Sqrt(k.X * k.X + k.Z * k.Z);
                if (r > closed + 0.5f)
                {
                    if (++k.ZoneTicks >= ZoneDamageTicks) { k.ZoneTicks = 0; Hit(i, -1, PopCause.Zone, reflectable: false, ignoreInvuln: true, ignoreGuards: true); }
                    else if (k.ZoneTicks == 1) Haptic(i, Haptics.Warning, 0.6f);
                }
                else if (k.ZoneTicks > 0) k.ZoneTicks = Math.Max(0, k.ZoneTicks - 2);
            }
            else k.ZoneTicks = 0;
        }
        CollectBoxes();
        SantaTick();
    }

    public float ZoneWarning(int playerId)
    {
        var k = _k[Index[playerId]];
        return k.ZoneTicks > 0 ? R2((ZoneDamageTicks - k.ZoneTicks) * Dt) : -1f;
    }

    // ---------------- item boxes ----------------

    private void CollectBoxes()
    {
        for (int b = 0; b < _m.Boxes.Length; b++)
        {
            if (_boxReady[b] > TickNo) continue;
            var box = _m.Boxes[b];
            var (bx, bz) = _m.BoxPos(box, _clock);
            for (int i = 0; i < N; i++)
            {
                var k = _k[i];
                if (k.State != KS.Alive) continue;
                int slot = k.Item[0] < 0 ? 0 : k.Item[1] < 0 ? 1 : -1;
                float dx = k.X - bx, dz = k.Z - bz;
                if (MathF.Abs(k.Y - box.Y) > 1.8f) continue;
                // the kart's body must touch the box (a 1.9 m circle round its centre took boxes it only passed); the Magnet pulls boxes from 14 m,
                // but only into a free slot
                bool touch = KartTouch.Footprint(k.B.Shape, k.X, k.Z, k.Psi, bx, bz, BoxTouchRadius);
                bool pull = slot >= 0 && k.Magnet > 0 && dx * dx + dz * dz <= 14f * 14f;
                if (!touch && !pull) continue;
                // a box a kart drives through always breaks, as in Rally: with both slots full the kart gets nothing (it never stays standing in the kart)
                if (slot >= 0) PickUp(i, b, slot); else _boxReady[b] = TickNo + BoxRespawnTicks;
                break;
            }
        }
    }

    // ---------------- elements ----------------

    private void ApplyElements(int i, Kart k, float dt)
    {
        var els = _m.Elements;
        bool alive = k.State == KS.Alive;
        if (k.State is not (KS.Alive or KS.Gremlin)) return;
        float t = _clock;
        // the victory cruise is a calm lap on autopilot: no launch pad, drum or boost strip throws a cruising kart about (a winner launched off a pad
        // at the start of its cruise used to land on its roof and spend the celebration righting itself)
        bool cruising = _celebEnd >= 0 && k.State == KS.Alive;
        for (int n = 0; n < els.Length; n++)
        {
            var e = els[n];
            var d = e.Data;
            if (e.Reach > 0f) { float rx = k.X - e.X, rz = k.Z - e.Z; if (rx * rx + rz * rz > e.Reach * e.Reach) { if (k.PlateIn == n) k.PlateIn = -1; continue; } }
            switch (e.Code)
            {
                case PopEl.Conveyor:
                    if (k.Grounded && MathF.Abs(k.Y - e.Y) < 1f && PopGeom.Contains(d, k.X, k.Z))
                    {
                        float fx = MathF.Sin(d.Heading), fz = -MathF.Cos(d.Heading), sp = d.V("speed", 6f), cr = d.V("cross", 0f);
                        k.X += (fx * sp + MathF.Cos(d.Heading) * cr) * dt; k.Z += (fz * sp + MathF.Sin(d.Heading) * cr) * dt;
                    }
                    break;
                case PopEl.Disc:
                    if (k.Grounded && MathF.Abs(k.Y - e.Y) < 1.2f && e.Rt.InCircle(k.X, k.Z, e.Rt.Radius))
                    {
                        var (dvx, dvz) = e.Rt.DiscVelocity(k.X, k.Z);
                        k.X += dvx * dt; k.Z += dvz * dt; k.Psi += e.Rt.Omega * dt;
                    }
                    break;
                case PopEl.Pad:
                    if (!cruising && k.Grounded && k.PadCd == 0 && MathF.Abs(k.Y - e.Y) < 1f && PopGeom.Contains(d, k.X, k.Z))
                    {
                        float push = d.V("push", 0f);
                        k.Grounded = false; k.Vy = e.Rt.Vy; k.Y += 0.05f; k.AirTicks = 0; k.AirStartY = k.Y; k.PadCd = 40; k.HopTicks = 75;
                        if (push > 0f) { k.Vx = MathF.Sin(d.Heading) * push; k.Vz = -MathF.Cos(d.Heading) * push; k.Psi = d.Heading; }
                        if (k.Drifting) EndDrift(i, false);
                        float bs = d.V("boost", 0f); if (bs > 0f) Boost(k, d.V("boostSec", 0.6f), bs);
                        Emit("pad", i, n); Haptic(i, Haptics.Boost, 0.8f);
                    }
                    break;
                case PopEl.Drum:
                    if (!cruising && k.Grounded && k.PadCd == 0 && MathF.Abs(k.Y - e.Y) < 1f && e.Rt.InCircle(k.X, k.Z, d.R))
                    {
                        k.Grounded = false; k.Vy = d.V("vy", 14f); k.Y += 0.05f; k.AirTicks = 0; k.AirStartY = k.Y; k.PadCd = 30; k.HopTicks = 90;
                        if (k.Drifting) EndDrift(i, false);
                        Emit("drum", i, n); Haptic(i, Haptics.Land, 0.8f);
                    }
                    break;
                case PopEl.Boost:
                case PopEl.Slow:
                    if ((!cruising || e.Code == PopEl.Slow) && k.Grounded && MathF.Abs(k.Y - e.Y) < 1.2f && PopGeom.Contains(d, k.X, k.Z))
                    {
                        float dir = d.V("dir", 1f), mult = d.V("mult", SpeedStrips.DefaultMult(e.Kind));
                        if (SpeedStrips.DirectionMatches(dir, k.Vx, k.Vz, MathF.Sin(d.Heading), -MathF.Cos(d.Heading)) && k.Strip.Touch(mult))
                        {
                            k.Strip.MarkEvent();
                            Emit("strip", i, mult > 1f ? SpeedStrips.CodeBoost : SpeedStrips.CodeSlow);
                            Haptic(i, mult > 1f ? Haptics.Boost : Haptics.Bump, mult > 1f ? 0.4f : 0.3f);
                        }
                    }
                    break;
                case PopEl.Switch:
                    if (k.Grounded && MathF.Abs(k.Y - e.Y) < 1f && e.GateIndex >= 0 && e.Rt.InCircle(k.X, k.Z, d.R) && _gateReadyAt[e.GateIndex] <= TickNo)
                    {
                        _gateUntil[e.GateIndex] = TickNo + (int)(d.V("shut", 4f) * Hz);
                        _gateReadyAt[e.GateIndex] = _gateUntil[e.GateIndex] + (int)(d.V("cooldown", 12f) * Hz);
                        Emit("gate", i, e.GateIndex); Haptic(i, Haptics.Tap, 0.5f);
                    }
                    break;
                case PopEl.Ice:
                    if (alive && !_dyn.PlateBroken[n] && k.Grounded && MathF.Abs(k.Y - e.Y) < 0.6f && e.Rt.InCircle(k.X, k.Z, d.R))
                    {
                        if (k.PlateIn != n)
                        {
                            k.PlateIn = n;
                            int need = (int)d.V("breakAfter", 8f);
                            if (++_plateCount[n] >= need) { _dyn.PlateBroken[n] = true; Emit("plateBreak", i, n); }
                            else if (_plateCount[n] == need - 2 || _plateCount[n] == need / 2) Emit("plateCrack", i, n);
                        }
                    }
                    else if (k.PlateIn == n && !e.Rt.InCircle(k.X, k.Z, d.R + 0.5f)) k.PlateIn = -1;
                    break;
            }
            if (!alive) continue;
            float above = k.Y - e.Y;
            switch (e.Code)
            {
                case PopEl.Blade:
                case PopEl.Arm:
                    if (k.HazardCd == 0 && above < e.Rt.Clear && above > -1.5f && MathF.Abs(k.X - e.X) < e.Rt.Length + 2f && MathF.Abs(k.Z - e.Z) < e.Rt.Length + 2f && e.Rt.ArmHits(t, k.X, k.Z)) HazardHit(i, k, n);
                    break;
                case PopEl.Cannon:
                    if (k.HazardCd == 0 && CannonBall(e, t, out float cx, out float cz))
                    {
                        float dx = k.X - cx, dz = k.Z - cz, r = e.Rt.Radius + KartRadius;
                        if (dx * dx + dz * dz < r * r && above < 1.8f && above > -1.5f) HazardHit(i, k, n);
                    }
                    break;
                case PopEl.Icicle:
                    if (k.HazardCd == 0 && e.Rt.IcicleState(t, out _) == 2 && above < 3f && above > -3f && e.Rt.InCircle(k.X, k.Z, e.Rt.Radius + 0.4f)) HazardHit(i, k, n);
                    break;
                case PopEl.Press:
                    if (k.Grounded && above < 1f && above > -1f && PopGeom.Contains(d, k.X, k.Z) && PressStamping(e, t, out int cycle) && _pressHit[n] != cycle * 64 + (i & 63) + 1)
                    {
                        if (MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz) < 9f) { _pressHit[n] = cycle * 64 + (i & 63) + 1; HazardHit(i, k, n); k.Vx *= 0.2f; k.Vz *= 0.2f; }
                    }
                    break;
                case PopEl.Gift:
                    if (_giftReady[n] <= TickNo && above < 1.8f && above > -1.5f && e.Rt.InCircle(k.X, k.Z, d.R + KartRadius * 0.6f)) OpenGift(i, k, n);
                    break;
            }
        }
    }

    /// <summary>Position of the snowball a cannon has in flight at time t.</summary>
    internal static bool CannonBall(PopElementRt e, float t, out float x, out float z) => e.Rt.Ball(t, out x, out z, out _);

    internal static bool PressStamping(PopElementRt e, float t, out int cycle)
    {
        float p = MathF.Max(e.Rt.Period, 0.5f), rel = t + e.Rt.Phase * p;
        cycle = (int)MathF.Floor(rel / p);
        float c = rel - cycle * p;
        return c >= e.Rt.Warn && c < e.Rt.Warn + 0.35f;
    }

    /// <summary>The train's cars on the circular track: true when the point is under a car.</summary>
    internal static bool TrainHits(PopElementRt e, float t, float x, float z)
    {
        var d = e.Data;
        float R = d.V("radius", 50f), width = d.V("width", 5f), rho = MathF.Sqrt(x * x + z * z);
        if (MathF.Abs(rho - R) > width * 0.5f + 0.7f) return false;
        float ang = MathF.Atan2(x, -z), head = d.V("omega", 0.16f) * t;
        int cars = (int)d.V("cars", 6f);
        float len = d.V("carLength", 7f), gap = d.V("gap", 1.2f), dir = d.V("omega", 0.16f) >= 0 ? 1f : -1f;
        for (int c = 0; c < cars; c++)
        {
            float centre = head - dir * c * (len + gap) / R - dir * (len * 0.5f) / R;
            float da = MathF.Abs(PopGeom.Wrap(ang - centre));
            if (da < (len * 0.5f + 0.8f) / R) return true;
        }
        return false;
    }

    /// <summary>Angles (clockwise from north) of the train's car centres for the renderers and tests.</summary>
    public static float[] TrainCarAngles(PopElement d, float t)
    {
        float R = d.V("radius", 50f), head = d.V("omega", 0.16f) * t, len = d.V("carLength", 7f), gap = d.V("gap", 1.2f), dir = d.V("omega", 0.16f) >= 0 ? 1f : -1f;
        int cars = (int)d.V("cars", 6f);
        var a = new float[cars];
        for (int c = 0; c < cars; c++) a[c] = PopGeom.Wrap(head - dir * c * (len + gap) / R - dir * (len * 0.5f) / R);
        return a;
    }

    private void HazardHit(int i, Kart k, int element)
    {
        if (!Hit(i, -1, PopCause.Hazard, reflectable: false)) { k.HazardCd = 20; return; }
        k.HazardCd = 75;
        k.Vx *= 0.55f; k.Vz *= 0.55f; k.BoostTicks = 0; k.BoostStr = 0;
        Emit2("hazard", i, -1, element);
    }

    private void OpenGift(int i, Kart k, int n)
    {
        var e = _m.Elements[n];
        _giftReady[n] = TickNo + (int)(e.Data.V("respawn", 12f) * Hz);
        float r = Trait(i, (uint)(0xA11CE + n * 31 + k.GiftCount * 7));
        k.GiftCount++;
        int outcome = r < 0.4f ? 1 : r < 0.7f ? 2 : 3;
        if (outcome == 1) { Boost(k, 1.4f, 0.9f); Haptic(i, Haptics.Boost, 0.7f); }
        else if (outcome == 2) { k.SpinTicks = (int)(0.8f * Hz); k.SpinRate = k.Om >= 0 ? 9f : -9f; k.Vx *= 0.7f; k.Vz *= 0.7f; if (k.Drifting) EndDrift(i, false); Haptic(i, Haptics.Hit, 0.7f); }
        else { k.StickyTicks = (int)(2.2f * Hz); Haptic(i, Haptics.Bump, 0.6f); }
        Emit("gift", i, outcome);
    }

    // ---------------- gremlins ----------------

    private void BecomeGremlin(int i, Kart k)
    {
        k.State = KS.Gremlin; k.StateTicks = 0; k.Wound = 0; k.DashTicks = 0; k.DashCd = 60;
        k.GremWait = 0;
        PlaceAtRim(i, k);
        Emit("gremlin", i);
        Haptic(i, Haptics.Warning, 0.6f);
    }

    private void RespawnGremlin(int i, Kart k)
    {
        k.State = KS.Gremlin; k.StateTicks = 0; k.Wound = 0; k.DashTicks = 0; k.DashCd = 60;
        PlaceAtRim(i, k);
        Emit("gremlinBack", i);
    }

    /// <summary>How far in from the rim (m) a gremlin comes back.</summary>
    public const float GremlinRimInset = 6f;
    /// <summary>A gremlin comes back facing the arena, along a lane clear of the solids and props by <see cref="LaneClear"/>: it
    /// drives off at once (auto gas), and straight at the centre it hit the carousel tree head-on and stalled there (<see cref="GremlinStall"/>).
    /// The lane runs past the centre by <see cref="LaneBeyond"/> m and turns from it by <see cref="LaneTurn"/> steps to either side, at most
    /// <see cref="LaneTurns"/> of them (raised ground does not end a lane: ramps lead up it).</summary>
    public const float LaneBeyond = 12f, LaneClear = GremlinRadius + 1f, LaneTurn = 0.15f;
    public const int LaneTurns = 8;

    /// <summary>The heading a gremlin placed at (x, z) drives off on: toward the centre, turned to the nearest lane clear of
    /// the solids (a spinning one by the whole ring it sweeps) and of the props; the longest clear lane when none is clear all the way.</summary>
    private float LaneHeading(float x, float z, float y)
    {
        float h0 = MathF.Atan2(-x, z), best = h0, bestRun = -1f, len = MathF.Sqrt(x * x + z * z) + LaneBeyond;
        for (int t = 0; t <= 2 * LaneTurns; t++)
        {
            float h = h0 + (t + 1) / 2 * LaneTurn * (t % 2 == 1 ? 1f : -1f), fx = MathF.Sin(h), fz = -MathF.Cos(h);
            float run = len;
            for (float s = 1f; s <= len; s += 1f)
                if (!LaneClearAt(x + fx * s, z + fz * s, y)) { run = s; break; }
            if (run >= len) return h;
            if (run > bestRun) { bestRun = run; best = h; }
        }
        return best;
    }

    private bool LaneClearAt(float x, float z, float y)
    {
        for (int n = 0; n < _m.Solids.Length; n++)
        {
            var s = _m.Solids[n];
            if (_dyn.SolidGone[n] || y + PopScenery.KartTop < s.Y0 || y > s.Y1) continue;
            if (s.Spin != 0f)
            {   // it comes round: the ring it sweeps
                float rs = MathF.Sqrt(s.X * s.X + s.Z * s.Z), reach = (s.Shape == "rect" ? MathF.Sqrt(s.Hx * s.Hx + s.Hz * s.Hz) : s.R) + LaneClear;
                if (MathF.Abs(MathF.Sqrt(x * x + z * z) - rs) < reach) return false;
            }
            else if (PopGeom.Contains(s, x, z, LaneClear)) return false;
        }
        return !_m.Scenery.Blocked(x, z, y, LaneClear, propsOnly: true);
    }

    private void PlaceAtRim(int i, Kart k)
    {
        // inside the band of dressing along the glass (PopDecor: tree trunks, boulders, snowmen up to about 4 m in from the rim)
        float rim = MathF.Max(10f, MathF.Min(_m.Radius, ClosedRadiusAt(TickNo)) - GremlinRimInset);
        float x = 0, z = rim, ang0 = 0f;
        bool found = false;
        for (int t = 0; t < 12 && !found; t++)
        {
            float ang = Trait(i, (uint)(0x6E3 + (k.Popped + TickNo / 30 + t) * 13)) * MathF.Tau;
            if (t == 0) ang0 = ang;
            x = MathF.Sin(ang) * rim; z = -MathF.Cos(ang) * rim;
            var g = _m.GroundAt(x, z, _m.Data.SpawnY + 0.5f, _dyn);
            found = g.Has && MathF.Abs(g.Y - _m.Data.SpawnY) < 0.7f && PlaceFree(x, z, g.Y, 2f);
        }
        // no luck: walk round the ring (never under a hill or inside a prop; another kart nearby is the lesser evil)
        for (int t = 0; t < 72 && !found; t++)
        {
            float ang = ang0 + MathF.Tau * t / 72f;
            x = MathF.Sin(ang) * rim; z = -MathF.Cos(ang) * rim;
            var g = _m.GroundAt(x, z, _m.Data.SpawnY + 0.5f, _dyn);
            found = g.Has && MathF.Abs(g.Y - _m.Data.SpawnY) < 0.7f && SpotClear(x, z, g.Y, GremlinRadius + SpawnMargin);
        }
        // still nothing (the ring covered end to end): the nearest clear spot
        if (!found && NearestClear(x, z, _m.Data.SpawnY, GremlinRadius + SpawnMargin, out float nx, out float nz)) { x = nx; z = nz; }
        k.X = x; k.Z = z; k.Y = _m.Data.SpawnY; k.Psi = LaneHeading(x, z, _m.Data.SpawnY); k.StallTicks = 0;
        k.Vx = k.Vz = k.Vy = 0; k.Om = 0; k.Grounded = true; k.VyG = 0; k.Drifting = false; k.B.Reset(); k.BoostTicks = 0; k.RamTicks = 0; k.SpinTicks = 0; k.Strip.Clear(); k.Invuln = 0; k.GhostTicks = 0;
        var gg = _m.GroundAt(x, z, _m.Data.SpawnY + 0.7f, _dyn); if (gg.Has) k.Y = gg.Y;
    }

    private void GremlinFell(int i, Kart k)
    {
        k.State = KS.GremDead; k.StateTicks = 0; k.GremWait = GremDeadTicks; k.Vx = k.Vz = k.Vy = 0;
        Emit("gremFell", i);
    }

    /// <summary>A gremlin is destroyed (an item, a boosted ram, a holly wreath): it waits <paramref name="waitTicks"/> before it comes back at the rim.</summary>
    private void DestroyGremlin(int g, int by, int waitTicks = GremKilledTicks)
    {
        var k = _k[g];
        if (k.State != KS.Gremlin) return;
        k.State = KS.GremDead; k.StateTicks = 0; k.GremWait = waitTicks; k.Vx = k.Vz = k.Vy = 0;
        Emit2("gremKill", g, by);
    }

    private void GremlinContact(int a, int b)
    {
        int g = _k[a].State == KS.Gremlin ? a : b, o = g == a ? b : a;
        var gk = _k[g]; var ok = _k[o];
        if (gk.Wound > 0 || ok.State != KS.Alive || _celebEnd >= 0) return;
        float dx = gk.X - ok.X, dz = gk.Z - ok.Z, rr = GremlinRadius + KartRadius;
        if (dx * dx + dz * dz >= rr * rr || MathF.Abs(gk.Y - ok.Y) > 1.5f) return;
        if (ok.Holly > 0) { DestroyGremlin(g, o); return; }
        if (ok.RamTicks > 0) { DestroyGremlin(g, o); Emit2("ramGremlin", o, g); return; }
        if (ok.GhostTicks > 0 || ok.Invuln > 0) return;
        float d = MathF.Sqrt(dx * dx + dz * dz);
        float nx = d < 1e-3f ? 1f : -dx / d, nz = d < 1e-3f ? 0f : -dz / d;        // from the gremlin toward the kart
        Hit(o, g, PopCause.Gremlin);
        ok.Vx += nx * 8f; ok.Vz += nz * 8f;
        Emit2("burst", g, o);
        gk.State = KS.GremDead; gk.StateTicks = 0; gk.GremWait = GremDeadTicks; gk.Vx = gk.Vz = 0;
    }
}
