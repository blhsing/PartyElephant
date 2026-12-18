using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using PartyElephant.Core;
using PartyElephant.Core.Broadcast;
using PartyElephant.Core.Contracts;
using PartyElephant.Game.Commentary;
using PartyElephant.Game.Ui;

namespace PartyElephant.Game.Screens;

/// <summary>
/// Every host setting (PLAN §3), usable with mouse and keyboard, in the lobby and mid-game: minigames, rounds, time
/// limit + abort/finish, white elephant, steal limit + scope, jump-in seconds, language, music / sound volume and
/// mute, fullscreen, hotspot name / password (confirmation when phones are connected), reset to defaults.
/// Widgets are created once and refreshed from each SessionView, so sliders and text fields keep their state.
/// </summary>
public partial class SettingsPanel : ScrollContainer
{
    private readonly Node _modalHost;
    private readonly Dictionary<string, CandyButton> _games = new();
    private Stepper _rounds = null!, _limit = null!, _steal = null!, _jump = null!, _bonus = null!;
    private CandyToggle _limitOn = null!, _we = null!, _music = null!, _sfx = null!, _comm = null!, _full = null!, _duck = null!;
    private CandySlider _musicVol = null!, _sfxVol = null!, _commVol = null!, _crowdVol = null!;
    private Action<int> _modeSel = _ => { }, _scopeSel = _ => { }, _langSel = _ => { }, _labelSel = _ => { }, _bonusModeSel = _ => { };
    private LineEdit _ssid = null!, _pass = null!;
    private CandyButton _apply = null!;
    private Label _hotspotNote = null!, _roundsNote = null!;
    private Control _stealRow = null!, _scopeRow = null!, _jumpRow = null!, _modeRow = null!, _pricesRow = null!, _bonusRow = null!, _bonusModeRow = null!;
    private CandyToggle _prices = null!;
    private int _lastLimit = 30, _lastTotal = 8;
    private CandyToggle _botsOn = null!;
    private Stepper _bots = null!;
    private Stepper _laps = null!;
    private CandyToggle _rallySplit = null!;
    private Action<int> _skillSel = _ => { };
    private Action<int> _todSel = _ => { };
    private GameSettings? _cur;
    // ---- TMC sign-in (Display page)
    private CandyToggle _tmcOn = null!;
    private LineEdit _tmcKey = null!;
    private CandyButton _tmcSave = null!, _tmcTest = null!;
    private Label _tmcNote = null!;

    private static GameClient Client => GameClient.Instance;
    private static string T(string k) => I18n.T(k);
    private static string T(string k, params (string, object?)[] a) => I18n.T(k, a);

    // ---- live hosts (Hosts section)
    private CandyButton _pbpPick = null!, _colPick = null!, _pbpSample = null!, _colSample = null!, _urlTest = null!;
    private Label _pbpBlurb = null!, _colBlurb = null!, _urlNote = null!, _hostNote = null!, _prefetchNote = null!;
    private Control _pbpStar = null!, _colStar = null!;
    private LineEdit _url = null!;
    private SubtitleBox _sub = null!;
    private HostVoice? _pbpVoice, _colVoice;
    private bool _testing;

    public SettingsPanel(Node modalHost)
    {
        _modalHost = modalHost;
        // the panel scrolls (mouse wheel, or the keyboard / gamepad focus moving down) when it does not fit the window
        HorizontalScrollMode = ScrollMode.Disabled;
        FollowFocus = true;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        _root.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _root.SizeFlagsVertical = SizeFlags.ExpandFill;
        AddChild(_root);
        Build();
        if (Args.Value("settings-page") is { } sp && Enum.TryParse<Page>(sp, true, out var forced)) _page = forced;   // test hook
        ShowPage(_page);
    }

    // ---- pages (so each fits a 1080p screen without scrolling): the sub-tab bar on top, one two-column page below
    public enum Page { Game, Display, Hosts }
    private static Page _page = Page.Game;     // remembered while the game runs (the menu reopens on the last page)
    private readonly VBoxContainer _root = Kit.V(10);
    private readonly Dictionary<Page, HBoxContainer> _pages = new();
    private Action<int> _pageSel = _ => { };

    private (VBoxContainer left, VBoxContainer right) NewPage(Page page)
    {
        var cols = Kit.H(36);
        cols.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        cols.SizeFlagsVertical = SizeFlags.ExpandFill;
        var left = Kit.V(6).Expand();
        var right = Kit.V(6).Expand();
        cols.AddChild(left);
        cols.AddChild(right);
        _pages[page] = cols;
        _root.AddChild(cols);
        return (left, right);
    }

    private void ShowPage(Page page)
    {
        _page = page;
        foreach (var (p, c) in _pages) c.Visible = p == page;
        _pageSel((int)page);
        ScrollVertical = 0;
    }

    /// <summary>The page on show (the test hook's size log).</summary>
    private HBoxContainer _cols => _pages[_page];

    public override void _EnterTree()
    {
        if (BroadcastController.Instance is { } c) c.Client.StateChanged += OnServerState;
        if (BroadcastController.Instance is { } p) p.Prefetch.Changed += ShowPrefetch;
    }

