using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using PartyElephant.Core;
using PartyElephant.Core.Contracts;
using PartyElephant.Game.Ui;

namespace PartyElephant.Game.Screens;

/// <summary>
/// Every host setting (PLAN §3), usable with mouse and keyboard, in the lobby and mid-game: minigames, rounds, time
/// limit + abort/finish, white elephant, steal limit + scope, jump-in seconds, language, music / sound volume and
/// mute, fullscreen, hotspot name / password (confirmation when phones are connected), reset to defaults.
/// Widgets are created once and refreshed from each SessionView, so sliders and text fields keep their state.
/// </summary>
public partial class SettingsPanel : HBoxContainer
{
    private readonly Node _modalHost;
    private readonly Dictionary<string, CandyButton> _games = new();
    private Stepper _rounds = null!, _limit = null!, _steal = null!, _jump = null!;
    private CandyToggle _limitOn = null!, _we = null!, _music = null!, _sfx = null!, _comm = null!, _full = null!;
    private CandySlider _musicVol = null!, _sfxVol = null!, _commVol = null!, _crowdVol = null!;
    private Action<int> _modeSel = _ => { }, _scopeSel = _ => { }, _langSel = _ => { };
    private LineEdit _ssid = null!, _pass = null!;
    private CandyButton _apply = null!;
    private Label _hotspotNote = null!, _roundsNote = null!;
    private Control _stealRow = null!, _scopeRow = null!, _jumpRow = null!, _modeRow = null!;
    private int _lastLimit = 30, _lastTotal = 8;
    private CandyToggle _botsOn = null!;
    private Stepper _bots = null!;
    private Action<int> _skillSel = _ => { };
    private GameSettings? _cur;

    private static GameClient Client => GameClient.Instance;
    private static string T(string k) => I18n.T(k);
    private static string T(string k, params (string, object?)[] a) => I18n.T(k, a);

    public SettingsPanel(Node modalHost)
    {
        _modalHost = modalHost;
        AddThemeConstantOverride("separation", 36);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        Build();
    }

    public SettingsPanel() : this(null!) { }

    private static void Change(Func<GameSettings, GameSettings> edit) => Client.ChangeSettings(edit);

    private static HBoxContainer Row(string label, Control ctl, string? icon = null)
    {
        var row = Kit.H(12);
        row.CustomMinimumSize = new Vector2(0, 62);
        if (icon is not null) row.AddChild(new Icon(icon, 34, Pal.InkSoft));
        var l = Kit.Text(label, 30, Pal.Ink, true);
        l.CustomMinimumSize = new Vector2(icon is null ? 236 : 190, 0);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        row.AddChild(l);
        ctl.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(ctl);
        return row;
    }

    private static Control Section(string title, Color color, string icon)
    {
        var chip = PanelBox.Chip(color, 16, 4);
        chip.SetPad(14, 2, 20, 4);
        chip.AddChild(Kit.H(8, new Icon(icon, 30, Pal.Snow), Kit.Text(title, 28, Pal.Snow, true, 6)));
        chip.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        return chip;
    }

