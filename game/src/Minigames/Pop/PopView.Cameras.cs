using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Core;
using PartyElephant.Core.Minigames;
using PartyElephant.Game.Pop;
using PartyElephant.Game.Minigames.Shared;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Cameras of Jingle Pop: the broadcast director's shot poses (every shot has a subject and a target screen size: a kart about 22 % of the frame height on
/// duel, item, pop and hunt shots, a fight cluster 50 to 80 % of the width), the clearance of the camera from terrain and props (never inside a hill, a
/// line of sight that is checked every frame and logged), the split-screen chase cameras, and the per-match camera statistics
/// (average subject size per shot kind, share of wide shots, share of frames with the subject under 8 % of the frame height, share occluded).
/// </summary>
public partial class PopView
{
    private Vector3 _cPos, _cLook;
    private float _cFov = 55, _cutFlash, _camYaw = float.NaN, _chaseY = float.NaN;

    /// <summary>The point a follow camera is mounted on: the kart's ground-plane position (rigid, so the kart never surges or drops back
    /// in the frame) with a smoothed height, so bumps and landings don't jolt the picture.</summary>
    private Vector3 ChaseMount(Vector3 p, bool cut, double dt)
    {
        _chaseY = p.Y;   // p is the filtered kart point already (alpha-beta, about 1.3 Hz in height)
        return new Vector3(p.X, _chaseY, p.Z);
    }
    private bool _camPlaced;
    private int _winnerId = -1;
    private const float KartHeight = 1.9f;

    private sealed class ShotStat { public int Frames, Under8, Occluded; public double SumFrac; public double Seconds; }
    private readonly Dictionary<string, ShotStat> _shotStats = new();
    private int _statFrames, _statWide, _statUnder8, _statOccluded, _statSubjectFrames;
    private double _lastStatLog;

    private void InitCameras()
    {
        _cPos = new Vector3(0, 40, _scene.Radius * 0.9f);
        _cLook = Vector3.Zero;
    }

    private void FeedDirector(double dt, PopFrame f, bool started)
    {
        if (_split) return;
        var dk = new List<PopDirKart>(_list.Count);
        foreach (var k in _list)
        {
            if (!k.Has) continue;
            dk.Add(new PopDirKart(k.Id, ToNum(k.Pos), k.Yaw, k.Speed, k.Balloons, k.State, k.B.Iv != 0, k.B.Gh != 0, k.Place));
        }
        var arena = new PopArenaInfo(_scene.Radius, f.Zr > 0 ? f.Zr : _scene.Radius, System.Numerics.Vector3.Zero);
        _dir.GateOpen = Age - _lastCutAt > 1.05 && !_rd.Busy;
        _dir.ViewBlocked = !PopArenaScene.TreeLegacy && _liveMount.Stuck > 0.9f;
        _dir.Update(dt, started, Ended, dk, arena, f.Left, f.Sk > 0);
    }

    private static Vector3 V3(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);
    private static Vector3 Right(Vector3 fwd) => new(-fwd.Z, 0, fwd.X);

    /// <summary>Camera position that frames a subject (or a group spanning <paramref name="span"/> metres) at the wanted screen size.</summary>
    private static Vector3 FramePos(Vector3 centre, float span, float yaw, float elev, float fov, float widthFrac, float minFrameH, float maxDist, out float dist)
    {
        float frameH = Mathf.Max(minFrameH, (span + 3.6f) / (widthFrac * 16f / 9f));
        dist = Mathf.Min(maxDist, frameH * 0.5f / Mathf.Tan(Mathf.DegToRad(fov) * 0.5f));
        var dir = new Vector3(Mathf.Sin(yaw) * Mathf.Cos(elev), Mathf.Sin(elev), Mathf.Cos(yaw) * Mathf.Cos(elev));
        return centre + dir * dist;
    }

    private static float YawFromTo(Vector3 from, Vector3 to) => Mathf.Atan2(to.X - from.X, to.Z - from.Z);

