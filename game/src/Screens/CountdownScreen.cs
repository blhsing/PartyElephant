using System;
using Godot;
using PartyElephant.Core;
using PartyElephant.Game.Ui;

namespace PartyElephant.Game.Screens;

/// <summary>3-2-1 over the minigame: Fredoka toy numerals that stamp in with a scale punch and a ring shockwave.</summary>
[Screen(ScreenKeys.Countdown)]
public partial class CountdownScreen : PeScreen
{
    private RoundHeader _header = null!;
    private ToyTitle _number = null!;
    private Label _caption = null!;
    private double _endsAt = -1, _ringAt = -1;
    private int _shown = -1;

    public override void OnEnter(SessionView? session)
    {
        _header = new RoundHeader(true);
        _header.Stamp = false;
        _header.Anchor(0, 0, 1, 0, 0, 60, 0, 230);
        AddChild(_header);
        _number = new ToyTitle("", 360) { Bob = false, Tilt = 4, Colors = [Pal.Gold] };
        _number.Anchor(0.5f, 0.5f, 0.5f, 0.5f, -400, -260, 400, 300);
        AddChild(_number);
        _caption = Kit.Text(T("countdown.getReady"), 54, Pal.Snow, true, 14, Pal.Ink, HorizontalAlignment.Center);
        _caption.Anchor(0, 0.5f, 1, 0.5f, 0, 250, 0, 330);
        AddChild(_caption);
    }

    public override void OnLanguageChanged() => _caption.Text = T("countdown.getReady");

    public override void OnSession(SessionView s)
    {
        _header.Update(s);
        bool hold = s.Paused || s.ResumeIn is > 0; // the pause overlay shows its own countdown
        _number.Visible = _caption.Visible = !hold;
        if (s.PhaseEndsIn is { } left && !s.Paused) _endsAt = Log.Now + left;
        else if (s.Paused) _endsAt = -1;
    }

    public override void _Process(double delta)
    {
        if (_endsAt >= 0)
        {
            int n = (int)Math.Ceiling(_endsAt - Log.Now);
            n = Math.Clamp(n, 1, 9);
            if (n != _shown)
            {
                _shown = n;
                _number.Colors = [n switch { 3 => Pal.Red, 2 => Pal.Gold, 1 => Pal.Ice, _ => Pal.Pink }];
                _number.Text = n.ToString();
                _number.Restart();
                _ringAt = Log.Now;
                AudioService.Sfx("countdown_beep");
            }
        }
        if (_ringAt >= 0) QueueRedraw();
    }

    public override void _Draw()
    {
        if (_ringAt < 0) return;
        float u = (float)(Log.Now - _ringAt) / 0.6f;
        if (u > 1) return;
        var c = Size / 2 + new Vector2(0, 20);
        float r = Mathf.Lerp(120, 520, 1 - Mathf.Pow(1 - u, 3));
        DrawArc(c, r, 0, Mathf.Tau, 96, new Color(1, 1, 1, (1 - u) * 0.8f), Mathf.Lerp(26, 4, u), true);
        DrawArc(c, r * 0.8f, 0, Mathf.Tau, 96, new Color(Pal.Gold, (1 - u) * 0.6f), Mathf.Lerp(14, 2, u), true);
    }
}
