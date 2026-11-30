using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using PartyElephant.Core;
using PartyElephant.Game.Ui;

namespace PartyElephant.Game.Screens;

/// <summary>
/// Minigame intro + practice overlay, drawn over the practice sandbox: title card, rules and an animated controls
/// pictogram (bilingual), the live ready checklist and the host's "start now" button. The middle stays clear so the
/// sandbox is visible.
/// </summary>
[Screen(ScreenKeys.Practice)]
public partial class PracticeScreen : PeScreen
{
    private RoundHeader _header = null!;
    private PanelBox _rules = null!, _readyPanel = null!, _bar = null!;
    private Label _rulesTitle = null!, _readyTitle = null!, _goal = null!, _text = null!, _controls = null!, _hint = null!;
    private ControlsArt _art = null!;
    private ReadyList _list = null!;
    private CandyButton _force = null!;
    private ToyTitle? _allReady;
    private Label _more = null!;
    private string _mg = "";
    private int _readyCount = -1;
    private const int MaxRows = 8;
    private const double FoldRulesAfter = 12;   // seconds after the minigame appears
    private double _shownFor;
    private bool _folded;

    public override void OnExit() => MinigameHost.PracticeRect = null;

    /// <summary>The free space between the panels (below the title card, above the hint bar), with the screen's
    /// aspect: the minigame view fits itself there, so the panels never hide any of it.</summary>
    private void PublishPracticeRect()
    {
        var screen = GetViewportRect().Size;
        if (screen.X < 1 || screen.Y < 1) return;
        float l = _rules.GetGlobalRect().End.X + 18, r = _readyPanel.GetGlobalRect().Position.X - 18;
        float t = _header.GetGlobalRect().Position.Y + 170, b = _bar.GetGlobalRect().Position.Y - 12;
        if (r - l < 100 || b - t < 60) { MinigameHost.PracticeRect = null; return; }
        float aspect = screen.X / screen.Y;
        float w = Mathf.Min(r - l, (b - t) * aspect), h = w / aspect;
        var rect = new Rect2(Mathf.Round(l + (r - l - w) / 2), Mathf.Round(t + (b - t - h) / 2), Mathf.Round(w), Mathf.Round(h));
        if (MinigameHost.PracticeRect != rect) MinigameHost.PracticeRect = rect;
    }

    public override void _Process(double delta)
    {
        PublishPracticeRect();
        if (_folded || _mg.Length == 0) return;
        _shownFor += delta;
        if (_shownFor < FoldRulesAfter) return;
        // fold the rules down to the goal and the controls line
        _folded = true;
        _text.Visible = false;
        _art.Visible = false;
        _rules.ResetSize();
        Callable.From(_rules.ResetSize).CallDeferred();
    }

