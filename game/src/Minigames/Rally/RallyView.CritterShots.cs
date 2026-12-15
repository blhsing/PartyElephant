using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Test hook <c>--rally-critter-shots=DIR</c> (with <c>--rally-critter-shots-only=reindeer,yeti</c>): what a driver sees of each critter of
/// Critter Country at race speed. For every critter, at two moments of its cycle (the telegraph, and the being on the road), it holds the
/// lens where the leader's chase camera would be for a kart 20, 45 and 75 m before the critter (about 0.8, 1.7 and 2.9 s at 26 m/s), and
/// where a split-screen cell's camera would be at 45 m, waits until the critter's clock reaches the moment, and saves
/// "<c>crit_&lt;kind&gt;_&lt;moment&gt;_&lt;cam&gt;.png</c>" without the HUD; quits after the last. Never active in a normal game (run it
/// with <c>--autoplay-humans=0</c>; <c>--rally-night=1</c> for the night look).
/// </summary>
public partial class RallyView
{
    private sealed record CritterShot(string Label, RallyCritter C, Func<RallyCritter, float, bool> When, Vector3 Pos, Vector3 Look, float Fov);
    private List<List<CritterShot>>? _critShots;
    private int _critIx, _critCam, _critFrames;
    private double _critWait, _critDelay = 6;
    private string _critDir = "";

    private void CritterShotsUpdate()
    {
        if (_model is null || _scene is null) return;
        if (_critShots is null)
        {
            if (Args.Value("rally-critter-shots") is not { } dir) return;
            _critDir = dir; Directory.CreateDirectory(dir);
            _critShots = new();
            var m = _model;
            var only = Args.Value("rally-critter-shots-only")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var up = Vector3.Up;
            foreach (var e in m.Elements)
            {
                if (e.Critter is not { } c) continue;
                string kind = c.Kind switch
                {
                    RallyElementKind.ReindeerCrossing => "reindeer", RallyElementKind.PenguinParade => "penguin", RallyElementKind.ToySoldiers => "soldiers",
                    RallyElementKind.SnowmanRoller => "snowman", RallyElementKind.ElfThrower => "elf", RallyElementKind.Yeti => "yeti", _ => "bauble",
                };
                if (only is not null && Array.TrueForAll(only, o => !kind.Contains(o, StringComparison.OrdinalIgnoreCase))) continue;
                // the two moments: the telegraph well under way, and the being in the lanes
                var moments = new List<(string, Func<RallyCritter, float, bool>)>();
                switch (c.Kind)
                {
                    case RallyElementKind.PendulumGate:
                        moments.Add(("high", (cc, t) => MathF.Abs(RallyCritters.PendulumAngle(cc, t)) > cc.Amp * 0.9f));
                        moments.Add(("low", (cc, t) => MathF.Abs(RallyCritters.PendulumAngle(cc, t)) < cc.Amp * 0.12f));
                        break;
                    case RallyElementKind.SnowmanRoller:
                        moments.Add(("warn", (cc, t) => RallyCritters.Phase(cc, t, out float i) == 1 && i > cc.Warn * 0.7f));
                        moments.Add(("act", (cc, t) => RallyCritters.Snowball(cc, t, out float lat, out _, out _) && MathF.Abs(lat) < cc.Half * 0.35f));
                        break;
                    case RallyElementKind.ElfThrower:
                        moments.Add(("warn", (cc, t) => RallyCritters.Present(cc, t, out _, out _, out float f) == 1 && f > 0.45f && f < 0.7f));
                        moments.Add(("act", (cc, t) => RallyCritters.Present(cc, t, out _, out _, out _) == 2));
                        break;
                    case RallyElementKind.Yeti:
                        moments.Add(("warn", (cc, t) => RallyCritters.Phase(cc, t, out float i) == 1 && i > cc.Warn * 0.6f));
                        moments.Add(("act", (cc, t) => RallyCritters.SnowCover(cc, t) > cc.Cover * 0.9f));
                        break;
                    default:
                        moments.Add(("warn", (cc, t) => RallyCritters.Phase(cc, t, out float i) == 1 && i > cc.Warn * 0.55f));
                        moments.Add(("act", (cc, t) => RallyCritters.Phase(cc, t, out float i) == 2 && i > RallyCritters.CrossTime(cc) * 0.3f && i < RallyCritters.CrossTime(cc) * 0.45f));
                        break;
                }
                foreach (var (mo, when) in moments)
                {
                    var burst = new List<CritterShot>();
                    foreach (var (cam, lead) in new[] { ("chase20", 20f), ("chase45", 45f), ("chase75", 75f), ("cell45", 45f) })
                    {
                        // a kart on the centre line, lead metres before the critter, facing along the road; its camera as RallyView mounts it
                        float s = e.Smid - lead;
                        var p = m.PositionAt(s, 0);
                        var kp = new Vector3(p.X, p.Y + 0.35f, p.Z);
                        var fw = new Vector3(p.Tx, 0, p.Tz).Normalized();
                        bool cell = cam.StartsWith("cell");
                        var pos = cell ? kp - fw * 7.6f + up * 3.5f : kp - fw * 7f + up * 2.6f;
                        var look = cell ? kp + fw * 6.5f + up * 1.1f : kp + fw * 6f + up * 0.8f;
                        burst.Add(new($"crit_{kind}_{mo}_{cam}", c, when, pos, look, cell ? 68f : 55f));
                    }
                    _critShots.Add(burst);
                }
            }
            foreach (var nd in ScreenRouter.Instance.GetChildren())
                if (nd is CanvasLayer { Visible: true, Layer: >= 10 } cv) cv.Visible = false;
            _critDelay = Args.Seconds("rally-critter-shots-delay") ?? 6.0;
            Log.Info("rally", $"critter shots: {_critShots.Count} moments -> {dir}");
        }
        if (_critIx >= _critShots.Count) return;
        Hud2D.Visible = false;
        var burstNow = _critShots[_critIx];
        var sh = burstNow[_critCam];
        _cam.Fov = sh.Fov;
        _cam.LookAtFromPosition(sh.Pos, sh.Look, Vector3.Up);
        _cPos = sh.Pos; _cLook = sh.Look;
        if (_critDelay > 0) { _critDelay -= GetProcessDeltaTime(); return; }      // the scene settles at the first stop
        float t = (float)(Clock.RenderTick / 60.0);
        if (_critCam == 0 && _critFrames == 0)
        {
            // wait for the moment (one cycle at most; give up after 45 s)
            _critWait += GetProcessDeltaTime();
            if (!sh.When(sh.C, t) || _santa is { CutActive: true })      // not while Santa's flyover has the camera
            {
                if (_critWait < 45) return;
                Log.Info("rally", $"critter shot {sh.Label}: moment not reached, skipped");
                NextCritterMoment();
                return;
            }
        }
        if (++_critFrames < 4) return;
        Screenshot.Instance.SaveTo(Path.Combine(_critDir, sh.Label + ".png"));
        Log.Info("rally", $"critter shot {sh.Label} at t {t:0.00}");
        _critFrames = 0;
        if (++_critCam >= burstNow.Count) NextCritterMoment();
    }

