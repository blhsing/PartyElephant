using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PartyElephant.Core;
using PartyElephant.Server.Persistence;
using SkiaSharp;

namespace PartyElephant.Server.Photos;

/// <summary>Answer of one price lookup: the model's items (kept and dropped: <see cref="GiftPricing.Build"/> re-applies
/// the post-check), or a failure kind ("timeout", "capacity", "auth", "schema", "exec").</summary>
public sealed record PriceLookup(bool Ok, IReadOnlyList<PriceCandidate> Items, string? Kind = null, string? Error = null, string? Log = null)
{
    public static PriceLookup Fail(string kind, string error) => new(false, [], kind, error);
}

/// <summary>Looks up the price of one prepared gift image (docs/GIFT_PRICE_PLAN.md §2).</summary>
public interface IGiftPricer
{
    /// <summary>Cheap start-up check (runtime files, Codex login): null = ready, else a problem key. No model call.</summary>
    string? Check();
    Task<PriceLookup> PriceAsync(string imagePath, string model, string effort, TimeSpan timeout, CancellationToken ct);
}

/// <summary>
/// Runs <c>tools/gift-price/price.mjs</c> with the portable Node, one process per lookup (it spawns <c>codex exec</c>).
/// Installed app: <c>{app}\server\gift-price\node.exe</c> and <c>…\gift-price\tools\gift-price\price.mjs</c> (the repo
/// layout mirrored, codex.exe under <c>…\gift-price\tools\codex-driver\node_modules\…</c>; tools\build.ps1 bundles it).
/// Repo checkout: <c>.local\tools\node-v*-win-x64\node.exe</c> and <c>tools\gift-price\price.mjs</c>, found upward.
/// </summary>
public sealed class NodeGiftPricer(string? node, string? script, string workDir, ILogger log) : IGiftPricer
{
    public const string ProblemNoRuntime = "price.noRuntime";
    public const string ProblemNoCodex = "price.noCodex";
    public const string ProblemNoLogin = "price.noLogin";
    private const string CodexRel = @"tools\codex-driver\node_modules\@openai\codex-win32-x64\vendor\x86_64-pc-windows-msvc\bin\codex.exe";

    public string? Node => node;
    public string? Script => script;

    /// <summary>Finds Node and price.mjs: the bundle beside the server first, then the repo checkout.</summary>
    public static NodeGiftPricer Locate(Hosting.ServerOptions options, string workDir, ILogger log)
    {
        string bundle = Path.Combine(AppContext.BaseDirectory, "gift-price");
        string? node = Path.Combine(bundle, "node.exe"), script = Path.Combine(bundle, "tools", "gift-price", "price.mjs");
        if (!File.Exists(node) || !File.Exists(script))
        {
            script = options.Resolve(Path.Combine("tools", "gift-price", "price.mjs"), directory: false);
            node = options.Resolve(Path.Combine(".local", "tools"), directory: true) is { } tools
                ? Directory.GetDirectories(tools, "node-v*-win-x64").OrderDescending().Select(d => Path.Combine(d, "node.exe")).FirstOrDefault(File.Exists)
                : null;
            // a git worktree has no .local: the main checkout's
            if (node is null && script is not null && Regex.Match(script, @"^(.*)[\\/]\.claude[\\/]worktrees[\\/]") is { Success: true } m)
                node = Directory.Exists(Path.Combine(m.Groups[1].Value, ".local", "tools"))
                    ? Directory.GetDirectories(Path.Combine(m.Groups[1].Value, ".local", "tools"), "node-v*-win-x64").Select(d => Path.Combine(d, "node.exe")).FirstOrDefault(File.Exists)
                    : null;
        }
        return new NodeGiftPricer(node, script, workDir, log);
    }

