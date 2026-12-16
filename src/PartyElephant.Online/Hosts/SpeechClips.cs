using System.Collections.Concurrent;

namespace PartyElephant.Online.Hosts;

/// <summary>
/// Gets a line's clip: from the disk cache when it was rendered before, otherwise rendered by the speech service, encoded to
/// Opus and cached. The same clip asked for twice while it renders is rendered once. Live lines (the hosts are about to say
/// them) and prefetch (rendered ahead in the background, one at a time so the shared GPU stays free for the party laptop) have
/// separate limits. After repeated failures the service is left alone for a while: live lines then only use the cache.
/// </summary>
public sealed class SpeechClips : IDisposable
{
    public const int LiveConcurrency = 2;
    public const double FailBackoffSeconds = 30;
    public const int FailuresBeforeBackoff = 3;
    public const int MaxPrefetchQueue = 4000;

    private readonly OnlineClipCache _cache;
    private readonly ISpeechRenderer _renderer;
    private readonly Func<double> _clock;
    private readonly SemaphoreSlim _live = new(LiveConcurrency), _prefetchGate = new(1);
    private readonly ConcurrentDictionary<string, Task<ClipRef?>> _inFlight = new(StringComparer.Ordinal);
    private readonly object _qLock = new();
    private readonly PriorityQueue<SpeechJob, double> _queue = new();
    private readonly HashSet<string> _queued = new(StringComparer.Ordinal);
    private readonly CancellationTokenSource _stop = new();
    private int _failures;
    private double _backoffUntil = double.NegativeInfinity;
    private bool _pumping;

    public SpeechClips(OnlineClipCache cache, ISpeechRenderer renderer, Func<double>? clock = null)
    {
        _cache = cache;
        _renderer = renderer;
        _clock = clock ?? (() => Environment.TickCount64 / 1000.0);
    }

    public OnlineClipCache Cache => _cache;

    /// <summary>Lines rendered by the service (live and prefetch) and failures, for the health view.</summary>
    public int Rendered => _rendered;
    public int Failed => _failed;
    private int _rendered, _failed;

    /// <summary>False while the service is being left alone after failures.</summary>
    public bool ServiceUsable => _clock() >= _backoffUntil;

    /// <summary>True after the last render succeeded; null before any was tried.</summary>
    public bool? LastOk { get; private set; }

    /// <summary>Prefetch on or off (the admin's voice switch; nothing is sent to the service while off).</summary>
    public bool PrefetchEnabled { get; set; } = true;

    public int PrefetchWaiting { get { lock (_qLock) return _queue.Count; } }

    public ClipRef? TryCached(string key) => _cache.TryGet(key);

    /// <summary>The clip of a line: cached, or rendered now. Null when the service failed or is backed off.</summary>
    public Task<ClipRef?> GetAsync(SpeechJob job) => GetAsync(job, live: true);

    private Task<ClipRef?> GetAsync(SpeechJob job, bool live)
    {
        if (_cache.TryGet(job.Key) is { } hit) return Task.FromResult<ClipRef?>(hit);
        if (!ServiceUsable) return Task.FromResult<ClipRef?>(null);
        return _inFlight.GetOrAdd(job.Key, _ => RenderAsync(job, live));
    }

    private async Task<ClipRef?> RenderAsync(SpeechJob job, bool live)
    {
        await Task.Yield();     // never run the render inside GetOrAdd
        var gate = live ? _live : _prefetchGate;
        try
        {
            await gate.WaitAsync(_stop.Token).ConfigureAwait(false);
            try
            {
                if (_cache.TryGet(job.Key) is { } hit) return hit;
                if (!ServiceUsable) return null;
                var speech = await _renderer.RenderAsync(job, _stop.Token).ConfigureAwait(false);
                if (speech is null) { Fail(); return null; }
                byte[] ogg = await Task.Run(() => OggOpus.Encode(speech.Pcm, speech.Rate, SerialOf(job.Key))).ConfigureAwait(false);
                int ms = (int)Math.Round(speech.Pcm.Length / 2.0 / speech.Rate * 1000);
                var clip = _cache.Put(job.Key, ogg, ms);
                Interlocked.Increment(ref _rendered);
                Interlocked.Exchange(ref _failures, 0);
                LastOk = true;
                return clip;
            }
            finally { gate.Release(); }
        }
        catch (OperationCanceledException) { return null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            Fail();
            return null;
        }
        finally { _inFlight.TryRemove(job.Key, out _); }
    }

    /// <summary>Called after each failed render with the failure count so far (the service logs the first and every 50th).</summary>
    public Action<int>? OnFailure { get; set; }

    private void Fail()
    {
        int n = Interlocked.Increment(ref _failed);
        LastOk = false;
        try { OnFailure?.Invoke(n); } catch (Exception) { /* logging never breaks rendering */ }
        if (Interlocked.Increment(ref _failures) >= FailuresBeforeBackoff)
        {
            _backoffUntil = _clock() + FailBackoffSeconds;
            Interlocked.Exchange(ref _failures, 0);
        }
    }

    /// <summary>The service answered a health check: the back-off ends early.</summary>
    public void ServiceBack() { _backoffUntil = double.NegativeInfinity; Interlocked.Exchange(ref _failures, 0); }

    private static int SerialOf(string key) => Convert.ToInt32(key[..7], 16);

    /// <summary>Asks for clips to be rendered ahead (highest priority first); cached or queued ones are skipped.</summary>
    public void Prefetch(IEnumerable<(SpeechJob Job, double Priority)> jobs)
    {
        lock (_qLock)
        {
            foreach (var (job, pri) in jobs)
            {
                if (_queue.Count >= MaxPrefetchQueue) break;
                if (_queued.Contains(job.Key) || _cache.Contains(job.Key)) continue;
                _queued.Add(job.Key);
                _queue.Enqueue(job, -pri);
            }
            if (_pumping || _queue.Count == 0) return;
            _pumping = true;
        }
        _ = Task.Run(PumpAsync);
    }

    /// <summary>Forget everything waiting to be prefetched (the roster or the game changed, or voice was switched off).</summary>
    public void ClearPrefetch()
    {
        lock (_qLock) { _queue.Clear(); _queued.Clear(); }
    }

    private async Task PumpAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            SpeechJob job;
            lock (_qLock)
            {
                if (!PrefetchEnabled || !_queue.TryDequeue(out job!, out _)) { _pumping = false; return; }
                _queued.Remove(job.Key);
            }
            if (!ServiceUsable)
            {
                // wait out the back-off, then go on (the job goes back to the front)
                lock (_qLock) { _queued.Add(job.Key); _queue.Enqueue(job, double.MinValue); }
                try { await Task.Delay(TimeSpan.FromSeconds(5), _stop.Token).ConfigureAwait(false); } catch (OperationCanceledException) { break; }
                continue;
            }
            await GetAsync(job, live: false).ConfigureAwait(false);
        }
        lock (_qLock) _pumping = false;
    }

    public void Dispose()
    {
        _stop.Cancel();     // not disposed: renders still running observe the token
    }
}
