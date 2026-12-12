using PartyElephant.Core.Contracts;

namespace PartyElephant.Core.Minigames;

// Bots for Jingle Rally. They follow the racing line (smoothed centreline, kept clear of walls and open edges),
// pure-pursuit steering, a speed profile from the line's curvature and the surface grip, drifts in long corners,
// reverse out of trouble. Skill changes the share of the grip they dare to use, their top speed, steering noise,
// lapses of attention and whether they drift.
public partial class JingleRally
{
    private float[] ProfileFor(Kart k, float gripUse, float topFrac)
    {
        float g = MathF.Round(gripUse * 25f) / 25f;
        float aLat = TyreGrip * k.Car.Grip * g * g * 0.92f;
        float vTop = MathF.Round(k.Car.Top * topFrac * 50f) / 50f;
        return _m.SpeedProfile(aLat, vTop, 13f, 6f);
    }

    public override PlayerInput BotInput(int playerId, Random rng, BotSkill level)
    {
        if (!Index.TryGetValue(playerId, out int i)) return PlayerInput.Idle;
        var k = _k[i];
        if (k.State != KS.Racing || Gone[i]) return PlayerInput.Idle;

        float skill = SkillFor(i, level);
        float topFrac = level switch { BotSkill.Easy => 0.78f + 0.1f * skill, BotSkill.Normal => 0.86f + 0.12f * skill, BotSkill.Hard => 0.97f, _ => 1f };
        float gripUse = 0.66f + 0.31f * Math.Clamp(skill, 0f, 1f);
        bool canDrift = level != BotSkill.Easy && skill >= 0.55f;
        double r1 = rng.NextDouble(), r2 = rng.NextDouble();

        float fx = MathF.Sin(k.Psi), fz = -MathF.Cos(k.Psi);
        float speed = MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz);
        float vf = k.Vx * fx + k.Vz * fz;
        float s = k.Tp.S;

        // aim at a point on the racing line
        float ld = Math.Clamp(5f + 0.38f * MathF.Max(vf, 0f), 6f, 28f) * (level == BotSkill.Easy ? 0.75f : 1f);
        bool onVerge = MathF.Abs(k.Tp.D) > k.Tp.Half - 0.5f;     // on or at the edge of the soft verge: look closer to get back onto the road line
        if (onVerge && DebugAimOffset is null) ld = MathF.Min(ld, 4f + 0.45f * MathF.Max(vf, 0f) * 0.6f);
        var (tx, tz) = AimPoint(s + ld);
        float refPsi = k.Drifting && speed > 1f ? MathF.Atan2(k.Vx, -k.Vz) : k.Psi;     // in a drift the nose points off the path
        float err = RallyTrackModel.Wrap(MathF.Atan2(tx - k.X, -(tz - k.Z)) - refPsi);

        // recovery: reverse out when wedged or facing the wrong way
        if (k.BotMode > 0)
        {
            k.BotMode--;
            float rs = err >= 0 ? -1f : 1f;
            return Drive(rs, false, true);
        }
        if (TickNo > 90 && (speed < 1.8f || (MathF.Abs(err) > 2.3f && speed < 6f))) k.BotStuck++; else k.BotStuck = Math.Max(0, k.BotStuck - 2);
        if (k.BotStuck > 70) { k.BotStuck = 0; k.BotMode = 75; k.BotDrifting = false; }

        // lapses of attention (weaker bots)
        if (k.BotLapse > 0) k.BotLapse--;
        else if (r1 < (level == BotSkill.Easy ? 0.0012 : level == BotSkill.Normal ? 0.0003 * (1.0 - skill) : 0.0)) k.BotLapse = 30 + (int)(r2 * 40);

        float noiseAmp = level switch { BotSkill.Easy => 0.22f, BotSkill.Normal => 0.10f * (1f - skill) + 0.02f, BotSkill.Hard => 0.02f, _ => 0f };
        k.BotNoise = k.BotNoise * 0.93f + Gauss(rng) * noiseAmp * 0.25f;

        // steering: feed-forward for the line's curvature, plus a correction for what the aim point says beyond that
        float gripS = RallyTrackModel.SurfaceGrip(k.Surface) * (k.Surface is RallySurface.Ice or RallySurface.Icing ? k.Car.IceGrip : 1f);
        float aGrip = gripS * TyreGrip * k.Car.Grip;
        float yawMax = MathF.Max(MathF.Min(k.Car.Yaw * Math.Clamp(MathF.Abs(vf) / 5f, 0f, 1f), 1.3f * aGrip / MathF.Max(MathF.Abs(vf), 5f)), 0.3f * k.Car.Yaw);
        float kappa = _m.LineCurvature(s + 0.2f * MathF.Max(speed, 6f));
        float ff = Math.Clamp(kappa * MathF.Max(vf, 0f) / yawMax, -1f, 1f);
        float errExpected = _m.LineCurvature(s + ld * 0.5f) * ld * 0.5f;       // what a perfect lap would show at the aim point
        float corr = RallyTrackModel.Wrap(err - errExpected);
        float dev = k.Tp.D - _m.LineOffset(s);
        float steer = ff + corr * (2.2f + 4f / MathF.Max(speed, 6f)) - k.Om * 0.06f + k.BotNoise;
        if (k.BotLapse > 0) steer *= 0.15f;

