using System.Linq;
using System;
using PartyElephant.Game.Rally;
using Godot;
using PartyElephant.Game.Highlights;
using System.Collections.Generic;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The hard per-frame rule of the live broadcast: the picture on air must contain its subject kart, unoccluded by the ground or a tall prop, inside the
/// frame and at least about 15 % of the frame height. A shot that breaks the rule for more than 0.3 s is replaced by a chase or helicopter-follow rig for
/// a few seconds (a cut), except a deliberate establishing shot of at most 3 s. Per shot kind the share of frames that passed is logged
/// (<c>rally guard:</c>, target 98 %+).
/// </summary>
public sealed partial class RallyView
{
    private const float GuardMinFrac = 0.15f, GuardGrace = 0.3f, GuardHold = 3.0f, GuardEstablish = 3.0f;
    private float _guardFail, _guardHoldLeft, _guardShotAge;
    private int _guardRig;                         // 0 chase, 1 helicopter follow
    private string _guardKey = "";
    private int _guardShotNo = -1;
    private double _guardLogAt;
    private bool _guardForced;
    private readonly Dictionary<string, (int Frames, int Ok, int Trips)> _guardStats = new();

    private float _guardYaw = float.NaN;
    private (Vector3 Pos, Vector3 Look, float Fov)? GuardRigPose(K s, bool cut, double dt)
    {
        var up = Vector3.Up;
        if (cut) _hdGuard.Reset();
        _guardYaw = Hd(_hdGuard, s.Id, s.Pos, s.Yaw, 3.2f, s.State == 3, dt);
        var fw = new Vector3(Mathf.Sin(_guardYaw), 0, -Mathf.Cos(_guardYaw));
        var kp = ChaseMount(s.Pos, cut, dt, 2);       // rigid at a fixed distance, smoothed heading and height
        return _guardRig == 0
            ? (kp - fw * 7f + up * 2.6f, kp + fw * 5f + up * 0.8f, 55f)
            : (kp - fw * 9f + up * 15f, kp + fw * 4f, 50f);
    }

    /// <summary>The smallest vertical field of view that keeps the subject inside the middle 70 % of the frame height for a lens aimed at <paramref name="look"/>.</summary>
    private static float KeepInFrameFov(Vector3 cam, Vector3 look, Vector3 subject)
    {
        var a = (look - cam); var b = (subject - cam);
        if (a.LengthSquared() < 0.01f || b.LengthSquared() < 0.01f) return 0;
        float ang = a.Normalized().AngleTo(b.Normalized());
        return Math.Min(80f, Mathf.RadToDeg(2f * MathF.Atan(MathF.Tan(ang) / 0.7f)));
    }

    /// <summary>The subject the picture is about right now (the highlight shot's, else the director's).</summary>
    private K? GuardSubject(bool hlNow) => hlNow && _hl.Current is { } hs ? Find(hs.Subject) : _dir.Kind == ShotKind.Overview ? OverviewLeader() ?? Find(_dir.Target) : Find(_dir.Target);

    /// <summary>The race leader on the road (the subject of the helicopter overview).</summary>
    private K? OverviewLeader() => _list.Where(k => k.Has && k.State != 6).OrderBy(k => k.Place).FirstOrDefault();

    /// <summary>While a guard hold is running, replaces the director's pose by the chase or helicopter rig.</summary>
    private void GuardOverride(double dt, bool hlNow, ref Vector3 pos, ref Vector3 look, ref float fov, ref float posRate, ref float lookRate, ref string label, ref bool cut)
    {
        _guardForced = false;
        if (_guardHoldLeft <= 0 || _split) return;
        var s = GuardSubject(hlNow);
        if (s is null || GuardRigPose(s, _guardCut || cut, dt) is not { } g) return;
        (pos, look, fov) = g;
        posRate = 40f; lookRate = 40f;       // mounted at a fixed distance; heading and height are smoothed in GuardRigPose, so wobbles never reach the picture
        fov = FrameFov(pos, s.Pos, fov, 0.22f);
        label = I18n.T("mgScenes.rally.cam." + (_guardRig == 0 ? "leader" : "heli"));
        _guardForced = true;
        if (_guardCut) { cut = true; _guardCut = false; }
    }
    private bool _guardCut;

