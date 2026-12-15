using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Game.Highlights;
using PartyElephant.Game.Rally;
using SNum = System.Numerics;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Subject in view (docs/BROADCAST_HIGHLIGHTS.md): the replay camera and the live subject shots choose their angle so that no other kart hides the subject
/// (<see cref="SightPicker"/>, shared with Jingle Pop). Karts are never faded; only scenery turns semi-transparent (<see cref="RallyFade"/>), and what
/// cannot fade (hills, landmarks, a road deck) counts as a blocker through <see cref="ViewClear"/> and <see cref="RoadLineClear"/>.
/// Lens floor: no lens (live, replay, inset, the picker's angles) is ever under or inside the road or the terrain: <see cref="RoadFloor"/> keeps it
/// <see cref="LensClear"/> over every road piece under it (main loop and shortcuts, banking and ramps included; under a bridge deck only with headroom),
/// and <see cref="LensCheck"/> counts and pictures any frame whose lens is less than 0.3 m over the surface.
/// Dev switches: <c>--sight-off</c> (the rig's pose only, to compare), <c>--sight-shots=DIR</c> (a picture of the replay every
/// <c>--sight-every</c> s, default 0.6, named with the share of the subject other karts hide), <c>--sight-stats</c> (log the counts every 20 s).
/// </summary>
public partial class RallyView
{
    private static readonly bool SightOff = Args.Has("sight-off");
    private readonly SightPicker _repSight = new() { Enabled = !SightOff }, _liveSight = new() { Enabled = !SightOff };
    private readonly List<SightKart> _sightKarts = new(), _sightAhead = new();
    private HlKartState[] _sightAheadState = [];
    private int _sightCuts;
    private int _sightRepBase, _sightRepN, _sightRepBlocked, _sightRepOtherN, _sightRepOtherBlocked, _sightLiveN, _sightLiveBlocked, _sightShotNo;
    private int _lensN, _lensUnder, _lensShots;
    private float _lensMin = float.MaxValue;
    private double _sightShotAt, _sightLogAt;
    private bool _sightFinalLog;
    private static readonly string? SightShotDir = Args.Value("sight-shots");
    private static readonly double SightEvery = Args.Seconds("sight-every") ?? 0.6;
    /// <summary>Seconds of look-ahead for the picker (real time).</summary>
    private const float SightLead = 0.35f;
    /// <summary>The least a lens stays over the road under it (m).</summary>
    private const float LensClear = 1.0f;

    private static SightKart SightOf(int id, Vector3 pos, float yaw) => new(id, new SNum.Vector3(pos.X, pos.Y, pos.Z), yaw);
    private static SightKart SightOf(HlKartState s) => new(s.Id, new SNum.Vector3(s.X, s.Y, s.Z), s.H);
    private static Vector3 V(SNum.Vector3 v) => new(v.X, v.Y, v.Z);
    private static SNum.Vector3 N3(Vector3 v) => new(v.X, v.Y, v.Z);

    private bool SightClear(SNum.Vector3 a, SNum.Vector3 b) => ViewClear(V(a), V(b), out _, hardOnly: true) && RoadLineClear(V(a), V(b));
    private float _sightSubY;

    /// <summary>A candidate spot fixed like the rig poses (<see cref="AboveGround"/>); in a tunnel it also stays 1 m under the bore's roof (an overhead angle
    /// there rose into the hill and filmed the kart through the rock).</summary>
    private SNum.Vector3 SightPlace(SNum.Vector3 n)
    {
        var p = V(n);
        if (_model is not null)
        {
            var tp = _model.Project(p.X, p.Z, -1, _sightSubY);
            float ceil = _model.CeilingAt(tp);
            if (ceil > 0f && MathF.Abs(tp.D) < tp.Half + 3f) p.Y = Math.Min(p.Y, _model.GroundHeight(tp) + ceil - 1f);
        }
        return N3(AboveGround(p));
    }

    /// <summary>
    /// The lowest a lens may be at <paramref name="p"/> because of the road pieces around it: <paramref name="margin"/> over the road surface (its banking and
    /// ramps), falling off one metre per metre beyond the road's edge so the floor has no step. A road deck more than 3 m over a lens that is itself over the
    /// terrain (a bridge above, the lens on the ground below) does not count. Negative infinity when no road is near.
    /// </summary>
    /// <remarks>A lift over a lower road can leave the lens under 3 m of an upper deck, which then counts: the floor is re-taken from the lifted height.</remarks>
    private float RoadFloor(Vector3 p, float margin = LensClear)
    {
        float need = RoadFloorOnce(p, margin);
        for (int i = 0; i < 3 && float.IsFinite(need); i++)
        {
            float more = RoadFloorOnce(new Vector3(p.X, need, p.Z), margin);
            if (!(more > need)) break;
            need = more;
        }
        return need;
    }

