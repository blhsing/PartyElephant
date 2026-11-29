using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using PartyElephant.Core;
using PartyElephant.Game.Ui;

namespace PartyElephant.Game.Screens;

/// <summary>
/// Network panel (PLAN §6): internet / hotspot status and problems, hotspot controls, and the internet source with
/// its two alternatives — A "this laptop's connection" (current Wi-Fi or Ethernet with network name, band and
/// warnings, a "Choose Wi-Fi network…" list with signal bars and a password field, other adapters) and B "a
/// player's phone" (pick the provider phone).
/// Server ops used: <c>network{op}</c> = status, startHotspot, stopHotspot, restartHotspot, setup, useAuto, adapters,
/// useAdapter{adapter}, requestUplink{playerId}, useLaptop, wifiScan, wifiJoin{ssid, password?}. JSON is read
/// leniently (several candidate property names), because the network module defines the exact shape.
/// </summary>
public partial class NetworkPanel : HBoxContainer
{
    private readonly Node _modalHost;
    private readonly VBoxContainer _status = Kit.V(10), _phones = Kit.V(8), _laptop = Kit.V(8);
    private PanelBox _cardA = null!, _cardB = null!, _chipA = null!, _chipB = null!;
    private JsonElement _adapters;
    private bool _loading;
    private string _sig = "", _laptopSig = "";

    private static GameClient Client => GameClient.Instance;
    private static string T(string k) => I18n.T(k);
    private static string T(string k, params (string, object?)[] a) => I18n.T(k, a);

    public NetworkPanel(Node modalHost)
    {
        _modalHost = modalHost;
        AddThemeConstantOverride("separation", 30);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ExpandFill;

        var left = Kit.V(12).Expand(true, true, 0.78f);
        left.AddChild(Head(T("net.status"), Pal.Ice, "wifi"));
        left.AddChild(_status);
        left.AddChild(Kit.Spacer(0, 0, true));
        left.AddChild(Head(T("net.hotspot"), Pal.Pine, "phone"));
        var hs = new HFlowContainer();
        hs.AddChild(Btn("net.startHotspot", "play", "startHotspot", Candy.Confirm));
        hs.AddChild(Btn("net.restartHotspot", "refresh", "restartHotspot", Candy.Neutral));
        hs.AddChild(Btn("net.stopHotspot", "pause", "stopHotspot", Candy.Neutral, true));
        hs.AddChild(Btn("net.setup", "gear", "setup", Candy.Neutral));
        left.AddChild(hs);
        AddChild(left);

        var right = Kit.V(12).Expand(true, true, 1.22f);
        right.AddChild(Kit.H(12, Head(T("net.sources"), Pal.Red, "star"), Kit.Spacer(0, 0, true),
            new CandyButton(T("net.auto"), Candy.Neutral, 24, "star", () => Op("useAuto")),
            new CandyButton("", Candy.Neutral, 24, "refresh", LoadAdapters)));

        // ---- A: this laptop's connection
        (_cardA, _chipA) = Card("wifi", Pal.Ice, T("net.laptopTitle"), _laptop);
        right.AddChild(_cardA);

        // ---- B: a player's phone
        var b = Kit.V(6, Kit.Wrap(T("net.providerHint"), 24, Pal.InkSoft), Kit.Scroll(_phones).Min(0, 120));
        (_cardB, _chipB) = Card("phone", Pal.Grape, T("net.phoneTitle"), b);
        _cardB.Expand(true, true);
        right.AddChild(_cardB);
        AddChild(right);

        Client.NetChanged += OnNet;
        TreeExiting += () => Client.NetChanged -= OnNet;
        LoadAdapters();
        RefreshStatus();
        if (Args.Has("net-wifi")) Ready += OpenWifiChooser; // test hook: open the Wi-Fi chooser at once
    }

    public NetworkPanel() : this(null!) { }

    private static (PanelBox card, PanelBox chip) Card(string icon, Color color, string title, Control body)
    {
        var card = new PanelBox().Fill(Pal.Snow, Pal.Cream).Radius(24).Border(5).Ring(0).Shadow(6, 4, 0.22f);
        card.SetPad(18, 12, 18, 14);
        var chip = PanelBox.Chip(Pal.Pine, 14, 3);
        chip.SetPad(12, 0, 14, 2);
        chip.AddChild(Kit.H(6, new Icon("check", 24, Pal.Snow), Kit.Text(I18n.T("net.active"), 24, Pal.Snow, true, 5)));
        chip.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        chip.Visible = false;
        var head = Kit.H(12, new Bubble(icon, color, 52), Kit.Clip(title, 32, Pal.Ink, true), chip);
        card.AddChild(Kit.V(8, head, body));
        return (card, chip);
    }