    private void BroadcastCamera(double dt, bool started, PopFrame f)
    {
        bool cut = false;   // set by a highlight shot start here, by the director below only when no highlight is on air (the director's own cuts are invisible behind a highlight)
        var up = Vector3.Up;
        Vector3 pos = _cPos, look = _cLook;
        float fov = 55, posRate = 4, lookRate = 6;
        var t1 = Find(_dir.Target); var t2 = Find(_dir.Target2);
        var anchor = V3(_dir.Anchor);
        float R = _scene.Radius;
        string label = "";
        string statKind = _dir.Kind.ToString();
        Vector3 subject = Vector3.Zero; bool hasSubject = false; float subjectSize = KartHeight; bool wide = false;
        bool hlNow = !ItFeaturing && _dir.Kind != PopShot.Celebrate && HlLivePose(dt, ref pos, ref look, ref fov, ref posRate, ref lookRate, ref label, ref cut);
        if (!hlNow && _dir.Cut) { cut = true; NoteCut($"director:{_dir.Kind}->{_dir.Target}"); }
        if (_hlWas && !hlNow && _dir.Target != _hlLastSubject) { cut = true; NoteCut("highlight-end"); }
        if (cut) { _cutFlash = 0.7f; _camYaw = float.NaN; }
        _hlWas = hlNow; if (hlNow && _hlLastShot is { } hs) _hlLastSubject = hs.Subject;
        if (hlNow)
        {
            statKind = "Highlight";
            if (_hlLastShot is { } cs && Find(cs.Subject) is { } hk) { subject = hk.CamPos; hasSubject = true; }
        }
        else if (!started || Practice && _dir.Kind == PopShot.Intro)
        {
            // establishing sweep over the globe while the karts wait on the rim
            float a = (float)Age * 0.22f + 0.6f;
            float rad = R * 0.62f;
            pos = new Vector3(Mathf.Sin(a) * rad, R * 0.32f + 7, Mathf.Cos(a) * rad);
            look = new Vector3(0, 3, 0);
            fov = 54; posRate = 40; lookRate = 40;
            label = I18n.T("mgScenes.pop.cam.intro");
            wide = true; statKind = "Intro";
        }
        else switch (_dir.Kind)
        {
            case PopShot.Intro:
            case PopShot.Overview:
            {
                float spread = Mathf.Clamp(_list.Where(k => k.Has && k.Balloons > 0 && k.State < 6).Select(k => (k.Pos - anchor).Length()).DefaultIfEmpty(10).Max(), 14, R);
                float h = Mathf.Clamp(14 + spread * 0.55f, 18, R * 0.55f);
                float a = (float)Age * 0.07f + 1.1f;
                pos = anchor + new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * (h * 1.15f) + up * h;
                look = anchor + up * 1.5f;
                fov = 52; posRate = 2.2f; lookRate = 3f;
                label = I18n.T("mgScenes.pop.cam.overview");
                wide = true;
                break;
            }
            case PopShot.Gremlin when t1 is not null && t2 is null:
            {
                // a gremlin is small: a close rigid chase from behind and to the side, at about a quarter of the frame height
                _camYaw = t1.CamYaw;
                var gf = new Vector3(Mathf.Sin(_camYaw), 0, -Mathf.Cos(_camYaw));
                pos = t1.CamPos - gf * 3.1f + Right(gf) * 1.1f + up * 1.7f;
                look = t1.CamPos + gf * 1.6f + up * 0.55f;
                subject = t1.CamPos; subjectSize = 0.95f; hasSubject = true;
                fov = 54; posRate = 40; lookRate = 40;
                label = I18n.T("mgScenes.pop.cam.gremlin");
                break;
            }
            case PopShot.Hunt when t1 is not null:
            case PopShot.Gremlin when t1 is not null:
            {
                var other = t2;
                _camYaw = t1.CamYaw;
                if (other is not null)
                {
                    var mid = (t1.CamPos + other.CamPos) / 2;
                    float gap = (t1.CamPos - other.CamPos).Length();
                    pos = FramePos(mid + up * 1.0f, gap, _camYaw + Mathf.Pi, 0.42f, 56, 0.62f, 24f, 34, out _);       // wide: a frame 24 m high at the pair
                    look = mid + up * 1.0f;
                    subject = mid; subjectSize = KartHeight;
                }
                else
                {
                    pos = FramePos(t1.CamPos + up * 1.0f, 0, _camYaw + Mathf.Pi, 0.36f, 58, 0.5f, 24f, 24, out _);       // wide: the kart about a tenth of the frame
                    look = t1.CamPos + new Vector3(Mathf.Sin(_camYaw), 0, -Mathf.Cos(_camYaw)) * 4 + up * 1.0f;
                    subject = t1.CamPos;
                }
                hasSubject = true;
                fov = 56; posRate = 5.5f; lookRate = 8;
                label = I18n.T(_dir.Kind == PopShot.Hunt ? "mgScenes.pop.cam.hunt" : "mgScenes.pop.cam.gremlin");
                break;
            }
            case PopShot.Duel when t1 is not null && t2 is not null:
            {
                var mid = (t1.CamPos + t2.CamPos) / 2;
                float gap = (t1.CamPos - t2.CamPos).Length();
                float side = _dir.ShotNo % 2 == 0 ? 1 : -1;
                float yaw = YawFromTo(t1.CamPos, t2.CamPos) + Mathf.Pi / 2 * side + 0.35f * side;
                // both karts close together: a wide pack framing from a little higher (still far under the 40 degree cap), the arena round them in the picture
                pos = gap < 22f ? FramePos(mid + up * 1.5f, gap, yaw, 0.5f, 58, 0.62f, 30f, 34, out _) : FramePos(mid + up * 1.5f, gap, yaw, 0.3f, 54, 0.62f, 24f, 30, out _);
                look = mid + up * 1.7f;
                subject = mid; hasSubject = true;
                fov = 54; posRate = 4.5f; lookRate = 7;
                label = I18n.T("mgScenes.pop.cam.duel");
                break;
            }
            case PopShot.ItemCam when t1 is not null:
            {
                _camYaw = t1.CamYaw;
                var fw = new Vector3(Mathf.Sin(_camYaw), 0, -Mathf.Cos(_camYaw));
                var kp = ChaseMount(t1.CamPos, cut, dt);       // rigid at a fixed distance, from the filtered kart point (never the raw height)
                // a bomb, slick or jack-in-the-box lands behind the kart, a snowball thrown backward flies there: look back over its shoulder instead of ahead
                bool rear = _lastUse.TryGetValue(t1.Id, out var lu) && Age - lu.At < 3.0 && lu.Item is 4 or 5 or 9 || ThrewBackRecently(t1.Id);
                if (rear)
                {
                    pos = kp + fw * 5.0f + Right(fw) * 7.0f + up * 5.5f;      // high (over the props) and to the side (the line back passes beside the balloons), about 30 degrees down
                    look = kp - fw * 7;
                }
                else
                {
                    pos = kp - fw * 13f + Right(fw) * 3.5f + up * 4.6f;       // wide: the item flies off into the arena in front of the kart
                    look = kp + fw * 13 + up * 1.2f;
                }
                subject = t1.CamPos; hasSubject = true;
                fov = 62; posRate = 40; lookRate = 40;
                label = I18n.T("mgScenes.pop.cam.item");
                break;
            }
            case PopShot.PopCam when t1 is not null:
            {
                float side = _dir.ShotNo % 2 == 0 ? 1 : -1;
                float yaw = t1.CamYaw + (2.3f * side);
                if (cut) _popCamYaw = yaw;
                _popCamYaw = Mathf.LerpAngle(_popCamYaw, yaw + (float)_dir.ShotAge * 0.35f * side, Mg.Damp(3, dt));
                pos = FramePos(t1.CamPos + up * 1.9f, 0, _popCamYaw, 0.22f, 52, 0.5f, 11f, 16, out _);       // medium: the pop with the arena round it
                look = t1.CamPos + up * 2.1f;
                subject = t1.CamPos + up * 1.2f; hasSubject = true; subjectSize = 3.2f;
                fov = 48; posRate = 6; lookRate = 9;
                label = I18n.T("mgScenes.pop.cam.pop");
                break;
            }
            case PopShot.KnockOut when t1 is not null:
            {
                float ang = (float)_dir.ShotAge * 0.6f + 1.2f;
                pos = FramePos(t1.CamPos + up * 1.2f, 0, ang, 0.3f, 50, 0.5f, 9f, 14, out _);       // the knock-out: close, but the arena round it in the picture
                look = t1.CamPos + up * 1.3f;
                subject = t1.CamPos; hasSubject = true;
                fov = 50; posRate = 4; lookRate = 8;
                label = I18n.T("mgScenes.pop.cam.knockout");
                break;
            }
            case PopShot.LastStand:
            {
                var live = _list.Where(k => k.Has && k.Balloons > 0 && k.State < 5).ToList();
                if (live.Count == 0) goto default;
                // the survivor who matters (the target, else the one with most balloons), filmed from behind with the nearest rival in the frame
                var ka = t1 is { Has: true, Balloons: > 0 } ? t1 : live.OrderByDescending(k => k.Balloons).First();
                var kb = live.Where(k => k != ka).OrderBy(k => (k.Pos - ka.Pos).LengthSquared()).FirstOrDefault();
                bool near = kb is not null && (kb.Pos - ka.Pos).Length() < 28f;
                float want = near ? YawFromTo(kb!.CamPos, ka.CamPos) : ka.CamYaw + Mathf.Pi;
                _camYaw = float.IsNaN(_camYaw) ? want : Mathf.LerpAngle(_camYaw, want, Mg.Damp(2.2f, dt));
                pos = FramePos(ka.CamPos + up * 1.1f, 0, _camYaw, 0.38f, 56, 0.5f, 19f, 18f, out _);
                look = near ? ka.CamPos.Lerp(kb!.CamPos, 0.3f) + up * 1.2f : ka.CamPos + up * 1.2f;
                subject = ka.CamPos; hasSubject = true; wide = false;
                fov = 56; posRate = 40; lookRate = 40;
                label = I18n.T("mgScenes.pop.cam.lastStand");
                break;
            }
            case PopShot.Closing:
            {
                var dirOut = new Vector3(anchor.X, 0, anchor.Z); if (dirOut.Length() < 1) dirOut = new Vector3(0, 0, 1); dirOut = dirOut.Normalized();
                var edge = anchor.Length() > 1 ? new Vector3(anchor.X, 0, anchor.Z) : dirOut * Mathf.Max(10, f.Zr);
                pos = edge - dirOut * 16 + Right(dirOut) * 7 + up * 8.5f;
                look = edge + dirOut * 2 + up * 0.5f;
                if (t1 is not null) { look = t1.CamPos + up; subject = t1.CamPos; hasSubject = true; pos = t1.CamPos - dirOut * 12 + Right(dirOut) * 4 + up * 6f; }
                fov = 56; posRate = 3.5f; lookRate = 6;
                label = I18n.T("mgScenes.pop.cam.closing");
                wide = t1 is null;
                break;
            }
            case PopShot.Shake:
            {
                float a = 0.8f + (float)Age * 0.05f;
                pos = new Vector3(Mathf.Sin(a), 0.5f, Mathf.Cos(a)) * (R * 0.55f); pos.Y = R * 0.3f + 6;
                look = new Vector3(0, 4, 0);
                fov = 56; posRate = 3; lookRate = 4;
                label = I18n.T("mgScenes.pop.cam.shake");
                wide = true;
                break;
            }
            case PopShot.Celebrate:
            case PopShot.Winner:
            {
                // the winner's moment (PopView.Celebrate.cs): in front at the driver's eye height, then round the side as the kart drives through;
                // in the finale (Winner) the same rig, the winner circling on after the last frame
                var w = Find(_winnerId) ?? t1 ?? _list.OrderBy(k => k.Place).First();
                var cp = CelebPose(w, _dir.Kind == PopShot.Celebrate ? _dir.ShotAge : EndAge, cut, dt);
                pos = V3(cp.Pos); look = V3(cp.Look); fov = cp.Fov;
                subject = w.CamPos; hasSubject = true; subjectSize = KartHeight;
                posRate = 40; lookRate = 40;
                label = I18n.T("mgScenes.pop.cam.winner");
                break;
            }
            default:
            {
                float spread = 30;
                float h = Mathf.Clamp(14 + spread * 0.55f, 18, R * 0.5f);
                pos = anchor + new Vector3(0, h, h * 1.1f);
                look = anchor;
                fov = 52; posRate = 2.2f; lookRate = 3f;
                wide = true;
                break;
            }
        }

        if (_fbT > 0 && Find(_fbId) is { Has: true } fk)
        {
            // the shot on air lost its subject (occluded or out of frame): a low chase view of the nearest kart until the director has moved on
            _fbT -= (float)dt;
            _fbYaw = fk.CamYaw; _fbYawSet = true;
            var ffw = new Vector3(Mathf.Sin(_fbYaw), 0, -Mathf.Cos(_fbYaw));
            pos = fk.CamPos - ffw * 12f + up * 4.4f; look = fk.CamPos + ffw * 5f + up * 1.4f;
            subject = fk.CamPos; hasSubject = true; subjectSize = KartHeight; wide = false; fov = 60; posRate = 10; lookRate = 12; statKind = "Fallback"; hlNow = false;
        }
        if (hasSubject && !wide && !ReplayShown)
        {
            // the karts of the action, for the tree's line-of-sight test (a duel films the midpoint: test both karts)
            K? pa, pb = null;
            if (statKind == "Fallback") pa = Find(_fbId);
            else if (hlNow && _hlLastShot is { } hx) { pa = Find(hx.Subject); pb = hx.Other >= 0 ? Find(hx.Other) : null; }
            else if (_dir.Kind is PopShot.Duel or PopShot.Hunt && t1 is not null && t2 is not null) { pa = t1; pb = t2; }
            else { pa = NearestKart(subject) ?? t1; pb = t2 is not null && t2 != pa ? t2 : null; }
            if (pa is { Has: true }) SetOnAir(pa.CamPos + up * 1.2f, pb is { Has: true } ? pb.CamPos + up * 1.2f : null, statKind);
        }
        _placedBefore = _camPlaced;
        _dbgRawPos = pos; _dbgRawLook = look; _dbgTarget = hlNow && _hlLastShot is { } hsT ? hsT.Subject : _dir.Target; _dbgShotAge = _dir.ShotAge;
        // a shot that follows a kart is mounted rigidly: fixed distance, no position spring or lag (only the heading and the height are smoothed in the kart and the shot)
        bool follow = hasSubject && !wide;
        if (follow) { posRate = 40; lookRate = 40; }
        if (_fbT <= 0) _fbYawSet = false;
        // clearance: never inside terrain or props, never blocked
        bool gremShot = statKind == "Gremlin" && subjectSize < 1.2f;
        // a close-up only for a moment that earns one (a pop, a knock-out, a hit, the winner); every other shot keeps the arena round its kart in the picture
        bool closeShot = statKind is "KnockOut" or "Celebrate" or "Winner" || hlNow && _hlLastShot is { } hcs && PartyElephant.Game.Highlights.HlTable.CloseUp(hcs.Cause.Kind) && _hl.Now - hcs.Start < _hlRigs.CloseHold + 0.6;
        if (hasSubject && !wide) { pos = LimitElevation(LimitMin(LimitDist(pos, subject + up * 1.0f, gremShot ? 6f : closeShot ? 9.5f : 30f), subject + up * 1.0f, gremShot ? 2.6f : 5.2f), subject + up * 1.0f, 38); look = ClampLook(look, subject + up * 1.0f, closeShot ? 3.2f : 6f); }
        float subjY = hasSubject ? subject.Y : 0;
        if (follow)
        {
            // rigid mount with a clear view: when blocked, another mount slot at the same distance (hard cut), never a spring or a per-frame push
            int mkey = HashCode.Combine(statKind, hlNow ? 0 : _dir.ShotNo, hlNow && _hlLastShot is { } hc ? hc.No : 0, _fbT > 0 ? _fbId : hlNow && _hlLastShot is { } hc2 ? hc2.Subject : _dir.Target);
            pos = GuardMount(_liveMount, mkey, pos, subject, subjectSize, dt, SubjectHidden, _list.Where(k => k.Has && k.State < 6).Select(k => k.Pos).ToList(), out bool sw, out bool ex, statKind is "Celebrate" or "Winner" ? 35f : 180f, ActionPoints());
            if (sw) { NoteCut("mount-switch"); if (_mountLogs++ < 30) Log.Info("pop", $"mount switch kind={statKind} slot={_liveMount.Slot} subj=({subject.X:0.0},{subject.Y:0.0},{subject.Z:0.0})"); cut = true; _cutFlash = Math.Max(_cutFlash, 0.45f); _visBadSince = -1; }
            if (ex && NearestKartExcluding(subject, _fbT > 0 ? _fbId : _dir.Target) is { } alt) { NoteCut("mount-exhausted-fallback"); _fbId = alt.Id; _fbT = Math.Max(_fbT, 2.2f); _liveMount.Key = int.MinValue; cut = true; _cutFlash = 0.5f; _fbCount++; _visBadSince = -1; }
            pos = KeepInGlobe(pos);
        }
        else
        if (hasSubject) pos = ClearCamera(pos, subject + up * Mathf.Min(subjectSize * 0.6f, 1.6f));
        else pos.Y = Mathf.Max(pos.Y, _scene.HeightAt(pos.X, pos.Z) + 1.6f);
        if (!follow) pos = AvoidKarts(KeepInGlobe(pos), _list.Where(k => k.Has && k.State < 6).Select(k => k.Pos));
        if (hasSubject && !wide && statKind is not ("Celebrate" or "Winner" or "Intro"))
        {
            // another kart hiding the subject: orbit to a clear angle (PopView.Sight.cs)
            int sid = _fbT > 0 ? _fbId : hlNow && _hlLastShot is { } hsS ? hsS.Subject : NearestKart(subject)?.Id ?? -1;
            int oid = _fbT > 0 ? -1 : hlNow && _hlLastShot is { } hsO ? hsO.Other : _dir.Kind is PopShot.Duel or PopShot.Hunt && t2 is not null ? t2.Id : -1;
            LiveSight(dt, cut, sid, oid, ref pos, ref look, ref fov);
        }
        // shot limits (PopView.ShotLimit.cs): a mount lift or a clear spot over 40 degrees above the kart comes down onto the limit or steps back, and the
        // lens never fills the frame with one kart
        var slk = started ? SlSubject(hasSubject, wide, statKind, hlNow, subject) : null;
        float slMin = statKind is "Celebrate" or "Winner" ? 4.4f : ShotLimit.MinDistance;       // the winner's moment opens on the driver's face
        if (slk is not null) { pos = CapLens(statKind, pos, slk.Pos, false, slMin); fov = CapFov(statKind, fov, pos, look, slk.Pos, slk.Yaw); }

        if (follow && _camPlaced && !cut && (pos - _cPos).Length() > 6f) { cut = true; NoteCut($"auto-6m:{(pos - _cPos).Length():0}m/hl={_hl.Current?.No ?? -1}/last={_hlLastShot?.No ?? -1}/slot={_liveMount.Slot}/lift={_liveMount.Lift:0.0}"); _cutFlash = Math.Max(_cutFlash, 0.4f); }   // a rigid mount never moves 6 m in one frame: the shot re-targeted, so cut
        { bool carried = _cutCarry; _cutCarry = cut || !_camPlaced; cut |= carried; }   // a cut is held for two frames: a shot that re-targets one frame after its cut (fallback kart swap, highlight subject) is placed again instead of sliding
        // a kart in the air flies up through the picture (its camera point holds near the take-off height): the lens widens so it stays in, and the landing too
        bool airWide = false;
        if (hasSubject && Find(_fbT > 0 ? _fbId : _dbgTarget) is { } ak && PartyElephant.Game.Highlights.AirHold.DefaultFollow < 1f && ak.State == 2 && ak.Pos.Y - ak.CamPos.Y > 0.3f && statKind is not ("Celebrate" or "Winner" or "Intro"))
        { fov = Math.Max(fov, FrameKeep.Fov(pos, look, ak.Pos + up * 0.8f)); airWide = true; }
        if (cut || !_camPlaced) { _cPos = pos; _cLook = look; _cFov = fov; _camPlaced = true; _cPosV = _cLookV = Vector3.Zero; }
        else
        {
            if (NoStab) { _cPos = posRate <= 0 ? _cPos : posRate >= 40 ? pos : _cPos.Lerp(pos, Mg.Damp(posRate, dt)); _cLook = posRate >= 40 && lookRate >= 40 ? look : _cLook.Lerp(look, Mg.Damp(lookRate, dt)); }
            else
            {
                // critically damped springs: no velocity jump, no overshoot, high-frequency wobble of the targets is filtered out
                _cPos = posRate <= 0 ? _cPos : posRate >= 40 ? pos : SmoothDamp(_cPos, pos, ref _cPosV, Mathf.Clamp(1.05f / posRate, 0.09f, 0.7f), 40f, (float)dt);
                _cLook = posRate >= 40 && lookRate >= 40 ? look : SmoothDamp(_cLook, look, ref _cLookV, Mathf.Clamp(0.95f / lookRate, 0.07f, 0.5f), 80f, (float)dt);
            }
            _cFov = Mathf.Lerp(_cFov, fov, Mg.Damp(airWide && fov > _cFov ? 9 : 3, dt));
        }
        if (hasSubject)
        {
            var sp = subject + up * Mathf.Min(subjectSize * 0.6f, 1.6f);
            if (!follow) _cPos = AvoidKarts(KeepInGlobe(ClearCamera(_cPos, sp)), _list.Where(k => k.Has && k.State < 6).Select(k => k.Pos));
            if (!wide && !follow) _cPos = LimitElevation(_cPos, sp, 38);
        }
        if (!NoStab && !cut && !(hasSubject && !wide)) LimitPan(ref _cLook, _cPos, dt, 150f); else _prevFwdCam = Vector3.Zero;
        if (_santa is not null) _cPos = _santa.KeepOut(_cPos);      // never inside one of Santa's presents
        _cPos = _scene.KeepOutOfTree(_cPos);      // never inside the centre tree's branches
        var shake = ShakeOffset((_cPos - _cLook).Length(), _cFov);
        if (shake.Length() > 0.04f) shake = shake.Normalized() * 0.04f;   // a few cm at most
        if ((follow || !wide || statKind == "Overview") && !NoStab && statKind is not ("Celebrate" or "Winner" or "Intro")) StabiliseVertical(ref _cPos, ref _cLook, cut || !_placedBefore, dt); else { _pitchPrev = float.NaN; _camYPrev = float.NaN; }
        _cPos.Y = Mathf.Max(_cPos.Y, LensFloor(_cPos));       // the springs and the stabiliser never take the lens under the ground (PopView.Sight.cs)
        if (slk is not null) { _cPos = CapLens(statKind, _cPos, slk.Pos, true, slMin); _cFov = CapFov(statKind, _cFov, _cPos, _cLook, slk.Pos, slk.Yaw); }       // the safety net
        _cam.Fov = _cFov;
        _cam.LookAtFromPosition(_cPos, _cLook, up);
        _slLiveKart = slk?.Id ?? -1;
        if (slk is not null && !ReplayShown) ShotLimitSample(statKind, _cam, slk.Pos, slk.Yaw, true);
        else if (started && !ReplayShown) ShotLimitWide(statKind);
        if (AirCheck.On && !ReplayShown && Find(_dbgTarget) is { } airK) _airCheck.Sample("live", statKind, airK.Id, airK.Pos, airK.State == 2, _scene.HeightAt(airK.Pos.X, airK.Pos.Z), _cam, Hud2D.Size, Age);
        if (shake != Vector3.Zero) _cam.GlobalPosition += _cam.GlobalBasis * shake;
        if (ReplayShown) _cutWhy.Clear(); else JitterSample(statKind, dt, cut || !_placedBefore);
        FlushCuts(statKind);
        if (started && !Ended && !ReplayShown) WatchSubject(dt, hasSubject ? subject : NearestKart(_cLook)?.Pos ?? _cLook);
        _hud.CamLabel = Ended ? I18n.T("mgScenes.pop.cam.winner") : label;
        if (started && !ReplayShown) RecordCameraStats(statKind, hasSubject, subject, subjectSize, wide);
        if (hasSubject && !ReplayShown) { var pk = NearestKart(subject); ProbeSubject(subject, pk?.Yaw ?? 0, statKind); }
    }