    public override void _ExitTree()
    {
        if (BroadcastController.Instance is { } c) c.Client.StateChanged -= OnServerState;
        if (BroadcastController.Instance is { } p) p.Prefetch.Changed -= ShowPrefetch;
        BroadcastController.Instance?.CancelSample();     // closing the settings ends a running sample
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

    private Stepper _res = null!;

    private static string ResolutionLabel(string id) =>
        App.ParseResolution(id) is { } r ? $"{r.X} × {r.Y}" : T("settings.resNative", ("size", $"{App.NativeSize.X} × {App.NativeSize.Y}"));

    private void RefreshResolution()
    {
        var choices = App.ResolutionChoices();
        int i = Array.IndexOf(choices, App.Instance.Resolution);
        _res.Text = ResolutionLabel(App.Instance.Resolution);
        _res.SetLimits(i != 0, i < choices.Length - 1);
    }

    private void Build()
    {
        // sub-tabs (the most used page first) and, on the same row, the reset that applies to every page
        var (pageRow, pageSel) = Widgets.Segmented([T("settings.page.game"), T("settings.page.display"), T("settings.page.hosts")], (int)_page,
            i => { ShowPage((Page)i); AudioService.Sfx("ui_click"); }, 28);
        _pageSel = pageSel;
        var reset = new CandyButton(T("settings.reset"), Candy.Neutral, 26, "refresh", () =>
            Modal.Confirm(_modalHost, T("settings.reset"), T("settings.resetConfirm"), T("settings.reset"), () => Client.ResetSettings(), Candy.Danger));
        reset.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _root.AddChild(Kit.H(12, pageRow, Kit.Spacer(0, 0).Expand(), reset));

        // Game: what is played (left) and who plays it, the gift exchange and the bots (right)
        var (gL, gR) = NewPage(Page.Game);
        // Display & sound: language, screen, player labels, audio (left); the Wi-Fi hotspot (right)
        var (dL, dR) = NewPage(Page.Display);
        // Live hosts & party: the commentary hosts (left) and the party setup they use (right)
        var (hL, hR) = NewPage(Page.Hosts);

        // ---------------- game
        gL.AddChild(Section(T("settings.game"), Pal.Red, "star"));
        var games = new GridContainer { Columns = 2 };
        games.AddThemeConstantOverride("h_separation", 12);
        games.AddThemeConstantOverride("v_separation", 8);

        foreach (var id in MinigameRegistry.Menu(true))   // every minigame, the kart games included (their phone side is built)
        {
            string gid = id;
            var b = new CandyButton(T($"mg.{id}.name"), Candy.Neutral, 26, "check") { ToggleMode = false };
            b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            b.Pressed += () => Change(x =>
            {
                var set = x.Minigames.ToList();
                if (set.Contains(gid)) { if (set.Count > 1) set.Remove(gid); else AudioService.Sfx("ui_error"); }
                else set.Add(gid);
                return x with { Minigames = MinigameRegistry.Menu(true).Where(set.Contains).ToArray() };
            });
            _games[id] = b;
            games.AddChild(b);
        }
        gL.AddChild(games);

        _rounds = new Stepper("8");
        _rounds.Step += d => Change(x => x with { Rounds = Math.Clamp(x.Rounds + d, 1, GameSettings.MaxRounds) });
        _roundsNote = Kit.Text("", 24, Pal.InkSoft);
        gL.AddChild(Row(T("settings.rounds"), Kit.H(12, _rounds, _roundsNote)));

        _limitOn = new CandyToggle(false, on => Change(x => x with { TimeLimitMinutes = on ? _lastLimit : null }));
        _limit = new Stepper("30", 32, 150);
        _limit.Step += d => Change(x => x with { TimeLimitMinutes = Math.Clamp((x.TimeLimitMinutes ?? _lastLimit) + d * 5, 5, 600) });
        gL.AddChild(Row(T("settings.timeLimit"), Kit.H(12, _limitOn, _limit)));
        var (modeRow, modeSel) = Widgets.Segmented([T("settings.limitAbort"), T("settings.limitFinish")], 1,
            i => Change(x => x with { TimeLimitMode = i == 0 ? TimeLimitMode.Abort : TimeLimitMode.Finish }), 26);
        _modeSel = modeSel;
        _modeRow = Row(T("settings.whenTimeUp"), modeRow);
        gL.AddChild(_modeRow);

        // ---------------- white elephant and bots (right column of the Game page)
        gR.AddChild(Section(T("settings.whiteElephant"), Pal.Grape, "gift"));
        _we = new CandyToggle(true, on => Change(x => x with { WhiteElephant = on }));
        gR.AddChild(Row(T("settings.weOn"), _we));
        _steal = new Stepper("2");
        _steal.Step += d => Change(x => x with { StealLimit = Math.Clamp(x.StealLimit + d, 0, GameSettings.MaxStealLimit) });
        _stealRow = Row(T("settings.stealLimit"), _steal);
        gR.AddChild(_stealRow);
        var (scopeRow, scopeSel) = Widgets.Segmented([T("settings.perOwner"), T("settings.perGift")], 0,
            i => Change(x => x with { StealLimitScope = i == 0 ? StealLimitScope.PerOwner : StealLimitScope.PerGift }), 26);
        _scopeSel = scopeSel;
        _scopeRow = Row(T("settings.stealScope"), scopeRow);
        gR.AddChild(_scopeRow);
        _jump = new Stepper("5", 32, 150);
        _jump.Step += d => Change(x => x with { JumpInSeconds = Math.Clamp(x.JumpInSeconds + d, 0, 60) });
        _jumpRow = Row(T("settings.jumpIn"), _jump);
        gR.AddChild(_jumpRow);
        // AI price estimates of the unwrapped gifts (docs/GIFT_PRICE_PLAN.md): on by default, can change any time
        _prices = new CandyToggle(true, on => Change(x => x with { GiftPrices = on }));
        _pricesRow = Row(T("settings.giftPrices"), _prices);
        gR.AddChild(_pricesRow);
        // Santa's Bonus Sack: extra gifts given away by weighted draw during the exchange (0 = off)
        _bonus = new Stepper("0");
        _bonus.Step += d => Change(x => x with { BonusGifts = Math.Clamp(x.BonusGifts + d, 0, GameSettings.MaxBonusGifts) });
        _bonusRow = Row(T("settings.bonusGifts"), _bonus);
        gR.AddChild(_bonusRow);
        // how they are given away: weighted draw during the exchange, or cheapest gift first at the end
        var (bonusModeRow, bonusModeSel) = Widgets.Segmented([T("settings.bonusWeighted"), T("settings.bonusLowest")], 0,
            i => Change(x => x with { BonusMode = i == 0 ? BonusModes.Weighted : BonusModes.Lowest }), 24);
        _bonusModeSel = bonusModeSel;
        _bonusModeRow = Row(T("settings.bonusMode"), bonusModeRow);
        gR.AddChild(_bonusModeRow);

        gL.AddChild(Kit.Spacer(0, 4));
        gL.AddChild(Section(T("settings.rally"), Pal.Tangerine, "star"));
        _laps = new Stepper("3");
        _laps.Step += d => Change(x => x with { RallyLaps = Math.Clamp(x.RallyLaps + d, 1, 5) });
        gL.AddChild(Row(T("settings.rallyLaps"), _laps));
        // time of day: Random (default: day, sunset run or night from the seed), Day, Sunset run, Night
        var (todRow, todSel) = Widgets.Segmented([T("settings.rallyTimeRandom"), T("settings.rallyTimeDay"), T("settings.rallyTimeSunset"), T("settings.rallyTimeNight")], 0,
            i => Change(x => x with { RallyTimeOfDay = (RallyTimeOfDay)Math.Clamp(i, 0, 3) }), 22);
        _todSel = todSel;
        gL.AddChild(Row(T("settings.rallyTime"), todRow));
        _rallySplit = new CandyToggle(true, on => Change(x => x with { RallySplitScreen = on }));
        gL.AddChild(Row(T("settings.rallySplit"), _rallySplit));

        BuildHosts(hL);
        BuildParty(hR, hL);

        // ---------------- display & sound
        dL.AddChild(Section(T("settings.display"), Pal.Ice, "lang"));
        var (langRow, langSel) = Widgets.Segmented(["繁體中文", "English"], I18n.IsZh ? 0 : 1, i => I18n.SetLanguage(i == 0 ? I18n.ZhTw : I18n.En), 28);
        _langSel = langSel;
        dL.AddChild(Row(T("settings.language"), langRow));
        _full = new CandyToggle(App.Instance.IsFullscreen, _ => App.Instance.ToggleFullscreen());
        dL.AddChild(Row(T("settings.fullscreen"), Kit.H(12, _full, Widgets.KeyCap("F11"))));
        _res = new Stepper(ResolutionLabel(App.Instance.Resolution), 26, 300);
        _res.Step += d =>
        {
            var choices = App.ResolutionChoices();
            int i = Math.Max(0, Array.IndexOf(choices, App.Instance.Resolution));
            int j = Math.Clamp(i + d, 0, choices.Length - 1);
            if (j == i) return;
            App.Instance.SetResolution(choices[j]);
            RefreshResolution();
        };
        dL.AddChild(Row(T("settings.resolution"), _res));
        // floating player labels above avatars and karts in the minigames (TV and phones): the name alone (default) or badge + name
        var (labelRow, labelSel) = Widgets.Segmented([T("settings.labelName"), T("settings.labelBadge")], 0,
            i => Change(x => x with { LabelStyle = i == 0 ? LabelStyle.Name : LabelStyle.Badge }), 26);
        _labelSel = labelSel;
        dL.AddChild(Row(T("settings.labelStyle"), labelRow));

        _music = new CandyToggle(true, on => Change(x => x with { MusicOn = on }));
        _musicVol = new CandySlider(0.8f) { Fill = Pal.Pink };
        _musicVol.Expand();
        _musicVol.Changing += v => SetBus(AudioService.MusicBus, v);
        _musicVol.Committed += v => Change(x => x with { MusicVolume = Math.Round(v, 2) });
        dL.AddChild(Row(T("settings.music"), Kit.H(12, _music, _musicVol).Expand(), "music"));
        _sfx = new CandyToggle(true, on => Change(x => x with { SfxOn = on }));
        _sfxVol = new CandySlider(0.8f) { Fill = Pal.Gold };
        _sfxVol.Expand();
        _sfxVol.Changing += v => SetBus(AudioService.SfxBus, v);
        _sfxVol.Committed += v => { Change(x => x with { SfxVolume = Math.Round(v, 2) }); AudioService.Sfx("score_up"); };
        dL.AddChild(Row(T("settings.sfx"), Kit.H(12, _sfx, _sfxVol).Expand(), "sound"));
        _comm = new CandyToggle(true, on =>
        {
            Change(x => x with { CommentaryOn = on });
            if (on && _cur is { } c && PartySetupModal.Due(c with { CommentaryOn = true }, SpeechConfigured(c))) PartySetupModal.Open(_modalHost, c);
        });
        _commVol = new CandySlider(0.8f) { Fill = Pal.Ice };
        _commVol.Expand();
        _commVol.Changing += v => SetBus(AudioService.CommentaryBus, v);
        _commVol.Committed += v => Change(x => x with { CommentaryVolume = Math.Round(v, 2) });
        dL.AddChild(Row(T("settings.commentary"), Kit.H(12, _comm, _commVol).Expand(), "sound"));
        _crowdVol = new CandySlider(0.8f) { Fill = Pal.Tangerine };
        _crowdVol.Expand();
        _crowdVol.Changing += v => SetBus(AudioService.CrowdBus, v);
        _crowdVol.Committed += v => Change(x => x with { CrowdVolume = Math.Round(v, 2) });
        dL.AddChild(Row(T("settings.crowd"), _crowdVol, "sound"));
        _duck = new CandyToggle(true, on => Change(x => x with { DuckUnderHosts = on }));
        dL.AddChild(Row(T("settings.duck"), _duck, "sound"));

        gR.AddChild(Kit.Spacer(0, 4));
        gR.AddChild(Section(T("bots.title"), Pal.Gold.Darker(0.12f), "bot"));
        _botsOn = new CandyToggle(false, on => Change(x => x with { TotalPlayers = on ? Math.Max(_lastTotal, 2) : null }));
        _bots = new Stepper("8", 32, 110);
        _bots.Step += d => Change(x => x with { TotalPlayers = Math.Clamp((x.TotalPlayers ?? _lastTotal) + d, 1, 36) });
        gR.AddChild(Row(T("bots.totalPlayers"), Kit.H(12, _botsOn, _bots)));
        var skills = Enum.GetValues<BotSkill>();
        var (skillRow, skillSel) = Widgets.Segmented(skills.Select(BotUi.SkillName).ToArray(), 1, i => Change(x => x with { BotSkill = skills[i] }), 22);
        _skillSel = skillSel;
        gR.AddChild(Row(T("bots.skillLabel"), skillRow));

        dR.AddChild(Section(T("settings.hotspot"), Pal.Pine, "wifi"));
        _ssid = new LineEdit { MaxLength = 32, SelectAllOnFocus = true }.Expand();
        _pass = new LineEdit { MaxLength = 63, SelectAllOnFocus = true }.Expand();
        _ssid.TextChanged += _ => HotspotDirty();
        _pass.TextChanged += _ => HotspotDirty();
        _ssid.TextSubmitted += _ => ApplyHotspot();
        _pass.TextSubmitted += _ => ApplyHotspot();
        dR.AddChild(Row(T("settings.hotspotName"), _ssid));
        dR.AddChild(Row(T("settings.hotspotPassword"), _pass));
        _apply = new CandyButton(T("settings.applyHotspot"), Candy.Confirm, 28, "check", ApplyHotspot);
        _hotspotNote = Kit.Wrap("", 24, Pal.InkSoft);
        dR.AddChild(Kit.H(14, _apply, _hotspotNote));

        BuildTmc(dR);
    }

    // ------------------------------------------------------------------ TMC sign-in (docs/TMC_LAPTOP_MODE.md)

    /// <summary>The TMC sign-in switch (GameSettings.RequireTmcAuth: also the host's way to turn it off mid-party) and the online host key,
    /// entered once and kept encrypted by the server (never shown again).</summary>
    private void BuildTmc(Control col)
    {
        col.AddChild(Kit.Spacer(0, 4));
        col.AddChild(Section(T("settings.tmc"), Pal.Grape, "lock"));
        _tmcOn = new CandyToggle(false, on => Change(x => x with { RequireTmcAuth = on }));
        col.AddChild(Row(T("settings.tmcOn"), _tmcOn));
        col.AddChild(Kit.Wrap(T("settings.tmcOnNote"), 22, Pal.InkSoft));
        _tmcKey = new LineEdit { MaxLength = 512, Secret = true, PlaceholderText = T("settings.tmcKeyPh"), SelectAllOnFocus = true }.Expand();
        _tmcKey.TextSubmitted += _ => SaveTmcKey();
        col.AddChild(Row(T("settings.tmcKey"), _tmcKey));
        _tmcSave = new CandyButton(T("settings.tmcKeySave"), Candy.Confirm, 24, "save", SaveTmcKey);
        _tmcTest = new CandyButton(T("settings.tmcKeyTest"), Candy.Neutral, 24, "wifi", TestTmc);
        _tmcNote = Kit.Wrap("", 22, Pal.InkSoft).Expand();
        col.AddChild(Kit.H(12, _tmcSave, _tmcTest, _tmcNote));
    }

    private sealed record OnlineStatusData(bool KeySet, string? KeySource, string? Url, int Pending, string? LastError);

    private void ShowTmcStatus(HostReply r)
    {
        if (!IsInstanceValid(_tmcNote) || r.As<OnlineStatusData>() is not { } st) return;
        var text = st.KeySource == "env" ? T("settings.tmcKeyEnv") : st.KeySet ? T("settings.tmcKeySet") : T("settings.tmcKeyMissing");
        if (st.Pending > 0) text += " " + T("settings.tmcPending", ("n", st.Pending));
        _tmcNote.Text = text;
        _tmcNote.AddThemeColorOverride("font_color", st.KeySet ? Pal.InkSoft : Pal.Berry);
        _tmcTest.SetDisabled(!st.KeySet);
    }

    private async void RefreshTmcStatus() => ShowTmcStatus(await Client.Request("onlineStatus"));

    private async void SaveTmcKey()
    {
        var key = _tmcKey.Text.Trim();
        var r = await Client.Request("onlineKey", new { key });
        if (!IsInstanceValid(_tmcKey)) return;
        _tmcKey.Text = "";                                   // never kept on screen
        Notify.Show(r.Ok ? T(key.Length > 0 ? "settings.tmcKeySaved" : "settings.tmcKeyCleared") : T("common.failed"), r.Ok ? NotifyKind.Success : NotifyKind.Error);
        ShowTmcStatus(r);
    }

    private async void TestTmc()
    {
        _tmcTest.SetDisabled(true);
        var r = await Client.Request("onlineTest", null, 30);
        if (!IsInstanceValid(_tmcTest)) return;
        Notify.Show(T(r.Ok ? "settings.tmcTestOk" : "settings.tmcTestFail"), r.Ok ? NotifyKind.Success : NotifyKind.Error);
        ShowTmcStatus(r);
    }

    // ------------------------------------------------------------------ party setup

    private readonly PartySetupForm _party = new();

    /// <summary>Something that can speak is set up (a speech server address), so the first-time party-setup step makes sense.</summary>
    internal static bool SpeechConfigured(GameSettings st) => EndpointService.Configured(st);

    private void OpenPartySetup()
    {
        if (_cur is { } c && IsInsideTree()) PartySetupModal.Open(_modalHost, c);
    }

    private void BuildParty(Control left, Control memory)
    {
        left.AddChild(Section(T("setup.title"), Pal.Pine, "star"));
        left.AddChild(_party);
        var clear = new CandyButton(T("setup.clearHistory"), Candy.Neutral, 26, "refresh", () =>
            Modal.Confirm(_modalHost, T("setup.clearHistory"), T("setup.clearHistoryConfirm"), T("setup.clearHistory"), async () =>
            {
                var r = await Client.ClearPlayerHistory();
                Notify.Show(r.Ok ? T("setup.historyCleared") : T("common.failed"), r.Ok ? NotifyKind.Success : NotifyKind.Error);
            }, Candy.Danger));
        clear.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        memory.AddChild(Kit.H(14, clear, Kit.Wrap(T("setup.historyNote"), 24, Pal.InkSoft).Expand()));   // what the hosts remember: with the hosts (the party column is full)
    }

    // ------------------------------------------------------------------ live hosts

    private static string VoiceLang => I18n.IsZh ? "zh" : "en";

    private void BuildHosts(Control left)
    {
        left.AddChild(Section(T("settings.hosts.title"), Pal.Tangerine.Darker(0.08f), "sound"));

        left.AddChild(HostRow(HostSeat.PlayByPlay, T("settings.hosts.playByPlay"), out _pbpPick, out _pbpSample, out _pbpBlurb, out _pbpStar));
        left.AddChild(HostRow(HostSeat.Colour, T("settings.hosts.colour"), out _colPick, out _colSample, out _colBlurb, out _colStar));

        _sub = new SubtitleBox(28, true) { SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 76) };
        left.AddChild(_sub);
        _hostNote = Kit.Wrap("", 24, Pal.Berry);
        _hostNote.Visible = false;
        left.AddChild(_hostNote);
        _url = new LineEdit { MaxLength = 200, SelectAllOnFocus = true, PlaceholderText = T("settings.hosts.serverHint") }.Expand();
        _url.AddThemeFontSizeOverride("font_size", 26);
        _url.TextSubmitted += _ => RunTest();
        _urlTest = new CandyButton(T("settings.hosts.test"), Candy.Ice, 26, "refresh", RunTest);
        left.AddChild(Row(T("settings.hosts.server"), Kit.H(10, _url, _urlTest).Expand()));
        _urlNote = Kit.Wrap("", 24, Pal.InkSoft);
        left.AddChild(_urlNote);
        _prefetchNote = Kit.Wrap("", 24, Pal.InkSoft);
        _prefetchNote.Visible = false;
        left.AddChild(_prefetchNote);
        var endpoints = new CandyButton(T("endpoints.open"), Candy.Neutral, 26, "gear", () => { if (_modalHost is not null) EndpointsDialog.Open(_modalHost); });
        endpoints.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        left.AddChild(Kit.H(14, endpoints, Kit.Wrap(T("endpoints.openNote"), 24, Pal.InkSoft).Expand()));

    }

