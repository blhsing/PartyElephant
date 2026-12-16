namespace PartyElephant.Server.Online;

/// <summary>
/// TMC mode: round results waiting for <c>POST /api/online/host/results</c>, one JSON file each in <c>online-outbox\</c> of the data folder, so
/// nothing is lost to a dropped uplink or a restart. A background worker sends them oldest first; a failure waits (5 s doubling to 5 min) and
/// tries again; a body the service refuses for good goes to <c>online-outbox\rejected\</c>. Never runs on the game loop. With nothing queued
/// (TMC mode off) no worker is started.
/// </summary>
public sealed class OnlineOutbox : IDisposable
{
    private readonly string _dir;
    private readonly Func<IOnlineHostApi?> _api;
    private readonly ILogger _log;
    private readonly SemaphoreSlim _signal = new(0);
    private readonly SemaphoreSlim _sending = new(1, 1);
    private readonly CancellationTokenSource _stop = new();
    private Task? _worker;
    private readonly object _gate = new();
    private int _failures;

    public static readonly TimeSpan MinBackoff = TimeSpan.FromSeconds(5), MaxBackoff = TimeSpan.FromMinutes(5);

    public string Dir => _dir;
    public string RejectedDir => Path.Combine(_dir, "rejected");
    /// <summary>The last upload problem ("unreachable", "rejected"), null after a success.</summary>
    public string? LastError { get; private set; }

    public OnlineOutbox(string dataDir, Func<IOnlineHostApi?> api, ILogger log)
    {
        _dir = Path.Combine(dataDir, "online-outbox");
        _api = api;
        _log = log;
    }

    public int Pending
    {
        get { try { return Directory.Exists(_dir) ? Directory.EnumerateFiles(_dir, "*.json").Count() : 0; } catch (Exception) { return 0; } }
    }

    /// <summary>Queues a body (any thread; the file is written off the caller's thread) and wakes the worker. <paramref name="id"/>: a safe file
    /// name, the same for the same round (a re-recorded round replaces its waiting body).</summary>
    public Task Enqueue(string id, string json) => Task.Run(() =>
    {
        try
        {
            Directory.CreateDirectory(_dir);
            var name = $"{DateTimeOffset.UtcNow:yyyyMMddHHmmssfff}-{Safe(id)}.json";
            foreach (var old in Directory.EnumerateFiles(_dir, "*-" + Safe(id) + ".json").ToList()) TryDelete(old);
            var path = Path.Combine(_dir, name);
            File.WriteAllText(path + ".tmp", json);
            File.Move(path + ".tmp", path, overwrite: true);
        }
        catch (Exception ex) { _log.LogWarning(ex, "online results not queued"); return; }
        if (!EnsureWorker()) _signal.Release();   // a worker just started sends it anyway
    });

    /// <summary>Starts the worker when something is waiting from an earlier run.</summary>
    public void StartIfPending()
    {
        if (Pending > 0) EnsureWorker();
    }

    /// <summary>Starts the worker; true when it was started now.</summary>
    private bool EnsureWorker()
    {
        lock (_gate)
        {
            if (_worker is not null || _stop.IsCancellationRequested) return false;
            _worker = Task.Run(() => RunAsync(_stop.Token));
            return true;
        }
    }

    private async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            bool allSent;
            try { allSent = await SendPendingAsync(ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { _log.LogWarning(ex, "online results upload failed"); allSent = false; }
            try
            {
                if (allSent) { _failures = 0; await _signal.WaitAsync(ct).ConfigureAwait(false); }
                else
                {
                    var wait = TimeSpan.FromTicks(Math.Min(MaxBackoff.Ticks, MinBackoff.Ticks << Math.Min(_failures, 10)));
                    _failures++;
                    await _signal.WaitAsync(wait, ct).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) { return; }
        }
    }

    /// <summary>Sends everything waiting, oldest first; stops at the first one to retry. True when nothing is left to retry.</summary>
    public async Task<bool> SendPendingAsync(CancellationToken ct = default)
    {
        await _sending.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!Directory.Exists(_dir)) return true;
            foreach (var file in Directory.EnumerateFiles(_dir, "*.json").OrderBy(f => f, StringComparer.Ordinal).ToList())
            {
                string json;
                try { json = await File.ReadAllTextAsync(file, ct).ConfigureAwait(false); }
                catch (IOException) { continue; }
                var api = _api();
                if (api is null) { LastError = "notConfigured"; return false; }
                var status = await api.UploadResultsAsync(json, ct).ConfigureAwait(false);
                if (status == OnlineUploadStatus.Retry) { LastError = "unreachable"; return false; }
                if (status == OnlineUploadStatus.Drop)
                {
                    LastError = "rejected";
                    try { Directory.CreateDirectory(RejectedDir); File.Move(file, Path.Combine(RejectedDir, Path.GetFileName(file)), overwrite: true); }
                    catch (IOException) { TryDelete(file); }
                    _log.LogWarning("online results refused by the service: {File}", Path.GetFileName(file));
                    continue;
                }
                TryDelete(file);
                LastError = null;
            }
            return true;
        }
        finally { _sending.Release(); }
    }

    private static string Safe(string id) =>
        new(id.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '_').Take(80).ToArray());

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _signal.Release();
    }
}
