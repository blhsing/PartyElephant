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
    private readonly Dictionary<string, List<(float Excess, string Where)>> _gcWorstBy = new();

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
            // another level (a kart on a shortcut or under a bridge, projected onto the other road) is not "under the snow"
            if (eR > 2.5f || eR < -2.5f) eR = 0;
            if (eT > 8f) eT = 0;
            _gcFrames++;
            float worst = Math.Max(eT, Math.Max(eR, eP));
            if (worst <= 0.05f) continue;
            _gcBad++;
            string why = eT >= eR && eT >= eP ? "terrain" : eR >= eP ? "road" : "prop:" + pn;
            if (why == "terrain") _gcTerrain++; else if (why == "road") _gcRoad++; else _gcProp++;
            string where = $"sec {_model.Data.Sections[tp.Section].Id} s={tp.S:0} d={tp.D:0.0} (half {tp.Half:0.0}) kartY={wy:0.00} sim={_model.GroundHeight(tp):0.00} road={roadY:0.00} mesh={terr:0.00}";
            if (!_gcWorstBy.TryGetValue(why, out var wl)) _gcWorstBy[why] = wl = new();
            wl.Add((worst, where));
            if (wl.Count > 60) { wl.Sort((x, y) => y.Excess.CompareTo(x.Excess)); wl.RemoveRange(8, wl.Count - 8); }
        }
        if (Age - _gcLogAt > 15 && _gcFrames > 0)
        {
            _gcLogAt = Age;
            var top = new List<string>();
            foreach (var (why, wl) in _gcWorstBy)
            {
                wl.Sort((x, y) => y.Excess.CompareTo(x.Excess));
                for (int i = 0; i < Math.Min(3, wl.Count); i++) top.Add($"{why} +{wl[i].Excess * 100:0}cm {wl[i].Where}");
            }
            Log.Info("rally", $"ground: {_gcBad} of {_gcFrames} grounded kart samples ({100.0 * _gcBad / _gcFrames:0.00}%) have snow or road >5 cm above the wheels (terrain {_gcTerrain}, road {_gcRoad}, props {_gcProp}); worst: {string.Join("; ", top)}");
        }
    }
}
