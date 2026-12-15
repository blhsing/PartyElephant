using PartyElephant.Core.Contracts;

namespace PartyElephant.Core.Minigames;

// Bots for Jingle Rally. They follow the racing line (smoothed centreline, kept clear of walls and open edges),
// pure-pursuit steering, a speed profile from the line's curvature and the surface grip, drifts in long corners,
// reverse out of trouble. Skill changes the share of the grip they dare to use, their top speed, steering noise,
// lapses of attention and whether they drift. They know the shortcuts (taken by skill, risk and boost state), the timed bridges and trapdoors
// (they wait), the moving hazards (they slow down to slip through, the better ones), and the jumps (a speed floor, a trick in the air).
// On top of the level, each bot has a personality (JingleRallyPersonality.cs): its own lane and corner line, pace, braking, risk, aggression in traffic,
// patience behind another kart and consistency, so the field spreads across the road and splits at the forks instead of driving nose to tail.
public partial class JingleRally
{
    /// <summary>The braking and the pick-up the bots plan with (m/s², a little under the kart's own), the braking of the strip envelope, and the
    /// slowest approach that clears every jump (RallyJump: the jumps are laid out for it).</summary>
    public const float BotBrake = 36f, BotAccel = 14f, BotBrakeEnvelope = 38f, BotJumpFloor = 42.3f;

    private float[] ProfileFor(RallyTrackModel m, Kart k, float gripUse, float topFrac)
    {
        float g = MathF.Round(gripUse * 25f) / 25f;
        float aLat = TyreGrip * k.Car.Grip * g * g * 0.92f;
        float vTop = MathF.Round(k.Car.RallyTop * topFrac * 50f) / 50f;
        return m.SpeedProfile(aLat, vTop, BotBrake, BotAccel);
    }

    /// <summary>Driving plus the talent (D); the item buttons are added on top in JingleRallyBots.Items.cs.</summary>
    private PlayerInput BotDriveAndTalent(int playerId, Random rng, BotSkill level)
    {
        var inp = BotDrive(playerId, rng, level);
        // the talent (not Easy bots): a simple rule per talent (JingleRally.Talents.cs), pressed on top of the driving
        if (!Options.NoTalents && level != BotSkill.Easy && Index.TryGetValue(playerId, out int ti) && _k[ti].State == KS.Racing && _k[ti].BotMode == 0 && BotWantsTalent(ti, _k[ti]))
            inp = inp with { Buttons = inp.Buttons | Buttons.D };
        return inp;
    }

    private PlayerInput BotDrive(int playerId, Random rng, BotSkill level)
    {
        if (!Index.TryGetValue(playerId, out int i)) return PlayerInput.Idle;
        var k = _k[i];
        if (k.State != KS.Racing || Gone[i]) return PlayerInput.Idle;

        var m = k.M;
        float skill = SkillFor(i, level);
        float topFrac = level switch { BotSkill.Easy => 0.83f + 0.1f * skill, BotSkill.Normal => 0.86f + 0.12f * skill, BotSkill.Hard => 0.97f, _ => 1f };
        float gripUse = 0.66f + 0.31f * Math.Clamp(skill, 0f, 1f);
        (topFrac, gripUse) = PersonalPace(k, level, topFrac, gripUse);
        var pr = k.Pers;
        bool canDrift = level != BotSkill.Easy && skill >= 0.55f;
        k.BotAware = level != BotSkill.Easy && skill >= 0.45f;
        k.BotSeed = i; k.BotSkillNow = skill;
        double r1 = rng.NextDouble(), r2 = rng.NextDouble();

        float fx = MathF.Sin(k.Psi), fz = -MathF.Cos(k.Psi);
        float speed = MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz);
        float vf = k.Vx * fx + k.Vz * fz;
        float s = k.Tp.S;
        var tp = k.Tp;
        // just off a shortcut: remember where it joined the main road, so its line eases over from there (JingleRallyPersonality.BotLinePointRaw)
        if (m == _m && k.BotLastM is { } lastM && lastM != _m) { k.BotExitS = s; k.BotExitD = tp.D; }
        k.BotLastM = m;
        if (k.BotExitS > -1e5f && m == _m) { float since = _m.WrapS(s - k.BotExitS); if (since > ExitBlend + 20f && since < _m.Length * 0.5f) k.BotExitS = -1e6f; }   // eased over: forget it (so it isn't replayed a lap later)
        DecideRoutes(i, k, skill, level);
        PlanLane(i, k, level, skill, rng);
        BoxAimPlan(i, k);
        // slid into the mouth of a shortcut it did not choose (decks lying level side by side): it aims back at the main line (AimOnPlan), so it
        // also steers and paces by the main road's curves, not by the shortcut's, which bend away from it
        // (once nearer the shortcut's line than the main road's it takes the shortcut after all: cutting back across the gap at speed meets the rock
        // between the roads)
        if (m != _m && k.BotChoice[m.PieceIndex] == -1 && s < RallyTrackModel.MouthLength)
        {
            var tm = _m.Project(k.X, k.Z, -1, k.Y);
            if (MathF.Abs(tp.D - m.LineOffset(s)) + 1f < MathF.Abs(tm.D - _m.LineOffset(tm.S))) k.BotChoice[m.PieceIndex] = 1;
            else { tp = tm; m = _m; s = tm.S; }
        }

        // aim at a point on the racing line (or on the shortcut it has chosen)
        float ld = Math.Clamp(5f + 0.38f * MathF.Max(vf, 0f), 6f, 50f) * (level == BotSkill.Easy ? 0.75f : 1f);
        bool onVerge = MathF.Abs(tp.D) > tp.Half - 0.5f;     // on or at the edge of the soft verge: look closer to get back onto the road line
        if (onVerge && DebugAimOffset is null) ld = MathF.Min(ld, 4f + 0.45f * MathF.Max(vf, 0f) * 0.6f);
        var (tx, tz) = AimOnPlan(k, ld);
        float refPsi = k.Drifting && speed > 1f ? MathF.Atan2(k.Vx, -k.Vz) : k.Psi;     // in a drift the nose points off the path
        float err = RallyTrackModel.Wrap(MathF.Atan2(tx - k.X, -(tz - k.Z)) - refPsi);

