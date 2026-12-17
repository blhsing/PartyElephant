using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Core;
using PartyElephant.Game.Ui;

namespace PartyElephant.Game.Screens;

/// <summary>
/// Host menu (Esc): game controls and kick list, settings, save / load, history browser, network, quit.
/// Opening it during a round pauses the game (the router does that).
/// </summary>
[Screen(ScreenKeys.HostMenu)]
public partial class HostMenuScreen : PeScreen
{
    public enum Tab { Game, Settings, Saves, History, Network }

    private static Tab _initial = Tab.Game;
    private Tab _tab;
    private readonly Dictionary<Tab, CandyButton> _tabButtons = new();
    private PanelBox _panel = null!;
    private Label _title = null!, _status = null!;
    private MarginContainer _content = null!;
    private SettingsPanel? _settings;
    private NetworkPanel? _network;
    private string _gameSig = "";
    private List<SaveSummary>? _saves;
    private List<HistorySummary>? _history;
    private HistoryRecord? _record;
    private readonly Dictionary<string, bool> _cropLocal = new();
    private LineEdit? _saveName;

    /// <summary>Opens the host menu on a tab (or switches the tab when it is already open).</summary>
    public static void Open(Tab tab)
    {
        _initial = tab;
        var router = ScreenRouter.Instance;
        if (router.Find(ScreenKeys.HostMenu) is HostMenuScreen open) open.Show(tab);
        else router.SetHostMenu(true);
    }

    public override void OnEnter(SessionView? session)
    {
        MouseFilter = MouseFilterEnum.Stop;
        AddChild(new Backdrop(false, false, 0.93f));
        _panel = PanelBox.Cream(Pattern.Dots);
        _panel.SetPad(34, 52, 34, 30);
        _panel.Anchor(0, 0, 1, 1, 70, 70, -70, -50);
        _title = _panel.Title("", Pal.Red, 40, 44);
        _panel.Corner("bow_gold", 1, 150, new Vector2(-40, 14), 10);
        _panel.Corner("holly", 2, 130, new Vector2(34, -24), -20);
        AddChild(_panel);

        var root = Kit.H(30);
        _panel.AddChild(root);
        var side = Kit.V(14);
        side.CustomMinimumSize = new Vector2(330, 0);
        root.AddChild(side);
        foreach (var (tab, icon) in new[] { (Tab.Game, "play"), (Tab.Settings, "gear"), (Tab.Saves, "save"), (Tab.History, "history"), (Tab.Network, "wifi") })
        {
            var t = tab;
            var b = new CandyButton("", Candy.Neutral, 32, icon, () => Show(t));
            _tabButtons[tab] = b;
            side.AddChild(b);
        }
        side.AddChild(Kit.Spacer(0, 0, true));
        _status = Kit.Wrap("", 26, Pal.InkSoft, true, HorizontalAlignment.Center);
        side.AddChild(_status);
        var close = new CandyButton("", Candy.Confirm, 32, "back", () => ScreenRouter.Instance.SetHostMenu(false)) { ClickSfx = null, Name = "Close" };
        side.AddChild(close);
        var quit = new CandyButton("", Candy.Danger, 28, "door", () =>
            Modal.Confirm(this, T("menu.quit"), T("menu.quitConfirm"), T("menu.quit"), () => App.Instance.Quit(), Candy.Danger)) { Name = "Quit" };
        side.AddChild(quit);

        var sep = new ColorRect { Color = new Color(Pal.Caramel, 0.35f), CustomMinimumSize = new Vector2(4, 0), MouseFilter = MouseFilterEnum.Ignore };
        root.AddChild(sep);
        _content = new MarginContainer().Expand(true, true);
        // a new window size can change the player grid columns
        Resized += () => { if (_tab == Tab.Game && Session is { } rs) BuildGame(rs); };
        root.AddChild(_content);
        Kit.Pop(_panel, 0, 0.9f);
        Relabel();
        if (Args.Value("menu-tab") is { } mt && Enum.TryParse<Tab>(mt, true, out var forcedTab)) _initial = forcedTab; // test hook
        Show(_initial);
        _initial = Tab.Game;
    }

