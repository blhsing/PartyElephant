using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Mount guard for shots that follow a kart. The mount is rigid (fixed distance, no spring), so when something stands between it and the subject the
/// answer is a different mount, not a lagging camera: the guard keeps a slot (an angle about the subject and a lift, the distance never changes) and
/// moves to the first clear one with a hard cut when the current one has been blocked for a moment. It never moves back and forth: after a switch the new
/// slot is held for a second at least.
/// </summary>
public partial class PopView
{
    private sealed class MountState
    {
        public int Slot, Key = int.MinValue, FailCycles;
        public float Hold, Bad, Grace, HiddenT, Lift, WantLift, Good;
    }

    private readonly MountState _liveMount = new(), _repMount = new();

    // angle about the subject (deg, + = clockwise seen from above) and the lift in metres at the same distance
    private static readonly (float Yaw, float Lift)[] MountSlots =
    {
        (0, 0), (32, 0), (-32, 0), (0, 1.8f), (62, 0.8f), (-62, 0.8f), (32, 2.2f), (-32, 2.2f), (100, 1.2f), (-100, 1.2f), (150, 1.5f), (-150, 1.5f), (180, 1.8f),
    };

    private static Vector3 MountAt(Vector3 pos, Vector3 subject, int slot)
    {
        var off = pos - subject;
        var (yaw, lift) = MountSlots[slot];
        off = off.Rotated(Vector3.Up, Mathf.DegToRad(yaw));
        off.Y += lift;
        return subject + off;
    }

    /// <summary>The subject's chest point the line of sight is tested to (a falling kart is filmed from above the floor).</summary>
    private Vector3 MountSubjectPoint(Vector3 subject, float size)
    {
        var sp = subject + Vector3.Up * Mathf.Min(size * 0.6f, 1.6f);
        sp.Y = Mathf.Max(sp.Y, Mathf.Max(_scene.HeightAt(subject.X, subject.Z) + 0.6f, _scene.CameraSafeY(subject.X, subject.Z) - 0.6f));
        return sp;
    }

    private bool MountClear(Vector3 c, Vector3 sp, System.Collections.Generic.IReadOnlyList<Vector3> karts)
    {
        if (c.Y < sp.Y + 0.4f) return false;   // never a worm's-eye view from below a ledge
        for (int a = 0; a < 8; a++) { float an = a * Mathf.Tau / 8; if (_scene.HeightAt(c.X + Mathf.Sin(an) * 2.2f, c.Z + Mathf.Cos(an) * 2.2f) > c.Y - 0.8f) return false; }   // not hugging a slope or a cliff
        if (c.Y < _scene.HeightAt(c.X, c.Z) + 1.1f || c.Y < _scene.CameraSafeY(c.X, c.Z) - 0.05f) return false;
        if (new Vector2(c.X, c.Z).Length() > _scene.Radius * 0.985f || c.Y > _scene.CeilingAt(c.X, c.Z) - 1.5f) return false;
        if ((_scene.PushOut(c, sp, 0.8f) - c).LengthSquared() > 0.09f) return false;
        if (!LineOfSight(c, sp) || !_scene.ConeClear(c, sp, 1.0f)) return false;
            foreach (var kp in karts)
                if ((kp - sp).LengthSquared() > 2.5f && new Vector2(c.X - kp.X, c.Z - kp.Z).Length() < 3.0f && c.Y < kp.Y + 5f) return false;
        return true;
    }