    private string _guardWhy = "";
    private readonly Dictionary<string, int> _guardWhyCount = new();
    private bool GuardSees(K s, out float frac)
    {
        frac = 0; _guardWhy = "";
        var up = Vector3.Up;
        var c = _cam.GlobalPosition;
        var target = s.Pos + up * 0.8f;
        if (_cam.IsPositionBehind(target)) { _guardWhy = "behind"; return false; }
        float d = (c - s.Pos).Length();
        frac = 1.7f / (2f * Math.Max(1f, d) * MathF.Tan(Mathf.DegToRad(_cam.Fov) / 2f));
        var sz = Hud2D.Size;
        var sp = _cam.UnprojectPosition(target);
        if (sp.X < sz.X * 0.07f || sp.X > sz.X * 0.93f || sp.Y < sz.Y * 0.09f || sp.Y > sz.Y * 0.91f) { _guardWhy = "off-screen"; return false; }
        if (frac < GuardMinFrac) { _guardWhy = "small"; return false; }
        return ViewClear(c, target, out _guardWhy, !OldCam);       // after the fade: only what cannot fade (terrain, landmarks) still blocks the picture
    }

    /// <summary>True when the line from a lens to the target neither dips under the terrain nor passes through a tall prop.</summary>
    private bool ViewClear(Vector3 c, Vector3 target, out string why, bool hardOnly = false)
    {
        why = "";
        for (int i = 1; i < 12; i++)
        {
            var p = c.Lerp(target, i / 12f);
            if (p.Y < _scene!.Terrain.Height(p.X, p.Z) - 0.25f) { why = "ground"; return false; }
        }
        var ab = new Vector2(target.X - c.X, target.Z - c.Z);
        float l2 = ab.LengthSquared();
        if (l2 > 4)
            foreach (var (pos, r, h) in hardOnly ? _scene!.HardOccluders : _scene!.Occluders)
            {
                float dx = pos.X - c.X, dz = pos.Z - c.Z;
                float u = (dx * ab.X + dz * ab.Y) / l2;
                if (u < 0.04f || u > 0.97f) continue;
                float ex = c.X + ab.X * u - pos.X, ez = c.Z + ab.Y * u - pos.Z;
                if (ex * ex + ez * ez > r * r * 0.5f) continue;
                float y = c.Y + (target.Y - c.Y) * u;
                if (y < pos.Y + h && y > pos.Y - 0.2f) { why = "prop"; return false; }
            }
        return true;
    }

    private static readonly (float Yaw, float Up)[] ClearOffsets = [(0, 2.5f), (22, 0), (-22, 0), (22, 3f), (-22, 3f), (0, 6f), (45, 2f), (-45, 2f), (45, 6f), (-45, 6f), (70, 3f), (-70, 3f), (0, 11f), (100, 2f), (-100, 2f), (140, 2.5f), (-140, 2.5f), (0, 18f)];
    private int _clrSel = -1; private float _clrKeep; private int _clrShot = -1;

    /// <summary>
    /// A follow lens whose line to the subject is blocked by a tall prop or a hill swings round the kart or rises to the first clear candidate angle. The
    /// choice has hysteresis: it is kept until the original angle has been clear for over a second.
    /// </summary>
    private Vector3 ClearView(K s, Vector3 pos, double dt)
    {
        var target = s.Pos + Vector3.Up * 0.8f;
        int shot = hlShotKey();
        if (shot != _clrShot) { _clrShot = shot; _clrSel = -1; }
        bool baseClear = ViewClear(pos, target, out _);
        if (baseClear) { _clrKeep += (float)dt; if (_clrKeep > 1.2f) _clrSel = -1; }
        else _clrKeep = 0;
        Vector3 Cand(int i)
        {
            var (yaw, up) = ClearOffsets[i];
            var rel = pos - s.Pos; rel.Y = 0;
            var rot = rel.Rotated(Vector3.Up, Mathf.DegToRad(yaw));
            return new Vector3(s.Pos.X + rot.X, pos.Y + up, s.Pos.Z + rot.Z);
        }
        if (_clrSel >= 0)
        {
            var c = Cand(_clrSel);
            if (ViewClear(c, target, out _)) return c;
            _clrSel = -1;
        }
        if (baseClear) return pos;
        for (int i = 0; i < ClearOffsets.Length; i++)
        {
            var c = Cand(i);
            if (ViewClear(c, target, out _)) { _clrSel = i; _clrKeep = 0; return c; }
        }
        return pos;
    }
    private int hlShotKey() => _guardShotNo;