    public override void OnExit()
    {
        if (_settings is not null && !_settings.IsInsideTree()) _settings.QueueFree();
        if (_network is not null && !_network.IsInsideTree()) _network.QueueFree();
    }

    public override void OnLanguageChanged()
    {
        Relabel();
        foreach (var c in _content.GetChildren()) { _content.RemoveChild(c); c.QueueFree(); }
        if (_settings is not null && !_settings.IsQueuedForDeletion()) _settings.QueueFree();
        if (_network is not null && !_network.IsQueuedForDeletion()) _network.QueueFree();
        _settings = null;
        _network = null;
        Show(_tab, true);
    }

    private void Relabel()
    {
        _title.Text = T("menu.title");
        _tabButtons[Tab.Game].Text = T("menu.game");
        _tabButtons[Tab.Settings].Text = T("menu.settings");
        _tabButtons[Tab.Saves].Text = T("menu.saves");
        _tabButtons[Tab.History].Text = T("menu.history");
        _tabButtons[Tab.Network].Text = T("menu.network");
        ((CandyButton)_panel.FindChild("Close", true, false)).Text = T("menu.close");
        ((CandyButton)_panel.FindChild("Quit", true, false)).Text = T("menu.quit");
    }

    public override bool OnBack()
    {
        if (base.OnBack()) return true;
        if (_tab == Tab.History && _record is not null) { _record = null; Show(Tab.History, true); AudioService.Sfx("ui_back"); return true; }
        return false;
    }

    private void Show(Tab tab, bool force = false)
    {
        if (tab == _tab && _content.GetChildCount() > 0 && !force) return;
        _tab = tab;
        foreach (var (t, b) in _tabButtons) b.Kind = t == tab ? Candy.Primary : Candy.Neutral;
        foreach (var c in _content.GetChildren())
        {
            _content.RemoveChild(c);
            if (c != _settings && c != _network) c.QueueFree();
        }
        _gameSig = "";
        var s = Session;
        switch (tab)
        {
            case Tab.Settings:
                _settings ??= new SettingsPanel(this);
                _content.AddChild(_settings);
                if (s is not null) _settings.Refresh(s);
                break;
            case Tab.Network:
                _network ??= new NetworkPanel(this);
                _content.AddChild(_network);
                break;
            case Tab.Saves: BuildSaves(); _ = LoadSaves(); break;
            case Tab.History: BuildHistory(); if (_history is null) _ = LoadHistory(); break;
            default: if (s is not null) BuildGame(s); break;
        }
    }

    public override void OnSession(SessionView s)
    {
        string phase = T("phase." + ScreenKeys.ForPhase(s.Phase));
        _status.Text = s.Phase == Phase.Lobby ? phase : $"{phase}\n{T("hud.round", ("n", Math.Max(1, s.Round)), ("total", s.Rounds))}";
        if (_tab == Tab.Settings) _settings?.Refresh(s);
        else if (_tab == Tab.Network) _network?.Refresh(s);
        else if (_tab == Tab.Game) BuildGame(s);
    }

    // ================================================================ game tab

