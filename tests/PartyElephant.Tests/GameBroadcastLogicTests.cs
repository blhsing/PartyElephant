using System.Text.Json;
using PartyElephant.Core.Broadcast;
using PartyElephant.Game.Commentary;

namespace PartyElephant.Tests;

/// <summary>The plain logic of the TV's live broadcast (game\src\Broadcast\Logic), compiled into this project.</summary>
public class GameBroadcastLogicTests
{
    // ---- address and service names ----

    [Theory]
    [InlineData("http://aiml03:8700", "http://aiml03:8700/")]
    [InlineData("http://aiml03:8700/", "http://aiml03:8700/")]
    [InlineData("  192.168.0.5:8700 ", "http://192.168.0.5:8700/")]
    [InlineData("https://host.example/pe/", "https://host.example/pe/")]
    [InlineData("http://host:8700/pe", "http://host:8700/pe/")]
    public void Url_is_normalised(string input, string expected) => Assert.Equal(expected, BroadcastUrl.Normalize(input)!.ToString());

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ftp://host/")]
    [InlineData("http://")]
    public void Url_that_is_empty_or_wrong_is_none(string? input) => Assert.Null(BroadcastUrl.Normalize(input));

    [Fact]
    public void Service_language_and_level_names()
    {
        Assert.Equal("zh", BroadcastUrl.ServiceLang("zh-TW"));
        Assert.Equal("en", BroadcastUrl.ServiceLang("en"));
        Assert.Equal("lively", BroadcastUrl.ServiceLevel(Delivery.Lively));
        Assert.Equal("dramatic", BroadcastUrl.ServiceLevel(Delivery.Dramatic));
    }

    [Fact]
    public void Caption_host_name_follows_the_language_of_the_lines()
    {
        var c = VoiceCatalogue.Parse(File.ReadAllText(FindData("voices.json")));
        var v = c.Find("pbp_hotblood")!;
        Assert.Equal("熱血少年", v.Label(BroadcastUrl.LabelLang("zh-TW")));
        Assert.Equal("Hot-blooded Rookie", v.Label(BroadcastUrl.LabelLang("en")));
    }