    private Control HostRow(HostSeat seat, string label, out CandyButton pick, out CandyButton sample, out Label blurb, out Control star)
    {
        var l = Kit.Text(label, 28, Pal.Ink, true);
        l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        l.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        var p = new CandyButton("", Candy.Neutral, 26, "star") { SizeFlagsHorizontal = SizeFlags.ExpandFill, ClickSfx = "ui_click" };
        p.Pressed += () => OpenPicker(seat);
        var smp = new CandyButton(T("settings.hosts.sample"), Candy.Ice, 24, "play", () => SampleCurrent(seat));
        smp.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        var top = Kit.H(12, l, smp);

        var rec = PanelBox.Chip(Pal.Gold, 14, 3);
        rec.SetPad(10, 0, 12, 2);
        rec.AddChild(Kit.H(6, new Icon("star", 22, Pal.Ink), Kit.Text(T("settings.hosts.recommended"), 22, Pal.Ink, true)));
        rec.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        var b = Kit.Wrap("", 24, Pal.InkSoft);
        var under = Kit.H(10, rec, b);

        pick = p; sample = smp; blurb = b; star = rec;
        var col = Kit.V(2, top, p, under);
        col.AddThemeConstantOverride("separation", 2);
        return col;
    }

    private HostVoice? Current(HostSeat seat) => seat == HostSeat.PlayByPlay ? _pbpVoice : _colVoice;