    private float _popCamYaw;
    private float _fbT, _badT;
    private int _fbId = -1;
    private float _fbYaw; private bool _fbYawSet;

    private K? NearestKartExcluding(Vector3 p, int id) => _list.Where(k => k.Has && k.State < 6 && k.Balloons > 0 && k.Id != id).OrderBy(k => (k.Pos - p).LengthSquared()).FirstOrDefault();
    private K? NearestKart(Vector3 p) => _list.Where(k => k.Has && k.State < 6 && k.Balloons > 0).OrderBy(k => (k.Pos - p).LengthSquared()).FirstOrDefault();

    /// <summary>True when the point is in front of the main camera, well inside the frame and with a clear line of sight.</summary>
    private bool SubjectVisible(Vector3 p) => SubjectState(p) == 0;

    /// <summary>0 visible, 1 out of frame, 2 line of sight blocked.</summary>
    private int SubjectState(Vector3 p)
    {
        var s = Hud2D.Size;
        if (s.X < 10 || !_cam.IsInsideTree()) return 0;
        var sp = p + Vector3.Up * 1.2f;
        if (_cam.IsPositionBehind(sp)) return 1;
        var u = _cam.UnprojectPosition(sp);
        if (u.X < s.X * 0.04f || u.X > s.X * 0.96f || u.Y < s.Y * 0.06f || u.Y > s.Y * 0.94f) return 1;
        return LineOfSight(_cam.GlobalPosition, new Vector3(p.X, Mathf.Max(sp.Y, _scene.CameraSafeY(p.X, p.Z) - 0.6f), p.Z)) ? 0 : 2;
    }

