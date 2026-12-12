using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Core;
using PartyElephant.Game.Ui;

namespace PartyElephant.Game.Screens;

/// <summary>
/// After each minigame: first the round's placements with the points gained (rows pop in, "+n" chips appear, totals
/// count up), then the board re-sorts itself into the overall ranking with rank-change arrows.
/// </summary>
[Screen(ScreenKeys.RoundResults)]
public partial class RoundResultsScreen : PeScreen
{
    private ToyTitle _title = null!;
    private RankBoard _board = null!;
    private CandyButton _next = null!;
    private Control _badgeHolder = null!;
    private Label _sub = null!;
    private double _t, _endsAt = -1;
    private int _stage = -1;
    private bool _built;
    private List<int> _rankOrder = new();
    private readonly Dictionary<int, int> _prevRank = new(), _gain = new(), _newTotal = new(), _rank = new();
    private string _nextText = "", _nextKey = "results.next";

    public override void OnEnter(SessionView? session)
    {
        MouseFilter = MouseFilterEnum.Stop;
        var bg = new Backdrop(true, false, 0.9f);
        AddChild(bg);
        var head = Kit.H(20);
        head.Alignment = BoxContainer.AlignmentMode.Center;
        head.Anchor(0, 0, 1, 0, 0, 72, 0, 228);
        AddChild(head);
        _badgeHolder = new Control { CustomMinimumSize = new Vector2(120, 120), MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        head.AddChild(_badgeHolder);
        _title = new ToyTitle(T("results.title"), 76);
        _sub = Kit.Text("", 30, Pal.Snow, true, 8);
        _sub.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        head.AddChild(Kit.V(-2, _title, _sub));

        _board = new RankBoard { LiveAvatars = true };
        _board.Anchor(0, 0, 1, 1, 56, 240, -56, -128);
        AddChild(_board);

        _next = new CandyButton(T("results.next"), Candy.Primary, 38, "play", () => Client.Next());
        _next.Anchor(1, 1, 1, 1, -420, -118, -44, -28);
        _next.GrowHorizontal = GrowDirection.Begin;
        AddChild(_next);
        _nextText = T("results.next");
        Visible = false;   // shown after the round finale (see Reveal)
    }

    // Finale: for its first RoundFinaleSeconds the results phase leaves the finished minigame on screen (winners
    // celebrate, nearby losers grieve); the board then fades in and starts its animations.
    private double _revealAt = -1;
    private Action? _start;
    private bool _revealed;

    private void Reveal()
    {
        _revealed = true;
        Visible = true;
        Modulate = new Color(1, 1, 1, 0);
        CreateTween().TweenProperty(this, "modulate:a", 1f, 0.35);
        AudioService.Music("results_jingle_synth");
        _next.GrabFocus();
        _start?.Invoke();
    }

    public override void OnSession(SessionView s)
    {
        if (s.PhaseEndsIn is { } left && !s.Paused) _endsAt = Log.Now + left; else _endsAt = -1;
        // After the last round the board is the final ranking and the button leads to the podium.
        string key = s.LastRound ? "results.toPodium" : "results.next";
        if (key != _nextKey) { _nextKey = key; _nextText = T(key); _next.Text = _nextText; }
        if (_built) return;
        _built = true;
        var mg = s.LastResults?.MinigameId ?? s.Minigame?.Id;
        if (mg is not null)
        {
            var b = Widgets.Badge(mg, 120);
            _badgeHolder.AddChild(b);
            _sub.Text = $"{T($"mg.{mg}.name")} · {T("hud.round", ("n", s.Round), ("total", s.Rounds))}";
        }
        var players = s.Players.ToList();
        var place = new Dictionary<int, int>();
        if (s.LastResults is { } lr)
            foreach (var pl in lr.Placements) { place[pl.PlayerId] = pl.Place; _gain[pl.PlayerId] = pl.Points; }
        foreach (var p in players) { _newTotal[p.Id] = p.Points; _rank[p.Id] = p.Rank; }
        // previous ranking: totals before this round (same tie-breakers as the server)
        var prev = players.OrderByDescending(p => p.Points - _gain.GetValueOrDefault(p.Id))
            .ThenByDescending(p => p.SquaredPoints - (long)_gain.GetValueOrDefault(p.Id) * _gain.GetValueOrDefault(p.Id))
            .ThenBy(p => p.JoinSeq).ToList();
        for (int i = 0; i < prev.Count; i++) _prevRank[prev[i].Id] = i + 1;

        _board.Build(s, players);
        var byPlace = players.OrderBy(p => place.TryGetValue(p.Id, out int pl) ? pl : 999).ThenBy(p => p.Rank).Select(p => p.Id).ToList();
        _rankOrder = players.OrderBy(p => p.Rank == 0 ? 999 : p.Rank).ThenBy(p => p.JoinSeq).Select(p => p.Id).ToList();
        bool hasRound = place.Count > 0;
        foreach (var (id, row) in _board.Rows)
        {
            row.NotPlayedText = "–";
            row.Total = _newTotal[id] - _gain.GetValueOrDefault(id);
            row.Gain = _gain.TryGetValue(id, out int g) ? g : null;
            row.Badge = hasRound ? place.GetValueOrDefault(id) : _rank[id];
        }
        void Start()
        {
            _board.Arrange(hasRound ? byPlace : _rankOrder, false);
            int i = 0;
            foreach (int id in hasRound ? byPlace : _rankOrder) Kit.Pop(_board.Rows[id], Math.Min(i++ * 0.035, 0.9), 0.5f);
            _stage = hasRound ? 0 : 3;
            if (!hasRound) ShowRanking(false);
            _t = 0;
        }
        _start = Start;
        // the finale's time left, from the phase's time left (also right after a reconnect or a pause)
        double hold = hasRound && s.PhaseEndsIn is { } endsIn ? endsIn - SessionOptions.RoundBoardSeconds : 0;
        if (hold > 0.05) _revealAt = Log.Now + Math.Min(hold, SessionOptions.RoundFinaleSeconds + 15);   // 15: a game may extend its finale (IMinigame.ExtraFinaleSeconds)
        else Callable.From(Reveal).CallDeferred();
    }

    private void ShowRanking(bool animate)
    {
        _title.Text = T(Session?.LastRound == true ? "results.final" : "results.ranking");
        foreach (var (id, row) in _board.Rows)
        {
            row.Badge = _rank[id];
            row.Total = _newTotal[id];
            int d = _prevRank.GetValueOrDefault(id) - _rank[id];
            row.Delta = Session?.Round > 1 && _rank[id] > 0 ? d : 0;
            if (animate)
            {
                var tw = row.CreateTween();
                tw.TweenProperty(row, "DeltaK", 1f, 0.3).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out).SetDelay(0.5);
            }
            else row.DeltaK = 1;
        }
        int moved = _board.Arrange(_rankOrder, animate);
        if (animate && moved > 0) AudioService.Sfx("rank_move");
        if (animate) GetTree().CreateTimer(0.75).Timeout += () =>
        {
            if (!IsInstanceValid(this)) return;
            foreach (var (id, row) in _board.Rows)
            {
                string sit = row.Delta > 0 ? Situation.RankUp : row.Delta < 0 ? Situation.RankDown : _rank[id] == 1 ? Situation.RoundWin : Situation.RankSame;
                row.React(sit);
                if (row.HasLiveAvatar) continue;
                if (sit is not null) AvatarAdapter.PopEmote(_board, row.Position + new Vector2(row.Size.Y * 2.3f, row.Size.Y * 0.5f), sit, Mathf.Clamp(row.Size.Y * 0.95f, 40, 64));
            }
        };
    }