    private void BuildGame(SessionView s)
    {
        string sig = $"{(int)GetViewportRect().Size.X}|{s.Phase}|{s.Paused}|{s.ResumeIn is > 0}|{s.WhiteElephant?.RetakeGiftId}|{I18n.Language}|" +
                     string.Join(',', s.Players.Select(p => $"{p.Id}{p.Left}{p.Connected}{p.Name}{p.Points}{p.BotSkill}{p.BotSkillOverride}")) + s.Demo + s.Settings.BotSkill + "|k" + string.Join(',', (s.Kicked ?? []).Select(k => k.Id));
        if (sig == _gameSig) return;
        _gameSig = sig;
        foreach (var c in _content.GetChildren()) { _content.RemoveChild(c); c.QueueFree(); }
        var v = Kit.V(18);
        _content.AddChild(v);
        var c2 = Client;

        var actions = new HFlowContainer();
        actions.AddThemeConstantOverride("h_separation", 16);
        actions.AddThemeConstantOverride("v_separation", 14);
        v.AddChild(actions);
        if (s.Phase is not (Phase.Lobby or Phase.Finished))
            actions.AddChild(s.Paused
                ? new CandyButton(T("pause.resume"), Candy.Confirm, 34, "play", () => { c2.Resume(); ScreenRouter.Instance.SetHostMenu(false); })
                : new CandyButton(T("menu.pause"), Candy.Gold, 34, "pause", () => c2.Pause()));
        switch (s.Phase)
        {
            case Phase.Lobby:
                bool demoStart = !s.Players.Any(p => !p.Left && !p.IsBot);
                actions.AddChild(new CandyButton(T(demoStart ? "lobby.startDemo" : "lobby.start"), demoStart ? Candy.Steal : Candy.Primary, 34, "play", () =>
                {
                    _ = LobbyScreen.StartOrDemo();
                    ScreenRouter.Instance.SetHostMenu(false);
                }));
                break;
            case Phase.Practice or Phase.Pick:
                actions.AddChild(new CandyButton(T("practice.forceStart"), Candy.Primary, 34, "flag", () => { c2.ForceStart(); ScreenRouter.Instance.SetHostMenu(false); }));
                break;
            case Phase.RoundResults or Phase.Podium:
                actions.AddChild(new CandyButton(T("common.next"), Candy.Primary, 34, "play", () => { c2.Next(); ScreenRouter.Instance.SetHostMenu(false); }));
                break;
            case Phase.WhiteElephant:
                actions.AddChild(new CandyButton(T("we.skipTurn"), Candy.Steal, 30, "refresh", () => c2.WeCancelTurn()));
                if (s.WhiteElephant?.RetakeGiftId is not null)
                    actions.AddChild(new CandyButton(T("we.cancelRetake"), Candy.Neutral, 30, "camera", () => c2.Retake(null)));
                break;
        }
        actions.AddChild(new CandyButton(T("menu.newGame"), Candy.Neutral, 30, "refresh", () =>
        {
            if (s.Phase is Phase.Lobby or Phase.Finished) c2.NewGame();
            else Modal.Confirm(this, T("menu.newGame"), T("menu.newGameConfirm"), T("menu.newGame"), () => c2.NewGame(), Candy.Danger);
        }));
        actions.AddChild(new CandyButton(T("menu.copyScreen"), Candy.Neutral, 30, "camera", () => Screenshot.Instance.CopyToClipboard(false)));
        if (s.Demo) actions.AddChild(new CandyButton(T("demo.stop"), Candy.Steal, 30, "cross", () => { c2.Request("stopDemo"); ScreenRouter.Instance.SetHostMenu(false); }));

        var head = Kit.H(12, Kit.Text(T("menu.players", ("n", s.Players.Count(p => !p.Left))), 32, Pal.Ink, true), Kit.Spacer(0, 0, true));
        var note = PanelBox.Chip(s.Paused ? Pal.Pine : Pal.Gold, 14, 3);
        note.SetPad(14, 2, 14, 4);
        note.AddChild(Kit.Text(s.Paused ? T("menu.kickHintPaused") : T("menu.kickHint"), 24, s.Paused ? Pal.Snow : Pal.Ink, true, s.Paused ? 5 : 0));
        head.AddChild(note);
        v.AddChild(head);

        // columns from the room the panel really has (any window size / aspect): 3 whenever 2 would need more rows
        // than fit (so a full party never scrolls), else 2; with 3 on a narrower panel the rows go compact. Each cell
        // stretches and names clip with an ellipsis, so nothing runs past the panel.
        var view = GetViewportRect().Size;
        float avail = view.X - 2 * 70 - 2 * 34 - 330 - 2 * 30 - 4 - 24;
        float availH = view.Y - 2 * 70 - 2 * 34 - 200;   // below the action buttons and the players heading
        int n = s.Players.Count(p => !p.Left) + (s.Players.Any(p => p.Left) ? s.Players.Count(p => p.Left) : 0);
        int rowsFit2 = Math.Max(1, (int)(availH / 64));
        int cols = avail >= 1650 || (n + 1) / 2 > rowsFit2 ? 3 : 2;
        bool compact = cols == 3 && avail < 1650;
        int chipFont = compact ? 22 : 26;
        var grid = new GridContainer { Columns = cols };
        grid.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        grid.AddThemeConstantOverride("h_separation", compact ? 14 : 22);
        grid.AddThemeConstantOverride("v_separation", compact ? 6 : 10);
        var slots = Players.Slots(s);
        foreach (var p in s.Players.OrderBy(p => p.Left).ThenBy(p => p.JoinSeq))
        {
            int id = p.Id;
            string name = p.Name;
            var row = Kit.H(8);
            row.Expand();
            var chip = Widgets.PlayerChip(p, slots.GetValueOrDefault(p.Id), chipFont, true, 0, stretch: true);
            chip.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(chip);
            if (!p.Left && !p.Connected && !p.IsBot) row.AddChild(new Bubble("wifiOff", Pal.Tangerine, 40));
            if (p.IsBot && !p.Left)
            {
                var skill = new CandyButton(BotUi.SkillName(p.BotSkill ?? s.Settings.BotSkill), p.BotSkillOverride is null ? Candy.Neutral : Candy.Gold, compact ? 16 : 18, null, () => BotUi.PickSkill(this, id));
                skill.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                skill.TooltipText = T("bots.skillHint");
                row.AddChild(skill);
            }
            if (s.Phase != Phase.Lobby) row.AddChild(Kit.Text(p.Points.ToString(), 28, Pal.InkSoft, true));
            if (!p.Left)
            {
                var kick = new CandyButton("", Candy.Danger, compact ? 18 : 22, "door", () =>
                    Modal.Confirm(this, T("pause.kick"), T("pause.kickConfirm", ("name", name)), T("pause.kick"), async () =>
                    {
                        var r = p.IsBot && s.Phase == Phase.Lobby ? await c2.RemoveBot(id) : await c2.Kick(id);
                        if (!r.Ok) Notify.Show(T(r.Error == "notPaused" ? "menu.kickHint" : "common.failed"), NotifyKind.Warning);
                    }, Candy.Danger, null, "door"));
                kick.SetDisabled(!s.Paused && !(p.IsBot && s.Phase == Phase.Lobby));
                kick.TooltipText = T("pause.kick");
                row.AddChild(kick);
            }
            grid.AddChild(row);
        }
        // kicked players: each can be unblocked (their phone may join again)
        var body = Kit.V(16, grid);
        if (s.Kicked is { Count: > 0 } kicked)
        {
            body.AddChild(Kit.Text(T("menu.kicked", ("n", kicked.Count)), 28, Pal.Ink, true));
            var kgrid = new GridContainer { Columns = cols };
            kgrid.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            kgrid.AddThemeConstantOverride("h_separation", compact ? 14 : 22);
            kgrid.AddThemeConstantOverride("v_separation", compact ? 6 : 10);
            foreach (var k in kicked)
            {
                int kid = k.Id;
                var row = Kit.H(8);
                row.Expand();
                var face = Characters.AvatarPortrait.Create(k.AvatarId, compact ? 36 : 44, false, live: false);
                face.Modulate = new Color(1, 1, 1, 0.6f);
                row.AddChild(face);
                var name = Kit.Clip(k.Name.Length > 0 ? k.Name : "?", chipFont, Pal.InkSoft);
                name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                name.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                row.AddChild(name);
                var unblock = new CandyButton(T("menu.unblock"), Candy.Confirm, compact ? 18 : 20, "check", async () =>
                {
                    var r = await c2.Unkick(kid);
                    if (!r.Ok) Notify.Show(T("common.failed"), NotifyKind.Warning);
                });
                unblock.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                row.AddChild(unblock);
                kgrid.AddChild(row);
            }
            body.AddChild(kgrid);
        }
        v.AddChild(Kit.Scroll(body));
    }

