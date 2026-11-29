using System.Linq;
using Godot;
using PartyElephant.Core;
using static PartyElephant.Game.Debug.DebugUi;

namespace PartyElephant.Game.Debug;

/// <summary>Debug podium: top three, full ranking, per-round points, next.</summary>
[Screen(ScreenKeys.Podium, Priority = ScreenRegistry.DebugPriority)]
public partial class DebugPodium : DebugScreen
{
    protected override string Signature(SessionView s) => $"{s.Version}";

    public override void OnEnter(SessionView? session)
    {
        base.OnEnter(session);
        AudioService.Sfx("applause");
    }

    protected override void Build(SessionView? s, MarginContainer root)
    {
        if (s is null) return;
        var v = VBox(10);
        root.AddChild(v);
        v.AddChild(Label(T("Podium", "頒獎台") + (s.EndedByTimeLimit ? T(" (time limit)", "（時間到）") : ""), 44, Accent));
        var ranked = s.Players.Where(p => p.Rank > 0).OrderBy(p => p.Rank).ToList();
        var top = HBox(40);
        foreach (var p in ranked.Take(3))
        {
            var b = VBox(2);
            b.AddChild(Label($"#{p.Rank}", 40, Accent));
            b.AddChild(Label(p.Name, 34));
            b.AddChild(Label($"{p.Points} {T("pts", "分")}", 26, Dim));
            top.AddChild(Panel(b));
        }
        v.AddChild(top);
        v.AddChild(Spacer());
        var table = new GridContainer { Columns = 4 };
        table.AddThemeConstantOverride("h_separation", 30);
        foreach (var p in ranked)
        {
            table.AddChild(Label($"{p.Rank}.", 22));
            table.AddChild(Label($"{p.Name} {PlayerTags(p)}", 22));
            table.AddChild(Label($"{p.Points} ({p.SquaredPoints})", 22, Dim));
            table.AddChild(Label(string.Join(" ", p.RoundPoints.Select(x => x?.ToString() ?? "-")), 22, Dim));
        }
        v.AddChild(Scroll(table));
        var next = Button(s.Settings.WhiteElephant ? T("Next: white elephant", "下一步：交換禮物") : T("Finish", "結束"), () => Client.Next());
        next.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        v.AddChild(next);
    }
}