    private void Build()
    {
        var left = Kit.V(6).Expand();
        var right = Kit.V(6).Expand();
        AddChild(left);
        AddChild(right);

        // ---------------- game
        left.AddChild(Section(T("settings.game"), Pal.Red, "star"));
        var games = new GridContainer { Columns = 2 };
        games.AddThemeConstantOverride("h_separation", 12);
        games.AddThemeConstantOverride("v_separation", 8);
        foreach (var id in MinigameRegistry.Builtin)
        {
            string gid = id;
            var b = new CandyButton(T($"mg.{id}.name"), Candy.Neutral, 26, "check") { ToggleMode = false };
            b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            b.Pressed += () => Change(x =>
            {
                var set = x.Minigames.ToList();
                if (set.Contains(gid)) { if (set.Count > 1) set.Remove(gid); else AudioService.Sfx("ui_error"); }
                else set.Add(gid);
                return x with { Minigames = MinigameRegistry.Builtin.Where(set.Contains).ToArray() };
            });
            _games[id] = b;
            games.AddChild(b);
        }
        left.AddChild(games);

        _rounds = new Stepper("8");
        _rounds.Step += d => Change(x => x with { Rounds = Math.Clamp(x.Rounds + d, 1, GameSettings.MaxRounds) });
        _roundsNote = Kit.Text("", 24, Pal.InkSoft);
        left.AddChild(Row(T("settings.rounds"), Kit.H(12, _rounds, _roundsNote)));

        _limitOn = new CandyToggle(false, on => Change(x => x with { TimeLimitMinutes = on ? _lastLimit : null }));
        _limit = new Stepper("30", 32, 150);
        _limit.Step += d => Change(x => x with { TimeLimitMinutes = Math.Clamp((x.TimeLimitMinutes ?? _lastLimit) + d * 5, 5, 600) });
        left.AddChild(Row(T("settings.timeLimit"), Kit.H(12, _limitOn, _limit)));
        var (modeRow, modeSel) = Widgets.Segmented([T("settings.limitAbort"), T("settings.limitFinish")], 1,
            i => Change(x => x with { TimeLimitMode = i == 0 ? TimeLimitMode.Abort : TimeLimitMode.Finish }), 26);
        _modeSel = modeSel;
        _modeRow = Row(T("settings.whenTimeUp"), modeRow);
        left.AddChild(_modeRow);

        left.AddChild(Kit.Spacer(0, 4));
        left.AddChild(Section(T("settings.whiteElephant"), Pal.Grape, "gift"));
        _we = new CandyToggle(true, on => Change(x => x with { WhiteElephant = on }));
        left.AddChild(Row(T("settings.weOn"), _we));
        _steal = new Stepper("2");
        _steal.Step += d => Change(x => x with { StealLimit = Math.Clamp(x.StealLimit + d, 0, GameSettings.MaxStealLimit) });
        _stealRow = Row(T("settings.stealLimit"), _steal);
        left.AddChild(_stealRow);
        var (scopeRow, scopeSel) = Widgets.Segmented([T("settings.perOwner"), T("settings.perGift")], 0,
            i => Change(x => x with { StealLimitScope = i == 0 ? StealLimitScope.PerOwner : StealLimitScope.PerGift }), 26);
        _scopeSel = scopeSel;
        _scopeRow = Row(T("settings.stealScope"), scopeRow);
        left.AddChild(_scopeRow);
        _jump = new Stepper("5", 32, 150);
        _jump.Step += d => Change(x => x with { JumpInSeconds = Math.Clamp(x.JumpInSeconds + d, 0, 60) });
        _jumpRow = Row(T("settings.jumpIn"), _jump);
        left.AddChild(_jumpRow);

        // ---------------- display & sound
        right.AddChild(Section(T("settings.display"), Pal.Ice, "lang"));
        var (langRow, langSel) = Widgets.Segmented(["繁體中文", "English"], I18n.IsZh ? 0 : 1, i => I18n.SetLanguage(i == 0 ? I18n.ZhTw : I18n.En), 28);
        _langSel = langSel;
        right.AddChild(Row(T("settings.language"), langRow));
        _full = new CandyToggle(App.Instance.IsFullscreen, _ => App.Instance.ToggleFullscreen());
        right.AddChild(Row(T("settings.fullscreen"), Kit.H(12, _full, Widgets.KeyCap("F11"))));

        _music = new CandyToggle(true, on => Change(x => x with { MusicOn = on }));
        _musicVol = new CandySlider(0.8f) { Fill = Pal.Pink };
        _musicVol.Expand();
        _musicVol.Changing += v => SetBus(AudioService.MusicBus, v);
        _musicVol.Committed += v => Change(x => x with { MusicVolume = Math.Round(v, 2) });
        right.AddChild(Row(T("settings.music"), Kit.H(12, _music, _musicVol).Expand(), "music"));
        _sfx = new CandyToggle(true, on => Change(x => x with { SfxOn = on }));
        _sfxVol = new CandySlider(0.8f) { Fill = Pal.Gold };
        _sfxVol.Expand();
        _sfxVol.Changing += v => SetBus(AudioService.SfxBus, v);
        _sfxVol.Committed += v => { Change(x => x with { SfxVolume = Math.Round(v, 2) }); AudioService.Sfx("score_up"); };
        right.AddChild(Row(T("settings.sfx"), Kit.H(12, _sfx, _sfxVol).Expand(), "sound"));
        _comm = new CandyToggle(true, on => Change(x => x with { CommentaryOn = on }));
        _commVol = new CandySlider(0.8f) { Fill = Pal.Ice };
        _commVol.Expand();
        _commVol.Changing += v => SetBus(AudioService.CommentaryBus, v);
        _commVol.Committed += v => Change(x => x with { CommentaryVolume = Math.Round(v, 2) });
        right.AddChild(Row(T("settings.commentary"), Kit.H(12, _comm, _commVol).Expand(), "sound"));
        _crowdVol = new CandySlider(0.8f) { Fill = Pal.Tangerine };
        _crowdVol.Expand();
        _crowdVol.Changing += v => SetBus(AudioService.CrowdBus, v);
        _crowdVol.Committed += v => Change(x => x with { CrowdVolume = Math.Round(v, 2) });
        right.AddChild(Row(T("settings.crowd"), _crowdVol, "sound"));

        right.AddChild(Kit.Spacer(0, 4));
        right.AddChild(Section(T("bots.title"), Pal.Gold.Darker(0.12f), "bot"));
        _botsOn = new CandyToggle(false, on => Change(x => x with { TotalPlayers = on ? Math.Max(_lastTotal, 2) : null }));
        _bots = new Stepper("8", 32, 110);
        _bots.Step += d => Change(x => x with { TotalPlayers = Math.Clamp((x.TotalPlayers ?? _lastTotal) + d, 1, 36) });
        right.AddChild(Row(T("bots.totalPlayers"), Kit.H(12, _botsOn, _bots)));
        var skills = Enum.GetValues<BotSkill>();
        var (skillRow, skillSel) = Widgets.Segmented(skills.Select(BotUi.SkillName).ToArray(), 1, i => Change(x => x with { BotSkill = skills[i] }), 22);
        _skillSel = skillSel;
        right.AddChild(Row(T("bots.skillLabel"), skillRow));

        right.AddChild(Section(T("settings.hotspot"), Pal.Pine, "wifi"));
        _ssid = new LineEdit { MaxLength = 32, SelectAllOnFocus = true }.Expand();
        _pass = new LineEdit { MaxLength = 63, SelectAllOnFocus = true }.Expand();
        _ssid.TextChanged += _ => HotspotDirty();
        _pass.TextChanged += _ => HotspotDirty();
        _ssid.TextSubmitted += _ => ApplyHotspot();
        _pass.TextSubmitted += _ => ApplyHotspot();
        right.AddChild(Row(T("settings.hotspotName"), _ssid));
        right.AddChild(Row(T("settings.hotspotPassword"), _pass));
        _apply = new CandyButton(T("settings.applyHotspot"), Candy.Confirm, 28, "check", ApplyHotspot);
        _hotspotNote = Kit.Wrap("", 24, Pal.InkSoft);
        right.AddChild(Kit.H(14, _apply, _hotspotNote));

        right.AddChild(Kit.Spacer(0, 0, true));
        var reset = new CandyButton(T("settings.reset"), Candy.Neutral, 26, "refresh", () =>
            Modal.Confirm(_modalHost, T("settings.reset"), T("settings.resetConfirm"), T("settings.reset"), () => Client.ResetSettings(), Candy.Danger));
        reset.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        right.AddChild(reset);
    }