    /// <summary>Per frame: a shot whose subject is hidden or out of frame for 0.3 s is replaced by a chase view of the nearest kart.</summary>
    private void WatchSubject(double dt, Vector3 subject)
    {
        if (_fbT > 0) return;
        int st = SubjectState(subject);
        // a blocked view is never a reason to cut: the occluder fades and the mount glides up (GuardMount); only a subject that has left the frame for a while is replaced
        if (Age < _fbCoolUntil) return;
        if (st != 1) { _badT = 0; return; }
        _badT += (float)dt;
        if (_badT < 1.2f) return;
        _badT = 0;
        if (NearestKart(subject) is not { } k) return;
        _fbId = k.Id; _fbT = 2.2f; _camPlaced = false; _cutFlash = 0.5f; _fbCoolUntil = Age + 7.0; NoteCut("fallback-start:offscreen");
        _fbCount++;
    }

    // ---- camera stability: springs, rate limit, jitter measurement
    private static readonly bool NoStab = System.Environment.GetEnvironmentVariable("POP_NOSTAB") == "1";
    private Vector3 _cPosV, _cLookV, _prevFwdCam = Vector3.Zero;

    /// <summary>Critically damped spring toward <paramref name="target"/> (no overshoot).</summary>
    private static Vector3 SmoothDamp(Vector3 cur, Vector3 target, ref Vector3 vel, float smoothTime, float maxSpeed, float dt)
    {
        float om = 2f / MathF.Max(0.0001f, smoothTime), x = om * dt;
        float e = 1f / (1f + x + 0.48f * x * x + 0.235f * x * x * x);
        var change = cur - target;
        float maxChange = maxSpeed * smoothTime;
        if (change.Length() > maxChange) change = change.Normalized() * maxChange;
        var t = cur - change;
        var temp = (vel + om * change) * dt;
        vel = (vel - om * temp) * e;
        var res = t + (change + temp) * e;
        if ((target - cur).Dot(res - target) > 0) { res = target; vel = Vector3.Zero; }
        return res;
    }