    /// <summary>Returns the mount to use this frame. <paramref name="switched"/> is true when the slot changed (the caller cuts). <paramref name="exhausted"/> when no slot is clear.</summary>
    private Vector3 GuardMount(MountState st, int key, Vector3 pos, Vector3 subject, float size, double dt, bool hidden, System.Collections.Generic.IReadOnlyList<Vector3> karts, out bool switched, out bool exhausted, float maxYaw = 180f)
    {
        // Broadcast discipline: a blocked view never causes a cut. The side (slot) is chosen once, when the shot starts (that is a cut anyway); inside the shot the
        // camera only glides upward over what is in the way (and back down once the way is clear for a while), and whatever stays in front fades semi-transparent.
        switched = false; exhausted = false;
        var sp = MountSubjectPoint(subject, size);
        float d = (float)dt;
        if (key != st.Key)
        {
            st.Key = key; st.Slot = 0; st.Lift = 0; st.Bad = 0; st.Good = 0;
            for (int s = 0; s < MountSlots.Length; s++) if (MathF.Abs(MountSlots[s].Yaw) <= maxYaw && MountClear(MountAt(pos, subject, s), sp, karts)) { st.Slot = s; break; }   // maxYaw: a choreographed orbit (the celebration) only takes small nudges
        }
        var cur = MountAt(pos, subject, st.Slot);
        bool ok = MountClear(cur + Vector3.Up * st.Lift, sp, karts);
        if (ok) { st.Bad = 0; st.Good += d; } else { st.Good = 0; st.Bad += d; }
        if (st.Bad > 0.2f)
        {
            // the smallest extra height that gives a clear view
            for (float l = st.Lift + 1.2f; l <= (maxYaw < 100f ? 1.5f : 7f); l += 1.2f) if (MountClear(cur + Vector3.Up * l, sp, karts)) { st.WantLift = l; break; }
            st.Bad = 0.1f;
        }
        else if (st.Lift > 0.01f && st.Good > 1.8f && MountClear(cur + Vector3.Up * Math.Max(0, st.Lift - 1.2f), sp, karts)) { st.WantLift = Math.Max(0, st.Lift - 1.2f); st.Good = 0; }
        st.Lift = Mathf.MoveToward(st.Lift, st.WantLift, 3.0f * d);   // a glide, never a snap
        return cur + Vector3.Up * st.Lift;
    }
}

public partial class PopView
{
    private static float WrapPi(float a) => Mathf.Wrap(a, -Mathf.Pi, Mathf.Pi);

    private static float DampScalar(float cur, float target, ref float vel, float smoothTime, float maxSpeed, float dt)
    {
        float om = 2f / MathF.Max(0.0001f, smoothTime), x = om * dt;
        float e = 1f / (1f + x + 0.48f * x * x + 0.235f * x * x * x);
        float change = cur - target, maxChange = maxSpeed * smoothTime;
        change = Mathf.Clamp(change, -maxChange, maxChange);
        float t = cur - change, temp = (vel + om * change) * dt;
        vel = (vel - om * temp) * e;
        float res = t + (change + temp) * e;
        if ((target - cur > 0f) == (res > target)) { res = target; vel = (res - target) / MathF.Max(dt, 1e-4f); }
        return res;
    }

    /// <summary>
    /// Heading for follow cameras: the filtered direction of travel above ~3 m/s; held while the kart spins (yaw rate above 90 deg/s, or the body more than 60 deg off its
    /// travel direction), is hit, in the air, falling or slow. Its own rate is capped at 60 deg/s and it eases back onto the travel direction over about a second.
    /// </summary>
    private static void UpdateCamHeading(K k, float dt, bool teleport)
    {
        var v = k.AbV;
        float sp = v.Length();
        float travel = MathF.Atan2(v.X, -v.Y);
        if (!k.CamYawInit || teleport) { k.CamYaw = k.Yaw; k.CamYawV = 0; k.CamYawInit = true; return; }
        bool spin = MathF.Abs(k.YawRate) > 1.57f || (sp > 3f && MathF.Abs(WrapPi(k.Yaw - travel)) > 1.05f) || k.State is not (0 or 1);
        if (spin || sp < 3f)
        {
            // hold: the camera keeps its heading, any turning rate dies out smoothly
            k.CamYawV *= MathF.Exp(-dt * 9f);
            k.CamYaw += k.CamYawV * dt;
            return;
        }
        float delta = WrapPi(travel - k.CamYaw);   // CamYaw itself is unwrapped, so recorded headings interpolate linearly
        float step = DampScalar(0f, delta, ref k.CamYawV, 0.55f, Mathf.DegToRad(60f), dt);
        k.CamYaw += step;
    }
}

