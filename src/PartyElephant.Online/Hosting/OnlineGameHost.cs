using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Options;
using PartyElephant.Core;
using PartyElephant.Online.Store;

using SessionOptions = PartyElephant.Core.SessionOptions;

namespace PartyElephant.Online.Hosting;

/// <summary>
/// The online game (docs/ONLINE_SERVICE_PLAN.md item 1): one perpetual <see cref="Session"/> on a 60 Hz fixed-step loop thread,
/// with the party server's tick and publish logic (src/PartyElephant.Server/Game/GameHost.cs) minus photos, hotspot, the display
/// socket and DPAPI. Phones and TV views connect through <see cref="Transport.OnlineSocket"/>; finished rounds and rotations go
/// to the <see cref="PlayerStore"/> (people only). All session access happens on the loop thread; everything else posts to it.
/// </summary>
public sealed partial class OnlineGameHost : BackgroundService, IHostsBridgeContext
{
    private readonly OnlineOptions _options;
    private readonly OnlineDataStore _data;
    private readonly PlayerStore _store;
    private readonly IHostsBridge _hosts;
    private readonly ILogger _log;
    private readonly SessionOptions _sessionOptions;

    private readonly ConcurrentQueue<Action> _actions = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Channel<Action> _storeQueue = Channel.CreateUnbounded<Action>(new UnboundedChannelOptions { SingleReader = true });

    private long _lastRevisionPublished = -1;
    private long _lastPhonePushMs = -1000, _lastAutosaveMs = -1000, _lastTvSessionMs = -1000, _lastTvFrameMs = -1000, _lastTvViewsMs = -1000;
    private Phase _lastAutosavePhase = (Phase)(-1);
    private bool _phonesDirty, _autosaveDirty, _tvDirty;
    private int _autosaveRunning;
    private volatile bool _shuttingDown;

    /// <summary>The session. Loop thread only (or tests driving <see cref="Step"/>).</summary>
    public Session Session { get; private set; }
    public OnlineSettings Settings { get; private set; }
    public DateTimeOffset StartedAt { get; } = DateTimeOffset.UtcNow;

    public OnlineGameHost(IOptions<OnlineOptions> options, OnlineDataStore data, PlayerStore store, IHostsBridge hosts,
        ILogger<OnlineGameHost> log, IHostApplicationLifetime? lifetime = null)
    {
        _options = options.Value;
        _data = data;
        _store = store;
        _hosts = hosts;
        _log = log;
        var avatarIds = AvatarCatalog.LoadIds(_options.ResolveAvatarCatalog());
        var known = new SessionOptions().KnownMinigames();
        Settings = (_data.LoadOnlineSettings() ?? new OnlineSettings()).Normalized(known, new SessionOptions().MaxPlayers);
        _sessionOptions = new SessionOptions { AvatarIds = () => avatarIds, Perpetual = Settings.ToPerpetual() };
        Session = CreateInitialSession();
        HookSession(Session);
        _hosts.Attach(this);
        _hosts.Configure(Settings.HostsSettings());
        lifetime?.ApplicationStopping.Register(() => CloseAllConnections("shutdown"));
        _ = Task.Run(StoreWorker);
    }

    // ------------------------------------------------------------------ startup

    private Session CreateInitialSession()
    {
        var settings = _data.LoadSettings() ?? new GameSettings();
        Session? s = null;
        if (!_options.Fresh && _data.ReadAutosave() is { } json)
        {
            try
            {
                s = Session.FromJson(json, _sessionOptions);
                _log.LogInformation("Restored the online session {GameId} at {Phase}", s.State.GameId, s.Phase);
            }
            catch (Exception ex) { _log.LogWarning(ex, "autosave.json unreadable; starting fresh"); }
        }
        s ??= new Session(settings, _sessionOptions, _options.Seed);
        if (s.Settings.RallyLaps != Settings.RallyLaps) s.ChangeSettings(s.Settings with { RallyLaps = Settings.RallyLaps });
        _data.SaveSettings(s.Settings);
        return s;
    }