    /// <summary>Turns the aim no faster than <paramref name="maxDegPerSec"/> (a pan or tilt never whips).</summary>
    private void LimitPan(ref Vector3 look, Vector3 pos, double dt, float maxDegPerSec)
    {
        var nf = (look - pos);
        float dist = nf.Length();
        if (dist < 0.1f) return;
        nf /= dist;
        if (_prevFwdCam != Vector3.Zero)
        {
            float ang = _prevFwdCam.AngleTo(nf);
            float max = Mathf.DegToRad(maxDegPerSec) * (float)dt;
            if (ang > max && ang > 1e-4f) { nf = _prevFwdCam.Slerp(nf, max / ang).Normalized(); look = pos + nf * dist; }
        }
        _prevFwdCam = nf;
    }

    private sealed class JitterStat { public int N, Over; public double SumAng, SumY; public readonly List<float> Ang = new(), Y = new(), HfAng = new(), HfY = new(); public readonly List<float> PitchRate = new(), Vy = new(); public float MaxAng, MaxY, MaxRot, MaxMove; }
    private readonly Dictionary<string, JitterStat> _jit = new();
    private readonly AirCheck _airCheck = new("pop", 0.5f);
    private Vector3 _dbgRawPos, _dbgRawLook, _dbgPrevCorr; private int _dbgTarget, _dbgPrevTarget; private double _dbgShotAge; private int _jWorst;
    private readonly List<Vector3> _hfD = new(); private readonly List<float> _hfY = new();
    private string _jKind = ""; private int _jTgt, _jFb; private float _jMv1;
    private Vector3 _jF1, _jF2, _jP1; private float _jY1, _jY2; private int _jHist; private double _jDt1 = 1 / 60.0;