    private float RoadFloorOnce(Vector3 p, float margin)
    {
        if (_model is null || _scene is null) return float.NegativeInfinity;
        Span<float> g = stackalloc float[8], fl = stackalloc float[8];
        int n = 0;
        bool overTerrain = p.Y > _scene.Terrain.Height(p.X, p.Z) + 0.5f;
        foreach (var piece in _model.Pieces)
            for (int q = 0; q < 2 && n < g.Length; q++)
            {
                var tp = piece.Project(p.X, p.Z, -1, q == 0 ? p.Y - 2f : float.NaN);
                float outside = MathF.Abs(tp.D) - tp.Half - 0.5f;
                if (outside > 6f) continue;
                float gy = piece.GroundHeight(tp);
                g[n] = gy; fl[n] = gy + margin - MathF.Max(0f, outside); n++;
            }
        float need = float.NegativeInfinity;
        for (int i = 0; i < n; i++)
        {
            if (p.Y >= fl[i]) continue;
            if (overTerrain && p.Y < g[i] - 3f) continue;       // under a bridge deck, with headroom
            need = MathF.Max(need, fl[i]);
        }
        return need;
    }

    /// <summary>False when the line from <paramref name="a"/> to <paramref name="b"/> runs through a road deck (a bridge, a raised road, a ramp) on its way.</summary>
    private bool RoadLineClear(Vector3 a, Vector3 b)
    {
        if (_model is null) return true;
        for (int i = 1; i < 6; i++)
        {
            var p = a.Lerp(b, i / 6f);
            foreach (var piece in _model.Pieces)
            {
                var tp = piece.Project(p.X, p.Z, -1, p.Y);
                if (MathF.Abs(tp.D) > tp.Half) continue;
                float gy = piece.GroundHeight(tp);
                if (p.Y < gy - 0.15f && p.Y > gy - 1.5f) return false;
            }
        }
        return true;
    }

    /// <summary>How far (m) a lens is over the surface under it: the terrain and the road pieces (negative = under it).</summary>
    private float LensClearance(Vector3 p)
    {
        if (_scene is null) return 99f;
        float c = p.Y - _scene.Terrain.Height(p.X, p.Z);
        float road = RoadFloor(p, 0.3f);       // finite only when the lens is less than 0.3 m over a road (or under it)
        if (float.IsFinite(road)) c = Math.Min(c, p.Y - (road - 0.3f));
        float mass = _scene.MassFloor(p, 0f);       // inside a tunnel hill (outside the bore)
        if (float.IsFinite(mass)) c = Math.Min(c, p.Y - mass);
        return c;
    }

    /// <summary>Every frame after all the cameras are placed: the main lens and the inset's, counted and (with <c>--sight-shots</c>) pictured when under 0.3 m.</summary>
    private void LensCheck()
    {
        if (_scene is null || _split) return;
        void One(Camera3D cam, string what)
        {
            float c = LensClearance(cam.GlobalPosition);
            _lensN++; _lensMin = Math.Min(_lensMin, c);
            if (c >= 0.3f) return;
            _lensUnder++;
            if (_lensShots < 12)
            {
                _lensShots++;
                Log.Warn("rally", $"lens under the surface: {what} clearance {c:0.00} m at {cam.GlobalPosition} terrain {_scene.Terrain.Height(cam.GlobalPosition.X, cam.GlobalPosition.Z):0.00} road {RoadFloor(cam.GlobalPosition, 0.3f) - 0.3f:0.00} hill {_scene.MassFloor(cam.GlobalPosition, 0f):0.00} replay={ReplayShown} rig={_cPos} eye={_cEye} ({(ReplayShown ? "replay " + _rd.Segment?.Rig : SpKind(false))})");
                if (SightShotDir is not null && what == "main") { System.IO.Directory.CreateDirectory(SightShotDir); Screenshot.Instance.SaveTo(System.IO.Path.Combine(SightShotDir, $"under_rally_{_lensShots:00}_{c:0.00}.png")); }
            }
        }
        One(_cam, "main");
        if (_pipCam is not null && _ov is { PipOn: true }) One(_pipCam, "inset");
        SightLog();
    }

    /// <summary>The replay lens: the rig's pose, turned to a clear angle when another replay kart hides the subject (or will in a moment: the clip is known).</summary>
    private (Vector3 Pos, Vector3 Look) ReplaySight(Vector3 pos, Vector3 look, HlKartState sa, HlKartState? so, double dt)
    {
        _sightKarts.Clear();
        foreach (var s in _repState) if (s.S != 6) _sightKarts.Add(SightOf(s));
        _sightAhead.Clear();
        if (_rd.Segment is { } seg)
        {
            if (_sightAheadState.Length != _repState.Length) _sightAheadState = new HlKartState[_repState.Length];
            double ct = _rd.ClipTime;
            seg.Clip.Sample(Math.Min(ct + SightLead * seg.Speed.At(ct, seg.Clip.Event.Time), seg.T1), _sightAheadState);
            foreach (var s in _sightAheadState) if (s.S != 6) _sightAhead.Add(SightOf(s));
        }
        var key = HashCode.Combine(_statReplays, _rd.SegmentIndex);
        if (KartSight.HiddenByKarts(N3(pos), SightOf(sa), _sightKarts) >= 0.5f) _sightRepBase++;       // the rig's own pose, for the before/after count
        var (p, l) = _repSight.Step(key, N3(pos), N3(look), SightOf(sa), so is { } o && o.S != 6 ? SightOf(o) : null, _sightKarts, SightPlace, SightClear, dt,
            _sightAhead.Count > 0 ? _sightAhead : null);
        return (V(p), V(l));
    }