    /// <summary>After the camera is placed: measures the frame, counts the statistics and arms a guard hold when a shot has failed for too long.</summary>
    private void GuardEvaluate(double dt, bool hlNow, bool started)
    {
        if (_split || _scene is null || !started || Ended || _dir.Kind == ShotKind.Grid) return;
        string kind = _guardForced ? "Guard." + (_guardRig == 0 ? "Chase" : "Heli") : hlNow && _hl.Current is { } hk ? "HL." + hk.Rig : "Dir." + _dir.Kind;
        int shotNo = hlNow && _hl.Current is { } h2 ? 1000 + h2.No : _dir.ShotNo;
        if (shotNo != _guardShotNo || kind != _guardKey) { _guardShotNo = shotNo; if (!_guardForced) { _guardShotAge = 0; _guardFail = 0; } }
        _guardKey = kind;
        _guardShotAge += (float)dt;
        JitterSample(kind, dt);
        var s = GuardSubject(hlNow);
        if (s is null) return;
        bool ok = GuardSees(s, out float frac);
        bool establishing = !_guardForced && !hlNow && (_dir.Kind == ShotKind.FinishLine || _dir.Kind == ShotKind.Overview) && _guardShotAge < GuardEstablish;
        _guardStats.TryGetValue(kind, out var st);
        st.Frames++; if (ok || establishing) st.Ok++;
        if (!ok) { string wk = kind + ":" + _guardWhy; _guardWhyCount[wk] = _guardWhyCount.GetValueOrDefault(wk) + 1; }
        if (_guardHoldLeft > 0) _guardHoldLeft -= (float)dt;
        if (ok || establishing) _guardFail = 0;
        else
        {
            _guardFail += (float)dt;
            if (_guardFail > GuardGrace)
            {
                st.Trips++;
                _guardFail = 0;
                // a forced rig that fails too hands over to the other one
                if (_guardForced) _guardRig = 1 - _guardRig; else _guardRig = _guardRig;
                _guardHoldLeft = GuardHold; _guardCut = true; _cutFlash = 1;
            }
        }
        _guardStats[kind] = st;
        if ((Args.Has("rally-perf") || Args.Has("rally-occ-check")) && Age - _guardLogAt > 15)
        {
            _guardLogAt = Age;
            Log.Info("rally", "guard: subject visible on air " + string.Join(", ", System.Linq.Enumerable.Select(_guardStats, kv => $"{kv.Key} {100.0 * kv.Value.Ok / Math.Max(1, kv.Value.Frames):0.0}% of {kv.Value.Frames} fr ({kv.Value.Trips} trips)")) + "; camera jitter (mean |accel| m/s2 / vertical m/s2 / look deg/s2): " + string.Join(", ", System.Linq.Enumerable.Select(_jit, kv => $"{kv.Key} {kv.Value.Acc / Math.Max(1, kv.Value.N):0.0}/{kv.Value.YAcc / Math.Max(1, kv.Value.N):0.0}/{kv.Value.LookAcc / Math.Max(1, kv.Value.N):0}")) + "; faded instances now " + (_scene?.Fade.Faded ?? 0) + "; failures: " + string.Join(", ", System.Linq.Enumerable.Select(_guardWhyCount, kv => $"{kv.Key}={kv.Value}")));
        }
    }
}

