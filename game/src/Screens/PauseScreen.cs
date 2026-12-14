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
/// When the only reasons are players adjusting their phone settings (PauseReason.PhoneSettings) or their graphics in a
/// kart game (PauseReason.GraphicsAdjust), a calmer variant: "Waiting for {name}" with their live avatars and what each
/// is doing, when the game continues by itself, and whether the other players may skip the wait; the host's Resume
/// becomes "Don't wait" (hidden when only graphics adjustments hold the game: those end with the players' Ready or
/// after a minute). The music is ducked while paused.
/// </summary>
[Screen(ScreenKeys.Pause)]
public partial class PauseScreen : PeScreen
{
    private Backdrop _bg = null!;
    private PanelBox _panel = null!;
    private ToyTitle _title = null!, _count = null!;
    private VBoxContainer _reasons = null!, _settingsBox = null!;
    private HBoxContainer _faces = null!;
    private PanelBox _autoChip = null!;
    private Label _autoLabel = null!, _skipLabel = null!;
    private CandyButton _resume = null!, _menu = null!;
    private Label _hint = null!, _countCaption = null!;
    private TextureRect _mascot = null!;
    private string _sig = "";
    private bool _settingsMode;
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

        _title = new ToyTitle(T("pause.title"), 110) { Colors = [Pal.Ice, Pal.Grape, Pal.Pink, Pal.Gold], MaxWidth = 900 };
        _reasons = Kit.V(12);

        // settings variant: the players' faces, when the game continues by itself, whether others may skip
        _faces = Kit.H(36);
        _faces.Alignment = BoxContainer.AlignmentMode.Center;
        _autoLabel = Kit.Text("", 30, Pal.Ink, true);
        _autoChip = PanelBox.Chip(Pal.Snow, 14, 3);
        var autoRow = Kit.H(10, new Bubble("hourglass", Pal.Ice, 44), _autoLabel);
        autoRow.Alignment = BoxContainer.AlignmentMode.Center;
        _autoChip.AddChild(autoRow);
        _autoChip.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        _skipLabel = Kit.Wrap("", 26, Pal.InkSoft, false, HorizontalAlignment.Center);
        _settingsBox = Kit.V(16, _faces, _autoChip, _skipLabel);
        _settingsBox.Visible = false;

        _hint = Kit.Wrap(T("pause.hint"), 26, Pal.InkSoft, false, HorizontalAlignment.Center);
        _resume = new CandyButton(T("pause.resume"), Candy.Confirm, 40, "play", () => Client.Resume());
        _menu = new CandyButton(T("pause.menu"), Candy.Neutral, 32, "gear", () => ScreenRouter.Instance.SetHostMenu(true));
        _menu.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        var buttons = Kit.H(22, _menu, _resume);
        buttons.Alignment = BoxContainer.AlignmentMode.Center;
        _panel.AddChild(Kit.V(18, _title, _reasons, _settingsBox, _hint, buttons));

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

    public override void OnExit() => AudioService.Instance?.SetPauseDuck(false);
    public override void _ExitTree() => AudioService.Instance?.SetPauseDuck(false);

    public override void OnLanguageChanged()
    {
        _hint.Text = T("pause.hint");
        _menu.Text = T("pause.menu");
        _countCaption.Text = T("pause.resumingIn");
        _sig = "";
        if (Session is { } s) OnSession(s);
    }

    private static bool IsPhone(PauseReason r) => r is PauseReason.PhoneDisconnected or PauseReason.PhoneHidden or PauseReason.PhoneSettings or PauseReason.GraphicsAdjust;
    /// <summary>A player adjusting something on their phone: no reason to kick, shown in the calm variant.</summary>
    private static bool IsAdjusting(PauseReason r) => r is PauseReason.PhoneSettings or PauseReason.GraphicsAdjust;

