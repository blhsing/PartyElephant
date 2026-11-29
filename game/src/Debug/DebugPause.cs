using System;
using System.Linq;
using Godot;
using PartyElephant.Core;
using static PartyElephant.Game.Debug.DebugUi;

namespace PartyElephant.Game.Debug;

/// <summary>Debug pause overlay: reasons, resume countdown, kick (only while paused), resume.</summary>
[Screen(ScreenKeys.Pause, Priority = ScreenRegistry.DebugPriority)]
public partial class DebugPause : DebugScreen
{
    protected override string Signature(SessionView s) =>
        $"{s.Paused}|{Math.Ceiling(s.ResumeIn ?? 0)}|{string.Join(',', s.PauseReasons.Select(r => $"{r.Reason}{r.PlayerId}"))}|{string.Join(',', s.Players.Select(p => $"{p.Id}{p.Left}"))}";

    protected override void Build(SessionView? s, MarginContainer root)
    {
        if (s is null) return;
        var v = VBox(10);
        v.Alignment = BoxContainer.AlignmentMode.Center;
        root.AddChild(v);
        if (!s.Paused && s.ResumeIn is > 0)
        {
            var l = Label(T($"Resuming in {Math.Ceiling(s.ResumeIn.Value)}…", $"{Math.Ceiling(s.ResumeIn.Value)} 秒後繼續…"), 72, Accent);
            l.HorizontalAlignment = HorizontalAlignment.Center;
            v.AddChild(l);
            return;
        }
        var title = Label(T("PAUSED", "暫停"), 80, Accent);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        v.AddChild(title);
        foreach (var r in s.PauseReasons)
        {
            var l = Label(PauseReasonText(s, r), 28);
            l.HorizontalAlignment = HorizontalAlignment.Center;
            v.AddChild(l);
        }
        var row = HBox();
        row.Alignment = BoxContainer.AlignmentMode.Center;
        row.AddChild(Button(T("Resume", "繼續"), () => Client.Resume()));
        row.AddChild(Button(T("Menu (Esc)", "選單（Esc）"), () => ScreenRouter.Instance.SetHostMenu(true)));
        v.AddChild(row);
        v.AddChild(Spacer(20));
        var kickTitle = Label(T("Kick a player:", "踢出玩家："), 24, Dim);
        kickTitle.HorizontalAlignment = HorizontalAlignment.Center;
        v.AddChild(kickTitle);
        var flow = new HFlowContainer { Alignment = FlowContainer.AlignmentMode.Center };
        flow.AddThemeConstantOverride("h_separation", 8);
        flow.AddThemeConstantOverride("v_separation", 8);
        foreach (var p in s.Players.Where(p => !p.Left))
        {
            var id = p.Id;
            flow.AddChild(Button("✕ " + p.Name, () => Client.Kick(id)));
        }
        v.AddChild(flow);
    }
}