// ---- cut thrash instrumentation: every cut and re-target with its reason, cuts per rolling second and per minute
public partial class PopView
{
    private readonly List<string> _cutWhy = new();
    private readonly List<double> _cutTimes = new();
    private readonly Dictionary<string, int> _cutByReason = new();
    private readonly Dictionary<int, int> _cutPerMinute = new();
    private int _cutBurstSeconds, _cutMaxPerSecond, _cutTotal, _cutBurstLogs;
    private double _lastCutAt = -1, _lastBurstAt = -100;
    private readonly List<double> _shotLens = new();
    private readonly List<double> _urgentLat = new();

    /// <summary>Record that this frame cuts or re-targets, and why. Several reasons in one frame count as one cut.</summary>
    private void NoteCut(string why) { if (_cutWhy.Count < 8 && !_cutWhy.Contains(why)) _cutWhy.Add(why); }

    private void FlushCuts(string kind)
    {
        if (_cutWhy.Count == 0) return;
        double t = Age;
        string why = string.Join(" + ", _cutWhy); _cutWhy.Clear();
        _cutTotal++;
        string key = why.Split(' ')[0]; _cutByReason[key] = _cutByReason.GetValueOrDefault(key) + 1;
        int mi = (int)(t / 60); _cutPerMinute[mi] = _cutPerMinute.GetValueOrDefault(mi) + 1;
        if (_lastCutAt >= 0) _shotLens.Add(t - _lastCutAt);
        _lastCutAt = t;
        _cutTimes.Add(t);
        int n = 0; for (int i = _cutTimes.Count - 1; i >= 0 && t - _cutTimes[i] <= 1.0; i--) n++;
        _cutMaxPerSecond = Math.Max(_cutMaxPerSecond, n);
        if (n > 1 && t - _lastBurstAt > 1.0) _cutBurstSeconds++;
        if (n > 1) _lastBurstAt = t;
        if (_cutLog && (n > 1 || _cutBurstLogs < 5)) { if (n > 1) _cutBurstLogs++; Log.Info("pop", $"cut t={t:0.00} kind={kind} cutsInLastSecond={n} reason: {why}"); }
    }

    private static readonly bool _cutLogAll = System.Environment.GetEnvironmentVariable("POP_CUTLOG") == "1";
    private bool _cutLog => true;

    private string CutReport()
    {
        var l = new List<double>(_shotLens); l.Sort();
        double med = l.Count > 0 ? l[l.Count / 2] : 0, p10 = l.Count > 0 ? l[l.Count / 10] : 0;
        string per = string.Join(", ", _cutByReason.OrderByDescending(x => x.Value).Select(x => $"{x.Key} {x.Value}"));
        string min = string.Join(" ", _cutPerMinute.OrderBy(x => x.Key).Select(x => $"m{x.Key}:{x.Value}"));
        return $"cuts total={_cutTotal} maxPerRollingSecond={_cutMaxPerSecond} secondsWithMoreThanOne={_cutBurstSeconds} shotLength median={med:0.00}s p10={p10:0.00}s | per minute {min} | by reason: {per}";
    }
}

// ---- vertical stability of follow shots, and measurement of the followed kart's own height noise
public partial class PopView
{
    private float _pitchPrev = float.NaN, _camYPrev = float.NaN;
    private const float MaxPitchRate = 25f, MaxCamRise = 10f;

    /// <summary>A follow shot's camera does not bob: its height changes at most 10 m/s and its pitch at most 25 deg/s, except across a cut.</summary>
    private void StabiliseVertical(ref Vector3 pos, ref Vector3 look, bool cut, double dt)
    {
        float d = (float)Math.Max(dt, 1e-3);
        if (!cut && !float.IsNaN(_camYPrev)) pos.Y = Mathf.Clamp(pos.Y, _camYPrev - MaxCamRise * d, _camYPrev + MaxCamRise * d);
        var v = look - pos; float dist = v.Length(); float hl = new Vector2(v.X, v.Z).Length();
        if (dist < 1e-3 || hl < 1e-3) { _pitchPrev = float.NaN; _camYPrev = pos.Y; return; }
        float p = MathF.Asin(Mathf.Clamp(v.Y / dist, -1f, 1f));
        if (!cut && !float.IsNaN(_pitchPrev)) { float m = Mathf.DegToRad(MaxPitchRate) * d; p = Mathf.Clamp(p, _pitchPrev - m, _pitchPrev + m); }
        _pitchPrev = p; _camYPrev = pos.Y;
        look = pos + new Vector3(v.X / hl * MathF.Cos(p), MathF.Sin(p), v.Z / hl * MathF.Cos(p)) * dist;
    }

