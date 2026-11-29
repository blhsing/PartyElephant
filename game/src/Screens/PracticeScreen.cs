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
    private Label _rulesTitle = null!, _readyTitle = null!, _goal = null!, _text = null!, _controls = null!, _other = null!, _hint = null!;
    private ControlsArt _art = null!;
    private ReadyList _list = null!;
    private CandyButton _force = null!;
    private ToyTitle? _allReady;
    private string _mg = "";
    private int _readyCount = -1;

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
            if (left) shade.Anchor(0, 0, 0, 1, 0, 0, 760, 0); else shade.Anchor(1, 0, 1, 1, -700, 0, 0, 0);
            AddChild(shade);
        }
        var top = new Garland { Baubles = false, Sag = 30 };
        AddChild(top);

        _header = new RoundHeader(true);
        _header.Anchor(0, 0, 1, 0, 0, 96, 0, 260);
        AddChild(_header);

        _rules = PanelBox.Cream(Pattern.Dots);
        _rules.SetPad(28, 48, 28, 24);
        _rules.Anchor(0, 0, 0, 1, 40, 290, 600, -150);
        _rulesTitle = _rules.Title("", Pal.Red, 34, 36);
        _rules.Corner("star", 1, 96, new Vector2(-20, 14), 14);
        AddChild(_rules);
        _goal = Kit.Wrap("", 34, Pal.Red.Darker(0.12f), true);
        _text = Kit.Wrap("", 29, Pal.Ink);
        _art = new ControlsArt(Core.Contracts.ControlScheme.Stick, 170) { SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
        _controls = Kit.Wrap("", 30, Pal.Ink, true, HorizontalAlignment.Center);
        _other = Kit.Wrap("", 24, new Color(Pal.Ink, 0.8f), false, HorizontalAlignment.Center);
        _rules.AddChild(Kit.V(10, _goal, _text, Kit.Spacer(0, 0, true), _art, _controls, _other));

        _readyPanel = PanelBox.Night();
        _readyPanel.SetPad(22, 46, 22, 20);
        _readyPanel.Anchor(1, 0, 1, 1, -560, 290, -40, -34);
        _readyTitle = _readyPanel.Title("", Pal.Pine, 34, 36);
        _readyPanel.Corner("bell", 1, 104, new Vector2(-22, 10), 12);
        AddChild(_readyPanel);
        _list = new ReadyList();
        _readyPanel.AddChild(_list);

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
            // the other language, smaller (DESIGN §3 bilingual layout)
            string otherLang = I18n.IsZh ? I18n.En : I18n.ZhTw;
            _other.Text = OtherLanguage($"mg.{mg.Id}.goal", otherLang) + "\n" + OtherLanguage($"mg.{mg.Id}.controls", otherLang);
            AudioService.Music(mg.Id == "glide" ? "glide_1" : mg.Id);
        }
        var players = s.Players.Where(p => p.Playing && !p.Left).ToList();
        _list.Sync(s, players);
        int ready = players.Count(p => p.Ready);
        _readyTitle.Text = T("practice.ready", ("n", ready), ("total", players.Count));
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
    }

    private static readonly System.Collections.Generic.Dictionary<string, System.Collections.Generic.Dictionary<string, string>> OtherCache = new();

    /// <summary>Text of a key in a specific language (the spine's I18n only exposes the current one).</summary>
    private static string OtherLanguage(string key, string lang)
    {
        if (!OtherCache.TryGetValue(lang, out var map))
        {
            map = new();
            try
            {
                using var doc = JsonDocument.Parse(FileAccess.GetFileAsString($"res://i18n/{lang}.json"));
                void Walk(JsonElement e, string prefix)
                {
                    if (e.ValueKind == JsonValueKind.Object) foreach (var p in e.EnumerateObject()) Walk(p.Value, prefix.Length == 0 ? p.Name : prefix + "." + p.Name);
                    else if (e.ValueKind == JsonValueKind.String) map[prefix] = e.GetString() ?? "";
                }
                Walk(doc.RootElement, "");
            }
            catch (System.Exception e) { Log.Warn("ui", "i18n " + lang + ": " + e.Message); }
            OtherCache[lang] = map;
        }
        return map.GetValueOrDefault(key, "");
    }
}
