using System.Text.Json;

namespace PartyElephant.Core.Broadcast;

public enum ResearchState { Idle, Running, Ready, Failed }

/// <summary>
/// What the party-setup UI shows: <see cref="UpdatedAt"/> is when the live sheet in use was fetched (null while only the shipped
/// evergreen trivia is in use), <see cref="Failure"/> why the last run gave nothing. Never holds a provider's text.
/// </summary>
public sealed record ResearchStatus(ResearchState State, ResearchFailure Failure, ModelFailure Model, DateTimeOffset? UpdatedAt, int Facts, int Candidates, double CostUsd, long Millis, bool FromCache)
{
    public static ResearchStatus Initial { get; } = new(ResearchState.Idle, ResearchFailure.None, ModelFailure.None, null, 0, 0, 0, 0, false);
}

/// <summary>
/// The verified live sheets of this computer, kept in <c>research.json</c> in the data folder (one entry per language and city, newest
/// few kept). It holds only the city, the facts, their sources and the times: no player, no group, no key. A file that cannot be read
/// is treated as empty.
/// </summary>
public sealed class ResearchCache(string path)
{
    public const int MaxEntries = 4;
    private sealed record Entry(string Lang, string City, DateTimeOffset UpdatedAt, DateTimeOffset ExpiresAt, List<ResearchFact> Facts);
    private sealed record FileBody(int Version, List<Entry> Entries);

    private static readonly JsonSerializerOptions Written = new(CoreJson.Indented) { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public string Path { get; } = path;

    private List<Entry> Read()
    {
        try
        {
            if (!File.Exists(Path)) return [];
            return JsonSerializer.Deserialize<FileBody>(File.ReadAllText(Path), CoreJson.Options)?.Entries ?? [];
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return []; }
    }

    public ResearchSheet? Load(string lang, string city)
    {
        var e = Read().FirstOrDefault(x => x.Lang == lang && string.Equals(x.City, city, StringComparison.Ordinal));
        if (e is null || e.Facts is not { Count: > 0 }) return null;
        return new ResearchSheet(e.Lang, e.City, SheetOrigin.Live, e.Facts, e.UpdatedAt, e.ExpiresAt);
    }

    public void Save(ResearchSheet sheet)
    {
        if (sheet.City is null || !sheet.IsLive) return;
        try
        {
            var entries = Read().Where(x => !(x.Lang == sheet.Lang && x.City == sheet.City)).ToList();
            entries.Add(new Entry(sheet.Lang, sheet.City, sheet.UpdatedAt, sheet.ExpiresAt, sheet.Facts.ToList()));
            entries = entries.OrderByDescending(x => x.UpdatedAt).Take(MaxEntries).ToList();
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path))!);
            var tmp = Path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(new FileBody(1, entries), Written));
            File.Move(tmp, Path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }       // a cache that cannot be written is only a missed saving
    }
}

/// <summary>
/// Runs layer C in the background and holds its sheet (plan 4.4 and 4.7 item 5). <see cref="Sheet"/> is always cheap and never waits:
/// the live sheet of the language and city when there is one that has not expired (from memory or the cache file), else the
/// evergreen-only sheet. <see cref="RefreshAsync"/> does the work (search, verification, cache) on a worker thread of the caller's
/// choosing; only one runs at a time, a long party reuses the cache until it expires, and after a failure it is not retried by itself for
/// ten minutes. Nothing runs unless the commentary switch is on, the research slot is ready and the host set a city.
/// </summary>
public sealed class ResearchService(string cachePath, Func<DateTimeOffset>? clock = null)
{
    public static readonly TimeSpan RetryAfterFailure = TimeSpan.FromMinutes(10);
    private readonly Func<DateTimeOffset> _now = clock ?? (() => DateTimeOffset.Now);
    private readonly ResearchCache _cache = new(cachePath);
    private readonly object _gate = new();
    private ResearchSheet? _live;
    private ResearchStatus _status = ResearchStatus.Initial;
    private Task<ResearchStatus>? _running;
    private DateTimeOffset _retryAt = DateTimeOffset.MinValue;
    private int _lastRunFlag;

    public ResearchCache Cache => _cache;
    public ResearchStatus Status { get { lock (_gate) return _status; } }
    /// <summary>Raised on every status change (from any thread).</summary>
    public event Action? Changed;
    /// <summary>How many requests were sent to a model so far (for the test and the smoke run: at most two per research run).</summary>
    public int RunsStarted => Volatile.Read(ref _lastRunFlag);

