using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using PartyElephant.Core;
using PartyElephant.Game.Ui;

namespace PartyElephant.Game.Screens;

/// <summary>
/// Always-on toasts (top right): <see cref="Notify"/> messages, players joining / leaving, settings changes
/// (PLAN §3: "briefly announced on the TV"), time-up and network errors. Also plays a ribbon flourish across the
/// screen when the phase changes.
/// </summary>
[Screen(ScreenKeys.Announcer)]
public partial class AnnouncerScreen : PeScreen
{
    private VBoxContainer _list = null!;
    private string _lastPhase = "";
    private readonly List<string> _pendingKeys = new();

    private void OnHostMenu(bool open)
    {
        if (_demo is not null) _demo.Visible = !open; // the demo ribbon and hint step aside for the host menu
        if (open || _pendingKeys.Count == 0) return;
        Show(T("toast.settingsChanged", ("list", string.Join(I18n.IsZh ? "、" : ", ", _pendingKeys.Select(k => I18n.T("toast.setting." + k, k))))), NotifyKind.Info);
        _pendingKeys.Clear();
    }

    public override void OnEnter(SessionView? session)
    {
        _list = Kit.V(10);
        _list.Anchor(1, 0, 1, 0, -700, 150, -24, 150);
        _list.GrowHorizontal = GrowDirection.Begin;
        AddChild(_list);
        Notify.Posted += Show;
        ScreenRouter.Instance.PhaseScreenChanged += OnPhase;
        ScreenRouter.Instance.HostMenuChanged += OnHostMenu;
    }

    public override void OnExit()
    {
        Notify.Posted -= Show;
        if (ScreenRouter.Instance is { } r) { r.PhaseScreenChanged -= OnPhase; r.HostMenuChanged -= OnHostMenu; }
    }

    private readonly HashSet<string> _photoProblems = new();
    /// <summary>TMC sign-in problem kind → when the host last answered the "turn it off?" question (asked again after 10 minutes).</summary>
    private readonly Dictionary<string, double> _tmcAsked = new();
    private Modal? _tmcModal;

    // the "copied" toast comes from Screenshot once the picture is on the clipboard (one toast, after the capture)

