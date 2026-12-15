using System;
using System.Collections.Generic;
using System.Numerics;
using PartyElephant.Game.Highlights;

namespace PartyElephant.Game.Minigames;

/// <summary>A kart as an upright box for the sight tests: <see cref="Pos"/> is the middle of its underside, <see cref="Yaw"/> its heading
/// (forward = (sin, 0, -cos), as in both kart games).</summary>
public readonly record struct SightKart(int Id, Vector3 Pos, float Yaw, float HalfWidth = 0.95f, float HalfLength = 1.6f, float Height = 1.6f)
{
    public Vector3 Fwd => new(MathF.Sin(Yaw), 0, -MathF.Cos(Yaw));
    public Vector3 Right => new(MathF.Cos(Yaw), 0, MathF.Sin(Yaw));
    public Vector3 Centre => Pos + new Vector3(0, Height * 0.5f, 0);
    public float Radius => MathF.Sqrt(HalfWidth * HalfWidth + HalfLength * HalfLength + Height * Height * 0.25f);
}

/// <summary>
/// How much of a kart a camera sees, Godot-free (Jingle Rally and Jingle Pop, docs/BROADCAST_HIGHLIGHTS.md): ten points on the subject's box (the
/// middle, the top, eight points near its corners) are tested against the boxes of the other karts, and the middle and top against the solid
/// scenery through the caller's line test. Karts are never faded, so a kart in front of the subject is a reason to move the camera.
/// </summary>
public static class KartSight
{
    // (right, up, forward) as fractions of the half width, the height and the half length
    private static readonly Vector3[] Samples =
    [
        new(0, 0.55f, 0), new(0, 0.92f, 0),
        new(0.7f, 0.3f, 0.75f), new(-0.7f, 0.3f, 0.75f), new(0.7f, 0.3f, -0.75f), new(-0.7f, 0.3f, -0.75f),
        new(0.7f, 0.75f, 0.75f), new(-0.7f, 0.75f, 0.75f), new(0.7f, 0.75f, -0.75f), new(-0.7f, 0.75f, -0.75f),
    ];

    public static int SampleCount => Samples.Length;

    public static Vector3 Sample(in SightKart k, int i)
    {
        var s = Samples[i];
        return k.Pos + k.Right * (s.X * k.HalfWidth) + new Vector3(0, s.Y * k.Height, 0) + k.Fwd * (s.Z * k.HalfLength);
    }

    /// <summary>True when the segment from <paramref name="a"/> to <paramref name="b"/> passes through the kart's box (shrunk by <paramref name="shrink"/>,
    /// the last 3 % of the segment left out so a point on a touching kart is not blocked by it).</summary>
    public static bool SegmentHitsBox(Vector3 a, Vector3 b, in SightKart k, float shrink = 0.9f)
    {
        var r = k.Right; var f = k.Fwd;
        var da = a - k.Pos; var db = b - k.Pos;
        Span<float> p0 = [Vector3.Dot(da, r), da.Y, Vector3.Dot(da, f)];
        Span<float> p1 = [Vector3.Dot(db, r), db.Y, Vector3.Dot(db, f)];
        Span<float> lo = [-k.HalfWidth * shrink, 0.05f, -k.HalfLength * shrink];
        Span<float> hi = [k.HalfWidth * shrink, k.Height * shrink, k.HalfLength * shrink];
        float t0 = 0f, t1 = 0.97f;
        for (int i = 0; i < 3; i++)
        {
            float d = p1[i] - p0[i];
            if (MathF.Abs(d) < 1e-6f)
            {
                if (p0[i] < lo[i] || p0[i] > hi[i]) return false;
                continue;
            }
            float u0 = (lo[i] - p0[i]) / d, u1 = (hi[i] - p0[i]) / d;
            if (u0 > u1) (u0, u1) = (u1, u0);
            t0 = MathF.Max(t0, u0); t1 = MathF.Min(t1, u1);
            if (t0 > t1) return false;
        }
        return true;
    }

