using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using PartyElephant.Core;
using PartyElephant.Core.Contracts;
using PartyElephant.Net.Contracts;
using PartyElephant.Server.Contracts;
using PartyElephant.Server.Hosting;
using PartyElephant.Server.Persistence;

using SessionOptions = PartyElephant.Core.SessionOptions;

namespace PartyElephant.Server.Game;

/// <summary>A connected Godot display (ws://127.0.0.1:47800/display).</summary>
public interface IDisplayClient
{
    string Id { get; }
    void Send(string json);
    /// <summary>Close the connection now (server shutdown).</summary>
    void Close(string reason) { }
}

/// <summary>Non-minigame haptic names sent by the server (minigame ones are in Core.Contracts.Haptics).</summary>
public static class ServerHaptics
{
    public const string Go = Haptics.Go;          // round start (countdown → playing)
    public const string Tap = Haptics.Tap;        // ready toggle acknowledged
    public const string Win = Haptics.Win;        // round winner(s)
    public const string YourTurn = "yourTurn";    // white elephant: your turn
    public const string Stolen = "stolen";        // white elephant: your gift was stolen
    public const string YourChance = "yourChance"; // white elephant: jump-in window open and you may jump in
}

/// <summary>
/// The authoritative game loop (60 Hz fixed step) and hub for phones (IPhoneLinkSink, multiplexing every
/// registered IPhoneTransport) and Godot displays. All session access happens on the loop thread; everything
/// else posts actions to it.
/// </summary>
public sealed partial class GameHost : BackgroundService, IPhoneLinkSink
{
    private readonly ServerOptions _options;
    private readonly DataStore _data;
    private readonly Persistence.PlayerHistoryStore _playerHistory;
    private readonly PhotoStore _photos;
    private readonly ILogger _log;
    private readonly Func<IEnumerable<IPhoneTransport>> _transportSource;
    private readonly SessionOptions _sessionOptions;
    private IReadOnlyList<IPhoneTransport>? _transports;

    private readonly ConcurrentQueue<Action> _actions = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private long _lastRevisionPublished = -1;
    private long _lastDisplayPushMs = -1000, _lastPhonePushMs = -1000, _lastAutosaveMs = -1000, _lastFrameMs = -1000;
    private Phase _lastAutosavePhase = (Phase)(-1);
    private bool _displayDirty, _phonesDirty, _autosaveDirty;
    private int _autosaveRunning;

    // Integration hooks (raised on the loop thread; handlers must be quick and must not call back into the session).
    /// <summary>The room code in effect (raised at startup and whenever it changes).</summary>
    public event Action<string>? RoomCodeChanged;
    /// <summary>A phone connection was bound to a player (hello / claim).</summary>
    public event Action<int, PhoneLinkInfo>? PlayerLinked;
    /// <summary>A player quit or was kicked (with the link info of their phone, when connected).</summary>
    public event Action<int, PhoneLinkInfo?>? PlayerGone;
    /// <summary>New game or a save was loaded.</summary>
    public event Action? GameReset;
    private string? _lastRoom;

    private void Raise(Action a)
    {
        try { a(); } catch (Exception ex) { _log.LogWarning(ex, "integration hook failed"); }
    }

    /// <summary>Captive portal client list (network module), when registered. Set at startup by PlatformWiring.</summary>
    public Portal.ICaptiveClients? Captive { get; set; }


    private static string? HotspotIp(PhoneLinkInfo? info) =>
        info is { Kind: "webrtc", RemoteIp: { } ip } && System.Net.IPAddress.TryParse(ip, out var a)
            && (a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : a).GetAddressBytes() is [192, 168, 137, _] ? ip : null; // hotspot 192.168.137.0/24

    /// <summary>A phone that reached the game directly over the hotspot is "joined" on the captive portal. Never the
    /// internet-provider phone. Joined from the real browser ⇒ its OS probes get the normal online answer; joined
    /// only from the sign-in popup ⇒ the portal keeps that phone captive, so Android does not close the popup.</summary>
    private void PortalMarkJoined(PhoneConn c)
    {
        if (Captive is null || HotspotIp(c.Info) is not { } ip) return;
        if (c.PlayerId is { } pid && Session.Player(pid) is { IsProvider: true }) return;
        PortalRefresh(ip);
    }

