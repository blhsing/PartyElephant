using System;
using System.Linq;
using Godot;
using PartyElephant.Core;
using static PartyElephant.Game.Debug.DebugUi;

namespace PartyElephant.Game.Debug;

/// <summary>Debug round results: this round's places and points, the overall ranking, next.</summary>
[Screen(ScreenKeys.RoundResults, Priority = ScreenRegistry.DebugPriority)]
public partial class DebugRoundResults : DebugScreen
{
    protected override string Signature(SessionView s) => $"{s.LastResults?.Round}|{Math.Ceiling(s.PhaseEndsIn ?? 0)}|{s.Paused}";

    public override void OnEnter(SessionView? session)
    {
        base.OnEnter(session);
        AudioService.Sfx("drumroll_end");
    }

    protected override void Build(SessionView? s, MarginContainer root)
    {
        if (s is null) return;
        var cols = HBox(40);
        root.AddChild(cols);
        var left = VBox(6);
        left.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        cols.AddChild(left);
        var r = s.LastResults;
        string game = r is null ? "" : s.Minigame?.Id == r.MinigameId ? I18n.MinigameName(s.Minigame) : r.MinigameId;
        left.AddChild(Label(T($"Round {r?.Round} results — {game}", $"第 {r?.Round} 回合結果 — {game}"), 36, Accent));
        if (r is not null)
            foreach (var p in r.Placements.OrderBy(x => x.Place))
                left.AddChild(Label(T($"{p.Place}.  {Name(s, p.PlayerId)}   +{p.Points}", $"第 {p.Place} 名  {Name(s, p.PlayerId)}   +{p.Points}"), 26));

        var right = VBox(6);
        right.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        cols.AddChild(right);
        right.AddChild(Label(T("Ranking", "排名"), 36, Accent));
        foreach (var p in s.Players.Where(p => p.Rank > 0).OrderBy(p => p.Rank))
            right.AddChild(Label($"{p.Rank}.  {p.Name}   {p.Points} {T("pts", "分")} {PlayerTags(p)}", 24, p.Left ? Dim : null));
        right.AddChild(Spacer());
        var row = HBox();
        row.AddChild(Button(T("Next", "下一步"), () => Client.Next()));
        if (s.PhaseEndsIn is { } e) row.AddChild(Label(T($"continues in {Math.Ceiling(e)} s", $"{Math.Ceiling(e)} 秒後繼續"), 22, Dim));
        right.AddChild(row);
    }
}
