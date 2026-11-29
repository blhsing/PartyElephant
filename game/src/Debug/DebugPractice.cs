using System.Linq;
using Godot;
using PartyElephant.Core;
using static PartyElephant.Game.Debug.DebugUi;

namespace PartyElephant.Game.Debug;

/// <summary>Debug practice overlay: minigame, rules key, ready list, force start. Drawn over the practice sandbox.</summary>
[Screen(ScreenKeys.Practice, Priority = ScreenRegistry.DebugPriority)]
public partial class DebugPractice : DebugScreen
{
    protected override bool Opaque => false;
    protected override int Margin => 24;

    protected override string Signature(SessionView s) =>
        $"{s.Round}|{s.Minigame?.Id}|{string.Join(',', s.Players.Select(p => $"{p.Id}{p.Ready}{p.Playing}{p.Left}"))}";

    protected override void Build(SessionView? s, MarginContainer root)
    {
        if (s is null) return;
        var col = VBox(8);
        col.MouseFilter = MouseFilterEnum.Ignore;
        root.AddChild(col);
        var top = VBox(4);
        top.AddChild(Label(T($"PRACTICE — round {s.Round}/{s.Rounds}: {I18n.MinigameName(s.Minigame)}",
                             $"練習 — 第 {s.Round}/{s.Rounds} 回合：{I18n.MinigameName(s.Minigame)}"), 34, Accent));
        if (s.RulesKey is { } rk) top.AddChild(Wrap(I18n.T(rk, T($"(rules text '{rk}')", $"（規則文字 '{rk}'）")), 22));
        if (s.Minigame is { } mg) top.AddChild(Label(T($"controls: {mg.Controls}   layout: {mg.Layout}", $"操作：{mg.Controls}   畫面：{mg.Layout}"), 20, Dim));
        var players = s.Players.Where(p => p.Playing).ToList();
        int ready = players.Count(p => p.Ready);
        var row = HBox();
        row.AddChild(Label(T($"Ready {ready}/{players.Count}", $"已準備 {ready}/{players.Count}"), 26));
        row.AddChild(Button(T("Force start", "強制開始"), () => Client.ForceStart()));
        top.AddChild(row);
        var chips = new HFlowContainer();
        chips.AddThemeConstantOverride("h_separation", 12);
        foreach (var p in players) chips.AddChild(Label((p.Ready ? "✔ " : "… ") + p.Name, 20, p.Ready ? Good : Dim));
        top.AddChild(chips);
        var panel = Panel(top, new Color(0.08f, 0.07f, 0.12f, 0.8f));
        col.AddChild(panel);
    }
}