    /// <summary>The sheet to use now: live and fresh for this language and city, else evergreen only.</summary>
    public ResearchSheet Sheet(string lang, PartySetup setup)
    {
        lang = lang == "en" ? "en" : "zh-TW";
        var now = _now();
        lock (_gate)
        {
            if (Matches(_live, lang, setup) && !_live!.Expired(now)) return _live;
            if (setup.City is { } city && _cache.Load(lang, city) is { } cached && !cached.Expired(now) && !cached.Facts.Any(f => StaleDate.IsStale(f.SourceDate, now)))
            {
                _live = cached;
                return cached;
            }
        }
        return ResearchSheet.EvergreenOnly(lang, setup.City, now);
    }

    private static bool Matches(ResearchSheet? s, string lang, PartySetup setup) =>
        s is { IsLive: true } && s.Lang == lang && string.Equals(s.City, setup.City, StringComparison.Ordinal);

    /// <summary>
    /// True when a background run should start now: commentary on, a research slot ready, a city set, not a demo, nothing running, no fresh
    /// sheet, and not inside the pause after a failure.
    /// </summary>
    public bool Due(bool commentaryOn, bool slotReady, string lang, PartySetup setup, bool demo = false)
    {
        if (!commentaryOn || !slotReady || demo || setup.City is null) return false;
        var now = _now();
        lock (_gate)
        {
            if (_running is { IsCompleted: false } || now < _retryAt) return false;
        }
        return !Sheet(lang, setup).IsLive;
    }

    public ResearchStatus StatusFor(string lang, PartySetup setup)
    {
        var sheet = Sheet(lang, setup);
        lock (_gate)
        {
            // the sheet in use decides what the UI shows as "last updated", whatever run produced it
            return _status with { UpdatedAt = sheet.IsLive ? sheet.UpdatedAt : null, Facts = sheet.Facts.Count, FromCache = sheet.IsLive && _status.State != ResearchState.Running && _status.UpdatedAt != sheet.UpdatedAt };
        }
    }

    /// <summary>
    /// One research run in the background. <paramref name="model"/> null (slot off or incomplete) does nothing. With <paramref name="force"/> the
    /// cache and the failure pause are ignored (the host's "Refresh research" button). A run already going is joined, not repeated.
    /// </summary>
    public Task<ResearchStatus> RefreshAsync(ISearchModel? model, string lang, PartySetup setup, IReadOnlyCollection<string> playerNames, bool force, CancellationToken ct)
    {
        lang = lang == "en" ? "en" : "zh-TW";
        lock (_gate)
        {
            if (_running is { IsCompleted: false } r) return r;
            if (model is null || setup.City is null)
            {
                SetStatus(_status with { State = ResearchState.Idle, Failure = model is null ? ResearchFailure.NoModel : ResearchFailure.NoCity });
                return Task.FromResult(_status);
            }
            var now = _now();
            if (!force)
            {
                if (now < _retryAt) return Task.FromResult(_status);
                if (Sheet(lang, setup).IsLive) { SetStatus(_status with { State = ResearchState.Ready, Failure = ResearchFailure.None }); return Task.FromResult(_status); }
            }
            SetStatus(_status with { State = ResearchState.Running, Failure = ResearchFailure.None, Model = ModelFailure.None });
            return _running = Task.Run(() => RunAsync(model, lang, setup, playerNames.ToList(), ct), CancellationToken.None);
        }
    }

    private async Task<ResearchStatus> RunAsync(ISearchModel model, string lang, PartySetup setup, List<string> names, CancellationToken ct)
    {
        Interlocked.Increment(ref _lastRunFlag);
        ResearchRun run;
        try { run = await ResearchPipeline.RunAsync(model, lang, setup, _now(), names, ct).ConfigureAwait(false); }
        catch (Exception e) when (e is not OutOfMemoryException) { run = new ResearchRun(null, ResearchFailure.Model, ModelFailure.Network, 0, 0, 0, 0, 0); }
        lock (_gate)
        {
            if (run.Sheet is { } sheet)
            {
                _live = sheet;
                _cache.Save(sheet);
                _retryAt = DateTimeOffset.MinValue;
                SetStatus(new ResearchStatus(ResearchState.Ready, ResearchFailure.None, ModelFailure.None, sheet.UpdatedAt, sheet.Facts.Count, run.Candidates, run.CostUsd, run.Millis, false));
            }
            else
            {
                _retryAt = _now() + RetryAfterFailure;
                SetStatus(new ResearchStatus(ResearchState.Failed, run.Failure, run.Model, _status.UpdatedAt, _status.Facts, run.Candidates, run.CostUsd, run.Millis, false));
            }
            return _status;
        }
    }

    private void SetStatus(ResearchStatus s)
    {
        _status = s;
        // the event fires after the lock is released by the caller's frame: handlers must be quick and must not call back into the lock
        ThreadPool.QueueUserWorkItem(_ => Changed?.Invoke());
    }

    /// <summary>The host changed the city or language: a live sheet of another city is no longer in use (the cache keeps it for later).</summary>
    public void Forget()
    {
        lock (_gate) { _live = null; _retryAt = DateTimeOffset.MinValue; }
    }
}
