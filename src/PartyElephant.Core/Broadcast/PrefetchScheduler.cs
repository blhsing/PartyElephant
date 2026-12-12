namespace PartyElephant.Core.Broadcast;

/// <summary>
/// Decides when the background renders of a <see cref="PrefetchPlan"/> may start (plan 4.9). Pure logic on a caller-kept
/// clock, no I/O: the game asks <see cref="Next"/> every frame and reports each request's end with <see cref="Completed"/>.
/// <list type="bullet">
/// <item><b>At most <see cref="MaxConcurrent"/> requests</b> in flight, and <see cref="MinStartGap"/> seconds between starts.</item>
/// <item><b>Yields to live speech</b>: while a live line needs the server (<see cref="SetLive"/>) nothing starts, and
/// <see cref="ShouldAbort"/> says to cancel what is in flight; nothing starts again until <see cref="LiveCooldown"/> seconds
/// after the last live request ended (the next live line usually follows within a second or two).</item>
/// <item><b>Resumable</b>: a new plan keeps what is already ready (cached) and what is in flight; items cancelled by us go
/// back in the queue; a cancelled-and-restarted prefetch never re-renders a ready clip.</item>
/// <item><b>Budget</b>: <see cref="SetBudget"/> bounds how many renders may start (the party's share, plan 4.9); when it is used up
/// the scheduler counts as finished.</item>
/// <item><b>Failures</b>: an item that fails twice is skipped for this plan; every failure delays the next start (2, 4 ... 30 s).</item>
/// </list>
/// </summary>
public sealed class PrefetchScheduler
{
    public const int MaxConcurrent = 2;
    public const double MinStartGap = 0.25, LiveCooldown = 1.5, MaxBackoff = 30;
    public const int MaxAttempts = 2;

    private List<PrefetchItem> _plan = [];
    private readonly HashSet<string> _ready = [];
    private readonly HashSet<string> _inFlight = [];
    private readonly Dictionary<string, int> _attempts = [];
    private double _lastStart = double.NegativeInfinity, _liveFreeAt = double.NegativeInfinity, _backoffUntil = double.NegativeInfinity;
    private int _consecutiveFailures;
    private bool _live;
    private int _budget = int.MaxValue;

    /// <summary>How many renders may still start (int.MaxValue = no limit).</summary>
    public int BudgetLeft => _budget;
    /// <summary>Sets how many more renders may start; call when a party begins.</summary>
    public void SetBudget(int starts) => _budget = starts;

    /// <summary>Clips in the plan.</summary>
    public int Total => _plan.Count;
    /// <summary>Clips of the plan that are ready (cached).</summary>
    public int Ready => _ready.Count;
    public int InFlight => _inFlight.Count;
    /// <summary>Items skipped because they failed <see cref="MaxAttempts"/> times.</summary>
    public int Skipped => _plan.Count(i => !_ready.Contains(i.Key) && _attempts.GetValueOrDefault(i.Key) >= MaxAttempts);
    /// <summary>Nothing left to render (everything is ready or skipped) and nothing in flight.</summary>
    public bool Finished => _inFlight.Count == 0 && (_budget <= 0 || _plan.All(i => _ready.Contains(i.Key) || _attempts.GetValueOrDefault(i.Key) >= MaxAttempts));
    public IReadOnlyCollection<string> InFlightKeys => _inFlight;

    /// <summary>
    /// Replaces the plan (the roster or the game changed): ready clips stay ready, requests in flight for items still planned
    /// keep running, failure counts of kept items are kept. <paramref name="isReady"/> asks the cache.
    /// Returns the keys in flight that are no longer wanted (the caller cancels them).
    /// </summary>
    public IReadOnlyList<string> SetPlan(PrefetchPlan plan, Func<string, bool> isReady)
    {
        _plan = plan.Items.ToList();
        var keys = _plan.Select(i => i.Key).ToHashSet();
        _ready.Clear();
        foreach (var i in _plan) if (isReady(i.Key)) _ready.Add(i.Key);
        foreach (var k in _attempts.Keys.Where(k => !keys.Contains(k)).ToList()) _attempts.Remove(k);
        var unwanted = _inFlight.Where(k => !keys.Contains(k)).ToList();
        foreach (var k in unwanted) _inFlight.Remove(k);
        return unwanted;
    }

    /// <summary>Forget the plan (commentary off, server gone, voices changed). Returns the keys in flight to cancel.</summary>
    public IReadOnlyList<string> Clear()
    {
        var inflight = _inFlight.ToList();
        _plan = [];
        _ready.Clear(); _inFlight.Clear(); _attempts.Clear();
        _consecutiveFailures = 0; _backoffUntil = double.NegativeInfinity;
        return inflight;
    }

    /// <summary>Call every frame: is a live line using (or about to use) the server right now?</summary>
    public void SetLive(bool active, double now)
    {
        if (_live && !active) _liveFreeAt = now + LiveCooldown;
        _live = active;
        if (active) _liveFreeAt = double.PositiveInfinity;
    }

    /// <summary>True while in-flight prefetch requests should be cancelled so a live line gets the whole server.</summary>
    public bool ShouldAbort => _live && _inFlight.Count > 0;

    public bool Yielding(double now) => _live || now < _liveFreeAt;

    /// <summary>The next item to render now, or null (nothing left, at the concurrency cap, throttled, yielding or backing off). The item counts as in flight.</summary>
    public PrefetchItem? Next(double now)
    {
        if (_budget <= 0) return null;
        if (_inFlight.Count >= MaxConcurrent || Yielding(now) || now < _backoffUntil || now - _lastStart < MinStartGap) return null;
        foreach (var i in _plan)
        {
            if (_ready.Contains(i.Key) || _inFlight.Contains(i.Key) || _attempts.GetValueOrDefault(i.Key) >= MaxAttempts) continue;
            _inFlight.Add(i.Key);
            _lastStart = now;
            if (_budget != int.MaxValue) _budget--;
            return i;
        }
        return null;
    }

    /// <summary>
    /// A request ended. <paramref name="ok"/>: the clip is stored. <paramref name="aborted"/>: we cancelled it (live speech,
    /// plan change); that is not a failure and the item stays queued.
    /// </summary>
    public void Completed(string key, bool ok, bool aborted, double now)
    {
        if (!_inFlight.Remove(key)) return;
        if (ok) { _ready.Add(key); _consecutiveFailures = 0; return; }
        if (aborted) { if (_budget != int.MaxValue) _budget++; return; }       // we cancelled it: it does not count against the budget
        _attempts[key] = _attempts.GetValueOrDefault(key) + 1;
        _consecutiveFailures++;
        _backoffUntil = now + Math.Min(MaxBackoff, 2 * Math.Pow(2, Math.Min(_consecutiveFailures, 5) - 1));
    }

    /// <summary>The cache lost a clip (evicted or corrupted): it is wanted again.</summary>
    public void Lost(string key) => _ready.Remove(key);
}