    /// <summary>A direct connection closed (sign-in popup dismissed, browser tab closed, phone left the Wi-Fi). When
    /// it was the phone's last one, the portal forgets the phone, so the next OS probe (Wi-Fi rejoin, revalidation)
    /// redirects again and the sign-in popup reopens on the game.</summary>
    private void PortalMarkGoneIfLast(PhoneConn gone)
    {
        if (Captive is null || HotspotIp(gone.Info) is not { } ip) return;
        PortalRefresh(ip);
    }

    /// <summary>Portal state of one hotspot IP from its live player connections: none ⇒ left; any real browser ⇒
    /// joined (online); only sign-in popups ⇒ joined in the popup (kept captive).</summary>
    private void PortalRefresh(string ip)
    {
        var live = _conns.Values.Where(o => o.PlayerId is { } p && HotspotIp(o.Info) == ip
                                            && Session.Player(p) is not { IsProvider: true }).ToList();
        if (live.Count == 0) { Raise(() => Captive!.MarkLeft(ip)); return; }
        bool popup = live.All(o => o.Popup);
        Raise(() => Captive!.MarkJoined(ip, popup));
    }

    private void PortalMarkLeft(PhoneLinkInfo? info)
    {
        if (Captive is null || HotspotIp(info) is not { } ip) return;
        Raise(() => Captive.MarkLeft(ip));
    }

    /// <summary>`net` message for displays: NetworkStatus plus the captive portal problem (e.g. port 80 busy).</summary>
    private object NetMessage(NetworkStatus status) => new
    {
        t = "net",
        status,
        portalProblem = Captive?.Problem,
        cloud = _cloud?.Status,                                   // Azure link: idle/connecting/online/offline/rejected
        phoneUrl = _cloud?.PhoneUrl(Session.Settings.RoomCode),   // address shown on the TV
    };

    private Transport.CloudHostLink? _cloud;

    /// <summary>Azure host link (transport module), when registered. Set at startup by PlatformWiring:
    /// hosts the saved room now, follows room code changes, and forwards its status to displays.</summary>
    public Transport.CloudHostLink? Cloud
    {
        get => _cloud;
        set
        {
            _cloud = value;
            if (value is null) return;
            value.SetRoom(Session.Settings.RoomCode);
            RoomCodeChanged += value.SetRoom;
            value.StatusChanged += _ => Post(() => BroadcastDisplays(NetMessage(Network.Status)));
        }
    }

    public INetworkControl Network { get; }
    /// <summary>The session. Loop thread only (or tests driving <see cref="Step"/>).</summary>
    public Session Session { get; private set; }
    public DataStore Data => _data;
    public PhotoStore Photos => _photos;
    public ServerOptions Options => _options;

    public GameHost(ServerOptions options, DataStore data, PhotoStore photos, ILogger<GameHost> log,
        IServiceProvider services, INetworkControl network, IHostApplicationLifetime lifetime)
        : this(options, data, photos, log, () => services.GetServices<IPhoneTransport>(), network,
            new SessionOptions { AvatarIds = AvatarIdsFrom(options) })
    {
        // Close every socket as soon as shutdown begins, so a connected client cannot hold up the exit
        // (Kestrel otherwise waits for open WebSocket requests).
        lifetime.ApplicationStopping.Register(() => CloseAllConnections("shutdown"));
        // Gift photo auto-crop on its own worker thread (model in models\, shipped next to the server).
        Cropper = new PartyElephant.Server.Photos.GiftCropper(photos, options.ResolveModel(PartyElephant.Server.Photos.SaliencyModel.FileName), log);
        // Gift price lookups (docs/GIFT_PRICE_PLAN.md): portable Node + tools\gift-price\price.mjs + codex.exe, 2 at a time.
        Pricer = CreatePricer(options, data, photos, log);
    }

    // ------------------------------------------------------------------ auto-crop

    private PartyElephant.Server.Photos.IGiftCropper? _cropper;
    private bool _cropProblemSent;
    private readonly ConcurrentDictionary<string, bool> _giftCrop = new();

    /// <summary>Auto-crop worker (null: off). Results are posted back to the loop thread.</summary>
    public PartyElephant.Server.Photos.IGiftCropper? Cropper
    {
        get => _cropper;
        set
        {
            _cropper = value;
            if (value is not null) value.Completed += r => Post(() => OnCropDone(r));
        }
    }

    /// <summary>Which photo variant the current game shows for a gift (any thread; for /photos and phones).</summary>
    public bool GiftUsesCrop(string giftId) => _giftCrop.TryGetValue(giftId, out var c) && c;

