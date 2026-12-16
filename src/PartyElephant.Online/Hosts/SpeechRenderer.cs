using System.Text;
using System.Text.Json;
using PartyElephant.Core.Broadcast;

namespace PartyElephant.Online.Hosts;

/// <summary>One line for the speech service: exactly what goes to <c>/speak</c>, and its clip id.</summary>
/// <param name="Lang">Service language ("zh" or "en").</param>
public sealed record SpeechJob(string Key, string VoiceId, Delivery Level, string Lang, string Text);

/// <summary>Raw speech: 16-bit little-endian mono PCM at <paramref name="Rate"/> Hz.</summary>
public sealed record RenderedSpeech(byte[] Pcm, int Rate);

/// <summary>Turns a line into audio (the Qwen3-TTS service in production, a fake in the tests).</summary>
public interface ISpeechRenderer
{
    /// <summary>The whole line's audio, or null when the service failed (never throws for a service error).</summary>
    Task<RenderedSpeech?> RenderAsync(SpeechJob job, CancellationToken ct);

    /// <summary><c>GET /health</c>: true when the service answers.</summary>
    Task<bool> HealthAsync(CancellationToken ct);
}

/// <summary>
/// The broadcast speech service (tools/broadcast-service/service.py) reached directly from aiservices:
/// <c>POST {base}/speak {voice, lang, level, text}</c> with the header <c>X-PE-Key</c>, answered with streamed raw PCM s16le mono
/// (sample rate in <c>X-Sample-Rate</c>, 24000 by default). The key is never logged.
/// </summary>
public sealed class HttpSpeechRenderer(HttpClient http, Uri baseUri, string? key, TimeSpan? timeout = null) : ISpeechRenderer
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);
    private static readonly JsonSerializerOptions Json = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private readonly Uri _base = baseUri.AbsoluteUri.EndsWith('/') ? baseUri : new Uri(baseUri.AbsoluteUri + "/");

    public async Task<RenderedSpeech?> RenderAsync(SpeechJob job, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout ?? DefaultTimeout);
        string body = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["voice"] = job.VoiceId, ["lang"] = job.Lang, ["level"] = job.Level.ToString().ToLowerInvariant(), ["text"] = job.Text,
        }, Json);
        using var req = new HttpRequestMessage(HttpMethod.Post, new Uri(_base, "speak")) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        if (!string.IsNullOrEmpty(key)) req.Headers.TryAddWithoutValidation("X-PE-Key", key);
        try
        {
            using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return null;
            int rate = resp.Headers.TryGetValues("X-Sample-Rate", out var v) && int.TryParse(v.FirstOrDefault(), out int r) && r is >= 8000 and <= 48000 ? r : 24000;
            var pcm = await resp.Content.ReadAsByteArrayAsync(cts.Token).ConfigureAwait(false);
            if (pcm.Length < 2) return null;
            if (pcm.Length % 2 == 1) pcm = pcm[..^1];
            return new RenderedSpeech(pcm, rate);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return null; }    // our own time-out
        catch (HttpRequestException) { return null; }
        catch (IOException) { return null; }
    }

    public async Task<bool> HealthAsync(CancellationToken ct)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(3));
            using var req = new HttpRequestMessage(HttpMethod.Get, new Uri(_base, "health"));
            using var resp = await http.SendAsync(req, cts.Token).ConfigureAwait(false);
            return resp.IsSuccessStatusCode;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException) { return false; }
    }
}