    private static void SetBus(string bus, float v)
    {
        int i = AudioServer.GetBusIndex(bus);
        if (i >= 0) AudioServer.SetBusVolumeDb(i, Mathf.LinearToDb(Math.Clamp(v, 0.001f, 1)));
    }

    private void HotspotDirty()
    {
        if (_cur is null) return;
        string ssid = _ssid.Text.Trim(), pass = _pass.Text;
        bool dirty = ssid != _cur.HotspotName || pass != _cur.HotspotPassword;
        string? problem = ssid.Length == 0 ? T("net.err.ssidEmpty")
            : System.Text.Encoding.UTF8.GetByteCount(ssid) > 32 ? T("net.err.ssidTooLong")
            : pass.Length is < 8 or > 63 ? T("net.err.passwordLength")
            : pass.Any(c => c < 0x20 || c > 0x7E) ? T("net.err.passwordChars") : null;
        _apply.Visible = dirty;
        _apply.SetDisabled(problem is not null);
        _hotspotNote.Text = dirty ? problem ?? T("settings.hotspotRestartNote") : "";
        _hotspotNote.AddThemeColorOverride("font_color", problem is not null && dirty ? Pal.Berry : Pal.InkSoft);
    }

    private int PhonesConnected()
    {
        int n = Client.Session?.Players.Count(p => !p.IsBot && p.Connected && !p.Left) ?? 0;
        var st = Client.NetStatus;
        if (st.ValueKind == JsonValueKind.Object && st.TryGetProperty("clientCount", out var cc) && cc.TryGetInt32(out int c)) n = Math.Max(n, c);
        return n;
    }