    /// <summary>Angular and vertical acceleration of the camera from three consecutive frames with their real frame times (deg/s^2 of the look direction, m/s^2 of the height): the high-frequency content of a shot. Cuts (a jump of more than 2.5 m or 25 degrees in a frame) are skipped.</summary>
    private void JitterSample(string kind, double dt, bool cut)
    {
        var fwd = -_cam.GlobalBasis.Z; var p = _cam.GlobalPosition; float y = p.Y;
        double d = Math.Max(1e-3, dt);
        bool rp = kind == "Replay"; if (kind != _jKind || (!rp && (_dbgTarget != _jTgt || (kind == "Fallback" ? _fbId : 0) != _jFb))) { cut = true; NoteCut($"change:{_jKind}->{kind}");  _jKind = kind; _jTgt = _dbgTarget; _jFb = kind == "Fallback" ? _fbId : 0; }
        if (_jHist >= 1 && !cut)
        {
            float rot = Mathf.RadToDeg(fwd.AngleTo(_jF1)), mv = (p - _jP1).Length();
            if (!_jit.TryGetValue(kind, out var ms)) _jit[kind] = ms = new JitterStat();
            ms.MaxRot = Math.Max(ms.MaxRot, rot); ms.MaxMove = Math.Max(ms.MaxMove, mv);
            float dmv = MathF.Abs(mv - _jMv1); _jMv1 = mv;
            { float pr = MathF.Abs(Mathf.RadToDeg(MathF.Asin(Mathf.Clamp(fwd.Y, -1f, 1f)) - MathF.Asin(Mathf.Clamp(_jF1.Y, -1f, 1f)))) / (float)d, vy = MathF.Abs(p.Y - _jP1.Y) / (float)d; if (!_jit.TryGetValue(kind, out var ps)) _jit[kind] = ps = new JitterStat(); if (ps.PitchRate.Count < 6000) { ps.PitchRate.Add(pr); ps.Vy.Add(vy); } if (pr > 40f && kind is not ("Celebrate" or "Winner" or "Intro") && _spikeLogs++ < 40) Log.Info("pop", $"camera pitch spike without cut: kind={kind} pitchRate={pr:0}deg/s camVy={vy:0.0}m/s dt={dt * 1000:0.0}ms"); }
            if ((rot > 20f || dmv > 1f) && _spikeLogs++ < 40) Log.Info("pop", $"camera spike without cut: kind={kind} rot={rot:0.0}deg move={mv:0.00}m dt={dt * 1000:0.0}ms target={_dbgTarget} mountSlot={_liveMount.Slot} fb={_fbT > 0} fbId={_fbId} fbT={_fbT:0.00} camPos=({p.X:0},{p.Y:0},{p.Z:0}) prevPos=({_jP1.X:0},{_jP1.Y:0},{_jP1.Z:0}) sinceCut={_cutFlash:0.00} pb={_placedBefore} cp={_camPlaced} jh={_jHist} lk={_jKind}");
        }
        bool jump = _jHist >= 1 && ((p - _jP1).Length() > 2.5f || fwd.AngleTo(_jF1) > Mathf.DegToRad(25));
        if (cut || jump) _jHist = 0;
        else if (_jHist >= 2)
        {
            double dtm = (d + _jDt1) * 0.5;
            var w1 = (_jF1 - _jF2) / (float)_jDt1; var w2 = (fwd - _jF1) / (float)d;
            float angAcc = Mathf.RadToDeg((w2 - w1).Length() / (float)dtm);
            float yAcc = MathF.Abs(((y - _jY1) / (float)d - (_jY1 - _jY2) / (float)_jDt1) / (float)dtm);
            if (angAcc > 1500 && _jWorst < 40 && !_jit.ContainsKey("x"))
            {
                var corr = _cPos - _dbgRawPos; float dc = (corr - _dbgPrevCorr).Length();
                _jWorst++;
                Log.Info("pop", $"jitter spike {kind}: angAcc={angAcc:0} dt={d * 1000:0.0}ms target={_dbgTarget} prevTarget={_dbgPrevTarget} shotAge={_dbgShotAge:0.00} corrChange={dc:0.00}m corr=({corr.X:0.0},{corr.Y:0.0},{corr.Z:0.0}) camMove={(p - _jP1).Length():0.00}m yawRate={(Find(_dbgTarget)?.YawRate ?? 0):0.00}");
            }
            if (!_jit.TryGetValue(kind, out var s)) _jit[kind] = s = new JitterStat();
            s.N++; s.SumAng += angAcc; s.SumY += yAcc; s.MaxAng = Math.Max(s.MaxAng, angAcc); s.MaxY = Math.Max(s.MaxY, yAcc);
            if (s.Ang.Count < 6000) { s.Ang.Add(angAcc); s.Y.Add(yAcc); }
        }
        // high-frequency wobble: fourth difference of the look direction and of the height (zero for any smooth motion; for white noise of amplitude e it is about 8.4 e)
        _hfD.Add(fwd); _hfY.Add(y); if (_hfD.Count > 5) { _hfD.RemoveAt(0); _hfY.RemoveAt(0); }
        if (cut || jump) { _hfD.Clear(); _hfY.Clear(); _hfD.Add(fwd); _hfY.Add(y); }
        else if (_hfD.Count == 5 && _jit.TryGetValue(kind, out var hs))
        {
            var d4 = _hfD[0] - 4 * _hfD[1] + 6 * _hfD[2] - 4 * _hfD[3] + _hfD[4];
            float d4y = _hfY[0] - 4 * _hfY[1] + 6 * _hfY[2] - 4 * _hfY[3] + _hfY[4];
            if (hs.HfAng.Count < 6000) { hs.HfAng.Add(Mathf.RadToDeg(d4.Length()) / 8.4f); hs.HfY.Add(MathF.Abs(d4y) / 8.4f * 100f); }
        }
        _jF2 = _jF1; _jF1 = fwd; _jY2 = _jY1; _jY1 = y; _jP1 = p; _jDt1 = d; _jHist = Math.Min(_jHist + 1, 2);
        _dbgPrevCorr = _cPos - _dbgRawPos; _dbgPrevTarget = _dbgTarget;
    }

    private string JitterReport() => string.Join(", ", _jit.OrderByDescending(x => x.Value.N).Select(x =>
    {
        var l = x.Value.Ang; l.Sort(); var yl = x.Value.Y; yl.Sort();
        float Q(List<float> v, float q) => v.Count > 0 ? v[Math.Min(v.Count - 1, (int)(v.Count * q))] : 0;
        var hl = x.Value.HfAng; hl.Sort(); var hy = x.Value.HfY; hy.Sort();
        var pl = x.Value.PitchRate; pl.Sort(); var vl = x.Value.Vy; vl.Sort();
        return $"{x.Key} pitch rate p95 {Q(pl, 0.95f):0.0}/max {(pl.Count > 0 ? pl[^1] : 0):0} deg/s, cam vy p95 {Q(vl, 0.95f):0.00}/max {(vl.Count > 0 ? vl[^1] : 0):0.0} m/s; wobble look p50 {Q(hl, 0.5f):0.000}/p95 {Q(hl, 0.95f):0.00} deg, height p50 {Q(hy, 0.5f):0.0}/p95 {Q(hy, 0.95f):0.0} cm (2nd diff look p95 {Q(l, 0.95f):0} deg/s2) max step {x.Value.MaxRot:0.0} deg / {x.Value.MaxMove:0.00} m ({x.Value.N})";
    }));
    private double _fbCoolUntil; private int _fbCount, _mountLogs, _spikeLogs; private bool _placedBefore = true, _cutCarry;

    // ---- pixel-true subject visibility (offscreen ID pass, see PopVisProbe)
    private PopVisProbe? _probe;
    private Vector3 _probePos; private float _probeYaw; private string _probeKind = ""; private bool _probeOn;
    private double _visBadSince = -1;
    private int _visN, _visOk, _visFrame, _lowShots;
    private readonly Dictionary<string, (int N, int Ok)> _visKind = new();
    private float _visMin = 1f;