    /// <summary>Share (0..1) of the subject's sample points that another kart hides from <paramref name="cam"/>.</summary>
    public static float HiddenByKarts(Vector3 cam, in SightKart subject, IReadOnlyList<SightKart> karts)
    {
        var sc = subject.Centre;
        var seg = sc - cam;
        float segLen2 = seg.LengthSquared();
        float sr = subject.Radius;
        int hidden = 0, n = Samples.Length;
        // the karts near the line of sight only (a cheap capsule test on the centres)
        Span<int> near = stackalloc int[Math.Min(karts.Count, 64)];
        int nn = 0;
        for (int i = 0; i < karts.Count && nn < near.Length; i++)
        {
            var k = karts[i];
            if (k.Id == subject.Id) continue;
            var kc = k.Centre;
            float u = segLen2 > 1e-6f ? Math.Clamp(Vector3.Dot(kc - cam, seg) / segLen2, 0f, 1f) : 0f;
            float d = (cam + seg * u - kc).Length();
            if (d < k.Radius + sr) near[nn++] = i;
        }
        if (nn == 0) return 0f;
        for (int s = 0; s < n; s++)
        {
            var p = Sample(subject, s);
            for (int j = 0; j < nn; j++)
                if (SegmentHitsBox(cam, p, karts[near[j]])) { hidden++; break; }
        }
        return hidden / (float)n;
    }

    /// <summary>Share (0..1) of the subject hidden from <paramref name="cam"/> by other karts or, when <paramref name="clear"/> is given (a line test that is
    /// true when nothing solid is between two points), by the scenery (two rays: the middle and the top of the kart).</summary>
    public static float Hidden(Vector3 cam, in SightKart subject, IReadOnlyList<SightKart> karts, Func<Vector3, Vector3, bool>? clear = null)
    {
        float h = HiddenByKarts(cam, subject, karts);
        if (clear is null || h >= 1f) return h;
        int blocked = 0;
        if (!clear(cam, Sample(subject, 0))) blocked++;
        if (!clear(cam, Sample(subject, 1))) blocked++;
        float sh = blocked * 0.5f;
        return 1f - (1f - h) * (1f - sh);
    }
}

/// <summary>
/// Keeps the subject of a shot in view by choosing the camera's angle (docs/BROADCAST_HIGHLIGHTS.md, "Subject in view"). Each frame the rig's own pose is
/// scored with <see cref="KartSight.Hidden"/>; when the subject (and, at half weight, the event's second kart) stays more than <see cref="Blocked"/> hidden for
/// <see cref="Grace"/> seconds, a set of candidate angles round the subject is scored (both sides, front and rear three-quarter, a raised crane, longer lenses from
/// further back; none steeper than <see cref="MaxElevationDeg"/>) and the
/// camera orbits to the clearest one: angles and distance about the subject glide with a critically damped spring (at most <see cref="MaxTurnDeg"/> deg/s),
/// the aim slides over to the subject, so there is no cut (the first frame of a shot is a cut anyway: a blocked rig pose is replaced at once). A chosen angle is held at least <see cref="MinHold"/> s; once the rig's own angle has been
/// clear for <see cref="ReturnAfter"/> s the camera orbits back onto it and hands over exactly. Karts are never faded or hidden.
/// </summary>
public sealed class SightPicker
{
    public bool Enabled = true;
    public float Grace = 0.3f, Blocked = 0.4f, MinHold = 1.2f, ReturnAfter = 1.0f, MaxTurnDeg = 140f, SmoothTime = 0.3f;
    /// <summary>The distance range of the alternative angles (the rig's distance, clamped).</summary>
    public float MinDist = 7f, MaxDist = 13f;
    /// <summary>The height of the aim point over the subject's underside.</summary>
    public float AimHeight = 0.8f;

    /// <summary>Last frame: how hidden the rig's own angle and the picture on air were (0..1), the candidate on air (null = the rig's own).</summary>
    public float BaseHidden { get; private set; }
    public float OutHidden { get; private set; }
    public string? Chosen { get; private set; }
    public int Switches { get; private set; }
    /// <summary>0 = the rig's own pose, 1 = all the way on the alternative angle (the caller blends its field of view with this).</summary>
    public float Weight => _lw;
    public bool Active => _mode != 0;