    private void RefreshHosts(GameSettings st)
    {
        var cat = BroadcastData.Voices;
        bool have = cat is not null;
        foreach (var c in new Control[] { _pbpPick, _colPick, _pbpSample, _colSample }) c.Visible = have;
        if (cat is null)
        {
            _pbpBlurb.Text = _colBlurb.Text = T("settings.hosts.noCatalogue");
            _pbpStar.Visible = _colStar.Visible = false;
            return;
        }
        _pbpVoice = cat.Resolve(HostSeat.PlayByPlay, st.HostVoicePlayByPlay, st.HostVoiceColour);
        _colVoice = cat.Resolve(HostSeat.Colour, st.HostVoiceColour, _pbpVoice.Id);
        foreach (var (v, pick, blurb, star) in new[] { (_pbpVoice, _pbpPick, _pbpBlurb, _pbpStar), (_colVoice, _colPick, _colBlurb, _colStar) })
        {
            pick.Text = v.Label(VoiceLang);
            pick.IconGlyph = v.Approved ? "star" : null;
            blurb.Text = v.Blurb(VoiceLang);
            star.Visible = v.Approved;
        }
        if (!_url.HasFocus()) _url.Text = st.BroadcastUrl ?? "";
        ShowServerState();
        ShowPrefetch();
    }

