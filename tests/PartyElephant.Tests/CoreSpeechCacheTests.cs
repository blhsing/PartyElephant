using PartyElephant.Core.Broadcast;

namespace PartyElephant.Tests;

/// <summary>The speech clip cache (plan 4.9): keys, round trip, LRU cap, atomic writes, corruption tolerance.</summary>
public class CoreSpeechCacheTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pe_clipcache_" + Guid.NewGuid().ToString("N")[..8]);

    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private static byte[] Pcm(int samples, byte seed = 1)
    {
        var b = new byte[samples * 2];
        for (int i = 0; i < b.Length; i++) b[i] = (byte)(seed + i * 7);
        return b;
    }

    private static string Key(string text, string voice = "pbp_hotblood", Delivery level = Delivery.Lively, string lang = "zh", string version = "3.abc") =>
        ClipKey.Compute(voice, level, lang, text, version);

    [Fact]
    public void Key_is_a_stable_sha256_hex_and_changes_with_every_input()
    {
        var k = Key("你好");
        Assert.Equal(64, k.Length);
        Assert.True(ClipKey.IsValid(k));
        Assert.Equal(k, Key("你好"));
        Assert.NotEqual(k, Key("你好!"));
        Assert.NotEqual(k, Key("你好", voice: "pbp_other"));
        Assert.NotEqual(k, Key("你好", level: Delivery.Shouting));
        Assert.NotEqual(k, Key("你好", lang: "en"));
        Assert.NotEqual(k, Key("你好", version: "4.abc"));
        Assert.False(ClipKey.IsValid("../../etc/passwd"));
        Assert.False(ClipKey.IsValid(k.ToUpperInvariant()));
    }

    [Fact]
    public void Voice_version_follows_the_description_text_and_the_file_version()
    {
        string json = """
            {"version":3,"defaults":{"playByPlay":"a","colour":"b"},"voices":[
            {"id":"a","seat":"pbp","label":{"zh":"A","en":"A"},"description":{"zh":"年輕","en":"young"},"delivery":{"zh":{"lively":"有活力"},"en":{"lively":"lively"}}},
            {"id":"b","seat":"colour","label":{"zh":"B","en":"B"},"description":{"zh":"成熟","en":"mature"},"delivery":{"zh":{"lively":"有活力"},"en":{"lively":"lively"}}}]}
            """;
        var cat = VoiceCatalogue.Parse(json);
        Assert.Equal(3, cat.Version);
        var a = cat.Find("a")!;
        string v1 = ClipKey.VoiceVersion(cat, a, Delivery.Lively, "zh");
        Assert.StartsWith("3.", v1);
        Assert.Equal(v1, ClipKey.VoiceVersion(cat, a, Delivery.Lively, "zh"));
        Assert.NotEqual(v1, ClipKey.VoiceVersion(cat, a, Delivery.Lively, "en"));
        Assert.NotEqual(v1, ClipKey.VoiceVersion(cat, cat.Find("b")!, Delivery.Lively, "zh"));
        var edited = VoiceCatalogue.Parse(json.Replace("年輕", "年輕又明亮"));
        Assert.NotEqual(v1, ClipKey.VoiceVersion(edited, edited.Find("a")!, Delivery.Lively, "zh"));
        var bumped = VoiceCatalogue.Parse(json.Replace("\"version\":3", "\"version\":4"));
        Assert.NotEqual(v1, ClipKey.VoiceVersion(bumped, bumped.Find("a")!, Delivery.Lively, "zh"));
    }

    [Fact]
    public void Put_then_get_returns_the_same_audio_and_survives_a_restart()
    {
        var cache = new SpeechClipCache(_dir, 1_000_000);
        var pcm = Pcm(2400);
        string k = Key("a");
        Assert.False(cache.Contains(k));
        Assert.False(cache.TryGet(k, out _));
        Assert.True(cache.Put(k, pcm, 24000));
        Assert.True(cache.Contains(k));
        Assert.True(cache.TryGet(k, out var clip));
        Assert.Equal(24000, clip.Rate);
        Assert.Equal(pcm, clip.Pcm);
        Assert.Equal(0.1, clip.Seconds, 3);
        Assert.Equal(1, cache.Count);
        Assert.Equal(pcm.Length + 20, cache.TotalBytes);

        var again = new SpeechClipCache(_dir, 1_000_000);
        Assert.Equal(1, again.Count);
        Assert.True(again.TryGet(k, out var clip2));
        Assert.Equal(pcm, clip2.Pcm);
    }

    [Fact]
    public void Put_replaces_a_clip_without_double_counting()
    {
        var cache = new SpeechClipCache(_dir, 1_000_000);
        string k = Key("a");
        cache.Put(k, Pcm(1000), 24000);
        cache.Put(k, Pcm(500, 9), 24000);
        Assert.Equal(1, cache.Count);
        Assert.Equal(1000 + 20, cache.TotalBytes);
        Assert.True(cache.TryGet(k, out var c));
        Assert.Equal(Pcm(500, 9), c.Pcm);
    }

    [Fact]
    public void Least_recently_used_clips_are_evicted_to_stay_under_the_cap()
    {
        long one = 2000 + 20;
        var cache = new SpeechClipCache(_dir, one * 3 + 10);
        string a = Key("a"), b = Key("b"), c = Key("c"), d = Key("d");
        cache.Put(a, Pcm(1000), 24000);
        cache.Put(b, Pcm(1000), 24000);
        cache.Put(c, Pcm(1000), 24000);
        Assert.True(cache.TryGet(a, out _));        // a is now newer than b
        cache.Put(d, Pcm(1000), 24000);             // over the cap: b goes (oldest unused)
        Assert.False(cache.Contains(b));
        Assert.True(cache.Contains(a) && cache.Contains(c) && cache.Contains(d));
        Assert.True(cache.TotalBytes <= cache.MaxBytes);
        Assert.False(File.Exists(Path.Combine(_dir, b + ".pcm")));
    }

    [Fact]
    public void Use_order_survives_a_restart_through_the_file_times()
    {
        long one = 2000 + 20;
        var first = new SpeechClipCache(_dir, one * 10);
        string a = Key("a"), b = Key("b");
        first.Put(a, Pcm(1000), 24000);
        first.Put(b, Pcm(1000), 24000);
        File.SetLastWriteTimeUtc(Path.Combine(_dir, a + ".pcm"), DateTime.UtcNow.AddHours(-2));
        File.SetLastWriteTimeUtc(Path.Combine(_dir, b + ".pcm"), DateTime.UtcNow.AddHours(-1));
        var second = new SpeechClipCache(_dir, one * 2);
        second.Put(Key("c"), Pcm(1000), 24000);        // evicts a, the oldest by file time
        Assert.False(second.Contains(a));
        Assert.True(second.Contains(b));
    }

    [Fact]
    public void A_clip_bigger_than_the_cache_or_empty_or_with_a_bad_key_is_refused()
    {
        var cache = new SpeechClipCache(_dir, 1000);
        Assert.False(cache.Put(Key("big"), Pcm(5000), 24000));
        Assert.False(cache.Put(Key("none"), ReadOnlySpan<byte>.Empty, 24000));
        Assert.False(cache.Put("not-a-key", Pcm(10), 24000));
        Assert.False(cache.Put(Key("rate"), Pcm(10), 5));
        Assert.Equal(0, cache.Count);
    }

    [Fact]
    public void An_odd_trailing_byte_is_dropped()
    {
        var cache = new SpeechClipCache(_dir, 100_000);
        string k = Key("odd");
        cache.Put(k, new byte[] { 1, 2, 3, 4, 5 }, 24000);
        Assert.True(cache.TryGet(k, out var c));
        Assert.Equal(4, c.Pcm.Length);
    }

    [Fact]
    public void A_corrupted_file_is_a_miss_and_is_deleted()
    {
        var cache = new SpeechClipCache(_dir, 1_000_000);
        string k = Key("a");
        cache.Put(k, Pcm(1000), 24000);
        string path = Path.Combine(_dir, k + ".pcm");
        var bytes = File.ReadAllBytes(path);
        bytes[100] ^= 0xFF;                           // flip a payload byte: checksum fails
        File.WriteAllBytes(path, bytes);
        Assert.True(cache.Contains(k));
        Assert.False(cache.TryGet(k, out _));
        Assert.False(cache.Contains(k));
        Assert.False(File.Exists(path));
        Assert.Equal(0, cache.TotalBytes);
        Assert.True(cache.Put(k, Pcm(1000), 24000));  // refills
        Assert.True(cache.TryGet(k, out _));
    }

    [Fact]
    public void Truncated_garbage_and_stray_temp_files_are_cleaned_on_start()
    {
        Directory.CreateDirectory(_dir);
        string good = Key("good"), cut = Key("cut"), junk = Key("junk");
        new SpeechClipCache(_dir, 1_000_000).Put(good, Pcm(1000), 24000);
        new SpeechClipCache(_dir, 1_000_000).Put(cut, Pcm(1000), 24000);
        var cutBytes = File.ReadAllBytes(Path.Combine(_dir, cut + ".pcm"));
        File.WriteAllBytes(Path.Combine(_dir, cut + ".pcm"), cutBytes[..500]);                  // a half-written file
        File.WriteAllText(Path.Combine(_dir, junk + ".pcm"), "this is not a clip at all, just text");
        File.WriteAllBytes(Path.Combine(_dir, good + ".pcm.tmp1-abcd1234"), new byte[50]);         // a crashed write
        File.WriteAllText(Path.Combine(_dir, "notes.txt"), "someone else's file");

        var cache = new SpeechClipCache(_dir, 1_000_000);
        Assert.Equal(1, cache.Count);
        Assert.True(cache.TryGet(good, out _));
        Assert.False(cache.Contains(cut));
        Assert.False(cache.Contains(junk));
        Assert.False(File.Exists(Path.Combine(_dir, cut + ".pcm")));
        Assert.False(File.Exists(Path.Combine(_dir, good + ".pcm.tmp1-abcd1234")));
        Assert.True(File.Exists(Path.Combine(_dir, "notes.txt")));
    }

    [Fact]
    public void A_file_deleted_behind_the_cache_is_a_miss()
    {
        var cache = new SpeechClipCache(_dir, 1_000_000);
        string k = Key("a");
        cache.Put(k, Pcm(1000), 24000);
        File.Delete(Path.Combine(_dir, k + ".pcm"));
        Assert.False(cache.TryGet(k, out _));
        Assert.False(cache.Contains(k));
    }

    [Fact]
    public void Writes_leave_no_temp_files_and_concurrent_writers_agree()
    {
        var cache = new SpeechClipCache(_dir, 50_000_000);
        string k = Key("same");
        Parallel.For(0, 16, i => cache.Put(k, Pcm(4000, (byte)(i % 3 == 0 ? 1 : 1)), 24000));
        Parallel.For(0, 40, i => cache.Put(Key("n" + i), Pcm(500), 24000));
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp*"));
        Assert.Equal(41, cache.Count);
        Assert.True(cache.TryGet(k, out var c));
        Assert.Equal(Pcm(4000), c.Pcm);
        Assert.Equal(new DirectoryInfo(_dir).GetFiles().Sum(f => f.Length), cache.TotalBytes);
    }

    [Fact]
    public void Clear_empties_the_folder_and_the_cache_refills()
    {
        var cache = new SpeechClipCache(_dir, 1_000_000);
        int changes = 0;
        cache.Changed += () => changes++;
        for (int i = 0; i < 5; i++) cache.Put(Key("x" + i), Pcm(100), 24000);
        cache.Clear();
        Assert.Equal(0, cache.Count);
        Assert.Equal(0, cache.TotalBytes);
        Assert.Empty(Directory.GetFiles(_dir));
        Assert.False(cache.Contains(Key("x1")));
        Assert.True(cache.Put(Key("x1"), Pcm(100), 24000));
        Assert.True(cache.Contains(Key("x1")));
        Assert.Equal(7, changes);
    }

    [Fact]
    public void An_unusable_folder_gives_an_empty_cache_that_refuses_writes_quietly()
    {
        string file = Path.Combine(Path.GetTempPath(), "pe_clipcache_file_" + Guid.NewGuid().ToString("N")[..6]);
        File.WriteAllText(file, "a file, not a folder");
        try
        {
            var cache = new SpeechClipCache(Path.Combine(file, "sub"), 1_000_000);
            Assert.False(cache.Put(Key("a"), Pcm(10), 24000));
            Assert.False(cache.TryGet(Key("a"), out _));
        }
        finally { File.Delete(file); }
    }
}
