using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Core;
using PartyElephant.Game.Ui;

namespace PartyElephant.Game.Screens;

/// <summary>
/// Kart pick (phase <c>pick</c>, before the practice of Jingle Rally / Jingle Pop): every player picks a kart colour and a talent on the phone and
/// taps Ready. The TV shows the round card with the minigame's name, the seconds left, every participant's card (<see cref="PickBoard"/>: avatar,
/// name, kart in the picked paint, talent, ready) and the six talents with their one-line description for this game (a compact strip of icons and
/// names instead when more than 12 play), with the host's "start now" button. No minigame runs behind it: the screen is opaque.
/// </summary>
[Screen(ScreenKeys.Pick)]
public partial class PickScreen : PeScreen
{
    private RoundHeader _header = null!;
    private PanelBox _timer = null!, _legend = null!, _bar = null!;
    private Label _timerText = null!, _legendTitle = null!, _hint = null!, _readyText = null!;
    private Icon _clock = null!;
    private PickBoard _board = null!;
    private CandyButton _force = null!;
    private HBoxContainer _strip = null!;
    private readonly List<(TalentDisc Disc, Label Name, Label Desc, Label Count)> _rows = new();
    private readonly List<(Label Name, Label Count)> _stripRows = new();
    private string _mg = "";
    private double _endsAt = double.NaN;
    private int _lastSecond = -1, _readyCount = -1;
    private bool _wide;
    private ToyTitle? _allReady;
    private const int LegendMax = 12;

    public override void OnEnter(SessionView? session)
    {
        AddChild(new Backdrop());

        _header = new RoundHeader(true);
        _header.Anchor(0, 0, 1, 0, 0, 96, 0, 260);
        AddChild(_header);

        // seconds left (top right)
        _timer = PanelBox.Night(Pattern.None, 0.92f);
        _timer.SetPad(18, 8, 22, 10);
        _timer.Anchor(1, 0, 1, 0, -250, 112, -40, 112);
        _timer.GrowHorizontal = GrowDirection.Begin;
        _clock = new Icon("clock", 54, Pal.Gold);
        _timerText = Kit.Text("40", 56, Pal.Snow, true, 8);
        _timer.AddChild(Kit.H(12, _clock, _timerText));
        AddChild(_timer);

        _board = new PickBoard();
        AddChild(_board);

        // the six talents with what they do in this game
        _legend = PanelBox.Night();
        _legend.SetPad(20, 50, 20, 16);
        _legend.Anchor(1, 0, 1, 1, -566, 280, -36, -140);
        _legendTitle = _legend.Title("", Pal.Gold, 30, 34);
        _legend.Corner("star", 1, 80, new Vector2(-16, 10), 12);
        var col = Kit.V(6);
        for (int i = 0; i < TalentArt.Count; i++)
        {
            var disc = new TalentDisc(i, 58);
            var name = Kit.Text("", 28, Pal.Snow, true);
            var count = Kit.Text("", 26, Pal.Gold, true);
            var desc = Kit.Wrap("", 24, Pal.Frost);
            desc.CustomMinimumSize = new Vector2(400, 0);
            desc.AddThemeConstantOverride("line_spacing", -5);
            var head = Kit.H(10, name, count);
            var text = Kit.V(0, head, desc);
            text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            col.AddChild(Kit.H(12, disc, text));
            _rows.Add((disc, name, desc, count));
        }
        _legend.AddChild(col);
        AddChild(_legend);

        // big parties: a strip of the six icons and names instead
        _strip = Kit.H(26);
        _strip.Alignment = BoxContainer.AlignmentMode.Center;
        _strip.Anchor(0, 1, 1, 1, 36, -206, -36, -146);
        for (int i = 0; i < TalentArt.Count; i++)
        {
            var name = Kit.Text("", 26, Pal.Snow, true, 6);
            var count = Kit.Text("", 24, Pal.Gold, true, 5);
            _strip.AddChild(Kit.H(8, new TalentDisc(i, 46), name, count));
            _stripRows.Add((name, count));
        }
        AddChild(_strip);

        // hint, ready count and the host's start button (bottom)
        _bar = PanelBox.Night(Pattern.None, 0.92f);
        _bar.SetPad(22, 10, 22, 12);
        _bar.Anchor(0, 1, 1, 1, 36, -24, -36, -24);
        _bar.GrowVertical = GrowDirection.Begin;
        _hint = Kit.Wrap("", 30, Pal.Snow, true);
        _hint.VerticalAlignment = VerticalAlignment.Center;
        _hint.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var chip = PanelBox.Chip(Pal.Pine, 16, 3);
        chip.SetPad(16, 2, 16, 4);
        _readyText = Kit.Text("", 30, Pal.Snow, true, 5);
        chip.AddChild(_readyText);
        _force = new CandyButton("", Candy.Primary, 32, "flag", () => Client.ForceStart());
        _bar.AddChild(Kit.H(16, new Icon("phone", 44, Pal.Gold), _hint, chip, _force));
        AddChild(_bar);
        Relabel();
        _force.Ready += () => _force.GrabFocus();
        Layout(false);
    }

