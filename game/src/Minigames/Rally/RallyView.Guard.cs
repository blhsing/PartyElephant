using System.Linq;
using System;
using PartyElephant.Game.Rally;
using Godot;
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

    private (Vector3 Pos, Vector3 Look, float Fov)? GuardRigPose(K s)
    {
        var up = Vector3.Up;
        var fw = new Vector3(Mathf.Sin(s.Yaw), 0, -Mathf.Cos(s.Yaw));
        float sp = Math.Min(s.Speed, 40f);
        return _guardRig == 0
            ? (s.Pos - fw * (6.5f + sp * 0.04f) + up * 2.5f, s.Pos + fw * 5f + up * 0.8f, 55f)
            : (s.Pos - fw * 9f + up * 15f, s.Pos + fw * 4f, 50f);
    }

    /// <summary>The subject the picture is about right now (the highlight shot's, else the director's).</summary>
    private K? GuardSubject(bool hlNow) => hlNow && _hl.Current is { } hs ? Find(hs.Subject) : _dir.Kind == ShotKind.Overview ? OverviewLeader() ?? Find(_dir.Target) : Find(_dir.Target);

    /// <summary>The race leader on the road (the subject of the helicopter overview).</summary>
    private K? OverviewLeader() => _list.Where(k => k.Has && k.State != 6).OrderBy(k => k.Place).FirstOrDefault();

    /// <summary>While a guard hold is running, replaces the director's pose by the chase or helicopter rig.</summary>
    private void GuardOverride(bool hlNow, ref Vector3 pos, ref Vector3 look, ref float fov, ref float posRate, ref float lookRate, ref string label, ref bool cut)
    {
        _guardForced = false;
        if (_guardHoldLeft <= 0 || _split) return;
        var s = GuardSubject(hlNow);
        if (s is null || GuardRigPose(s) is not { } g) return;
        (pos, look, fov) = g;
        posRate = 40f; lookRate = 40f;                       // glued to the kart: a smoothed follow lags a fast kart out of frame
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
        for (int i = 1; i < 12; i++)
        {
            var p = c.Lerp(target, i / 12f);
            if (p.Y < _scene!.Terrain.Height(p.X, p.Z) - 0.25f) { _guardWhy = "ground"; return false; }
        }
        var ab = new Vector2(target.X - c.X, target.Z - c.Z);
        float l2 = ab.LengthSquared();
        if (l2 > 4)
            foreach (var (pos, r, h) in _scene!.Occluders)
            {
                float dx = pos.X - c.X, dz = pos.Z - c.Z;
                float u = (dx * ab.X + dz * ab.Y) / l2;
                if (u < 0.04f || u > 0.97f) continue;
                float ex = c.X + ab.X * u - pos.X, ez = c.Z + ab.Y * u - pos.Z;
                if (ex * ex + ez * ez > r * r * 0.5f) continue;
                float y = c.Y + (target.Y - c.Y) * u;
                if (y < pos.Y + h && y > pos.Y - 0.2f) { _guardWhy = "prop"; return false; }
            }
        return true;
    }

    /// <summary>After the camera is placed: measures the frame, counts the statistics and arms a guard hold when a shot has failed for too long.</summary>
    private void GuardEvaluate(double dt, bool hlNow, bool started)
    {
        if (_split || _scene is null || !started || Ended || _dir.Kind == ShotKind.Grid) return;
        string kind = _guardForced ? "Guard." + (_guardRig == 0 ? "Chase" : "Heli") : hlNow && _hl.Current is { } hk ? "HL." + hk.Rig : "Dir." + _dir.Kind;
        int shotNo = hlNow && _hl.Current is { } h2 ? 1000 + h2.No : _dir.ShotNo;
        if (shotNo != _guardShotNo || kind != _guardKey) { _guardShotNo = shotNo; if (!_guardForced) { _guardShotAge = 0; _guardFail = 0; } }
        _guardKey = kind;
        _guardShotAge += (float)dt;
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
            Log.Info("rally", "guard: subject visible on air " + string.Join(", ", System.Linq.Enumerable.Select(_guardStats, kv => $"{kv.Key} {100.0 * kv.Value.Ok / Math.Max(1, kv.Value.Frames):0.0}% of {kv.Value.Frames} fr ({kv.Value.Trips} trips)")) + "; failures: " + string.Join(", ", System.Linq.Enumerable.Select(_guardWhyCount, kv => $"{kv.Key}={kv.Value}")));
        }
    }
}
