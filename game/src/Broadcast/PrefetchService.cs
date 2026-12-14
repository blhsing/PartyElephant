using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using PartyElephant.Core;
using PartyElephant.Core.Broadcast;

namespace PartyElephant.Game.Commentary;

/// <summary>
/// Renders the likely lines of the party ahead of time (plan 4.9): the <see cref="PrefetchPlanner"/> works out which
/// (host voice, level, text) clips the selected minigame and the party moments are likely to need for the players in the room,
/// the <see cref="PrefetchScheduler"/> hands them out (at most two requests, never while a live line needs the server), and
/// each finished stream lands in the <see cref="SpeechCacheService"/> where <see cref="BroadcastClient"/> finds it.
/// <list type="bullet">
/// <item>Replanned (after a short pause, so typing a name does not render every prefix) when the roster, the game, the
/// language, the party setup or the host voices change: clips already cached are skipped, so a rename or a late joiner costs
/// only the new name's clips and a restart resumes where it stopped.</item>
/// <item>Cancelled, with the plan forgotten, when commentary is off, the server is not connected, or there is no voice catalogue.</item>
/// <item>A live line that misses the cache aborts what is in flight; the prefetch resumes 1.5 s after the last live request.</item>
/// </list>
/// Nothing here runs on the game thread except bookkeeping; the requests are on the thread pool.
/// </summary>
public partial class PrefetchService : Node
{
    public const double ReplanDelay = 0.4;
    /// <summary>Renders a party may start (plan 4.9: at most 600 clips per party); clips already in the cache are free.</summary>
    public const int PartyBudget = PrefetchPlanner.DefaultMaxClips;

    private readonly PrefetchScheduler _sched = new();
    private readonly Dictionary<string, CancellationTokenSource> _inflight = new();
    private BroadcastClient _client = null!;
    private PrefetchInput? _wanted;
    private string _wantedKey = "", _planKey = "";
    private double _replanAt = double.PositiveInfinity;
    private long _liveStartsSeen;
    private int _consecutiveFailures;
    private string _party = "";
    private bool _enabled;
    private PrefetchPlan _plan = PrefetchPlan.Empty;
    private int _lastReady = -1, _lastTotal = -1;
    private bool _lastPaused;

    // test hooks (all speak on the sample slot, so the director's own lines do not cut them): --prefetch-say-at=S[,S] speaks a planned clip
    // that is cached (a hit), else the first planned one; --prefetch-live-at=S[,S] speaks an unplanned line, the same one for each pair of times
    // (the first time is a miss that gets cached, the second a hit);
    // --prefetch-clear-at=S empties the cache, --prefetch-log-at=S logs the counters
    private readonly List<double> _sayAt = new(Args.SecondsList("prefetch-say-at"));
    private readonly List<double> _liveAt = new(Args.SecondsList("prefetch-live-at"));
    private readonly List<double> _clearAt = new(Args.SecondsList("prefetch-clear-at"));
    private readonly List<double> _logAt = new(Args.SecondsList("prefetch-log-at"));
    private int _liveSeq;

    public int Ready => _sched.Ready;
    public int Total => _sched.Total;
    public int InFlight => _sched.InFlight;
    /// <summary>A plan exists and is not finished: the status line "N of M clips ready" is shown.</summary>
    public bool Prefetching => _enabled && _sched.Total > 0 && !_sched.Finished;
    /// <summary>A plan exists (finished or not).</summary>
    public bool HasPlan => _enabled && _sched.Total > 0;
    /// <summary>Rendering is held back for live speech.</summary>
    public bool Yielding => Prefetching && _sched.Yielding(Log.Now);
    /// <summary>The status line changed (ready count, total, plan appeared or went away). Main thread.</summary>
    public event Action? Changed;
    public PrefetchPlan Plan => _plan;

    public void Init(BroadcastClient client)
    {
        _client = client;
        ProcessMode = ProcessModeEnum.Always;
    }

    /// <summary>
    /// What the party looks like now. Cheap to call on every session update; only a change of the wanted set starts a replan.
    /// </summary>
    public void OnSession(SessionView s, HostVoice? pbp, HostVoice? col, string lang, PartySetup setup)
    {
        var cat = BroadcastData.Voices;
        _enabled = cat is not null && pbp is not null && col is not null && s.Settings.CommentaryOn && _client.BaseUri is not null;   // demo games too
        if (!_enabled || cat is null || pbp is null || col is null) { _wanted = null; _wantedKey = ""; return; }

        var names = s.Players.Where(p => !p.Left && !p.Hidden).Select(p => p.Name).ToList();
        if (s.GameId != _party) { _party = s.GameId; _sched.SetBudget(PartyBudget); }
        var (game, later) = GamesToPlan(s);
        int? days = FactsSheet.DaysToChristmas(DateTimeOffset.Now);
        string key = string.Join("\u001e", lang, game ?? "", pbp.Id, col.Id, cat.Version, days?.ToString() ?? "", setup.City, setup.Group, setup.GroupSpelling, string.Join("\u001f", later), string.Join("\u001f", names));
        if (key == _wantedKey) return;
        _wantedKey = key;
        _wanted = new PrefetchInput(cat, pbp, col, lang, game, game is null ? null : I18n.T($"mg.{game}.name"), names, setup, days, LaterGames: later);
        _replanAt = Log.Now + ReplanDelay;
    }