    private void OnCropDone(PartyElephant.Server.Photos.CropJobResult r)
    {
        if (r.Problem is not null && !_cropProblemSent)
        {
            _cropProblemSent = true; // tell the TV once; photos simply stay uncropped
            BroadcastDisplays(new { t = "event", name = "photoProblem", data = new { problem = r.Problem } });
        }
        if (r.Crop is null) return;
        if (Session.SetAutoCrop(r.GiftId, r.PhotoVersion, r.Crop)) return;
        // The game moved on (new game / load) before this crop finished: put it into that game's history record.
        var crop = r.Crop;
        UpdateHistoryGift(GameIdOfGift(r.GiftId), r.GiftId, g => g.Crop is null ? g with { Crop = crop, Cropped = true } : null);
    }

    /// <summary>Gift ids are "{gameId}-{n}".</summary>
    public static string GameIdOfGift(string giftId) => giftId.LastIndexOf('-') is var i and > 0 ? giftId[..i] : giftId;

    /// <summary>Rewrite one gift of a saved history record (change returns null = refuse). False when not found.</summary>
    private bool UpdateHistoryGift(string gameId, string giftId, Func<HistoryGift, HistoryGift?> change)
    {
        var h = _data.ReadHistory(gameId);
        var gift = h?.Gifts.FirstOrDefault(g => g.GiftId == giftId);
        if (h is null || gift is null || change(gift) is not { } updated) return false;
        _data.WriteHistory(h with { Gifts = h.Gifts.Select(g => g.GiftId == giftId ? updated : g).ToList() });
        BroadcastDisplays(new { t = "event", name = "historyChanged", data = new { gameId, giftId, cropped = updated.Cropped } });
        return true;
    }

    private void RefreshGiftCropMap()
    {
        _giftCrop.Clear();
        foreach (var g in Session.State.WhiteElephant?.Gifts ?? []) _giftCrop[g.Id] = g.Cropped;
    }

    private static Func<IReadOnlyList<string>> AvatarIdsFrom(ServerOptions options)
    {
        var ids = AvatarCatalog.LoadIds(options.ResolveAvatarCatalog()); // bots pick real avatars from this
        return () => ids;
    }

    // ------------------------------------------------------------------ shutdown

    private readonly ConcurrentDictionary<string, byte> _live = new();
    private readonly ConcurrentDictionary<IDisplayClient, byte> _liveDisplays = new();
    private volatile bool _shuttingDown;

    private void PostDisconnect(string connId, Action a)
    {
        _live.TryRemove(connId, out _);
        Post(a);
    }

    private void PostDisplay(IDisplayClient client, Action a)
    {
        _liveDisplays[client] = 0;
        if (_shuttingDown) { client.Close("shutdown"); return; }
        Post(a);
    }

    private void CloseLive(string connId, string reason)
    {
        try { TransportFor(connId)?.Close(connId, reason); } catch (Exception) { }
    }

    /// <summary>Closes every display and phone connection now (any thread). New ones are refused afterwards.</summary>
    public void CloseAllConnections(string reason)
    {
        _shuttingDown = true;
        foreach (var d in _liveDisplays.Keys) { try { d.Close(reason); } catch (Exception) { } }
        foreach (var c in _live.Keys) CloseLive(c, reason);
        _log.LogInformation("Closed {Displays} display and {Phones} phone connections ({Reason})", _liveDisplays.Count, _live.Count, reason);
    }

    /// <summary>Test/advanced constructor: explicit transports and session options.</summary>
    public GameHost(ServerOptions options, DataStore data, PhotoStore photos, ILogger log,
        Func<IEnumerable<IPhoneTransport>> transports, INetworkControl network, SessionOptions? sessionOptions)
    {
        _options = options;
        _data = data;
        _playerHistory = new Persistence.PlayerHistoryStore(data);
        _photos = photos;
        _log = log;
        _transportSource = transports;
        Network = network;
        _sessionOptions = sessionOptions ?? new SessionOptions();
        InitTmc(log);
        Session = CreateInitialSession();
        _lastRequireTmc = Session.Settings.RequireTmcAuth;
        _lastGiftPrices = Session.Settings.GiftPrices;
        RefreshGiftCropMap();
        Network.StatusChanged += s => Post(() => BroadcastDisplays(NetMessage(s)));
    }

