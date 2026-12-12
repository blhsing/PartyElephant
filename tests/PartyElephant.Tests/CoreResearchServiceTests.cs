using System.Diagnostics;
using System.Text.Json;
using PartyElephant.Core.Broadcast;

namespace PartyElephant.Tests;

public sealed class CoreResearchServiceTests : IDisposable
{
    private readonly HttpClient _http = new();
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pe_research_service", Guid.NewGuid().ToString("N"));
    private DateTimeOffset _now = new(2026, 12, 12, 19, 0, 0, TimeSpan.FromHours(8));
    private static readonly PartySetup Hsinchu = new("新竹", "星光公司", null, true);
    private static readonly string[] Players = ["小美", "阿明"];

    public CoreResearchServiceTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { _http.Dispose(); try { Directory.Delete(_dir, true); } catch { } }

    private string CachePath => Path.Combine(_dir, "research.json");
    private ResearchService NewService() => new(CachePath, () => _now);
    private AnthropicMessagesModel Model(FakeModelServer s) => new(_http, s.Base, "claude-haiku-5-5", "off", "fake-key", TimeSpan.FromSeconds(10));

    private static readonly string[] Texts =
    [
        "新竹聖誕市集到年底天天開放", "冬季燈飾在公園點亮到十點", "親子手作課這個週末免費報名", "咖啡館推出限定熱可可", "這幾天天氣暖和適合散步", "夜間市集有烤地瓜香味",
    ];
    private static string Url(int i) => $"https://s{i}.example.com/p";

    private static FakeModelServer Server(string date = "2026/12/3~2027/1/1", bool failVerify = false, int delayMs = 0)
    {
        var srv = new FakeModelServer();
        var urls = Enumerable.Range(0, 6).Select(Url).ToArray();
        string research = "{\"facts\":[" + string.Join(",", Enumerable.Range(0, 6).Select(i => JsonSerializer.Serialize(new { text = Texts[i], topic = i == 4 ? "weather" : "local", source_url = Url(i), date }))) + "]}";
        string verdicts = "{\"verdicts\":[" + string.Join(",", Enumerable.Range(0, 6).Select(i => $"{{\"i\":{i},\"keep\":true}}")) + "]}";
        srv.Handler = r =>
        {
            bool verify = r.Body.Contains("事實查核員") || r.Body.Contains("fact-checker");
            if (verify && failVerify) return new FakeModelServer.Reply(500, "{}");
            return new FakeModelServer.Reply(200, FakeModelServer.SearchMessagesJson(verify ? verdicts : research, urls), delayMs);
        };
        return srv;
    }

    [Fact]
    public async Task A_run_fills_the_sheet_writes_the_cache_and_a_new_process_reuses_it_without_a_request()
    {
        using var srv = Server();
        var svc = NewService();
        Assert.False(svc.Sheet("zh-TW", Hsinchu).IsLive);          // evergreen until the first run is done
        var st = await svc.RefreshAsync(Model(srv), "zh-TW", Hsinchu, Players, false, default);
        Assert.Equal(ResearchState.Ready, st.State);
        Assert.Equal(6, st.Facts);
        Assert.Equal(2, srv.Seen_().Length);
        Assert.True(svc.Sheet("zh-TW", Hsinchu).IsLive);

        string file = File.ReadAllText(CachePath);
        Assert.Contains("新竹", file);
        Assert.Contains(Url(0), file);
        foreach (var secret in new[] { "小美", "阿明", "星光公司", "fake-key" }) Assert.DoesNotContain(secret, file);

        // "the next evening's process" and a re-opened lobby: same file, no request
        var again = NewService();
        Assert.True(again.Sheet("zh-TW", Hsinchu).IsLive);
        Assert.False(again.Due(true, true, "zh-TW", Hsinchu));
        var st2 = await again.RefreshAsync(Model(srv), "zh-TW", Hsinchu, Players, false, default);
        Assert.Equal(ResearchState.Ready, st2.State);
        Assert.Equal(2, srv.Seen_().Length);
        Assert.True(again.StatusFor("zh-TW", Hsinchu).FromCache);
        Assert.Equal(_now, again.StatusFor("zh-TW", Hsinchu).UpdatedAt);
    }

