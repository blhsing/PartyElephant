using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using PartyElephant.Core;
using PartyElephant.Game.Ui;

namespace PartyElephant.Game.Screens;

/// <summary>
/// White elephant gift exchange (PLAN §5): a grid gallery with one polaroid per player (their current gift photo, a
/// wrapped box while they wait, a camera while the photo is awaited), whose turn it is, the jump-in countdown, steal
/// pips and padlocks, unwrap / steal moments, the queue, and host controls (skip, Retake per gift). Hovering a
/// thumbnail opens a large preview on the side of the screen that leaves the thumbnail visible and is bigger.
/// </summary>
[Screen(ScreenKeys.WhiteElephant)]
public partial class WhiteElephantScreen : PeScreen
{
    private Backdrop _bg = null!;
    private Control _gallery = null!, _fx = null!;
    private PanelBox _banner = null!, _side = null!, _preview = null!;
    private HBoxContainer _bannerRow = null!;
    private VBoxContainer _queue = null!, _info = null!, _actions = null!;
    private Label _queueTitle = null!, _previewCaption = null!;
    private TextureRect _previewPic = null!;
    private CandyButton _retake = null!, _crop = null!, _hidePrice = null!;
    private PriceReceipt _receipt = null!;
    private string _receiptSig = "";
    private readonly Dictionary<int, GiftFrame> _frames = new();
    private List<int> _order = new();
    private string _bannerSig = "", _sideSig = "", _layoutSig = "";
    private readonly HashSet<string> _locked = new();
    private GiftFrame? _hover;
    private string? _previewGift;
    private int _previewVersion = -1;
    private double _jumpEndsAt = -1, _t;
    private Label? _jumpNumber;
    private Control? _jumpRing;
    private readonly List<(Vector2 from, Vector2 to, double start, Texture2D? tex)> _flights = new();
    private bool _doneShown;
    private Characters.AvatarPortrait? _bannerFace;