public sealed partial class RallyView
{
    private static readonly bool OldCam = Args.Has("rally-cam-old");
    private float _stY; private int _stId = -1; private bool _stHas;
    private Vector3 _panDir; private bool _panHas;
    private bool ClearMoved; private string _spShot = ""; private Vector3 _spS; private bool _spHasS;
    private Vector3 _spP, _spD; private bool _spHas; private bool _spHold; private string _spFov = ""; private float _spFovPrev; private int _spCount; private double _spLogT;

    /// <summary>Spike detector (<c>--rally-perf</c> or <c>--rally-spike-check</c>): logs a frame where the camera turns over 20 degrees or moves over 1 m without a cut, with the shot kind and the suspected cause.</summary>
    private void SpikeCheck(bool hlNow, bool cut, double dt, Vector3 target, bool clearMoved)
    {
        var p = _cam.GlobalPosition; var d = -_cam.GlobalBasis.Z;
        bool diag = Args.Has("rally-perf") || Args.Has("rally-spike-check");
        string shotKey = (_guardForced ? "G" : "") + (hlNow && _hl.Current is { } sk ? "H" + sk.No : "D" + _dir.ShotNo + _dir.Kind);
        bool newShot = shotKey != _spShot; _spShot = shotKey;       // a new shot is a cut by definition
        if (diag && _spHas && !cut && !newShot && _camPlaced && !_split && dt < 0.1)
        {
            var sj = GuardSubject(hlNow); var sjp = sj?.Pos ?? Vector3.Zero;
            // movement relative to the filmed kart: a rigid mount follows the kart, only the difference is a jolt
            bool fixedRig = hlNow && !_guardForced && _hl.Current is { Rig: CamRig.Rail or CamRig.LowTight or CamRig.LongLens or CamRig.Crane or CamRig.Finish };
            float mv = _spHasS && sj is not null && !fixedRig ? ((p - _spP) - (sjp - _spS)).Length() : (p - _spP).Length(), turn = Mathf.RadToDeg(_spD.AngleTo(d));
            if (mv > 1f || turn > 20f)
            {
                _spCount++;
                string kind = _guardForced ? "Guard." + (_guardRig == 0 ? "Chase" : "Heli") : hlNow && _hl.Current is { } hk ? "HL." + hk.Rig : "Dir." + _dir.Kind;
                var why = new List<string>();
                if (clearMoved) why.Add("clearview");
                if (_guardForced != _spHold) why.Add("guard-hold-toggle");
                if (Math.Abs(_cFov - _spFovPrev) > 6f) why.Add($"fov {_spFovPrev:0}->{_cFov:0}");
                if (mv > 1f) why.Add($"moved {mv:0.0} m relative to the kart (kart speed {sj?.Speed:0}, dt {dt * 1000:0} ms)");
                if (turn > 20f) why.Add($"turned {turn:0} deg");
                if (_spCount <= 40) Log.Info("rally", $"cam spike #{_spCount} t={Age:0.0} {kind}: {string.Join(", ", why)}");
            }
        }
        _spS = GuardSubject(hlNow)?.Pos ?? Vector3.Zero; _spHasS = GuardSubject(hlNow) is not null;
        _spP = p; _spD = d; _spHas = true; _spHold = _guardForced; _spFovPrev = _cFov;
        if (diag && Age - _spLogT > 15) { _spLogT = Age; Log.Info("rally", $"cam spikes so far: {_spCount}"); }
    }

    /// <summary>
    /// The camera never follows the kart's bounce: the height of the subject is low-passed (about 0.25 s), and the pose is shifted by the difference, so the horizon stays
    /// calm over bumps, landings and suspension travel while the kart still moves in the frame. Reset on cuts and when the subject changes.
    /// </summary>
    private void StabilizeY(bool hlNow, bool cut, double dt, ref Vector3 pos, ref Vector3 look)
    {
        if (OldCam || _split) return;
        var s = GuardSubject(hlNow);
        if (s is null) { _stHas = false; return; }
        float y = s.Pos.Y;
        if (!_stHas || s.Id != _stId || cut || !_camPlaced) { _stY = y; _stId = s.Id; _stHas = true; }
        else _stY += (y - _stY) * Mg.Damp(4f, dt);
        float off = _stY - y;
        pos.Y += off; look.Y += off;
    }