        // in the air: hold the brake for a trick (a flat landing then boosts), keep the nose straight
        if (!k.Grounded)
        {
            bool trick = level != BotSkill.Easy && skill >= 0.5f && k.AirTicks > 10;
            return Drive(Math.Clamp(err * 0.6f, -0.2f, 0.2f), true, trick);
        }

        // recovery: reverse out when wedged or facing the wrong way
        if (k.BotMode > 0)
        {
            k.BotMode--;
            float rs = err >= 0 ? -1f : 1f;
            return Drive(rs, false, true);
        }
        // wedged (against a trunk or post too: counted before the trunk steering below, which would otherwise keep pushing into it) or facing the wrong way
        bool waiting = k.BotWait > 0;
        if (waiting) k.BotWait--;
        if (TickNo > 90 && !waiting && (speed < 3.2f || (MathF.Abs(err) > 2.3f && speed < 11f))) k.BotStuck++; else k.BotStuck = Math.Max(0, k.BotStuck - 2);
        if (k.BotStuck > 70) { k.BotStuck = 0; k.BotMode = 75; k.BotDrifting = false; return Drive(err >= 0 ? -1f : 1f, false, true); }
        // landed or spun round facing away and nearly stopped: turn round by reversing (a forward U-turn at full lock sweeps 15 m sideways, off the road)
        if (!DebugPlainBots && TickNo > 90 && !waiting && (MathF.Abs(err) > 2.0f || fx * tp.Tx + fz * tp.Tz < -0.3f) && speed < 7f) { k.BotStuck = 0; k.BotMode = 45; k.BotDrifting = false; return Drive(err >= 0 ? -1f : 1f, false, true); }
        // a trunk or post ahead (off the road, after a shove or a wide line): steer round it, and ease off when it is close
        if (MathF.Abs(err) < 1.4f && TrunkAhead(k, speed, tx, tz) is { } av)
        {
            if (k.Drifting) EndDrift(i, false);
            return Drive(av.Steer, !av.Close || vf < 9f, av.Close && vf > 11f);
        }
        // outside the band the bots' lanes keep to (clear of the road edges and the props beyond them): no lapse, no drift, back to the line
        var band = m.LineBand(s);
        bool outBand = !DebugPlainBots && (tp.D > MathF.Max(band.Hi, m.LineOffset(s)) + 0.8f || tp.D < MathF.Min(band.Lo, m.LineOffset(s)) - 0.8f);
        if (outBand) { k.BotLapse = 0; if (k.BotMistakeKind == 0) k.BotMistake = 0; }

        // lapses of attention (weaker bots)
        if (k.BotLapse > 0) k.BotLapse--;
        else if (!outBand && r1 < (level == BotSkill.Easy ? 0.0012 : level == BotSkill.Normal ? 0.0003 * (1.0 - skill) : 0.0)) k.BotLapse = 30 + (int)(r2 * 40);

        float noiseAmp = level switch { BotSkill.Easy => 0.22f, BotSkill.Normal => 0.10f * (1f - skill) + 0.02f, BotSkill.Hard => 0.02f, _ => 0f };
        if (!DebugPlainBots) noiseAmp = noiseAmp * (0.6f + 0.8f * (1f - pr.Consistency)) + (level == BotSkill.Expert ? 0.012f * (1f - pr.Consistency) : 0f);
        k.BotNoise = k.BotNoise * 0.93f + Gauss(rng) * noiseAmp * 0.25f;

        // steering: feed-forward for the line's curvature, plus a correction for what the aim point says beyond that
        float gripS = RallyTrackModel.SurfaceGrip(k.Surface) * (k.Surface is RallySurface.Ice or RallySurface.Icing or RallySurface.Oil ? k.Car.RallyIceGrip : 1f);
        float aGrip = gripS * TyreGrip * k.Car.Grip;
        float yawMax = MathF.Max(MathF.Min(k.Car.Yaw * Math.Clamp(MathF.Abs(vf) / 9f, 0f, 1f), 1.3f * aGrip / MathF.Max(MathF.Abs(vf), 9f)), YawFloor * k.Car.Yaw);
        float kappa = m.LineCurvature(s + 0.2f * MathF.Max(speed, 11f));
        float ff = Math.Clamp(kappa * MathF.Max(vf, 0f) / yawMax, -1f, 1f);
        float errExpected = m.LineCurvature(s + ld * 0.5f) * ld * 0.5f;       // what a perfect lap would show at the aim point
        float corr = RallyTrackModel.Wrap(err - errExpected);
        float lineHere = m.LineOffset(s);
        float myShift = PersonalShift(k, m, s, lineHere);
        float dev = tp.D - (lineHere + myShift);
        float steer = ff + corr * (2.2f + 7.2f / MathF.Max(speed, 11f)) - k.Om * 0.06f + k.BotNoise;
        if (k.BotLapse > 0 && !DebugPlainBots && MathF.Abs(corr) > 0.3f) k.BotLapse = 0;      // it wakes up once it is visibly off its line
        if (k.BotLapse > 0) steer *= 0.15f;

