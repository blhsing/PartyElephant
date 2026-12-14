using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Game.Minigames.Shared;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Measurement of what hides the subject on air (live and replay): per frame the line of sight from the camera to the subject's chest (and to the second
/// kart of the action, the rival of a duel or the victim of a hit) is tested against the centre tree's measured silhouette; every visibility probe
/// (<see cref="PopVisProbe"/>, pixel-true) is attributed to the tree, the terrain, another solid or something unmodelled (karts, balloons, effects).
/// Logged with the camera statistics (<c>tree sight:</c>).
/// </summary>
public partial class PopView
{
    // what the camera films this frame (set by BroadcastCamera / HlReplayCamera)
    private bool _airHas;
    private Vector3 _airSubj;          // the subject's chest point
    private Vector3? _airOther;        // the other kart of the action (chest), if any
    private string _airKind = "";

    private sealed class SightStat { public double T, Tree, Pair; }
    private readonly Dictionary<string, SightStat> _sight = new();
    private double _sightT, _sightTree, _sightPair, _treeRun, _treeRunMax, _lastTreeShot = -100;
    private int _treeRuns, _treeShots;
    private readonly List<double> _treeRunLens = new();
    private readonly Dictionary<string, int> _probeBy = new();
    private int _probeHidden, _probePartly, _probeAll;

    private void SetOnAir(Vector3 chest, Vector3? other, string kind) { _airHas = true; _airSubj = chest; _airOther = other; _airKind = kind; }

    /// <summary>The karts of the action on air (chest points) that the mount guard keeps in view past the tree (a duel films their midpoint).</summary>
    private Vector3[]? ActionPoints() => !_airHas ? null : _airOther is { } o ? [_airSubj, o] : [_airSubj];

    // ---- the see-through window in the tree (pop_see.gdshaderinc)
    private Vector3 _seeA, _seeB, _seeCam;
    private Vector2 _seeAmt;
    private bool _seeParked;

    /// <summary>
    /// Per frame: opens the tree's see-through window round each kart of the action whose sight line from the camera runs through the tree (or within 1.5 m
    /// of it), eased in about a third of a second so it fades rather than pops; a cut or a re-target moves the window at once (the picture changes anyway).
    /// </summary>
    private void TreeWindow(double dt, bool has)
    {
        if (_split || PopArenaScene.TreeLegacy || _scene.Tree is null || !_cam.IsInsideTree())
        {
            if (!_seeParked) { PopArenaScene.SetSee(new Vector3(1e6f, 1e6f, 1e6f), Vector3.Zero, Vector3.Zero, Vector2.Zero); _seeParked = true; _seeAmt = Vector2.Zero; }
            return;
        }
        _seeParked = false;
        var cam = _cam.GlobalPosition;
        float ta = 0, tb = 0;
        if (has)
        {
            // the window's axis at the middle of the kart and its balloons
            var a = _airSubj + Vector3.Up * 0.6f;
            var b = _airOther is { } o ? o + Vector3.Up * 0.6f : a;
            ta = TreePen(cam, _airSubj) > -1.5f || TreePen(cam, a) > -1.5f ? 1 : 0;
            tb = _airOther is { } ob && (TreePen(cam, ob) > -1.5f || TreePen(cam, b) > -1.5f) ? 1 : 0;
            // a cut (the camera or the subject jumps): the window is where it should be at once, the picture changes anyway
            bool cutNow = (cam - _seeCam).Length() > 4f;
            if (cutNow || (a - _seeA).Length() > 6f) _seeAmt.X = ta;
            if (cutNow || (b - _seeB).Length() > 6f) _seeAmt.Y = tb;
            _seeA = a; _seeB = b;
        }
        _seeCam = cam;
        float k = 1f - MathF.Exp(-(float)dt * 7f);
        _seeAmt = new Vector2(_seeAmt.X + (ta - _seeAmt.X) * k, _seeAmt.Y + (tb - _seeAmt.Y) * k);
        if (_seeAmt.X < 0.004f && ta == 0) _seeAmt.X = 0;
        if (_seeAmt.Y < 0.004f && tb == 0) _seeAmt.Y = 0;
        PopArenaScene.SetSee(cam, _seeA, _seeB, _seeAmt);
    }

