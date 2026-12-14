using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Test hook <c>--rally-boxshots=DIR</c> (with <c>--rally-boxshots-sec=1.4</c>): close-ups of the item boxes, to review how they sit on the
/// road. Picks the first box, the steepest one, the most banked one, a risky one, a shortcut one and one in the middle, shoots each from close
/// behind, from the side at road level and from a little further, then plays a take and a pop-in on the first box (its down bit forced, see
/// <see cref="BoxIb"/>), saves "<c>box_&lt;n&gt;_&lt;label&gt;.png</c>" without the HUD and quits. Never active in a normal game (run it with
/// <c>--autoplay-humans=0</c>: the split screen of the human cells has no broadcast camera).
/// </summary>
public partial class RallyView
{
    /// <summary>One stop: camera, what to do with the forced down bit of the first box (0 keep, 1 down, 2 up), how long, when to shoot.</summary>
    private sealed record BoxShot(string Label, Vector3 Pos, Vector3 Look, float Fov, int Ib = 0, double Dwell = 0, double ShotAt = -1);
    private List<BoxShot>? _boxShots;
    private int _boxShotIx, _boxShotA = -1;
    private double _boxShotT;
    private bool _boxShotTaken, _boxShotForce;
    private int[]? _boxShotIb;
    private string _boxShotDir = "";

    /// <summary>The item boxes that are down: the frame's, or the forced ones of the box-shot hook.</summary>
    private int[]? BoxIb(RallyFrame f) => _boxShotForce ? _boxShotIb : f.Ib;