    public override void OnGameEvent(string name, JsonElement data)
    {
        var s = Session;
        if (s is null) return;
        int? Id(string prop) => data.ValueKind == JsonValueKind.Object && data.TryGetProperty(prop, out var v) && v.TryGetInt32(out int i) ? i : null;
        bool Flag(string prop) => data.ValueKind == JsonValueKind.Object && data.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.True;
        PlayerView? P() => Players.Find(s, Id("playerId"));
        switch (name)
        {
            case "playerJoined":
                // bots coming and going in the lobby only make room for phones (or follow the total): the roster shows it
                if (P() is { } j && !(j.IsBot && s.Phase == Phase.Lobby)) Show(T(Flag("late") ? "toast.joinedLate" : "toast.joined", ("name", j.Name)), NotifyKind.Success, j);
                break;
            case "playerLeft": if (P() is { } l && !(l.IsBot && s.Phase == Phase.Lobby)) Show(T("toast.left", ("name", l.Name)), NotifyKind.Warning, l); break;
            case "playerKicked": if (P() is { } k) Show(T("toast.kicked", ("name", k.Name)), NotifyKind.Warning, k); break;
            case "playerReturned": if (P() is { } r) Show(T("toast.returned", ("name", r.Name)), NotifyKind.Success, r); break;
            case "timeLimitAbort": Show(T("toast.timeUp"), NotifyKind.Warning); AudioService.Sfx("vo_time_over"); break;
            case "restored": Show(T("toast.restored"), NotifyKind.Success); break;
            case "photoProblem":
            {
                // auto-crop could not run (no model / failed): photos stay uncropped; say it once per problem
                string pk = data.ValueKind == JsonValueKind.Object && data.TryGetProperty("problem", out var pv) && pv.ValueKind == JsonValueKind.String ? pv.GetString() ?? "" : "";
                if (pk.Length > 0 && _photoProblems.Add(pk)) Show(I18n.Has(pk) ? T(pk) : T("photo.crop.failed"), NotifyKind.Warning);
                break;
            }
            case "tmcProblem":
            {
                // TMC mode: phones cannot sign in (service down, host key refused or missing). Say so, and offer the host the switch back to
                // typed names right here (the same setting as Settings, Display & sound).
                string kind = data.ValueKind == JsonValueKind.Object && data.TryGetProperty("kind", out var kv) && kv.ValueKind == JsonValueKind.String ? kv.GetString() ?? "" : "";
                string key = "tmc." + (kind is "hostKey" or "notConfigured" ? kind : "unreachable");
                Show(T(key), NotifyKind.Error);
                double now = Time.GetTicksMsec() / 1000.0;
                if (!s.Settings.RequireTmcAuth || (_tmcModal is not null && IsInstanceValid(_tmcModal))) break;
                if (_tmcAsked.TryGetValue(kind, out var at) && now - at < 600) break;
                _tmcAsked[kind] = now;
                _tmcModal = Modal.Confirm(this, T("tmc.problemTitle"), T(key) + "\n\n" + T("tmc.offHint"), T("tmc.turnOff"), async () =>
                {
                    var r = await GameClient.Instance.ChangeSettings(x => x with { RequireTmcAuth = false });
                    Show(r.Ok ? T("tmc.turnedOff") : T("common.failed"), r.Ok ? NotifyKind.Success : NotifyKind.Error);
                }, Candy.Danger, T("tmc.keepOn"), "lock");
                break;
            }
            case "networkError":
            {
                string err = data.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() ?? "" : "";
                Show(T("toast.networkError", ("error", I18n.Has(err) ? T(err) : err)), NotifyKind.Error);
                break;
            }
            case "settingsChanged":
            {
                var keys = new List<string>();
                if (data.TryGetProperty("changes", out var ch) && ch.ValueKind == JsonValueKind.Array)
                    foreach (var c in ch.EnumerateArray())
                        if (c.TryGetProperty("key", out var kv) && kv.GetString() is { } key && !keys.Contains(key)) keys.Add(key);
                keys.RemoveAll(k => k is "display" or "musicVolume" or "sfxVolume" or "commentaryVolume" or "crowdVolume" or "language");
                if (keys.Count > 0 && ScreenRouter.Instance.HostMenuOpen)
                {
                    // the host is still editing: announce everything once when the menu closes
                    foreach (var pk in keys) if (!_pendingKeys.Contains(pk)) _pendingKeys.Add(pk);
                }
                else if (keys.Count > 0)
                    Show(T("toast.settingsChanged", ("list", string.Join(I18n.IsZh ? "、" : ", ", keys.Select(k => I18n.T("toast.setting." + k, k))))), NotifyKind.Info);
                if (data.TryGetProperty("adjusted", out var adj) && adj.ValueKind == JsonValueKind.Array && adj.GetArrayLength() > 0)
                    Show(T("toast.adjusted"), NotifyKind.Warning);
                break;
            }
        }
    }

    private void Show(string text, NotifyKind kind) => Show(text, kind, null);

    private void Show(string text, NotifyKind kind, PlayerView? player)
    {
        if (!IsInstanceValid(_list)) return;
        var (color, glyph) = kind switch
        {
            NotifyKind.Success => (Pal.Pine, "check"),
            NotifyKind.Warning => (Pal.Tangerine, "warn"),
            NotifyKind.Error => (Pal.Red, "cross"),
            _ => (Pal.Ice, "info"),
        };
        var toast = new PanelBox().Fill(Pal.Snow, Pal.Cream).Radius(26).Border(5, color.Darker(0.3f)).Ring(0).Shadow(12, 7, 0.4f);
        toast.SetPad(10, 8, 24, 10);
        toast.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        var row = Kit.H(12);
        if (player is not null && Session is { } s)
        {
            row.AddChild(new SlotMarker(Players.SlotOf(s, player.Id), 48));
            row.AddChild(Widgets.Picture(Kit.Portrait(player.AvatarId), 52, 0.2f));
        }
        else row.AddChild(new Bubble(glyph, color, 52));
        var label = Kit.Text(text, 30, Pal.Ink, true);
        if (Fonts.Bold.GetStringSize(text, HorizontalAlignment.Left, -1, 30).X > 560)
        {
            label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            label.CustomMinimumSize = new Vector2(560, 0);
        }
        row.AddChild(label);
        toast.AddChild(row);
        _list.AddChild(toast);
        if (kind is NotifyKind.Error) AudioService.Sfx("ui_error"); else AudioService.Sfx("ui_notify", -4);
        while (_list.GetChildCount() > 5) { var first = _list.GetChild(0); _list.RemoveChild(first); first.QueueFree(); }
        Kit.Pop(toast, 0, 0.7f);
        var tw = toast.CreateTween();
        tw.TweenInterval(kind is NotifyKind.Error or NotifyKind.Warning ? 5.5 : 3.6);
        tw.TweenProperty(toast, "modulate:a", 0f, 0.3);
        tw.TweenCallback(Callable.From(toast.QueueFree));
    }