    /// <summary>Screenshots of hidden-subject moments are a development aid (<c>--dev</c>; <c>--pop-hidden-shots=0</c> turns them off): each one is a
    /// synchronous read of the whole frame from the GPU, and an installed game must not write into a source folder.</summary>
    private static bool HiddenShots => Args.Dev && Args.Value("pop-hidden-shots") != "0";

    private void ProbeSubject(Vector3 pos, float yaw, string kind) { _probePos = pos; _probeYaw = yaw; _probeKind = kind; _probeOn = true; }

    private void ProbeTick()
    {
        if (_probe is null || Practice) return;
        if (_probe.Poll() && _probeOn)
        {
            if (_probe.InFrame)
            {
                bool ok = _probe.Fraction >= 0.6f;
                _visN++; if (ok) _visOk++;
                _visMin = Math.Min(_visMin, _probe.Fraction);
                _visKind.TryGetValue(_probeKind, out var vk); _visKind[_probeKind] = (vk.N + 1, vk.Ok + (ok ? 1 : 0));
                SightProbe(_probe.Fraction);
                if (!ok && _probe.Fraction < 0.25f && _lowShots < 8) { _lowShots++; Log.Info("pop", $"hidden subject: kind={_probeKind} vis={_probe.Fraction:0.00} cam=({_cam.GlobalPosition.X:0.0},{_cam.GlobalPosition.Y:0.0},{_cam.GlobalPosition.Z:0.0}) subj=({_probePos.X:0.0},{_probePos.Y:0.0},{_probePos.Z:0.0}) replay={ReplayShown}"); if (HiddenShots) TakeShot($"hidden{_lowShots}_{_probeKind}", false); }
                if (ok) _visBadSince = -1; else if (_visBadSince < 0) _visBadSince = Age;
            }
        }
        if (_probeOn && ++_visFrame % 10 == 0) _probe.Request(_cam, _probePos, _probeYaw);
        _probeOn = false;
    }

    /// <summary>The subject is mostly hidden behind something (less than 60% visible for 0.3 s).</summary>
    private bool SubjectHidden => _visBadSince >= 0 && Age - _visBadSince > 0.3;
    private int _occLogs;

    /// <summary>Keeps the camera inside the dome (the glass would block it) and above the ground.</summary>
    private Vector3 KeepInGlobe(Vector3 p)
    {
        float R = _scene.Radius;
        var h = new Vector2(p.X, p.Z);
        float lim = R * 0.98f;
        if (h.Length() > lim) { h = h.Normalized() * lim; p.X = h.X; p.Z = h.Y; }
        float lo = _scene.HeightAt(p.X, p.Z) + 1.3f;
        p.Y = Mathf.Clamp(p.Y, lo, Mathf.Max(lo, Mathf.Min(Mathf.Max(30, R * 0.8f), _scene.CeilingAt(p.X, p.Z) - 2.0f)));
        return p;
    }

    /// <summary>Pushes a camera that is closer than <paramref name="min"/> to its subject out to that distance (a kart must not fill the frame).</summary>
    private static Vector3 LimitMin(Vector3 pos, Vector3 subject, float min)
    {
        var d = pos - subject;
        float l = d.Length();
        if (l >= min) return pos;
        return subject + (l < 0.05f ? new Vector3(0, 0.4f, 1).Normalized() : d / l) * min;
    }

    /// <summary>Keeps a shot from looking steeply down on its subject (a balloon in the lens, a kart seen from straight above).</summary>
    private static Vector3 LimitElevation(Vector3 pos, Vector3 subject, float maxDeg)
    {
        var d = pos - subject;
        float len = d.Length();
        if (len < 0.1f) return pos;
        var h = new Vector3(d.X, 0, d.Z);
        float el = Mathf.Asin(Mathf.Clamp(d.Y / len, -1, 1));
        float max = Mathf.DegToRad(maxDeg);
        if (el <= max) return pos;
        h = h.Length() < 0.05f ? new Vector3(0, 0, 1) : h.Normalized();
        return subject + (h * Mathf.Cos(max) + Vector3.Up * Mathf.Sin(max)) * len;
    }

    /// <summary>Keeps the aim point within <paramref name="max"/> metres of the subject, so the subject stays near the middle of the frame.</summary>
    private static Vector3 ClampLook(Vector3 look, Vector3 subject, float max)
    {
        var d = look - subject;
        return d.Length() > max ? subject + d.Normalized() * max : look;
    }

    /// <summary>Pulls a camera that is further than <paramref name="max"/> from its subject in to that distance (keeps the subject big in frame).</summary>
    private static Vector3 LimitDist(Vector3 pos, Vector3 subject, float max)
    {
        var d = pos - subject;
        return d.Length() > max ? subject + d.Normalized() * max : pos;
    }

    /// <summary>Keeps the camera out of the balloon bunches (about 4 m above a kart) and clear of the karts themselves, so a shot never ends inside a latex balloon.</summary>
    private static Vector3 AvoidKarts(Vector3 pos, IEnumerable<Vector3> karts)
    {
        foreach (var kp in karts)
        {
            var d = new Vector3(pos.X - kp.X, 0, pos.Z - kp.Z);
            float h = d.Length();
            if (h < 3.4f && pos.Y > kp.Y - 0.3f && pos.Y < kp.Y + 5.2f)
            {
                if (h < 0.05f) d = new Vector3(0, 0, 1); else d /= h;
                pos.X = kp.X + d.X * 3.4f; pos.Z = kp.Z + d.Z * 3.4f;
            }
        }
        return pos;
    }

    // ------------------------------------------------------------------ occlusion

    /// <summary>True when nothing in the terrain or the big props stands between <paramref name="cam"/> and <paramref name="target"/>.</summary>
    private bool LineOfSight(Vector3 cam, Vector3 target) => _scene.LineClear(cam, target);

    /// <summary>Pushes a camera out of terrain and in front of terrain that hides the subject: up first, then closer to the subject.</summary>
    private Vector3 ClearCamera(Vector3 pos, Vector3 subject)
    {
        subject.Y = Mathf.Max(subject.Y, Mathf.Max(_scene.HeightAt(subject.X, subject.Z) + 0.6f, _scene.CameraSafeY(subject.X, subject.Z) - 0.6f));   // a falling kart is filmed from above the floor
        pos = _scene.PushOut(pos, subject, 0.8f);
        pos.Y = Mathf.Max(pos.Y, _scene.CameraSafeY(pos.X, pos.Z));
        for (int i = 0; i < 7 && !LineOfSight(pos, subject); i++)
        {
            pos = pos.Lerp(subject, 0.16f);
            pos.Y += 0.9f;
            pos.Y = Mathf.Max(pos.Y, _scene.HeightAt(pos.X, pos.Z) + 1.4f);
        }
        if (!LineOfSight(pos, subject) || !_scene.ConeClear(pos, subject, 0.9f))
        {
            // still blocked: try a ring of spots around the subject and take the clear one nearest to the wanted position
            Vector3? best = null; float bd = float.MaxValue;
            foreach (float r in new[] { 6.5f, 9f })
            for (int a = 0; a < 10; a++)
            {
                float ang = a * Mathf.Tau / 10;
                var c = subject + new Vector3(Mathf.Sin(ang) * r, r * 0.55f, Mathf.Cos(ang) * r);
                c = _scene.PushOut(c, subject, 0.8f);
                if (!LineOfSight(c, subject) || !_scene.ConeClear(c, subject, 0.9f)) continue;
                float d = (c - pos).LengthSquared();
                if (d < bd) { bd = d; best = c; }
            }
            if (best is { } b) pos = b;
        }
        return pos;
    }

