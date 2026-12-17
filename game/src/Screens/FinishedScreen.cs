using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Core;
using PartyElephant.Game.Ui;

namespace PartyElephant.Game.Screens;

/// <summary>End of the game: thanks, the final ranking and (after a white elephant) who went home with which gift.</summary>
[Screen(ScreenKeys.Finished)]
public partial class FinishedScreen : PeScreen
{
    private ToyTitle _title = null!;
    private Label _sub = null!, _rankTitle = null!, _giftTitle = null!;
    private PanelBox _rankPanel = null!, _giftPanel = null!;
    private RankBoard _board = null!;
    private HFlowContainer _gifts = null!;
    private CandyButton _new = null!, _history = null!, _quit = null!;
    private string _sig = "";
    private ScrollContainer _giftScroll = null!;
    private double _scrollT;

    public override void OnEnter(SessionView? session)
    {
        var bg = new Backdrop();
        bg.Glow(Pal.Gold, 0.2f);
        bg.Drift!.Props = [("tree", 0.03f, 230), ("snowman", 0.97f, 200), ("gift_blue", 0.09f, 110)];
        AddChild(bg);
        _title = new ToyTitle(T("finished.title"), 92);
        _title.Anchor(0, 0, 1, 0, 0, 84, 0, 204);
        AddChild(_title);
        _sub = Kit.Text("", 32, Pal.Snow, true, 8, null, HorizontalAlignment.Center);
        _sub.Anchor(0, 0, 1, 0, 0, 200, 0, 242);
        AddChild(_sub);

        _rankPanel = PanelBox.Night();
        _rankPanel.SetPad(22, 44, 22, 20);
        _rankTitle = _rankPanel.Title("", Pal.Gold.Darker(0.1f), 32, 34);
        AddChild(_rankPanel);
        _board = new RankBoard { MaxRowHeight = 66, RowGap = 8, ColGap = 16 };
        _rankPanel.AddChild(_board);

        _giftPanel = PanelBox.Cream(Pattern.Dots);
        _giftPanel.SetPad(22, 44, 14, 16);
        _giftTitle = _giftPanel.Title("", Pal.Red, 32, 34);
        _giftPanel.Corner("bow_red", 1, 120, new Vector2(-30, 10), 10);
        AddChild(_giftPanel);
        _gifts = new HFlowContainer();
        _gifts.AddThemeConstantOverride("h_separation", 14);
        _gifts.AddThemeConstantOverride("v_separation", 14);
        _giftScroll = Kit.Scroll(Kit.Margin(_gifts, 6, 12, 14, 8));
        _giftPanel.AddChild(_giftScroll);

        var bar = Kit.H(18);
        bar.Alignment = BoxContainer.AlignmentMode.Center;
        bar.Anchor(0, 1, 1, 1, 44, -122, -44, -26);
        AddChild(bar);
        _history = new CandyButton("", Candy.Neutral, 32, "history", () => HostMenuScreen.Open(HostMenuScreen.Tab.History));
        _quit = new CandyButton("", Candy.Neutral, 32, "door", () =>
            Modal.Confirm(this, T("menu.quit"), T("menu.quitConfirm"), T("menu.quit"), () => App.Instance.Quit(), Candy.Danger));
        _new = new CandyButton("", Candy.Primary, 40, "refresh", () => Client.NewGame());
        foreach (var b in new Control[] { _history, _quit, _new }) { b.SizeFlagsVertical = SizeFlags.ShrinkCenter; bar.AddChild(b); }
        Relabel();
        AudioService.Music("title");
        Ready += () =>
        {
            Fx.Burst(this, new Vector2(Size.X * 0.2f, Size.Y * 0.8f), 90, new Vector2(0.4f, -1), 1200);
            Fx.Burst(this, new Vector2(Size.X * 0.8f, Size.Y * 0.8f), 90, new Vector2(-0.4f, -1), 1200);
            _new.GrabFocus();
        };
    }

    public override void OnLanguageChanged() { Relabel(); _sig = ""; if (Session is { } s) OnSession(s); }

    private void Relabel()
    {
        _title.Text = T("finished.title");
        _rankTitle.Text = T("finished.ranking");
        _giftTitle.Text = T("finished.gifts");
        _new.Text = T("finished.newGame");
        _history.Text = T("menu.history");
        _quit.Text = T("menu.quit");
    }