    /// <summary>The tree's penetration of the sight line camera to <paramref name="p"/> (metres, positive: through the tree).</summary>
    private float TreePen(Vector3 cam, Vector3 p)
        => _scene.Tree is { } t ? t.Penetration(new System.Numerics.Vector3(cam.X, cam.Y, cam.Z), new System.Numerics.Vector3(p.X, p.Y, p.Z)) : -99f;

    private void SightSample(double dt, bool started)
    {
        bool has = _airHas; _airHas = false;
        TreeWindow(dt, has);
        if (_split || Practice || !started || Ended || !has || !_cam.IsInsideTree()) { EndTreeRun(); return; }
        var cam = _cam.GlobalPosition;
        bool tree = TreePen(cam, _airSubj) > 0f;
        bool pair = tree || _airOther is { } o && TreePen(cam, o) > 0f;
        _sightT += dt; if (tree) _sightTree += dt; if (pair) _sightPair += dt;
        if (!_sight.TryGetValue(_airKind, out var s)) _sight[_airKind] = s = new SightStat();
        s.T += dt; if (tree) s.Tree += dt; if (pair) s.Pair += dt;
        if (tree)
        {
            _treeRun += dt;
            if (_treeRun > 0.6 && Age - _lastTreeShot > 8 && _treeShots < 6 && HiddenShots) { _lastTreeShot = Age; _treeShots++; TakeShot($"tree{_treeShots}_{_airKind}", false); }
        }
        else EndTreeRun();
    }

    private void EndTreeRun()
    {
        if (_treeRun <= 0) return;
        _treeRuns++; _treeRunLens.Add(_treeRun); _treeRunMax = Math.Max(_treeRunMax, _treeRun); _treeRun = 0;
    }

    /// <summary>A probe came back: what hides the subject, if anything (the sight line now: the probe is a few frames old at most).</summary>
    private void SightProbe(float fraction)
    {
        if (Practice || _split) return;
        _probeAll++;
        if (fraction >= 0.9f) return;
        if (fraction < 0.6f) _probeHidden++; else _probePartly++;
        var cam = _cam.GlobalPosition;
        var target = _probePos + Vector3.Up * 0.95f;
        string why;
        if (TreePen(cam, target) > -0.3f) why = "tree";
        else
        {
            bool terrain = false;
            for (int i = 1; i < 16 && !terrain; i++) { var p = cam.Lerp(target, i / 16f); terrain = p.Y < _scene.HeightAt(p.X, p.Z) - 0.1f; }
            why = terrain ? "terrain" : !LineOfSight(cam, target) ? "solid" : "unmodelled";
        }
        string key = (fraction < 0.6f ? "hidden:" : "partly:") + why;
        _probeBy[key] = _probeBy.GetValueOrDefault(key) + 1;
    }

    private string SightReport()
    {
        var l = new List<double>(_treeRunLens); l.Sort();
        double med = l.Count > 0 ? l[l.Count / 2] : 0;
        string per = string.Join(", ", _sight.OrderByDescending(x => x.Value.T).Select(x => $"{x.Key} {x.Value.Tree * 100 / Math.Max(1e-6, x.Value.T):0.0}%/{x.Value.Pair * 100 / Math.Max(1e-6, x.Value.T):0.0}% ({x.Value.T:0}s)"));
        string probes = string.Join(", ", _probeBy.OrderByDescending(x => x.Value).Select(x => $"{x.Key} {x.Value * 100.0 / Math.Max(1, _probeAll):0.0}%"));
        return $"tree sight: on air {_sightT:0}s, subject behind the tree {_sightTree * 100 / Math.Max(1e-6, _sightT):0.0}% of the time, subject or its rival {_sightPair * 100 / Math.Max(1e-6, _sightT):0.0}%, " +
            $"{_treeRuns} stretches (median {med:0.0}s, longest {_treeRunMax:0.0}s) | per shot (subject/pair): {per} | probes {_probeAll}: hidden (<60% visible) {_probeHidden * 100.0 / Math.Max(1, _probeAll):0.0}%, " +
            $"partly (60-90%) {_probePartly * 100.0 / Math.Max(1, _probeAll):0.0}% | by cause: {probes}";
    }
}