    // ------------------------------------------------------------------ statistics

    private void RecordCameraStats(string kind, bool hasSubject, Vector3 subject, float size, bool wide)
    {
        _statFrames++;
        if (wide) _statWide++;
        if (!hasSubject || !_cam.IsInsideTree()) return;
        if (_cam.IsPositionBehind(subject)) { return; }
        var a = _cam.UnprojectPosition(subject);
        var b = _cam.UnprojectPosition(subject + Vector3.Up * size);
        float vh = Hud2D.Size.Y > 1 ? Hud2D.Size.Y : 1080;
        float frac = Mathf.Abs(a.Y - b.Y) / vh;
        bool occ = !LineOfSight(_cam.GlobalPosition, new Vector3(subject.X, Mathf.Max(subject.Y + 1.2f, _scene.CameraSafeY(subject.X, subject.Z) - 0.6f), subject.Z));
        _statSubjectFrames++;
        if (occ && _occLogs++ < 12) Log.Info("pop", $"occluded: shot={kind} cam=({_cam.GlobalPosition.X:0.0},{_cam.GlobalPosition.Y:0.0},{_cam.GlobalPosition.Z:0.0}) subj=({subject.X:0.0},{subject.Y:0.0},{subject.Z:0.0}) ground={_scene.HeightAt(subject.X, subject.Z):0.0} replay={ReplayShown}");
        if (frac < 0.08f) _statUnder8++;
        if (occ) _statOccluded++;
        if (!_shotStats.TryGetValue(kind, out var s)) _shotStats[kind] = s = new ShotStat();
        s.Frames++; s.SumFrac += frac; s.Seconds += 1 / 60.0; if (frac < 0.08f) s.Under8++; if (occ) s.Occluded++;
        if (Age - _lastStatLog > 30 && !Practice) { _lastStatLog = Age; LogCameraStats(); }
    }

    private void LogCameraStats()
    {
        if (_statFrames == 0) return;
        string per = string.Join(", ", _shotStats.OrderByDescending(x => x.Value.Frames).Select(x => $"{x.Key} {x.Value.SumFrac / Math.Max(1, x.Value.Frames) * 100:0}% ({x.Value.Frames}, <8%: {x.Value.Under8 * 100 / Math.Max(1, x.Value.Frames)}%, occ: {x.Value.Occluded * 100 / Math.Max(1, x.Value.Frames)}%)"));
        Log.Info("pop", $"camera stats: fallbacks={_fbCount} frames={_statFrames} wide={_statWide * 100.0 / _statFrames:0.0}% subjectFrames={_statSubjectFrames} " +
            $"subject<8%={_statUnder8 * 100.0 / Math.Max(1, _statSubjectFrames):0.0}% occluded={_statOccluded * 100.0 / Math.Max(1, _statSubjectFrames):0.00}% | avg subject height per shot: {per}");
        LogSnowDiag();
        Log.Info("pop", "camera cuts: " + CutReport());
        Log.Info("pop", YReport());
        Log.Info("pop", "camera jitter (second difference): " + JitterReport() + (SpinTest ? $" [spin test frames: {_spinFrames}]" : ""));
        Log.Info("pop", $"subject visibility (offscreen ID pass): probes={_visN} visible>=60%={_visOk * 100.0 / Math.Max(1, _visN):0.0}% min={_visMin:0.00} | " + string.Join(", ", _visKind.OrderByDescending(x => x.Value.N).Select(x => $"{x.Key} {x.Value.Ok * 100 / Math.Max(1, x.Value.N)}% ({x.Value.N})")));
        Log.Info("pop", SightReport());
    }

    // ------------------------------------------------------------------ split screen

    private void SplitCameras(double dt)
    {
        var up = Vector3.Up;
        foreach (var c in _cells)
        {
            var k = c.Kart;
            if (!k.Has) continue;
            c.Yaw = k.CamYaw;
            var fw = new Vector3(Mathf.Sin(c.Yaw), 0, -Mathf.Cos(c.Yaw));
            c.BaseY = !c.Placed || float.IsNaN(c.BaseY) ? k.CamPos.Y : k.CamPos.Y;
            var kp = new Vector3(k.CamPos.X, c.BaseY, k.CamPos.Z);
            var wantPos = kp - fw * 7.4f + up * 3.3f;       // rigidly mounted at a fixed distance: the kart stays pinned in the picture
            var wantLook = kp + fw * 6.5f + up * 1.2f;
            bool fall = k.State is 3 or 4;
            if (fall) { wantPos = c.Placed ? c.Pos : wantPos; wantLook = k.Pos + up * 0.6f; }
            if (!c.Placed) { c.Pos = wantPos; c.Look = wantLook; c.Placed = true; }
            else if (fall) { c.Pos = c.Pos.Lerp(wantPos, Mg.Damp(1.5f, dt)); c.Look = c.Look.Lerp(wantLook, Mg.Damp(10, dt)); }
            else if (c.Recover > 0) { c.Recover = Math.Max(0, c.Recover - (float)dt); c.Pos = c.Pos.Lerp(wantPos, Mg.Damp(6f, dt)); c.Look = c.Look.Lerp(wantLook, Mg.Damp(8, dt)); }
            else { c.Pos = wantPos; c.Look = wantLook; }
            if (fall) c.Recover = 0.8f;       // after a fall the camera glides back onto its mount instead of snapping
            var p = ClearCamera(c.Pos, k.Pos + up * 1.2f);
            c.Cam.Fov = 62 + Mathf.Clamp(k.Speed - 18, 0, 14) * 0.5f + (k.Boost ? 5 : 0);
            c.Cam.LookAtFromPosition(_scene.KeepOutOfTree(KeepInGlobe(_santa?.KeepOut(p) ?? p)), c.Look, up);
            var h = c.Hud;
            h.Balloons = k.Balloons; h.Pops = k.Pops; h.Alive = _cur?.Al ?? 0; h.State = k.State; h.Place = k.Place; h.Left = _cur?.Left ?? 0; h.Sk = _cur?.Sk ?? 0;
            h.Paint = k.Paint; h.Talent = k.B.Tal; h.TalentCd = k.B.Tc;
            h.ZoneWarn = _cur is { } cf && cf.Zt >= 0 && cf.Zt < 8 ? 1 - cf.Zt / 8f : -1;
        }
    }
}

