using Godot;
using PartyElephant.Core;

namespace PartyElephant.Game.Debug;

/// <summary>
/// Base of the debug screens: rebuilds its whole content when <see cref="Signature"/> changes (simple and robust),
/// relabels on language change. Content goes into <see cref="Root"/> inside a margin.
/// </summary>
public partial class DebugScreen : ScreenBase
{
    protected MarginContainer Root { get; private set; } = null!;
    private string? _sig;
    /// <summary>Draw a dimmed background over everything below (false for overlays on the 3D game).</summary>
    protected virtual bool Opaque => true;
    protected virtual int Margin => 40;

    public override void OnEnter(SessionView? session)
    {
        Theme = DebugUi.Theme;
        if (Opaque)
        {
            var bg = new ColorRect { Color = DebugUi.Bg, MouseFilter = MouseFilterEnum.Ignore };
            bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            AddChild(bg);
        }
        else MouseFilter = MouseFilterEnum.Ignore;
        Root = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        Root.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        foreach (var side in new[] { "left", "right", "top", "bottom" }) Root.AddThemeConstantOverride("margin_" + side, Margin);
        AddChild(Root);
        if (session is null) Redraw(null);
    }

    public override void OnSession(SessionView s)
    {
        var sig = Signature(s);
        if (sig == _sig) return;
        _sig = sig;
        Redraw(s);
    }

    public override void OnLanguageChanged()
    {
        _sig = null;
        if (Session is { } s) OnSession(s); else Redraw(null);
    }

    /// <summary>Forces a rebuild on the next session (or now).</summary>
    protected void Invalidate()
    {
        _sig = null;
        if (Session is { } s) OnSession(s);
    }

    private void Redraw(SessionView? s)
    {
        DebugUi.Clear(Root);
        Log.Guard("debug", () => Build(s, Root));
    }

    /// <summary>What the screen depends on; a change rebuilds it. Default: the session version.</summary>
    protected virtual string Signature(SessionView s) => s.Version.ToString();

    protected virtual void Build(SessionView? s, MarginContainer root) { }
}
