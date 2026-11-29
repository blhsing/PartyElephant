using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Core;
using PartyElephant.Game.Ui;

namespace PartyElephant.Game.Screens;

/// <summary>
/// Pause overlay: why the game is paused, which players it is waiting for (with a Kick button each), Resume and
/// host-menu buttons, and the 3-2-1 countdown when the game is about to continue.
/// </summary>
[Screen(ScreenKeys.Pause)]
public partial class PauseScreen : PeScreen
{
    private Backdrop _bg = null!;
    private PanelBox _panel = null!;
    private ToyTitle _title = null!, _count = null!;
    private VBoxContainer _reasons = null!;
    private CandyButton _resume = null!, _menu = null!;
    private Label _hint = null!, _countCaption = null!;
    private TextureRect _mascot = null!;
    private string _sig = "";
    private double _resumeAt = -1, _t;
    private int _shown = -1;

    public override void OnEnter(SessionView? session)
    {
        MouseFilter = MouseFilterEnum.Stop;
        _bg = new Backdrop(false, false, 0.8f);
        AddChild(_bg);

        _panel = PanelBox.Cream(Pattern.Dots);
        _panel.SetPad(48, 30, 48, 34);
        _panel.CustomMinimumSize = new Vector2(980, 0);
        _panel.Corner("holly", 0, 130, new Vector2(26, 22), -24);
        _panel.Corner("bauble_red", 3, 100, new Vector2(-30, -14), 10);
        _mascot = new TextureRect
        {
            Texture = Kit.Mascot, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        var holder = Kit.Center(_panel).Full();
        AddChild(holder);
        // Pao peeks over the top-right edge of the panel
        _mascot.Anchor(1, 0, 1, 0, -250, -150, -30, 60);
        _panel.Deco.AddChild(_mascot);
        _panel.Deco.MoveChild(_mascot, 0);

        _title = new ToyTitle(T("pause.title"), 110) { Colors = [Pal.Ice, Pal.Grape, Pal.Pink, Pal.Gold] };
        _reasons = Kit.V(12);
        _hint = Kit.Wrap(T("pause.hint"), 26, Pal.InkSoft, false, HorizontalAlignment.Center);
        _resume = new CandyButton(T("pause.resume"), Candy.Confirm, 40, "play", () => Client.Resume());
        _menu = new CandyButton(T("pause.menu"), Candy.Neutral, 32, "gear", () => ScreenRouter.Instance.SetHostMenu(true));
        _menu.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        var buttons = Kit.H(22, _menu, _resume);
        buttons.Alignment = BoxContainer.AlignmentMode.Center;
        _panel.AddChild(Kit.V(18, _title, _reasons, _hint, buttons));

        _count = new ToyTitle("", 340) { Bob = false, Colors = [Pal.Gold] };
        _count.Anchor(0.5f, 0.5f, 0.5f, 0.5f, -400, -260, 400, 260);
        _count.Visible = false;
        AddChild(_count);
        _countCaption = Kit.Text(T("pause.resumingIn"), 54, Pal.Snow, true, 14, Pal.Ink, HorizontalAlignment.Center);
        _countCaption.Anchor(0, 0.5f, 1, 0.5f, 0, 230, 0, 310);
        _countCaption.Visible = false;
        AddChild(_countCaption);
        Kit.Pop(_panel);
        AudioService.Sfx("ui_pause");
        _resume.Ready += () => _resume.GrabFocus();
    }

    public override void OnLanguageChanged()
    {
        _title.Text = T("pause.title");
        _hint.Text = T("pause.hint");
        _resume.Text = T("pause.resume");
        _menu.Text = T("pause.menu");
        _countCaption.Text = T("pause.resumingIn");
        _sig = "";
        if (Session is { } s) OnSession(s);
    }

    public override void OnSession(SessionView s)
    {
        bool counting = !s.Paused && s.ResumeIn is > 0;
        _panel.Visible = !counting;
        _count.Visible = counting;
        _countCaption.Visible = counting;
        _bg.Modulate = new Color(1, 1, 1, counting ? 0.45f : 1);
        MouseFilter = counting ? MouseFilterEnum.Ignore : MouseFilterEnum.Stop;
        if (counting) { _resumeAt = Log.Now + s.ResumeIn!.Value; return; }
        _resumeAt = -1;
        _shown = -1;

        string sig = string.Join('|', s.PauseReasons.Select(r => $"{r.Reason}{r.PlayerId}")) + "|" +
                     string.Join(',', s.Players.Select(p => $"{p.Id}{p.Left}{p.Connected}{p.Hidden}{p.Name}")) + I18n.Language;
        if (sig == _sig) return;
        _sig = sig;
        Kit.Clear(_reasons);
        var slots = Players.Slots(s);
        bool phones = false;
        foreach (var r in s.PauseReasons.OrderBy(r => r.Reason is PauseReason.PhoneDisconnected or PauseReason.PhoneHidden ? 1 : 0))
        {
            var p = Players.Find(s, r.PlayerId);
            string key = "pause.reason." + char.ToLowerInvariant(r.Reason.ToString()[0]) + r.Reason.ToString()[1..];
            var (glyph, color) = r.Reason switch
            {
                PauseReason.PhoneDisconnected => ("wifiOff", Pal.Tangerine),
                PauseReason.PhoneHidden => ("eye", Pal.Gold),
                PauseReason.HostUnfocused => ("info", Pal.Ice),
                _ => ("pause", Pal.Grape),
            };
            var row = Kit.H(14, new Bubble(glyph, color, 56));
            if (p is not null)
            {
                phones = true;
                int id = p.Id;
                string name = p.Name;
                row.AddChild(Widgets.PlayerChip(p, slots.GetValueOrDefault(p.Id), 28, true, 240));
                row.AddChild(Kit.Wrap(T(key.Replace("pause.reason.", "pause.short.")), 28, Pal.Ink));
                var kick = new CandyButton(T("pause.kick"), Candy.Danger, 26, "door", () =>
                    Modal.Confirm(this, T("pause.kick"), T("pause.kickConfirm", ("name", name)), T("pause.kick"), () => Client.Kick(id), Candy.Danger, null, "door"));
                kick.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                row.AddChild(kick);
            }
            else row.AddChild(Kit.Wrap(T(key, ("name", "?")), 32, Pal.Ink, true));
            _reasons.AddChild(row);
        }
        _hint.Visible = phones;
    }

    public override void _Process(double delta)
    {
        _t += delta;
        _mascot.PivotOffset = new Vector2(_mascot.Size.X / 2, _mascot.Size.Y);
        _mascot.Rotation = Mathf.Sin((float)_t * 1.4f) * 0.05f;
        if (_resumeAt < 0) return;
        int n = Math.Clamp((int)Math.Ceiling(_resumeAt - Log.Now), 1, 3);
        if (n == _shown) return;
        _shown = n;
        _count.Colors = [n switch { 3 => Pal.Red, 2 => Pal.Gold, _ => Pal.Ice }];
        _count.Text = n.ToString();
        _count.Restart();
        AudioService.Sfx("countdown_beep");
    }
}