    public override void OnSession(SessionView s)
    {
        var gifts = s.WhiteElephant?.Gifts ?? [];
        string sig = $"{s.GameId}|{gifts.Count}|{string.Join(',', gifts.Select(g => $"{g.GiftId}{g.OwnerId}{g.PhotoVersion}"))}|{I18n.Language}";
        if (sig == _sig) { ApplyPrices(gifts); return; }
        _sig = sig;
        _sub.Text = s.EndedByTimeLimit ? T("finished.timeLimit") : T("finished.subtitle");
        bool hasGifts = gifts.Count > 0;
        _giftPanel.Visible = hasGifts;
        if (hasGifts)
        {
            int cols = s.Players.Count > 18 ? 3 : s.Players.Count > 12 ? 2 : 1;
            float split = cols == 3 ? 1150 : cols == 2 ? 900 : 760;
            _rankPanel.Anchor(0, 0, 0, 1, 44, 300, split, -146);
            _giftPanel.Anchor(0, 0, 1, 1, split + 36, 300, -44, -146);
            _board.MaxColumns = cols;
            _board.ForceColumns = cols;
        }
        else
        {
            _rankPanel.Anchor(0, 0, 1, 1, 160, 300, -160, -146);
            _board.MaxColumns = 3;
            _board.ForceColumns = 0;
        }
        var ranked = s.Players.OrderBy(p => p.Rank == 0 ? 999 : p.Rank).ThenBy(p => p.JoinSeq).ToList();

        _board.Build(s, ranked);
        foreach (var (id, row) in _board.Rows)
        {
            var p = ranked.First(x => x.Id == id);
            row.Badge = p.Rank;
            row.Total = p.Points;
        }
        void Place() => _board.Arrange(ranked.Select(p => p.Id).ToList(), false);
        Callable.From(Place).CallDeferred();

        Kit.Clear(_gifts);
        _frameOf.Clear();
        if (!hasGifts) return;
        var slots = Players.Slots(s);
        int n = gifts.Count;
        int pc = s.Players.Count;
        // the largest frames that show every gift without scrolling; below 150 px the list scrolls by itself instead
        float split2 = pc > 18 ? 1150 : pc > 12 ? 900 : 760;
        float areaW = 1920 - 44 - (split2 + 36) - 76, areaH = 1080 - 300 - 146 - 84;
        float w = 0;
        for (int c = 1; c <= n; c++)
        {
            int r = (n + c - 1) / c;
            w = Math.Max(w, Math.Min((areaW - (c - 1) * 14) / c, (areaH - (r - 1) * 14) / r * 0.84f));
        }
        w = Mathf.Clamp(MathF.Floor(w), 150, 330);
        foreach (var g in gifts.OrderBy(g => g.Number))
        {
            var owner = Players.Find(s, g.OwnerId);
            var frame = new GiftFrame { CustomMinimumSize = new Vector2(w, w / 0.84f) };
            frame.SetGift(g.GiftId, g.PhotoVersion, g.Number, owner?.Name ?? "—", owner is null ? null : Kit.Portrait(owner.AvatarId),
                owner is null ? -1 : slots.GetValueOrDefault(owner.Id), g.StealCount, false);
            frame.Cropped = GiftCrop.Using(g);
            frame.Bonus = g.Bonus;
            _gifts.AddChild(frame);
            _frameOf[g.GiftId] = frame;
        }
        ApplyPrices(gifts);
    }

    private readonly System.Collections.Generic.Dictionary<string, GiftFrame> _frameOf = new();

    /// <summary>AI price tags (docs/GIFT_PRICE_PLAN.md): a late estimate pops onto its frame here too.</summary>
    private void ApplyPrices(System.Collections.Generic.IReadOnlyList<GiftView> gifts)
    {
        foreach (var g in gifts)
            if (_frameOf.TryGetValue(g.GiftId, out var f) && IsInstanceValid(f)) f.SetPrice(g.PriceStatus, g.Price);
    }

    public override void _Process(double delta)
    {
        // a long gift list scrolls by itself (down, pause, back up) so the TV shows every gift without the host
        var bar = _giftScroll.GetVScrollBar();
        double max = bar.MaxValue - bar.Page;
        if (!_giftPanel.Visible || max <= 4) return;
        if (_giftScroll.GetGlobalRect().HasPoint(GetGlobalMousePosition())) return; // the host is looking: hands off
        _scrollT += delta;
        double travel = max / 60.0, period = 2 * (travel + 3);
        double t = _scrollT % period;
        double pos = t < 3 ? 0 : t < 3 + travel ? (t - 3) * 60 : t < 6 + travel ? max : max - (t - 6 - travel) * 60;
        _giftScroll.ScrollVertical = (int)Math.Clamp(pos, 0, max);
    }
}
