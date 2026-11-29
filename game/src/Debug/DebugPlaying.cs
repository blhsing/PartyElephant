using System;
using System.Linq;
using Godot;
using PartyElephant.Core;
using static PartyElephant.Game.Debug.DebugUi;

namespace PartyElephant.Game.Debug;

/// <summary>Debug in-game HUD: round, minigame, players still in, play time.</summary>
[Screen(ScreenKeys.Playing, Priority = ScreenRegistry.DebugPriority)]
public partial class DebugPlaying : DebugScreen
{
    protected override bool Opaque => false;
    protected override int Margin => 16;
    private Label? _time;
    private double _start;

    protected override string Signature(SessionView s) => $"{s.Round}|{s.Minigame?.Id}|{s.LastRound}";

    protected override void Build(SessionView? s, MarginContainer root)
    {
        if (s is null) return;
        _start = Log.Now;
        var row = HBox(24);
        row.MouseFilter = MouseFilterEnum.Ignore;
        row.AddChild(Label(T($"Round {s.Round}/{s.Rounds}", $"第 {s.Round}/{s.Rounds} 回合") + (s.LastRound ? T(" (last)", "（最後一回合）") : ""), 26, Accent));
        row.AddChild(Label(I18n.MinigameName(s.Minigame), 26));
        _time = Label("", 26, Dim);
        row.AddChild(_time);
        var panel = Panel(row, new Color(0.08f, 0.07f, 0.12f, 0.7f));
        panel.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        panel.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        root.AddChild(panel);
    }

    public override void _Process(double delta)
    {
        if (_time is null || !IsInstanceValid(_time) || Session is not { } s) return;
        double t = Log.Now - _start;
        string left = s.TimeLeftSeconds is { } tl ? T($"   limit {TimeSpan.FromSeconds(tl):mm\\:ss}", $"   剩餘 {TimeSpan.FromSeconds(tl):mm\\:ss}") : "";
        _time.Text = $"{TimeSpan.FromSeconds(t):mm\\:ss}{left}";
    }
}