    // ---------------------------------------------------------------- demo mode

    private Control? _demo;
    private Label? _demoHint;
    private string _demoSig = "";

    /// <summary>
    /// Demo mode (every player a bot, the game plays itself): a DEMO ribbon across the top-left corner and a hint
    /// with the Wi-Fi name and password, so guests can jump in.
    /// </summary>
    public override void OnSession(SessionView s)
    {
        if (!s.Demo)
        {
            if (_demo is not null) { _demo.QueueFree(); _demo = null; _demoHint = null; _demoJoin = null; _demoRibbon = null; _demoSig = ""; }
            return;
        }
        string sig = $"{s.Settings.HotspotName}|{s.Settings.HotspotPassword}|{I18n.Language}";
        if (_demo is not null && sig == _demoSig) { ApplyDemoPhase(s); return; }
        _demoSig = sig;
        _demo?.QueueFree();
        _demo = new Control { MouseFilter = MouseFilterEnum.Ignore }.Full();
        AddChild(_demo);
        MoveChild(_demo, 0);
        _demo.Visible = !ScreenRouter.Instance.HostMenuOpen;
        // corner ribbon
        var ribbon = new PanelBox().Fill(Pal.Grape.Lighter(0.15f), Pal.Grape).Radius(6).Border(5).Ring(2, new Color(1, 1, 1, 0.5f)).Shadow(10, 6, 0.4f)
            .Pat(Pattern.Stripes, new Color(1, 1, 1, 0.12f), 30);
        ribbon.SetPad(120, 2, 120, 6);
        ribbon.AddChild(Kit.Text(T("demo.ribbon"), 40, Pal.Snow, true, 10, null, HorizontalAlignment.Center));
        ribbon.Size = new Vector2(620, 70);
        ribbon.PivotOffset = new Vector2(310, 35);
        ribbon.Anchor(1, 0, 1, 0, -470, 96, 150, 166);
        ribbon.RotationDegrees = 38;
        _demo.AddChild(ribbon);
        // join hint, bottom left
        var hint = new PanelBox().Fill(Pal.Snow, Pal.Cream).Radius(26).Border(5).Ring(0).Shadow(12, 7, 0.4f).Sticker(3);
        hint.SetPad(14, 6, 26, 14);
        _demoHint = Kit.Text(T("demo.join", ("ssid", s.Settings.HotspotName), ("password", s.Settings.HotspotPassword)), 30, Pal.Ink, true);
        hint.AddChild(Kit.H(12, new Bubble("phone", Pal.Grape, 52), Kit.V(-6, Kit.Text(T("demo.joinTitle"), 26, Pal.Grape.Darker(0.2f), true), _demoHint,
            Kit.Text(T("demo.joinNote"), 22, Pal.InkSoft, true))));
        hint.Anchor(0, 1, 0, 1, 24, -124, 24, -24);
        hint.GrowVertical = GrowDirection.Begin;
        _demo.AddChild(hint);
        var tw = hint.CreateTween().SetLoops();
        tw.TweenProperty(hint, "modulate:a", 0.82f, 1.2).SetTrans(Tween.TransitionType.Sine);
        tw.TweenProperty(hint, "modulate:a", 1f, 1.2).SetTrans(Tween.TransitionType.Sine);
        _demoJoin = hint;
        _demoRibbon = ribbon;
        ApplyDemoPhase(s);
    }

    private Control? _demoJoin, _demoRibbon;

    /// <summary>
    /// While a minigame is on screen (practice, countdown, playing) the join card would cover players' views, so it
    /// is hidden then, and so is the DEMO ribbon; both return between rounds (results, podium, lobby…).
    /// </summary>
    private void ApplyDemoPhase(SessionView s)
    {
        bool inGame = s.Phase is Phase.Practice or Phase.Countdown or Phase.Playing;
        if (_demoJoin is not null) _demoJoin.Visible = !inGame;
        if (_demoRibbon is not null) _demoRibbon.Visible = !inGame;
    }

    public override void OnLanguageChanged() { _demoSig = ""; if (Session is { } s) OnSession(s); }

