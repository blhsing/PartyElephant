using System;
using System.Linq;
using System.Text.Json;
using Godot;
using PartyElephant.Core;
using PartyElephant.Core.Contracts;
using PartyElephant.Game.Ui;

namespace PartyElephant.Game.Screens;

/// <summary>
/// Title / attract + lobby: logo and mascot, how to join (hotspot name, password, room code, address as large text),
/// the roster of up to 36 players, the chosen game set-up and the Start button.
/// </summary>
[Screen(ScreenKeys.Lobby)]
public partial class LobbyScreen : PeScreen
{
    public const string Address = "test-officialwebsite.azurewebsites.net/PartyElephant";

    private Backdrop _bg = null!;
    private TextureRect _logo = null!;
    private PanelBox _join = null!, _rosterPanel = null!;
    private Label _joinTitle = null!, _rosterTitle = null!, _wifiCap = null!, _passCap = null!, _codeCap = null!, _wifi = null!, _pass = null!, _code = null!,
        _addrCap = null!, _addr = null!, _netText = null!, _emptyText = null!, _hint = null!, _setupText = null!, _demoHint = null!;
    private PanelBox _netChip = null!;
    private Icon _netIcon = null!;
    private RosterGrid _grid = null!;
    private Control _empty = null!;
    private TextureRect _mascot = null!;
    private CandyButton _start = null!, _settings = null!, _network = null!, _menu = null!;
    private HBoxContainer _devRow = null!, _setup = null!;
    private Label _botLabel = null!;
    private CandyButton _botMinus = null!, _botPlus = null!;
    private string _setupSig = "";
    private double _t, _fpsAt = 4;