        // speed
        var prof = ProfileFor(m, k, gripUse, topFrac);
        // mild catch-up (a little stronger with personalities, whose spread of pace would otherwise string a big field out past the finish countdown)
        float rb = N > 1 ? (DebugPlainBots ? 0.985f + 0.04f * (k.Place - 1) / (N - 1) : 0.975f + 0.065f * (k.Place - 1) / (N - 1)) : 1f;
        float look = DebugPlainBots ? 0.25f : 0.31f - 0.12f * pr.Brake;                 // late brakers look less far down the road
        float vt = MathF.Max(m.ProfileAt(prof, s + look * speed) * rb, JumpFloor(k, m, s));
        // on a shortcut, its own profile ends at its exit: the main road's corners just after the rejoin count too (at rally pace a kart that
        // leaves a shortcut flat out cannot make the bend behind it)
        if (m != _m && m.Length - s < 150f && JumpFloor(k, m, s) <= 0f)
        {
            var pm = ProfileFor(_m, k, gripUse, topFrac);
            float left = MathF.Max(m.Length - s, 0f);
            for (float j = 0f; j <= 80f; j += 8f)
                vt = MathF.Min(vt, MathF.Sqrt(Sq(_m.ProfileAt(pm, _m.WrapS(m.ToS + j)) * rb) + 2f * BotBrake * (left + j)));
        }
        bool tail = false;
        if (!DebugPlainBots)
        {
            // off the racing line in a corner costs a little speed; a pass on a straight earns a little; a late-braking mistake carries too much
            float kapA = MathF.Abs(m.LineCurvature(s + 0.3f * speed));
            if (kapA > 1f / 150f) vt *= 1f - Math.Clamp(MathF.Abs(myShift) * kapA * 2f, 0f, 0.04f);
            else if (k.BotPassTicks > 0) vt *= 1f + 0.035f * pr.Aggression;
            if (k.BotMistake > 0 && k.BotMistakeKind == 1) vt *= 1.07f;
            if (k.BotYield) vt *= 0.93f;
            // right behind a kart in its line and not (yet) out of its wake: keep a gap of 12 to 22 m (about a third to half a second; the more
            // patient hang back further) instead of running nose to tail, and brake for it when closing (a pass first pulls out of the wake)
            float keep = 12f + 10f * pr.Draft;
            tail = k.BotTailGap < keep && k.BotTailV > 15f;      // (not behind a kart that is stopped or spinning: that one is steered round)
            if (tail) vt = MathF.Min(vt, k.BotTailV * (0.95f + 0.05f * k.BotTailGap / keep));
            vt = MathF.Max(vt, JumpFloor(k, m, s));     // nothing (a yield, an off-line corner) takes a kart under the speed a jump needs
        }
        if (!DebugPlainBots) vt = MathF.Min(vt, MathF.Max(OwnPathSpeed(k, m, s, gripUse), JumpFloor(k, m, s)));     // before the shortcuts: those set their own speeds
        float vMain = vt;
        vt = RouteSpeed(k, m, s, vt, gripUse, topFrac);
        bool forRoute = vt < vMain - 0.01f;      // slowing for the turn into a chosen shortcut: a boost or a strip's left-over speed must not carry it past the mouth
        vt = ElementSpeed(k, m, s, vf, vt, skill, level, out bool hold);
        // speed strips: while on a boost strip (and its afterglow) the target rises to the raised cap, as far as the corners ahead allow; the speed that is left
        // over afterwards is coasted off instead of braked unless a corner needs it. Never near a jump (those have their own floor).
        if (k.Strip.Ticks > 0) k.BotStripMem = 150; else if (k.BotStripMem > 0) k.BotStripMem--;
        if (k.BotStripMem > 0 && JumpFloor(k, m, s) <= 0f && !forRoute)
        {
            float env = BrakeEnvelope(m, prof, s);
            if (k.Strip.Boosting) vt = MathF.Max(vt, MathF.Min(vt * k.Strip.Mult, env));
            else if (vf > vt * 1.08f && vf <= env * 1.02f) vt = vf;
        }
        bool acc = vf < vt && !hold;
        float slack = DebugPlainBots ? 1.08f : 1.05f + 0.06f * pr.Brake;
        bool brake = (vf > vt * (forRoute || tail ? 1.02f : slack) && vf > 16f) || (hold && vf > 0.6f);
        if (hold && vf <= 0.6f) { acc = false; brake = false; }
        if (k.BotLapse > 0) { acc = true; brake = false; }
        if (k.BotMistake > 0 && k.BotMistakeKind == 2 && !hold) acc = false;          // a lift
        // well off its heading (after a shove, a slide or a spin): lift, and brake when it is far off, until the nose points down its line again
        if (!DebugPlainBots && vf > 22f && MathF.Abs(corr) > 0.45f && JumpFloor(k, m, s) <= 0f) { acc = false; if (MathF.Abs(corr) > 0.7f && vf > 29f) brake = true; }
        k.BotWait = hold ? 20 : k.BotWait;

        // drifting: long corners only
        if (k.BotDriftCd > 0) k.BotDriftCd--;
        float c0 = m.LineCurvature(s + 5f), c1 = m.LineCurvature(s + 25f), c2 = m.LineCurvature(s + 50f);
        if (!k.Drifting)
        {
            bool ok = canDrift && (DebugPlainBots || (MathF.Abs(myShift) < 1.2f && MathF.Abs(dev) < 1.5f && k.BotPassTicks == 0 && !outBand)) && k.Grounded && speed >= 25f && k.BotDriftCd == 0 && !brake && !hold && k.SpinTicks == 0 && k.BotLapse == 0
                && MathF.Abs(c0) > 1f / 90f && MathF.Sign(c0) == MathF.Sign(c1) && MathF.Sign(c1) == MathF.Sign(c2)
                && MathF.Abs(c1) > 1f / 130f && MathF.Abs(c2) > 1f / 150f && MathF.Abs(dev) < 2f && NoElementNear(m, s, 72f);
            if (ok) return Drive(MathF.Sign(c0) * 0.8f, true, true);
        }
        else
        {
            float cEnd = m.LineCurvature(s + 22f);
            bool stop = MathF.Sign(cEnd) != k.DriftDir || MathF.Abs(cEnd) < 1f / 170f || MathF.Abs(dev) > 3.5f || speed < 18f || outBand || (!DebugPlainBots && MathF.Abs(dev) > 2.5f);
            if (stop)
            {
                k.BotDriftCd = 120;
                return Drive(steer, true, false);     // let go of the brake thumb: the boost
            }
            // in a drift the path turns at dir * kf * wBase (kf 0.3..1.2 from the steering input): pick kf to match the line
            float aD = (0.5f + 0.5f * gripS) * TyreGrip * k.Car.Grip;
            float wBase = MathF.Min(1.35f * aD / MathF.Max(speed, 11f), k.Car.Yaw * 1.1f);
            float kfWant = MathF.Abs(kappa) * speed / MathF.Max(wBase, 0.1f);
            float sIn = Math.Clamp((kfWant - 0.75f) / 0.45f - dev * k.DriftDir * 0.3f, -1f, 1f);
            return Drive(k.DriftDir * sIn + corr * 0.4f, true, true);
        }