    public override void OnEnter(SessionView? session)
    {
        _bg = new Backdrop(true, false);
        _bg.Glow(Pal.Pink, 0.18f);
        _bg.Garland!.Baubles = false;
        _bg.Garland.Sag = 30;
        AddChild(_bg);

        var title = new ToyTitle(T("we.title"), 58) { Name = "Title" };
        title.Anchor(0, 0, 0, 0, 24, 100, 560, 220);
        AddChild(title);

        _banner = PanelBox.Cream(Pattern.Dots);
        _banner.SetPad(22, 10, 26, 12);
        _banner.Anchor(0, 0, 1, 0, 580, 98, -40, 222);
        _banner.Corner("bow_red", 1, 110, new Vector2(-24, 6), 12);
        AddChild(_banner);
        _bannerRow = Kit.H(18);
        _banner.AddChild(_bannerRow);

        _gallery = new Control { MouseFilter = MouseFilterEnum.Ignore };
        _gallery.Anchor(0, 0, 1, 1, 40, 252, -400, -30);
        _gallery.Resized += () => { _layoutSig = ""; if (Session is { } s) LayoutGallery(s); };
        AddChild(_gallery);

        _side = PanelBox.Night();
        _side.SetPad(18, 44, 18, 18);
        _side.Anchor(1, 0, 1, 1, -372, 262, -40, -30);
        _queueTitle = _side.Title(T("we.queue"), Pal.Grape, 30, 28);
        AddChild(_side);
        _queue = Kit.V(8);
        _info = Kit.V(8);
        _actions = Kit.V(10);
        _side.AddChild(Kit.V(12, _queue, Kit.Spacer(0, 0, true), _info, _actions));

        _fx = new Control { MouseFilter = MouseFilterEnum.Ignore }.Full();
        _fx.Draw += DrawFx;
        AddChild(_fx);

        _retake = new CandyButton(T("we.retake"), Candy.Gold, 24, "camera", OnRetake) { Visible = false };
        _crop = new CandyButton("", Candy.Neutral, 22, "crop", OnCrop) { Visible = false };
        _hidePrice = new CandyButton("", Candy.Steal, 22, null, OnHidePrice) { Visible = false };
        AddChild(_hidePrice);
        AddChild(_crop);
        AddChild(_retake);

        _preview = new PanelBox().Fill(Pal.Snow, new Color("FBF3E4")).Radius(26).Border(6).Ring(0).Shadow(26, 12, 0.5f).Sticker(4);
        _preview.MouseFilter = MouseFilterEnum.Ignore;
        _preview.Visible = false;
        _previewPic = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore };
        _previewCaption = Kit.Text("", 34, Pal.Ink, true, 0, null, HorizontalAlignment.Center);
        _previewCaption.ClipText = true;
        _preview.Pad = 0;
        var holder = new Control { MouseFilter = MouseFilterEnum.Ignore };
        holder.AddChild(_previewPic);
        holder.AddChild(_previewCaption);
        _receipt = new PriceReceipt();
        holder.AddChild(_receipt);
        _preview.AddChild(holder);
        AddChild(_preview);
        AudioService.Music("title");
    }

    public override void OnLanguageChanged()
    {
        ((ToyTitle)FindChild("Title", false, false)).Text = T("we.title");
        _queueTitle.Text = T("we.queue");
        _retake.Text = T("we.retake");
        _crop.Text = "";
        _bannerSig = _sideSig = _layoutSig = "";
        if (Session is { } s) OnSession(s);
    }

    // ================================================================ session → widgets

    public override void OnSession(SessionView s)
    {
        if (s.WhiteElephant is not { } we) return;
        // everyone who takes part, in turn order; then anyone else who holds a gift
        // humans only: bots never take part in the white elephant (PLAN §3)
        var order = we.Order.Where(id => Players.Find(s, id) is not { IsBot: true }).ToList();
        foreach (var g in we.Gifts) if (g.OwnerId is { } o && !order.Contains(o) && Players.Find(s, o) is not { IsBot: true }) order.Add(o);
        if (!order.SequenceEqual(_order))
        {
            _order = order;
            foreach (var id in _frames.Keys.Where(id => !order.Contains(id)).ToList()) { _frames[id].QueueFree(); _frames.Remove(id); }
            int i = 0;
            foreach (int id in order)
            {
                if (!_frames.ContainsKey(id))
                {
                    var f = new GiftFrame { Wobble = i * 1.3f };
                    _frames[id] = f;
                    _gallery.AddChild(f);
                    Kit.Pop(f, Math.Min(i * 0.03, 0.8), 0.5f);
                }
                i++;
            }
            _layoutSig = "";
        }
        LayoutGallery(s);

        var slots = Players.Slots(s);
        int idx = 0;
        foreach (int id in _order)
        {
            var f = _frames[id];
            var p = Players.Find(s, id);
            string name = p?.Name ?? "#" + id;
            var portrait = p is null ? null : Kit.Portrait(p.AvatarId);
            int slot = slots.GetValueOrDefault(id);
            var gift = we.Gifts.FirstOrDefault(g => !g.Bonus && g.OwnerId == id);
            f.Bonus = we.Gifts.Any(g => g.Bonus && g.OwnerId == id);
            bool current = we.CurrentPlayerId == id;
            if (gift is not null)
            {
                bool wasPhoto = f.GiftId == gift.GiftId;
                f.SetGift(gift.GiftId, gift.PhotoVersion, gift.Number, name, portrait, slot, gift.StealCount, gift.Locked,
                    we.StealLimitScope == StealLimitScope.PerGift ? we.StealLimit : 0);
                f.Cropped = GiftCrop.Using(gift);
                f.SetPrice(gift.PriceStatus, gift.Price);
                f.TooltipText = f.Cropped ? T("crop.cropped") : "";
                if (!wasPhoto && IsInsideTree() && _t > 1) Kit.Punch(f, 1.12f);
            }
            else if (current && we.Turn == WeTurnState.AwaitingPhoto)
            {
                if (f.State != GiftFrame.Mode.Awaiting) f.SetAwaiting(T("we.waitingPhotoShort"));
                f.SetOwner(name, portrait, slot);
            }
            else if (we.TimesRobbed.GetValueOrDefault(id) > 0 || we.Gifts.Any(g => g.OwnerHistory.Contains(id)))
            {
                if (f.State != GiftFrame.Mode.Empty) f.SetEmpty(T("we.robbed"));
                f.SetOwner(name, portrait, slot);
            }
            else
            {
                if (f.State != GiftFrame.Mode.Wrapped) f.SetWrapped(Kit.GiftProps[idx % Kit.GiftProps.Length]);
                f.SetOwner(name, portrait, slot);
            }
            bool stealable = gift is not null && we.Turn == WeTurnState.Choosing && we.Stealable.Contains(gift.GiftId);
            bool eligible = we.Turn == WeTurnState.JumpWindow && we.JumpEligible.Contains(id);
            bool next = we.Turn == WeTurnState.JumpWindow && we.NextInLineId == id;
            f.Glow = current || next ? Pal.Gold : stealable ? Pal.Grape : eligible ? Pal.Ice : new Color(0, 0, 0, 0);
            f.Modulate = p is { Left: true } ? new Color(1, 1, 1, 0.55f) : Colors.White;
            idx++;
        }

        foreach (var g in we.Gifts)
            if (g.Locked && _locked.Add(g.GiftId) && _t > 1) AudioService.Sfx("gift_locked");

        _jumpEndsAt = we.Turn == WeTurnState.JumpWindow && we.JumpSecondsLeft is { } js && !s.Paused ? Log.Now + js : -1;
        BuildBanner(s, we);
        BuildSide(s, we);
        if (we.Turn == WeTurnState.Done && !_doneShown)
        {
            _doneShown = true;
            Flash(T("we.done"), Pal.Gold);
            Fx.Burst(this, new Vector2(Size.X * 0.3f, Size.Y * 0.8f), 100, new Vector2(0.4f, -1), 1200);
            Fx.Burst(this, new Vector2(Size.X * 0.7f, Size.Y * 0.8f), 100, new Vector2(-0.4f, -1), 1200);
            AudioService.Sfx("cheer_big");
        }
    }

    private void LayoutGallery(SessionView s)
    {
        int n = _order.Count;
        var area = _gallery.Size;
        string sig = $"{n}|{area}";
        if (n == 0 || area.X < 10 || sig == _layoutSig) return;
        bool first = _layoutSig.Length == 0;
        _layoutSig = sig;
        const float aspect = 0.84f, top = 14;
        float gap = n > 24 ? 14 : n > 12 ? 18 : 24;
        float bestW = 0;
        int cols = 1;
        for (int c = 1; c <= n; c++)
        {
            int rows = (n + c - 1) / c;
            float w = Math.Min((area.X - gap * (c - 1)) / c, (area.Y - top - gap * (rows - 1)) / rows * aspect);
            if (w > bestW + 0.5f) { bestW = w; cols = c; }
        }
        float cw = Math.Min(bestW, 330), ch = cw / aspect;
        int rowsN = (n + cols - 1) / cols;
        float totalH = rowsN * ch + (rowsN - 1) * gap;
        float y0 = top + Math.Max(0, (area.Y - top - totalH) / 2);
        for (int i = 0; i < n; i++)
        {
            int row = i / cols, col = i % cols;
            int inRow = row == rowsN - 1 ? n - row * cols : cols;
            float rowW = inRow * cw + (inRow - 1) * gap;
            var f = _frames[_order[i]];
            f.Position = new Vector2((area.X - rowW) / 2 + col * (cw + gap), y0 + row * (ch + gap));
            f.Size = new Vector2(cw, ch);
            f.PivotOffset = f.Size / 2;
        }
    }

    private void BuildBanner(SessionView s, WhiteElephantView we)
    {
        string sig = $"{we.CurrentPlayerId}|{we.Turn}|{we.NextInLineId}|{we.JumpedBy}|{we.RetakeGiftId}|{we.CanUnwrap}|{we.BonusWinnerId}|{we.BonusPending}|{we.BonusMode}|{I18n.Language}|{s.Players.Count}";
        if (sig == _bannerSig) return;
        _bannerSig = sig;
        Kit.Clear(_bannerRow);
        _jumpNumber = null;
        _jumpRing = null;
        _bannerFace = null;
        var slots = Players.Slots(s);
        int? who = we.Turn == WeTurnState.JumpWindow ? we.NextInLineId : we.CurrentPlayerId;
        var p = Players.Find(s, who);
        string line1, line2;
        string icon = "gift";
        Color iconColor = Pal.Red;
        switch (we.Turn)
        {
            case WeTurnState.Choosing:
                line1 = T("we.turnOf", ("name", p?.Name ?? "?"));
                line2 = we.JumpedBy == who && we.JumpedOver is { } over ? T("we.jumped", ("name", p?.Name ?? "?")) + "  " + T(we.CanUnwrap ? "we.choose" : "we.mustSteal")
                    : T(we.CanUnwrap ? "we.choose" : "we.mustSteal");
                break;
            case WeTurnState.BonusDraw when we.BonusWinnerId is null:
                line1 = T("we.bonusTitle");
                line2 = T("we.bonusWaiting");
                icon = "star"; iconColor = Pal.Gold;
                break;
            case WeTurnState.BonusDraw:
                line1 = T("we.bonusTitle");
                line2 = T("we.bonusWinner", ("name", p?.Name ?? "?")) + "  "
                    + T(we.BonusMode == BonusModes.Lowest ? "we.bonusLowestHint" : "we.bonusHint");
                icon = "star"; iconColor = Pal.Gold;
                break;
            case WeTurnState.AwaitingPhoto when we.BonusPending:
                line1 = T("we.bonusTitle");
                line2 = T("we.bonusAwaiting", ("name", p?.Name ?? "?"));
                icon = "camera"; iconColor = Pal.Gold;
                break;
            case WeTurnState.AwaitingPhoto:
                line1 = T("we.turnOf", ("name", p?.Name ?? "?"));
                line2 = T("we.awaitingPhoto", ("name", p?.Name ?? "?"));
                icon = "camera"; iconColor = Pal.Ice;
                break;
            case WeTurnState.JumpWindow:
                line1 = T("we.jumpWindow", ("name", p?.Name ?? "?"));
                line2 = T("we.jumpHint");
                icon = "hourglass"; iconColor = Pal.Gold;
                break;
            default:
                line1 = T("we.done");
                line2 = T("finished.subtitle");
                icon = "star"; iconColor = Pal.Gold;
                break;
        }
        if (we.RetakeGiftId is { } rt && we.Gifts.FirstOrDefault(g => g.GiftId == rt) is { } rg)
        {
            line2 = T("we.retakeWaiting", ("n", rg.Number));
            icon = "camera"; iconColor = Pal.Gold;
        }
        if (p is not null)
        {
            // the player in focus, live: excited on their own turn, pouty when the turn came from being robbed,
            // nervous while the jump-in countdown might take it away, waiting for the camera otherwise
            var last = we.Log.Count > 0 ? we.Log[^1] : null;
            string mood = we.Turn switch
            {
                WeTurnState.Choosing when last is { Act: "steal" } && last.FromPlayerId == p.Id => Situation.WeRobbed,
                WeTurnState.Choosing => Situation.WeTurn,
                WeTurnState.JumpWindow => Situation.WeNervous,
                WeTurnState.BonusDraw => Situation.WeTurn,
                WeTurnState.AwaitingPhoto => Situation.WeUnwrap,
                _ => Situation.WeWatching,
            };
            var pic = Widgets.LiveFace(p.AvatarId, 100, out _bannerFace, mood);
            _bannerRow.AddChild(pic);
            _bannerRow.AddChild(new SlotMarker(slots.GetValueOrDefault(p.Id), 56));
            Kit.Pop(pic);
        }
        var l1 = Kit.Name(line1, 44, Pal.Ink);   // "{name}'s turn": shrinks to fit (≥ 60 %) before clipping
        var l2 = Kit.Clip(line2, 30, Pal.InkSoft, true);
        _bannerRow.AddChild(Kit.V(-8, l1, l2).Expand());
        if (we.Turn == WeTurnState.JumpWindow)
        {
            var ring = new Control { CustomMinimumSize = new Vector2(100, 100), MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter };
            _jumpNumber = Kit.Text("", 54, Pal.Ink, true, 0, null, HorizontalAlignment.Center).Full();
            ring.AddChild(_jumpNumber);
            ring.Draw += () =>
            {
                float total = Math.Max(1, we.JumpInSeconds);
                float k = _jumpEndsAt < 0 ? 0 : Mathf.Clamp((float)(_jumpEndsAt - Log.Now) / total, 0, 1);
                var c = ring.Size / 2;
                ring.DrawCircle(c, 46, Pal.Ink, true, -1, true);
                ring.DrawCircle(c, 41, Pal.Snow, true, -1, true);
                ring.DrawArc(c, 35, -Mathf.Pi / 2, -Mathf.Pi / 2 + Mathf.Tau * k, 48, k < 0.34f ? Pal.Tangerine : Pal.Pine, 11, true);
            };
            _jumpRing = ring;
            _bannerRow.AddChild(ring);
        }
        else
        {
            var bub = new Bubble(icon, iconColor, 84);
            _bannerRow.AddChild(bub);
        }
        _bannerRow.AddChild(Kit.Spacer(56, 0));
    }

    private void BuildSide(SessionView s, WhiteElephantView we)
    {
        string sig = $"{string.Join(',', we.Queue)}|{we.Wrapped}|{we.StealLimit}|{we.StealLimitScope}|{we.Turn}|{we.RetakeGiftId}|{we.BonusRemaining}|{we.BonusPending}|{I18n.Language}|{we.CurrentPlayerId}|{we.PriceOff}";
        if (sig == _sideSig) return;
        _sideSig = sig;
        Kit.Clear(_queue);
        Kit.Clear(_info);
        Kit.Clear(_actions);
        var slots = Players.Slots(s);
        var queue = we.Queue.Where(id => id != we.CurrentPlayerId).ToList();
        const int max = 7;
        foreach (int id in queue.Take(max))
        {
            var p = Players.Find(s, id);
            if (p is null) continue;
            var chip = Widgets.PlayerChip(p, slots.GetValueOrDefault(id), 26, true, 170);
            chip.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            _queue.AddChild(chip);
        }
        if (queue.Count > max) _queue.AddChild(Kit.Text($"+{queue.Count - max}", 30, Pal.Snow, true, 8));
        if (queue.Count == 0 && we.Turn != WeTurnState.Done) _queue.AddChild(Kit.Text("—", 30, new Color(1, 1, 1, 0.6f), true));

        var wrapped = Kit.H(8, new TextureRect
        {
            Texture = Kit.Prop("gift_green"), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(48, 48), MouseFilter = MouseFilterEnum.Ignore,
        }, Kit.Text(T("we.wrappedLeft", ("n", we.Wrapped)), 26, Pal.Snow, true, 6));
        _info.AddChild(wrapped);
        string rule = we.StealLimit == 0 ? T("we.limitNone")
            : T(we.StealLimitScope == StealLimitScope.PerOwner ? "we.limitOwner" : "we.limitGift", ("n", we.StealLimit));
        _info.AddChild(Kit.H(8, new Bubble("steal", Pal.Grape, 44), Kit.Wrap(rule, 24, Pal.Snow, true)));
        if (we.BonusRemaining > 0 || we.Turn == WeTurnState.BonusDraw || we.BonusPending)
            _info.AddChild(Kit.H(8, new Bubble("star", Pal.Gold, 44),
                Kit.Wrap(T("we.bonusLeft", ("n", we.BonusRemaining + (we.Turn == WeTurnState.BonusDraw || we.BonusPending ? 1 : 0))), 24, Pal.Snow, true)));

        if (we.PriceOff is not null)
        {
            // host-only note: the AI price check failed at the start of the exchange (prices off for this game)
            _info.AddChild(Kit.H(8, new Bubble("star", Pal.Tangerine, 44), Kit.Wrap(T("price.offNote"), 22, Pal.Snow, true)));
            _actions.AddChild(new CandyButton(T("price.retry"), Candy.Neutral, 22, "refresh", OnRetryPrices));
        }
        if (we.RetakeGiftId is not null)
            _actions.AddChild(new CandyButton(T("we.cancelRetake"), Candy.Gold, 24, "camera", () => Client.Retake(null)));
        if (we.Turn == WeTurnState.JumpWindow)
            _actions.AddChild(new CandyButton(T("we.skipCountdown"), Candy.Neutral, 24, "play", () => Client.Request("weSkipCountdown")));
        else if (we.Turn == WeTurnState.BonusDraw)
            _actions.AddChild(new CandyButton(T("we.bonusSkip"), Candy.Neutral, 24, "play", () => Client.WeCancelTurn()));
        else if (we.Turn == WeTurnState.AwaitingPhoto && we.BonusPending)
            _actions.AddChild(new CandyButton(T("we.bonusCancel"), Candy.Neutral, 24, "back", () => Client.WeCancelTurn()));
        else if (we.Turn == WeTurnState.AwaitingPhoto)
            _actions.AddChild(new CandyButton(T("we.cancelUnwrap"), Candy.Neutral, 24, "back", () => Client.WeCancelTurn()));
        else if (we.Turn == WeTurnState.Choosing)
            _actions.AddChild(new CandyButton(T("we.skipTurn"), Candy.Neutral, 24, "refresh", () => Client.WeCancelTurn()));
    }

    // ================================================================ moments

    public override void OnGameEvent(string name, JsonElement data)
    {
        var s = Session;
        if (s is null) return;
        int? Id(string prop) => data.ValueKind == JsonValueKind.Object && data.TryGetProperty(prop, out var v) && v.TryGetInt32(out int i) ? i : null;
        string? Str(string prop) => data.ValueKind == JsonValueKind.Object && data.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        switch (name)
        {
            case "weTurn":
                AudioService.Sfx("ui_turn");
                Emote(Id("playerId"), Situation.WeTurn);
                break;
            case "unwrap":
                AudioService.Sfx("gift_paper_rip");
                AudioService.Sfx("gift_ribbon");
                if (Id("playerId") is { } up && _frames.TryGetValue(up, out var uf)) { Kit.Punch(uf, 1.2f); Fx.Sparkle(this, Center(uf), Pal.Gold, 18); }
                break;
            case "photoAdded":
            {
                AudioService.Sfx("camera_shutter");
                AudioService.Sfx("gift_reveal");
                bool retake = data.TryGetProperty("retake", out var rv) && rv.ValueKind == JsonValueKind.True;
                if (Str("giftId") is { } gid) Reveal(gid, retake);
                break;
            }
            case "steal":
            {
                AudioService.Sfx("steal_whoosh");
                AudioService.Sfx("steal_ohno");
                int? thief = Id("playerId"), victim = Id("fromPlayerId");
                if (thief is { } t && victim is { } v && _frames.TryGetValue(t, out var tf) && _frames.TryGetValue(v, out var vf))
                {
                    _flights.Add((Center(vf), Center(tf), _t, vf.Thumb ?? tf.Thumb));
                    Fx.Puff(this, Center(vf), Pal.Grape, 30);
                    Fx.Shake(vf, 6);
                    Emote(t, Situation.WeSteal);
                    Emote(v, Situation.WeRobbed);
                }
                Flash(T("we.stole", ("name", Players.Name(s, thief)), ("from", Players.Name(s, victim))), Pal.Grape,
                    (Players.Find(s, thief)?.AvatarId, Situation.WeSteal), (Players.Find(s, victim)?.AvatarId, Situation.WeRobbed));
                break;
            }
            case "bonusDraw":
                AudioService.Sfx("cheer_big");
                if (Id("playerId") is { } bw && _frames.TryGetValue(bw, out var bf))
                { Kit.Punch(bf, 1.25f); Fx.Sparkle(this, Center(bf), Pal.Gold, 30); }
                Flash(T("we.bonusWinner", ("name", Players.Name(s, Id("playerId")))), Pal.Gold,
                    (Players.Find(s, Id("playerId"))?.AvatarId, Situation.WeTurn));
                break;
            case "weJumped":
                AudioService.Sfx("crowd_ooh");
                Flash(T("we.jumped", ("name", Players.Name(s, Id("playerId")))), Pal.Ice, (Players.Find(s, Id("playerId"))?.AvatarId, "Taunt"));
                break;
            case "weJumpWindow":
                AudioService.Sfx("ui_notify");
                if (data.TryGetProperty("eligible", out var el) && el.ValueKind == JsonValueKind.Array)
                    foreach (var x in el.EnumerateArray()) if (x.TryGetInt32(out int eid)) Emote(eid, Situation.WeNervous);
                break;
        }
    }

    private Vector2 Center(Control c) => c.GlobalPosition + c.Size / 2 - GlobalPosition;

    /// <summary>Avatar reaction of a player (emote sticker on their frame until avatars have expressions).</summary>
    private void Emote(int? playerId, string situation)
    {
        if (playerId is { } id && _frames.TryGetValue(id, out var f))
            AvatarAdapter.PopEmote(this, Center(f) + new Vector2(f.Size.X * 0.28f, -f.Size.Y * 0.3f), situation, Mathf.Clamp(f.Size.X * 0.36f, 44, 84));
    }

    private double _revealUntil;

    /// <summary>A big chip across the middle; <paramref name="faces"/>: live avatars left and right of the text (thief, victim).</summary>
    private void Flash(string text, Color color, params (string? avatarId, string situation)[] faces)
    {
        // never on top of the unwrap reveal card: wait until it has dropped into its frame
        double wait = _revealUntil - Log.Now;
        if (wait > 0.05)
        {
            GetTree().CreateTimer(wait).Timeout += () => { if (IsInstanceValid(this) && IsInsideTree()) Flash(text, color, faces); };
            return;
        }
        var chip = new PanelBox().Fill(color.Lighter(0.15f), color).Radius(40).Border(6).Ring(3, new Color(1, 1, 1, 0.6f)).Shadow(18, 10, 0.45f).Sticker(4);
        chip.SetPad(44, 10, 44, 16);
        var line = Kit.H(22);
        line.Alignment = BoxContainer.AlignmentMode.Center;
        if (faces.Length > 0 && faces[0].avatarId is { } a0) line.AddChild(Widgets.LiveFace(a0, 132, out _, faces[0].situation));
        line.AddChild(Kit.Text(text, 56, Pal.Snow, true, 14));
        if (faces.Length > 1 && faces[1].avatarId is { } a1) line.AddChild(Widgets.LiveFace(a1, 132, out _, faces[1].situation));
        chip.AddChild(line);
        chip.MouseFilter = MouseFilterEnum.Ignore;
        var holder = Kit.Center(chip);
        holder.Anchor(0, 0.5f, 1, 0.5f, 0, -80, 0, 80);
        holder.ZIndex = 5; // above the emote stickers on the frames
        AddChild(holder);
        Kit.Pop(chip);
        var tw = holder.CreateTween();
        tw.TweenInterval(2.2);
        tw.TweenProperty(holder, "modulate:a", 0f, 0.3);
        tw.TweenCallback(Callable.From(holder.QueueFree));
    }

    /// <summary>The unwrap moment: the new photo pops up big in the middle, then drops into its owner's frame.</summary>
    private async void Reveal(string giftId, bool retake)
    {
        var s = Session;
        var gift = s?.WhiteElephant?.Gifts.FirstOrDefault(g => g.GiftId == giftId);
        int key = gift?.PhotoVersion ?? 0;
        var tex = await Photos.Get(giftId, true, key) ?? await Photos.Get(giftId, false, key);
        if (!IsInstanceValid(this) || !IsInsideTree() || tex is null) return;
        s = Session;
        gift = s?.WhiteElephant?.Gifts.FirstOrDefault(g => g.GiftId == giftId);
        var card = new PanelBox().Fill(Pal.Snow, new Color("FBF3E4")).Radius(26).Border(6).Ring(0).Shadow(26, 12, 0.5f).Sticker(4);
        card.MouseFilter = MouseFilterEnum.Ignore;
        card.SetPad(22, 22, 22, 14);
        float maxW = 860, maxH = 560;
        float a = tex.GetWidth() / (float)Math.Max(1, tex.GetHeight());
        var ps = a > maxW / maxH ? new Vector2(maxW, maxW / a) : new Vector2(maxH * a, maxH);
        var pic = new TextureRect { Texture = tex, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, CustomMinimumSize = ps, MouseFilter = MouseFilterEnum.Ignore };
        string owner = s is null || gift is null ? "" : Players.Name(s, gift.OwnerId);
        string cap = retake ? T("we.gift", ("n", gift?.Number ?? 0)) : T("we.unwrapped", ("name", owner), ("n", gift?.Number ?? 0));
        var capRow = Kit.H(14);
        capRow.Alignment = BoxContainer.AlignmentMode.Center;
        if (!retake && s is not null && Players.Find(s, gift?.OwnerId) is { } who) capRow.AddChild(Widgets.LiveFace(who.AvatarId, 96, out _, Situation.WeUnwrap)); // love-struck
        capRow.AddChild(Kit.Text(cap, 40, Pal.Ink, true, 0, null, HorizontalAlignment.Center));
        card.AddChild(Kit.V(8, pic, capRow));
        var holder = Kit.Center(card).Full();
        holder.ZIndex = 4; // above the emote stickers on the frames
        AddChild(holder);
        card.RotationDegrees = -2.5f;
        Kit.Pop(card);
        _revealUntil = Log.Now + 2.9;
        if (!retake) AudioService.Sfx("cheer_small");
        Fx.Sparkle(this, Size / 2, Pal.Gold, 26);
        await ToSignal(GetTree().CreateTimer(0.9), SceneTreeTimer.SignalName.Timeout);
        TestShot("we_reveal");
        if (!IsInstanceValid(this) || !IsInsideTree()) return;
        await ToSignal(GetTree().CreateTimer(1.7), SceneTreeTimer.SignalName.Timeout);
        if (!IsInstanceValid(holder)) return;
        Vector2 target = Size / 2;
        if (gift?.OwnerId is { } oid && _frames.TryGetValue(oid, out var f)) { target = Center(f); if (!retake) Emote(oid, Situation.WeUnwrap); }
        card.PivotOffset = card.Size / 2;
        var tw = card.CreateTween().SetParallel();
        tw.TweenProperty(card, "scale", new Vector2(0.12f, 0.12f), 0.32).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.In);
        tw.TweenProperty(card, "global_position", target + GlobalPosition - card.Size / 2, 0.32).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        tw.Chain().TweenCallback(Callable.From(holder.QueueFree));
    }

    private void DrawFx()
    {
        // steal: a grape ribbon is drawn from the victim to the thief while the gift flies along it
        for (int i = _flights.Count - 1; i >= 0; i--)
        {
            var (from, to, start, tex) = _flights[i];
            float u = (float)(_t - start) / 0.75f;
            if (u >= 1.25f) { _flights.RemoveAt(i); continue; }
            float k = Mathf.Clamp(u, 0, 1);
            float e = k * k * (3 - 2 * k);
            var mid = (from + to) / 2 + new Vector2(0, -140);
            Vector2 At(float t) => from.Lerp(mid, t).Lerp(mid.Lerp(to, t), t);
            int seg = 24;
            var pts = new List<Vector2>();
            for (int j = 0; j <= seg; j++) { float t = j / (float)seg * e; pts.Add(At(t)); }
            float fade = u > 1 ? 1 - (u - 1) / 0.25f : 1;
            if (pts.Count >= 2)
            {
                _fx.DrawPolyline(pts.ToArray(), new Color(Pal.Ink, fade), 22, true);
                _fx.DrawPolyline(pts.ToArray(), new Color(Pal.Grape, fade), 14, true);
                _fx.DrawPolyline(pts.ToArray(), new Color(Pal.Grape.Lighter(0.35f), fade), 4, true);
            }
            var pos = At(e);
            if (tex is not null && u < 1)
            {
                float sz = 120;
                _fx.DrawSetTransform(pos, Mathf.Sin(u * 14) * 0.2f, Vector2.One);
                _fx.DrawRect(new Rect2(-sz / 2 - 6, -sz * 0.4f - 6, sz + 12, sz * 0.8f + 12), Pal.Snow);
                _fx.DrawTextureRect(tex, new Rect2(-sz / 2, -sz * 0.4f, sz, sz * 0.8f), false);
                _fx.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
            }
        }
    }

    // ================================================================ hover preview + retake

    private async void OnCrop()
    {
        if (_hover?.GiftId is not { } gid || Session?.WhiteElephant is not { } we) return;
        var gift = we.Gifts.FirstOrDefault(g => g.GiftId == gid);
        if (gift is null) return;
        bool use = !GiftCrop.Using(gift);
        var r = await GiftCrop.Set(gid, use);
        Log.Info("crop", $"giftCrop {gid} use={use}: {(r.Ok ? "ok" : r.Error)}");
        if (!IsInstanceValid(this)) return;
        if (!r.Ok) { AudioService.Sfx("ui_error"); Notify.Show(GiftCrop.Error(r), NotifyKind.Warning); return; }
        Notify.Show(T(use ? "crop.nowCropped" : "crop.nowOriginal", ("n", gift.Number)), NotifyKind.Info);
    }

    private async void OnHidePrice()
    {
        if (_hover?.GiftId is not { } gid || Session?.WhiteElephant is not { } we) return;
        var gift = we.Gifts.FirstOrDefault(g => g.GiftId == gid);
        if (gift is null) return;
        bool hide = !gift.PriceHidden;
        var r = await Client.Request("giftPriceHide", new { giftId = gid, hide });
        if (!IsInstanceValid(this)) return;
        if (!r.Ok) { AudioService.Sfx("ui_error"); Notify.Show(T("common.failed"), NotifyKind.Warning); return; }
        Notify.Show(T(hide ? "price.nowHidden" : "price.nowShown", ("n", gift.Number)), NotifyKind.Info);
    }

    private async void OnRetryPrices()
    {
        var r = await Client.Request("giftPriceRetry");
        if (!IsInstanceValid(this)) return;
        if (!r.Ok) Notify.Show(T("price.retryFailed"), NotifyKind.Warning);
    }

    private void OnRetake()
    {
        if (_hover?.GiftId is not { } gid || Session?.WhiteElephant is not { } we) return;
        var gift = we.Gifts.FirstOrDefault(g => g.GiftId == gid);
        if (gift is null) return;
        Client.Retake(gid);
        Notify.Show(T("we.retakeWaiting", ("n", gift.Number)), NotifyKind.Info);
    }

    public override void _Process(double delta)
    {
        _t += delta;
        if (_flights.Count > 0) _fx.QueueRedraw();
        if (_jumpEndsAt >= 0 && _jumpNumber is not null && IsInstanceValid(_jumpNumber))
        {
            int left = (int)Math.Ceiling(Math.Max(0, _jumpEndsAt - Log.Now));
            string text = left.ToString();
            if (_jumpNumber.Text != text)
            {
                _jumpNumber.Text = text;
                Kit.Punch(_jumpNumber, 1.3f);
                AudioService.Sfx("danger_tick", -6);
            }
            _jumpRing?.QueueRedraw();
        }
        UpdateHover();
    }

    private void UpdateHover()
    {
        var s = Session;
        bool blocked = s is null || s.Paused || ScreenRouter.Instance.HostMenuOpen || GetChildren().Any(c => c is Modal);
        var mouse = GetGlobalMousePosition();
        GiftFrame? over = null;
        // test hook: --we-hover=N pretends the mouse is over the N-th photo (1-based) so the preview can be screenshotted
        if (Args.Int("we-hover") is { } forced && !blocked)
        {
            var photos = _order.Select(id => _frames[id]).Where(f => f.HasPhoto).ToList();
            if (photos.Count > 0) { over = photos[Math.Clamp(forced - 1, 0, photos.Count - 1)]; blocked = true; }
        }
        if (!blocked)
        {
            if (_hover is not null && ((_retake.Visible && _retake.GetGlobalRect().Grow(6).HasPoint(mouse)) || (_crop.Visible && _crop.GetGlobalRect().Grow(6).HasPoint(mouse)) || (_hidePrice.Visible && _hidePrice.GetGlobalRect().Grow(6).HasPoint(mouse)))) over = _hover;
            else
                foreach (var f in _frames.Values)
                    if (f.HasPhoto && f.GetGlobalRect().HasPoint(mouse)) { over = f; break; }
        }
        if (over != _hover)
        {
            _hover = over;
            if (over is not null) AudioService.Sfx("ui_hover", -6);
        }
        if (_hover is null || !IsInstanceValid(_hover) || !_hover.HasPhoto)
        {
            _hover = null;
            _preview.Visible = false;
            _retake.Visible = false;
            _crop.Visible = false;
            _hidePrice.Visible = false;
            _previewGift = null;
            _receiptSig = "";
            return;
        }
        var we = s!.WhiteElephant;
        var gift = we?.Gifts.FirstOrDefault(g => g.GiftId == _hover.GiftId);
        if (gift is null) return;

        // retake button on the thumbnail (host only: this is the host's mouse)
        var fr = _hover.GetGlobalRect();
        _retake.Visible = true;
        _retake.ResetSize();
        _retake.GlobalPosition = new Vector2(fr.GetCenter().X - _retake.Size.X / 2, fr.Position.Y + fr.Size.Y * 0.42f);

        // auto-crop switch under Retake (host only), when the server made a crop for this photo
        _crop.Visible = GiftCrop.Available(gift);
        if (_crop.Visible)
        {
            string ct = GiftCrop.ButtonText(gift.Cropped);
            if (_crop.Text != ct) _crop.Text = ct;
            _crop.ResetSize();
            _crop.GlobalPosition = new Vector2(fr.GetCenter().X - _crop.Size.X / 2, _retake.GlobalPosition.Y + _retake.Size.Y + 8);
        }
        // per-gift Hide / Show price (host only), when there is an estimate to hide or a hidden one
        _hidePrice.Visible = gift.Price is not null || gift.PriceHidden;
        if (_hidePrice.Visible)
        {
            string ht = T(gift.PriceHidden ? "price.show" : "price.hide");
            if (_hidePrice.Text != ht) _hidePrice.Text = ht;
            _hidePrice.ResetSize();
            var below = _crop.Visible ? _crop.GlobalPosition.Y + _crop.Size.Y : _retake.GlobalPosition.Y + _retake.Size.Y;
            _hidePrice.GlobalPosition = new Vector2(fr.GetCenter().X - _hidePrice.Size.X / 2, below + 8);
        }
        string rsig = gift.Price is { } gp ? $"{gp.TotalLow}|{gp.TotalHigh}|{gp.Items.Count}|{gp.Unpriced}|{I18n.Language}" : "";
        if (rsig != _receiptSig || _previewGift != gift.GiftId)
        {
            _receiptSig = rsig;
            _receipt.Set(gift.Price);
        }
        int photoKey = gift.PhotoVersion;
        if (_previewGift != gift.GiftId || _previewVersion != photoKey)
        {
            _previewGift = gift.GiftId;
            _previewVersion = photoKey;
            _previewPic.Texture = _hover.Thumb;
            LoadFull(gift.GiftId, photoKey);
            string owner = Players.Name(s, gift.OwnerId);
            _previewCaption.Text = $"{T("we.gift", ("n", gift.Number))} · {owner}" + (gift.StealCount > 0 ? $" · {T("we.stolenTimes", ("n", gift.StealCount))}" : "") +
                                   (gift.Locked ? $" · {T("we.locked")}" : "") + (GiftCrop.Using(gift) ? $" · {T("crop.cropped")}" : "");
        }
        PlacePreview(fr);
    }

    private async void LoadFull(string giftId, int version)
    {
        var tex = await Photos.Get(giftId, true, version);
        if (tex is not null && IsInstanceValid(this) && _previewGift == giftId && _previewVersion == version) _previewPic.Texture = tex;
    }

    /// <summary>
    /// Puts the preview on the left or right side of the screen: whichever side leaves the thumbnail unobstructed
    /// and gives the bigger panel; the photo is fitted into it preserving its aspect ratio.
    /// </summary>
    private void PlacePreview(Rect2 thumb)
    {
        const float margin = 28, gap = 26, pad = 20, caption = 62;
        var origin = GlobalPosition;
        float left = thumb.Position.X - origin.X - gap - margin;
        float right = Size.X - (thumb.End.X - origin.X) - gap - margin;
        bool onLeft = left > right;
        float availW = Math.Max(left, right), availH = Size.Y - margin * 2;
        var tex = _previewPic.Texture;
        float a = tex is null ? 4f / 3f : tex.GetWidth() / (float)Math.Max(1, tex.GetHeight());
        float receiptH = _receipt.Visible ? _receipt.Measure() + 16 : 0;
        float innerW = availW - pad * 2, innerH = availH - pad * 2 - caption - receiptH;
        var ps = a > innerW / innerH ? new Vector2(innerW, innerW / a) : new Vector2(innerH * a, innerH);
        // the receipt needs some width: the panel widens (photo centred) when the photo is narrow
        float contentW = _receipt.Visible ? Math.Min(innerW, Math.Max(ps.X, 620)) : ps.X;
        var size = new Vector2(contentW + pad * 2, ps.Y + pad * 2 + caption + receiptH);
        _preview.Size = size;
        _preview.Position = new Vector2(onLeft ? margin : Size.X - margin - size.X, Mathf.Clamp((Size.Y - size.Y) / 2, margin, Size.Y - margin - size.Y));
        _previewPic.Position = new Vector2(pad + (contentW - ps.X) / 2, pad);
        _previewPic.Size = ps;
        _previewCaption.Position = new Vector2(pad, pad + ps.Y + 4);
        _previewCaption.Size = new Vector2(contentW, caption - 8);
        if (_receipt.Visible)
        {
            float rw = Math.Min(contentW - 36, 760);
            _receipt.Position = new Vector2(pad + (contentW - rw) / 2, pad + ps.Y + caption + 4);
            _receipt.Size = new Vector2(rw, receiptH - 16);
            _receipt.QueueRedraw();
        }
        if (!_preview.Visible)
        {
            _preview.Visible = true;
            _preview.PivotOffset = new Vector2(onLeft ? size.X : 0, size.Y / 2);
            _preview.Scale = new Vector2(0.9f, 0.9f);
            _preview.CreateTween().TweenProperty(_preview, "scale", Vector2.One, 0.18).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        }
        MoveChild(_preview, -1);
    }
}