    /// <summary>The speech clip prefetch (plan 4.9): "N of M clips ready" while the lines of the party are rendered ahead, then "M clips ready".</summary>
    private void ShowPrefetch()
    {
        if (!IsInsideTree() || _prefetchNote is null) return;
        var pf = BroadcastController.Instance?.Prefetch;
        if (pf is null || !pf.HasPlan) { _prefetchNote.Visible = false; return; }
        _prefetchNote.Visible = true;
        _prefetchNote.Text = pf.Prefetching
            ? T("settings.hosts.prefetch", ("n", pf.Ready), ("m", pf.Total))
            : T("settings.hosts.prefetchDone", ("m", pf.Total));
        _prefetchNote.AddThemeColorOverride("font_color", pf.Prefetching ? Pal.InkSoft : Pal.DeepPine);
    }

    private void OnServerState(SpeechServerState s) { if (!_testing) ShowServerState(); }

    private void ShowServerState()
    {
        if (!IsInsideTree() || _urlNote is null) return;
        var state = BroadcastController.Instance?.Client.State ?? SpeechServerState.None;
        (_urlNote.Text, var color) = state switch
        {
            SpeechServerState.Connected => (T("settings.hosts.connected"), Pal.DeepPine),
            SpeechServerState.NotReachable => (T("settings.hosts.notConnected"), Pal.Berry),
            SpeechServerState.Unknown => (T("settings.hosts.checking"), Pal.InkSoft),
            _ => (T("settings.hosts.empty"), Pal.InkSoft),
        };
        _urlNote.AddThemeColorOverride("font_color", color);
    }