    /// <summary>After the replay camera is placed: counts the frames whose subject is mostly hidden by another kart, and the dev pictures.</summary>
    private void ReplaySightCheck(HlKartState sa, HlKartState? so)
    {
        var cam = N3(_cam.GlobalPosition);
        float h = KartSight.HiddenByKarts(cam, SightOf(sa), _sightKarts);
        _sightRepN++; if (h >= 0.5f) _sightRepBlocked++;
        float ho = -1;
        if (so is { } o && o.S != 6) { ho = KartSight.HiddenByKarts(cam, SightOf(o), _sightKarts); _sightRepOtherN++; if (ho >= 0.5f) _sightRepOtherBlocked++; }
        if (SightShotDir is not null && Age - _sightShotAt >= SightEvery)
        {
            _sightShotAt = Age;
            System.IO.Directory.CreateDirectory(SightShotDir);
            string name = $"sight_rally_{N}k_{++_sightShotNo:0000}_{_rd.Segment?.Rig}_h{h:0.00}{(ho >= 0 ? $"_o{ho:0.00}" : "")}{(_repSight.Active ? "_" + _repSight.Chosen : "")}.png";
            Screenshot.Instance.SaveTo(System.IO.Path.Combine(SightShotDir, name));
        }
    }

    /// <summary>The live subject shots (director and highlight rigs, the guard's chase): the same picker on the live karts, looking ahead along their speed.</summary>
    private void LiveSight(double dt, bool hlNow, bool cut, ref Vector3 pos, ref Vector3 look, ref float fov, ref float posRate)
    {
        if (cut) _sightCuts++;
        var s = GuardSubject(hlNow);
        bool choreographed = !hlNow && !_guardForced && _dir.Kind is ShotKind.Grid or ShotKind.Overview or ShotKind.Celebrate or ShotKind.Winner;
        if (_split || s is null || !s.Has || choreographed || ReplayShown) { _liveSight.Reset(); return; }
        K? o = hlNow && _hl.Current is { Other: >= 0 } hc ? Find(hc.Other) : !hlNow && _dir.Kind == ShotKind.Battle ? Find(_dir.Target2) : null;
        if (o is not null && (!o.Has || o.State == 6 || o.Id == s.Id)) o = null;
        _sightKarts.Clear(); _sightAhead.Clear();
        foreach (var k in _list)
            if (k.Has && k.State != 6)
            {
                _sightKarts.Add(SightOf(k.Id, k.Pos, k.Yaw));
                _sightAhead.Add(SightOf(k.Id, k.Pos + k.Fwd * (k.Speed * SightLead), k.Yaw));
            }
        int shot = hlNow && _hl.Current is { } h ? 100000 + h.No : _dir.ShotNo;
        var key = HashCode.Combine(shot, _guardForced, s.Id, _sightCuts);
        var (p, l) = _liveSight.Step(key, N3(pos), N3(look), SightOf(s.Id, s.Pos, s.Yaw), o is null ? null : SightOf(o.Id, o.Pos, o.Yaw), _sightKarts, SightPlace, SightClear, dt, _sightAhead);
        if (_liveSight.Active)
        {
            pos = V(p); look = V(l);
            fov = Mathf.Lerp(fov, 52f, _liveSight.Weight);
            posRate = 40f;       // a fixed camera (crash, finish line) follows the glide
        }
        _sightLiveN++; if (_liveSight.OutHidden >= 0.5f) _sightLiveBlocked++;
    }

    private void SightLog()
    {
        if (!Args.Has("sight-stats") && SightShotDir is null) return;
        bool final = Ended && !_sightFinalLog && EndAge > 10;       // once more near the end of the finale, so the last stretch of the race is in the log
        if (Age - _sightLogAt < 20 && !final) return;
        if (final) _sightFinalLog = true;
        _sightLogAt = Age;
        Log.Info("rally", $"sight: {(SightOff ? "OFF" : "on")} replay frames {_sightRepN}, subject >=50% hidden by karts {_sightRepBlocked} (rig pose alone: {_sightRepBase}) ({100.0 * _sightRepBlocked / Math.Max(1, _sightRepN):0.0}%), " +
            $"second kart {_sightRepOtherBlocked}/{_sightRepOtherN}; live subject frames {_sightLiveN}, hidden {_sightLiveBlocked}; picker switches replay {_repSight.Switches} live {_liveSight.Switches}; " +
            $"lens frames {_lensN}, under 0.3 m over the surface {_lensUnder}, lowest {(_lensN > 0 ? _lensMin : 0):0.00} m");
        Log.Info("rally", ShotLimitReport());
    }
}
