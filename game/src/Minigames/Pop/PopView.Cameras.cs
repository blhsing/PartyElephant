using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Core;
using PartyElephant.Core.Minigames;
using PartyElephant.Game.Pop;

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
    private float _cFov = 55, _cutFlash, _camYaw = float.NaN;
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
        bool cut = _dir.Cut;
        if (cut) { _cutFlash = 0.7f; _camYaw = float.NaN; }
        var up = Vector3.Up;
        Vector3 pos = _cPos, look = _cLook;
        float fov = 55, posRate = 4, lookRate = 6;
        var t1 = Find(_dir.Target); var t2 = Find(_dir.Target2);
        var anchor = V3(_dir.Anchor);
        float R = _scene.Radius;
        string label = "";
        string statKind = _dir.Kind.ToString();
        Vector3 subject = Vector3.Zero; bool hasSubject = false; float subjectSize = KartHeight; bool wide = false;
        bool hlNow = HlLivePose(dt, ref pos, ref look, ref fov, ref posRate, ref lookRate, ref label, ref cut);
        if (_hlWas && !hlNow && _dir.Target != _hlLastSubject) cut = true;
        if (cut && !_dir.Cut) { _cutFlash = 0.7f; _camYaw = float.NaN; }
        _hlWas = hlNow; if (hlNow && _hl.Current is { } hs) _hlLastSubject = hs.Subject;
        if (hlNow)
        {
            statKind = "Highlight";
            if (_hl.Current is { } cs && Find(cs.Subject) is { } hk) { subject = hk.Pos; hasSubject = true; }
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
            case PopShot.Hunt when t1 is not null:
            case PopShot.Gremlin when t1 is not null:
            {
                var other = t2;
                _camYaw = float.IsNaN(_camYaw) ? t1.Yaw : Mathf.LerpAngle(_camYaw, t1.Yaw, Mg.Damp(2.6f, dt));
                if (other is not null)
                {
                    var mid = (t1.Pos + other.Pos) / 2;
                    float gap = (t1.Pos - other.Pos).Length();
                    pos = FramePos(mid + up * 1.0f, gap, _camYaw + Mathf.Pi, 0.42f, 56, 0.62f, 9f, 34, out _);
                    look = mid + up * 1.0f;
                    subject = mid; subjectSize = KartHeight;
                }
                else
                {
                    pos = FramePos(t1.Pos + up * 1.0f, 0, _camYaw + Mathf.Pi, 0.36f, 58, 0.5f, 8.5f, 20, out _);
                    look = t1.Pos + t1.Fwd * 4 + up * 1.0f;
                    subject = t1.Pos;
                }
                hasSubject = true;
                fov = 56; posRate = 5.5f; lookRate = 8;
                label = I18n.T(_dir.Kind == PopShot.Hunt ? "mgScenes.pop.cam.hunt" : "mgScenes.pop.cam.gremlin");
                break;
            }
            case PopShot.Duel when t1 is not null && t2 is not null:
            {
                var mid = (t1.Pos + t2.Pos) / 2;
                float gap = (t1.Pos - t2.Pos).Length();
                float side = _dir.ShotNo % 2 == 0 ? 1 : -1;
                float yaw = YawFromTo(t1.Pos, t2.Pos) + Mathf.Pi / 2 * side + 0.35f * side;
                pos = FramePos(mid + up * 1.5f, gap, yaw, 0.3f, 54, 0.62f, 9.5f, 30, out _);
                look = mid + up * 1.7f;
                subject = mid; hasSubject = true;
                fov = 54; posRate = 4.5f; lookRate = 7;
                label = I18n.T("mgScenes.pop.cam.duel");
                break;
            }
            case PopShot.ItemCam when t1 is not null:
            {
                _camYaw = float.IsNaN(_camYaw) ? t1.Yaw : Mathf.LerpAngle(_camYaw, t1.Yaw, Mg.Damp(5f, dt));
                var fw = new Vector3(Mathf.Sin(_camYaw), 0, -Mathf.Cos(_camYaw));
                pos = t1.Pos - fw * 5.2f + Right(fw) * 2.0f + up * 2.5f;
                look = t1.Pos + fw * 13 + up * 1.2f;
                subject = t1.Pos; hasSubject = true;
                fov = 62; posRate = 8; lookRate = 12;
                label = I18n.T("mgScenes.pop.cam.item");
                break;
            }
            case PopShot.PopCam when t1 is not null:
            {
                float side = _dir.ShotNo % 2 == 0 ? 1 : -1;
                float yaw = t1.Yaw + (2.3f * side);
                if (cut) _popCamYaw = yaw;
                _popCamYaw = Mathf.LerpAngle(_popCamYaw, yaw + (float)_dir.ShotAge * 0.35f * side, Mg.Damp(3, dt));
                pos = FramePos(t1.Pos + up * 1.9f, 0, _popCamYaw, 0.22f, 48, 0.5f, 6.6f, 12, out _);
                look = t1.Pos + up * 2.1f;
                subject = t1.Pos + up * 1.2f; hasSubject = true; subjectSize = 3.2f;
                fov = 48; posRate = 6; lookRate = 9;
                label = I18n.T("mgScenes.pop.cam.pop");
                break;
            }
            case PopShot.KnockOut when t1 is not null:
            {
                float ang = (float)_dir.ShotAge * 0.6f + 1.2f;
                pos = FramePos(t1.Pos + up * 1.2f, 0, ang, 0.3f, 50, 0.5f, 7.5f, 14, out _);
                look = t1.Pos + up * 1.3f;
                subject = t1.Pos; hasSubject = true;
                fov = 50; posRate = 4; lookRate = 8;
                label = I18n.T("mgScenes.pop.cam.knockout");
                break;
            }
            case PopShot.LastStand:
            {
                var live = _list.Where(k => k.Has && k.Balloons > 0 && k.State < 5).ToList();
                if (live.Count == 0) goto default;
                var c = Vector3.Zero; foreach (var k in live) c += k.Pos; c /= live.Count;
                float span = live.Max(k => (k.Pos - c).Length()) * 2;
                pos = FramePos(c + up * 1f, span, (float)Age * 0.12f + 0.8f, 0.5f, 56, 0.66f, 14f, 48, out _);
                look = c + up * 1.2f;
                subject = c; hasSubject = true; wide = span > 40;
                fov = 56; posRate = 2.8f; lookRate = 4.5f;
                label = I18n.T("mgScenes.pop.cam.lastStand");
                break;
            }
            case PopShot.Closing:
            {
                var dirOut = new Vector3(anchor.X, 0, anchor.Z); if (dirOut.Length() < 1) dirOut = new Vector3(0, 0, 1); dirOut = dirOut.Normalized();
                var edge = anchor.Length() > 1 ? new Vector3(anchor.X, 0, anchor.Z) : dirOut * Mathf.Max(10, f.Zr);
                pos = edge - dirOut * 16 + Right(dirOut) * 7 + up * 8.5f;
                look = edge + dirOut * 2 + up * 0.5f;
                if (t1 is not null) { look = t1.Pos + up; subject = t1.Pos; hasSubject = true; pos = t1.Pos - dirOut * 12 + Right(dirOut) * 4 + up * 6f; }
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
            case PopShot.Winner:
            {
                var w = Find(_winnerId) ?? t1 ?? _list.OrderBy(k => k.Place).First();
                float ang = (float)EndAge * 0.5f + 0.6f;
                pos = FramePos(w.Pos + up * 1.8f, 0, ang, 0.28f, 50, 0.5f, 7.2f, 12, out _);
                look = w.Pos + up * 2.0f;
                subject = w.Pos; hasSubject = true; subjectSize = 3f;
                fov = 50; posRate = 3.5f; lookRate = 7;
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
            pos = fk.Pos - fk.Fwd * 7.5f + up * 3.4f; look = fk.Pos + fk.Fwd * 3f + up * 1.4f;
            subject = fk.Pos; hasSubject = true; subjectSize = KartHeight; wide = false; fov = 56; posRate = 10; lookRate = 12; statKind = "Fallback"; hlNow = false;
        }
        // clearance: never inside terrain or props, never blocked
        if (hasSubject && !wide) { pos = LimitElevation(LimitMin(LimitDist(pos, subject + up * 1.0f, 9.5f), subject + up * 1.0f, 5.2f), subject + up * 1.0f, 38); look = ClampLook(look, subject + up * 1.0f, 3.2f); }
        float subjY = hasSubject ? subject.Y : 0;
        if (hasSubject) pos = ClearCamera(pos, subject + up * Mathf.Min(subjectSize * 0.6f, 1.6f));
        else pos.Y = Mathf.Max(pos.Y, _scene.HeightAt(pos.X, pos.Z) + 1.6f);
        pos = AvoidKarts(KeepInGlobe(pos), _list.Where(k => k.Has && k.State < 6).Select(k => k.Pos));

        if (cut || !_camPlaced) { _cPos = pos; _cLook = look; _cFov = fov; _camPlaced = true; }
        else
        {
            _cPos = posRate <= 0 ? _cPos : posRate >= 40 ? pos : _cPos.Lerp(pos, Mg.Damp(posRate, dt));
            _cLook = posRate >= 40 && lookRate >= 40 ? look : _cLook.Lerp(look, Mg.Damp(lookRate, dt));
            _cFov = Mathf.Lerp(_cFov, fov, Mg.Damp(3, dt));
        }
        if (hasSubject)
        {
            var sp = subject + up * Mathf.Min(subjectSize * 0.6f, 1.6f);
            _cPos = AvoidKarts(KeepInGlobe(ClearCamera(_cPos, sp)), _list.Where(k => k.Has && k.State < 6).Select(k => k.Pos));
            if (!wide) _cPos = LimitElevation(_cPos, sp, 42);
        }
        var shake = ShakeOffset((_cPos - _cLook).Length(), _cFov);
        _cam.Fov = _cFov;
        _cam.LookAtFromPosition(_cPos, _cLook, up);
        if (shake != Vector3.Zero) _cam.GlobalPosition += _cam.GlobalBasis * shake;
        if (started && !Ended && !ReplayShown) WatchSubject(dt, hasSubject ? subject : NearestKart(_cLook)?.Pos ?? _cLook);
        _hud.CamLabel = Ended ? I18n.T("mgScenes.pop.cam.winner") : label;
        if (started && !ReplayShown) RecordCameraStats(statKind, hasSubject, subject, subjectSize, wide);
    }

    private float _popCamYaw;
    private float _fbT, _badT;
    private int _fbId = -1;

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
        if (st == 0) { _badT = 0; return; }
        _badT += (float)dt;
        if (_badT < (st == 1 ? 0.3f : 0.9f)) return;
        _badT = 0;
        if (NearestKart(subject) is not { } k) return;
        _fbId = k.Id; _fbT = 2.2f; _camPlaced = false; _cutFlash = 0.5f;
        _fbCount++;
    }
    private int _fbCount;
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
    }

    // ------------------------------------------------------------------ split screen

    private void SplitCameras(double dt)
    {
        var up = Vector3.Up;
        foreach (var c in _cells)
        {
            var k = c.Kart;
            if (!k.Has) continue;
            c.Yaw = !c.Placed ? k.Yaw : Mathf.LerpAngle(c.Yaw, k.Yaw, Mg.Damp(4.2f, dt));
            var fw = new Vector3(Mathf.Sin(c.Yaw), 0, -Mathf.Cos(c.Yaw));
            float d = 7.4f + k.Speed * 0.05f;
            var wantPos = k.Pos - fw * d + up * (3.3f + k.Speed * 0.01f);
            var wantLook = k.Pos + fw * 6.5f + up * 1.2f;
            bool fall = k.State is 3 or 4;
            if (fall) { wantPos = c.Placed ? c.Pos : wantPos; wantLook = k.Pos + up * 0.6f; }
            if (!c.Placed) { c.Pos = wantPos; c.Look = wantLook; c.Placed = true; }
            else { c.Pos = c.Pos.Lerp(wantPos, Mg.Damp(fall ? 1.5f : 9f, dt)); c.Look = c.Look.Lerp(wantLook, Mg.Damp(10, dt)); }
            var p = ClearCamera(LimitElevation(c.Pos, k.Pos + up * 1.2f, 32), k.Pos + up * 1.2f);
            p = LimitElevation(p, k.Pos + up * 1.2f, 34);
            c.Cam.Fov = 62 + Mathf.Clamp(k.Speed - 18, 0, 14) * 0.5f + (k.Boost ? 5 : 0);
            c.Cam.LookAtFromPosition(KeepInGlobe(p), c.Look, up);
            var h = c.Hud;
            h.Balloons = k.Balloons; h.Pops = k.Pops; h.Alive = _cur?.Al ?? 0; h.State = k.State; h.Place = k.Place; h.Left = _cur?.Left ?? 0; h.Sk = _cur?.Sk ?? 0;
            h.ZoneWarn = _cur is { } cf && cf.Zt >= 0 && cf.Zt < 8 ? 1 - cf.Zt / 8f : -1;
        }
    }
}

