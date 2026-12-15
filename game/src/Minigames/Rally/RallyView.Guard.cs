using System.Linq;
using System;
using PartyElephant.Game.Rally;
using Godot;
using PartyElephant.Game.Highlights;
using System.Collections.Generic;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The hard per-frame rule of the live broadcast: the picture on air must contain its subject kart, unoccluded by the ground or a tall prop, inside the
/// frame and at least about 7 % of the frame height (a speck; the shots are wide by default, the kart about a tenth of the frame). A shot that breaks the rule for more than 0.3 s is replaced by a chase or helicopter-follow rig for
/// a few seconds (a cut), except a deliberate establishing shot of at most 3 s. Per shot kind the share of frames that passed is logged
/// (<c>rally guard:</c>, target 98 %+).
/// </summary>
public sealed partial class RallyView
{
    private const float GuardMinFrac = 0.07f, GuardGrace = 0.3f, GuardHold = 3.0f, GuardEstablish = 3.0f;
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
        return _guardRig == 0 || InTunnelBore(s.Pos)       // in a tunnel bore the helicopter would film the hill: the chase down the bore
            ? (kp - fw * 14f + up * 4.4f, kp + fw * 10f + up * 1.0f, 62f)
            : (kp - fw * 17f + Right(fw) * 4f + up * 12f, kp + fw * 6f, 58f);       // a high oblique follow, about 32 degrees down (before: 15 m up, 9 m back, 58 degrees onto the roof)
    }

    /// <summary>The smallest vertical field of view that keeps the subject inside the middle 70 % of the frame height for a lens aimed at <paramref name="look"/>.</summary>
    private static float KeepInFrameFov(Vector3 cam, Vector3 look, Vector3 subject) => Minigames.Shared.FrameKeep.Fov(cam, look, subject);

    /// <summary>The subject the picture is about right now (the highlight shot's, else the director's).</summary>
    private K? GuardSubject(bool hlNow) => LeaderCam && !hlNow ? OverviewLeader() : hlNow && _hl.Current is { } hs ? Find(hs.Subject) : _dir.Kind == ShotKind.Overview ? Find(_dir.Target) ?? OverviewLeader() : Find(_dir.Target);       // the helicopter's subject is the front of its pack

    /// <summary>Test switch <c>--rally-leader-cam</c>: the live picture stays on the leader chase rig behind the race leader (the "Leader" camera) for the
    /// whole race; with <c>--rally-leader-shots=DIR</c> a picture every 0.5 s from 8 s into the race (<c>leader_NNN.png</c>, 240 at most).</summary>
    private static readonly bool LeaderCam = Args.Has("rally-leader-cam");
    private static readonly string? LeaderShotDir = Args.Value("rally-leader-shots");
    private double _leaderShotAt = -1; private int _leaderShotNo;
    private void LeaderCamHold(bool started)
    {
        if (!LeaderCam || _split || !started || Ended) return;
        _guardRig = 0; _guardHoldLeft = 1f;
        if (_leaderShotAt < 0) _leaderShotAt = Age + 8;
        if (LeaderShotDir is null || _leaderShotNo >= 240 || Age < _leaderShotAt) return;
        _leaderShotAt = Age + 0.5;
        System.IO.Directory.CreateDirectory(LeaderShotDir);
        Screenshot.Instance.SaveTo(System.IO.Path.Combine(LeaderShotDir, $"leader_{_leaderShotNo++:000}.png"));
    }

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
        fov = FrameFov(pos, s.Pos, fov, WideFrame);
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

    private int _clrSel = -1; private float _clrKeep, _clrBlocked; private int _clrShot = -1;

    /// <summary>
    /// A follow lens whose line to the subject is blocked by a hill or a landmark (what cannot fade; props, trees and spectators fade to semi-transparent instead) swings round the kart to the first clear
    /// candidate angle (<see cref="ShotLimit.ClearViewAngles"/>: low and three-quarter angles, moderately raised cranes, longer lenses from further back; never
    /// steeper than 40 degrees over the kart, never a lift straight up). The choice has hysteresis: it is kept until the original angle has been clear for over a second.
    /// </summary>
    private Vector3 ClearView(K s, Vector3 pos, double dt)
    {
        var target = s.Pos + Vector3.Up * 0.8f;
        int shot = hlShotKey();
        if (shot != _clrShot) { _clrShot = shot; _clrSel = -1; _clrBlocked = 0; }
        // only what cannot fade moves the lens (terrain, landmarks): a prop, tree or spectator in the way turns semi-transparent instead (RallyFade)
        bool hard = !OldCam;
        bool baseClear = ViewClear(pos, target, out _, hard);
        if (baseClear) { _clrKeep += (float)dt; _clrBlocked = 0; if (_clrKeep > 1.2f) _clrSel = -1; }
        else { _clrKeep = 0; _clrBlocked += (float)dt; }
        Vector3 Cand(int i) => V(ShotLimit.ClearViewSpot(N3(target), N3(pos), i));
        if (_clrSel >= 0)
        {
            var c = Cand(_clrSel);
            if (ViewClear(c, target, out _, hard)) return c;
            _clrSel = -1;
        }
        if (baseClear || (!OldCam && _clrBlocked < 0.15f)) return pos;       // a blink of a crest or a landmark corner does not swing the lens
        for (int i = 0; i < ShotLimit.ClearViewAngles.Length; i++)
        {
            var c = Cand(i);
            if (ViewClear(c, target, out _, hard)) { _clrSel = i; _clrKeep = 0; return c; }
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
    private float _stY, _stLastY; private int _stId = -1; private bool _stHas;
    private Vector3 _panDir; private bool _panHas;
    private bool ClearMoved; private string _spShot = ""; private Vector3 _spS; private bool _spHasS; private int _spSId = -1;
    private Vector3 _spP, _spD; private bool _spHas; private bool _spHold; private string _spFov = ""; private float _spFovPrev; private int _spCount; private double _spLogT;

    private readonly Vector3[] _spSt = new Vector3[5], _spStP = new Vector3[5]; private bool _spStHas;
    private readonly Dictionary<string, int> _spKinds = new();
    /// <summary>Records the camera position after a stage of the broadcast pipeline (for the spike detector's diagnosis).</summary>
    private void SpStage(int i, Vector3 p) => _spSt[i] = p;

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
            // movement relative to the filmed kart: a rigid mount follows the kart, only the difference is a jolt; when the subject changed hands
            // (a new leader under the helicopter) the old and the new kart are not the same point, so the plain move counts, less what a kart drives in a frame
            bool fixedRig = FixedRigOnAir(hlNow);
            bool sameSubject = _spHasS && sj is not null && sj.Id == _spSId;
            float mv = sameSubject && !fixedRig ? ((p - _spP) - (sjp - _spS)).Length() : Math.Max(0f, (p - _spP).Length() - (sameSubject ? 0f : (sj?.Speed ?? 0f) * (float)dt)), turn = Mathf.RadToDeg(_spD.AngleTo(d));
            // a jump is over 1 m (or 20 degrees) in a frame of 1/60 s; a longer frame (a hitch) allows the same speed, 60 m/s or 1200 deg/s
            float steps = Math.Max(1f, (float)dt * 60f);
            if (mv > 1f * steps || turn > 20f * steps)
            {
                _spCount++;
                string kind = _guardForced ? "Guard." + (_guardRig == 0 ? "Chase" : "Heli") : hlNow && _hl.Current is { } hk ? "HL." + hk.Rig : "Dir." + _dir.Kind;
                _spKinds[kind + (clearMoved ? "+clr" : "")] = _spKinds.GetValueOrDefault(kind + (clearMoved ? "+clr" : "")) + 1;
                var why = new List<string>();
                if (clearMoved) why.Add("clearview");
                if (_guardForced != _spHold) why.Add("guard-hold-toggle");
                if (Math.Abs(_cFov - _spFovPrev) > 6f) why.Add($"fov {_spFovPrev:0}->{_cFov:0}");
                if (mv > 1f) why.Add($"moved {mv:0.0} m relative to the kart (kart speed {sj?.Speed:0}, dt {dt * 1000:0} ms)");
                if (turn > 20f) why.Add($"turned {turn:0} deg");
                if (_spStHas)
                {
                    // where in the pipeline the jump appears: the move relative to the kart after each stage (rig, clear view, height filter, floors, smoothing)
                    var ks = sameSubject && !fixedRig ? sjp - _spS : Vector3.Zero;
                    why.Add("stages " + string.Join(" ", Enumerable.Range(0, 5).Select(i => { var m = _spSt[i] - _spStP[i] - ks; return $"{m.Length():0.0}(dy{m.Y:+0.0;-0.0})"; })) + $" clr={_clrSel}");
                }
                if (_spCount <= 200) Log.Info("rally", $"cam spike #{_spCount} t={Age:0.0} {kind}: {string.Join(", ", why)}");
            }
        }
        var sNow = GuardSubject(hlNow);
        _spS = sNow?.Pos ?? Vector3.Zero; _spHasS = sNow is not null; _spSId = sNow?.Id ?? -1;
        Array.Copy(_spSt, _spStP, 5); _spStHas = true;
        _spP = p; _spD = d; _spHas = true; _spHold = _guardForced; _spFovPrev = _cFov;
        if (diag && cut && _dir.Cut) _camStats["cut:director"] = _camStats.GetValueOrDefault("cut:director") + 1;
        if (diag && Age - _spLogT > 15) { _spLogT = Age; Log.Info("rally", $"cam spikes so far: {_spCount} (" + string.Join(", ", _spKinds.Select(kv => $"{kv.Key} {kv.Value}")) + "); camera " + string.Join(", ", _camStats.Select(kv => $"{kv.Key} {kv.Value}"))); }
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
        float ky = s.Pos.Y;
        // in the air the lens holds near the take-off height (AirHold) instead of riding up and down with it, so the jump and the drop read on screen
        float gu = GroundUnder(s), y = _airHold.Step(s.Id, ky, s.State == 2, gu, dt);
        // a kart dropping below its take-off height: the lens stays up to 4 m over it while its aim follows closer (1.5 m), tilting down after the kart
        float aimDrop = _airHoldAim.Step(s.Id, ky, s.State == 2, gu, dt) - y;
        if (!_stHas || cut || !_camPlaced) { _stY = y; _stYr = ky; _stId = s.Id; _stHas = true; }
        else
        {
            // a new subject within the shot (a new leader under the helicopter, a highlight handing back) carries the current offset over and lets it
            // settle, instead of dropping it in one frame
            if (s.Id != _stId) { _stY = y + (_stY - _stLastY); _stYr = ky + (_stYr - _stLastYr); _stId = s.Id; }
            // in the air the held height is smooth already (AirHold eases every step): a quicker filter, so the lens does not trail a kart dropping below its take-off
            _stY += (y - _stY) * Mg.Damp(_airHold.Airborne ? 12f : 4f, dt);
            _stYr += (ky - _stYr) * Mg.Damp(4f, dt);
        }
        _stLastY = y; _stLastYr = ky;
        float off = _stY - ky, offRaw = _stYr - ky;
        bool fixedRig = FixedRigOnAir(hlNow);
        // a fixed rig stays where it stands (its height smoothed as before); its aim holds half as low, as an operator on a tripod tilts after a kart
        // it cannot keep in a wider lens from so far away. A following rig keeps the held height; the lens widens (KeepInFrameFov) so the kart flies up
        // through the picture instead of out of it.
        if (fixedRig) { pos.Y += offRaw; look.Y += 0.5f * (off + aimDrop + offRaw); }
        else { pos.Y += off; look.Y += off + aimDrop; }
        _stBelow = _airHold.Airborne ? MathF.Abs(ky - _stY) : 0f;
    }
    private readonly AirHold _airHold = new() { MaxAbove = 4f }, _airHoldAim = new();
    private float _stYr, _stLastYr;
    private float _stBelow;

    /// <summary>Pan and tilt are rate-limited (150 degrees per second) except on a cut or a trackside rail camera, which must sweep past a fast kart.</summary>
    private void LimitPan(bool hlNow, bool cut, double dt, Vector3 eye, ref Vector3 lookOut)
    {
        if (OldCam || _split) return;
        var d = lookOut - eye; float len = d.Length();
        if (len < 0.5f) { _panHas = false; return; }
        d /= len;
        bool rail = hlNow && _hl.Current is { Rig: CamRig.Rail or CamRig.LowTight };
        if (_panHas && !cut && !rail && _camPlaced)
        {
            float ang = _panDir.AngleTo(d), max = Mathf.DegToRad(150f) * (float)dt;
            if (ang > max && ang > 1e-4f) { d = _panDir.Slerp(d, max / ang).Normalized(); var nl = eye + d * len; _cLook += nl - lookOut; lookOut = nl; }
        }
        _panDir = d; _panHas = true;
    }

    // ---- continuity of the live picture within a shot
    private bool _guardWasForced;
    private Vector3 _cEye, _cAim;                                   // where the lens really is and what it aims at (_cPos, _cLook plus the continuity glide)
    private Vector3 _bHalf, _bHalfV; private int _bT1 = -1;          // battle: half the pair's offset, sprung
    private Vector3 _ovOff, _ovOffV; private int _ovLead = -1; private float _ovH = float.NaN;      // overview: focus offset from the leader, sprung
    private Vector3 _cvOffV; private double _cvCutAt = -100;        // clear view: the glide's velocity, the last cut it asked for
    private Vector3 _ctOff, _ctVel, _ctPrev, _ctPrevSub; private int _ctSubId = -1; private bool _ctHas;
    private Vector3 _tpPos; private int _tpId = -1;

    private readonly Dictionary<string, int> _camStats = new();

    /// <summary>Turns this frame into a cut (the flash, every smoothing reset downstream), counted by cause for the spike report.</summary>
    private void CamCut(ref bool cut, string why)
    {
        if (!cut) _camStats["cut:" + why] = _camStats.GetValueOrDefault("cut:" + why) + 1;
        cut = true; _cutFlash = 1;
    }

    /// <summary>Critically damped spring step of <paramref name="x"/> toward <paramref name="target"/> (angular frequency <paramref name="w"/>; speed capped).</summary>
    private static void Spring(ref Vector3 x, ref Vector3 v, Vector3 target, float w, double dt, float maxSpeed)
    {
        float h = Math.Min((float)dt, 0.05f);
        v += ((target - x) * (w * w) - v * (2f * w)) * h;
        if (v.LengthSquared() > maxSpeed * maxSpeed) v = v.Normalized() * maxSpeed;
        x += v * h;
    }

    /// <summary>True for the shots whose lens stands still in the world (the trackside rail, crane, long lens, low tight and finish highlight rigs; the
    /// director's crash and finish-line cameras): their movement is measured in the world, not relative to the kart.</summary>
    private bool FixedRigOnAir(bool hlNow) => !_guardForced && (hlNow
        ? !_hlTunnelChase && _hl.Current is { Rig: CamRig.Rail or CamRig.LowTight or CamRig.LongLens or CamRig.Crane or CamRig.Finish }
        : _dir.Kind is ShotKind.Crash or ShotKind.FinishLine);

    /// <summary>True when the subject of the picture jumped over 4 m in one frame (a respawn; a kart drives under 1 m a frame): the follow rigs would teleport with it, so it is a cut.</summary>
    private bool SubjectTeleported(bool hlNow, double dt)
    {
        var s = GuardSubject(hlNow);
        bool jumped = s is not null && s.Id == _tpId && _camPlaced && (s.Pos - _tpPos).Length() > Math.Max(4f, 3f * s.Speed * (float)dt);
        _tpId = s?.Id ?? -1; _tpPos = s?.Pos ?? Vector3.Zero;
        return jumped;
    }

    /// <summary>
    /// The last line of defence against a jump within a shot (inertialization): when the lens the pipeline asks for moves more in one frame than a camera
    /// can (relative to its kart; a fixed rig in the world), the jump is absorbed into an offset that keeps the picture where it was, and the offset springs
    /// back to zero over about 0.6 s, so the change becomes a short glide. Typical sources: a floor that switches on (the hill over a tunnel), a new kart under a
    /// rig, the end of a highlight. The aim point gets the same treatment (relative to the kart), so the old view blends into the new one as a whole and the kart
    /// stays framed during the glide. A jump too large to glide (over 18 m) is a cut. Never below the terrain.
    /// </summary>
    private (Vector3 Eye, Vector3 Look) Continuity(bool hlNow, ref bool cut, double dt, Vector3 raw, Vector3 rawLook)
    {
        if (OldCam || _split) return (raw, rawLook);
        var s = GuardSubject(hlNow);
        var sp = s?.Pos ?? Vector3.Zero;
        bool reset = cut || !_ctHas || dt > 0.1 || dt < 1e-5 || (!hlNow && !_guardForced && _dir.Kind == ShotKind.Grid);     // the grid sweep is a fast crane move by design
        if (!reset)
        {
            bool same = s is not null && s.Id == _ctSubId, fixedRig = FixedRigOnAir(hlNow);
            var kartMove = same ? sp - _ctPrevSub : Vector3.Zero;
            var jump = raw - _ctPrev - (fixedRig ? Vector3.Zero : kartMove);
            var lookJump = rawLook - _ctLookPrev - kartMove;        // every rig aims at (or just ahead of) its kart
            // about 0.45 m at 60 fps (27 m/s relative to the kart); a fixed rig on a leash (crane, long lens) may also travel with its kart, and a lens
            // whose kart is in the air, falling or carried holds its height (StabilizeY) while the kart drops or rises past it
            if (s is { State: 2 or 3 or 4 } && !fixedRig) { float ky = MathF.Abs(kartMove.Y); jump.Y -= Math.Clamp(jump.Y, -ky, ky); }
            float allow = 0.3f + 10f * (float)dt + (fixedRig ? 2f * kartMove.Length() : 0f);
            if (jump.Length() > 18f || (_ctOff - jump).Length() > 18f)
            {
                if (_ctLogs++ < 40 && (Args.Has("rally-spike-check") || Args.Has("rally-perf")))
                    Log.Info("rally", $"cam jump made a cut t={Age:0.0} {SpKind(hlNow)}: {jump.Length():0.0} m, glide to carry {(_ctOff - jump).Length():0.0} m (subject {(same ? "same" : "changed")}, prev shot {_spShot})");
                CamCut(ref cut, "continuity"); reset = true;
            }
            else
            {
                if (jump.Length() > allow)
                {
                    if (_ctOff.LengthSquared() < 0.01f) _camStats["glide"] = _camStats.GetValueOrDefault("glide") + 1;
                    if (_ctLogs++ < 40 && (Args.Has("rally-spike-check") || Args.Has("rally-perf")))
                        Log.Info("rally", $"cam glide t={Age:0.0} {SpKind(hlNow)}: the lens asked to jump {jump.Length():0.0} m (dy {jump.Y:+0.0;-0.0}) after shot {_spShot}, stages " +string.Join(" ", Enumerable.Range(0, 5).Select(i => $"{(_spSt[i] - _spStP[i] - (FixedRigOnAir(hlNow) ? Vector3.Zero : kartMove)).Length():0.0}")));
                    _ctOff -= jump;
                }
                if (lookJump.Length() > allow * 2f) _ctLookOff -= lookJump;
            }
        }
        if (reset) { _ctOff = _ctVel = _ctLookOff = _ctLookVel = Vector3.Zero; }
        else
        {
            Spring(ref _ctOff, ref _ctVel, Vector3.Zero, 6f, dt, 30f);
            Spring(ref _ctLookOff, ref _ctLookVel, Vector3.Zero, 6f, dt, 40f);
            if (_ctLookOff.Length() > 30f) _ctLookOff = _ctLookOff.Normalized() * 30f;
        }
        _ctPrev = raw; _ctLookPrev = rawLook; _ctPrevSub = sp; _ctSubId = s?.Id ?? -1; _ctHas = true;
        var eye = raw + _ctOff;
        if (_scene is not null) eye.Y = Math.Max(eye.Y, Math.Max(_scene.Terrain.Height(eye.X, eye.Z) + 1.0f, _scene.GroundY + 1.0f));
        return (eye, rawLook + _ctLookOff);
    }
    private Vector3 _ctLookOff, _ctLookVel, _ctLookPrev; private int _ctLogs;
    private string SpKind(bool hlNow) => _guardForced ? "Guard." + (_guardRig == 0 ? "Chase" : "Heli") : hlNow && _hl.Current is { } hk ? "HL." + hk.Rig : "Dir." + _dir.Kind;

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
