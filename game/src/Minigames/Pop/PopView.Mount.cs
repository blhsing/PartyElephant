using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Game.Pop;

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
        // the orbit round the subject that keeps the centre tree out of the line of sight (radians about +Y), its target, rate and side
        public float Turn, WantTurn, TurnV, HomeT, Stuck, Drop, WantDrop;
        public int Side, Tick;
        public Vector3 Prev; public bool PrevSet;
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

    /// <summary>
    /// A mount spot that works: above the ground and the subject, not hugging a slope, inside the globe, out of every solid, with a clear line of sight.
    /// <paramref name="tree"/>: judge the centre tree by its real silhouette, with a margin, for the sight lines to <paramref name="sp"/> and <paramref name="other"/>
    /// (choosing a side); false: leave the tree out (the lift over low obstacles: no lift clears a 24 m tree, the orbit and the see-through handle it).
    /// </summary>
    private bool MountClear(Vector3 c, Vector3 sp, System.Collections.Generic.IReadOnlyList<Vector3> karts, bool tree = true, IReadOnlyList<Vector3>? others = null)
    {
        if (c.Y < sp.Y + 0.4f) return false;   // never a worm's-eye view from below a ledge
        for (int a = 0; a < 8; a++) { float an = a * Mathf.Tau / 8; if (_scene.HeightAt(c.X + Mathf.Sin(an) * 2.2f, c.Z + Mathf.Cos(an) * 2.2f) > c.Y - 0.8f) return false; }   // not hugging a slope or a cliff
        if (c.Y < _scene.HeightAt(c.X, c.Z) + 1.1f || c.Y < _scene.CameraSafeY(c.X, c.Z) - 0.05f) return false;
        if (new Vector2(c.X, c.Z).Length() > _scene.Radius * 0.985f || c.Y > _scene.CeilingAt(c.X, c.Z) - 1.5f) return false;
        if ((_scene.PushOut(c, sp, 0.8f) - c).LengthSquared() > 0.09f) return false;
        if (_scene.InsideTree(c)) return false;   // never inside the branches (the tree's camera solids are thinner than its skirt)
        if (_scene.Tree is null || PopArenaScene.TreeLegacy) { if (!LineOfSight(c, sp)) return false; }
        else
        {
            if (!_scene.LineClearBesidesTree(c, sp)) return false;
            if (tree && TreePen(c, sp) > -1.0f) return false;
            if (tree && others is not null) foreach (var o in others) if (TreePen(c, o) > -1.0f) return false;
        }
        if (!_scene.ConeClear(c, sp, 1.0f, _scene.Tree is null || PopArenaScene.TreeLegacy)) return false;
            foreach (var kp in karts)
                if ((kp - sp).LengthSquared() > 2.5f && new Vector2(c.X - kp.X, c.Z - kp.Z).Length() < 3.0f && c.Y < kp.Y + 5f) return false;
        return true;
    }

    /// <summary>Returns the mount to use this frame. <paramref name="switched"/> is true when the slot changed (the caller cuts). <paramref name="exhausted"/> when no slot is clear.</summary>
    private Vector3 GuardMount(MountState st, int key, Vector3 pos, Vector3 subject, float size, double dt, bool hidden, System.Collections.Generic.IReadOnlyList<Vector3> karts, out bool switched, out bool exhausted, float maxYaw = 180f, IReadOnlyList<Vector3>? others = null)
    {
        // Broadcast discipline: a blocked view never causes a cut. The side (slot) is chosen once, when the shot starts (that is a cut anyway), on the side of the
        // centre tree where the subject (and the other kart of the action) can be seen; inside the shot the camera orbits smoothly round the subject when the
        // tree comes between them, glides upward over lower things in the way, and whatever stays in front turns semi-transparent.
        switched = false; exhausted = false;
        var sp = MountSubjectPoint(subject, size);
        float d = (float)dt;
        if (key != st.Key)
        {
            st.Key = key; st.Slot = 0; st.Lift = 0; st.Bad = 0; st.Good = 0;
            st.Turn = st.WantTurn = st.TurnV = st.HomeT = st.Stuck = st.Drop = st.WantDrop = 0; st.Side = 0; st.PrevSet = false;
            // maxYaw: a choreographed orbit (the celebration) only takes small nudges; first a slot that also clears the tree, else any clear slot
            bool found = false;
            for (int pass = 0; pass < 2 && !found; pass++)
                for (int s = 0; s < MountSlots.Length; s++)
                    if (MathF.Abs(MountSlots[s].Yaw) <= maxYaw && MountClear(MountAt(pos, subject, s), sp, karts, pass == 0, others)) { st.Slot = s; found = true; break; }
        }
        var cur = MountAt(pos, subject, st.Slot);
        cur = TreeOrbit(st, cur, subject, sp, others, d, maxYaw);
        bool ok = MountClear(cur + Vector3.Up * st.Lift, sp, karts, false);
        if (ok) { st.Bad = 0; st.Good += d; } else { st.Good = 0; st.Bad += d; }
        if (st.Bad > 0.2f)
        {
            // the smallest extra height that gives a clear view
            // (never so high that it looks down on the kart from over 40 degrees: ShotLimit)
            for (float l = st.Lift + 1.2f; l <= (maxYaw < 100f ? 1.5f : 7f); l += 1.2f)
                if (ShotLimit.ElevationDeg(N3(cur + Vector3.Up * l), N3(sp)) <= ShotLimit.MaxElevationDeg - 1f && MountClear(cur + Vector3.Up * l, sp, karts, false)) { st.WantLift = l; break; }
            st.Bad = 0.1f;
        }
        st.Lift = Mathf.MoveToward(st.Lift, st.WantLift, 3.0f * d);   // a glide, never a snap
        return cur + Vector3.Up * st.Lift;
    }

    /// <summary>
    /// Keeps the centre tree out of a follow shot: when the sight line to the subject (or to the other kart of the action), now or 0.8 s ahead, runs through the
    /// tree, the mount orbits round the subject to the nearest angle that clears it (<see cref="PopTreeOrbit"/>; the side it already turned to first, so it never
    /// swings back and forth), at most 45 degrees a second and eased, so the move reads as a camera operator stepping aside rather than a cut. Once the shot's own
    /// angle has been clear for 2.5 s it eases back. <see cref="MountState.Stuck"/> counts the time no angle clears the tree (the director then moves on).
    /// </summary>
    private Vector3 TreeOrbit(MountState st, Vector3 cur, Vector3 subject, Vector3 sp, IReadOnlyList<Vector3>? others, float d, float maxYaw)
    {
        if (_scene.Tree is not { } tree || PopArenaScene.TreeLegacy || maxYaw < 100f) { st.Stuck = 0; return cur; }
        var vel = st.PrevSet && d > 1e-4f ? (subject - st.Prev) / d : Vector3.Zero;
        if (vel.Length() > 30f) vel = Vector3.Zero;   // a respawn or a re-target, not motion
        st.Prev = subject; st.PrevSet = true;
        if (st.Tick++ % 3 == 0)
        {
            static System.Numerics.Vector3 N(Vector3 v) => new(v.X, v.Y, v.Z);
            var ahead = new Vector3(vel.X, 0, vel.Z) * 0.8f;
            var pts = new List<System.Numerics.Vector3> { N(sp), N(sp + ahead) };
            if (others is not null) foreach (var o in others) { pts.Add(N(o)); pts.Add(N(o + ahead)); }
            float R = _scene.Radius;
            bool Spot(System.Numerics.Vector3 c) => c.Y > _scene.HeightAt(c.X, c.Z) + 1.1f && !_scene.InsideTree(new Vector3(c.X, c.Y, c.Z)) && c.Y >= _scene.CameraSafeY(c.X, c.Z) - 0.05f && MathF.Sqrt(c.X * c.X + c.Z * c.Z) < R * 0.97f;
            var off = N(cur - subject);
            var pivot = N(subject);
            // under the skirt: the camera may come down below the lowest branches (never below the subject's chest), where it sees the karts that drive there
            float low = MathF.Max(tree.CanopyBottom() - 0.5f, sp.Y + 0.6f);
            float drop = MathF.Max(0f, cur.Y - low);
            var offLow = off with { Y = off.Y - drop };
            float? sol = null; bool lowNow = false;
            if (st.WantDrop > 0f && drop > 0.3f) { sol = PopTreeOrbit.Solve(tree, pivot, offLow, pts, st.WantTurn, st.Side, 0.6f, Spot); lowNow = sol is not null; }
            sol ??= PopTreeOrbit.Solve(tree, pivot, off, pts, st.WantTurn, st.Side, 1.0f, Spot);
            if (sol is null && drop > 0.3f) { sol = PopTreeOrbit.Solve(tree, pivot, offLow, pts, st.WantTurn, st.Side, 0.6f, Spot); lowNow = sol is not null; }
            if (sol is { } t)
            {
                st.Stuck = 0;
                if (MathF.Abs(t - st.WantTurn) > 1e-4f) { st.Side = MathF.Sign(t - st.WantTurn); st.WantTurn = t; st.HomeT = 0; }
                st.WantDrop = lowNow ? drop : 0f;
                // back to the shot's own angle and height once that has been clear for a while
                if (st.WantTurn != 0f || st.WantDrop > 0f)
                {
                    st.HomeT = PopTreeOrbit.Solve(tree, pivot, off, pts, 0f, 0, 1.6f, Spot) == 0f ? st.HomeT + 3 * d : 0;
                    if (st.HomeT > 2.5f) { st.WantTurn = 0; st.Side = 0; st.HomeT = 0; st.WantDrop = 0; }
                }
            }
            else
            {
                // no angle clears it: stay where we are (the see-through window shows the kart) and let the director know
                if (TreePen(cur, sp) > 0f) st.Stuck += 3 * d; else st.Stuck = 0;
            }
        }
        st.Drop = Mathf.MoveToward(st.Drop, st.WantDrop, 2.5f * d);   // a glide down under the branches and back up
        cur.Y -= st.Drop;
        st.Turn = DampScalar(st.Turn, st.WantTurn, ref st.TurnV, 0.55f, Mathf.DegToRad(45f), d);
        if (MathF.Abs(st.Turn) < 1e-4f) return cur;
        return subject + (cur - subject).Rotated(Vector3.Up, st.Turn);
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
    private float _pitchPrev = float.NaN, _camYPrev = float.NaN, _repPitch = float.NaN, _repCamY = float.NaN;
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