    // ================================================================ saves

    private async System.Threading.Tasks.Task LoadSaves()
    {
        var r = await Client.ListSaves();
        if (!IsInstanceValid(this)) return;
        _saves = r.As<List<SaveSummary>>() ?? new();
        if (_tab == Tab.Saves) BuildSaves();
    }

    private void BuildSaves()
    {
        string typed = _saveName?.Text ?? "";
        foreach (var c in _content.GetChildren()) { _content.RemoveChild(c); c.QueueFree(); }
        var v = Kit.V(16);
        _content.AddChild(v);
        _saveName = new LineEdit { PlaceholderText = T("saves.namePlaceholder"), MaxLength = 40, Text = typed }.Expand();
        async void Save()
        {
            string n = string.IsNullOrWhiteSpace(_saveName!.Text) ? DateTime.Now.ToString("yyyy-MM-dd HH.mm") : _saveName.Text.Trim();
            var r = await Client.Save(n);
            Notify.Show(r.Ok ? T("saves.saved", ("name", n)) : T("common.failed"), r.Ok ? NotifyKind.Success : NotifyKind.Error);
            if (r.Ok && IsInstanceValid(_saveName)) _saveName.Text = "";
            await LoadSaves();
        }
        _saveName.TextSubmitted += _ => Save();
        v.AddChild(Kit.H(14, new Icon("save", 44, Pal.InkSoft), _saveName, new CandyButton(T("saves.save"), Candy.Confirm, 30, "save", Save)));
        v.AddChild(Kit.Text(T("saves.autosaveNote"), 24, Pal.InkSoft));
        if (_saves is null) { v.AddChild(Kit.Text("…", 40, Pal.InkSoft)); return; }
        if (_saves.Count == 0) { v.AddChild(Empty("save", T("saves.none"))); return; }
        var list = Kit.V(10);
        foreach (var sv in _saves.OrderByDescending(x => x.SavedAt))
        {
            string n = sv.Name;
            var card = new PanelBox().Fill(Pal.Snow, Pal.Cream).Radius(20).Border(4).Ring(0).Shadow(5, 4, 0.2f);
            card.SetPad(18, 8, 14, 10);
            string info = $"{sv.SavedAt.LocalDateTime:yyyy-MM-dd HH:mm} · {T("phase." + ScreenKeys.ForPhase(sv.Phase))} · " +
                          $"{T("hud.round", ("n", sv.Round), ("total", sv.Rounds))} · {T("common.players", ("n", sv.Players))}";
            card.AddChild(Kit.H(14, new Bubble("save", Pal.Ice, 52),
                Kit.V(-4, Kit.Clip(n, 32, Pal.Ink, true), Kit.Clip(info, 24, Pal.InkSoft)).Expand(),
                new CandyButton(T("saves.load"), Candy.Primary, 26, "play", () =>
                    Modal.Confirm(this, T("saves.load"), T("saves.loadConfirm", ("name", n)), T("saves.load"), async () =>
                    {
                        var r = await Client.Load(n);
                        if (r.Ok) ScreenRouter.Instance.SetHostMenu(false); else Notify.Show(T("common.failed"), NotifyKind.Error);
                    })),
                new CandyButton("", Candy.Neutral, 26, "trash", () =>
                    Modal.Confirm(this, T("saves.delete"), T("saves.deleteConfirm", ("name", n)), T("saves.delete"), async () =>
                    {
                        await Client.DeleteSave(n);
                        await LoadSaves();
                    }, Candy.Danger, null, "trash"))));
            list.AddChild(card);
        }
        v.AddChild(Kit.Scroll(Kit.Margin(list, 6, 6, 16, 12)));
    }

