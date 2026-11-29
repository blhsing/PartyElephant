using System.Linq;
using Godot;
using PartyElephant.Core;
using static PartyElephant.Game.Debug.DebugUi;

namespace PartyElephant.Game.Debug;

/// <summary>Debug finished screen: final ranking, who holds which gift, new game.</summary>
[Screen(ScreenKeys.Finished, Priority = ScreenRegistry.DebugPriority)]
public partial class DebugFinished : DebugScreen
{
    protected override void Build(SessionView? s, MarginContainer root)
    {
        if (s is null) return;
        var cols = HBox(40);
        root.AddChild(cols);
        var left = VBox(6);
        left.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        cols.AddChild(left);
        left.AddChild(Label(T("Thanks for playing!", "謝謝參與！"), 44, Accent));
        foreach (var p in s.Players.Where(p => p.Rank > 0).OrderBy(p => p.Rank))
            left.AddChild(Label($"{p.Rank}.  {p.Name}   {p.Points} {T("pts", "分")} {PlayerTags(p)}", 24, p.Left ? Dim : null));
        left.AddChild(Spacer());
        var row = HBox();
        row.AddChild(Button(T("New game (same players)", "新遊戲（相同玩家）"), () => Client.NewGame()));
        row.AddChild(Button(T("History…", "歷史紀錄…"), () => ScreenRouter.Instance.SetHostMenu(true)));
        left.AddChild(row);

        if (s.WhiteElephant is { } we && we.Gifts.Count > 0)
        {
            var right = VBox(6);
            right.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            cols.AddChild(right);
            right.AddChild(Label(T("Gifts", "禮物"), 36, Accent));
            var grid = new GridContainer { Columns = 4 };
            grid.AddThemeConstantOverride("h_separation", 12);
            foreach (var g in we.Gifts.OrderBy(g => g.Number))
            {
                var cell = VBox(2);
                var pic = new TextureRect { CustomMinimumSize = new Vector2(180, 135), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered };
                cell.AddChild(pic);
                Load(pic, g);
                cell.AddChild(Label($"#{g.Number} → {Name(s, g.OwnerId)}", 20));
                grid.AddChild(cell);
            }
            right.AddChild(Scroll(grid));
        }
    }

    private static async void Load(TextureRect rect, GiftView g)
    {
        var tex = await Photos.Get(g.GiftId, false, g.PhotoVersion);
        if (tex is not null && IsInstanceValid(rect)) rect.Texture = tex;
    }
}