    private static Control Head(string title, Color color, string icon)
    {
        var chip = PanelBox.Chip(color, 16, 4);
        chip.SetPad(14, 2, 20, 4);
        chip.AddChild(Kit.H(8, new Icon(icon, 30, Pal.Snow), Kit.Text(title, 28, Pal.Snow, true, 6)));
        chip.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        return chip;
    }

    private CandyButton Btn(string key, string icon, string op, Candy kind, bool confirm = false) =>
        new(T(key), kind, 26, icon, () =>
        {
            if (confirm) Modal.Confirm(_modalHost, T(key), T("net.stopConfirm"), T(key), () => Op(op), Candy.Danger);
            else Op(op);
        });

    private async void Op(string op, object? extra = null)
    {
        var r = await Client.Network(op, extra);
        if (!r.Ok) { AudioService.Sfx("ui_error"); Notify.Show(T("net.opFailed") + (r.Error is null ? "" : $" ({ErrorText(r.Error)})"), NotifyKind.Error); }
        else Notify.Show(T("net.opSent"), NotifyKind.Info);
        if (op is "useAuto" or "useAdapter" or "useLaptop") LoadAdapters();
    }

    /// <summary>Text for an error / problem code from the network module (an i18n key, a bare code, or free text).</summary>
    public static string ErrorText(string error)
    {
        if (I18n.Has(error)) return T(error);
        foreach (var prefix in new[] { "net.err.", "net.problem.", "net.warn." })
            if (I18n.Has(prefix + error)) return T(prefix + error);
        return error.StartsWith("net.", StringComparison.Ordinal) ? T("net.problemOther", ("code", error)) : error;
    }

    private void OnNet(JsonElement st, string? problem) => RefreshStatus();

    private async void LoadAdapters()
    {
        if (_loading) return;
        _loading = true;
        var r = await Client.Network("adapters");
        _loading = false;
        if (!IsInstanceValid(this)) return;
        _adapters = r.Data;
        _laptopSig = "";
        BuildLaptop();
    }

    // ---------------------------------------------------------------- lenient JSON