        steer = Math.Clamp(steer, -1f, 1f);
        if (brake && !acc) return Drive(steer, false, true);
        return Drive(steer, acc, false);
    }

    /// <summary>The nearest obstacle collider (<see cref="RallyObstacles"/>) in the corridor from the kart to its aim point (<paramref name="ax"/>,
    /// <paramref name="az"/>) or along its motion, within a look-ahead that grows with speed. Returns the steer towards a point beside it (on the
    /// side of the line to the aim point, so the kart threads back to the road between trunks) and whether it is close enough to brake for.
    /// Null when the way is clear.</summary>
    private (float Steer, bool Close)? TrunkAhead(Kart k, float speed, float ax, float az)
    {
        if (_obs.Items.Length == 0 && _lb.Length == 0) return null;
        float look = Math.Clamp(3f + speed * 0.75f, 5f, 32f), halfW = k.B.Shape.HalfWidth + 0.7f;
        float best = float.MaxValue; int hit = -1; float hx = 0f, hz = 0f, hLat = 0f, hX = 0f, hZ = 0f, hR = 0f;
        Span<(float X, float Z, float R, float Y, float Top, int Id)> loose = stackalloc (float, float, float, float, float, int)[24];
        for (int ray = 0; ray < 2; ray++)
        {
            float rx0, rz0;
            if (ray == 0) { rx0 = ax - k.X; rz0 = az - k.Z; }
            else if (speed > 2f) { rx0 = k.Vx; rz0 = k.Vz; }
            else { rx0 = MathF.Sin(k.Psi); rz0 = -MathF.Cos(k.Psi); }
            float len = MathF.Sqrt(rx0 * rx0 + rz0 * rz0);
            if (len < 1e-3f) continue;
            float dx = rx0 / len, dz = rz0 / len, reach = ray == 0 ? MathF.Min(look, len) : Math.Clamp(2f + speed * 0.45f, 3f, 18f);
            for (int p = 0; p < 3; p++)
            {
                float t = reach * p * 0.5f;
                foreach (int n in _obs.Near(k.X + dx * t, k.Z + dz * t))
                {
                    var o = _obs.Items[n];
                    if (k.Y < o.Y - RallyObstacles.BelowReach || k.Y > o.Top) continue;
                    float ox = o.X - k.X, oz = o.Z - k.Z, along = ox * dx + oz * dz, lat = ox * -dz + oz * dx;
                    if (along < -0.5f || along > reach + o.R || MathF.Abs(lat) > o.R + halfW || along >= best) continue;
                    best = along; hit = n; hx = dx; hz = dz; hLat = lat; hX = o.X; hZ = o.Z; hR = o.R;
                }
                // the loose props (logs, stones, presents) where they lie now: steered round the same way
                int nl = LooseCircles(k.X + dx * t, k.Z + dz * t, loose);
                for (int c = 0; c < nl; c++)
                {
                    var o = loose[c];
                    if (k.Y < o.Y - 1f || k.Y > o.Top) continue;
                    float ox = o.X - k.X, oz = o.Z - k.Z, along = ox * dx + oz * dz, lat = ox * -dz + oz * dx;
                    if (along < -0.5f || along > reach + o.R || MathF.Abs(lat) > o.R + halfW || along >= best) continue;
                    best = along; hit = o.Id; hx = dx; hz = dz; hLat = lat; hX = o.X; hZ = o.Z; hR = o.R;
                }
            }
        }
        if (hit < 0) { k.BotAvoid = -1; return null; }
        // pass beside it, on the side of the line towards the aim point (the lateral offset of the trunk says which side is shorter); the side is kept
        // while the same trunk is in the way, so the bot does not dither
        float side = hit == k.BotAvoid ? k.BotAvoidSide : MathF.Abs(hLat) > 0.15f ? -MathF.Sign(hLat) : 1f;
        k.BotAvoid = hit; k.BotAvoidSide = side;
        float clear = hR + halfW + 0.6f;
        float px = hX + -hz * side * clear, pz = hZ + hx * side * clear;
        float err = RallyTrackModel.Wrap(MathF.Atan2(px - k.X, -(pz - k.Z)) - k.Psi);
        return (Math.Clamp(err * 3f, -1f, 1f), best < MathF.Max(4f, speed * 0.35f));
    }

    /// <summary>True when the straight way from the kart to (<paramref name="x"/>, <paramref name="z"/>) runs into a block of tunnel rock
    /// (<see cref="RallyTunnelRock"/>) at the kart's height, with the kart's half width to spare.</summary>
    private bool RockBetween(Kart k, float x, float z)
    {
        if (_rock.Items.Length == 0) return false;
        float dx = x - k.X, dz = z - k.Z, len = MathF.Sqrt(dx * dx + dz * dz);
        if (len < 1e-3f) return false;
        float hw = k.B.Shape.HalfWidth + 0.3f;
        int steps = (int)MathF.Ceiling(len / 2f);
        for (int j = 0; j <= steps; j++)
        {
            float px = k.X + dx * j / steps, pz = k.Z + dz * j / steps;
            foreach (int n in _rock.Near(px, pz))
            {
                ref readonly var o = ref _rock.Items[n];
                if (k.Y < o.Y0 - RallyTunnelRock.BelowReach || k.Y > o.Top) continue;
                float ax = MathF.Sin(o.Psi), az = -MathF.Cos(o.Psi), ox = px - o.X, oz = pz - o.Z;
                if (MathF.Abs(ox * ax + oz * az) < o.HalfLength + hw && MathF.Abs(ox * -az + oz * ax) < o.HalfWidth + hw) return true;
            }
        }
        return false;
    }

    private PlayerInput Drive(float steer, bool accel, bool brake) =>
        new(Math.Clamp(steer, -1f, 1f), 0f, (accel ? Buttons.A : Buttons.None) | (brake ? Buttons.B : Buttons.None), 0, 0, 0, TickNo + 1);

    private static bool NoElementNear(RallyTrackModel m, float s, float range)
    {
        foreach (var e in m.Elements) if (MathF.Abs(e.Smid - s) < range + e.Reach) return false;
        return true;
    }
}

