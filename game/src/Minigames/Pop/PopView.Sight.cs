using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Game.Highlights;
using PartyElephant.Game.Pop;
using SNum = System.Numerics;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Subject in view (docs/BROADCAST_HIGHLIGHTS.md): the replay camera and the live follow shots choose their angle so that no other kart hides the subject
/// (<see cref="SightPicker"/>, shared with Jingle Rally), on top of the mount guard (<see cref="GuardMount"/>, which keeps the tree and the terrain out).
/// Karts are never faded. The centre tree turns see-through, so only the terrain and the solid props count as scenery blockers
/// (<see cref="PopArenaScene.LineClearBesidesTree"/>).
/// Lens floor: <see cref="LensFloor"/> keeps every lens (live, replay, the picker's angles) 0.9 m over the terrain or a solid prop; <see cref="LensCheck"/>
/// counts and pictures any frame whose main or inset lens is under 0.3 m over the surface.
/// Dev switches as in Rally: <c>--sight-off</c>, <c>--sight-shots=DIR</c>, <c>--sight-every</c>, <c>--sight-stats</c>.
/// </summary>
public partial class PopView
{
    private static readonly bool SightOff = Args.Has("sight-off");
    private readonly SightPicker _repSight = new() { Enabled = !SightOff, MinDist = 6.5f, MaxDist = 10f, AimHeight = 1.0f },
        _liveSight = new() { Enabled = !SightOff, MinDist = 6.5f, MaxDist = 10f, AimHeight = 1.0f };
    private readonly List<SightKart> _sightKarts = new(), _sightAhead = new();
    private HlKartState[] _sightAheadState = [];
    private int _lensN, _lensUnder, _lensShots;
    private float _lensMin = float.MaxValue;
    private const float SightLead = 0.35f;
    private int _sightCuts;
    private int _sightRepBase, _sightRepN, _sightRepBlocked, _sightRepOtherN, _sightRepOtherBlocked, _sightLiveN, _sightLiveBlocked, _sightShotNo;
    private double _sightShotAt, _sightLogAt;
    private bool _sightFinalLog;
    private static readonly string? SightShotDir = Args.Value("sight-shots");
    private static readonly double SightEvery = Args.Seconds("sight-every") ?? 0.6;
    private const float SightHeight = 1.9f;      // the kart with its driver (the balloons above do not count)

    private static SightKart SightOf(int id, Vector3 pos, float yaw) => new(id, new SNum.Vector3(pos.X, pos.Y, pos.Z), yaw, Height: SightHeight);
    private static SightKart SightOf(HlKartState s) => new(s.Id, new SNum.Vector3(s.X, s.Y, s.Z), s.H, Height: SightHeight);
    private static Vector3 V(SNum.Vector3 v) => new(v.X, v.Y, v.Z);
    private static SNum.Vector3 N3(Vector3 v) => new(v.X, v.Y, v.Z);

    private bool SightClear(SNum.Vector3 a, SNum.Vector3 b) => _scene.LineClearBesidesTree(V(a), V(b));
    private SNum.Vector3 SightPlace(SNum.Vector3 p) => N3(LensUp(_scene.KeepOutOfTree(KeepInGlobe(V(p)))));

    /// <summary>The lowest a lens may be at <paramref name="p"/>: <paramref name="margin"/> over the terrain or over the top of a solid prop it is above.</summary>
    private float LensFloor(Vector3 p, float margin = 0.9f) => _scene.SurfaceBesidesTree(p.X, p.Z) + margin;

    private Vector3 LensUp(Vector3 p) { p.Y = Mathf.Max(p.Y, LensFloor(p)); return p; }

    /// <summary>Every frame after the cameras: the main lens and the inset's, counted and (with <c>--sight-shots</c>) pictured when under 0.3 m over the surface.</summary>
    private void LensCheck()
    {
        if (_split) return;
        void One(Camera3D cam, string what)
        {
            var p = cam.GlobalPosition;
            float c = p.Y - LensFloor(p, 0f);
            _lensN++; _lensMin = Math.Min(_lensMin, c);
            if (c >= 0.3f) return;
            _lensUnder++;
            if (_lensShots < 12)
            {
                _lensShots++;
                Log.Warn("pop", $"lens under the surface: {what} clearance {c:0.00} m at {p} (replay={ReplayShown})");
                if (SightShotDir is not null && what == "main") { System.IO.Directory.CreateDirectory(SightShotDir); Screenshot.Instance.SaveTo(System.IO.Path.Combine(SightShotDir, $"under_pop_{_lensShots:00}_{c:0.00}.png")); }
            }
        }
        One(_cam, "main");
        if (_pipCam is not null && _ov is { PipOn: true }) One(_pipCam, "inset");
        SightLog();
    }

