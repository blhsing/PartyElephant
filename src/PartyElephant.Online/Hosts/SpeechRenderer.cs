using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PartyElephant.Core.Broadcast;

namespace PartyElephant.Online.Hosts;

/// <summary>One line for the speech service, and its clip id.</summary>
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

    /// <summary>True when this renderer can speak in that voice (the clone route needs its reference clips).</summary>
    bool HasVoice(string voiceId) => true;

    /// <summary>Why the last render failed (e.g. "HTTP 401", "timeout", "no reference clip"; never the key), null after a success.</summary>
    string? LastError => null;
}

/// <summary>
/// The shared voice-cloning route of the Qwen3-TTS service (VoiceService README, "共用介面"), reached directly from aiservices:
/// <c>POST {base}/v1/audio/speech</c> with <c>Authorization: Bearer {Tts:Key}</c> (the Party Elephant Online caller key; it does not
/// open <c>/speak</c>) and the vLLM-Omni body <c>{input, language, ref_audio, ref_text, response_format, seed, stream}</c>. The
/// reference clip and its transcript are the host voice's shipped ones (<see cref="ReferenceClips"/>). Text goes as written
/// (Traditional Chinese included: the service converts it with tw2s for the model). The answer is a WAV (24 kHz mono 16-bit);
/// a raw PCM body is accepted too. The key is never logged.
/// </summary>
public sealed class HttpSpeechRenderer(HttpClient http, Uri baseUri, string? key, ReferenceClips refs, TimeSpan? timeout = null) : ISpeechRenderer
{
    public const string SpeechPath = "v1/audio/speech";
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);
    private static readonly JsonSerializerOptions Json = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private readonly Uri _base = baseUri.AbsoluteUri.EndsWith('/') ? baseUri : new Uri(baseUri.AbsoluteUri + "/");

    public bool HasVoice(string voiceId) => refs.HasVoice(voiceId);

    /// <summary>The request body for a line (null when its voice has no reference clip at that language and level).</summary>
    public string? Body(SpeechJob job)
    {
        string level = job.Level.ToString().ToLowerInvariant();
        if (refs.Get(job.VoiceId, job.Lang, level) is not { } r) return null;
        return JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["input"] = job.Text,
            ["language"] = job.Lang == "en" ? "English" : "Chinese",
            ["ref_audio"] = r.DataUrl,
            ["ref_text"] = r.Text,
            ["response_format"] = "wav",
            ["seed"] = Seed(job.VoiceId, job.Lang, level, job.Text),
            ["stream"] = false,
        }, Json);
    }

    /// <summary>The same reproducible seed <c>/speak</c> used: the same line renders the same way.</summary>
    public static int Seed(string voice, string lang, string level, string text) =>
        (int)(Convert.ToUInt32(Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes($"{voice}|{lang}|{level}|{text}")))[..8], 16) & 0x7FFFFFFF);

    public string? LastError { get; private set; }

    public async Task<RenderedSpeech?> RenderAsync(SpeechJob job, CancellationToken ct)
    {
        if (Body(job) is not { } body) { LastError = $"no reference clip for {job.VoiceId}/{job.Lang}/{job.Level}"; return null; }
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout ?? DefaultTimeout);
        using var req = new HttpRequestMessage(HttpMethod.Post, new Uri(_base, SpeechPath)) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        if (!string.IsNullOrEmpty(key)) req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + key);
        try
        {
            using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) { LastError = $"HTTP {(int)resp.StatusCode}{(string.IsNullOrEmpty(key) ? " (no key)" : "")}"; return null; }
            int rate = resp.Headers.TryGetValues("X-Audio-Sample-Rate", out var v) && int.TryParse(v.FirstOrDefault(), out int r) && r is >= 8000 and <= 48000 ? r : 24000;
            var data = await resp.Content.ReadAsByteArrayAsync(cts.Token).ConfigureAwait(false);
            var speech = Decode(data, rate);
            LastError = speech is null ? $"undecodable answer ({resp.Content.Headers.ContentType?.MediaType ?? "no type"}, {data.Length} bytes)" : null;
            return speech;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { LastError = "timeout"; return null; }    // our own time-out
        catch (HttpRequestException e) { LastError = "connect: " + e.Message; return null; }
        catch (IOException e) { LastError = "io: " + e.Message; return null; }
    }

    /// <summary>A WAV (PCM 16-bit; the first channel of a stereo one) or raw 16-bit PCM at <paramref name="rawRate"/>; null when empty or another format.</summary>
    public static RenderedSpeech? Decode(byte[] data, int rawRate = 24000)
    {
        if (data.Length < 2) return null;
        if (data.Length < 12 || !data.AsSpan(0, 4).SequenceEqual("RIFF"u8) || !data.AsSpan(8, 4).SequenceEqual("WAVE"u8))
            return new RenderedSpeech(data.Length % 2 == 0 ? data : data[..^1], rawRate);
        int pos = 12, rate = 0, channels = 0, bits = 0, format = 0;
        while (pos + 8 <= data.Length)
        {
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(pos + 4));
            int body = pos + 8;
            if (data.AsSpan(pos, 4).SequenceEqual("fmt "u8) && body + 16 <= data.Length)
            {
                format = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(body));
                channels = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(body + 2));
                rate = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(body + 4));
                bits = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(body + 14));
            }
            else if (data.AsSpan(pos, 4).SequenceEqual("data"u8))
            {
                if (format is not (1 or 0xFFFE) || bits != 16 || channels < 1 || rate is < 8000 or > 48000) return null;
                // a streamed WAV may carry a placeholder size: take what is there
                int len = (int)Math.Min(size, (uint)(data.Length - body));
                int frames = len / (2 * channels);
                if (frames == 0) return null;
                var pcm = new byte[frames * 2];
                for (int f = 0; f < frames; f++) { pcm[2 * f] = data[body + f * 2 * channels]; pcm[2 * f + 1] = data[body + f * 2 * channels + 1]; }
                return new RenderedSpeech(pcm, rate);
            }
            pos = body + (int)Math.Min(size + (size & 1), (uint)(data.Length - body));
        }
        return null;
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