public partial class JingleRally
{
    /// <summary>Test only: where the bots aim, as a lateral offset (m, + right) by arc length; null = the planned racing line. Used to drive a deliberate corner cut.</summary>
    public Func<float, float>? DebugAimOffset { get; set; }

    /// <summary>Test only: force the bots' route choice: null = by skill; otherwise the set of route ids every bot takes (empty = none, they stay on the main road).</summary>
    public IReadOnlySet<string>? DebugForceRoutes { get; set; }

    /// <summary>The point <paramref name="ld"/> metres ahead on the way the bot plans to go: along its own road, into the shortcut it chose, or from the end of a shortcut back onto the main road.</summary>
    private (float X, float Z) AimOnPlan(Kart k, float ld)
    {
        var m = k.M;
        float s = k.Tp.S;
        if (m == _m)
        {
            if (DebugAimOffset is not null)
            {
                var p = _m.PositionAt(s + ld, DebugAimOffset(_m.WrapS(s + ld)));
                return (p.X, p.Z);
            }
            for (int r = 1; r < _pieces.Length; r++)
            {
                if (k.BotChoice[r] != 1) continue;
                var rt = _pieces[r];
                float toFork = rt.FromS - s;
                if (toFork > 0f && toFork < ld) return rt.LinePoint(ld - toFork);
                if (toFork <= 0f && -toFork < RallyTrackModel.MouthLength * 0.9f)
                {
                    var tr = rt.Project(k.X, k.Z, -1, k.Y);
                    var a = rt.LinePoint(tr.S + ld);
                    // still on the main road where the shortcut has parted from it behind the rock between them (the ice cave's mouth): it
                    // missed the turn in, so it stays on the main road this time rather than drive into the rock
                    if (!RockBetween(k, a.X, a.Z)) return a;
                    k.BotChoice[r] = -1;
                }
            }
            return BotLinePoint(k, m, s + ld);
        }
        // on a shortcut
        if (k.BotChoice[m.PieceIndex] == -1 && s < RallyTrackModel.MouthLength)
            return _m.LinePoint(m.MasterS(s) + ld);       // wandered in by accident: back to the main line
        float target = s + ld;
        // near the rejoin: aim down the main road from where the shortcut joins it (easing over to the racing line, as BotLinePointRaw does after
        // the exit), not at the racing line across the road: a shortcut meets the main road at an angle, and at rally pace a kart that turns for
        // the far side there slides over it
        if (target > m.Length - 10f)
        {
            float over = MathF.Max(target - m.Length, 0f) + 10f, ms = _m.WrapS(m.ToS + over);
            float w = Sq(1f - MathF.Min(over / ExitBlend, 1f));
            var p = _m.PositionAt(ms, ExitLateral(m) * w + _m.LineOffset(ms) * (1f - w));
            return (p.X, p.Z);
        }
        return BotLinePoint(k, m, target);
    }

    private readonly Dictionary<RallyTrackModel, float> _exitLat = new();

    /// <summary>How far right of the main road's centre a shortcut's end lies.</summary>
    private float ExitLateral(RallyTrackModel rt)
    {
        lock (_exitLat)
        {
            if (_exitLat.TryGetValue(rt, out float d)) return d;
            var pe = rt.PositionAt(rt.Length - 0.01f, 0f);
            return _exitLat[rt] = Math.Clamp(_m.Project(pe.X, pe.Z, -1, pe.Y).D, -_m.Data.Points[0].W * 0.5f, _m.Data.Points[0].W * 0.5f);
        }
    }

    /// <summary>Decides, once per pass, whether the bot takes each shortcut ahead: by skill and the shortcut's risk (Easy hardly ever, Expert most of the time), a boost in hand helps.</summary>
    private void DecideRoutes(int i, Kart k, float skill, BotSkill level)
    {
        if (_pieces.Length < 2 || k.M != _m) return;
        float s = k.Tp.S;
        for (int r = 1; r < _pieces.Length; r++)
        {
            var p = _pieces[r];
            float toFork = p.FromS - s;
            if (toFork > 250f || toFork < -2f) { if (toFork < -RallyTrackModel.MouthLength) k.BotChoice[r] = 0; continue; }
            if (k.BotChoice[r] != 0 && k.BotChoiceLap[r] == k.LapsDone + 1) continue;
            bool take;
            if (DebugForceRoutes is { } force) take = force.Contains(p.RouteId);
            else
            {
                float risk = p.Route!.Risk;
                float pTake = level switch
                {
                    BotSkill.Easy => 0.04f * (1f - risk),
                    BotSkill.Normal => Math.Clamp((skill - risk * 0.6f) / 0.5f, 0f, 1f) * 0.8f,
                    BotSkill.Hard => Math.Clamp((skill - risk * 0.5f) / 0.4f, 0f, 1f) * 0.9f,
                    _ => Math.Clamp((1.05f - risk * 0.45f) / 0.5f, 0f, 1f) * 0.9f,
                };
                if (k.BoostTicks > 20 && level != BotSkill.Easy) pTake = MathF.Min(1f, pTake + 0.15f);
                // mild catch-up: the ones at the back gamble more
                if (N > 1 && level != BotSkill.Easy) pTake = MathF.Min(1f, pTake + 0.1f * (k.Place - 1) / (N - 1));
                pTake = level == BotSkill.Easy ? pTake : PersonalTake(i, k, r, pTake);
                take = Trait(i, (uint)(0x5C07 + r * 977 + (k.LapsDone + 1) * 131)) < pTake;
            }
            k.BotChoice[r] = (sbyte)(take ? 1 : -1);
            k.BotChoiceLap[r] = k.LapsDone + 1;
        }
    }