    /// <summary>The replay lens: the rig's (guarded) pose, turned to a clear angle when another replay kart hides the subject.</summary>
    private (Vector3 Pos, Vector3 Look) ReplaySight(Vector3 pos, Vector3 look, HlKartState sa, HlKartState? so, double dt)
    {
        _sightKarts.Clear();
        foreach (var s in _repState) if (s.S < 6) _sightKarts.Add(SightOf(s));
        _sightAhead.Clear();
        if (_rd.Segment is { } seg)
        {
            if (_sightAheadState.Length != _repState.Length) _sightAheadState = new HlKartState[_repState.Length];
            double ct = _rd.ClipTime;
            seg.Clip.Sample(Math.Min(ct + SightLead * seg.Speed.At(ct, seg.Clip.Event.Time), seg.T1), _sightAheadState);
            foreach (var s in _sightAheadState) if (s.S < 6) _sightAhead.Add(SightOf(s));
        }
        var key = HashCode.Combine(_statReplays, _rd.SegmentIndex, _repFb);
        if (KartSight.HiddenByKarts(N3(pos), SightOf(sa), _sightKarts) >= 0.5f) _sightRepBase++;       // the rig's own pose, for the before/after count
        var (p, l) = _repSight.Step(key, N3(pos), N3(look), SightOf(sa), so is { S: < 6 } o ? SightOf(o) : null, _sightKarts, SightPlace, SightClear, dt, _sightAhead.Count > 0 ? _sightAhead : null);
        return (V(p), V(l));
    }

    /// <summary>After the replay camera is placed: counts the frames whose subject is mostly hidden by another kart, and the dev pictures.</summary>
    private void ReplaySightCheck(HlKartState sa, HlKartState? so)
    {
        var cam = N3(_cam.GlobalPosition);
        float h = KartSight.HiddenByKarts(cam, SightOf(sa), _sightKarts);
        _sightRepN++; if (h >= 0.5f) _sightRepBlocked++;
        float ho = -1;
        if (so is { S: < 6 } o) { ho = KartSight.HiddenByKarts(cam, SightOf(o), _sightKarts); _sightRepOtherN++; if (ho >= 0.5f) _sightRepOtherBlocked++; }
        if (SightShotDir is not null && Age - _sightShotAt >= SightEvery)
        {
            _sightShotAt = Age;
            System.IO.Directory.CreateDirectory(SightShotDir);
            string name = $"sight_pop_{N}k_{++_sightShotNo:0000}_{_rd.Segment?.Rig}_h{h:0.00}{(ho >= 0 ? $"_o{ho:0.00}" : "")}{(_repSight.Active ? "_" + _repSight.Chosen : "")}.png";
            Screenshot.Instance.SaveTo(System.IO.Path.Combine(SightShotDir, name));
        }
    }

    /// <summary>The live follow shots: the same picker on the live karts (after the mount guard, before the springs).</summary>
    private void LiveSight(double dt, bool cut, int subjectId, int otherId, ref Vector3 pos, ref Vector3 look, ref float fov)
    {
        if (cut) _sightCuts++;
        var s = Find(subjectId);
        if (_split || ReplayShown || s is not { Has: true } || s.State >= 6) { _liveSight.Reset(); return; }
        var o = otherId >= 0 && otherId != subjectId ? Find(otherId) : null;
        if (o is not { Has: true } || o.State >= 6) o = null;
        _sightKarts.Clear();
        _sightAhead.Clear();
        foreach (var k in _list) if (k.Has && k.State < 6) { _sightKarts.Add(SightOf(k.Id, k.Pos, k.Yaw)); _sightAhead.Add(SightOf(k.Id, k.Pos + k.Vel * SightLead, k.Yaw)); }
        var key = HashCode.Combine(_sightCuts, subjectId);
        var (p, l) = _liveSight.Step(key, N3(pos), N3(look), SightOf(s.Id, s.Pos, s.Yaw), o is null ? null : SightOf(o.Id, o.Pos, o.Yaw), _sightKarts, SightPlace, SightClear, dt, _sightAhead);
        if (_liveSight.Active) { pos = V(p); look = V(l); fov = Mathf.Lerp(fov, 52f, _liveSight.Weight); }
        _sightLiveN++; if (_liveSight.OutHidden >= 0.5f) _sightLiveBlocked++;
    }

    private void SightLog()
    {
        if (!Args.Has("sight-stats") && SightShotDir is null) return;
        bool final = Ended && !_sightFinalLog && EndAge > 10;       // once more in the finale, so the end of the round is in the log
        if (Age - _sightLogAt < 20 && !final) return;
        if (final) _sightFinalLog = true;
        _sightLogAt = Age;
        Log.Info("pop", $"sight: {(SightOff ? "OFF" : "on")} replay frames {_sightRepN}, subject >=50% hidden by karts {_sightRepBlocked} (rig pose alone: {_sightRepBase}) ({100.0 * _sightRepBlocked / Math.Max(1, _sightRepN):0.0}%), " +
            $"second kart {_sightRepOtherBlocked}/{_sightRepOtherN}; live subject frames {_sightLiveN}, hidden {_sightLiveBlocked}; picker switches replay {_repSight.Switches} live {_liveSight.Switches}; " +
            $"lens frames {_lensN}, under 0.3 m over the surface {_lensUnder}, lowest {(_lensN > 0 ? _lensMin : 0):0.00} m");
        Log.Info("pop", ShotLimitReport());
    }
}
