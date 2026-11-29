using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Core;

namespace PartyElephant.Game.Ui;

/// <summary>
/// Best-fit grid of <see cref="PlayerCard"/>s for 1–36 players: picks the column count that gives the largest
/// cards for the available area, pops new players in and slides the rest to their new places.
/// </summary>
public partial class RosterGrid : Control
{
    private readonly Dictionary<int, PlayerCard> _cards = new();
    private List<int> _order = new();
    private bool _first = true;

    public bool ShowReady { get; set; }
    public float MaxCardWidth { get; set; } = 250;
    public float Gap { get; set; } = 22;
    /// <summary>Card width / height.</summary>
    public float Aspect { get; set; } = 0.76f;
    public Func<PlayerView, string>? SubText { get; set; }
    public string? JoinSfx { get; set; } = "ui_join_pop";
    /// <summary>Show avatars through the avatar component (expressions, gestures) instead of still tiles.</summary>
    public bool LiveAvatars { get; set; }
    /// <summary>Up to this many players the avatars animate every frame; above it they re-render only on a change.</summary>
    public int LiveLimit { get; set; } = 12;
    public int Count => _order.Count;
    /// <summary>A bot card was clicked (player id).</summary>
    public event Action<int>? CardClicked;

    public RosterGrid()
    {
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public PlayerCard? Card(int playerId) => _cards.GetValueOrDefault(playerId);

    public void Sync(SessionView s, IEnumerable<PlayerView> players)
    {
        var slots = Players.Slots(s);
        var list = players.ToList();
        var ids = list.Select(p => p.Id).ToList();
        foreach (var gone in _cards.Keys.Where(id => !ids.Contains(id)).ToList())
        {
            var c = _cards[gone];
            _cards.Remove(gone);
            c.PivotOffset = c.Size / 2;
            var tw = c.CreateTween();
            tw.TweenProperty(c, "scale", new Vector2(0.2f, 0.2f), 0.16).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.In);
            tw.TweenCallback(Callable.From(c.QueueFree));
        }
        var added = new List<PlayerCard>();
        foreach (var p in list)
        {
            if (!_cards.TryGetValue(p.Id, out var card))
            {
                card = new PlayerCard { ShowReady = ShowReady };
                if (CardClicked is not null) card.Clicked = id => CardClicked?.Invoke(id);
                _cards[p.Id] = card;
                AddChild(card);
                added.Add(card);
            }
            card.ShowReady = ShowReady;
            card.LiveMode = !LiveAvatars ? 0 : list.Count <= LiveLimit ? 2 : 1;
            card.Bind(p, slots.GetValueOrDefault(p.Id));
            if (SubText is not null) card.Sub = SubText(p);
        }
        _order = ids;
        Arrange(added);
        if (added.Count > 0 && !_first && JoinSfx is not null) AudioService.Sfx(JoinSfx);
        _first = false;
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized) Arrange(null, true);
    }

    private void Arrange(List<PlayerCard>? added, bool instant = false)
    {
        int n = _order.Count;
        if (n == 0 || Size.X < 10 || Size.Y < 10) return;
        float bestW = 0;
        int bestCols = 1;
        float topRoom = 14; // markers and badges overhang the cards a little
        for (int cols = 1; cols <= n; cols++)
        {
            int rows = (n + cols - 1) / cols;
            float w = (Size.X - Gap * (cols - 1)) / cols;
            float h = (Size.Y - topRoom - Gap * (rows - 1)) / rows;
            w = Math.Min(w, h * Aspect);
            if (w > bestW + 0.5f) { bestW = w; bestCols = cols; }
        }
        float cw = Math.Min(bestW, MaxCardWidth), ch = cw / Aspect;
        int rowsN = (n + bestCols - 1) / bestCols;
        float totalH = rowsN * ch + (rowsN - 1) * Gap;
        float y0 = topRoom + Math.Max(0, (Size.Y - topRoom - totalH) / 2);
        for (int i = 0; i < n; i++)
        {
            var card = _cards[_order[i]];
            int row = i / bestCols, col = i % bestCols;
            int inRow = row == rowsN - 1 ? n - row * bestCols : bestCols;
            float rowW = inRow * cw + (inRow - 1) * Gap;
            var pos = new Vector2((Size.X - rowW) / 2 + col * (cw + Gap), y0 + row * (ch + Gap));
            var size = new Vector2(cw, ch);
            bool isNew = added?.Contains(card) == true;
            if (isNew || instant || _first)
            {
                card.Position = pos;
                card.Size = size;
                if (isNew) Kit.Pop(card, _first ? Math.Min(i * 0.025, 0.6) : 0, 0.3f);
                if (isNew) card.React(Situation.LobbyJoin);
                if (isNew && !_first && !LiveAvatars) AvatarAdapter.PopEmote(this, pos + new Vector2(size.X * 0.5f, size.Y * 0.2f), Situation.LobbyJoin, Mathf.Clamp(size.X * 0.4f, 44, 84));
            }
            else if (card.Position.DistanceTo(pos) > 0.5f || card.Size.DistanceTo(size) > 0.5f)
            {
                var tw = card.CreateTween().SetParallel();
                tw.TweenProperty(card, "position", pos, 0.28).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                tw.TweenProperty(card, "size", size, 0.28).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
            }
        }
    }
}