    /// <summary>On the way into a chosen shortcut: respect its first corner and its jump (the profile of the shortcut starts when the kart is on it).</summary>
    private float RouteSpeed(Kart k, RallyTrackModel m, float s, float vt, float gripUse, float topFrac)
    {
        if (m != _m) return vt;
        for (int r = 1; r < _pieces.Length; r++)
        {
            if (k.BotChoice[r] != 1) continue;
            var rt = _pieces[r];
            float toFork = rt.FromS - s;
            if (toFork > 125f || toFork < -RallyTrackModel.MouthLength * 0.9f) continue;
            var prof = ProfileFor(rt, k, gripUse, topFrac);
            float local = toFork > 0 ? 0f : rt.Project(k.X, k.Z, -1, k.Y).S;
            float v0 = rt.ProfileAt(prof, local);
            float vr = toFork > 0 ? MathF.Sqrt(v0 * v0 + 2f * BotBrake * toFork) : v0;
            // coming in far too fast to make the turn into it (on a boost, or landing off a jump right at its mouth): it stays on the main road this time
            float vk = MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz);
            float vIn = MathF.Max(v0, JumpFloorOn(k, rt, 0f));
            if (toFork > 0f && toFork < 45f && vk * vk - vIn * vIn > 2f * BrakeDecel * (toFork + 8f)) { k.BotChoice[r] = -1; continue; }      // landing or boosted too fast to brake for its mouth
            // the turn into its mouth (the arc onto its line 25 m in): brake for it in time; only when even that is too late it stays on the main road
            if (toFork < 60f && vk > 20f)
            {
                float vTurn = TurnSpeedInto(k, rt, MathF.Max(local, 0f) + 25f, out float dist);
                if (vTurn < vk)
                {
                    if (vk * vk - vTurn * vTurn > 2f * BotBrake * 0.8f * dist) { k.BotChoice[r] = -1; continue; }
                    vr = MathF.Min(vr, vTurn);
                }
            }
            vt = MathF.Max(vr, JumpFloorOn(k, rt, toFork > 0 ? -toFork : local));      // the shortcut's profile counts from here on, not the main road's beyond the fork
        }
        return vt;
    }

    /// <summary>The fastest speed at which the kart can bend its path onto the shortcut's line point at route distance <paramref name="at"/> with the
    /// grip it has (the arc through that point tangent to its motion needs 2 v² off / d² of lateral grip); <paramref name="dist"/>: how far that point is.</summary>
    private static float TurnSpeedInto(Kart k, RallyTrackModel rt, float at, out float dist)
    {
        var (px, pz) = rt.LinePoint(at);
        float dx = px - k.X, dz = pz - k.Z, d2 = dx * dx + dz * dz;
        dist = MathF.Sqrt(d2);
        float v = MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz);
        if (d2 < 1f || v < 1f) return float.MaxValue;
        float off = MathF.Abs(k.Vx / v * dz - k.Vz / v * dx);
        if (off < 0.05f) return float.MaxValue;
        return MathF.Sqrt(0.8f * TyreGrip * k.Car.Grip * d2 / (2f * off));
    }

    private readonly Dictionary<RallyTrackModel, float[]> _jumpS = new();

    /// <summary>Where the bots must carry speed: the start of each ramp, of each gap that has no ramp in front of it, and of each launch pad.</summary>
    private float[] JumpStarts(RallyTrackModel m)
    {
        lock (_jumpS)
        {
            if (_jumpS.TryGetValue(m, out var cached)) return cached;
            var list = new List<float>();
            foreach (var r in m.Data.Ramps) list.Add(m.SAtU(r.U0));
            foreach (var g in m.Data.Gaps)
                if (!m.Data.Ramps.Any(r => MathF.Abs(r.U1 - g.U0) < 0.01f) && !m.Elements.Any(e => e.Kind is RallyElementKind.Drawbridge or RallyElementKind.MovingPlatform && MathF.Abs(e.Data.U0 - g.U0) < 0.01f))
                    list.Add(m.SAtU(g.U0));
            foreach (var e in m.Elements) if (e.Kind == RallyElementKind.LaunchPad) list.Add(e.S0);
            return _jumpS[m] = list.ToArray();
        }
    }

    private float JumpFloor(Kart k, RallyTrackModel m, float s) => JumpFloorOn(k, m, s);

    /// <summary>Slowest approach speed (m/s) at which a bot of this car clears a jump, whatever its skill.</summary>
    private float JumpFloorOn(Kart k, RallyTrackModel m, float s)
    {
        float L = m.Length;
        foreach (float js in JumpStarts(m))
        {
            float rel = js - s;
            if (!m.IsOpen) rel -= MathF.Round(rel / L) * L;
            if (rel > -11f && rel < 100f) return MathF.Min(k.Car.RallyTop * 0.97f, BotJumpFloor);
        }
        return 0f;
    }

    /// <summary>Waits for drawbridges and trapdoors, slips through blades, arms, snowballs and icicles. Returns the target speed; <paramref name="hold"/> = stop and wait.</summary>
    private float ElementSpeed(Kart k, RallyTrackModel m, float s, float vf, float vt, float skill, BotSkill level, out bool hold)
    {
        hold = false;
        var els = m.Elements;
        if (els.Length == 0 && _pieces.Length == 1) return vt;
        bool aware = level != BotSkill.Easy && skill >= 0.45f;
        float v = MathF.Max(vf, 9f);
        var pos = m.PositionAt(s, m.LineOffset(s));
        foreach (var e in els)
        {
            float dist = e.S0 - s;
            switch (e.Kind)
            {
                case RallyElementKind.Drawbridge:
                case RallyElementKind.Trapdoor:
                    {
                        if (dist < -2f || dist > 125f) break;
                        float cross = (e.S1 - e.S0 + 6f) / MathF.Max(v, 14f);
                        float ta = MathF.Max(0f, dist - 3f) / v;
                        bool ok = e.Kind == RallyElementKind.Drawbridge
                            ? e.DeckDown(_t + ta) && e.DeckDown(_t + ta + cross)
                            : !e.TrapOpen(_t + ta) && !e.TrapOpen(_t + ta + cross);
                        if (ok) break;
                        vt = MathF.Min(vt, dist < 50f ? 14f : vt);
                        if (dist < 25f && dist > -1f) vt = MathF.Min(vt, MathF.Max(0f, (dist - 6f) * 1.4f));
                        if (dist < 9f && dist > -1f) hold = true;
                        break;
                    }
                case RallyElementKind.MovingPlatform:
                    {
                        if (dist < -2f || dist > 108f) break;
                        vt = MathF.Min(vt, 18f);
                        float edge = e.PlatformCentre(_t) - e.Length * 0.5f;          // near edge of the platform
                        bool aligned = edge <= e.S0 + 0.6f && e.PlatformVelocity(_t) >= -0.2f;
                        if (dist < 18f && dist > -0.5f && !aligned) { hold = true; }
                        else if (dist < 18f) vt = MathF.Max(vt, 11f);
                        break;
                    }
                case RallyElementKind.SpinBlade:
                case RallyElementKind.SwingArm:
                case RallyElementKind.SnowballCannon:
                case RallyElementKind.Icicle:
                    {
                        if (!aware) break;
                        float d2 = e.Smid - s;
                        if (d2 < -3f || d2 > 72f) break;
                        float ta = MathF.Max(0f, d2) / v;
                        bool danger = false;
                        for (float tt = ta - 0.45f; tt <= ta + 0.35f && !danger; tt += 0.1f)
                        {
                            float t2 = _t + MathF.Max(0f, tt);
                            // the kart is somewhere within a car length of the point where the line passes the element
                            for (float off = -3f; off <= 3f && !danger; off += 3f)
                            {
                                var pp = m.PositionAt(e.Smid + off, m.LineOffset(e.Smid + off));
                                danger = e.Kind switch
                                {
                                    RallyElementKind.SpinBlade or RallyElementKind.SwingArm => e.ArmHits(t2, pp.X, pp.Z),
                                    RallyElementKind.SnowballCannon => e.Ball(t2, out float bx, out float bz, out _) && (bx - pp.X) * (bx - pp.X) + (bz - pp.Z) * (bz - pp.Z) < (e.Radius + 2f) * (e.Radius + 2f),
                                    _ => e.IcicleState(t2, out _) == 2 && e.InCircle(pp.X, pp.Z, e.Radius + 1f),
                                };
                            }
                        }
                        float dare = DebugPlainBots ? 0f : 5.4f * k.Pers.Risk;                  // the bold slip through faster
                        if (danger && d2 < 61f) vt = MathF.Min(vt, d2 < 22f ? 11f + dare : 20f + dare);
                        break;
                    }
                default:
                    if (e.Critter is not null && aware) vt = CritterSpeed(k, m, s, v, vt, e, skill);     // JingleRally.Critters.cs
                    break;
            }
        }
        _ = pos;
        return vt;
    }
}