    private void HookSession(Session s)
    {
        s.RoundFinished += OnRoundFinished;
        s.RotationFinished += OnRotationFinished;
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.RunLoop) return Task.CompletedTask;
        var tcs = new TaskCompletionSource();
        var thread = new Thread(() =>
        {
            try { RunLoop(stoppingToken); tcs.TrySetResult(); }
            catch (Exception ex) { _log.LogCritical(ex, "Game loop crashed"); tcs.TrySetException(ex); }
        })
        { IsBackground = true, Name = "online-game-loop", Priority = ThreadPriority.AboveNormal };
        thread.Start();
        return tcs.Task;
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        if (!_shuttingDown) CloseAllConnections("shutdown");
        await base.StopAsync(cancellationToken);
        try { _data.WriteAutosave(Session.ToJson("autosave")); } catch (Exception ex) { _log.LogWarning(ex, "final autosave failed"); }
        _storeQueue.Writer.TryComplete();
    }

    // ------------------------------------------------------------------ loop

    /// <summary>Queue work for the loop thread. Thread-safe. <paramref name="urgent"/> false (a phone's input): the loop is not
    /// woken for it while it ticks, as the input is only read by the next tick anyway (a phone sends up to 60 a second); an idle
    /// loop is always woken.</summary>
    public void Post(Action action, bool urgent = true)
    {
        _actions.Enqueue(action);
        Interlocked.MemoryBarrier();   // pairs with RunLoop: either it sees this action before it sleeps, or this sees it idle
        if (urgent || _idle) _wake.Set();
    }

    void IHostsBridgeContext.Post(Action<Session> action) => Post(() => action(Session));

    /// <summary>Run <paramref name="query"/> on the loop thread and wait for its result (HTTP endpoints).</summary>
    public Task<T> Query<T>(Func<Session, T> query, CancellationToken ct = default)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Post(() =>
        {
            try { tcs.TrySetResult(query(Session)); }
            catch (Exception ex) { tcs.TrySetException(ex); }
        });
        return tcs.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);
    }

    /// <summary>Housekeeping period of the idle loop (the hosts' posted work, a missed wake-up); any posted action wakes it at once.</summary>
    public const int IdleWakeMs = 250;

    private volatile bool _idle;
    private long _loopTicks, _loopWakes;

    /// <summary>The loop is asleep: a perpetual game idling in the lobby with no human online (<see cref="CanIdle"/>).</summary>
    public bool Idle => _idle;

    /// <summary>Fixed steps run so far (the loop thread and <see cref="Step"/>).</summary>
    public long TickCount => Interlocked.Read(ref _loopTicks);

    /// <summary>The loop over its last 5 s window (admin health, /api/online/loop): ticks and wake-ups per second, the share of the
    /// window it slept idle, and the CPU the loop thread used (ms per second; null where the OS does not tell).</summary>
    public sealed record LoopStatsView(bool Idle, double TicksPerSec, double WakesPerSec, double IdleShare, double? CpuMsPerSec, bool HighResTimer);

    public LoopStatsView LoopStats { get; private set; } = new(false, 0, 0, 0, null, false);

    private long _statsAtMs, _statsTicks, _statsWakes, _idleMs, _idleSinceMs = -1;
    private double? _statsCpuMs;

    private void UpdateLoopStats(bool highRes)
    {
        long now = NowMs;
        if (_idle && _idleSinceMs < 0) _idleSinceMs = now;
        else if (!_idle && _idleSinceMs >= 0) { _idleMs += now - _idleSinceMs; _idleSinceMs = -1; }
        if (now - _statsAtMs < 5000) return;
        if (_idleSinceMs >= 0) { _idleMs += now - _idleSinceMs; _idleSinceMs = now; }
        double secs = (now - _statsAtMs) / 1000.0;
        long ticks = TickCount;
        double? cpu = LoopTimer.CurrentThreadCpuMs();
        LoopStats = new LoopStatsView(_idle, Math.Round((ticks - _statsTicks) / secs, 1), Math.Round((_loopWakes - _statsWakes) / secs, 1),
            Math.Round(Math.Min(1, _idleMs / 1000.0 / secs), 3), cpu is { } c && _statsCpuMs is { } c0 ? Math.Round((c - c0) / secs, 2) : null, highRes);
        _statsAtMs = now; _statsTicks = ticks; _statsWakes = _loopWakes; _statsCpuMs = cpu; _idleMs = 0;
    }

    /// <summary>
    /// Nothing for the loop to do until someone arrives: a perpetual game in its idle lobby (no human online, so no rotation; the
    /// perpetual tick does nothing there, see Session.TickPerpetual) with no posted work. Bots never play alone: a rotation idles by
    /// itself <see cref="PerpetualOptions.IdleGraceSeconds"/> after the last human left (the loop keeps ticking until then), and
    /// TV watchers alone do not start one. A hello, a watch, an admin change or a query is a posted action and wakes the loop.
    /// </summary>
    private bool CanIdle() => Session.IsPerpetual && Session.Phase == Phase.Lobby && Session.HumansOnline == 0;

    private void RunLoop(CancellationToken ct)
    {
        using var timer = new LoopTimer(_wake);
        _log.LogInformation("Game loop started ({Timer} timer)", timer.HighResolution ? "high-resolution" : "millisecond");
        long period = Stopwatch.Frequency / SessionOptions.TickRate;
        long next = Stopwatch.GetTimestamp();
        while (!ct.IsCancellationRequested)
        {
            DrainActions();
            UpdateLoopStats(timer.HighResolution);
            if (CanIdle())
            {
                _idle = true;
                Interlocked.MemoryBarrier();   // pairs with Post: an action queued before this point is seen below
                if (_actions.IsEmpty)
                {
                    Publish(false, force: true);    // what the drained actions changed (phone states, the TV session, the autosave)
                    HostsTick(NowMs);              // the hosts' posted work (they are in their idle phase: nothing is said)
                    _loopWakes++;
                    timer.WaitMs(IdleWakeMs);
                }
                next = Stopwatch.GetTimestamp();   // someone arriving: the first tick runs at once (no catch-up for the sleep)
                continue;                          // run what was posted (or woke the loop) first, then look again
            }
            _idle = false;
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
            _loopWakes++;
            timer.WaitUntil(next);
        }
        _idle = false;
    }

    /// <summary>Synchronous drive for tests (with <see cref="OnlineOptions.RunLoop"/> off): run queued actions, then
    /// <paramref name="ticks"/> fixed steps, then publish.</summary>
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

    // tick timing for the admin health view
    private double _tickMsSum, _tickMsMax;
    private int _tickCount;
    private long _tickWindowStartMs;
    public (double AvgMs, double MaxMs) TickStats { get; private set; }

    private void TickOnce()
    {
        long t0 = Stopwatch.GetTimestamp();
        Interlocked.Increment(ref _loopTicks);
        try { Session.Tick(); }
        catch (Exception ex) { _log.LogError(ex, "Session tick failed"); }
        CollectFeedback();
        double ms = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
        _tickMsSum += ms; _tickCount++;
        if (ms > _tickMsMax) _tickMsMax = ms;
        if (NowMs - _tickWindowStartMs >= 5000)
        {
            TickStats = (_tickMsSum / Math.Max(1, _tickCount), _tickMsMax);
            _tickMsSum = 0; _tickMsMax = 0; _tickCount = 0; _tickWindowStartMs = NowMs;
        }
    }

    private long NowMs => _clock.ElapsedMilliseconds;

    private void Publish(bool ticked, bool force = false)
    {
        long now = NowMs;
        if (Session.TakeFinalFrame() is { } ff && _tvCount > 0)
            BroadcastTv(new { t = "tv", kind = "frame", game = ff.MinigameId, k = ff.Tick, practice = ff.Practice, final = true, data = ff.Data });
        foreach (var e in Session.DrainEvents()) HandleEvent(e);

        if (Session.Revision != _lastRevisionPublished)
        {
            _lastRevisionPublished = Session.Revision;
            _phonesDirty = _autosaveDirty = _tvDirty = true;
        }
        if (_phonesDirty && (force || now - _lastPhonePushMs >= 100))
        {
            _phonesDirty = false;
            _lastPhonePushMs = now;
            PushPhoneStates();
        }
        if (_autosaveDirty && (force || now - _lastAutosaveMs >= 2000 || Session.Phase != _lastAutosavePhase))
        {
            _autosaveDirty = false;
            _lastAutosaveMs = now;
            _lastAutosavePhase = Session.Phase;
            Autosave();
        }
        if (_tvCount > 0)
        {
            if (_tvDirty && (force || now - _lastTvSessionMs >= 100))
            {
                _tvDirty = false;
                _lastTvSessionMs = now;
                PushTvSession();
            }
            if (ticked && (force || now - _lastTvFrameMs >= TvFrameMs) && Session.CurrentFrame() is { } f)
            {
                _lastTvFrameMs = now;
                BroadcastTv(new { t = "tv", kind = "frame", game = f.MinigameId, k = f.Tick, practice = f.Practice, data = f.Data });
            }
            if (ticked && (force || now - _lastTvViewsMs >= TvViewsMs))
            {
                _lastTvViewsMs = now;
                PushTvViews(now);
            }
        }
        FlushFeedback(now, force);
        FlushViews(now, force);
        if (ticked) HostsTick(now);
    }

    private void HostsTick(long now)
    {
        try { _hosts.OnTick(Session, now); }
        catch (Exception ex) { _log.LogWarning(ex, "hosts tick failed"); }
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

    // ------------------------------------------------------------------ events

    private void HandleEvent(SessionEvent e)
    {
        JsonElement data = e.Data is null ? default : JsonSerializer.SerializeToElement(e.Data, CoreJson.Options);
        try { HandleEventForPhones(e.Name, data); }
        catch (Exception ex) { _log.LogError(ex, "event {Name} handling failed", e.Name); }
        if (_tvCount > 0) BroadcastTv(new { t = "tv", kind = "event", name = e.Name, data = e.Data });
        try { _hosts.OnEvent(e, Session); }
        catch (Exception ex) { _log.LogWarning(ex, "hosts event {Name} failed", e.Name); }

        switch (e.Name)
        {
            case "settingsChanged":
                var settings = Session.Settings;
                StoreWork(() => _data.SaveSettings(settings));
                break;
            case "phase" when Session.Phase == Phase.Pick:
                ApplyPickPrefs();
                break;
        }
    }

    // ------------------------------------------------------------------ the player store (people only)

    /// <summary>Store work runs on one background worker, in order (never on the loop thread).</summary>
    private void StoreWork(Action a) => _storeQueue.Writer.TryWrite(a);

    private async Task StoreWorker()
    {
        await foreach (var a in _storeQueue.Reader.ReadAllAsync())
        {
            try { a(); }
            catch (Exception ex) { _log.LogError(ex, "player store write failed"); }
        }
    }

    /// <summary>Waits until the store work queued so far is done (tests, shutdown).</summary>
    public Task FlushStoreAsync()
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_storeQueue.Writer.TryWrite(() => tcs.TrySetResult())) tcs.TrySetResult();
        return tcs.Task;
    }

    private void OnRoundFinished(RoundRecord r)
    {
        try { _hosts.OnRoundFinished(r, Session); }
        catch (Exception ex) { _log.LogWarning(ex, "hosts round failed"); }
        RecordRound(r);
    }

    private void RecordRound(RoundRecord r)
    {
        var people = r.Participants.Where(p => !p.IsBot && !p.Filler)
            .Select(p => PlayerStore.EmployeeIdOfKey(p.PlayerKey) is { } id ? new RoundEntry(id, p.Place, p.Points) : null)
            .Where(x => x is not null).Select(x => x!).ToList();
        if (people.Count == 0) return;
        string gameId = string.IsNullOrEmpty(r.GameId) ? Session.State.GameId : r.GameId;
        int field = r.Participants.Count, index = r.Index, rotation = r.Rotation;
        string mg = r.MinigameId;
        var at = r.FinishedAt == default ? DateTimeOffset.UtcNow : r.FinishedAt;
        StoreWork(() => _store.RecordRound("online", gameId, index, rotation, mg, field, at, people));
    }

    private void OnRotationFinished(RotationRecord r)
    {
        try { _hosts.OnRotationFinished(r, Session); }
        catch (Exception ex) { _log.LogWarning(ex, "hosts rotation failed"); }
        RecordRotation(r);
    }

    private void RecordRotation(RotationRecord r)
    {
        var people = r.Ranking.Where(p => !p.IsBot && !p.Filler)
            .Select(p => PlayerStore.EmployeeIdOfKey(p.PlayerKey) is { } id ? new RotationEntry(id, p.Place, p.Points, p.RoundsPlayed) : null)
            .Where(x => x is not null).Select(x => x!).ToList();
        if (people.Count == 0) return;
        StoreWork(() => _store.RecordRotation(r.GameId, r.Rotation, r.StartedAt, r.FinishedAt, r.Minigames, r.Ranking.Count, people));
    }

    // ------------------------------------------------------------------ admin

    /// <summary>Apply new admin settings (any thread): saved, then given to the session on the loop thread.</summary>
    public async Task<OnlineSettings> ApplySettingsAsync(OnlineSettings requested)
    {
        var s = requested.Normalized(_sessionOptions.KnownMinigames(), _sessionOptions.MaxPlayers);
        _data.SaveOnlineSettings(s);
        await Query(session =>
        {
            Settings = s;
            session.SetPerpetual(s.ToPerpetual());
            if (session.Settings.RallyLaps != s.RallyLaps) session.ChangeSettings(session.Settings with { RallyLaps = s.RallyLaps });
            return true;
        });
        _hosts.Configure(s.HostsSettings());
        return s;
    }

    /// <summary>Ban or unban an employee: stored, removed from the game now, their connections closed.</summary>
    public async Task BanAsync(string employeeId, bool on)
    {
        _store.SetBanned(employeeId, on);
        string key = "tmc:" + employeeId;
        await Query(s =>
        {
            if (on)
            {
                if (s.FindByKey(key) is { } p) s.Kick(p.Id);
                foreach (var c in _conns.Values.Where(c => c.Identity?.EmployeeId == employeeId).ToList())
                {
                    Reject(c, RejectReason.Kicked);
                    CloseConn(c, "banned");
                }
            }
            else
            {
                foreach (var rec in s.State.KickedList.Where(k => k.Keys.Contains(key)).ToList()) s.Unkick(rec.Id);
                if (s.State.BannedKeys.Remove(key)) { /* a key banned without a record */ }
            }
            return true;
        });
    }

    // ------------------------------------------------------------------ shutdown

    /// <summary>Closes every connection now (any thread). New ones are refused afterwards.</summary>
    public void CloseAllConnections(string reason)
    {
        _shuttingDown = true;
        foreach (var l in _links.Values) { try { l.Close(reason); } catch (Exception) { } }
    }
}
