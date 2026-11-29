using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;
using PartyElephant.Core;
using PartyElephant.Game.Ui;

namespace PartyElephant.Game.Screens;

/// <summary>
/// In-game HUD over the minigame: GO! splash with confetti, a compact round card (top left), the remaining game
/// time when a time limit is set (top right) and a feed of eliminations. Everything else belongs to the minigame.
/// </summary>
[Screen(ScreenKeys.Playing)]
public partial class PlayingScreen : PeScreen
{
    private RoundHeader _header = null!;
    private PanelBox _time = null!, _card = null!;
    private Label _timeText = null!;
    private VBoxContainer _feed = null!;
    private ToyTitle? _go;
    private double _goAt, _timeEndsAt = -1;
    private bool _warned;

    public override void OnEnter(SessionView? session)
    {
        _card = new PanelBox().Fill(new Color(Pal.Twilight, 0.88f), new Color(Pal.Midnight, 0.88f)).Radius(30).Border(4).Ring(0).Shadow(8, 5, 0.3f);
        _card.SetPad(10, 6, 24, 8);
        _card.Anchor(0, 0, 0, 0, 24, 20, 24, 20);
        AddChild(_card);
        _header = new RoundHeader(false);
        _card.AddChild(_header);

        _time = PanelBox.Ticket();
        _time.SetPad(18, 2, 22, 4);
        _time.Anchor(1, 0, 1, 0, -24, 22, -24, 22);
        _time.GrowHorizontal = GrowDirection.Begin;
        _timeText = Kit.Text("0:00", 48, Pal.Ink);
        _timeText.AddThemeFontOverride("font", Widgets.Spaced(2));
        _time.AddChild(Kit.H(10, new Icon("clock", 40, Pal.InkSoft), _timeText));
        _time.Visible = false;
        AddChild(_time);

        _feed = Kit.V(8);
        _feed.Anchor(1, 0, 1, 0, -430, 110, -24, 110);
        _feed.GrowHorizontal = GrowDirection.Begin;
        _feed.Alignment = BoxContainer.AlignmentMode.Begin;
        AddChild(_feed);

        // GO!
        _go = new ToyTitle(T("countdown.go"), 300) { Colors = [Pal.Pine, Pal.Gold, Pal.Pine, Pal.Gold], Bob = false, Tilt = 6 };
        _go.Anchor(0.5f, 0.5f, 0.5f, 0.5f, -700, -240, 700, 240);
        AddChild(_go);
        _goAt = Log.Now;
        AudioService.Sfx("countdown_go");
        AudioService.Sfx("vo_go");
        Ready += () =>
        {
            Fx.Burst(this, new Vector2(Size.X * 0.25f, Size.Y * 0.62f), 70, new Vector2(0.35f, -1));
            Fx.Burst(this, new Vector2(Size.X * 0.75f, Size.Y * 0.62f), 70, new Vector2(-0.35f, -1));
        };
    }

    public override void OnSession(SessionView s)
    {
        _header.Update(s);
        if (s.TimeLeftSeconds is { } left)
        {
            _time.Visible = true;
            _timeEndsAt = s.Paused ? -1 : Log.Now + left;
            if (s.Paused) _timeText.Text = Kit.Time(left);
        }
        else { _time.Visible = false; _timeEndsAt = -1; }
    }

    public override void OnGameEvent(string name, JsonElement data)
    {
        if (name != "eliminated" || Session is not { } s) return;
        if (!data.TryGetProperty("playerId", out var idv) || !idv.TryGetInt32(out int id)) return;
        var p = Players.Find(s, id);
        if (p is null) return;
        var chip = Widgets.PlayerChip(p, Players.SlotOf(s, id), 24, true, 200);
        var row = Kit.H(6, Kit.Spacer(0, 0, true), chip, new Bubble("cross", Pal.Red, 38));
        _feed.AddChild(row);
        while (_feed.GetChildCount() > 5) { var first = _feed.GetChild(0); _feed.RemoveChild(first); first.QueueFree(); }
        row.Modulate = new Color(1, 1, 1, 0);
        var tw = row.CreateTween();
        tw.TweenProperty(row, "modulate:a", 1f, 0.15);
        tw.TweenInterval(2.6);
        tw.TweenProperty(row, "modulate:a", 0f, 0.4);
        tw.TweenCallback(Callable.From(row.QueueFree));
    }

    public override void _Process(double delta)
    {
        if (_go is not null)
        {
            double t = Log.Now - _goAt;
            if (t > 0.9)
            {
                _go.Modulate = new Color(1, 1, 1, Mathf.Clamp(1 - (float)(t - 0.9) / 0.25f, 0, 1));
                _go.PivotOffset = _go.Size / 2;
                _go.Scale = Vector2.One * (1 + (float)(t - 0.9) * 1.5f);
                if (t > 1.2) { _go.QueueFree(); _go = null; }
            }
        }
        if (Session?.Minigame?.Layout == Core.Contracts.ScreenLayout.Split)
        {
            // split-screen games fill every corner: the round card steps aside once the round is under way
            double age = Log.Now - _goAt;
            _card.Modulate = new Color(1, 1, 1, Mathf.Clamp(1 - (float)(age - 3.5) / 0.6f, 0, 1));
        }
        if (_timeEndsAt >= 0)
        {
            double left = Math.Max(0, _timeEndsAt - Log.Now);
            string text = Kit.Time(left);
            if (text != _timeText.Text)
            {
                _timeText.Text = text;
                bool low = left <= 10;
                _timeText.AddThemeColorOverride("font_color", low ? Pal.Tangerine.Darker(0.1f) : left <= 60 ? Pal.Red : Pal.Ink);
                if (low) { Kit.Punch(_time, 1.1f); AudioService.Sfx("timer_warning"); }
            }
        }
    }
}