// Bots, speed strips and surface patches: a bot bends its racing line toward a boost (a boost strip or a boost pad; when that costs at most 1.2 m of
// sideways shift per 25 m of road) and away from a slow patch that covers its line (a slow strip, or a zone of deep snow, slush, mud or jelly, the
// surfaces that cap the speed; to the nearer clear side, if there is one), and plans its braking with the raised or lowered cap. Patches never span the whole road
// (validator rule "clear lane"), so there is always a way past. Each bot makes its own call per patch and lap (seeded by its slot, more often the
// stronger it is), so some take the boost and some keep their line, some drive around a patch and some risk it.
public partial class JingleRally
{
    /// <summary>A boost or slow patch on a piece: a speed strip element or a surface zone, by arc length and lateral fraction.</summary>
    private readonly record struct Patch(int Index, bool Boost, float S0, float S1, float Smid, float LatMin, float LatMax, float LatMid, float Half, bool Zone = false);

    private readonly Dictionary<RallyTrackModel, Patch[]> _stripEls = new();

    private Patch[] StripsOf(RallyTrackModel m)
    {
        lock (_stripEls)
        {
            if (!_stripEls.TryGetValue(m, out var a))
            {
                var l = new List<Patch>();
                foreach (var e in m.Elements)
                    if (e.Kind is RallyElementKind.BoostStrip or RallyElementKind.SlowStrip)
                        l.Add(new Patch(l.Count, e.Kind == RallyElementKind.BoostStrip, e.S0, e.S1, e.Smid, e.LatMin, e.LatMax, e.LatMid, e.Half));
                foreach (var z in m.Data.SurfaceZones)
                {
                    // patches that slow a kart down (deep snow, mud, slush, jelly) and boost pads; a bot keeps its line over light snow and over the
                    // slippery ones (ice, oil, icing do not cap the speed, its speed profile already allows for the grip; swinging around costs more)
                    bool slow = RallyTrackModel.SurfaceCap(z.Surface) < 0.79f || RallyTrackModel.SurfaceDrag(z.Surface) > 0f;
                    if (z.Surface != RallySurface.Boost && (!slow || RallyTrackValidator.IsPlainSurface(z.Surface))) continue;
                    float s0 = m.SAtU(z.U0), s1 = m.SAtU(z.U1);
                    if (s1 < s0) s1 += m.Length;
                    float sm = (s0 + s1) * 0.5f;
                    l.Add(new Patch(l.Count, z.Surface == RallySurface.Boost, s0, s1, sm, z.LatMin, z.LatMax, (z.LatMin + z.LatMax) * 0.5f, m.PositionAt(sm, 0).Half, true));
                }
                _stripEls[m] = a = l.ToArray();
            }
            return a;
        }
    }