    /// <summary>Up to 12 players the legend column sits right of the cards; above that the cards take the full width over the icon strip.</summary>
    private void Layout(bool wide)
    {
        _wide = wide;
        _legend.Visible = !wide;
        _strip.Visible = wide;
        if (wide) _board.Anchor(0, 0, 1, 1, 40, 284, -40, -222);
        else _board.Anchor(0, 0, 1, 1, 40, 284, -600, -148);
    }

    public override void OnLanguageChanged()
    {
        Relabel();
        _mg = "";
        if (Session is { } s) OnSession(s);
    }

    private void Relabel()
    {
        _legendTitle.Text = T("pick.talents");
        _hint.Text = T("pick.hint");
        _force.Text = T("practice.forceStart");
    }

    public override void OnSession(SessionView s)
    {
        var mg = s.Minigame;
        if (mg is null) return;
        _header.Update(s, "pick.title");
        if (_mg != mg.Id)
        {
            _mg = mg.Id;
            for (int i = 0; i < _rows.Count; i++)
            {
                _rows[i].Name.Text = TalentArt.Name(i);
                _rows[i].Desc.Text = TalentArt.Description(mg.Id, i);
                _stripRows[i].Name.Text = TalentArt.Name(i);
            }
            AudioService.Music(mg.Id == "pop" ? "pop_lobby" : mg.Id);
        }
        var players = s.Players.Where(p => p.Playing && !p.Left).ToList();
        bool wide = players.Count > LegendMax;
        if (wide != _wide) Layout(wide);
        _board.Sync(s, players);
        if (_board.NewlyReady > 0 && _readyCount >= 0) AudioService.Sfx("ui_ready");

        // how many hold each talent
        var counts = new int[TalentArt.Count];
        foreach (var p in players) { int t = TalentArt.IndexOf(p.Talent); if (t >= 0) counts[t]++; }
        for (int i = 0; i < _rows.Count; i++)
        {
            string ct = counts[i] > 0 ? "×" + counts[i] : "";
            _rows[i].Count.Text = ct;
            _stripRows[i].Count.Text = ct;
            _rows[i].Disc.Modulate = new Color(1, 1, 1, counts[i] > 0 ? 1f : 0.55f);
        }

        int ready = players.Count(p => p.Ready);
        _readyText.Text = T("practice.ready", ("n", ready), ("total", players.Count));
        bool all = players.Count > 0 && ready == players.Count;
        if (ready != _readyCount)
        {
            _readyCount = ready;
            if (all && _allReady is null)
            {
                _allReady = new ToyTitle(T("practice.allReady"), 110);
                _allReady.Anchor(0.5f, 0.5f, 0.5f, 0.5f, -500, -90, 500, 90);
                AddChild(_allReady);
                AudioService.Sfx("vo_ready");
            }
            else if (!all && _allReady is not null) { _allReady.QueueFree(); _allReady = null; }
        }
        _endsAt = s.PhaseEndsIn is { } left ? Log.Now + left : double.NaN;
    }

    public override void _Process(double delta)
    {
        if (double.IsNaN(_endsAt)) { _timer.Visible = false; return; }
        bool paused = Session?.Paused == true;
        double left = paused && Session?.PhaseEndsIn is { } pl ? pl : Math.Max(0, _endsAt - Log.Now);
        int sec = (int)Math.Ceiling(left);
        _timer.Visible = true;
        if (sec != _lastSecond)
        {
            _lastSecond = sec;
            _timerText.Text = sec.ToString();
            bool urgent = sec <= 10;
            _timerText.AddThemeColorOverride("font_color", urgent ? Pal.Red.Lighter(0.25f) : Pal.Snow);
            _clock.Color = urgent ? Pal.Red.Lighter(0.2f) : Pal.Gold;
            if (urgent && sec > 0 && !paused) { AudioService.Sfx("danger_tick", -8); Kit.Punch(_timer, 1.08f); }
        }
    }
}