    public override void OnEnter(SessionView? session)
    {
        // soft shades behind the side panels so they read on any 3D scene
        foreach (bool left in new[] { true, false })
        {
            var g = new Gradient();
            g.SetColor(0, new Color(Pal.Night3, left ? 0.72f : 0f));
            g.SetColor(1, new Color(Pal.Night3, left ? 0f : 0.72f));
            var shade = new TextureRect
            {
                Texture = new GradientTexture2D { Gradient = g, Width = 64, Height = 4 }, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale, MouseFilter = MouseFilterEnum.Ignore,
            };
            if (left) shade.Anchor(0, 0, 0, 1, 0, 0, 560, 0); else shade.Anchor(1, 0, 1, 1, -460, 0, 0, 0);
            AddChild(shade);
        }
        var top = new Garland { Baubles = false, Sag = 30 };
        AddChild(top);

        _header = new RoundHeader(true);
        _header.Anchor(0, 0, 1, 0, 0, 96, 0, 260);
        AddChild(_header);

        // Both side panels stay narrow and only as tall as their content, so the practice sandbox stays visible:
        // the rules fold down to the goal and the controls line after a while, and the ready panel lists only the
        // players still to get ready (it shrinks as they do).
        _rules = PanelBox.Cream(Pattern.Dots);
        _rules.SetPad(24, 44, 24, 20);
        _rules.Anchor(0, 0, 0, 0, 36, 280, 500, 280);
        _rules.CustomMinimumSize = new Vector2(464, 0);   // fixed width: ResetSize() would shrink wrapped text to nothing
        _rulesTitle = _rules.Title("", Pal.Red, 30, 34);
        _rules.Corner("star", 1, 84, new Vector2(-18, 12), 14);
        AddChild(_rules);
        _goal = Kit.Wrap("", 30, Pal.Red.Darker(0.12f), true);
        _text = Kit.Wrap("", 25, Pal.Ink);
        _art = new ControlsArt(Core.Contracts.ControlScheme.Stick, 130) { SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
        _controls = Kit.Wrap("", 26, Pal.Ink, true, HorizontalAlignment.Center);
        _rules.AddChild(Kit.V(8, _goal, _text, _art, _controls));

        _readyPanel = PanelBox.Night();
        _readyPanel.SetPad(20, 44, 20, 16);
        _readyPanel.Anchor(1, 0, 1, 0, -420, 280, -36, 280);
        _readyPanel.CustomMinimumSize = new Vector2(384, 0);
        _readyPanel.GrowHorizontal = GrowDirection.Begin;
        _readyTitle = _readyPanel.Title("", Pal.Pine, 30, 34);
        _readyPanel.Corner("bell", 1, 88, new Vector2(-18, 8), 12);
        AddChild(_readyPanel);
        _list = new ReadyList { ReadySfx = null };   // only the waiting players are listed: the ready sound is played here
        _more = Kit.Text("", 24, Pal.Snow.Darker(0.15f), true);
        _more.HorizontalAlignment = HorizontalAlignment.Center;
        _readyPanel.AddChild(Kit.V(6, _list, _more));

        _bar = PanelBox.Night(Pattern.None, 0.9f);
        _bar.SetPad(26, 10, 14, 16);
        _bar.Anchor(0, 1, 1, 1, 624, -132, -584, -30);
        AddChild(_bar);
        _hint = Kit.Wrap("", 30, Pal.Snow, true);
        _hint.VerticalAlignment = VerticalAlignment.Center;
        _force = new CandyButton("", Candy.Primary, 34, "flag", () => Client.ForceStart());
        _force.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _bar.AddChild(Kit.H(16, new Icon("phone", 48, Pal.Gold), _hint, _force));
        Relabel();
        _force.Ready += () => _force.GrabFocus();
    }

    public override void OnLanguageChanged()
    {
        Relabel();
        _mg = "";
        _readyCount = -1;
        if (Session is { } s) OnSession(s);
    }

    private void Relabel()
    {
        _rulesTitle.Text = T("practice.howToPlay");
        _hint.Text = T("practice.hint");
        _force.Text = T("practice.forceStart");
    }

    public override void OnSession(SessionView s)
    {
        var mg = s.Minigame;
        if (mg is null) return;
        _header.Update(s, "practice.title");
        if (_mg != mg.Id)
        {
            _mg = mg.Id;
            _goal.Text = T($"mg.{mg.Id}.goal");
            _text.Text = T(s.RulesKey ?? $"mg.{mg.Id}.rules");
            _art.Scheme = mg.Controls;
            _controls.Text = T($"mg.{mg.Id}.controls");
            _shownFor = 0; _folded = false; _text.Visible = true; _art.Visible = true;
            _rules.ResetSize();
            Callable.From(_rules.ResetSize).CallDeferred();   // again once the wrapped text has measured itself
            AudioService.Music(mg.Id == "glide" ? "glide_1" : mg.Id);
        }
        var players = s.Players.Where(p => p.Playing && !p.Left).ToList();
        int ready = players.Count(p => p.Ready);
        // a small party sees everyone with their ticks; a big one only those still to get ready (8 rows at most)
        var shown = players.Count <= 6 ? players : players.Where(p => !p.Ready).ToList();
        int rows = Math.Min(shown.Count, MaxRows);
        _list.Sync(s, shown.Take(rows));
        _list.CustomMinimumSize = new Vector2(0, rows * 46);
        _list.Visible = rows > 0;
        _more.Text = shown.Count > rows ? T("practice.more", ("n", shown.Count - rows)) : "";
        _more.Visible = shown.Count > rows;
        _readyPanel.ResetSize();
        _readyTitle.Text = T("practice.ready", ("n", ready), ("total", players.Count));
        bool all = players.Count > 0 && ready == players.Count;
        if (ready != _readyCount)
        {
            if (_readyCount >= 0 && ready > _readyCount) AudioService.Sfx("ui_ready");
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
    }
}