    public override void OnSession(SessionView s)
    {
        bool counting = !s.Paused && s.ResumeIn is > 0;
        _panel.Visible = !counting;
        _count.Visible = counting;
        _countCaption.Visible = counting;
        _bg.Modulate = new Color(1, 1, 1, counting ? 0.45f : 1);
        MouseFilter = counting ? MouseFilterEnum.Ignore : MouseFilterEnum.Stop;
        AudioService.Instance?.SetPauseDuck(s.Paused);
        if (counting) { _resumeAt = Log.Now + s.ResumeIn!.Value; return; }
        _resumeAt = -1;
        _shown = -1;

        var settings = s.PauseReasons.Where(r => IsAdjusting(r.Reason)).ToList();
        bool mode = settings.Count > 0 && settings.Count == s.PauseReasons.Count;
        bool gfxOnly = mode && settings.All(r => r.Reason == PauseReason.GraphicsAdjust);
        // structure only (time and skip lines change every second without rebuilding the live avatars)
        string sig = mode + "|" + string.Join('|', s.PauseReasons.Select(r => $"{r.Reason}{r.PlayerId}" + (mode ? "" : $"{r.SecondsLeft}"))) + "|" +
                     string.Join(',', s.Players.Select(p => $"{p.Id}{p.Left}{p.Connected}{p.Hidden}{p.Name}{p.AvatarId}")) + I18n.Language;
        if (sig == _sig) { UpdateSettingsLines(settings); return; }
        _sig = sig;
        _settingsMode = mode;
        _resume.Visible = !gfxOnly; // graphics adjustments end with the players' Ready or the minute, not the host
        _reasons.Visible = !mode;
        _settingsBox.Visible = mode;
        Kit.Clear(_reasons);
        Kit.Clear(_faces);
        var slots = Players.Slots(s);

        if (mode)
        {
            var who = settings.Select(r => (r, p: Players.Find(s, r.PlayerId))).Where(x => x.p is not null).Select(x => (x.r, p: x.p!)).ToList();
            _title.FontSize = 92;
            _title.Text = who.Count == 1 ? T("pause.settings.title1", ("name", who[0].p.Name)) : T("pause.settings.titleN", ("n", who.Count));
            float face = who.Count <= 1 ? 190 : who.Count == 2 ? 160 : 120;
            float nameW = who.Count <= 1 ? 520 : who.Count == 2 ? 360 : 240;
            foreach (var (r, p) in who.Take(4))
            {
                var tile = Widgets.LiveFace(p.AvatarId, face, out _, Situation.Waiting);
                var name = Kit.Name(p.Name, 40, Pal.Slot(slots.GetValueOrDefault(p.Id)).Darker(0.35f), nameW, HorizontalAlignment.Center);
                bool gfx = r.Reason == PauseReason.GraphicsAdjust;
                var doing = Kit.Text(T(gfx ? "pause.gfx.doing" : "pause.settings.doing"), 26, Pal.InkSoft, false, 0, null, HorizontalAlignment.Center);
                var card = Kit.V(8, tile, name, doing);
                if (gfx) // "not ready yet" chip under the name: the game waits for their Ready
                {
                    var chip = PanelBox.Chip(Pal.Gold, 12, 3);
                    var chipRow = Kit.H(8, new Bubble("star", Pal.Pink, 34), Kit.Text(T("pause.gfx.notReady"), 24, Pal.Ink, true));
                    chipRow.Alignment = BoxContainer.AlignmentMode.Center;
                    chip.AddChild(chipRow);
                    chip.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
                    card.AddChild(chip);
                }
                card.Alignment = BoxContainer.AlignmentMode.Center;
                _faces.AddChild(card);
            }
            if (who.Count > 4) _faces.AddChild(Kit.Text($"+{who.Count - 4}", 44, Pal.InkSoft, true));
            bool anyGfx = settings.Any(r => r.Reason == PauseReason.GraphicsAdjust);
            _hint.Text = T(gfxOnly ? "pause.gfx.hint" : anyGfx ? "pause.gfx.hintMixed" : "pause.settings.hint");
            _resume.Text = T("pause.dontWait");
            _hint.Visible = true;
            UpdateSettingsLines(settings);
            return;
        }

        _title.FontSize = 110;
        _title.Text = T("pause.title");
        _hint.Text = T("pause.hint");
        _resume.Text = T("pause.resume");
        bool phones = false;
        foreach (var r in s.PauseReasons.OrderBy(r => IsPhone(r.Reason) ? 1 : 0))
        {
            var p = Players.Find(s, r.PlayerId);
            string key = "pause.reason." + char.ToLowerInvariant(r.Reason.ToString()[0]) + r.Reason.ToString()[1..];
            var (glyph, color) = r.Reason switch
            {
                PauseReason.PhoneDisconnected => ("wifiOff", Pal.Tangerine),
                PauseReason.PhoneHidden => ("eye", Pal.Gold),
                PauseReason.PhoneSettings => ("gear", Pal.Ice),
                PauseReason.GraphicsAdjust => ("star", Pal.Pink),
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
                row.AddChild(Kit.Wrap(T(key.Replace("pause.reason.", "pause.short."), ("time", Kit.Time(r.SecondsLeft ?? 0))), 28, Pal.Ink));
                if (!IsAdjusting(r.Reason)) // adjusting settings or graphics is no reason to kick anyone
                {
                    var kick = new CandyButton(T("pause.kick"), Candy.Danger, 26, "door", () =>
                        Modal.Confirm(this, T("pause.kick"), T("pause.kickConfirm", ("name", name)), T("pause.kick"), () => Client.Kick(id), Candy.Danger, null, "door"));
                    kick.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                    row.AddChild(kick);
                }
            }
            else row.AddChild(Kit.Wrap(T(key, ("name", "?")), 32, Pal.Ink, true));
            _reasons.AddChild(row);
        }
        _hint.Visible = phones;
    }

    /// <summary>"Continues by itself in 0:42" (the soonest) and, once anyone may skip, the skip line.</summary>
    private void UpdateSettingsLines(List<PauseInfo> settings)
    {
        if (!_settingsMode || settings.Count == 0) return;
        int left = settings.Min(r => r.SecondsLeft ?? 0);
        _autoLabel.Text = T("pause.settings.auto", ("time", Kit.Time(left)));
        bool skip = settings.Any(r => r.CanSkip); // only settings sheets can be skipped, never a graphics adjustment
        _skipLabel.Text = T("pause.settings.skip");
        _skipLabel.Visible = skip;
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