    private static Control Empty(string icon, string text)
    {
        var v = Kit.V(10, new Icon(icon, 110, new Color(Pal.InkSoft, 0.4f)), Kit.Text(text, 32, Pal.InkSoft, true, 0, null, HorizontalAlignment.Center));
        v.Alignment = BoxContainer.AlignmentMode.Center;
        return v.Expand(true, true);
    }

    // ================================================================ history

    private async System.Threading.Tasks.Task LoadHistory()
    {
        var r = await Client.History();
        if (!IsInstanceValid(this)) return;
        _history = r.As<List<HistorySummary>>() ?? new();
        if (Args.Has("history-open") && _history.Count > 0 && _record is null) // test hook: open the newest record
        {
            var rr = await Client.HistoryGet(_history.OrderByDescending(x => x.FinishedAt).First().GameId);
            if (!IsInstanceValid(this)) return;
            _record = rr.As<HistoryRecord>();
        }
        if (_tab == Tab.History) BuildHistory();
    }

    private void BuildHistory()
    {
        foreach (var c in _content.GetChildren()) { _content.RemoveChild(c); c.QueueFree(); }
        var v = Kit.V(14);
        _content.AddChild(v);
        if (_record is { } h) { BuildRecord(v, h); return; }
        if (_history is null) { v.AddChild(Kit.Text("…", 40, Pal.InkSoft)); return; }
        if (_history.Count == 0) { v.AddChild(Empty("history", T("history.none"))); return; }
        var list = Kit.V(10);
        foreach (var e in _history.OrderByDescending(x => x.FinishedAt))
        {
            string id = e.GameId;
            var card = new PanelBox().Fill(Pal.Snow, Pal.Cream).Radius(20).Border(4).Ring(0).Shadow(5, 4, 0.2f);
            card.SetPad(18, 8, 14, 10);
            card.AddChild(Kit.H(14, new Bubble("crown", Pal.Gold, 56),
                Kit.V(-4, Kit.Clip(e.Winner ?? "—", 32, Pal.Ink, true),
                    Kit.Clip($"{e.FinishedAt.LocalDateTime:yyyy-MM-dd HH:mm} · {T("common.players", ("n", e.Players))} · {T("common.rounds", ("n", e.Rounds))}", 24, Pal.InkSoft)).Expand(),
                new CandyButton(T("history.open"), Candy.Primary, 26, "eye", async () =>
                {
                    var r = await Client.HistoryGet(id);
                    if (!IsInstanceValid(this)) return;
                    _record = r.As<HistoryRecord>();
                    if (_record is null) Notify.Show(T("common.failed"), NotifyKind.Error); else BuildHistory();
                })));
            list.AddChild(card);
        }
        v.AddChild(Kit.Scroll(Kit.Margin(list, 6, 6, 16, 12)));
    }

