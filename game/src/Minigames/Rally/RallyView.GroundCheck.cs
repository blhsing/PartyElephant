using System;
using System.Collections.Generic;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Test hook <c>--rally-ground-check</c>: every few frames, for each grounded kart, compares the sim ground the kart is drawn on with (a) the drawn terrain
/// mesh under its four wheels, (b) the drawn road and verge surface and (c) the low snow props (mounds, banks, rocks, ponds) under its footprint. A kart-frame
/// counts as "under the snow" when anything drawn rises more than 5 cm above the wheels. Logged as <c>rally ground:</c> with the worst places.
/// </summary>
public sealed partial class RallyView
{
    private int _gcFrames, _gcBad, _gcTerrain, _gcRoad, _gcProp, _gcTick;
    private double _gcLogAt;
    private readonly List<(float Excess, string Why, string Where)> _gcWorst = new();

    private void GroundCheck()
    {
        if (_scene is null || _model is null || !Args.Has("rally-ground-check") || _split) return;
        if (++_gcTick % 3 != 0) return;
        foreach (var k in _list)
        {
            if (!k.Has || k.State > 1) continue;
            var tp = _model.Project(k.Pos.X, k.Pos.Z, k.Seg);
            if (!_model.HasGround(tp)) continue;
            float wy = k.Pos.Y;
            var fw = new Vector3(Mathf.Sin(k.Yaw), 0, -Mathf.Cos(k.Yaw)); var rt = new Vector3(-fw.Z, 0, fw.X);
            float terr = float.MinValue;
            foreach (var (a, b) in new[] { (1.2f, 0.8f), (1.2f, -0.8f), (-1.2f, 0.8f), (-1.2f, -0.8f), (0f, 0f) })
            {
                var q = k.Pos + fw * a + rt * b;
                float th = _scene.Terrain.MeshHeight(q.X, q.Z);
                if (!float.IsNaN(th)) terr = Math.Max(terr, th);
            }
            float roadY = _model.PositionAt(tp.S, tp.D).Y;
            float prop = _scene.LowSnowTop(k.Pos, 0.9f, out string pn);
            float eT = terr == float.MinValue ? 0 : terr - wy, eR = roadY - wy, eP = float.IsNaN(prop) ? 0 : prop - wy;
            _gcFrames++;
            float worst = Math.Max(eT, Math.Max(eR, eP));
            if (worst <= 0.05f) continue;
            _gcBad++;
            string why = eT >= eR && eT >= eP ? "terrain" : eR >= eP ? "road" : "prop:" + pn;
            if (why == "terrain") _gcTerrain++; else if (why == "road") _gcRoad++; else _gcProp++;
            string where = $"sec {_model.Data.Sections[tp.Section].Id} s={tp.S:0} d={tp.D:0.0} (half {tp.Half:0.0})";
            if (_gcWorst.Count < 40 || worst > _gcWorst[^1].Excess) { _gcWorst.Add((worst, why, where)); _gcWorst.Sort((x, y) => y.Excess.CompareTo(x.Excess)); if (_gcWorst.Count > 40) _gcWorst.RemoveAt(40); }
        }
        if (Age - _gcLogAt > 15 && _gcFrames > 0)
        {
            _gcLogAt = Age;
            var top = new List<string>();
            var seen = new HashSet<string>();
            foreach (var w in _gcWorst) { string key = w.Why + "@" + w.Where.Split(" d=")[0]; if (seen.Add(key) && top.Count < 6) top.Add($"{w.Why} +{w.Excess * 100:0}cm {w.Where}"); }
            Log.Info("rally", $"ground: {_gcBad} of {_gcFrames} grounded kart samples ({100.0 * _gcBad / _gcFrames:0.00}%) have snow or road >5 cm above the wheels (terrain {_gcTerrain}, road {_gcRoad}, props {_gcProp}); worst: {string.Join("; ", top)}");
        }
    }
}
