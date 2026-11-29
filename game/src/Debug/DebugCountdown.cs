using System;
using Godot;
using PartyElephant.Core;
using static PartyElephant.Game.Debug.DebugUi;

namespace PartyElephant.Game.Debug;

/// <summary>Debug countdown: big seconds over the minigame.</summary>
[Screen(ScreenKeys.Countdown, Priority = ScreenRegistry.DebugPriority)]
public partial class DebugCountdown : DebugScreen
{
    protected override bool Opaque => false;
    private int _last = -1;

    protected override string Signature(SessionView s) => $"{Math.Ceiling(s.PhaseEndsIn ?? 0)}|{s.Minigame?.Id}";

    protected override void Build(SessionView? s, MarginContainer root)
    {
        if (s is null) return;
        int n = (int)Math.Ceiling(s.PhaseEndsIn ?? 0);
        if (n != _last && n > 0) AudioService.Sfx("countdown_beep");
        _last = n;
        var v = VBox();
        v.Alignment = BoxContainer.AlignmentMode.Center;
        v.MouseFilter = MouseFilterEnum.Ignore;
        var title = Label(I18n.MinigameName(s.Minigame), 48, Accent);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        var big = Label(n > 0 ? n.ToString() : T("GO!", "開始！"), 200);
        big.HorizontalAlignment = HorizontalAlignment.Center;
        v.AddChild(title);
        v.AddChild(big);
        root.AddChild(v);
    }

    public override void OnExit() => AudioService.Sfx("countdown_go");
}