    public override void _Process(double delta)
    {
        if (Session is { Paused: true }) return;
        if (!_revealed)
        {
            if (_revealAt >= 0 && Log.Now >= _revealAt) Reveal();
            return;
        }
        _t += delta;
        if (_endsAt >= 0)
        {
            int left = (int)Math.Ceiling(Math.Max(0, _endsAt - Log.Now));
            string text = $"{T(_nextKey)} ({left})";
            if (text != _nextText) { _nextText = text; _next.Text = text; }
        }
        if (_stage == 3 && _t > 5.6) TestShot($"results_ranking{(Session?.Demo == true ? "_demo" : "")}");
        if (_stage == 0 && _t > 1.5)
        {
            _stage = 1;
            int i = 0;
            foreach (var row in _board.Rows.Values.OrderBy(r => r.Position.X).ThenBy(r => r.Position.Y))
            {
                var tw = row.CreateTween();
                tw.TweenProperty(row, "GainK", 1f, 0.28).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out).SetDelay(Math.Min(i++ * 0.03, 0.8));
            }
            foreach (var row in _board.Rows.Values) if (row.Badge == 1 && row.Gain is > 0) row.React(Situation.RoundWin);
            AudioService.Sfx("score_tick");
        }
        else if (_stage == 1 && _t > 2.9)
        {
            _stage = 2;
            foreach (var (id, row) in _board.Rows)
                if (_gain.GetValueOrDefault(id) > 0)
                    row.CreateTween().TweenProperty(row, "Total", (float)_newTotal[id], 0.7).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
            AudioService.Sfx("score_up");
        }
        else if (_stage == 2 && _t > 4.4)
        {
            _stage = 3;
            ShowRanking(true);
        }
    }
}