    private void ApplyHotspot()
    {
        if (_cur is null || _apply.Disabled || !_apply.Visible) return;
        string ssid = _ssid.Text.Trim(), pass = _pass.Text;
        async void Do()
        {
            var r = await Client.ChangeSettings(x => x with { HotspotName = ssid, HotspotPassword = pass });
            if (!r.Ok) { Notify.Show(T("settings.hotspotFailed"), NotifyKind.Error); return; }
            await Client.Network("restartHotspot");
            Notify.Show(T("settings.hotspotApplied"), NotifyKind.Success);
        }
        int phones = PhonesConnected();
        if (phones > 0)
            Modal.Confirm(_modalHost, T("settings.hotspotConfirmTitle"), T("settings.hotspotConfirm", ("n", phones)), T("settings.applyHotspot"), Do, Candy.Danger);
        else Do();
    }

    public void Refresh(SessionView s)
    {
        var st = s.Settings;
        bool first = _cur is null;
        _cur = st;
        foreach (var (id, b) in _games)
        {
            bool on = st.Minigames.Contains(id);
            b.Selected = on;
            b.IconGlyph = on ? "check" : "plus";
        }
        bool inRound = s.Phase is Phase.Practice or Phase.Countdown or Phase.Playing;
        int minRounds = Math.Max(1, s.RoundsPlayed + (inRound ? 1 : 0));
        _rounds.Text = st.Rounds.ToString();
        _rounds.SetLimits(st.Rounds > minRounds, st.Rounds < GameSettings.MaxRounds);
        _roundsNote.Text = s.Phase == Phase.Lobby ? "" : T("settings.roundsPlayed", ("n", s.RoundsPlayed));
        if (st.TimeLimitMinutes is { } m) _lastLimit = m;
        _limitOn.SetOn(st.TimeLimitMinutes is not null);
        _limit.Visible = st.TimeLimitMinutes is not null;
        _limit.Text = T("common.minutes", ("n", st.TimeLimitMinutes ?? _lastLimit));
        _limit.SetLimits((st.TimeLimitMinutes ?? 0) > 5, true);
        _modeRow.Modulate = new Color(1, 1, 1, st.TimeLimitMinutes is null ? 0.4f : 1);
        _modeSel(st.TimeLimitMode == TimeLimitMode.Abort ? 0 : 1);
        _we.SetOn(st.WhiteElephant);
        _we.Disabled = s.Phase is Phase.Podium or Phase.WhiteElephant or Phase.Finished;
        foreach (var r in new[] { _stealRow, _scopeRow, _jumpRow }) r.Modulate = new Color(1, 1, 1, st.WhiteElephant ? 1 : 0.4f);
        _steal.Text = st.StealLimit.ToString();
        _steal.SetLimits(st.StealLimit > 0, st.StealLimit < GameSettings.MaxStealLimit);
        _scopeSel(st.StealLimitScope == StealLimitScope.PerOwner ? 0 : 1);
        _jump.Text = st.JumpInSeconds == 0 ? T("common.off") : T("common.seconds", ("n", st.JumpInSeconds));
        _jump.SetLimits(st.JumpInSeconds > 0, st.JumpInSeconds < 60);
        _langSel(st.Language == I18n.En ? 1 : 0);
        _full.SetOn(App.Instance.IsFullscreen);
        if (st.TotalPlayers is { } tp) _lastTotal = tp;
        _botsOn.SetOn(st.TotalPlayers is not null);
        _bots.Visible = st.TotalPlayers is not null;
        _bots.Text = (st.TotalPlayers ?? _lastTotal).ToString();
        _bots.SetLimits((st.TotalPlayers ?? 0) > 1, (st.TotalPlayers ?? 0) < 36);
        _skillSel((int)st.BotSkill);
        _music.SetOn(st.MusicOn);
        _sfx.SetOn(st.SfxOn);
        _comm.SetOn(st.CommentaryOn);
        if (!_musicVol.Dragging) _musicVol.Value = (float)st.MusicVolume;
        if (!_sfxVol.Dragging) _sfxVol.Value = (float)st.SfxVolume;
        if (!_commVol.Dragging) _commVol.Value = (float)st.CommentaryVolume;
        if (!_crowdVol.Dragging) _crowdVol.Value = (float)st.CrowdVolume;
        if (first || (!_ssid.HasFocus() && !_pass.HasFocus() && !_apply.Visible))
        {
            _ssid.Text = st.HotspotName;
            _pass.Text = st.HotspotPassword;
        }
        HotspotDirty();
    }
}
