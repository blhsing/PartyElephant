using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PartyElephant.Core.Broadcast;

namespace PartyElephant.Game.Commentary;

public enum RenderResult { Stored, Aborted, Failed }

/// <summary>
/// The clip cache side of <see cref="BroadcastClient"/> (plan 4.9): a hit plays from disk without any request, a miss goes to
/// the server as before and its finished stream is written to the cache, and the background prefetch renders clips here too.
/// Live requests are counted so the prefetch can yield to them.
/// </summary>
public partial class BroadcastClient
{
    private int _liveNet;
    private long _liveStarts;
    private double _lastLiveEnd = double.NegativeInfinity;

    /// <summary>Live requests (a line or a sample that missed the cache) using the server right now.</summary>
    public int LiveNetActive => Volatile.Read(ref _liveNet);
    /// <summary>How many live requests have started; a change since the last look means the server was used in between.</summary>
    public long LiveNetStarts => Interlocked.Read(ref _liveStarts);
    /// <summary><see cref="Log.Now"/> when the last live request ended.</summary>
    public double LastLiveNetEnd => _lastLiveEnd;

    /// <summary>The cache first, the server on a miss. Runs on the thread pool; the line's queue and NetDone are the same either way.</summary>
    private async Task FetchOrCacheAsync(Uri uri, SpeechLine line)
    {
        string? key = SpeechCacheService.KeyFor(line);
        if (key is not null)
        {
            try
            {
                if (SpeechCacheService.Cache.TryGet(key, out var clip))
                {
                    var chunker = new PcmChunker();
                    var samples = chunker.Convert(clip.Pcm);
                    line.Rate = clip.Rate;
                    line.RateKnown = true;
                    line.FromCache = true;
                    Interlocked.Add(ref line.QueuedSamples, samples.Length);
                    line.Queue.Enqueue(samples);
                    Interlocked.Increment(ref SpeechCacheService.Hits);
                    line.NetDone = true;
                    Log.Debug("broadcast", $"cache hit {key[..8]} ({clip.Seconds:0.00}s): {line.Text}");
                    return;
                }
            }
            catch (Exception e) { Log.Warn("broadcast", "cache read failed: " + e.GetType().Name + " " + e.Message); }
            Interlocked.Increment(ref SpeechCacheService.Misses);
            line.CacheKey = key;
            line.Capture = new MemoryStream();
            Log.Debug("broadcast", $"cache miss {key[..8]}: {line.Text}");
        }
        Interlocked.Increment(ref _liveStarts);
        Interlocked.Increment(ref _liveNet);
        try { await FetchAsync(uri, line).ConfigureAwait(false); }
        finally
        {
            _lastLiveEnd = Log.Now;
            Interlocked.Decrement(ref _liveNet);
        }
    }

    private static void CaptureChunk(SpeechLine line, byte[] buf, int n)
    {
        if (line.Capture is not { } cap) return;
        if (cap.Length + n > SpeechCacheService.MaxClipBytes) { line.Capture = null; return; }
        cap.Write(buf, 0, n);
    }

    /// <summary>The stream is complete: write it to the cache (a stream that never delivered a tenth of a second is not worth keeping).</summary>
    private static void StoreCapture(SpeechLine line)
    {
        if (line.Capture is not { } cap || line.CacheKey is not { } key) return;
        line.Capture = null;
        if (cap.Length < line.Rate / 10 * 2) return;
        if (SpeechCacheService.Cache.Put(key, cap.GetBuffer().AsSpan(0, (int)cap.Length), line.Rate))
        {
            Interlocked.Increment(ref SpeechCacheService.Stores);
            Log.Debug("broadcast", $"cached {key[..8]} ({cap.Length / 2.0 / line.Rate:0.00}s)");
        }
    }

    private static readonly JsonSerializerOptions BodyOptions = new()
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// Renders one clip in the background for the cache: the same request body as a live line (no seed, no sample flag), the whole
    /// stream read into memory, stored only when it ends by itself. Never throws. Does not change the server state: a failure is
    /// reported to the caller, which decides whether to look at /health.
    /// </summary>
    public async Task<RenderResult> RenderClipAsync(PrefetchItem item, CancellationToken ct)
    {
        var uri = _base;
        if (uri is null) return RenderResult.Failed;
        try
        {
            string json = JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["voice"] = item.VoiceId,
                ["lang"] = item.Lang,
                ["level"] = BroadcastUrl.ServiceLevel(item.Level),
                ["text"] = item.Text,
            }, BodyOptions);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(PrefetchFirstAudioTimeout));
            using var req = new HttpRequestMessage(HttpMethod.Post, new Uri(uri, "speak")) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
            AddKey(req);
            using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) { Log.Info("prefetch", $"HTTP {(int)resp.StatusCode} for {item.Source}"); return RenderResult.Failed; }
            int rate = 24000;
            if (resp.Headers.TryGetValues("X-Sample-Rate", out var rates) && int.TryParse(System.Linq.Enumerable.FirstOrDefault(rates), out int r) && r is >= 8000 and <= 48000) rate = r;
            await using var stream = await resp.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            var ms = new MemoryStream();
            var buf = new byte[16384];
            while (true)
            {
                int n = await stream.ReadAsync(buf, timeout.Token).ConfigureAwait(false);
                if (n <= 0) break;
                if (ms.Length + n > SpeechCacheService.MaxClipBytes) return RenderResult.Failed;
                ms.Write(buf, 0, n);
                timeout.CancelAfter(TimeSpan.FromSeconds(PrefetchStallTimeout));
            }
            if (ms.Length < rate / 10 * 2) return RenderResult.Failed;
            return SpeechCacheService.Cache.Put(item.Key, ms.GetBuffer().AsSpan(0, (int)ms.Length), rate) ? RenderResult.Stored : RenderResult.Failed;
        }
        catch (OperationCanceledException) { return ct.IsCancellationRequested ? RenderResult.Aborted : RenderResult.Failed; }
        catch (Exception e)
        {
            Log.Info("prefetch", "render failed: " + e.GetType().Name + " " + e.Message);
            return RenderResult.Failed;
        }
    }

    // a prefetch request may wait behind other work on a busy server: longer limits than a live line, which is dropped when late
    public const double PrefetchFirstAudioTimeout = 25.0, PrefetchStallTimeout = 10.0;
}