    /// <summary>Saves the address and asks the server's /health (a short timeout; the game never waits for it).</summary>
    private async void RunTest()
    {
        if (BroadcastController.Instance is not { } ctl || _cur is null) return;
        string text = _url.Text.Trim();
        string? url = text.Length == 0 ? null : text;
        if (url != _cur.BroadcastUrl) EndpointService.SetGpuAddress(url);
        ctl.Client.Configure(url);
        if (url is null) { ShowServerState(); return; }
        _testing = true;
        _urlNote.Text = T("settings.hosts.checking");
        _urlNote.AddThemeColorOverride("font_color", Pal.InkSoft);
        bool ok = await ctl.Client.CheckHealthAsync();
        _testing = false;
        if (!IsInsideTree()) return;
        ShowServerState();
        AudioService.Sfx(ok ? "ui_click" : "ui_error");
    }

    private void OpenPicker(HostSeat seat)
    {
        if (BroadcastData.Voices is not { } cat || _modalHost is null) return;
        var other = Current(seat == HostSeat.PlayByPlay ? HostSeat.Colour : HostSeat.PlayByPlay);
        var mine = Current(seat);
        var list = cat.PickerFor(seat, other?.Id);
        var m = Modal.Show(_modalHost, T(seat == HostSeat.PlayByPlay ? "settings.hosts.pickPlayByPlay" : "settings.hosts.pickColour"), Pal.Tangerine.Darker(0.08f), 1240);
        var box = Kit.V(8);
        box.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true, CustomMinimumSize = new Vector2(0, 600) };
        scroll.AddChild(box);
        m.Body.AddChild(scroll);
        CandyButton? focus = null;
        foreach (var v in list)
        {
            var voice = v;
            bool isCurrent = mine?.Id == v.Id;
            var b = new CandyButton(v.Label(VoiceLang), Candy.Neutral, 28, isCurrent ? "check" : v.Approved ? "star" : null, () => { m.Close(); Pick(seat, voice); })
            { Selected = isCurrent };
            b.CustomMinimumSize = new Vector2(360, 0);
            b.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            var blurb = Kit.Wrap(v.Blurb(VoiceLang), 26, Pal.InkSoft);
            blurb.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            var row = Kit.H(14, b, blurb);
            if (v.Approved)
            {
                var rec = PanelBox.Chip(Pal.Gold, 14, 3);
                rec.SetPad(10, 0, 12, 2);
                rec.AddChild(Kit.H(6, new Icon("star", 22, Pal.Ink), Kit.Text(T("settings.hosts.recommended"), 22, Pal.Ink, true)));
                rec.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                row.AddChild(rec);
            }
            box.AddChild(row);
            if (isCurrent || focus is null) focus = isCurrent ? b : focus ?? b;
        }
        var cancel = new CandyButton(T("common.cancel"), Candy.Neutral, 30, "back", m.Close) { ClickSfx = "ui_back" };
        m.Buttons.AddChild(cancel);
        var f = focus;
        m.Ready += () => f?.GrabFocus();
    }

    private void Pick(HostSeat seat, HostVoice voice)
    {
        Change(x => seat == HostSeat.PlayByPlay ? x with { HostVoicePlayByPlay = voice.Id } : x with { HostVoiceColour = voice.Id });
        // show the choice now; the server's session view confirms it a moment later
        if (seat == HostSeat.PlayByPlay) { _pbpVoice = voice; _pbpPick.Text = voice.Label(VoiceLang); _pbpPick.IconGlyph = voice.Approved ? "star" : null; _pbpBlurb.Text = voice.Blurb(VoiceLang); _pbpStar.Visible = voice.Approved; }
        else { _colVoice = voice; _colPick.Text = voice.Label(VoiceLang); _colPick.IconGlyph = voice.Approved ? "star" : null; _colBlurb.Text = voice.Blurb(VoiceLang); _colStar.Visible = voice.Approved; }
        RunSample(voice);
    }

    private void SampleCurrent(HostSeat seat)
    {
        if (Current(seat) is { } v) RunSample(v);
    }

    private void ShowNote() => EnsureControlVisible(_hostNote);

    private void Note(string? text)
    {
        _hostNote.Text = text ?? "";
        _hostNote.Visible = !string.IsNullOrEmpty(text);
        if (_hostNote.Visible) CallDeferred(nameof(ShowNote));
    }

    /// <summary>Speaks a random sample line in this voice (lively) and shows it as a subtitle; picking again cancels it.</summary>
    private async void RunSample(HostVoice voice)
    {
        if (BroadcastController.Instance is not { } ctl) { Note(T("settings.hosts.noServer")); return; }
        _sub.Clear();
        Note(null);
        var (result, line, _) = await ctl.PlaySampleAsync(voice);
        if (!IsInsideTree()) return;
        switch (result)
        {
            case BroadcastController.SampleResult.Superseded: return;
            case BroadcastController.SampleResult.NoServer: Note(T("settings.hosts.noServer")); AudioService.Sfx("ui_error"); return;
            case BroadcastController.SampleResult.CommentaryOff: Note(T("settings.hosts.commentaryOff")); return;
            case BroadcastController.SampleResult.NoData: Note(T("settings.hosts.noCatalogue")); return;
        }
        string who = voice.Label(VoiceLang);
        line!.Started += l => { if (IsInsideTree()) { _sub.Show(who, l.Text); EnsureControlVisible(_sub); } };
        line.Ended += l =>
        {
            if (!IsInsideTree()) return;
            _sub.Ended();
            if (l.Status == LineStatus.Failed) Note(T("settings.hosts.sampleFailed"));
        };
    }

    // test hooks (docs/ARCHITECTURE.md section 5): --settings-scroll=PX (9999 = bottom), --settings-sample-at=S[,S] (alternates the hosts)
    private readonly List<double> _testSampleAt = new(Args.SecondsList("settings-sample-at"));
    private int _testSampleSeat;

    private int? _testScroll;
    private string? _testPick = Args.Value("settings-pick");   // --settings-pick=pbp|col opens that seat's picker
    private bool _testSetup = Args.Has("settings-setup");   // --settings-setup opens the party-setup step
    private bool _testEndpoints = Args.Has("settings-endpoints");   // --settings-endpoints opens the model endpoints dialog

    public override void _Process(double delta)
    {
        if (_testScroll is { } px && IsVisibleInTree() && Size.Y > 0)
        {
            _testScroll = null;
            CallDeferred(nameof(TestScroll), px);
        }
        if (_testPick is { } which && IsVisibleInTree() && Size.Y > 0 && Log.Now > 3.8 && Current(HostSeat.PlayByPlay) is not null)
        {
            _testPick = null;
            OpenPicker(which == "col" ? HostSeat.Colour : HostSeat.PlayByPlay);
        }
        if (_testEndpoints && IsVisibleInTree() && Size.Y > 0 && Log.Now > 3.8 && _cur is not null) { _testEndpoints = false; EndpointsDialog.Open(_modalHost); }
        if (_testSetup && IsVisibleInTree() && Size.Y > 0 && Log.Now > 3.8 && _cur is not null) { _testSetup = false; OpenPartySetup(); }
        if (_testSampleAt.Count > 0 && Log.Now >= _testSampleAt[0] && IsVisibleInTree())
        {
            _testSampleAt.RemoveAt(0);
            SampleCurrent(_testSampleSeat++ % 2 == 0 ? HostSeat.PlayByPlay : HostSeat.Colour);
        }
    }

    private async void TestScroll(int px)
    {
        await ToSignal(GetTree().CreateTimer(0.4), SceneTreeTimer.SignalName.Timeout);
        ScrollVertical = px;
        Log.Info("test", $"settings panel size={Size} cols min={_cols.GetCombinedMinimumSize()} left={_cols.GetChild<Control>(0).GetCombinedMinimumSize()} right={_cols.GetChild<Control>(1).GetCombinedMinimumSize()} vbar={GetVScrollBar().Size}");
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
        _laps.Text = st.RallyLaps.ToString();
        _laps.SetLimits(st.RallyLaps > 1, st.RallyLaps < 5);
        _rallySplit.SetOn(st.RallySplitScreen);
        _todSel((int)st.RallyTimeOfDay);
        bool inRound = s.Phase is Phase.Pick or Phase.Practice or Phase.Countdown or Phase.Playing;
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
        _prices.SetOn(st.GiftPrices);
        foreach (var r in new[] { _stealRow, _scopeRow, _jumpRow, _pricesRow, _bonusRow, _bonusModeRow }) r.Modulate = new Color(1, 1, 1, st.WhiteElephant && (r != _bonusModeRow || st.BonusGifts > 0) ? 1 : 0.4f);
        _bonusModeSel(st.BonusMode == BonusModes.Lowest ? 1 : 0);
        _bonus.Text = st.BonusGifts == 0 ? T("common.off") : st.BonusGifts.ToString();
        _bonus.SetLimits(st.BonusGifts > 0, st.BonusGifts < GameSettings.MaxBonusGifts);
        _steal.Text = st.StealLimit.ToString();
        _steal.SetLimits(st.StealLimit > 0, st.StealLimit < GameSettings.MaxStealLimit);
        _scopeSel(st.StealLimitScope == StealLimitScope.PerOwner ? 0 : 1);
        _jump.Text = st.JumpInSeconds == 0 ? T("common.off") : T("common.seconds", ("n", st.JumpInSeconds));
        _jump.SetLimits(st.JumpInSeconds > 0, st.JumpInSeconds < 60);
        _langSel(st.Language == I18n.En ? 1 : 0);
        _labelSel(st.LabelStyle == LabelStyle.Badge ? 1 : 0);
        _full.SetOn(App.Instance.IsFullscreen);
        RefreshResolution();
        if (st.TotalPlayers is { } tp) _lastTotal = tp;
        _botsOn.SetOn(st.TotalPlayers is not null);
        _bots.Visible = st.TotalPlayers is not null;
        _bots.Text = (st.TotalPlayers ?? _lastTotal).ToString();
        _bots.SetLimits((st.TotalPlayers ?? 0) > 1, (st.TotalPlayers ?? 0) < 36);
        _skillSel((int)st.BotSkill);
        _music.SetOn(st.MusicOn);
        _sfx.SetOn(st.SfxOn);
        _comm.SetOn(st.CommentaryOn);
        _duck.SetOn(st.DuckUnderHosts);
        if (!_musicVol.Dragging) _musicVol.Value = (float)st.MusicVolume;
        if (!_sfxVol.Dragging) _sfxVol.Value = (float)st.SfxVolume;
        if (!_commVol.Dragging) _commVol.Value = (float)st.CommentaryVolume;
        if (!_crowdVol.Dragging) _crowdVol.Value = (float)st.CrowdVolume;
        if (first || (!_ssid.HasFocus() && !_pass.HasFocus() && !_apply.Visible))
        {
            _ssid.Text = st.HotspotName;
            _pass.Text = st.HotspotPassword;
        }
        RefreshHosts(st);
        _party.Refresh(st);
        if (first && _modalHost is not null && PartySetupModal.Due(st, SpeechConfigured(st))) CallDeferred(nameof(OpenPartySetup));
        if (first && Args.Value("settings-scroll") is { } sc && int.TryParse(sc, out int px)) _testScroll = px;   // test hook
        HotspotDirty();
        _tmcOn.SetOn(st.RequireTmcAuth);
        if (first) RefreshTmcStatus();
    }
}