    private void BuildRecord(VBoxContainer v, HistoryRecord h0)
    {
        var h = DevNames.Apply(h0);
        var back = new CandyButton(T("common.back"), Candy.Neutral, 26, "back", () => { _record = null; BuildHistory(); }) { ClickSfx = "ui_back" };
        v.AddChild(Kit.H(16, back, Kit.Text($"{h.FinishedAt.LocalDateTime:yyyy-MM-dd HH:mm}", 32, Pal.Ink, true),
            Kit.Text(h.EndedByTimeLimit ? T("history.timeLimit") : "", 26, Pal.Tangerine.Darker(0.2f), true), Kit.Spacer(0, 0, true)));
        var body = Kit.V(12);
        // header row with the minigame badge of every round
        int rounds = h.Rounds.Count;
        var header = Kit.H(6, Kit.Spacer(430, 0));
        foreach (var r in h.Rounds.OrderBy(r => r.Index)) header.AddChild(Kit.Center(Widgets.Badge(r.MinigameId, 46)).Min(58, 50));
        header.AddChild(Kit.Text(T("history.total"), 24, Pal.InkSoft, true, 0, null, HorizontalAlignment.Right).Min(90, 0));
        body.AddChild(header);
        int slot = 0;
        var slotOf = h.Ranking.OrderBy(p => p.JoinedAt).ToDictionary(p => p.Id, _ => slot++);
        // that game's own tags (the live game's PlayerTags belong to other players)
        var tagOf = MapTags.ForSeats(h.Ranking.Select(p => (slotOf[p.Id], p.Name)));
        foreach (var p in h.Ranking.OrderBy(p => p.Rank))
        {
            var row = Kit.H(6);
            row.AddChild(Kit.Center(Widgets.PlaceBadge(p.Rank, 46)).Min(56, 0));
            var pv = new PlayerView(p.Id, p.Name, p.AvatarId, p.Points, p.Rank, true, false, p.Left, false, false, p.IsBot, false, p.Kicked, false,
                p.SquaredPoints, 0, slotOf[p.Id], p.RoundPoints, "", false);
            var chip = Widgets.PlayerChip(pv, slotOf[p.Id], 26, true, 220, tag: tagOf.GetValueOrDefault(slotOf[p.Id]));
            row.AddChild(Kit.H(0, chip, Kit.Spacer(0, 0, true)).Min(368, 0));
            for (int i = 0; i < rounds; i++)
            {
                int? pts = i < p.RoundPoints.Length ? p.RoundPoints[i] : null;
                row.AddChild(Kit.Text(pts?.ToString() ?? "·", 26, pts is null ? new Color(Pal.InkSoft, 0.5f) : Pal.Ink, false, 0, null, HorizontalAlignment.Center).Min(58, 0));
            }
            row.AddChild(Kit.Text(p.Points.ToString(), 32, Pal.Red, true, 0, null, HorizontalAlignment.Right).Min(90, 0));
            body.AddChild(row);
        }
        if (h.Gifts.Count > 0)
        {
            body.AddChild(Kit.Spacer(0, 6));
            body.AddChild(Kit.Text(T("history.gifts"), 32, Pal.Ink, true));
            var flow = new HFlowContainer();
            flow.AddThemeConstantOverride("h_separation", 16);
            flow.AddThemeConstantOverride("v_separation", 16);
            foreach (var g in h.Gifts.OrderBy(g => g.Number))
            {
                var owner = h.Ranking.FirstOrDefault(p => p.Id == g.FinalOwnerId);
                var frame = new GiftFrame { CustomMinimumSize = new Vector2(230, 250), SizeFlagsVertical = SizeFlags.ShrinkBegin };
                // the variant the record names (&crop=1|0): the photo URL alone serves the game in progress's choice
                bool cropped = _cropLocal.TryGetValue(g.GiftId, out bool local) ? local : g.Cropped;
                frame.Loader = (id, full) => GiftCrop.HistoryPhoto(id, full, cropped);
                frame.SetGift(g.PhotoId, cropped ? 1 : 0, g.Number, owner?.Name ?? "—", owner is null ? null : Kit.Portrait(owner.AvatarId),
                    owner is null ? -1 : slotOf.GetValueOrDefault(owner.Id), g.StealCount, false);
                frame.Cropped = cropped;
                frame.Bonus = g.Bonus;
                if (!GiftCrop.Available(g)) { flow.AddChild(frame); continue; }
                // auto-crop switch under the photo (PLAN §5 Auto-crop): show the original or use the crop again
                string giftId = g.GiftId;
                bool use = !cropped;
                var sw = new CandyButton(GiftCrop.ButtonText(cropped), Candy.Neutral, 20, "crop", async () =>
                {
                    var r = await GiftCrop.Set(giftId, use);
                    Log.Info("crop", $"history: giftCrop {giftId} use={use}: {(r.Ok ? "ok" : r.Error)}");
                    if (!r.Ok) { AudioService.Sfx("ui_error"); Notify.Show(T("common.failed"), NotifyKind.Warning); return; }
                    _cropLocal[giftId] = use; // shown at once in the chosen variant, also if the record is not rewritten yet

                    Notify.Show(T(use ? "crop.nowCropped" : "crop.nowOriginal", ("n", g.Number)), NotifyKind.Info);
                    var rr = await Client.HistoryGet(h.GameId);
                    if (!IsInstanceValid(this)) return;
                    if (rr.As<HistoryRecord>() is { } fresh) _record = fresh;
                    BuildHistory();
                });
                flow.AddChild(Kit.V(6, frame, sw));
            }
            body.AddChild(flow);
        }
        v.AddChild(Kit.Scroll(Kit.Margin(body, 6, 6, 18, 12), true));
    }
}