    /// <summary>The steepest angle the picker's lens may look down on the subject (<see cref="ShotLimit.MaxElevationDeg"/>): a candidate the lens floor lifts
    /// over it is brought back down onto it, or further back.</summary>
    public float MaxElevationDeg = ShotLimit.MaxElevationDeg;

    /// <summary>Angle from behind the kart (deg, + = to its right), elevation (deg), distance factor; NaN angle = the rig's own angle. No candidate looks down
    /// on the kart more than about 36 degrees (no top-down view of one kart): over a packed field the camera goes round, or back with a longer lens.</summary>
    private static readonly (string Name, float Theta, float Phi, float Dist)[] Candidates =
    [
        ("side-r", 90, 24, 1f), ("side-l", -90, 24, 1f),
        ("high-rear", 0, 36, 1.2f),
        ("front34-r", 145, 26, 1f), ("front34-l", -145, 26, 1f),
        ("rear34-r", 40, 28, 1f), ("rear34-l", -40, 28, 1f),
        ("crane-r", 65, 36, 1.3f), ("crane-l", -65, 36, 1.3f),
        ("far-rear", 0, 22, 1.8f), ("far-side-r", 90, 18, 1.7f), ("far-side-l", -90, 18, 1.7f), ("far-crane", 0, 34, 2.2f),
    ];

    /// <summary>The candidate angles (for the tests).</summary>
    public static IReadOnlyList<(string Name, float Theta, float Phi, float Dist)> CandidateAngles => Candidates;

    private Vector3 Capped(Vector3 p, Vector3 pivot, Func<Vector3, Vector3>? place) =>
        ShotLimit.ElevationDeg(p, pivot) <= MaxElevationDeg ? p : ShotLimit.CapElevation(p, pivot, MaxElevationDeg, place);

    private int _key = int.MinValue, _mode, _cand = -1;          // mode 0 the rig's pose, 1 on (or gliding to) a candidate, 2 gliding back to the rig's pose
    private float _bad, _good, _hold, _lw;
    private float _th, _ph, _r, _thV, _phV, _rV, _thT, _phT, _rT;
    private readonly HeadingFollower _head = new();
    private float _hd = float.NaN;
    private bool _fresh = true;

    public void Reset()
    {
        _mode = 0; _cand = -1; _bad = _good = _hold = _lw = 0; _thV = _phV = _rV = 0;
        _head.Reset(); _hd = float.NaN; Chosen = null; _fresh = true;
    }

    private static float Wrap(float a)
    {
        a = MathF.IEEERemainder(a, 2 * MathF.PI);
        return a;
    }

    private static float Deg(float d) => d * MathF.PI / 180f;

    private Vector3 Dir(float th, float ph)
    {
        float yaw = _hd + MathF.PI + th;
        return new Vector3(MathF.Sin(yaw) * MathF.Cos(ph), MathF.Sin(ph), -MathF.Cos(yaw) * MathF.Cos(ph));
    }

    private void ToSph(Vector3 off, out float th, out float ph, out float r)
    {
        r = Math.Max(off.Length(), 0.01f);
        ph = MathF.Asin(Math.Clamp(off.Y / r, -1f, 1f));
        float yaw = MathF.Atan2(off.X, -off.Z);
        th = Wrap(yaw - _hd - MathF.PI);
    }

    private static float Spring(float cur, float target, ref float vel, float smooth, float maxSpeed, float dt)
    {
        float om = 2f / MathF.Max(0.0001f, smooth), x = om * dt;
        float e = 1f / (1f + x + 0.48f * x * x + 0.235f * x * x * x);
        float change = Math.Clamp(cur - target, -maxSpeed * smooth, maxSpeed * smooth);
        float temp = (vel + om * change) * dt;
        vel = (vel - om * temp) * e;
        float res = target + (change + temp) * e;
        if ((target - cur > 0f) == (res > target)) { res = target; vel = 0; }
        return res;
    }

    private IReadOnlyList<SightKart>? _ahead;