    private void NextCritterMoment()
    {
        _critIx++; _critCam = 0; _critFrames = 0; _critWait = 0;
        if (_critIx >= _critShots!.Count) { Log.Info("rally", "critter shots done"); if (Args.Value("rally-knock-shots") is null) App.Instance.Quit(); }
    }

    // ------------------------------------------------------------------ hit reactions

    /// <summary><c>--rally-knock-shots=DIR</c> (with <c>--rally-knock-shots-max=N</c> per kind, default 2): when a kart knocks a critter (event
    /// <c>knock</c>), the camera cuts to it from the side of the road, 11 m away and 3.5 m up, and saves a frame every 0.25 s for 2.75 s
    /// ("<c>knock_&lt;kind&gt;_&lt;n&gt;_&lt;frame&gt;.png</c>"): the hit reaction as a sequence.</summary>
    private (Vector3 Pos, Vector3 Look, double At, string Label)? _knockShot;
    private readonly Dictionary<int, int> _knockShotCount = new();
    private int _knockShotFrame;

    private void KnockShotStart(K? k, int kind)
    {
        if (k is null || _knockShot is not null || _model is null || Args.Value("rally-knock-shots") is not { } dir) return;
        int max = Args.Int("rally-knock-shots-max") ?? 2;
        if (Args.Value("rally-knock-shots-only") is { } only && !only.Split(',').Any(o => ((RallyElementKind)kind).ToString().Contains(o.Trim(), StringComparison.OrdinalIgnoreCase))) return;
        _knockShotCount.TryGetValue(kind, out int n);
        if (n >= max) return;
        RallyCritter? c = null;
        float best = 1e9f;
        foreach (var e in _model.Elements)
            if (e.Critter is { } cc && (int)cc.Kind == kind) { float d = new Vector2(cc.Ox - k.Pos.X, cc.Oz - k.Pos.Z).Length(); if (d < best) { best = d; c = cc; } }
        if (c is null) return;
        _knockShotCount[kind] = n + 1;
        float dx = k.Pos.X - c.Ox, dz = k.Pos.Z - c.Oz, along = dx * c.Tx + dz * c.Tz, lat = dx * c.Nx + dz * c.Nz;
        float side = lat >= 0 ? -1f : 1f;                      // from the far side of the road from where the kart is
        var (cx, cz) = c.World(side * (c.Half + 8f), along + 4f);
        var look = new Vector3(k.Pos.X, k.Pos.Y + 1.0f, k.Pos.Z);
        _knockShot = (new Vector3(cx, c.Oy + 3.5f, cz), look, Age, $"knock_{(RallyElementKind)kind}_{n}");
        _knockShotFrame = 0;
        Directory.CreateDirectory(dir);
        Log.Info("rally", $"knock shot {_knockShot.Value.Label}");
    }

    private void KnockShotsUpdate()
    {
        if (_knockShot is not { } ks) return;
        Hud2D.Visible = false;
        _cam.Fov = 52;
        _cam.LookAtFromPosition(ks.Pos, ks.Look, Vector3.Up);
        _cPos = ks.Pos; _cLook = ks.Look;
        double since = Age - ks.At;
        if (since >= 0.05 + 0.25 * _knockShotFrame)
        {
            Screenshot.Instance.SaveTo(Path.Combine(Args.Value("rally-knock-shots")!, $"{ks.Label}_{_knockShotFrame:00}.png"));
            _knockShotFrame++;
        }
        if (_knockShotFrame >= 12) { _knockShot = null; Hud2D.Visible = true; }
    }
}