    /// <summary>Pan and tilt are rate-limited (150 degrees per second) except on a cut or a trackside rail camera, which must sweep past a fast kart.</summary>
    private void LimitPan(bool hlNow, bool cut, double dt)
    {
        if (OldCam || _split) return;
        var d = _cLook - _cPos; float len = d.Length();
        if (len < 0.5f) { _panHas = false; return; }
        d /= len;
        bool rail = hlNow && _hl.Current is { Rig: CamRig.Rail or CamRig.LowTight };
        if (_panHas && !cut && !rail && _camPlaced)
        {
            float ang = _panDir.AngleTo(d), max = Mathf.DegToRad(150f) * (float)dt;
            if (ang > max && ang > 1e-4f) { d = _panDir.Slerp(d, max / ang).Normalized(); _cLook = _cPos + d * len; }
        }
        _panDir = d; _panHas = true;
    }

    // jitter metric: second difference (acceleration) of the camera position and of the look direction, per shot kind
    private Vector3 _jP1, _jP2, _jD1, _jD2; private double _jDt1; private int _jN;
    private readonly Dictionary<string, (int N, double Acc, double YAcc, double LookAcc)> _jit = new();

    private void JitterSample(string kind, double dt)
    {
        var p = _cam.GlobalPosition; var d = -_cam.GlobalBasis.Z;
        if (_jN >= 2 && dt > 1e-4 && _jDt1 > 1e-4)
        {
            var v1 = (p - _jP1) / (float)dt; var v0 = (_jP1 - _jP2) / (float)_jDt1;
            float h = (float)(dt + _jDt1) * 0.5f;
            var a = (v1 - v0) / h;
            var w1 = (d - _jD1) / (float)dt; var w0 = (_jD1 - _jD2) / (float)_jDt1;
            float la = Mathf.RadToDeg(((w1 - w0) / h).Length());
            if (a.Length() < 400f && la < 20000f)
            {
                _jit.TryGetValue(kind, out var j);
                j.N++; j.Acc += a.Length(); j.YAcc += Math.Abs(a.Y); j.LookAcc += la;
                _jit[kind] = j;
            }
        }
        _jP2 = _jP1; _jP1 = p; _jD2 = _jD1; _jD1 = d; _jDt1 = dt; _jN++;
    }

    private readonly List<Vector3> _fadeCams = new(), _fadeSubs = new();

    /// <summary>Feeds the dressing fade with the cameras on air and the karts they film: the subject of the shot plus the nearest karts in front of the lens.</summary>
    private void UpdateFade(double dt, bool hlNow)
    {
        if (_scene is null || _split) return;
        _fadeCams.Clear(); _fadeSubs.Clear();
        _fadeCams.Add(_cam.GlobalPosition);
        if (_ov is not null && _pipCam is not null && (_ov.PipOn || _ov.PipVisible)) _fadeCams.Add(_pipCam.GlobalPosition);
        var subj = GuardSubject(hlNow);
        if (subj is not null) _fadeSubs.Add(subj.Pos + Vector3.Up * 0.8f);
        var c = _cam.GlobalPosition;
        int added = 0;
        foreach (var k in _list.Where(k => k.Has && k.State != 6 && k != subj && (k.Pos - c).LengthSquared() < 55f * 55f).OrderBy(k => (k.Pos - c).LengthSquared()))
        {
            var p = k.Pos + Vector3.Up * 0.8f;
            if (_cam.IsPositionBehind(p)) continue;
            _fadeSubs.Add(p);
            if (++added >= 3) break;
        }
        _scene.Fade.Update(_fadeCams, _fadeSubs, dt);
    }
}