    private static float ScoreNow(Vector3 cam, in SightKart subject, SightKart? other, IReadOnlyList<SightKart> karts, Func<Vector3, Vector3, bool>? clear, bool candidate = false)
    {
        float s = KartSight.Hidden(cam, subject, karts, clear);
        if (other is { } o) s += 0.5f * KartSight.Hidden(cam, o, karts, clear);
        if (!candidate) return s;
        // a new angle never puts the lens inside or right over another kart
        foreach (var k in karts)
        {
            var d = new Vector2(cam.X - k.Pos.X, cam.Z - k.Pos.Z);
            if (d.Length() < 2.6f && cam.Y < k.Pos.Y + k.Height + 1.4f) { s += 1f; break; }
        }
        return s;
    }

    /// <summary>The score now and, when the caller gave the karts a moment ahead (<see cref="Step"/>'s <c>ahead</c>), the worse of now and then (the lens
    /// carried along with the subject; karts only), so the camera starts to move before a kart drives into the line of sight.</summary>
    private float Score(Vector3 cam, in SightKart subject, SightKart? other, IReadOnlyList<SightKart> karts, Func<Vector3, Vector3, bool>? clear, bool candidate = false)
    {
        float s = ScoreNow(cam, subject, other, karts, clear, candidate);
        if (_ahead is not { } ah) return s;
        SightKart? sa = null, oa = null;
        foreach (var k in ah) { if (k.Id == subject.Id) sa = k; else if (other is { } o && k.Id == o.Id) oa = k; }
        if (sa is not { } s2) return s;
        float a = ScoreNow(cam + (s2.Pos - subject.Pos), s2, oa, ah, null);
        return MathF.Max(s, a);
    }

    /// <summary>
    /// The pose for this frame. <paramref name="key"/> names the shot (a new key is a cut: the picker starts again on the rig's pose). <paramref name="place"/>
    /// fixes a candidate spot the way the caller fixes its own lens (over the ground, out of props); <paramref name="clear"/> is the solid-scenery line test.
    /// <paramref name="ahead"/> (optional): the karts a moment later (a replay samples its clip, the live picture extrapolates), for an early start.
    /// </summary>
    public (Vector3 Pos, Vector3 Look) Step(int key, Vector3 basePos, Vector3 baseLook, in SightKart subject, SightKart? other, IReadOnlyList<SightKart> karts,
        Func<Vector3, Vector3>? place, Func<Vector3, Vector3, bool>? clear, double dt, IReadOnlyList<SightKart>? ahead = null)
    {
        if (key != _key) { Reset(); _key = key; }
        _ahead = null;
        if (!Enabled) { BaseHidden = OutHidden = ScoreNow(basePos, subject, other, karts, null); return (basePos, baseLook); }
        _ahead = ahead;
        float d = (float)Math.Max(dt, 0);
        _hd = _head.Follow(subject.Id, subject.Pos, subject.Yaw, 3f, false, dt);
        var pivot = subject.Pos + new Vector3(0, AimHeight, 0);
        float hb = Score(basePos, subject, other, karts, clear);
        BaseHidden = ScoreNow(basePos, subject, other, karts, null);
        ToSph(basePos - pivot, out float thB, out float phB, out float rB);
        _hold += d;

        if (_mode == 0)
        {
            _bad = hb >= Blocked ? _bad + d : 0;
            // the first frame of a shot is a cut anyway: a blocked rig pose is replaced at once (no glide, no grace)
            bool fresh = _fresh; _fresh = false;
            if (_bad > Grace || (fresh && hb >= Blocked))
            {
                _bad = 0;
                if (Pick(thB, rB, thB, pivot, subject, other, karts, place, clear, out int c, out float sc) && sc < hb - 0.2f)
                {
                    _th = thB; _ph = phB; _r = rB; _thV = _phV = _rV = 0;
                    SetTarget(c, thB, rB);
                    if (fresh) { _th = _thT; _ph = _phT; _r = _rT; _lw = 1; }
                    _mode = 1; _hold = 0; _good = 0; Switches++;
                }
            }
            if (_mode == 0) { OutHidden = BaseHidden; Chosen = null; return (basePos, baseLook); }
        }

        if (_mode == 2) { _thT = thB; _phT = phB; _rT = rB; }
        else if (_cand >= 0 && float.IsNaN(Candidates[_cand].Theta)) _thT = thB;      // "high" keeps the rig's own bearing
        // glide the angles (the shortest way round) and the distance
        float dth = Wrap(_thT - _th);
        float maxRate = Deg(MaxTurnDeg);
        _th = Wrap(_thT - Spring(dth, 0f, ref _thV, SmoothTime, maxRate, d));
        _ph = Spring(_ph, _phT, ref _phV, SmoothTime, maxRate, d);
        _r = Spring(_r, _rT, ref _rV, SmoothTime, 14f, d);
        var pos = pivot + Dir(_th, _ph) * _r;
        if (place is not null) pos = place(pos);
        pos = Capped(pos, pivot, place);       // a floor's lift never turns an angle into a view down on the roof
        float ho = Score(pos, subject, other, karts, clear);
        OutHidden = ScoreNow(pos, subject, other, karts, null);

        if (_mode == 1)
        {
            _good = hb < Blocked * 0.5f ? _good + d : 0;
            if (_good > ReturnAfter && _hold > MinHold) { _mode = 2; _hold = 0; }
            else
            {
                _bad = ho >= Blocked ? _bad + d : 0;
                if (_bad > Grace && (_hold > MinHold || ho >= 0.6f))       // a badly blocked angle does not wait out the hold
                {
                    _bad = 0;
                    if (Pick(thB, rB, _th, pivot, subject, other, karts, place, clear, out int c, out float sc) && c != _cand && sc < ho - 0.2f)
                    { SetTarget(c, thB, rB); _hold = 0; Switches++; }
                }
            }
        }
        else if (_mode == 2)
        {
            if (hb >= Blocked && _cand >= 0) { _mode = 1; SetTarget(_cand, thB, rB); _hold = 0; }
            else if (MathF.Abs(Wrap(thB - _th)) < Deg(1.5f) && MathF.Abs(phB - _ph) < Deg(1.2f) && MathF.Abs(rB - _r) < 0.2f && _lw < 0.06f)       // the hand-over is a step of a few cm
            { _mode = 0; _cand = -1; Chosen = null; _lw = 0; OutHidden = BaseHidden; return (basePos, baseLook); }
        }
        _lw += ((_mode == 1 ? 1f : 0f) - _lw) * (1f - MathF.Exp(-6f * d));
        Chosen = _mode == 1 && _cand >= 0 ? Candidates[_cand].Name : "return";
        var look = Vector3.Lerp(baseLook, pivot, _lw);
        return (pos, look);
    }

