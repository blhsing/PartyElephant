using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using PartyElephant.Core;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The loose props on the TV (JingleRally.Props.cs on the wire: <c>RallyFrame.Lp</c>): the fallen log, field stones and single presents drawn at
/// their sim poses (<see cref="RallyLooseLayer"/>, interpolated at the render tick like the karts), a thump and a puff of snow when a kart shoves
/// one (event "prop", v = the closing speed), and a puff at both places when the sim puts a moved prop back on its spot.
/// <para>Dev hook <c>--rally-propshots=DIR --rally-propshots-at=S</c>: the TV passes <c>--rally-propshow S</c> to the server, which drives the lightest kart
/// into the first log S seconds into the race (JingleRally.Props.cs, <c>RALLY_PROP_SHOW</c>); a fixed lens high beyond the log's free end from 2.5 s
/// before, 16 pictures 0.2 s apart on the sim clock from 0.5 s before (<c>&lt;lang&gt;_log_&lt;nn&gt;.png</c>, HUD hidden), then the race goes on
/// (<c>--rally-propshots-quit</c> quits). Without <c>-at</c> the lens cuts when a kart comes within 14 m of the log, a picture every 0.25 s.</para>
/// </summary>
public partial class RallyView
{
    private RallyLooseLayer? _loose;

    private void LooseInit()
    {
        if (_model is null || _scene is null) return;
        _loose = new RallyLooseLayer(RallyLooseProps.Of(_model));
        _scene.Root.AddChild(_loose.Root);
        Log.Info("rally", $"{_loose.Count} loose props (logs, stones, presents) drawn at their sim poses");
    }

    private void LooseRecord(RallyFrame f) => _loose?.Frame(f.T, f.Lp);

    private void LooseDraw()
    {
        if (_loose is null) return;
        _loose.Draw(Clock.RenderTick);
        foreach (var (from, to) in _loose.TakeResets())
        {
            if (Near(from, 90)) Fx.Puff(from + Vector3.Up * 0.3f, 0.9f, 6, new Color("F2FBFF"));
            if (Near(to, 90)) Fx.Puff(to + Vector3.Up * 0.3f, 0.9f, 6, new Color("F2FBFF"));
        }
    }

    private bool _lsParsed;
    private string? _lsDir;
    private int _lsLog = -1, _lsShot;
    private double _lsStart = -1;
    private Vector3 _lsCam, _lsLook;
    private readonly List<CanvasLayer> _lsHidden = new();

    private void LooseShotsUpdate(bool started)
    {
        if (!_lsParsed)
        {
            _lsParsed = true;
            _lsDir = Args.Value("rally-propshots");
            if (_lsDir is not null) { Directory.CreateDirectory(_lsDir); Log.Info("rally", "propshots: a kart shoving the log -> " + _lsDir); }
        }
        if (_lsDir is null || _loose is null || _model is null || !started || Practice || _lsShot >= 16) return;
        var items = RallyLooseProps.Of(_model).Items;
        if (_lsLog < 0)
        {
            _lsLog = Array.FindIndex(items, x => x.Kind == RallyLooseKind.Log);
            if (_lsLog < 0) { _lsDir = null; return; }
            var it = items[_lsLog];
            var home = new Vector3(it.X, it.Y, it.Z);
            var axis = new Vector3(MathF.Cos(it.Yaw), 0, -MathF.Sin(it.Yaw));            // the log's long axis (the showcase aims at its -axis half)
            var piece = _model.Pieces[Math.Max(0, it.Piece)];
            var tp = piece.Project(it.X, it.Z, -1, it.Y);
            var toRoad = new Vector3(tp.Nx, 0, tp.Nz) * -MathF.Sign(tp.D);
            // high above the line of the log beyond its free end, so the kart coming in from the road side and the log rolling away from it
            // cross the picture side by side (nothing in front of either)
            _lsCam = home - axis * 9f - toRoad * 1.5f + Vector3.Up * 6.5f;
            _lsLook = home - axis * 1.2f - toRoad * 1.2f;
        }
        var log = items[_lsLog];
        var at = new Vector3(log.X, log.Y, log.Z);
        // --rally-propshots-at=S (the server's RALLY_PROP_SHOW): the lens cuts there 2.5 s before (a first view compiles its shaders: a frame spike), the
        // pictures run on the sim clock from 0.5 s before the kart is put there, so the first ones show the log at rest
        double at0 = Args.Value("rally-propshots-at") is { } sat && double.TryParse(sat, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double sec) ? sec : -1;
        double simT = Clock.RenderTick / 60.0;
        if (_lsStart < 0)
        {
            bool due = at0 >= 0 ? simT >= at0 - 2.5
                : _list.Any(k => k.Has && k.State != 6 && new Vector2(k.Pos.X - at.X, k.Pos.Z - at.Z).Length() < 14f && Math.Abs(k.Pos.Y - at.Y) < 3f);
            if (!due) return;
            _lsStart = Age;
            Hud2D.Visible = false;
            foreach (var nd in ScreenRouter.Instance.GetChildren())
                if (nd is CanvasLayer { Visible: true, Layer: >= 10 } cl) { cl.Visible = false; _lsHidden.Add(cl); }
            Log.Info("rally", $"propshots: a kart near the log at tick {Clock.RenderTick:0}");
        }
        _cam.Fov = 50;
        _cam.LookAtFromPosition(_lsCam, _lsLook, Vector3.Up);
        _cPos = _lsCam; _cLook = _lsLook;
        if (at0 >= 0 ? simT >= at0 - 0.5 + _lsShot * 0.2 : Age - _lsStart >= _lsShot * 0.25 + 0.1)
        {
            string lang = I18n.Pick("en", "zh");
            Screenshot.Instance.SaveTo(Path.Combine(_lsDir, $"{lang}_log_{_lsShot:00}.png"));
            var c = _loose.Centre(_lsLog);
            Log.Info("rally", $"propshot {_lsShot} at tick {Clock.RenderTick:0}: log centre moved {new Vector2(c.X - at.X, c.Z - at.Z).Length():F2} m");
            if (++_lsShot >= 16)
            {
                Hud2D.Visible = true;
                foreach (var cl in _lsHidden) if (IsInstanceValid(cl)) cl.Visible = true;
                _lsHidden.Clear();
                Log.Info("rally", "propshots done");
                if (Args.Has("rally-propshots-quit")) App.Instance.Quit();
            }
        }
    }

    /// <summary>A kart shoved a prop hard (event "prop"): a puff of snow off it and a dull knock.</summary>
    private void LooseOnEvent(FrameEvent e)
    {
        if (e.K != "prop" || Find(e.P) is not { } k) return;
        float v = e.V ?? 0f;
        k.Bounce.Kick(-Mathf.Min(v, 14f) * 0.03f, 0f, Fx.Rand(-0.4f, 0.4f));
        if (Near(k.Pos, 70)) { Fx.Puff(k.Pos + k.Fwd * 1.4f + Vector3.Up * 0.4f, 0.6f + v / 20f, 5, new Color("F2FBFF")); Mg.Sfx("bump", -8, 0.75f, 0.12); }
    }
}
