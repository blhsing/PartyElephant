using System.Buffers.Binary;
using PartyElephant.Core.Broadcast;
using PartyElephant.Online.Hosts;

namespace PartyElephant.Online.Hosts.Tests;

public class OggOpusTests
{
    [Fact]
    public void EncodesAValidOggOpusClipOfTheRightLength()
    {
        var tone = FakeRenderer.Tone(1.37);
        byte[] ogg = OggOpus.Encode(tone.Pcm, tone.Rate);
        Assert.True(ogg.AsSpan(0, 4).SequenceEqual("OggS"u8));
        Assert.InRange(OggOpus.DurationMs(ogg)!.Value, 1368, 1372);
        Assert.InRange(ogg.Length, 1000, 12000);       // about 3 kB per second at 24 kbit/s

        // every page: its CRC checks out; the first is BOS with OpusHead, the second OpusTags, the last EOS
        int pos = 0, pages = 0;
        byte lastFlags = 0;
        while (pos < ogg.Length)
        {
            Assert.True(ogg.AsSpan(pos, 4).SequenceEqual("OggS"u8));
            int n = ogg[pos + 26], size = 0;
            for (int i = 0; i < n; i++) size += ogg[pos + 27 + i];
            var page = ogg.AsSpan(pos, 27 + n + size).ToArray();
            uint crc = BinaryPrimitives.ReadUInt32LittleEndian(page.AsSpan(22));
            page[22] = page[23] = page[24] = page[25] = 0;
            Assert.Equal(crc, Crc(page));
            if (pages == 0) { Assert.Equal(2, ogg[pos + 5]); Assert.True(page.AsSpan(27 + n, 8).SequenceEqual("OpusHead"u8)); }
            if (pages == 1) Assert.True(page.AsSpan(27 + n, 8).SequenceEqual("OpusTags"u8));
            Assert.Equal(pages, (int)BinaryPrimitives.ReadUInt32LittleEndian(page.AsSpan(18)));
            lastFlags = ogg[pos + 5];
            pos += page.Length;
            pages++;
        }
        Assert.Equal(pos, ogg.Length);
        Assert.Equal(4, lastFlags & 4);
        Assert.True(pages >= 4);
    }

    [Fact]
    public void NotAClipHasNoDuration()
    {
        Assert.Null(OggOpus.DurationMs(new byte[100]));
        Assert.Null(OggOpus.DurationMs("OggS"u8));
    }

    private static uint Crc(byte[] data)
    {
        uint crc = 0;
        foreach (byte b in data)
        {
            crc ^= (uint)b << 24;
            for (int k = 0; k < 8; k++) crc = (crc & 0x80000000) != 0 ? (crc << 1) ^ 0x04C11DB7 : crc << 1;
        }
        return crc;
    }
}

public class SpeechClipsTests
{
    private static SpeechJob Job(string text) =>
        new(ClipKey.Compute("v1", Delivery.Lively, "zh", text, "1.x"), "v1", Delivery.Lively, "zh", text);

    [Fact]
    public async Task AMissIsRenderedOnceAndThenServedFromTheDiskCache()
    {
        string dir = Repo.TempDir();
        try
        {
            var fake = new FakeRenderer();
            var cache = new OnlineClipCache(dir);
            using var clips = new SpeechClips(cache, fake);
            var job = Job("鍋子燒熱了！大家準備翻面！");
            Assert.Null(clips.TryCached(job.Key));

            // two asks while it renders: one render
            var a = clips.GetAsync(job);
            var b = clips.GetAsync(job);
            var ca = await a; var cb = await b;
            Assert.NotNull(ca);
            Assert.Equal(ca!.Id, cb!.Id);
            Assert.Equal(1, fake.Calls);
            Assert.True(File.Exists(Path.Combine(dir, job.Key + ".ogg")));

            // a hit: no render
            var again = await clips.GetAsync(job);
            Assert.Equal(1, fake.Calls);
            Assert.Equal(ca.Ms, again!.Ms);

            // the cache survives a restart (the length read back from the Ogg file)
            var reopened = new OnlineClipCache(dir);
            var hit = reopened.TryGet(job.Key);
            Assert.NotNull(hit);
            Assert.InRange(hit!.Ms, ca.Ms - 25, ca.Ms + 25);
            Assert.Null(reopened.TryGet("not-a-clip-id"));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task RepeatedFailuresLeaveTheServiceAloneForAWhile()
    {
        string dir = Repo.TempDir();
        try
        {
            double now = 0;
            var fake = new FakeRenderer { Hook = (_, _) => Task.FromResult<RenderedSpeech?>(null) };
            using var clips = new SpeechClips(new OnlineClipCache(dir), fake, () => now);
            for (int i = 0; i < SpeechClips.FailuresBeforeBackoff; i++) Assert.Null(await clips.GetAsync(Job("失敗" + ChineseNumber.From(i + 1))));
            Assert.False(clips.ServiceUsable);
            Assert.Null(await clips.GetAsync(Job("不會送出")));
            Assert.Equal(SpeechClips.FailuresBeforeBackoff, fake.Calls);      // backed off: not even asked
            now += SpeechClips.FailBackoffSeconds + 1;
            Assert.True(clips.ServiceUsable);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task TheCacheStaysUnderItsSize()
    {
        string dir = Repo.TempDir();
        try
        {
            var cache = new OnlineClipCache(dir, maxBytes: 1 << 20);
            var ogg = OggOpus.Encode(FakeRenderer.Tone(0.5).Pcm, 24000);
            for (int i = 0; i < 6; i++)
            {
                var key = ClipKey.Compute("v", Delivery.Calm, "zh", "line" + i, "1");
                var bytes = new byte[300_000];
                ogg.CopyTo(bytes, 0);
                cache.Put(key, bytes, 500);
                await Task.Yield();
            }
            Assert.True(cache.TotalBytes <= 1 << 20);
            Assert.True(cache.Count < 6);
            Assert.Equal(cache.Count, Directory.GetFiles(dir, "*.ogg").Length);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void OptionsReadTheSecretsWithoutShowingThem()
    {
        var cfg = new Dictionary<string, string?> { ["Tts:Key"] = "tts-secret-value", ["Writer:Key"] = "writer-secret-value", ["Writer:Model"] = "gpt-x" };
        var o = HostsOptions.From(k => cfg.GetValueOrDefault(k), @"C:\data", @"C:\app");
        Assert.Equal(HostsOptions.DefaultTtsUrl, o.TtsUrl);
        Assert.Equal(HostsOptions.DefaultProxy, o.WriterProxy);
        Assert.Equal("tts-secret-value", o.TtsKey);
        Assert.True(o.WriterConfigured);
        Assert.Equal(Path.Combine(@"C:\data", "speech"), o.CacheDir);
        Assert.DoesNotContain("secret", o.ToString());

        cfg["Writer:Proxy"] = "";
        Assert.Null(HostsOptions.From(k => cfg.GetValueOrDefault(k), @"C:\data").WriterProxy);
    }
}