    private void SetTarget(int c, float thB, float rB)
    {
        var (_, th, ph, df) = Candidates[c];
        _cand = c;
        _thT = float.IsNaN(th) ? thB : Deg(th);
        _phT = Deg(ph);
        _rT = Math.Clamp(rB, MinDist, MaxDist) * df;
    }

    private bool Pick(float thB, float rB, float thNow, Vector3 pivot, in SightKart subject, SightKart? other, IReadOnlyList<SightKart> karts,
        Func<Vector3, Vector3>? place, Func<Vector3, Vector3, bool>? clear, out int best, out float bestScore)
    {
        best = -1; bestScore = float.MaxValue; float bestCost = float.MaxValue;
        for (int i = 0; i < Candidates.Length; i++)
        {
            var (_, th0, ph0, df) = Candidates[i];
            float th = float.IsNaN(th0) ? thB : Deg(th0);
            float r = Math.Clamp(rB, MinDist, MaxDist) * df;
            var raw = pivot + Dir(th, Deg(ph0)) * r;
            var p = place is null ? raw : place(raw);
            bool lifted = (p - raw).Length() > 2f;       // the spot needed a big lift (into a hill, a tunnel roof): not a usable angle
            p = Capped(p, pivot, place);
            float s = Score(p, subject, other, karts, clear, candidate: true);
            if (lifted) s += 1f;
            // the nearest clear angle wins (a short orbit), a raised or a far angle only when the low, near ones are blocked
            float cost = s + 0.12f * MathF.Abs(Wrap(th - thNow)) / MathF.PI + (ph0 > 32 ? 0.05f : 0f) + (df > 1.5f ? 0.15f : 0f);
            if (cost < bestCost) { bestCost = cost; bestScore = s; best = i; }
        }
        return best >= 0;
    }
}
