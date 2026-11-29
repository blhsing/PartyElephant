using Godot;
using PartyElephant.Core;
using PartyElephant.Game.Ui;

namespace PartyElephant.Game.Screens;

/// <summary>
/// Title card of the current minigame: round badge, toy-letter name and a "Round n / N" tag. Big (practice,
/// countdown) or compact (playing HUD).
/// </summary>
public partial class RoundHeader : HBoxContainer
{
    private readonly bool _big;
    private string _sig = "";
    /// <summary>Letters stamp in one by one (off where the header must be readable at once).</summary>
    public bool Stamp { get; set; } = true;

    public RoundHeader(bool big)
    {
        _big = big;
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", big ? 18 : 10);
        Alignment = AlignmentMode.Center;
    }

    public RoundHeader() : this(true) { }

    public void Update(SessionView s, string? tagKey = null)
    {
        var mg = s.Minigame;
        if (mg is null) return;
        string sig = $"{mg.Id}|{s.Round}|{s.Rounds}|{s.LastRound}|{I18n.Language}|{tagKey}";
        if (sig == _sig) return;
        _sig = sig;
        Kit.Clear(this);
        AddChild(Widgets.Badge(mg.Id, _big ? 150 : 76));
        string name = I18n.MinigameName(mg);
        string other = I18n.IsZh ? mg.NameEn : mg.NameZh;
        var col = Kit.V(_big ? -14 : -8);
        col.Alignment = BoxContainer.AlignmentMode.Center;
        if (_big)
        {
            var title = new ToyTitle(name, 92) { SizeFlagsHorizontal = SizeFlags.ShrinkBegin, StampIn = Stamp };
            col.AddChild(title);
        }
        else
        {
            var l = Kit.Text(name, 38, Pal.Snow, true, 12);
            col.AddChild(l);
        }
        var tags = Kit.H(10);
        var round = PanelBox.Chip(s.LastRound ? Pal.Red : Pal.Midnight, 14, 3);
        round.SetPad(14, 0, 14, 2);
        round.AddChild(Kit.Text(s.LastRound ? I18n.T("hud.lastRound") : I18n.T("hud.round", ("n", s.Round), ("total", s.Rounds)), _big ? 28 : 24, Pal.Snow, true, 6));
        tags.AddChild(round);
        if (tagKey is not null)
        {
            var tag = PanelBox.Chip(Pal.Gold, 14, 3);
            tag.SetPad(14, 0, 14, 2);
            tag.AddChild(Kit.Text(I18n.T(tagKey), _big ? 28 : 24, Pal.Ink, true));
            tags.AddChild(tag);
        }
        if (_big)
        {
            var o = Kit.Text(other, 28, new Color(1, 1, 1, 0.9f), true, 8);
            tags.AddChild(o);
        }
        col.AddChild(tags);
        AddChild(col);
    }
}
