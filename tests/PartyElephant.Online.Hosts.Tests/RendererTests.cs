using System.Net;
using System.Text.Json;
using PartyElephant.Core.Broadcast;
using PartyElephant.Online.Hosts;

namespace PartyElephant.Online.Hosts.Tests;

/// <summary>
/// The request to the speech service's shared clone route, checked against the VoiceService README and its
/// <c>test_speech_api.py</c>: <c>POST /v1/audio/speech</c>, <c>Authorization: Bearer</c>, <c>{input, language, ref_audio
/// (data:audio/...;base64), ref_text, response_format, seed, stream}</c>, Traditional Chinese sent as is.
/// </summary>
public class RendererTests
{
    private sealed class Capture(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Req, string Body)> Seen { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            string body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
            Seen.Add((request, body));
            return answer(request);
        }
    }

    /// <summary>The reference clips as the app ships them (copied next to the binary by the Hosts project).</summary>
    private static ReferenceClips Shipped() => new(Path.Combine(AppContext.BaseDirectory, "data", "refs"));

    private static byte[] Wav(RenderedSpeech s)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("RIFF"u8); w.Write(36 + s.Pcm.Length); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(s.Rate); w.Write(s.Rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("LIST"u8); w.Write(4); w.Write("INFO"u8);         // an extra chunk before the data
        w.Write("data"u8); w.Write(s.Pcm.Length); w.Write(s.Pcm);
        w.Flush();
        return ms.ToArray();
    }

    private static SpeechJob Job(string voice, string lang, Delivery level, string text) =>
        new(ClipKey.Compute(voice, level, lang, text, "1"), voice, level, lang, text);

    [Fact]
    public void TheDefaultHostsReferenceClipsShipWithTheApp()
    {
        var refs = Shipped();
        foreach (var voice in new[] { "pbp_hotblood", "col_cheery" })
        {
            Assert.True(refs.HasVoice(voice));
            foreach (var lang in new[] { "zh", "en" })
                foreach (var level in Enum.GetValues<Delivery>())
                {
                    var r = refs.Get(voice, lang, level.ToString().ToLowerInvariant());
                    Assert.NotNull(r);
                    Assert.StartsWith("data:audio/wav;base64,UklGR", r!.DataUrl);     // "RIFF"
                    Assert.False(string.IsNullOrWhiteSpace(r.Text));
                }
        }
        Assert.False(refs.HasVoice("no_such_voice"));
        Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "data", "voices.json")));
    }

    [Fact]
    public async Task ALineGoesToTheCloneRouteWithItsReferenceClipAndKey()
    {
        var tone = FakeRenderer.Tone(1.2);
        var handler = new Capture(_ =>
        {
            var r = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Wav(tone)) };
            r.Headers.TryAddWithoutValidation("X-Audio-Sample-Rate", "24000");
            return r;
        });
        var refs = Shipped();
        var renderer = new HttpSpeechRenderer(new HttpClient(handler), new Uri("http://tts.test:8190"), "test-key-123", refs);
        const string text = "叮噹飆車開跑！這個軟體的資訊網路！";
        var speech = await renderer.RenderAsync(Job("pbp_hotblood", "zh", Delivery.Shouting, text), CancellationToken.None);

        Assert.NotNull(speech);
        Assert.Equal(24000, speech!.Rate);
        Assert.Equal(tone.Pcm, speech.Pcm);
        var (req, body) = Assert.Single(handler.Seen);
        Assert.Equal(HttpMethod.Post, req.Method);
        Assert.Equal("http://tts.test:8190/v1/audio/speech", req.RequestUri!.ToString());
        Assert.Equal("Bearer test-key-123", req.Headers.GetValues("Authorization").Single());
        Assert.False(req.Headers.Contains("X-PE-Key"));

        using var doc = JsonDocument.Parse(body);
        var j = doc.RootElement;
        Assert.Equal(text, j.GetProperty("input").GetString());                  // Traditional as is: the service converts it (tw2s)
        Assert.Equal("Chinese", j.GetProperty("language").GetString());
        var expected = refs.Get("pbp_hotblood", "zh", "shouting")!;
        Assert.Equal(expected.DataUrl, j.GetProperty("ref_audio").GetString());
        Assert.Equal(expected.Text, j.GetProperty("ref_text").GetString());
        string file = Path.Combine(refs.Directory, "pbp_hotblood__zh__shouting.wav");
        Assert.Equal(File.ReadAllBytes(file), Convert.FromBase64String(j.GetProperty("ref_audio").GetString()!["data:audio/wav;base64,".Length..]));
        Assert.Equal("wav", j.GetProperty("response_format").GetString());
        Assert.False(j.GetProperty("stream").GetBoolean());
        Assert.Equal(HttpSpeechRenderer.Seed("pbp_hotblood", "zh", "shouting", text), j.GetProperty("seed").GetInt32());
        Assert.False(j.TryGetProperty("task_type", out _));                     // the service sets Base and the model itself
    }

    [Fact]
    public async Task EnglishUsesTheEnglishReference()
    {
        var handler = new Capture(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Wav(FakeRenderer.Tone(0.5))) });
        var refs = Shipped();
        var renderer = new HttpSpeechRenderer(new HttpClient(handler), new Uri("http://tts.test:8190/"), "k", refs);
        Assert.NotNull(await renderer.RenderAsync(Job("col_cheery", "en", Delivery.Lively, "What a race!"), CancellationToken.None));
        using var doc = JsonDocument.Parse(handler.Seen.Single().Body);
        Assert.Equal("English", doc.RootElement.GetProperty("language").GetString());
        Assert.Equal(refs.Get("col_cheery", "en", "lively")!.Text, doc.RootElement.GetProperty("ref_text").GetString());
    }

    [Fact]
    public async Task ARefusedKeyOrAnUnknownVoiceGivesNoAudio()
    {
        var handler = new Capture(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent("{\"error\":\"key\"}") });
        var renderer = new HttpSpeechRenderer(new HttpClient(handler), new Uri("http://tts.test:8190"), "wrong", Shipped());
        Assert.Null(await renderer.RenderAsync(Job("pbp_hotblood", "zh", Delivery.Lively, "測試"), CancellationToken.None));
        Assert.Equal("HTTP 401", renderer.LastError);    // the admin health and the service log say why (never the key)
        Assert.Null(await renderer.RenderAsync(Job("no_such_voice", "zh", Delivery.Lively, "測試"), CancellationToken.None));
        Assert.StartsWith("no reference clip", renderer.LastError);
        Assert.Single(handler.Seen);                     // no reference clip: nothing sent
    }

    [Fact]
    public void RawPcmAndOddWavsDecode()
    {
        var tone = FakeRenderer.Tone(0.3, 16000);
        var raw = HttpSpeechRenderer.Decode(tone.Pcm, 16000);
        Assert.Equal(tone.Pcm, raw!.Pcm);
        Assert.Equal(16000, raw.Rate);
        var wav = Wav(tone);
        // a streamed WAV's placeholder data size: everything after the header is taken
        BitConverter.GetBytes(uint.MaxValue).CopyTo(wav, wav.Length - tone.Pcm.Length - 4);
        Assert.Equal(tone.Pcm, HttpSpeechRenderer.Decode(wav)!.Pcm);
        Assert.Null(HttpSpeechRenderer.Decode([1]));
    }

    [Fact]
    public void AVoiceWithoutReferenceClipsGivesWayToTheDefault()
    {
        string dir = Repo.TempDir();
        try
        {
            var opt = new HostsOptions { CacheDir = dir, VoicesPath = Repo.Voices, EvergreenPath = Repo.Evergreen, PlayByPlayVoice = "no_such_voice" };
            var renderer = new HttpSpeechRenderer(new HttpClient(), new Uri("http://tts.test"), null, Shipped());
            using var hosts = new OnlineHosts(opt, renderer, prefetch: false);
            Assert.Equal("pbp_hotblood", hosts.PlayByPlay.Id);
            Assert.Equal("col_cheery", hosts.Colour.Id);
        }
        finally { Directory.Delete(dir, true); }
    }
}