    /// <summary>
    /// The game the next round will be (the one being played or counted down, else the next of the party's order) and the games
    /// after it. In the lobby nothing is selected yet: no game, and the chosen set as the later games.
    /// </summary>
    private static (string? Game, List<string> Later) GamesToPlan(SessionView s)
    {
        var order = s.MinigameOrder;
        string? game = null;
        int at = -1;
        if (s.Phase is Phase.Countdown or Phase.Playing && s.Minigame is { } playing) { game = playing.Id; at = order.Count == 0 ? -1 : Math.Clamp(s.Round - 1, 0, order.Count - 1); }
        else if (order.Count > 0 && s.RoundsPlayed < order.Count) { at = s.RoundsPlayed; game = order[at]; }
        else if (s.Minigame is { } m) game = m.Id;
        var later = at >= 0 ? order.Skip(at + 1).ToList() : s.Settings.Minigames.ToList();
        if (order.Count == 0 && game is null) later = s.Settings.Minigames.ToList();
        return (game, later.Where(g => g != game).Distinct().ToList());
    }

    public override void _Process(double delta)
    {
        TestHooks();
        double now = Log.Now;
        bool up = _enabled && _client.State == SpeechServerState.Connected;
        if (!up)
        {
            if (_sched.Total > 0 || _inflight.Count > 0) Cancel(_enabled ? "server not connected" : "commentary off or no voices");
            _planKey = "";
            if (_enabled && _client.State == SpeechServerState.Unknown) { /* the first /health answer re-enables */ }
            return;
        }
        if (_wanted is not null && (_planKey != _wantedKey) && now >= _replanAt) Replan();

        Pump(now);
    }

    /// <summary>Starts what may start now. Called every frame and whenever a render ends, so the pace does not depend on the frame rate.</summary>
    private void Pump(double now)
    {
        if (_sched.Total == 0 || !_enabled || _client.State != SpeechServerState.Connected) return;
        // yield: any live request that started since the last look, or is still running
        long starts = _client.LiveNetStarts;
        bool live = _client.LiveNetActive > 0 || starts != _liveStartsSeen;
        _liveStartsSeen = starts;
        _sched.SetLive(live, now);
        if (_sched.ShouldAbort) AbortInFlight("live speech");

        while (_sched.Next(now) is { } item) Start(item);
        Report();
    }

    private void Replan()
    {
        if (_wanted is not { } input) return;
        _planKey = _wantedKey;
        _plan = PrefetchPlanner.Plan(input);
        var cache = SpeechCacheService.Cache;
        var unwanted = _sched.SetPlan(_plan, cache.Contains);
        foreach (var k in unwanted) CancelRequest(k);
        Log.Info("prefetch", $"plan {input.GameId ?? "(party)"} x {input.Names.Count} players: {_plan.Items.Count} clips ({_plan.CutByCap} over the cap), "
            + $"{_sched.Ready} ready, about {_plan.EstimatedBytes / 1048576.0:0.0} MB; cache {cache.Count} clips {cache.TotalBytes / 1048576.0:0.0} MB");
        Report(force: true);
    }

    private void Start(PrefetchItem item)
    {
        var cts = new CancellationTokenSource();
        _inflight[item.Key] = cts;
        Log.Debug("prefetch", $"render {item.Level} {item.Source}: {item.Text} ({_inflight.Count} in flight)");
        _ = RenderAsync(item, cts);
    }

    private async Task RenderAsync(PrefetchItem item, CancellationTokenSource cts)
    {
        var result = await Task.Run(() => _client.RenderClipAsync(item, cts.Token));
        _inflight.Remove(item.Key);
        double now = Log.Now;
        bool ok = result == RenderResult.Stored;
        _sched.Completed(item.Key, ok, result == RenderResult.Aborted, now);
        cts.Dispose();
        if (ok) _consecutiveFailures = 0;
        else if (result == RenderResult.Failed && ++_consecutiveFailures >= 3)
        {
            _consecutiveFailures = 0;
            _ = _client.CheckHealthAsync();       // the server may be gone: the state change cancels the whole prefetch
        }
        Pump(Log.Now);
        Report();
    }