        // speed
        var prof = ProfileFor(k, gripUse, topFrac);
        float rb = N > 1 ? 0.985f + 0.04f * (k.Place - 1) / (N - 1) : 1f;     // mild catch-up
        float vt = MathF.Max(_m.ProfileAt(prof, s + 0.25f * speed) * rb, JumpFloor(k, s));
        bool acc = vf < vt;
        bool brake = vf > vt * 1.08f && vf > 9f;
        if (k.BotLapse > 0) { acc = true; brake = false; }

        // drifting: long corners only
        if (k.BotDriftCd > 0) k.BotDriftCd--;
        float c0 = _m.LineCurvature(s + 3f), c1 = _m.LineCurvature(s + 14f), c2 = _m.LineCurvature(s + 28f);
        if (!k.Drifting)
        {
            bool ok = canDrift && k.Grounded && speed >= 14f && k.BotDriftCd == 0 && !brake && k.SpinTicks == 0 && k.BotLapse == 0
                && MathF.Abs(c0) > 1f / 90f && MathF.Sign(c0) == MathF.Sign(c1) && MathF.Sign(c1) == MathF.Sign(c2)
                && MathF.Abs(c1) > 1f / 130f && MathF.Abs(c2) > 1f / 150f && MathF.Abs(dev) < 2f;
            if (ok) return Drive(MathF.Sign(c0) * 0.8f, true, true);
        }
        else
        {
            float cEnd = _m.LineCurvature(s + 12f);
            bool stop = MathF.Sign(cEnd) != k.DriftDir || MathF.Abs(cEnd) < 1f / 170f || MathF.Abs(dev) > 3.5f || speed < 10f;
            if (stop)
            {
                k.BotDriftCd = 120;
                return Drive(steer, true, false);     // let go of the brake thumb: the boost
            }
            // in a drift the path turns at dir * kf * wBase (kf 0.3..1.2 from the steering input): pick kf to match the line
            float aD = (0.5f + 0.5f * gripS) * TyreGrip * k.Car.Grip;
            float wBase = MathF.Min(1.35f * aD / MathF.Max(speed, 6f), k.Car.Yaw * 1.1f);
            float kfWant = MathF.Abs(kappa) * speed / MathF.Max(wBase, 0.1f);
            float sIn = Math.Clamp((kfWant - 0.75f) / 0.45f - dev * k.DriftDir * 0.3f, -1f, 1f);
            return Drive(k.DriftDir * sIn + corr * 0.4f, true, true);
        }

        steer = Math.Clamp(steer, -1f, 1f);
        if (brake && !acc) return Drive(steer, false, true);
        return Drive(steer, acc, false);
    }

    private PlayerInput Drive(float steer, bool accel, bool brake) =>
        new(Math.Clamp(steer, -1f, 1f), 0f, (accel ? Buttons.A : Buttons.None) | (brake ? Buttons.B : Buttons.None), 0, 0, 0, TickNo + 1);
}

public partial class JingleRally
{
    /// <summary>Test only: where the bots aim, as a lateral offset (m, + right) by arc length; null = the planned racing line. Used to drive a deliberate corner cut.</summary>
    public Func<float, float>? DebugAimOffset { get; set; }

    private (float X, float Z) AimPoint(float s)
    {
        if (DebugAimOffset is null) return _m.LinePoint(s);
        var p = _m.PositionAt(s, DebugAimOffset(_m.WrapS(s)));
        return (p.X, p.Z);
    }

    private float[]? _jumpS;

    /// <summary>Where the bots must carry speed: the start of each ramp, and of each gap that has no ramp in front of it.</summary>
    private float[] JumpStarts()
    {
        if (_jumpS != null) return _jumpS;
        var list = new List<float>();
        foreach (var r in _m.Data.Ramps) list.Add(_m.SAtU(r.U0));
        foreach (var g in _m.Data.Gaps)
            if (!_m.Data.Ramps.Any(r => MathF.Abs(r.U1 - g.U0) < 0.01f)) list.Add(_m.SAtU(g.U0));
        return _jumpS = list.ToArray();
    }

    /// <summary>Slowest approach speed (m/s) at which a bot of this car clears a jump, whatever its skill.</summary>
    private float JumpFloor(Kart k, float s)
    {
        float L = _m.Length;
        foreach (float js in JumpStarts())
        {
            float rel = js - s;
            rel -= MathF.Round(rel / L) * L;
            if (rel > -6f && rel < 55f) return MathF.Min(k.Car.Top * 0.97f, 23.5f);
        }
        return 0f;
    }
}