    public override void OnEnter(SessionView? session)
    {
        _bg = new Backdrop();
        _bg.Drift!.Props = [("tree", 0.035f, 250), ("gift_green", 0.105f, 120), ("snowman", 0.965f, 210), ("gift_red", 0.90f, 130), ("gift_gold", 0.855f, 96)];
        AddChild(_bg);

        // ---------------- left column: logo + how to join
        _logo = new TextureRect
        {
            Texture = Kit.Logo, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _logo.Anchor(0, 0, 0, 0, 60, 90, 630, 300);
        AddChild(_logo);

        _join = PanelBox.Cream(Pattern.Dots);
        _join.SetPad(26, 44, 26, 18);
        _join.Anchor(0, 0, 0, 1, 44, 330, 650, -150);
        _joinTitle = _join.Title("", Pal.Red, 34, 36);
        _join.Corner("candy_cane", 1, 130, new Vector2(-18, 30), 24);
        AddChild(_join);
        var jv = Kit.V(8);
        _join.AddChild(jv);
        (PanelBox t, Label cap, Label code) Ticket(string icon, int size)
        {
            var t = Widgets.Ticket("", "", size, Pal.Ink, icon);
            var code = t.FindChild("Code", true, false) as Label ?? new Label();
            var cap = (Label)((HBoxContainer)code.GetParent().GetChild(0)).GetChild(1);
            t.Expand(true, true);
            return (t, cap, code);
        }
        var (t1, c1, v1) = Ticket("wifi", 54);
        var (t2, c2, v2) = Ticket("lock", 66);
        var (t3, c3, v3) = Ticket("star", 84);
        (_wifiCap, _wifi, _passCap, _pass, _codeCap, _code) = (c1, v1, c2, v2, c3, v3);
        _code.AddThemeColorOverride("font_color", Pal.Red);
        jv.AddChild(t1);
        jv.AddChild(t2);
        _addrCap = Kit.Wrap("", 26, Pal.InkSoft, true, HorizontalAlignment.Center);
        _addr = Kit.Text(Address.Replace("/", "\n/"), 27, Pal.DeepIce, true, 0, null, HorizontalAlignment.Center);
        _addr.AddThemeConstantOverride("line_spacing", -6);
        jv.AddChild(Kit.V(-4, _addrCap, _addr));
        jv.AddChild(t3);

        // ---------------- right: roster
        _rosterPanel = PanelBox.Night();
        _rosterPanel.SetPad(26, 40, 26, 22);
        _rosterPanel.Anchor(0, 0, 1, 1, 694, 128, -44, -150);
        _rosterTitle = _rosterPanel.Title("", Pal.Pine, 34, 40);
        _rosterPanel.Corner("holly", 1, 130, new Vector2(-26, 22), 18);
        _rosterPanel.Corner("bell", 2, 110, new Vector2(10, -16), -14);
        AddChild(_rosterPanel);
        var holder = new Control { MouseFilter = MouseFilterEnum.Ignore };
        _rosterPanel.AddChild(holder);
        _grid = new RosterGrid { MaxCardWidth = 250, LiveAvatars = !Args.Has("still-avatars") }.Anchor(0, 0, 1, 1, 0, 0, 0, -58);
        _grid.CardClicked += id => BotUi.PickSkill(this, id);
        holder.AddChild(_grid);
        _empty = new Control { MouseFilter = MouseFilterEnum.Ignore }.Full();
        holder.AddChild(_empty);
        _mascot = new TextureRect
        {
            Texture = Kit.Mascot, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _mascot.Anchor(0.5f, 0.37f, 0.5f, 0.37f, -190, -190, 190, 190);
        _empty.AddChild(_mascot);
        _emptyText = Kit.Text("", 44, Pal.Snow, true, 10, Pal.Ink, HorizontalAlignment.Center);
        _emptyText.Anchor(0, 0.37f, 1, 0.37f, 0, 200, 0, 270);
        _empty.AddChild(_emptyText);
        _hint = Kit.Text("", 30, new Color(1, 1, 1, 0.8f), false, 0, null, HorizontalAlignment.Center);
        _hint.Anchor(0, 0.37f, 1, 0.37f, 0, 272, 0, 320);
        _empty.AddChild(_hint);
        // no phones yet: the Start button turns into "Start demo"; say so under the mascot
        var demoChip = new PanelBox().Fill(Pal.Grape.Lighter(0.12f), Pal.Grape).Radius(28).Border(4).Ring(2, new Color(1, 1, 1, 0.4f)).Shadow(8, 5, 0.35f)
            .Pat(Pattern.Stripes, new Color(1, 1, 1, 0.1f), 28);
        demoChip.SetPad(16, 4, 24, 6);
        _demoHint = Kit.Text("", 28, Pal.Snow, true, 6);
        demoChip.AddChild(Kit.H(10, new Icon("bot", 34, Pal.Gold), _demoHint));
        var demoRow = Kit.Center(demoChip);
        demoRow.Anchor(0, 0.37f, 1, 0.37f, 0, 334, 0, 396);
        _empty.AddChild(demoRow);

        // internet status chip on the roster panel's top edge
        _netChip = PanelBox.Chip(Pal.Pine, 20, 4);
        _netChip.SetPad(14, 4, 20, 6);
        _netIcon = new Icon("wifi", 32, Pal.Snow);
        _netText = Kit.Text("", 26, Pal.Snow, true, 6);
        _netChip.AddChild(Kit.H(8, _netIcon, _netText));
        _netChip.Anchor(1, 0, 1, 0, -560, 98, -176, 146);
        _netChip.GrowHorizontal = GrowDirection.Begin;
        AddChild(_netChip);

        // ---------------- bottom bar
        var bar = Kit.H(18);
        bar.Anchor(0, 1, 1, 1, 44, -128, -44, -30);
        AddChild(bar);
        _settings = new CandyButton("", Candy.Neutral, 32, "gear", () => HostMenuScreen.Open(HostMenuScreen.Tab.Settings));
        _network = new CandyButton("", Candy.Neutral, 32, "wifi", () => HostMenuScreen.Open(HostMenuScreen.Tab.Network));
        _menu = new CandyButton("", Candy.Neutral, 32, "history", () => HostMenuScreen.Open(HostMenuScreen.Tab.Game));
        foreach (var b in new[] { _settings, _network, _menu }) { b.SizeFlagsVertical = SizeFlags.ShrinkCenter; bar.AddChild(b); }
        // bots: total number of players (bots fill the places humans don't take), PLAN §3 "Bots"
        _devRow = Kit.H(8);
        _botLabel = Kit.Text("", 24, Pal.Snow, true, 6);
        var botChip = new PanelBox().Fill(new Color(Pal.Midnight, 0.9f)).Radius(20).Border(4).Ring(0).Shadow(6, 4, 0.3f);
        botChip.SetPad(10, 2, 16, 4);
        botChip.AddChild(Kit.H(6, new Icon("bot", 28, Pal.Gold), _botLabel));
        botChip.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _botMinus = new CandyButton("", Candy.Ghost, 20, "minus", () => StepBots(-1));
        _botPlus = new CandyButton("", Candy.Ghost, 20, "plus", () => StepBots(1));
        _devRow.AddChild(_botMinus);
        _devRow.AddChild(botChip);
        _devRow.AddChild(_botPlus);
        _devRow.Alignment = BoxContainer.AlignmentMode.End;
        _devRow.Anchor(0, 1, 1, 1, 0, -50, 0, 0); // bottom right inside the roster panel
        holder.AddChild(_devRow);
        // set-up summary (rounds, minigames, white elephant)
        var summary = new PanelBox().Fill(new Color(Pal.Midnight, 0.86f)).Radius(26).Border(4).Ring(0).Shadow(8, 5, 0.3f);
        summary.SetPad(20, 6, 20, 8);
        summary.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _setup = Kit.H(12);
        summary.AddChild(_setup);
        bar.AddChild(Kit.Spacer(0, 0, true));
        bar.AddChild(summary);
        _start = new CandyButton("", Candy.Primary, 44, "play", () => _ = StartGame());
        _start.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        bar.AddChild(_start);

        Client.NetChanged += OnNet;
        Relabel();
        UpdateNet();
        AudioService.Music("title");
        _start.Ready += () => _start.GrabFocus();
    }

    public override void OnExit() => Client.NetChanged -= OnNet;
    private void OnNet(JsonElement status, string? problem) => UpdateNet();
    public override void OnLanguageChanged() { Relabel(); _setupSig = ""; if (Session is { } s) OnSession(s); UpdateNet(); }

    private void Relabel()
    {
        _joinTitle.Text = T("lobby.join.title");
        _wifiCap.Text = T("lobby.join.wifi");
        _passCap.Text = T("lobby.join.password");
        _codeCap.Text = T("lobby.join.roomCode");
        _addrCap.Text = T("lobby.join.address");
        _emptyText.Text = T("lobby.waiting");
        _hint.Text = T("lobby.waitingHint");
        _demoHint.Text = T("lobby.demoHint");
        _botMinus.TooltipText = _botPlus.TooltipText = T("bots.totalHint");

        _settings.Text = T("menu.settings");
        _network.Text = T("menu.network");
        _menu.Text = T("menu.title");
    }

    /// <summary>Changes the total number of players (humans + bots). Below the humans already here (or 1) it turns off.</summary>
    private void StepBots(int d)
    {
        var s = Session;
        if (s is null) return;
        int humans = s.Players.Count(p => !p.IsBot && !p.Left);
        Client.ChangeSettings(x =>
        {
            int? cur = x.TotalPlayers;
            int? next = cur is null ? (d > 0 ? Math.Clamp(Math.Max(humans + 1, 4), 1, 36) : null)
                : cur + d <= Math.Max(humans, 0) || cur + d < 1 ? null : Math.Min(36, cur.Value + d);
            return x with { TotalPlayers = next };
        });
    }

    private System.Threading.Tasks.Task StartGame() => StartOrDemo();

    /// <summary>
    /// Start (also from the host menu). With no phones at all the game becomes a demo (every player a bot, PROTOCOL §3):
    /// when bots are off, a table of eight is set first.
    /// </summary>
    public static async System.Threading.Tasks.Task StartOrDemo()
    {
        var c = GameClient.Instance;
        var s = c.Session;
        if (s is not null && !s.Players.Any(p => !p.Left && !p.Hidden && !p.Kicked))
        {
            await c.ChangeSettings(x => x with { TotalPlayers = x.TotalPlayers ?? 8 });
            for (int i = 0; i < 20 && c.Session?.Players.Any(p => !p.Left && p.IsBot) != true; i++) await System.Threading.Tasks.Task.Delay(100);
        }
        var r = await c.StartGame();
        if (!r.Ok) { AudioService.Sfx("ui_error"); Notify.Show(I18n.T("lobby.cannotStart"), NotifyKind.Warning); }
    }

    private static void FitCode(Label l, string text, int max, float width)
    {
        l.Text = text;
        int fs = max;
        var font = l.GetThemeFont("font");
        while (fs > 34 && font.GetStringSize(text, HorizontalAlignment.Left, -1, fs).X > width) fs -= 2;
        l.AddThemeFontSizeOverride("font_size", fs);
    }

    public override void OnSession(SessionView s)
    {
        var st = s.Settings;
        if (_wifi.Text != st.HotspotName) FitCode(_wifi, st.HotspotName, 54, 500);
        if (_pass.Text != st.HotspotPassword) FitCode(_pass, st.HotspotPassword, 66, 500);
        if (_code.Text != st.RoomCode) FitCode(_code, st.RoomCode, 84, 500);

        // human players first, then the bots (each in join order)
        var players = Active(s).OrderBy(p => p.IsBot).ToList();
        _grid.Gap = players.Count > 24 ? 12 : players.Count > 12 ? 16 : 24;
        _grid.Sync(s, players);
        _empty.Visible = players.Count == 0;
        _rosterTitle.Text = T("lobby.players", ("n", players.Count), ("max", 36));
        int humans = players.Count(p => !p.IsBot);
        bool demo = humans == 0;
        _start.Text = T(demo ? "lobby.startDemo" : "lobby.start");
        _start.Kind = demo ? Candy.Steal : Candy.Primary;
        _start.SetDisabled(false);
        _start.TooltipText = demo ? T("lobby.demoHint") : "";
        _botLabel.Text = st.TotalPlayers is { } total ? T("bots.total", ("n", total), ("bots", players.Count - humans)) : T("bots.off");
        _botMinus.SetDisabled(st.TotalPlayers is null);
        _botPlus.SetDisabled(st.TotalPlayers is >= 36);


        string sig = $"{st.Rounds}|{string.Join(',', st.Minigames)}|{st.WhiteElephant}|{st.TimeLimitMinutes}|{I18n.Language}";
        if (sig != _setupSig)
        {
            _setupSig = sig;
            Kit.Clear(_setup);
            _setup.AddChild(Kit.Text(T("lobby.rounds", ("n", st.Rounds)), 30, Pal.Snow, true));
            foreach (var id in MinigameRegistry.Menu(true))
                if (st.Minigames.Contains(id)) _setup.AddChild(Widgets.Badge(id, 64));
            if (st.TimeLimitMinutes is { } m)
            {
                _setup.AddChild(new Icon("clock", 34, Pal.Gold));
                _setup.AddChild(Kit.Text(T("common.minutes", ("n", m)), 28, Pal.Gold, true));
            }
            if (st.WhiteElephant)
            {
                var gift = new TextureRect
                {
                    Texture = Kit.Prop("gift_red"), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    CustomMinimumSize = new Vector2(64, 64), MouseFilter = MouseFilterEnum.Ignore,
                };
                _setup.AddChild(gift);
                _setup.AddChild(Kit.Text(T("lobby.whiteElephant"), 28, Pal.Snow, true));
            }
        }
    }

    private void UpdateNet()
    {
        var st = Client.NetStatus;
        bool known = st.ValueKind == JsonValueKind.Object;
        bool online = known && st.TryGetProperty("internetOk", out var ok) && ok.ValueKind == JsonValueKind.True;
        bool dev = Client.Hello?.Dev == true && !known;
        string? problem = known && st.TryGetProperty("problem", out var pr) && pr.ValueKind == JsonValueKind.String ? pr.GetString() : Client.PortalProblem;
        Color c = online ? Pal.Pine : dev ? Pal.Ice : Pal.Tangerine;
        _netChip.Fill(c.Lighter(0.12f), c);
        _netIcon.Glyph = online || dev ? "wifi" : "wifiOff";
        _netText.Text = online ? (problem is null ? T("net.online") : T(problem)) : dev ? T("net.devMode") : T("net.offlineWarning");
    }

    public override void _Process(double delta)
    {
        _t += delta;
        if (Args.Has("fps-log") && _t > _fpsAt) { _fpsAt = _t + 2; Log.Info("test", $"lobby fps={Engine.GetFramesPerSecond():0} players={_grid.Count}"); }
        if (_empty.Visible)
        {
            _mascot.PivotOffset = _mascot.Size / 2;
            _mascot.Rotation = Mathf.Sin((float)_t * 1.6f) * 0.06f;
            _mascot.Scale = Vector2.One * (1 + Mathf.Sin((float)_t * 3.2f) * 0.025f);
        }
        _logo.PivotOffset = _logo.Size / 2;
        _logo.Rotation = Mathf.Sin((float)_t * 0.9f) * 0.012f;
        _logo.Scale = Vector2.One * (1 + Mathf.Sin((float)_t * 1.8f) * 0.012f);
    }
}