    // ---------------------------------------------------------------- test hook: scripted mouse clicks

    private List<(double at, Vector2 pos)>? _clicks;

    /// <summary>
    /// Harness only: <c>--ui-click=T:X:Y;T:X:Y</c> moves the mouse to (X, Y) in 1920×1080 design coordinates at T
    /// seconds and clicks there, so buttons, toggles and menus can be exercised without a person.
    /// </summary>
    public override void _Process(double delta)
    {
        if (_clicks is null)
        {
            _clicks = new();
            foreach (var part in (Args.Value("ui-click") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var f = part.Split(':');
                if (f.Length == 3 && double.TryParse(f[0], System.Globalization.CultureInfo.InvariantCulture, out double t) &&
                    float.TryParse(f[1], System.Globalization.CultureInfo.InvariantCulture, out float x) &&
                    float.TryParse(f[2], System.Globalization.CultureInfo.InvariantCulture, out float y))
                    _clicks.Add((t, new Vector2(x, y)));
            }
        }
        if (_clicks.Count == 0 || Log.Now < _clicks[0].at) return;
        var pos = _clicks[0].pos;
        _clicks.RemoveAt(0);
        Log.Info("test", $"--ui-click at {pos}");
        var vp = GetViewport();
        vp.PushInput(new InputEventMouseMotion { Position = pos, GlobalPosition = pos }, true);
        vp.PushInput(new InputEventMouseButton { Position = pos, GlobalPosition = pos, ButtonIndex = MouseButton.Left, Pressed = true, ButtonMask = MouseButtonMask.Left }, true);
        vp.PushInput(new InputEventMouseButton { Position = pos, GlobalPosition = pos, ButtonIndex = MouseButton.Left, Pressed = false }, true);
    }

    // ---------------------------------------------------------------- phase flourish

    private void OnPhase(string key)
    {
        string prev = _lastPhase;
        _lastPhase = key;
        if (prev.Length == 0 || prev == ScreenKeys.Connecting || key is ScreenKeys.Connecting or ScreenKeys.ServerError or ScreenKeys.Playing or ScreenKeys.Countdown) return;
        Flourish();
    }

    /// <summary>Gift-wrap flourish (DESIGN §8): a ribbon sweeps across the screen with a spinning bow.</summary>
    private void Flourish()
    {
        var band = new Control { MouseFilter = MouseFilterEnum.Ignore }.Full();
        AddChild(band);
        MoveChild(band, 0);
        float k = 0;
        var bow = Kit.Prop("bow_red");
        band.Draw += () =>
        {
            var size = band.Size;
            float e = k < 0.5f ? 2 * k * k : 1 - Mathf.Pow(-2 * k + 2, 2) / 2;
            float x = Mathf.Lerp(-size.X * 0.6f, size.X * 1.6f, e);
            float alpha = Mathf.Clamp(Mathf.Min(k, 1 - k) * 6, 0, 1);
            band.DrawSetTransform(new Vector2(x, size.Y / 2), -0.22f, Vector2.One);
            band.DrawRect(new Rect2(-size.X * 0.6f, -64, size.X * 1.2f, 128), new Color(Pal.Ink, 0.9f * alpha));
            band.DrawRect(new Rect2(-size.X * 0.6f, -56, size.X * 1.2f, 112), new Color(Pal.Red, alpha));
            band.DrawRect(new Rect2(-size.X * 0.6f, -56, size.X * 1.2f, 16), new Color(Pal.Red.Lighter(0.25f), alpha));
            band.DrawRect(new Rect2(-size.X * 0.6f, 38, size.X * 1.2f, 18), new Color(Pal.Berry, alpha));
            for (float sx = -size.X * 0.6f; sx < size.X * 0.6f; sx += 120)
                band.DrawRect(new Rect2(sx, -8, 60, 16), new Color(Pal.Gold, alpha));
            if (bow is not null)
            {
                band.DrawSetTransform(new Vector2(x, size.Y / 2), k * 9f, Vector2.One);
                band.DrawTextureRect(bow, new Rect2(-170, -170, 340, 340), false, new Color(1, 1, 1, alpha));
            }
        };
        var tw = band.CreateTween();
        tw.TweenMethod(Callable.From<float>(v => { k = v; band.QueueRedraw(); }), 0f, 1f, 0.55);
        tw.TweenCallback(Callable.From(band.QueueFree));
    }
}