    private static string FindData(string name)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "game", "data", name))) dir = dir.Parent;
        return Path.Combine(dir!.FullName, "game", "data", name);
    }

    // ---- PCM ----

    [Fact]
    public void Pcm_converts_little_endian_samples()
    {
        var c = new PcmChunker();
        var s = c.Convert([0x00, 0x40, 0x00, 0xC0, 0xFF, 0x7F]);   // 16384, -16384, 32767
        Assert.Equal([0.5f, -0.5f, 32767 / 32768f], s);
    }

    [Fact]
    public void Pcm_carries_a_split_sample_to_the_next_chunk()
    {
        var c = new PcmChunker();
        var a = c.Convert([0x00, 0x40, 0x00]);       // one whole sample and half of the next
        var b = c.Convert([0xC0, 0x00, 0x40]);       // the other half, then another sample
        Assert.Equal([0.5f], a);
        Assert.Equal([-0.5f, 0.5f], b);
    }

    [Fact]
    public void Pcm_single_byte_chunks_still_give_every_sample()
    {
        var c = new PcmChunker();
        var all = new List<float>();
        foreach (byte x in new byte[] { 0x00, 0x40, 0x00, 0xC0 }) all.AddRange(c.Convert([x]));
        Assert.Equal([0.5f, -0.5f], all);
    }

    // ---- line lifecycle ----

    private static SpeechRequest Req(bool pbp, double createdAt = 10) =>
        new(pbp ? HostSeat.PlayByPlay : HostSeat.Colour, "hello", Delivery.Lively, pbp) { CreatedAt = createdAt };

    [Fact]
    public void Play_by_play_that_starts_too_late_is_dropped()
    {
        var t = new LineTracker(Req(true, 10), 10.1);
        Assert.False(t.Start(10 + LineTracker.LateLimit + 0.1));
        Assert.Equal(LineTracker.State.Dropped, t.Status);
        Assert.False(t.WasHeard);
    }

    [Fact]
    public void Play_by_play_in_time_starts_and_reports_what_was_heard()
    {
        var t = new LineTracker(Req(true, 10), 10.1);
        Assert.True(t.Start(10.4));
        t.Finish(2.25);
        Assert.Equal(LineTracker.State.Done, t.Status);
        Assert.True(t.WasHeard);
        Assert.Equal(10.4, t.StartedAt, 6);
        Assert.Equal(2.25, t.Duration, 6);
    }

    [Fact]
    public void Banter_is_never_too_late()
    {
        var t = new LineTracker(Req(false, 0), 0);
        Assert.True(double.IsPositiveInfinity(t.SecondsUntilLate(100)));
        Assert.True(t.Start(60));
    }

    [Fact]
    public void Seconds_until_late_counts_down_from_the_event()
    {
        var t = new LineTracker(Req(true, 10), 10);
        Assert.Equal(LineTracker.LateLimit - 0.5, t.SecondsUntilLate(10.5), 6);
        Assert.Equal(0, t.SecondsUntilLate(20), 6);
    }

    [Fact]
    public void A_cancelled_line_keeps_the_audio_played_so_far()
    {
        var t = new LineTracker(Req(false), 1);
        t.Start(1.2);
        t.Cancel(0.8);
        Assert.Equal(LineTracker.State.Cancelled, t.Status);
        Assert.Equal(0.8, t.Duration, 6);
        Assert.True(t.WasHeard);
    }

    [Fact]
    public void A_line_cancelled_before_any_audio_was_not_heard()
    {
        var t = new LineTracker(Req(false), 1);
        t.Cancel(0.8);
        Assert.False(t.WasHeard);
        Assert.False(t.Active);
    }

    [Fact]
    public void A_finished_line_cannot_be_cancelled_again()
    {
        var t = new LineTracker(Req(false), 1);
        t.Start(1.1);
        t.Finish(3);
        t.Cancel(1);
        Assert.Equal(LineTracker.State.Done, t.Status);
        Assert.Equal(3, t.Duration, 6);
    }

    [Fact]
    public void Heard_lines_feed_the_director_talk_budget()
    {
        var v = new LineValidator("en");
        var d = new Director("en", new Random(1), v);
        var t = new LineTracker(Req(false), 0);
        t.Start(5);
        t.Finish(6);
        d.Spoken(t.StartedAt, t.Duration);
        Assert.Equal(6 / Director.BudgetWindow, d.TalkShare(11), 6);
    }

    // ---- clock and gate ----

    [Fact]
    public void Clock_stops_while_paused_and_ignores_jumps()
    {
        var c = new GameClock();
        c.Advance(0.5, true);
        c.Advance(0.5, false);
        c.Advance(30, true);         // a hitch (window drag): not counted as game time
        c.Advance(0.25, true);
        Assert.Equal(0.75, c.Now, 6);
    }

    [Fact]
    public void Gate_needs_everything()
    {
        Assert.True(BroadcastGate.Allowed(true, true, true, true, false, false));
        Assert.False(BroadcastGate.Allowed(false, true, true, true, false, false));   // commentary off
        Assert.False(BroadcastGate.Allowed(true, false, true, true, false, false));   // no catalogue
        Assert.False(BroadcastGate.Allowed(true, true, false, true, false, false));   // no server
        Assert.False(BroadcastGate.Allowed(true, true, true, false, false, false));   // no round
        Assert.False(BroadcastGate.Allowed(true, true, true, true, true, false));     // paused
        Assert.False(BroadcastGate.Allowed(true, true, true, true, false, true));     // window unfocused
    }

    [Fact]
    public void Health_is_asked_often_while_down_and_rarely_while_up()
    {
        var h = new HealthSchedule();
        Assert.True(h.Due(0));
        h.Checked(0, false);
        Assert.False(h.Due(HealthSchedule.DownEvery - 1));
        Assert.True(h.Due(HealthSchedule.DownEvery));
        h.Checked(20, true);
        Assert.True(h.Reachable);
        Assert.False(h.Due(20 + HealthSchedule.DownEvery));
        Assert.True(h.Due(20 + HealthSchedule.UpEvery));
        h.Restart();
        Assert.True(h.Due(21));
        Assert.False(h.Reachable);
    }

    // ---- subtitle ----

    [Fact]
    public void Subtitle_stays_while_the_line_plays_then_holds_and_fades()
    {
        var s = new SubtitleState();
        Assert.Equal(0, s.Alpha(0));
        s.Show("host", "line");
        Assert.Equal(1, s.Alpha(100));                       // still speaking
        s.Ended(100);
        Assert.Equal(1, s.Alpha(100 + SubtitleState.HoldAfter - 0.01));
        Assert.InRange(s.Alpha(100 + SubtitleState.HoldAfter + SubtitleState.FadeTime / 2), 0.4, 0.6);
        Assert.Equal(0, s.Alpha(100 + SubtitleState.HoldAfter + SubtitleState.FadeTime + 0.1));
    }

    [Fact]
    public void A_new_line_cancels_the_fade_of_the_old_one()
    {
        var s = new SubtitleState();
        s.Show("a", "one");
        s.Ended(10);
        s.Show("b", "two");
        Assert.Equal(1, s.Alpha(20));
        Assert.Equal("two", s.Text);
        s.Clear();
        Assert.Equal(0, s.Alpha(20));
    }

    // ---- frame events ----

    private static JsonElement Frame(string json) => JsonDocument.Parse(json).RootElement.Clone();

    [Fact]
    public void Frame_feed_gives_each_event_once()
    {
        var feed = new FrameFeed();
        string Name(int id) => id == 3 ? "小明" : "?";
        var f1 = Frame("""{"t":100,"ev":[{"t":98,"k":"fell","p":3},{"t":99,"k":"land","p":3,"v":2}]}""");
        var first = feed.Take("bumper", f1, id => Name(id));
        Assert.Single(first);                                 // the soft landing is not a call
        Assert.Equal("fell", first[0].Kind);
        Assert.Equal("小明", first[0].Name);
        Assert.Equal(98, first[0].Tick);
        Assert.Empty(feed.Take("bumper", f1, id => Name(id)));

        var f2 = Frame("""{"t":104,"ev":[{"t":98,"k":"fell","p":3},{"t":103,"k":"pop","p":3,"v":4}]}""");
        var second = feed.Take("bumper", f2, id => Name(id));
        Assert.Single(second);
        Assert.Equal("pop", second[0].Kind);
    }

    [Fact]
    public void Frame_feed_ignores_frames_without_events_and_bad_events()
    {
        var feed = new FrameFeed();
        Assert.Empty(feed.Take("glide", Frame("""{"t":1}"""), _ => null));
        Assert.Empty(feed.Take("glide", Frame("""{"t":1,"ev":null}"""), _ => null));
        Assert.Empty(feed.Take("glide", Frame("""{"t":1,"ev":[{"t":"x"},{"k":"unknownkind","t":5,"p":0}]}"""), _ => null));
    }

    [Fact]
    public void Frame_feed_reset_replays_a_new_run()
    {
        var feed = new FrameFeed();
        var f = Frame("""{"ev":[{"t":10,"k":"out","p":1}]}""");
        Assert.Single(feed.Take("glide", f, _ => "a"));
        Assert.Empty(feed.Take("glide", f, _ => "a"));
        feed.Reset();
        Assert.Single(feed.Take("glide", f, _ => "a"));
    }

    [Fact]
    public void Frame_feed_events_drive_the_director()
    {
        var feed = new FrameFeed();
        var v = new LineValidator("zh-TW");
        v.SetRoster(["小明"]);
        var d = new Director("zh-TW", new Random(3), v) { GameId = "bumper" };
        d.ResetGame("bumper", 0);
        foreach (var e in feed.Take("bumper", Frame("""{"ev":[{"t":60,"k":"fell","p":4}]}"""), _ => "小明")) d.Push(e, 1.0);
        var r = d.Poll(1.1, false, false);
        Assert.NotNull(r);
        Assert.True(r!.IsPlayByPlay);
        Assert.Contains("小明", r.Text);
    }

    [Fact]
    public void Frame_feed_judges_a_long_range_item_hit_from_a_real_pop_frame_and_the_director_calls_it()
    {
        var feed = new FrameFeed { Judge = new PlayJudge("pop"), Lang = "en" };
        static PartyElephant.Core.Minigames.PopKart K(int id, float z, int place) => new(id, 0, 0, z, 0, 10, 0, 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, -1, -1, 0, place);
        JsonElement F(int t, params PartyElephant.Core.Minigames.FrameEvent[] ev) => JsonSerializer.SerializeToElement(
            new PartyElephant.Core.Minigames.PopFrame(t, t / 60f, "snow-globe", 100, 0, 0, 0, 0, 3, 0, [K(1, 0, 3), K(2, -36, 2), K(3, 80, 1)], [], [], [], [], [], ev),
            PartyElephant.Core.CoreJson.Options);
        string? Name(int id) => id switch { 1 => "Ada", 2 => "Tom", _ => "Bo" };
        int snowball = PartyElephant.Core.Minigames.PopItems.Snowball;
        Assert.DoesNotContain(feed.Take("pop", F(100, new PartyElephant.Core.Minigames.FrameEvent(100, "itemUse", 1, snowball)), Name), e => e.IsPlay);
        var events = feed.Take("pop", F(130, new PartyElephant.Core.Minigames.FrameEvent(130, "pop", 2, 1, 1), new PartyElephant.Core.Minigames.FrameEvent(130, "itemHit", 2, 1, 1)), Name);
        var play = Assert.Single(events, e => e.IsPlay);
        Assert.Equal("play.far", play.Kind);
        Assert.Equal("Ada", play.Name);
        Assert.Equal("Snowball", play.Item);
        Assert.Equal(events[^1], play);                       // after the frame's own events

        var v = new LineValidator("en");
        v.SetRoster(["Ada", "Tom"]);
        var d = new Director("en", new Random(2), v) { GameId = "pop" };
        d.ResetGame("pop", 0);
        foreach (var e in events) d.Push(e, 2.2);
        var r = d.Poll(2.25, false, false);
        Assert.NotNull(r);
        Assert.Contains("Ada", r!.Text);
        Assert.Contains("Snowball", r.Text);
    }
}