    [Fact]
    public async Task The_cache_expires_after_eight_hours_and_a_stale_event_drops_out_early()
    {
        using var srv = Server();
        var svc = NewService();
        await svc.RefreshAsync(Model(srv), "zh-TW", Hsinchu, Players, false, default);
        _now += TimeSpan.FromHours(7);
        Assert.True(svc.Sheet("zh-TW", Hsinchu).IsLive);
        _now += TimeSpan.FromHours(1.1);
        Assert.False(svc.Sheet("zh-TW", Hsinchu).IsLive);
        Assert.True(svc.Due(true, true, "zh-TW", Hsinchu));
        Assert.False(NewService().Sheet("zh-TW", Hsinchu).IsLive);       // the file's entry is expired too
    }

    [Fact]
    public async Task A_sheet_whose_events_have_ended_is_not_used_from_the_cache()
    {
        using var srv = Server(date: "2026/12/12~12/13");
        var svc = NewService();
        await svc.RefreshAsync(Model(srv), "zh-TW", Hsinchu, Players, false, default);
        Assert.True(svc.Sheet("zh-TW", Hsinchu).IsLive);
        _now = new DateTimeOffset(2026, 12, 14, 9, 0, 0, TimeSpan.FromHours(8));      // inside the eight hours of the clock, after the events
        Assert.False(NewService().Sheet("zh-TW", Hsinchu).IsLive);
    }

    [Fact]
    public async Task Another_city_or_language_does_not_use_the_cached_sheet()
    {
        using var srv = Server();
        var svc = NewService();
        await svc.RefreshAsync(Model(srv), "zh-TW", Hsinchu, Players, false, default);
        Assert.False(svc.Sheet("en", Hsinchu).IsLive);
        Assert.False(svc.Sheet("zh-TW", Hsinchu with { City = "台中" }).IsLive);
        Assert.False(svc.Sheet("zh-TW", PartySetup.None).IsLive);
    }

    [Fact]
    public async Task Concurrent_requests_share_one_run()
    {
        using var srv = Server(delayMs: 300);
        var svc = NewService();
        var a = svc.RefreshAsync(Model(srv), "zh-TW", Hsinchu, Players, false, default);
        var b = svc.RefreshAsync(Model(srv), "zh-TW", Hsinchu, Players, true, default);
        await Task.WhenAll(a, b);
        Assert.Equal(1, svc.RunsStarted);
        Assert.Equal(2, srv.Seen_().Length);
    }

    [Fact]
    public async Task The_run_is_in_the_background_and_never_blocks_the_caller()
    {
        using var srv = Server(delayMs: 600);
        var svc = NewService();
        var sw = Stopwatch.StartNew();
        var task = svc.RefreshAsync(Model(srv), "zh-TW", Hsinchu, Players, false, default);
        var sheet = svc.Sheet("zh-TW", Hsinchu);
        Assert.True(sw.ElapsedMilliseconds < 300, $"took {sw.ElapsedMilliseconds} ms");
        Assert.False(sheet.IsLive);
        Assert.Equal(ResearchState.Running, svc.Status.State);
        Assert.False(svc.Due(true, true, "zh-TW", Hsinchu));         // one at a time
        await task;
        Assert.True(svc.Sheet("zh-TW", Hsinchu).IsLive);
    }

