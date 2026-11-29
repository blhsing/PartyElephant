using System.Linq;
using Godot;
using PartyElephant.Core;
using static PartyElephant.Game.Debug.DebugUi;

namespace PartyElephant.Game.Debug;

/// <summary>Debug white elephant: turn, queue, gift grid with photos, retake / cancel turn.</summary>
[Screen(ScreenKeys.WhiteElephant, Priority = ScreenRegistry.DebugPriority)]
public partial class DebugWhiteElephant : DebugScreen
{
    protected override string Signature(SessionView s) =>
        s.WhiteElephant is { } we
            ? $"{we.CurrentPlayerId}|{we.Turn}|{we.Gifts.Count}|{we.Log.Count}|{we.RetakeGiftId}|{string.Join(',', we.Gifts.Select(g => g.PhotoVersion))}|{s.Paused}"
            : "none";

    public override void OnGameEvent(string name, System.Text.Json.JsonElement data)
    {
        if (name == "steal") AudioService.Sfx("steal_whoosh");
        else if (name == "photoAdded") AudioService.Sfx("gift_reveal");
        else if (name == "weTurn") AudioService.Sfx("ui_turn");
    }

    protected override void Build(SessionView? s, MarginContainer root)
    {
        if (s?.WhiteElephant is not { } we) return;
        var c = Client;
        var v = VBox(8);
        root.AddChild(v);
        v.AddChild(Label(T("White elephant", "交換禮物"), 40, Accent));
        string turn = we.Turn switch
        {
            WeTurnState.Choosing => T("chooses: unwrap or steal", "選擇：拆禮物或搶禮物"),
            WeTurnState.AwaitingPhoto => T("unwraps — waiting for the photo from any phone", "拆禮物中 — 等待任一手機拍照"),
            _ => T("done", "完成"),
        };
        v.AddChild(Label($"{Name(s, we.CurrentPlayerId)}: {turn}", 30));
        v.AddChild(Label(T($"Queue: {string.Join(", ", we.Queue.Select(id => Name(s, id)))}   wrapped: {we.Wrapped}   steal limit {we.StealLimit} ({we.StealLimitScope})",
                           $"順序：{string.Join("、", we.Queue.Select(id => Name(s, id)))}   未拆：{we.Wrapped}   搶奪上限 {we.StealLimit}（{we.StealLimitScope}）"), 20, Dim));
        if (we.RetakeGiftId is { } rt) v.AddChild(Label(T($"Retake requested for {rt}: the next photo replaces it", $"已要求重拍 {rt}：下一張照片會取代"), 22, Accent));
        var actions = HBox();
        actions.AddChild(Button(T("Cancel / skip turn", "取消／略過此輪"), () => c.WeCancelTurn()));
        if (we.RetakeGiftId is not null) actions.AddChild(Button(T("Cancel retake", "取消重拍"), () => c.Retake(null)));
        v.AddChild(actions);

        var grid = new GridContainer { Columns = 6 };
        grid.AddThemeConstantOverride("h_separation", 14);
        grid.AddThemeConstantOverride("v_separation", 14);
        foreach (var g in we.Gifts.OrderBy(g => g.Number))
        {
            var cell = VBox(4);
            var pic = new TextureRect
            {
                CustomMinimumSize = new Vector2(220, 165),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            };
            cell.AddChild(pic);
            LoadThumb(pic, g);
            bool stealable = we.Stealable.Contains(g.GiftId);
            cell.AddChild(Label($"#{g.Number} {Name(s, g.OwnerId)}", 22, stealable ? Good : null));
            cell.AddChild(Label(T($"stolen {g.StealCount}×{(g.Locked ? " · locked" : "")}", $"被搶 {g.StealCount} 次{(g.Locked ? "・鎖定" : "")}"), 18, Dim));
            cell.AddChild(Button(T("Retake photo", "重拍照片"), () => c.Retake(g.GiftId)));
            grid.AddChild(Panel(cell));
        }
        v.AddChild(Scroll(grid));
        string Gift(string id) => we.Gifts.FirstOrDefault(g => g.GiftId == id) is { } g ? $"#{g.Number}" : id;
        var log = string.Join("   ·   ", we.Log.TakeLast(6).Select(e => e.Act == "steal"
            ? T($"{Name(s, e.PlayerId)} stole {Gift(e.GiftId)} from {Name(s, e.FromPlayerId)}", $"{Name(s, e.PlayerId)} 從 {Name(s, e.FromPlayerId)} 搶走 {Gift(e.GiftId)}")
            : T($"{Name(s, e.PlayerId)} unwrapped {Gift(e.GiftId)}", $"{Name(s, e.PlayerId)} 拆開 {Gift(e.GiftId)}")));
        if (log.Length > 0) v.AddChild(Wrap(log, 16, Dim));
    }

    private static async void LoadThumb(TextureRect rect, GiftView g)
    {
        var tex = await Photos.Get(g.GiftId, full: false, g.PhotoVersion);
        if (tex is not null && IsInstanceValid(rect)) rect.Texture = tex;
    }
}
