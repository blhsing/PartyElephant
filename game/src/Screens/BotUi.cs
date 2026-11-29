using System;
using System.Linq;
using Godot;
using PartyElephant.Core;
using PartyElephant.Core.Contracts;
using PartyElephant.Game.Ui;

namespace PartyElephant.Game.Screens;

/// <summary>Bot helpers shared by the lobby and the host menu (PLAN §3 "Bots").</summary>
public static class BotUi
{
    public static string SkillName(BotSkill s) => I18n.T("bots.skill." + s.ToString().ToLowerInvariant());

    public static Color SkillColor(BotSkill? s) => s switch
    {
        BotSkill.Easy => Pal.Pine, BotSkill.Hard => Pal.Tangerine, BotSkill.Expert => Pal.Red, _ => Pal.Ice,
    };

    /// <summary>Per-bot skill picker: follow the global setting, or Easy … Expert (host command <c>botSkill</c>).</summary>
    public static void PickSkill(Node host, int playerId)
    {
        var s = GameClient.Instance.Session;
        var p = s?.Players.FirstOrDefault(x => x.Id == playerId);
        if (s is null || p is not { IsBot: true, Left: false }) return;
        var m = Modal.Show(host, I18n.T("bots.skillOf", ("name", p.Name)), Pal.Grape, 1040);
        var row = new HFlowContainer { Alignment = FlowContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("h_separation", 14);
        row.AddThemeConstantOverride("v_separation", 12);
        void Add(string label, BotSkill? skill, bool selected)
        {
            var b = new CandyButton(label, Candy.Neutral, 30) { Selected = selected };
            b.Pressed += () =>
            {
                GameClient.Instance.Request("botSkill", new { playerId, skill = skill?.ToString().ToLowerInvariant() });
                m.Close();
            };
            row.AddChild(b);
        }
        Add(I18n.T("bots.followGlobal", ("skill", SkillName(s.Settings.BotSkill))), null, p.BotSkillOverride is null);
        foreach (var sk in Enum.GetValues<BotSkill>()) Add(SkillName(sk), sk, p.BotSkillOverride == sk);
        m.Body.AddChild(Kit.Wrap(I18n.T("bots.skillHint"), 28, Pal.InkSoft, false, HorizontalAlignment.Center));
        m.Body.AddChild(row);
        m.Buttons.AddChild(new CandyButton(I18n.T("common.close"), Candy.Neutral, 30, "back", m.Close) { ClickSfx = "ui_back" });
    }
}