    private IReadOnlyList<IPhoneTransport> Transports => _transports ??= _transportSource().ToList();

    // ------------------------------------------------------------------ startup

    private Session CreateInitialSession()
    {
        ApplySettingsSeeds();
        var settings = _data.LoadSettings() ?? new GameSettings();
        Session? s = null;
        if (!_options.Fresh && _data.ReadAutosave() is { } json)
        {
            try
            {
                var restored = Session.FromJson(json, _sessionOptions);
                if (restored.Started && restored.Phase != Phase.Finished)
                {
                    s = restored;
                    _log.LogInformation("Restored autosave of game {GameId} at {Phase}", s.State.GameId, s.Phase);
                    // the autosave's settings are as old as the save: this computer's preferences (speech server, sound,
                    // language, ...) come from settings.json, which may have changed since
                    if (_data.LoadSettings() is { } machine)
                    {
                        var merged = s.Settings.WithMachinePreferencesFrom(machine);
                        if (!merged.SameAs(s.Settings)) s.ChangeSettings(merged);
                    }
                }
            }
            catch (Exception ex) { _log.LogWarning(ex, "autosave.json unreadable; starting fresh"); }
        }
        if (s is null)
        {
            s = new Session(settings, _sessionOptions, _options.Dev ? _options.Seed : null);
        }
        _data.SaveSettings(s.Settings);
        // --bots N = a player total of N, bots filling the places humans do not take (PLAN §3 "Bots").
        if (_options.Bots > 0 && s.Phase == Phase.Lobby && s.Settings.TotalPlayers != _options.Bots)
            s.ChangeSettings(s.Settings with { TotalPlayers = _options.Bots });
        // --label-style name|badge: the floating player labels of the minigames (screenshots of both looks)
        if (_options.LabelStyle is { } ls && s.Settings.LabelStyle != ls)
        {
            s.ChangeSettings(s.Settings with { LabelStyle = ls });
            _data.SaveSettings(s.Settings);
        }
        // --rally-time day|sunset|night|random: Jingle Rally's light (screenshots and fps checks)
        if (_options.RallyTime is { } rt && s.Settings.RallyTimeOfDay != rt)
        {
            s.ChangeSettings(s.Settings with { RallyTimeOfDay = rt });
            _data.SaveSettings(s.Settings);
        }
        return s;
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.NoNetwork)
        {
            var st = Session.Settings;
            _ = RunNetwork("startHotspot", () => Network.StartHotspotAsync(new HotspotConfig(st.HotspotName, st.HotspotPassword), stoppingToken));
        }
        Outbox.StartIfPending();   // round results left from an earlier run (TMC mode); nothing otherwise
        var tcs = new TaskCompletionSource();
        var thread = new Thread(() =>
        {
            try { RunLoop(stoppingToken); tcs.TrySetResult(); }
            catch (Exception ex) { _log.LogCritical(ex, "Game loop crashed"); tcs.TrySetException(ex); }
        })
        { IsBackground = true, Name = "game-loop", Priority = ThreadPriority.AboveNormal };
        thread.Start();
        return tcs.Task;
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        if (!_shuttingDown) CloseAllConnections("shutdown");
        (Cropper as IDisposable)?.Dispose();
        Pricer?.Dispose();
        Outbox.Dispose();
        await base.StopAsync(cancellationToken);
        try { _data.WriteAutosave(Session.ToJson("autosave")); } catch (Exception ex) { _log.LogWarning(ex, "final autosave failed"); }
    }

    // ------------------------------------------------------------------ loop

    /// <summary>Queue work for the loop thread. Thread-safe.</summary>
    public void Post(Action action)
    {
        _actions.Enqueue(action);
        _wake.Set();
    }

    private void RunLoop(CancellationToken ct)
    {
        long period = Stopwatch.Frequency / SessionOptions.TickRate;
        long next = Stopwatch.GetTimestamp();
        while (!ct.IsCancellationRequested)
        {
            DrainActions();
            int ticks = 0;
            long now = Stopwatch.GetTimestamp();
            while (now >= next && ticks < 6)
            {
                TickOnce();
                next += period;
                ticks++;
            }
            if (now - next > period * 30) next = now; // far behind (debugger, sleep): don't spiral
            Publish(ticks > 0);
            long waitMs = Math.Max(0, (next - Stopwatch.GetTimestamp()) * 1000 / Stopwatch.Frequency);
            if (waitMs > 0) _wake.WaitOne((int)Math.Min(waitMs, 20));
        }
    }

    /// <summary>Synchronous drive for tests: run queued actions, then <paramref name="ticks"/> fixed steps, then publish.</summary>
    public void Step(int ticks = 1)
    {
        DrainActions();
        for (int i = 0; i < ticks; i++)
        {
            TickOnce();
            if (i % 6 == 5) { DrainActions(); Publish(true, force: true); }
        }
        DrainActions();
        Publish(ticks > 0, force: true);
    }

    private void DrainActions()
    {
        while (_actions.TryDequeue(out var a))
        {
            try { a(); }
            catch (Exception ex) { _log.LogError(ex, "Action failed"); }
        }
    }

    private void TickOnce()
    {
        try { Session.Tick(); }
        catch (Exception ex) { _log.LogError(ex, "Session tick failed"); }
        CollectFeedback();
    }

    private long NowMs => _clock.ElapsedMilliseconds;

    private void Publish(bool ticked, bool force = false)
    {
        long now = NowMs;
        // The last frame of a round that just ended (carries `end` and the final elimination events) goes out
        // before the events and the session update that switch the display to round results.
        if (Session.TakeFinalFrame() is { } ff && _displays.Count > 0)
            BroadcastDisplays(new { t = "frame", game = ff.MinigameId, tick = ff.Tick, practice = ff.Practice, final = true, data = ff.Data });
        foreach (var e in Session.DrainEvents()) HandleEvent(e);
        CheckTmcMode();
        if (Session.Settings.RoomCode != _lastRoom)
        {
            _lastRoom = Session.Settings.RoomCode;
            var room = _lastRoom;
            Raise(() => RoomCodeChanged?.Invoke(room));
        }

        if (Session.Revision != _lastRevisionPublished)
        {
            _lastRevisionPublished = Session.Revision;
            _displayDirty = _phonesDirty = _autosaveDirty = true;
        }
        if (_displayDirty && (force || now - _lastDisplayPushMs >= 50))
        {
            _displayDirty = false;
            _lastDisplayPushMs = now;
            if (_displays.Count > 0) BroadcastDisplays(new { t = "session", view = Session.GetView() });
        }
        if (_phonesDirty && (force || now - _lastPhonePushMs >= 100))
        {
            _phonesDirty = false;
            _lastPhonePushMs = now;
            PushPhoneStates();
        }
        if (_autosaveDirty && (force || now - _lastAutosaveMs >= 1000 || Session.Phase != _lastAutosavePhase))
        {
            _autosaveDirty = false;
            _lastAutosaveMs = now;
            _lastAutosavePhase = Session.Phase;
            Autosave();
        }
        if (ticked && _displays.Count > 0 && (force || now - _lastFrameMs >= 15) && Session.CurrentFrame() is { } f)
        {
            _lastFrameMs = now;
            BroadcastDisplays(new { t = "frame", game = f.MinigameId, tick = f.Tick, practice = f.Practice, data = f.Data });
        }
        FlushFeedback(now, force);
        FlushViews(now, force);
    }

    private void Autosave()
    {
        string json;
        try { json = Session.ToJson("autosave"); }
        catch (Exception ex) { _log.LogError(ex, "autosave serialize failed"); return; }
        if (Interlocked.Exchange(ref _autosaveRunning, 1) == 1) { _autosaveDirty = true; return; }
        Task.Run(() =>
        {
            try { _data.WriteAutosave(json); }
            catch (Exception ex) { _log.LogWarning(ex, "autosave write failed; retrying"); Post(() => _autosaveDirty = true); }
            finally { Volatile.Write(ref _autosaveRunning, 0); }
        });
    }

    // ------------------------------------------------------------------ events → displays / phones

    private void HandleEvent(SessionEvent e)
    {
        JsonElement data = e.Data is null ? default : JsonSerializer.SerializeToElement(e.Data, CoreJson.Options);
        if (_displays.Count > 0) BroadcastDisplays(new { t = "event", name = e.Name, data = e.Data });
        try { HandleEventForPhones(e.Name, data); }
        catch (Exception ex) { _log.LogError(ex, "event {Name} handling failed", e.Name); }

        switch (e.Name)
        {
            case "gameFinished":
                if (!Session.State.Demo) // nothing from a demo goes to history
                    try { var rec = Session.BuildHistory(); _data.WriteHistory(rec); _playerHistory.Apply(rec); }
                catch (Exception ex) { _log.LogError(ex, "history write failed"); }
                break;
            case "settingsChanged":
                try { _data.SaveSettings(Session.Settings); }
                catch (Exception ex) { _log.LogError(ex, "settings write failed"); }
                OnPriceSettingMaybeChanged();
                break;
            case "giftCropped" or "photoAdded" or "restored" or "giftPriced" or "giftPriceHidden":
                RefreshGiftCropMap();
                if (e.Name == "restored" && Session.State.WhiteElephant is not null && PriceSelfTest()) RequeuePrices(includeFailed: false);
                // History already written (late crop, or the host toggled after the end): keep it in sync.
                if (e.Name != "restored" && Session.Phase == Phase.Finished && !Session.State.Demo)
                    try { _data.WriteHistory(Session.BuildHistory()); }
                    catch (Exception ex) { _log.LogError(ex, "history rewrite failed"); }
                break;
            case "newGame":
                Raise(() => GameReset?.Invoke());
                break;
            case "whiteElephantStarted":
                PriceSelfTest();
                break;
            case "roundResults":
                try { QueueRoundUpload(); }   // TMC players only; nothing otherwise
                catch (Exception ex) { _log.LogError(ex, "online results not queued"); }
                break;
        }
    }

    private static int? IntProp(JsonElement el, string name) =>
        el.ValueKind == JsonValueKind.Object && el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : null;

    private static string? StrProp(JsonElement el, string name) =>
        el.ValueKind == JsonValueKind.Object && el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private void HandleEventForPhones(string name, JsonElement data)
    {
        switch (name)
        {
            case "phase" when StrProp(data, "phase") == "playing":
                foreach (var id in Session.State.Participants) QueueHaptic(id, ServerHaptics.Go, 1f);
                break;
            case "roundResults":
                if (data.TryGetProperty("placements", out var pl))
                    foreach (var p in pl.EnumerateArray())
                        if (p.GetProperty("place").GetInt32() == 1) QueueHaptic(p.GetProperty("playerId").GetInt32(), ServerHaptics.Win, 1f);
                break;
            case "ready":
                if (IntProp(data, "playerId") is { } rid) QueueHaptic(rid, ServerHaptics.Tap, 0.5f);
                break;
            case "weTurn":
                if (IntProp(data, "playerId") is { } tid) QueueHaptic(tid, ServerHaptics.YourTurn, 1f);
                break;
            case "weJumpWindow":
                if (data.TryGetProperty("eligible", out var el))
                    foreach (var e in el.EnumerateArray()) QueueHaptic(e.GetInt32(), ServerHaptics.YourChance, 1f);
                break;
            case "steal":
                if (IntProp(data, "fromPlayerId") is { } from) QueueHaptic(from, ServerHaptics.Stolen, 1f);
                break;
            case "photoRequest":
                BroadcastPhones(new { t = "photoReq", giftId = StrProp(data, "giftId"), forPlayerId = IntProp(data, "forPlayerId"),
                    retake = data.TryGetProperty("retake", out var rt) && rt.ValueKind == JsonValueKind.True });
                break;
            case "settingsChanged":
                BroadcastPhones(new { t = "toast", key = "toast.settingsChanged", args = new { } });
                break;
            // settings pauses: the player whose sheet stops holding the game is told (the sheet stays open)
            case "settingsTimeout":
                if (IntProp(data, "playerId") is { } toId) SendPlayer(toId, new { t = "toast", key = "settings.timeoutToast", args = new { } });
                break;
            case "settingsSkipped":
            {
                string by = IntProp(data, "by") is { } byId && Session.Player(byId)?.Name is { } n ? n : "";
                if (data.TryGetProperty("playerIds", out var ids))
                    foreach (var id in ids.EnumerateArray())
                        SendPlayer(id.GetInt32(), new { t = "toast", key = by.Length > 0 ? "settings.skippedToast" : "settings.hostSkippedToast", args = new { name = by } });
                break;
            }
            case "settingsOpened" when data.TryGetProperty("budgetSpent", out var bs) && bs.ValueKind == JsonValueKind.True:
                if (IntProp(data, "playerId") is { } bsId) SendPlayer(bsId, new { t = "toast", key = "settings.budgetToast", args = new { } });
                break;
        }
    }
}