    // measurement: sign flips of the vertical velocity per second and the amplitude above 3 Hz, for the kart the director follows (raw interpolated height and the filtered camera point)
    private sealed class YTrack { public float Y, Dy, Lp, FY, Dyf, Lpf; public int Flips, FlipsF; public float Hf, HfF; public double T; public bool Init; public readonly List<float> FlipRate = new(), HfAmp = new(), FlipRateF = new(), HfAmpF = new(); }
    private readonly YTrack _yt = new(); private int _ytKart = -1;

    private void TrackSubjectY(K k, double dt)
    {
        if (k.Id != _dir.Target || ReplayShown || !k.Has || k.State >= 4) { return; }
        if (_ytKart != k.Id) { _ytKart = k.Id; _yt.Init = false; }
        float d = (float)Math.Max(dt, 1e-3);
        float y = k.Pos.Y, yf = k.CamPos.Y;
        if (!_yt.Init) { _yt.Y = y; _yt.FY = yf; _yt.Lp = y; _yt.Lpf = yf; _yt.Dy = _yt.Dyf = 0; _yt.Init = true; _yt.T = 0; _yt.Flips = _yt.FlipsF = 0; _yt.Hf = _yt.HfF = 0; return; }
        float dy = y - _yt.Y, dyf = yf - _yt.FY;
        if (MathF.Abs(dy) > 0.002f) { if (MathF.Sign(dy) != MathF.Sign(_yt.Dy) && _yt.Dy != 0) _yt.Flips++; _yt.Dy = dy; }
        if (MathF.Abs(dyf) > 0.002f) { if (MathF.Sign(dyf) != MathF.Sign(_yt.Dyf) && _yt.Dyf != 0) _yt.FlipsF++; _yt.Dyf = dyf; }
        float a = 1f - MathF.Exp(-d * 2f * MathF.PI * 3f);
        _yt.Lp += (y - _yt.Lp) * a; _yt.Lpf += (yf - _yt.Lpf) * a;
        _yt.Hf = Math.Max(_yt.Hf, MathF.Abs(y - _yt.Lp)); _yt.HfF = Math.Max(_yt.HfF, MathF.Abs(yf - _yt.Lpf));
        _yt.Y = y; _yt.FY = yf; _yt.T += d;
        if (_yt.T >= 1.0) { _yt.FlipRate.Add(_yt.Flips); _yt.HfAmp.Add(_yt.Hf * 100f); _yt.FlipRateF.Add(_yt.FlipsF); _yt.HfAmpF.Add(_yt.HfF * 100f); _yt.T = 0; _yt.Flips = _yt.FlipsF = 0; _yt.Hf = _yt.HfF = 0; }
    }

    private string YReport()
    {
        static string S(List<float> l, string unit) { if (l.Count == 0) return "n/a"; var s = new List<float>(l); s.Sort(); return $"p50 {s[s.Count / 2]:0.0}/p95 {s[Math.Min(s.Count - 1, (int)(s.Count * 0.95))]:0.0}/max {s[^1]:0.0}{unit}"; }
        return $"followed kart height ({_yt.FlipRate.Count} one-second windows): raw vertical-velocity sign flips per second {S(_yt.FlipRate, "")}, amplitude above 3 Hz {S(_yt.HfAmp, " cm")} | filtered camera point flips {S(_yt.FlipRateF, "")}, amplitude above 3 Hz {S(_yt.HfAmpF, " cm")}";
    }
}