    /// <summary>Whether this bot goes for (a boost) or around (a slow patch) patch <paramref name="p"/> on this lap: its own coin, weighted by its skill.</summary>
    private static bool BotTakes(Kart k, RallyTrackModel m, in Patch p)
    {
        uint h = unchecked((uint)(k.BotSeed * 73856093) ^ (uint)((p.Index + 1) * 19349663) ^ (uint)((k.LapsDone + 1) * 83492791) ^ (uint)(m.PieceIndex * 2654435761u));
        h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
        float r = (h & 0xffff) / 65535f, sk = Math.Clamp(k.BotSkillNow, 0f, 1f);
        return r < (p.Boost ? 0.35f + 0.6f * sk : 0.45f + 0.55f * sk);
    }

    /// <summary>Highest speed (m/s) from which the kart can still brake for the corners ahead (the profile, with a braking rate a little under the kart's).</summary>
    private float BrakeEnvelope(RallyTrackModel m, float[] prof, float s)
    {
        float env = 199f;
        foreach (float d in new[] { 6f, 12f, 20f, 30f, 45f, 60f, 80f, 110f, 145f })
        {
            float v = m.ProfileAt(prof, s + d);
            env = MathF.Min(env, MathF.Sqrt(v * v + 2f * BotBrakeEnvelope * d));
        }
        return env;
    }

    private static float RelAhead(RallyTrackModel m, float to, float from)
    {
        float d = to - from;
        if (!m.IsOpen) d -= MathF.Round(d / m.Length) * m.Length;
        return d;
    }

    /// <summary>The lateral offset the bot wants at arc length <paramref name="s"/>: its racing line, bent for strips and patches.</summary>
    private float BotOffset(Kart k, RallyTrackModel m, float s, bool aware)
    {
        float off = m.LineOffset(s);
        var strips = StripsOf(m);
        if (strips.Length == 0 || !aware) return off;
        float shiftSum = 0f;
        foreach (var e in strips)
        {
            float toStart = RelAhead(m, e.S0, s), toEnd = RelAhead(m, e.S1, s);
            bool hazard = e.Zone && !e.Boost;
            if (toStart > (hazard ? 108f : 180f) || toEnd < (hazard ? -54f : -32f)) continue;
            if (!BotTakes(k, m, e)) continue;
            float half = e.Half;
            if (hazard)
            {
                // a slow surface (deep snow, slush, mud, jelly): where the line runs over it, move just past its edge on the side the line is nearer
                // (if that side leaves the kart on the road), and drift back to the line after it
                float lineMid = m.LineOffset(e.Smid), lim = half - 2.2f;
                float edgeL = e.LatMin * half - 1.5f, edgeR = e.LatMax * half + 1.5f;
                bool canL = e.LatMin > -0.99f && edgeL >= -lim, canR = e.LatMax < 0.99f && edgeR <= lim;
                if (!canL && !canR) continue;
                bool goL = !canR || (canL && MathF.Abs(edgeL - lineMid) <= MathF.Abs(edgeR - lineMid));
                float sh = goL ? MathF.Min(0f, edgeL - off) : MathF.Max(0f, edgeR - off);
                if (MathF.Abs(sh) > 9f) continue;                         // too far across the road to be worth it
                float wz = toStart > 0f ? 1f - toStart / 108f : toEnd >= 0f ? 1f : 1f + toEnd / 54f;
                if (wz <= 0f) continue;
                wz = wz * wz * (3f - 2f * wz);
                if (MathF.Abs(sh * wz) > MathF.Abs(shiftSum)) shiftSum = sh * wz;
                continue;
            }
            float lo = e.LatMin * half + 1.3f, hi = e.LatMax * half - 1.3f;
            if (hi < lo) { lo = hi = e.LatMid * half; }
            float limit = half - 2.6f;
            float line = m.LineOffset(e.Smid);
            float shift;
            if (e.Boost)
            {
                float want = Math.Clamp(line, lo, hi);
                shift = Math.Clamp(want, -limit, limit) - line;
            }
            else
            {
                if (line < lo - 1.2f || line > hi + 1.2f || e.LatMax - e.LatMin >= 1.8f) continue;     // the line does not touch it, or it covers the whole road
                float left = e.LatMin * half - 1.8f, right = e.LatMax * half + 1.8f;
                bool okL = left >= -limit, okR = right <= limit;
                if (!okL && !okR) continue;
                float sl = left - line, sr = right - line;
                shift = !okR || (okL && MathF.Abs(sl) <= MathF.Abs(sr)) ? sl : sr;
            }
            float run = MathF.Max(45f, MathF.Abs(shift) / 1.2f * 45f);
            if (run > 135f) continue;                 // too far across the road to be worth it
            float w = toStart > 0f ? 1f - toStart / run : toEnd >= 0f ? 1f : 1f + toEnd / 32f;
            if (w <= 0f) continue;
            if (MathF.Abs(shift * w) > MathF.Abs(shiftSum)) shiftSum = shift * w;
        }
        return off + shiftSum;
    }

    private (float X, float Z) StripLinePoint(Kart k, RallyTrackModel m, float s)
    {
        var strips = StripsOf(m);
        bool aware = k.BotAware;
        bool swerve = aware && CritterSwerving(k, m);                   // steering round a critter (JingleRally.Critters.cs)
        if ((strips.Length == 0 || !aware) && !swerve) return m.LinePoint(s);
        float off = strips.Length == 0 ? m.LineOffset(s) : BotOffset(k, m, s, true);
        if (swerve) off = CritterBend(k, m, s, off);
        var p = m.PositionAt(s, off);
        return (p.X, p.Z);
    }
}