    [Fact]
    public async Task Nothing_runs_when_commentary_is_off_the_slot_is_off_the_city_is_empty_or_it_is_a_demo()
    {
        var svc = NewService();
        Assert.True(svc.Due(true, true, "zh-TW", Hsinchu));
        Assert.False(svc.Due(false, true, "zh-TW", Hsinchu));        // commentaryOn off
        Assert.False(svc.Due(true, false, "zh-TW", Hsinchu));        // research slot off
        Assert.False(svc.Due(true, true, "zh-TW", PartySetup.None)); // no city: no place is mentioned
        Assert.False(svc.Due(true, true, "zh-TW", Hsinchu, demo: true));
        var st = await svc.RefreshAsync(null, "zh-TW", Hsinchu, Players, true, default);       // no model object (slot off)
        Assert.Equal(ResearchFailure.NoModel, st.Failure);
        Assert.False(svc.Sheet("zh-TW", Hsinchu).IsLive);
        using var srv = Server();
        st = await svc.RefreshAsync(Model(srv), "zh-TW", PartySetup.None, Players, true, default);
        Assert.Equal(ResearchFailure.NoCity, st.Failure);
        Assert.Empty(srv.Seen_());
        Assert.False(File.Exists(CachePath));
    }

    [Fact]
    public async Task A_failed_run_publishes_nothing_pauses_ten_minutes_and_force_overrides()
    {
        using var srv = Server(failVerify: true);
        var svc = NewService();
        var st = await svc.RefreshAsync(Model(srv), "zh-TW", Hsinchu, Players, false, default);
        Assert.Equal(ResearchState.Failed, st.State);
        Assert.Equal(ResearchFailure.Model, st.Failure);
        Assert.False(svc.Sheet("zh-TW", Hsinchu).IsLive);            // an unverified sheet is never used
        Assert.False(File.Exists(CachePath));
        Assert.False(svc.Due(true, true, "zh-TW", Hsinchu));
        _now += TimeSpan.FromMinutes(11);
        Assert.True(svc.Due(true, true, "zh-TW", Hsinchu));

        srv.Handler = Server().Handler;                              // the network is back
        var st2 = await svc.RefreshAsync(Model(srv), "zh-TW", Hsinchu, Players, true, default);
        Assert.Equal(ResearchState.Ready, st2.State);
    }

    [Fact]
    public async Task Refresh_button_runs_again_even_with_a_fresh_cache()
    {
        using var srv = Server();
        var svc = NewService();
        await svc.RefreshAsync(Model(srv), "zh-TW", Hsinchu, Players, false, default);
        await svc.RefreshAsync(Model(srv), "zh-TW", Hsinchu, Players, false, default);     // reuses
        Assert.Equal(2, srv.Seen_().Length);
        _now += TimeSpan.FromMinutes(5);
        await svc.RefreshAsync(Model(srv), "zh-TW", Hsinchu, Players, true, default);      // the host presses the button
        Assert.Equal(4, srv.Seen_().Length);
        Assert.Equal(_now, svc.StatusFor("zh-TW", Hsinchu).UpdatedAt);
    }

    [Fact]
    public async Task Status_changes_are_announced()
    {
        using var srv = Server();
        var svc = NewService();
        int n = 0;
        svc.Changed += () => Interlocked.Increment(ref n);
        await svc.RefreshAsync(Model(srv), "zh-TW", Hsinchu, Players, false, default);
        await Task.Delay(200);
        Assert.True(n >= 2);          // running, ready
    }

    [Fact]
    public async Task A_corrupt_cache_file_is_ignored_and_replaced()
    {
        File.WriteAllText(CachePath, "{ not json");
        var svc = NewService();
        Assert.False(svc.Sheet("zh-TW", Hsinchu).IsLive);
        using var srv = Server();
        await svc.RefreshAsync(Model(srv), "zh-TW", Hsinchu, Players, false, default);
        Assert.True(NewService().Sheet("zh-TW", Hsinchu).IsLive);
    }

    [Fact]
    public async Task The_cache_keeps_only_the_newest_entries()
    {
        using var srv = Server();
        var svc = NewService();
        foreach (var city in new[] { "新竹", "台中", "高雄", "台南", "花蓮" })
        {
            await svc.RefreshAsync(Model(srv), "zh-TW", Hsinchu with { City = city }, Players, true, default);
            _now += TimeSpan.FromMinutes(1);
        }
        var cache = new ResearchCache(CachePath);
        Assert.Null(cache.Load("zh-TW", "新竹"));
        Assert.NotNull(cache.Load("zh-TW", "花蓮"));
    }
}