    /// <summary>codex.exe that price.mjs will use (CODEX_EXE, beside the script's repo root, or the main checkout of a worktree).</summary>
    public string? CodexExe()
    {
        if (Environment.GetEnvironmentVariable("CODEX_EXE") is { Length: > 0 } env && File.Exists(env)) return env;
        if (script is null) return null;
        var root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(script)!, "..", ".."));
        var c = Path.Combine(root, CodexRel);
        if (File.Exists(c)) return c;
        var m = Regex.Match(root, @"^(.*)[\\/]\.claude[\\/]worktrees[\\/][^\\/]+$");
        return m.Success && File.Exists(Path.Combine(m.Groups[1].Value, CodexRel)) ? Path.Combine(m.Groups[1].Value, CodexRel) : null;
    }

    public string? Check()
    {
        if (node is null || script is null || !File.Exists(node) || !File.Exists(script)) return ProblemNoRuntime;
        if (CodexExe() is null) return ProblemNoCodex;
        var home = Environment.GetEnvironmentVariable("CODEX_HOME") is { Length: > 0 } h ? h
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
        return File.Exists(Path.Combine(home, "auth.json")) ? null : ProblemNoLogin;
    }

    public async Task<PriceLookup> PriceAsync(string imagePath, string model, string effort, TimeSpan timeout, CancellationToken ct)
    {
        if (node is null || script is null) return PriceLookup.Fail("exec", ProblemNoRuntime);
        Directory.CreateDirectory(workDir);
        var psi = new ProcessStartInfo(node)
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8, WorkingDirectory = workDir,
        };
        foreach (var a in new[] { script, imagePath, "--model", model, "--effort", effort, "--timeout", ((int)timeout.TotalSeconds).ToString() })
            psi.ArgumentList.Add(a);
        psi.Environment["GIFT_PRICE_WORK"] = workDir;
        if (CodexExe() is { } exe) psi.Environment["CODEX_EXE"] = exe;
        using var p = new Process { StartInfo = psi };
        try { p.Start(); } catch (Exception ex) { return PriceLookup.Fail("exec", ex.Message); }
        try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch (Exception) { }
        var stderr = p.StandardError.ReadToEndAsync(CancellationToken.None);
        var stdout = p.StandardOutput.ReadToEndAsync(CancellationToken.None);
        using var hard = CancellationTokenSource.CreateLinkedTokenSource(ct);
        hard.CancelAfter(timeout + TimeSpan.FromSeconds(15)); // the script times out itself; this is the backstop
        try { await p.WaitForExitAsync(hard.Token); }
        catch (OperationCanceledException)
        {
            try { p.Kill(entireProcessTree: true); } catch (Exception) { } // only the process we started (and its codex child)
            return PriceLookup.Fail(ct.IsCancellationRequested ? "cancelled" : "timeout", "killed");
        }
        string output = await stdout;
        var line = output.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.StartsWith('{'));
        if (line is null)
        {
            var err = await stderr;
            log.LogWarning("gift price: no JSON from price.mjs (exit {Code}): {Err}", p.ExitCode, err.Length > 400 ? err[^400..] : err);
            return PriceLookup.Fail("exec", $"exit {p.ExitCode}");
        }
        return Parse(line);
    }

    /// <summary>Reads price.mjs's one-line JSON answer.</summary>
    public static PriceLookup Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            if (!(r.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True))
                return new PriceLookup(false, [], Str(r, "kind") ?? "exec", Str(r, "error"), json);
            var items = new List<PriceCandidate>();
            foreach (var key in new[] { "items", "dropped" })
                if (r.TryGetProperty(key, out var arr) && arr.ValueKind == JsonValueKind.Array)
                    foreach (var it in arr.EnumerateArray())
                        items.Add(new PriceCandidate(Str(it, "nameZh"), Str(it, "nameEn"), Int(it, "quantity") ?? 1,
                            Int(it, "lowTwd") ?? 0, Int(it, "highTwd") ?? 0,
                            it.TryGetProperty("confidence", out var c) && c.ValueKind == JsonValueKind.Number ? c.GetDouble() : 0));
            return new PriceLookup(true, items, Log: json);
        }
        catch (JsonException ex) { return PriceLookup.Fail("schema", ex.Message); }
    }

    private static string? Str(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static int? Int(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : null;
}

/// <summary>Dev (<c>--fake-prices</c>) and tests: a fixed answer after a delay, no network.</summary>
public sealed class FakeGiftPricer : IGiftPricer
{
    public TimeSpan Delay { get; set; } = TimeSpan.FromSeconds(3);
    public string? Problem { get; set; }
    /// <summary>Answer per call (null = the default 3-item gift).</summary>
    public Func<string, PriceLookup>? Answer { get; set; }
    public int Calls => _calls;
    private int _calls;
    /// <summary>Image paths in call order (tests check the queue order).</summary>
    public List<string> Images { get; } = [];

    public static readonly IReadOnlyList<PriceCandidate> ThreeItems =
    [
        new("馬克杯", "Mug", 1, 350, 590, 0.9),
        new("濾掛咖啡 10 入", "Drip coffee, 10 bags", 1, 199, 299, 0.8),
        new("聖誕襪", "Christmas socks", 2, 120, 120, 0.7),
    ];

    public string? Check() => Problem;

    /// <summary>Tests: when set, every call waits for it before answering.</summary>
    public TaskCompletionSource? Hold { get; set; }
    /// <summary>Most calls seen running at the same time.</summary>
    public int MaxConcurrent => _max;
    private int _now, _max;

    public async Task<PriceLookup> PriceAsync(string imagePath, string model, string effort, TimeSpan timeout, CancellationToken ct)
    {
        Interlocked.Increment(ref _calls);
        int now = Interlocked.Increment(ref _now);
        int seen;
        while (now > (seen = _max) && Interlocked.CompareExchange(ref _max, now, seen) != seen) { }
        lock (Images) Images.Add(imagePath);
        try
        {
            using var to = CancellationTokenSource.CreateLinkedTokenSource(ct);
            to.CancelAfter(timeout);
            try
            {
                if (Hold is { } h) await h.Task.WaitAsync(to.Token);
                await Task.Delay(Delay, to.Token);
            }
            catch (OperationCanceledException) { return ct.IsCancellationRequested ? PriceLookup.Fail("cancelled", "cancelled") : PriceLookup.Fail("timeout", "fake timeout"); }
            return Answer?.Invoke(imagePath) ?? new PriceLookup(true, ThreeItems);
        }
        finally { Interlocked.Decrement(ref _now); }
    }
}

/// <summary>Result of one queued lookup (raised off the game loop; post it to the loop).</summary>
public sealed record PriceJobResult(string GiftId, int Shot, GiftPrice? Price, bool Failed, string? Error, double Milliseconds);

/// <summary>
/// The gift price queue: jobs run in unwrap order, at most <c>concurrency</c> at once, each with a timeout and one retry
/// on capacity or exec errors. A retake cancels the gift's old job. Every image is prepared here (the auto-crop if it
/// appears within 2 s, else a centre 80 % crop of the photo; long side ≤ 1024 px), cached by SHA-256 + model + effort,
/// deleted after the call. Every call is appended to gift-price\live\{gameId}.jsonl in the data folder.
/// </summary>
public sealed class GiftPriceQueue : IDisposable
{
    private sealed record Job(string GiftId, int Shot, string Model, string Effort, string GameId)
    {
        public CancellationTokenSource Cts { get; } = new();
    }

    private readonly IGiftPricer _pricer;
    private readonly PhotoStore _photos;
    private readonly string _root;
    private readonly ILogger _log;
    private readonly LinkedList<Job> _queue = new();
    private readonly List<Job> _running = [];
    private readonly SemaphoreSlim _signal = new(0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Task[] _workers;

    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(90);
    /// <summary>How long to wait for the auto-crop before sending the centre crop.</summary>
    public TimeSpan CropWait { get; init; } = TimeSpan.FromSeconds(2);
    public const int MaxSide = 1024;

    public event Action<PriceJobResult>? Completed;
    public IGiftPricer Pricer => _pricer;
    /// <summary>The host menu's gift price settings, when the configured pricer is in use.</summary>
    public PartyElephant.Core.Broadcast.GiftPriceSettings? Settings => (_pricer as ConfiguredGiftPricer)?.Settings;

    /// <param name="root">Folder for the images, the Codex working folder, the cache and the live log (data\gift-price).</param>
    public GiftPriceQueue(IGiftPricer pricer, PhotoStore photos, string root, ILogger log, int concurrency = 2)
    {
        _pricer = pricer;
        _photos = photos;
        _root = root;
        _log = log;
        _workers = Enumerable.Range(0, Math.Max(1, concurrency)).Select(_ => Task.Run(WorkAsync)).ToArray();
    }

    public string WorkDir => Path.Combine(_root, "work");

    /// <summary>The start-up self-test (cheap: no model call). Null = ready.</summary>
    public string? SelfTest()
    {
        try { return _pricer.Check(); }
        catch (Exception ex) { _log.LogWarning(ex, "gift price self-test failed"); return "price.checkFailed"; }
    }

    /// <summary>Queue a lookup of the gift's current photo take; an older job of the same gift is cancelled.</summary>
    public void Enqueue(string giftId, int shot, string model, string effort, string gameId)
    {
        lock (_queue)
        {
            CancelLocked(giftId);
            _queue.AddLast(new Job(giftId, shot, model, effort, gameId));
        }
        _signal.Release();
    }

    /// <summary>Drop the gift's queued job and abort its running one (retake).</summary>
    public void Cancel(string giftId) { lock (_queue) CancelLocked(giftId); }

    /// <summary>Drop every queued and running job (prices switched off).</summary>
    public void CancelAll()
    {
        lock (_queue)
        {
            foreach (var j in _queue) j.Cts.Cancel();
            _queue.Clear();
            foreach (var j in _running) j.Cts.Cancel();
        }
    }

    /// <summary>Jobs waiting plus running.</summary>
    public int Count { get { lock (_queue) return _queue.Count + _running.Count; } }

    private void CancelLocked(string giftId)
    {
        for (var n = _queue.First; n is not null;)
        {
            var next = n.Next;
            if (n.Value.GiftId == giftId) { n.Value.Cts.Cancel(); _queue.Remove(n); }
            n = next;
        }
        foreach (var j in _running.Where(j => j.GiftId == giftId)) j.Cts.Cancel();
    }

    private async Task WorkAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            try { await _signal.WaitAsync(_stop.Token); } catch (OperationCanceledException) { return; }
            Job? job;
            lock (_queue)
            {
                job = _queue.First?.Value;
                if (job is null) continue;
                _queue.RemoveFirst();
                _running.Add(job);
            }
            PriceJobResult? result = null;
            try { result = await RunAsync(job); }
            catch (Exception ex)
            {
                _log.LogError(ex, "gift price of {Gift} failed", job.GiftId);
                result = new PriceJobResult(job.GiftId, job.Shot, null, true, ex.Message, 0);
            }
            finally { lock (_queue) _running.Remove(job); }
            if (result is not null && !job.Cts.IsCancellationRequested)
                try { Completed?.Invoke(result); } catch (Exception ex) { _log.LogError(ex, "gift price callback failed"); }
        }
    }

    private async Task<PriceJobResult?> RunAsync(Job job)
    {
        var sw = Stopwatch.StartNew();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(job.Cts.Token, _stop.Token);
        var ct = linked.Token;
        var bytes = await PrepareAsync(job.GiftId, ct);
        if (ct.IsCancellationRequested) return null;
        if (bytes is null) return new PriceJobResult(job.GiftId, job.Shot, null, true, "noPhoto", sw.Elapsed.TotalMilliseconds);

        string hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
        string key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{hash}|{job.Model}|{job.Effort}")));
        string cacheFile = Path.Combine(_root, "cache", key + ".json");
        if (ReadCache(cacheFile) is { } cached)
        {
            LogLive(job, new { giftId = job.GiftId, shot = job.Shot, cache = true, ms = 0 });
            return new PriceJobResult(job.GiftId, job.Shot, cached.Price, false, null, sw.Elapsed.TotalMilliseconds);
        }

        Directory.CreateDirectory(Path.Combine(_root, "img"));
        string image = Path.Combine(_root, "img", $"{Guid.NewGuid():N}.jpg");
        PriceLookup r;
        try
        {
            await File.WriteAllBytesAsync(image, bytes, ct);
            r = await _pricer.PriceAsync(image, job.Model, job.Effort, Timeout, ct);
            if (!r.Ok && r.Kind is "capacity" or "exec" && !ct.IsCancellationRequested)
            {
                _log.LogInformation("gift price of {Gift}: {Kind} ({Error}), retrying once", job.GiftId, r.Kind, r.Error);
                LogLive(job, new { giftId = job.GiftId, shot = job.Shot, retry = true, kind = r.Kind, error = r.Error });
                r = await _pricer.PriceAsync(image, job.Model, job.Effort, Timeout, ct);
            }
        }
        catch (OperationCanceledException) { return null; }
        finally { try { File.Delete(image); } catch (Exception) { } }
        if (ct.IsCancellationRequested) return null;

        double ms = sw.Elapsed.TotalMilliseconds;
        LogLive(job, new { giftId = job.GiftId, shot = job.Shot, ms, ok = r.Ok, kind = r.Kind, error = r.Error, answer = r.Log });
        if (!r.Ok)
        {
            _log.LogWarning("gift price of {Gift} failed: {Kind} {Error}", job.GiftId, r.Kind, r.Error);
            return new PriceJobResult(job.GiftId, job.Shot, null, true, r.Kind, ms);
        }
        var price = GiftPricing.Build(r.Items, job.Model);
        WriteCache(cacheFile, new CacheEntry(price));
        _log.LogInformation("gift price of {Gift}: {Items} items, {Low}-{High} in {Ms:F0} ms", job.GiftId, price?.Items.Count ?? 0, price?.TotalLow, price?.TotalHigh, ms);
        return new PriceJobResult(job.GiftId, job.Shot, price, false, null, ms);
    }

    private sealed record CacheEntry(GiftPrice? Price);

    private CacheEntry? ReadCache(string file)
    {
        try { return File.Exists(file) ? JsonSerializer.Deserialize<CacheEntry>(File.ReadAllText(file), CoreJson.Options) : null; }
        catch (Exception) { return null; }
    }

    private void WriteCache(string file, CacheEntry e)
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file, JsonSerializer.Serialize(e, CoreJson.Options)); }
        catch (Exception ex) { _log.LogWarning(ex, "gift price cache write failed"); }
    }

    private void LogLive(Job job, object entry)
    {
        try
        {
            if (!DataStore.IsSafeId(job.GameId)) return;
            var dir = Path.Combine(_root, "live");
            Directory.CreateDirectory(dir);
            var line = JsonSerializer.Serialize(new { at = DateTimeOffset.Now, model = job.Model, effort = job.Effort, entry }, CoreJson.Options);
            lock (_stop) File.AppendAllText(Path.Combine(dir, job.GameId + ".jsonl"), line + "\n");
        }
        catch (Exception ex) { _log.LogDebug(ex, "gift price live log failed"); }
    }

    /// <summary>The image sent: the auto-crop when it appears within <see cref="CropWait"/>, else a centre 80 % crop of
    /// the full photo; long side ≤ 1024 px, JPEG.</summary>
    private async Task<byte[]?> PrepareAsync(string giftId, CancellationToken ct)
    {
        var until = DateTime.UtcNow + CropWait;
        while (!File.Exists(_photos.CropPath(giftId)) && DateTime.UtcNow < until && !ct.IsCancellationRequested)
            try { await Task.Delay(100, ct); } catch (OperationCanceledException) { return null; }
        byte[]? src = null;
        bool crop = false;
        try { if (File.Exists(_photos.CropPath(giftId))) { src = await File.ReadAllBytesAsync(_photos.CropPath(giftId), ct); crop = true; } }
        catch (IOException) { }
        src ??= _photos.ReadOriginal(giftId);
        if (src is null) return null;
        return Shrink(src, crop ? 1.0 : 0.8);
    }

    /// <summary>Centre part (<paramref name="keep"/> of each side) scaled to ≤ <see cref="MaxSide"/> px, JPEG 85.</summary>
    public static byte[]? Shrink(byte[] jpeg, double keep)
    {
        using var bmp = SKBitmap.Decode(jpeg);
        if (bmp is null) return null;
        int cw = Math.Max(1, (int)(bmp.Width * keep)), ch = Math.Max(1, (int)(bmp.Height * keep));
        int cx = (bmp.Width - cw) / 2, cy = (bmp.Height - ch) / 2;
        double s = Math.Min(1.0, (double)MaxSide / Math.Max(cw, ch));
        int w = Math.Max(1, (int)Math.Round(cw * s)), h = Math.Max(1, (int)Math.Round(ch * s));
        using var surface = SKSurface.Create(new SKImageInfo(w, h));
        using var paint = new SKPaint();
        using var img = SKImage.FromBitmap(bmp);
        surface.Canvas.DrawImage(img, new SKRect(cx, cy, cx + cw, cy + ch), new SKRect(0, 0, w, h), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
        using var snap = surface.Snapshot();
        using var data = snap.Encode(SKEncodedImageFormat.Jpeg, 85);
        return data.ToArray();
    }

    public void Dispose()
    {
        CancelAll();
        _stop.Cancel();
        try { Task.WaitAll(_workers, TimeSpan.FromSeconds(2)); } catch (Exception) { }
    }
}
