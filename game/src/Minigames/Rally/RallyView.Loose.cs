using Godot;
using PartyElephant.Core;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The loose props on the TV (JingleRally.Props.cs on the wire: <c>RallyFrame.Lp</c>): the fallen log, field stones and single presents drawn at
/// their sim poses (<see cref="RallyLooseLayer"/>, interpolated at the render tick like the karts), a thump and a puff of snow when a kart shoves
/// one (event "prop", v = the closing speed), and a puff at both places when the sim puts a moved prop back on its spot.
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

    /// <summary>A kart shoved a prop hard (event "prop"): a puff of snow off it and a dull knock.</summary>
    private void LooseOnEvent(FrameEvent e)
    {
        if (e.K != "prop" || Find(e.P) is not { } k) return;
        float v = e.V ?? 0f;
        k.Bounce.Kick(-Mathf.Min(v, 14f) * 0.03f, 0f, Fx.Rand(-0.4f, 0.4f));
        if (Near(k.Pos, 70)) { Fx.Puff(k.Pos + k.Fwd * 1.4f + Vector3.Up * 0.4f, 0.6f + v / 20f, 5, new Color("F2FBFF")); Mg.Sfx("bump", -8, 0.75f, 0.12); }
    }
}