    private static JsonElement? Prop(JsonElement e, params string[] names)
    {
        if (e.ValueKind != JsonValueKind.Object) return null;
        foreach (var n in names)
            if (e.TryGetProperty(n, out var v) && v.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)) return v;
        return null;
    }

    private static bool B(JsonElement e, params string[] names) => Prop(e, names) is { ValueKind: JsonValueKind.True };
    private static string? S(JsonElement e, params string[] names) => Prop(e, names) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null;
    private static double? N(JsonElement e, params string[] names) => Prop(e, names) is { ValueKind: JsonValueKind.Number } v ? v.GetDouble() : null;
    private static int I(JsonElement e, params string[] names) => (int)(N(e, names) ?? 0);

    /// <summary>"2.4", "5" or "6" from a band string / number, a frequency in MHz or a channel number.</summary>
    private static string? Band(JsonElement e)
    {
        static string? Classify(double v) =>
            v <= 0 ? null : v > 5900 ? "6" : v > 4900 ? "5" : v > 2000 ? "2.4" : v >= 5.9 && v < 8 ? "6" : v >= 4.9 && v < 5.9 ? "5" : v > 2 && v < 3 ? "2.4" : null;
        if (S(e, "band", "upstreamBand", "wifiBand") is { } s)
        {
            if (s.Contains('6')) return "6";
            if (s.Contains('5')) return "5";
            if (s.Contains('2')) return "2.4";
        }
        if (N(e, "band", "upstreamBand", "wifiBand", "bandGHz") is { } b && Classify(b) is { } fromBand) return fromBand;
        if (N(e, "frequencyMHz", "frequency", "freq", "upstreamFrequencyMHz") is { } f && Classify(f) is { } fromFreq) return fromFreq;
        if (N(e, "channel", "upstreamChannel") is { } ch && ch > 0) return ch <= 14 ? "2.4" : "5";
        return null;
    }

    private static int Bars(JsonElement e)
    {
        if (N(e, "bars") is { } bars) return (int)Math.Clamp(bars, 0, 4);
        if (N(e, "signalPercent", "signal", "signalQuality", "quality", "strength") is { } q)
        {
            if (q <= 1) q *= 100;
            return q >= 75 ? 4 : q >= 50 ? 3 : q >= 25 ? 2 : q > 0 ? 1 : 0;
        }
        if (N(e, "rssi", "signalDbm") is { } dbm) return dbm >= -55 ? 4 : dbm >= -67 ? 3 : dbm >= -78 ? 2 : 1;
        return 0;
    }

    private static List<string> Warnings(JsonElement e)
    {
        var list = new List<string>();
        void Add(string key) { if (key.Length > 0 && !list.Contains(key)) list.Add(key); }
        foreach (var name in new[] { "notices", "warnings", "upstreamWarnings", "notes" })
            if (Prop(e, name) is { ValueKind: JsonValueKind.Array } arr)
                foreach (var w in arr.EnumerateArray())
                    if (w.ValueKind == JsonValueKind.String) Add(w.GetString() ?? "");
        if (S(e, "warning", "upstreamWarning") is { } one) Add(one);
        if (B(e, "dfs", "radar", "radarChannel", "upstreamDfs")) Add("net.warn.radar");
        if (B(e, "captive", "needsSignIn", "upstreamCaptive")) Add("net.problem.upstreamCaptive");
        return list;
    }

    private static Control Warning(string key, int size = 24)
    {
        var box = new PanelBox().Fill(new Color("FFE7C7"), new Color("FFD9A8")).Radius(16).Border(3, Pal.Tangerine.Darker(0.2f)).Ring(0).Shadow(3, 2, 0.15f);
        box.SetPad(12, 6, 14, 8);
        box.AddChild(Kit.H(10, new Icon("warn", size + 10, Pal.Tangerine.Darker(0.15f)), Kit.Wrap(ErrorText(key), size, Pal.Ink, true)));
        return box;
    }

    private static Control BandChip(string band)
    {
        var chip = PanelBox.Chip(band == "2.4" ? Pal.Pine : Pal.Gold, 12, 3);
        chip.SetPad(10, 0, 10, 2);
        chip.AddChild(Kit.Text(T("net.band", ("b", band)), 22, band == "2.4" ? Pal.Snow : Pal.Ink, true, band == "2.4" ? 5 : 0));
        chip.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        return chip;
    }

    // ---------------------------------------------------------------- status (left column)

    private static Control StatusRow(string glyph, Color color, string title, string value)
    {
        var v = Kit.Wrap(value, 28, Pal.Ink, true);
        return Kit.H(14, new Bubble(glyph, color, 50), Kit.Text(title, 28, Pal.InkSoft, true).Min(170, 0), v);
    }

    private static bool IsPhone(string? kind) => kind is "phoneWifi" or "phoneUsb" or "phoneBluetooth";

    private void RefreshStatus()
    {
        Kit.Clear(_status);
        var st = Client.NetStatus;
        if (st.ValueKind != JsonValueKind.Object)
        {
            _status.AddChild(StatusRow("info", Pal.Ice, T("net.status"), Client.Hello?.Dev == true ? T("net.devMode") : T("net.unknown")));
        }
        else
        {
            bool online = B(st, "internetOk"), hot = B(st, "hotspotOn");
            _status.AddChild(StatusRow(online ? "check" : "wifiOff", online ? Pal.Pine : Pal.Tangerine, T("net.internet"), online ? T("net.online") : T("net.offline")));
            string up = S(st, "upstream") ?? "none";
            string upText = T("net.kind." + up) + (S(st, "upstreamName") is { Length: > 0 } n ? $" · {n}" : "");
            _status.AddChild(StatusRow("star", up == "none" ? new Color("9A93AD") : Pal.Ice, T("net.source"), upText));
            _status.AddChild(StatusRow(hot ? "check" : "cross", hot ? Pal.Pine : Pal.Red, T("net.hotspot"),
                hot ? T("net.hotspotOn", ("ssid", S(st, "ssid") ?? ""), ("n", I(st, "clientCount"))) : T("net.hotspotOff")));
            bool setup = B(st, "setupDone");
            _status.AddChild(StatusRow(setup ? "check" : "warn", setup ? Pal.Pine : Pal.Gold, T("net.setupTitle"), setup ? T("net.setupDone") : T("net.setupMissing")));
            // every active notice, most important first (NETWORK.md §6); `problem` is the first of them
            var notices = Warnings(st);
            if (S(st, "problem") is { } main && !notices.Contains(main)) notices.Insert(0, main);
            if (Client.PortalProblem is { } portal && !notices.Contains(portal)) notices.Add(portal);
            foreach (var key in notices.Take(4)) _status.AddChild(Warning(key, 24));
        }
        _laptopSig = "";
        BuildLaptop();
        _sig = "";
        BuildPhones();
    }

    // ---------------------------------------------------------------- A: this laptop's connection

    private void BuildLaptop()
    {
        var st = Client.NetStatus;
        string up = S(st, "upstream") ?? "none";
        // `source` = laptop | phone | none says which alternative is in use (older servers: derive it from the kind)
        string? source = S(st, "source")?.ToLowerInvariant();
        bool phoneActive = source is not null ? source == "phone" : IsPhone(up) || Prop(st, "providerPlayerId") is { ValueKind: JsonValueKind.Number };
        bool laptopActive = source is not null ? source == "laptop" : !phoneActive && up != "none";
        string sig = (st.ValueKind == JsonValueKind.Object ? st.GetRawText() : "") + "|" + (_adapters.ValueKind == JsonValueKind.Array ? _adapters.GetRawText() : "");
        if (sig == _laptopSig && _laptop.GetChildCount() > 0) return;
        _laptopSig = sig;
        Kit.Clear(_laptop);
        _chipA.Visible = laptopActive;
        _chipB.Visible = phoneActive;
        _cardA.Set("border_color", laptopActive ? Pal.DeepPine : Pal.Ink);
        _cardB.Set("border_color", phoneActive ? Pal.DeepPine : Pal.Ink);

        // what the laptop itself is connected to: the active upstream, or (when a phone provides) its own adapter
        string? name = null, kind = null, band = null;
        bool internet = false;
        var warnings = new List<string>();
        if (laptopActive)
        {
            name = S(st, "upstreamName");
            kind = up;
            band = Band(st);
            internet = B(st, "internetOk");
            // of the notices, the ones about the upstream network belong on this card
            warnings.AddRange(Warnings(st).Where(w => w.Contains("upstream", StringComparison.OrdinalIgnoreCase) || w.Contains("dfs", StringComparison.OrdinalIgnoreCase) ||
                                                      w.Contains("wifiJoin", StringComparison.OrdinalIgnoreCase) || w.StartsWith("net.warn.", StringComparison.Ordinal)));
        }
        if (_adapters.ValueKind == JsonValueKind.Array)
            foreach (var a in _adapters.EnumerateArray())
            {
                string? k = S(a, "kind");
                if (IsPhone(k) || !B(a, "up")) continue;
                string? profile = S(a, "profileName", "ssid");
                bool current = laptopActive && (S(a, "name") == S(st, "upstreamName") || profile == S(st, "upstreamName"));
                if (name is not null && !current) continue;
                name = current && profile is { Length: > 0 } ? profile : name ?? profile ?? S(a, "name");
                kind ??= k;
                band ??= Band(a);
                if (!laptopActive) internet = B(a, "hasInternet");
                foreach (var w in Warnings(a)) if (!warnings.Contains(w)) warnings.Add(w);
                if (current) break;
            }
        if (band == "5" && !warnings.Any(w => w.Contains("band5", StringComparison.OrdinalIgnoreCase) || w.Contains("5g", StringComparison.OrdinalIgnoreCase)))
            warnings.Insert(0, "net.warn.band5");

        var row = Kit.H(10);
        if (name is null)
            row.AddChild(Kit.Wrap(T("net.notConnected"), 26, Pal.InkSoft, true));
        else
        {
            row.AddChild(new Bubble(internet ? "check" : "wifiOff", internet ? Pal.Pine : Pal.Tangerine, 40));
            row.AddChild(Kit.Clip($"{name} · {T("net.kind." + (kind ?? "other"))} · {(internet ? T("net.online") : T("net.noInternet"))}", 27, Pal.Ink, true));
            if (band is not null) row.AddChild(BandChip(band));
        }
        _laptop.AddChild(row);
        foreach (var w in warnings.Take(3)) _laptop.AddChild(Warning(w));

        var buttons = new HFlowContainer();
        buttons.AddThemeConstantOverride("h_separation", 10);
        buttons.AddThemeConstantOverride("v_separation", 8);
        buttons.AddChild(new CandyButton(T("net.chooseWifi"), Candy.Ice, 24, "wifi", OpenWifiChooser));
        buttons.AddChild(new CandyButton(T("net.adaptersMore"), Candy.Neutral, 24, "gear", OpenAdapters));
        if (!laptopActive)
            buttons.AddChild(new CandyButton(T("net.useLaptop"), Candy.Confirm, 24, "check", () =>
            {
                if (phoneActive) Modal.Confirm(_modalHost, T("net.laptopTitle"), T("net.useLaptopConfirm"), T("net.useLaptop"), () => Op("useLaptop"), Candy.Confirm);
                else Op("useLaptop");
            }));
        _laptop.AddChild(buttons);
    }

    // ---------------------------------------------------------------- Wi-Fi chooser

    /// <summary>
    /// "Choose Wi-Fi network…": <c>network{op:"wifiScan"}</c>, whose result arrives as the event <c>wifiNetworks</c>
    /// {networks: [{ssid, signalPercent, band, channel, secured, auth, joinable, saved, connected, needsSignIn}]};
    /// then <c>network{op:"wifiJoin", ssid, password?}</c>. A failed join comes back as an error reply or as the
    /// event <c>networkError</c> (the previous network is restored by the server).
    /// </summary>
    private void OpenWifiChooser()
    {
        var m = Modal.Show(_modalHost, T("net.wifi.title"), Pal.Ice, 1040);
        var list = Kit.V(8);
        var scroll = Kit.Scroll(Kit.Margin(list, 4, 6, 14, 8)).Min(0, 430);
        var note = Kit.Wrap(T("net.wifi.hint"), 24, Pal.InkSoft, false, HorizontalAlignment.Center);
        var passRow = Kit.H(12);
        passRow.Visible = false;
        var pass = new LineEdit { PlaceholderText = T("net.wifi.password"), MaxLength = 64 }.Expand();
        var joinLabel = Kit.Clip("", 28, Pal.Ink, true);
        joinLabel.CustomMinimumSize = new Vector2(260, 0);
        string? chosen = null, joining = null;
        bool needsPassword = false;
        int scanId = 0;
        CandyButton join = null!;

        void Say(string text, bool error)
        {
            note.Text = text;
            note.AddThemeColorOverride("font_color", error ? Pal.Berry : Pal.InkSoft);
            if (error) AudioService.Sfx("ui_error");
        }

        void Fail(string error)
        {
            joining = null;
            join.SetDisabled(false);
            Say(error is "timeout" or "notConnected" or "unknownOp" or "unknown" or "unavailable" ? T("net.wifi.failed") : ErrorText(error), true);
        }

        void Joined(string ssid)
        {
            joining = null;
            Notify.Show(T("net.wifi.joined", ("ssid", ssid)), NotifyKind.Success);
            m.Close();
            LoadAdapters();
        }

        async void Join()
        {
            if (chosen is null || join.Disabled) return;
            string ssid = chosen;
            string? password = needsPassword && pass.Text.Length > 0 ? pass.Text : null;
            if (needsPassword && password is null) { Fail("net.err.passwordRequired"); return; }
            if (password is { Length: < 8 }) { Fail("net.err.passwordLength"); return; }
            join.SetDisabled(true);
            joining = ssid;
            Say(T("net.wifi.joining", ("ssid", ssid)), false);
            var r = await Client.Request("network", new { op = "wifiJoin", ssid, password }, 90);
            if (!IsInstanceValid(m) || m.IsQueuedForDeletion() || joining != ssid) return;
            if (!r.Ok) { Fail(r.Error ?? "net.problem.wifiJoinFailed"); return; }
            // accepted: the outcome follows as a `net` update (now on that network) or a `networkError` event
            if (S(Client.NetStatus, "upstreamName") == ssid) { Joined(ssid); return; }
            await ToSignal(GetTree().CreateTimer(45), SceneTreeTimer.SignalName.Timeout);
            if (IsInstanceValid(m) && !m.IsQueuedForDeletion() && joining == ssid) Fail("net.problem.wifiJoinFailed");
        }

        join = new CandyButton(T("net.wifi.join"), Candy.Confirm, 28, "check", Join);
        pass.TextSubmitted += _ => Join();
        passRow.AddChild(new Icon("wifi", 40, Pal.InkSoft));
        passRow.AddChild(joinLabel);
        passRow.AddChild(pass);
        passRow.AddChild(join);

        void Show(JsonElement data)
        {
            Kit.Clear(list);
            if (data.ValueKind == JsonValueKind.Object && Prop(data, "networks", "items", "results") is { } inner) data = inner;
            if (data.ValueKind != JsonValueKind.Array) { list.AddChild(Kit.Wrap(T("net.wifi.none"), 28, Pal.InkSoft, true, HorizontalAlignment.Center)); return; }
            var seen = new HashSet<string>();
            var rows = data.EnumerateArray().Where(n => S(n, "ssid", "name") is { Length: > 0 }).OrderByDescending(n => B(n, "connected", "current") ? 1 : 0)
                .ThenByDescending(Bars).ToList();
            if (rows.Count == 0) { list.AddChild(Kit.Wrap(T("net.wifi.none"), 28, Pal.InkSoft, true, HorizontalAlignment.Center)); return; }
            foreach (var n in rows)
            {
                string ssid = S(n, "ssid", "name")!;
                string? band = Band(n);
                if (!seen.Add(ssid + "|" + band)) continue;
                bool connected = B(n, "connected", "current");
                bool saved = B(n, "saved", "known", "hasProfile", "profile");
                string auth = S(n, "auth", "security", "authentication") ?? "";
                bool secured = Prop(n, "secured", "secure", "protected") is { } sec ? sec.ValueKind == JsonValueKind.True
                    : Prop(n, "open") is { } open ? open.ValueKind != JsonValueKind.True
                    : auth.Length > 0 && !auth.Contains("open", StringComparison.OrdinalIgnoreCase);
                bool joinable = Prop(n, "joinable") is not { ValueKind: JsonValueKind.False } && !auth.Equals("enterprise", StringComparison.OrdinalIgnoreCase);
                var warns = Warnings(n);
                if (!joinable) warns.Insert(0, "net.err.wifiEnterprise");
                if (band is "5" && I(n, "channel") is >= 52 and <= 144 && !warns.Contains("net.warn.radar")) warns.Add("net.warn.radar");
                var card = new PanelBox().Fill(Pal.Snow, connected ? new Color("DDF6E6") : Pal.Cream).Radius(18).Border(4, connected ? Pal.DeepPine : Pal.Ink).Ring(0).Shadow(4, 3, 0.18f);
                card.SetPad(14, 6, 12, 8);
                var sub = new List<string>();
                if (connected) sub.Add(T("net.wifi.connected")); else if (saved) sub.Add(T("net.wifi.saved"));
                if (!secured) sub.Add(T("net.wifi.open"));
                if (band is "5" or "6" && warns.Count == 0) sub.Add(T("net.wifi.band5Note"));
                foreach (var w in warns.Take(2)) sub.Add(ShortWarning(w));
                var texts = Kit.V(-4, Kit.Clip(ssid, 30, Pal.Ink, true)).Expand();
                if (sub.Count > 0) texts.AddChild(Kit.Clip(string.Join(" · ", sub), 23, warns.Count > 0 ? Pal.Tangerine.Darker(0.25f) : Pal.InkSoft, warns.Count > 0));
                var pick = new CandyButton(connected ? T("net.wifi.connected") : T("net.wifi.choose"), connected ? Candy.Confirm : Candy.Neutral, 24, connected ? "check" : null, () =>
                {
                    chosen = ssid;
                    needsPassword = secured && !saved;
                    passRow.Visible = true;
                    pass.Visible = needsPassword;
                    pass.Text = "";
                    joinLabel.Text = ssid;
                    Say(T("net.wifi.hint"), false);
                    if (needsPassword) pass.GrabFocus(); else join.GrabFocus();
                });
                pick.SetDisabled(connected || !joinable);
                pick.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                var row = Kit.H(12, new SignalBars(Bars(n), 44));
                row.AddChild(secured ? new Icon("lock", 30, Pal.InkSoft) : Kit.Spacer(30, 0));
                row.AddChild(texts);
                if (band is not null) row.AddChild(BandChip(band));
                row.AddChild(pick);
                card.AddChild(row);
                list.AddChild(card);
            }
        }

        async void Scan()
        {
            int id = ++scanId;
            Kit.Clear(list);
            list.AddChild(Kit.Text(T("net.wifi.scanning"), 30, Pal.InkSoft, true, 0, null, HorizontalAlignment.Center));
            if (Args.Has("net-wifi-demo")) // test hook: a made-up scan result, so the list can be seen without Wi-Fi hardware
            {
                Show(JsonDocument.Parse("""
                    {"networks":[{"ssid":"Home-2.4G","signalPercent":88,"band":"2.4GHz","channel":6,"secured":true,"auth":"wpa2","joinable":true,"saved":true,"connected":true},
                     {"ssid":"聖誕派對 Wi-Fi","signalPercent":72,"band":"5GHz","channel":36,"secured":true,"auth":"wpa2/wpa3","joinable":true,"saved":true},
                     {"ssid":"Venue Guest","signalPercent":55,"band":"5GHz","channel":100,"secured":false,"auth":"open","joinable":true,"needsSignIn":true},
                     {"ssid":"Office-Corp","signalPercent":41,"band":"5GHz","channel":44,"secured":true,"auth":"enterprise","joinable":false},
                     {"ssid":"Neighbour","signalPercent":18,"band":"2.4GHz","channel":11,"secured":true,"auth":"wpa2","joinable":true}]}
                    """).RootElement);
                return;
            }
            var r = await Client.Request("network", new { op = "wifiScan" }, 30);
            if (!IsInstanceValid(m) || m.IsQueuedForDeletion() || id != scanId) return;
            if (!r.Ok)
            {
                Kit.Clear(list);
                list.AddChild(Kit.Wrap(T("net.wifi.unavailable") + (r.Error is { Length: > 0 } e && I18n.Has(e) ? "\n" + T(e) : ""), 28, Pal.InkSoft, true, HorizontalAlignment.Center));
                return;
            }
            if (r.Data.ValueKind == JsonValueKind.Array || Prop(r.Data, "networks") is not null)
            {
                Show(r.Data); // a server that answers in the reply itself
                return;
            }
            await ToSignal(GetTree().CreateTimer(25), SceneTreeTimer.SignalName.Timeout);
            if (!IsInstanceValid(m) || m.IsQueuedForDeletion() || id != scanId) return;
            Kit.Clear(list);
            list.AddChild(Kit.Wrap(T("net.wifi.none"), 28, Pal.InkSoft, true, HorizontalAlignment.Center));
        }

        void OnEvent(string name, JsonElement data)
        {
            if (!IsInstanceValid(m) || m.IsQueuedForDeletion()) return;
            if (name == "wifiNetworks") { scanId++; Show(data); }
            else if (name == "networkError" && joining is not null)
                Fail(S(data, "error") is { Length: > 0 } e ? e : "net.problem.wifiJoinFailed");
        }

        void OnNetUpdate(JsonElement st, string? problem)
        {
            if (!IsInstanceValid(m) || m.IsQueuedForDeletion() || joining is null) return;
            if (S(st, "upstreamName") == joining) Joined(joining);
            else if (S(st, "problem") is "net.problem.wifiJoinFailed" or "net.problem.dfsChannel") Fail(S(st, "problem")!);
        }

        Client.Event += OnEvent;
        Client.NetChanged += OnNetUpdate;
        m.TreeExiting += () => { Client.Event -= OnEvent; Client.NetChanged -= OnNetUpdate; };

        m.Body.AddChild(scroll);
        m.Body.AddChild(passRow);
        m.Body.AddChild(note);
        m.Buttons.AddChild(new CandyButton(T("common.close"), Candy.Neutral, 30, "back", m.Close) { ClickSfx = "ui_back" });
        m.Buttons.AddChild(new CandyButton(T("net.wifi.rescan"), Candy.Neutral, 30, "refresh", Scan));
        Scan();
    }

    /// <summary>One-line form of a notice for list rows (the first sentence).</summary>
    private static string ShortWarning(string key)
    {
        string text = ErrorText(key);
        int cut = text.IndexOfAny(['。', '：', ':']);
        if (cut < 0) cut = text.IndexOf(". ", StringComparison.Ordinal);
        return cut > 8 ? text[..cut] : text;
    }

    // ---------------------------------------------------------------- other adapters (USB tethering, Ethernet, …)

    private void OpenAdapters()
    {
        var m = Modal.Show(_modalHost, T("net.adaptersTitle"), Pal.Red, 1040);
        var list = Kit.V(8);
        m.Body.AddChild(Kit.Scroll(Kit.Margin(list, 4, 6, 14, 8)).Min(0, 420));
        m.Buttons.AddChild(new CandyButton(T("common.close"), Candy.Neutral, 30, "back", m.Close) { ClickSfx = "ui_back" });
        if (_adapters.ValueKind != JsonValueKind.Array || _adapters.GetArrayLength() == 0)
        {
            list.AddChild(Kit.Wrap(T("net.noSources"), 28, Pal.InkSoft, true, HorizontalAlignment.Center));
            return;
        }
        string? current = S(Client.NetStatus, "upstreamName");
        foreach (var a in _adapters.EnumerateArray())
        {
            string name = S(a, "name") ?? "?";
            string kind = S(a, "kind") ?? "other";
            bool up = B(a, "up"), net = B(a, "hasInternet");
            bool isCurrent = name == current || (S(a, "profileName") is { } pn && pn == current);
            var texts = Kit.V(-4,
                Kit.Clip($"{name}{(S(a, "profileName") is { Length: > 0 } p ? " · " + p : "")}", 28, Pal.Ink, true),
                Kit.Clip($"{T("net.kind." + kind)} · {(net ? T("net.online") : up ? T("net.noInternet") : T("net.disconnected"))}", 23, Pal.InkSoft)).Expand();
            var use = new CandyButton(isCurrent ? T("net.active") : T("net.use"), isCurrent ? Candy.Confirm : Candy.Neutral, 24, isCurrent ? "check" : null,
                () => { Op("useAdapter", new { adapter = name }); m.Close(); });
            use.SetDisabled(!up);
            use.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            var card = new PanelBox().Fill(Pal.Snow, Pal.Cream).Radius(18).Border(4).Ring(0).Shadow(4, 3, 0.18f);
            card.SetPad(14, 6, 12, 8);
            var row = Kit.H(12, new Bubble(net ? "wifi" : "wifiOff", net ? Pal.Pine : new Color("9A93AD"), 46), texts);
            if (Band(a) is { } band) row.AddChild(BandChip(band));
            row.AddChild(use);
            card.AddChild(row);
            list.AddChild(card);
        }
    }

    // ---------------------------------------------------------------- B: a player's phone

    private void BuildPhones()
    {
        var s = Client.Session;
        if (s is null) return;
        string sig = string.Join(',', s.Players.Where(p => !p.IsBot && !p.Left).Select(p => $"{p.Id}{p.Connected}{p.IsProvider}{p.Name}"));
        if (sig == _sig && _phones.GetChildCount() > 0) return;
        _sig = sig;
        Kit.Clear(_phones);
        var slots = Players.Slots(s);
        var phones = s.Players.Where(p => !p.IsBot && !p.Left).ToList();
        if (phones.Count == 0) { _phones.AddChild(Kit.Wrap(T("net.noPhones"), 26, Pal.InkSoft, true)); return; }
        foreach (var p in phones)
        {
            int id = p.Id;
            var ask = new CandyButton(p.IsProvider ? T("net.isProvider") : T("net.askPhone"), p.IsProvider ? Candy.Confirm : Candy.Steal, 24, p.IsProvider ? "check" : "wifi",
                () => Modal.Confirm(_modalHost, T("net.providerPhone"), T("net.askConfirm", ("name", p.Name)), T("net.askPhone"),
                    () => Op("requestUplink", new { playerId = id }), Candy.Steal));
            ask.SetDisabled(!p.Connected);
            ask.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            _phones.AddChild(Kit.H(12, Widgets.PlayerChip(p, slots.GetValueOrDefault(p.Id), 26, true, 260), Kit.Spacer(0, 0, true), ask));
        }
    }

    public void Refresh(SessionView s) => BuildPhones();
}