    private void CancelRequest(string key)
    {
        if (_inflight.Remove(key, out var cts)) { try { cts.Cancel(); } catch (ObjectDisposedException) { } }
    }

    private void AbortInFlight(string why)
    {
        if (_inflight.Count == 0) return;
        Log.Debug("prefetch", $"yielding to {why}: cancelling {_inflight.Count} request(s)");
        foreach (var cts in _inflight.Values) { try { cts.Cancel(); } catch (ObjectDisposedException) { } }
    }

    private void Cancel(string why)
    {
        Log.Info("prefetch", $"cancelled ({why}); {_sched.Ready} of {_sched.Total} were ready");
        foreach (var k in _sched.Clear()) CancelRequest(k);
        AbortInFlight(why);
        _plan = PrefetchPlan.Empty;
        _planKey = "";
        Report(force: true);
    }

    private void Report(bool force = false)
    {
        bool paused = Yielding;
        if (!force && _lastReady == _sched.Ready && _lastTotal == _sched.Total && _lastPaused == paused) return;
        if (_lastReady != _sched.Ready && _sched.Total > 0 && (_sched.Ready % 25 == 0 || _sched.Finished))
            Log.Info("prefetch", $"{_sched.Ready} of {_sched.Total} clips ready{(_sched.Skipped > 0 ? $" ({_sched.Skipped} skipped)" : "")}");
        _lastReady = _sched.Ready; _lastTotal = _sched.Total; _lastPaused = paused;
        Changed?.Invoke();
    }

    // ------------------------------------------------------------------ test hooks

    private void TestHooks()
    {
        double now = Log.Now;
        if (_sayAt.Count > 0 && now >= _sayAt[0])
        {
            _sayAt.RemoveAt(0);
            // a clip that is in the cache (a hit), else the first planned one (a miss, cached when it ends)
            var item = _plan.Items.FirstOrDefault(i => SpeechCacheService.Cache.Contains(i.Key)) ?? _plan.Items.FirstOrDefault();
            if (item is null) { Log.Info("test", "--prefetch-say-at: nothing planned"); }
            else SpeakForTest(item.Seat, item.VoiceId, item.Lang, item.Level, item.Text, SpeechCacheService.Cache.Contains(item.Key) ? "hit expected" : "miss expected");
        }
        if (_liveAt.Count > 0 && now >= _liveAt[0])
        {
            _liveAt.RemoveAt(0);
            var item = _plan.Items.FirstOrDefault();
            string voice = item?.VoiceId ?? BroadcastData.Voices?.DefaultPlayByPlay ?? "";
            int n = _liveSeq++;
            SpeakForTest(HostSeat.PlayByPlay, voice, item?.Lang ?? "zh", Delivery.Lively, $"PFTEST {n / 2 + 1} 測試用的新句子！", n % 2 == 0 ? "unplanned line, miss expected" : "the same unplanned line again, hit expected");
        }
        if (_clearAt.Count > 0 && now >= _clearAt[0])
        {
            _clearAt.RemoveAt(0);
            SpeechCacheService.Cache.Clear();
            Log.Info("test", "--prefetch-clear-at: cache cleared; replanning");
            _planKey = "";        // plan again from an empty cache
            _replanAt = now;
            _sched.Clear();
            foreach (var cts in _inflight.Values) { try { cts.Cancel(); } catch (ObjectDisposedException) { } }
        }
        if (_logAt.Count > 0 && now >= _logAt[0])
        {
            _logAt.RemoveAt(0);
            var c = SpeechCacheService.Cache;
            Log.Info("test", $"cache {c.Count} clips {c.TotalBytes / 1048576.0:0.00} MB; hits {SpeechCacheService.Hits} misses {SpeechCacheService.Misses} stores {SpeechCacheService.Stores}; prefetch {_sched.Ready} of {_sched.Total}, in flight {_sched.InFlight}");
        }
    }

    private void SpeakForTest(HostSeat seat, string voice, string lang, Delivery level, string text, string what)
    {
        var line = _client.Speak(SpeechSlot.Sample, voice, lang, level, text);
        double t0 = Log.Now;
        Log.Info("test", $"speak ({what}): {text}");
        line.Started += l => Log.Info("test", $"  started after {(Log.Now - t0) * 1000:0} ms, fromCache={l.FromCache}");
        line.Ended += l => Log.Info("test", $"  ended {l.Status} audio={l.AudioSeconds:0.00}s fromCache={l.FromCache}");
    }
}