    private void BoxShotsUpdate()
    {
        if (_model is null || _scene is null) return;
        if (_boxShots is null)
        {
            if (Args.Value("rally-boxshots") is not { } dir) return;
            _boxShotDir = dir; Directory.CreateDirectory(dir);
            _boxShots = new();
            var m = _model;
            // every box with its road piece, arc length and lateral offset (same order as RallyFrame.Ib)
            var all = new List<(RallyTrackModel P, float S, float D, bool Risky, bool Shortcut)>();
            foreach (var (piece, k) in m.Pieces.Select((p, k) => (p, k)))
                foreach (var b in piece.Data.ItemBoxes)
                {
                    float s = piece.SAtU(b.U);
                    all.Add((piece, s, b.Lateral * piece.PositionAt(s, 0).Half, b.Risky, k > 0));
                }
            if (all.Count == 0) return;
            float Slope((RallyTrackModel P, float S, float D, bool, bool) x) => Math.Abs(x.P.PositionAt(x.S + 1.5f, x.D).Y - x.P.PositionAt(x.S - 1.5f, x.D).Y) / 3f;
            float Bank((RallyTrackModel P, float S, float D, bool, bool) x) => Math.Abs(x.P.PositionAt(x.S, x.D + 1.5f).Y - x.P.PositionAt(x.S, x.D - 1.5f).Y) / 3f;
            var picks = new List<(string, int)> { ("first", 0) };
            int steep = Enumerable.Range(0, all.Count).OrderByDescending(i => Slope(all[i])).First();
            int bank = Enumerable.Range(0, all.Count).OrderByDescending(i => Bank(all[i])).First();
            picks.Add(($"steep{Slope(all[steep]) * 100:0}pc", steep));
            picks.Add(($"bank{Bank(all[bank]) * 100:0}pc", bank));
            int risky = all.FindIndex(x => x.Risky); if (risky >= 0) picks.Add(("risky", risky));
            int sc = all.FindIndex(x => x.Shortcut && !x.Risky); if (sc >= 0) picks.Add(("shortcut", sc));
            picks.Add(("mid", all.Count / 2));
            double dwell = Args.Seconds("rally-boxshots-sec") ?? 1.4;
            BoxShot? firstClose = null;
            foreach (var (label, i) in picks)
            {
                var (p, s, d, _, _) = all[i];
                var c = p.PositionAt(s, d);
                var box = new Vector3(c.X, c.Y + 0.5f, c.Z);
                var fw = new Vector3(c.Tx, 0, c.Tz).Normalized(); var rt = new Vector3(-fw.Z, 0, fw.X);
                Vector3 G(float ds, float dd, float up) { var q = p.PositionAt(s + ds, d + dd); return new Vector3(q.X, q.Y + up, q.Z); }
                var close = new BoxShot($"{i}_{label}_close", G(-3.4f, 1.4f, 1.5f), box, 50, 0, dwell, dwell * 0.65);
                firstClose ??= close;
                _boxShots.Add(close);
                _boxShots.Add(new($"{i}_{label}_low", G(0.6f, 3.2f, 0.45f), box - rt * 0.1f + Vector3.Up * -0.05f, 42, 0, dwell, dwell * 0.65));
                _boxShots.Add(new($"{i}_{label}_wide", G(-9f, -2.5f, 2.6f), box, 55, 0, dwell, dwell * 0.65));
            }
            // the take and the pop-in of the first box (forced down bit), shot at fixed times after each change
            if (firstClose is not null)
            {
                _boxShotA = 0;
                var (cp, cl, cf) = (firstClose.Pos, firstClose.Look, firstClose.Fov);
                _boxShots.Add(new("0_take_0.05s", cp, cl, cf, 1, 0.08, 0.05));
                _boxShots.Add(new("0_take_0.15s", cp, cl, cf, 0, 0.9, 0.07));
                _boxShots.Add(new("0_pop_0.12s", cp, cl, cf, 2, 0.14, 0.12));
                _boxShots.Add(new("0_pop_0.28s", cp, cl, cf, 0, 0.2, 0.14));
                _boxShots.Add(new("0_pop_1.0s", cp, cl, cf, 0, 1.0, 0.6));
            }
            _boxShotIx = 0; _boxShotT = (Args.Seconds("rally-boxshots-delay") ?? 4.0) + _boxShots[0].Dwell; _boxShotTaken = false;
            foreach (var nd in ScreenRouter.Instance.GetChildren())
                if (nd is CanvasLayer { Visible: true, Layer: >= 10 } cv) cv.Visible = false;       // the minigame badge and the clock
            Log.Info("rally", $"boxshots: {_boxShots.Count} shots of {all.Count} boxes -> {dir}");
        }
        if (_boxShotIx >= _boxShots.Count) return;
        var sh = _boxShots[_boxShotIx];
        _cam.Fov = sh.Fov;
        _cam.LookAtFromPosition(sh.Pos, sh.Look, Vector3.Up);
        _cPos = sh.Pos; _cLook = sh.Look;
        Hud2D.Visible = false;
        if (_boxShotT > sh.Dwell) { _boxShotT -= GetProcessDeltaTime(); return; }       // the first stop also waits for the scene to settle
        double into = sh.Dwell - _boxShotT;
        if (!_boxShotTaken && into >= sh.ShotAt)
        {
            _boxShotTaken = true;
            Screenshot.Instance.SaveTo(Path.Combine(_boxShotDir, $"box_{_boxShotIx:00}_{sh.Label}.png"));
        }
        _boxShotT -= GetProcessDeltaTime();
        if (_boxShotT <= 0)
        {
            _boxShotIx++; _boxShotTaken = false;
            if (_boxShotIx >= _boxShots.Count) { Log.Info("rally", "boxshots done"); App.Instance.Quit(); }
            else
            {
                var nx = _boxShots[_boxShotIx];
                _boxShotT = nx.Dwell;
                if (nx.Ib != 0 && _boxShotA >= 0)
                {
                    _boxShotForce = true;
                    _boxShotIb = nx.Ib == 1 ? new[] { 1 << _boxShotA } : null;
                    _scene.ApplyBoxDown(_boxShotIb, Age, Fx); _scene.AnimateBoxes(Age);
                }
            }
        }
    }
}
