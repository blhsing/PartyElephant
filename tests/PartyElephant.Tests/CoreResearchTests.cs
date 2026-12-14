using System.Text.Json;
using PartyElephant.Core.Broadcast;

namespace PartyElephant.Tests;

public sealed class CoreResearchTests : IDisposable
{
    private readonly HttpClient _http = new();
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pe_research_tests", Guid.NewGuid().ToString("N"));
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 19, 0, 0, TimeSpan.FromHours(8));
    private static readonly PartySetup Hsinchu = new("新竹", "星光公司", null, true);
    private static readonly string[] Players = ["小美", "阿明", "Ben"];

    public CoreResearchTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { _http.Dispose(); try { Directory.Delete(_dir, true); } catch { } }

    private static string Fact(string text, string url, string topic = "local", string date = "2026/12/3~2027/1/1") =>
        JsonSerializer.Serialize(new { text, topic, source_title = "來源", source_url = url, date });

    private static string Answer(params string[] facts) => "我先整理一下。\n```json\n{\"facts\":[" + string.Join(",", facts) + "]}\n```";

    private AnthropicMessagesModel Model(FakeModelServer s, string reasoning = "off") =>
        new(_http, s.Base, "claude-haiku-5-5", reasoning, "fake-key-0001", TimeSpan.FromSeconds(10));

    // ---------------------------------------------------------------- tone filter, stale dates, digits

    [Theory]
    [InlineData("新竹的聖誕市集本週末開市", false)]
    [InlineData("市區發生車禍造成兩人受傷", true)]
    [InlineData("颱風即將登陸", true)]
    [InlineData("警方破獲詐騙集團", true)]
    [InlineData("市長出席點燈儀式", true)]
    [InlineData("流感疫情升溫", true)]
    [InlineData("冬至要吃湯圓", false)]
    public void Tone_filter_drops_heavy_topics_in_zh(string text, bool heavy) => Assert.Equal(heavy, ToneFilter.IsHeavy(text, "zh-TW"));

    [Theory]
    [InlineData("The Christmas market opens this weekend with lights and cocoa", false)]
    [InlineData("A man died in a house fire downtown", true)]
    [InlineData("Election results are in", true)]
    [InlineData("Police arrested two scammers", true)]
    [InlineData("Snow is unlikely but it will be chilly", false)]
    public void Tone_filter_drops_heavy_topics_in_en(string text, bool heavy) => Assert.Equal(heavy, ToneFilter.IsHeavy(text, "en"));

    [Fact]
    public void Reject_checks_source_length_hearsay_latin_and_stale()
    {
        ResearchFact F(string t, string? url = "https://example.com/a", string? date = null) => new(t, url, "local", Now, date);
        Assert.Null(ToneFilter.Reject(F("新竹的聖誕市集本週末開市，有熱可可"), "zh-TW", Now));
        Assert.Equal("no source", ToneFilter.Reject(F("新竹的聖誕市集本週末開市，有熱可可", null), "zh-TW", Now));
        Assert.Equal("no source", ToneFilter.Reject(F("新竹的聖誕市集本週末開市，有熱可可", "http://example.com/a"), "zh-TW", Now));
        Assert.Equal("no source", ToneFilter.Reject(F("新竹的聖誕市集本週末開市，有熱可可", "https://127.0.0.1/a"), "zh-TW", Now));
        Assert.Equal("unverifiable", ToneFilter.Reject(F("聽說新竹的聖誕市集本週末開市，有熱可可"), "zh-TW", Now));
        Assert.Equal("latin letters", ToneFilter.Reject(F("新竹的LED聖誕樹本週末亮燈，非常好看"), "zh-TW", Now));
        Assert.Equal("length", ToneFilter.Reject(F("太短"), "zh-TW", Now));
        Assert.Equal("stale", ToneFilter.Reject(F("新竹的聖誕市集有熱可可和手作", date: "2026/12/3~12/6"), "zh-TW", Now));
        Assert.Null(ToneFilter.Reject(F("新竹的聖誕市集有熱可可和手作", date: "2026/12/3~2027/1/1"), "zh-TW", Now));
        Assert.Null(ToneFilter.Reject(F("The market has hot cocoa and handmade gifts all month", date: "2026/12/12"), "en", Now));
    }

    [Theory]
    [InlineData("2026/12/3~12/6", 2026, 12, 6)]
    [InlineData("2026/12/20～2027/1/3", 2027, 1, 3)]
    [InlineData("2026/12/28~1/3", 2027, 1, 3)]
    [InlineData("2026年12月5日", 2026, 12, 5)]
    [InlineData("2026-12-11", 2026, 12, 11)]
    public void Stale_date_reads_the_end_of_a_range(string text, int y, int m, int d) => Assert.Equal(new DateTime(y, m, d), StaleDate.LastDate(text));

    [Fact]
    public void Stale_date_without_a_date_is_not_stale()
    {
        Assert.Null(StaleDate.LastDate("unknown"));
        Assert.Null(StaleDate.LastDate(null));
        Assert.False(StaleDate.IsStale("未知", Now));
        Assert.True(StaleDate.IsStale("2026/12/11", Now));
        Assert.False(StaleDate.IsStale("2026/12/12", Now));
    }

    [Theory]
    [InlineData("12月3日", "十二月三日")]
    [InlineData("2026年", "二〇二六年")]
    [InlineData("平均7.6天降雨", "平均七點六天降雨")]
    [InlineData("超過80處燈飾", "超過八十處燈飾")]
    [InlineData("2天", "兩天")]
    [InlineData("有1,500人參加", "有一千五百人參加")]
    [InlineData("12000盞", "一萬二千盞")]
    [InlineData("台北101", "台北一百零一")]
    public void Digits_are_spelled_in_chinese(string input, string expected) => Assert.Equal(expected, ChineseDigits.Spell(input));

    // ---------------------------------------------------------------- the request

    [Fact]
    public async Task Request_uses_search_tool_thinking_off_and_the_city_but_no_name()
    {
        using var srv = new FakeModelServer();
        string url = "https://news.example.com/christmas";
        srv.Handler = r => new FakeModelServer.Reply(200, FakeModelServer.SearchMessagesJson(Answer(Fact("新竹的聖誕市集到年底每天開放，有熱可可和手作", url)), [url]));
        var w = new ResearchWriter(Model(srv), "zh-TW");
        var step = await w.ResearchAsync(Hsinchu, Now, Players, default);

        var req = Assert.Single(srv.Seen_());
        Assert.Equal("/v1/messages", req.Path);
        Assert.Equal("fake-key-0001", req.Headers["x-api-key"]);
        using var body = JsonDocument.Parse(req.Body);
        var root = body.RootElement;
        Assert.Equal("disabled", root.GetProperty("thinking").GetProperty("type").GetString());
        var tool = root.GetProperty("tools")[0];
        Assert.Equal("web_search_20250305", tool.GetProperty("type").GetString());
        Assert.Equal("web_search", tool.GetProperty("name").GetString());
        Assert.Equal(5, tool.GetProperty("max_uses").GetInt32());
        Assert.Equal("新竹", tool.GetProperty("user_location").GetProperty("city").GetString());
        // nothing personal anywhere in the request, in either place it could hide
        foreach (var secret in new[] { "小美", "阿明", "Ben", "星光公司" }) Assert.DoesNotContain(secret, req.Body);
        var user = root.GetProperty("messages")[0].GetProperty("content").GetString()!;
        Assert.Contains("新竹", user);
        Assert.Contains("2026年12月12日", user);
        Assert.Contains("新竹 聖誕活動 2026年12月", user);       // the queries come from ResearchGuard

        Assert.True(step.Ok);
        var f = Assert.Single(step.Facts);
        Assert.Equal(url, f.SourceUrl);
        Assert.Equal(Now, f.Fetched);
        Assert.Equal(2, step.Searches);
        Assert.True(step.CostUsd > 0.02 && step.CostUsd < 0.2);
    }

    [Fact]
    public async Task English_request_is_in_english()
    {
        using var srv = new FakeModelServer();
        string url = "https://news.example.com/lights";
        srv.Handler = r => new FakeModelServer.Reply(200, FakeModelServer.SearchMessagesJson(Answer(Fact("The Hsinchu Christmas market has hot cocoa and handmade gifts all month", url)), [url]));
        var step = await new ResearchWriter(Model(srv), "en").ResearchAsync(Hsinchu, Now, Players, default);
        using var body = JsonDocument.Parse(Assert.Single(srv.Seen_()).Body);
        Assert.Contains("December 12, 2026", body.RootElement.GetProperty("messages")[0].GetProperty("content").GetString());
        Assert.Contains("English", body.RootElement.GetProperty("system").GetString());
        Assert.True(step.Ok);
    }

    [Fact]
    public async Task A_city_that_is_a_player_name_is_never_sent()
    {
        using var srv = new FakeModelServer();
        var step = await new ResearchWriter(Model(srv), "zh-TW").ResearchAsync(new PartySetup("小美", null, null, true), Now, Players, default);
        Assert.Equal(ResearchFailure.Unsafe, step.Failure);
        Assert.Empty(srv.Seen_());
    }

    [Fact]
    public async Task No_city_means_no_request()
    {
        using var srv = new FakeModelServer();
        var step = await new ResearchWriter(Model(srv), "zh-TW").ResearchAsync(PartySetup.None, Now, Players, default);
        Assert.Equal(ResearchFailure.NoCity, step.Failure);
        Assert.Empty(srv.Seen_());
    }

    [Fact]
    public async Task Candidates_are_filtered_by_tone_source_staleness_and_duplicates()
    {
        using var srv = new FakeModelServer();
        string a = "https://a.example.com/1", b = "https://b.example.com/2", c = "https://c.example.com/3", d = "https://d.example.com/4", made = "https://invented.example.com/x";
        string answer = Answer(
            Fact("新竹聖誕市集到年底每天開放，有熱可可和手作", a),
            Fact("新竹的冬天常有東北季風，記得帶外套出門", b, "weather", "unknown"),
            Fact("市區昨天發生車禍造成兩人受傷，請小心", c),
            Fact("新竹公園的耶誕燈飾每晚點亮到十點", made),
            Fact("新竹車站前的耶誕市集上週結束了喔，下次請早", d, "local", "2026/12/3~12/6"),
            Fact("新竹聖誕市集到年底每天開放，有熱可可和手作！", a),
            Fact("新竹的燈會歷史悠久，是全台灣有名的活動", d, "trivia"));
        srv.Handler = r => new FakeModelServer.Reply(200, FakeModelServer.SearchMessagesJson(answer, [a, b, c, d]));
        var step = await new ResearchWriter(Model(srv), "zh-TW").ResearchAsync(Hsinchu, Now, Players, default);
        Assert.True(step.Ok);
        Assert.Equal(3, step.Facts.Count);
        Assert.Equal(4, step.Dropped);
        Assert.Contains("tone", step.Reasons);
        Assert.Contains("source not in the search results", step.Reasons);
        Assert.Contains("stale", step.Reasons);
        Assert.Contains("duplicate", step.Reasons);
        Assert.Equal("weather", step.Facts[1].Topic);
        Assert.Null(step.Facts[1].SourceDate);
    }

    [Fact]
    public async Task At_most_ten_facts_are_kept()
    {
        using var srv = new FakeModelServer();
        var urls = Enumerable.Range(0, 12).Select(i => $"https://s{i}.example.com/p").ToArray();
        string[] texts = ["新竹聖誕市集到年底天天開放", "冬季燈飾在公園點亮到十點", "親子手作課這個週末免費報名", "咖啡館推出限定熱可可", "這幾天天氣暖和適合散步", "夜間市集有烤地瓜香味", "音樂廳週五有合唱團表演", "糖果屋造型蛋糕大受歡迎", "雪人展覽擺在火車站前", "毛線帽編織坊教大家織圍巾", "薑餅人彩繪攤位排滿小朋友", "動物園推出聖誕老公公導覽"];
        var facts = urls.Take(12).Select((u, i) => Fact(texts[i], u)).ToArray();
        srv.Handler = r => new FakeModelServer.Reply(200, FakeModelServer.SearchMessagesJson(Answer(facts), urls));
        var step = await new ResearchWriter(Model(srv), "zh-TW").ResearchAsync(Hsinchu, Now, Players, default);
        Assert.Equal(10, step.Facts.Count);
        Assert.Contains("over the limit", step.Reasons);
    }

    [Fact]
    public async Task Facts_are_dropped_when_the_search_returned_no_pages()
    {
        using var srv = new FakeModelServer();
        srv.Handler = r => new FakeModelServer.Reply(200, FakeModelServer.SearchMessagesJson(Answer(Fact("新竹的聖誕市集到年底每天開放，有熱可可", "https://a.example.com/1")), []));
        var step = await new ResearchWriter(Model(srv), "zh-TW").ResearchAsync(Hsinchu, Now, Players, default);
        Assert.Equal(ResearchFailure.BadReply, step.Failure);
        Assert.Empty(step.Facts);
    }

    [Fact]
    public async Task A_refused_search_tool_is_retried_with_the_other_version()
    {
        using var srv = new FakeModelServer();
        string url = "https://news.example.com/christmas";
        srv.Handler = r => r.Body.Contains("web_search_20250305")
            ? new FakeModelServer.Reply(400, "{\"error\":{\"message\":\"sk-secret-should-not-be-copied\"}}")
            : new FakeModelServer.Reply(200, FakeModelServer.SearchMessagesJson(Answer(Fact("新竹的聖誕市集到年底每天開放，有熱可可和手作", url)), [url]));
        var step = await new ResearchWriter(Model(srv), "zh-TW").ResearchAsync(Hsinchu, Now, Players, default);
        Assert.True(step.Ok);
        Assert.Equal(2, srv.Seen_().Length);
        Assert.Contains("web_search_20260209", srv.Seen_()[1].Body);
    }

    [Fact]
    public async Task A_search_that_found_no_pages_is_retried_with_the_other_tool_and_a_second_failure_gives_nothing()
    {
        // what the real gateway did on 2026-12-13 with the newer tool: HTTP 200, every search an error, no pages
        using var srv = new FakeModelServer();
        string url = "https://news.example.com/christmas";
        string good = FakeModelServer.SearchMessagesJson(Answer(Fact("新竹的聖誕市集到年底每天開放，有熱可可和手作", url)), [url]);
        string errors = FakeModelServer.SearchMessagesJson("The searches failed.", []);
        srv.Handler = r => new FakeModelServer.Reply(200, r.Body.Contains("web_search_20250305") ? errors : good);
        var step = await new ResearchWriter(Model(srv), "zh-TW").ResearchAsync(Hsinchu, Now, Players, default);
        Assert.True(step.Ok);
        Assert.Equal(2, srv.Seen_().Length);

        srv.Requests.Clear();
        srv.Handler = r => new FakeModelServer.Reply(200, errors);
        var none = await new ResearchWriter(Model(srv), "zh-TW").ResearchAsync(Hsinchu, Now, Players, default);
        Assert.False(none.Ok);
        Assert.Equal(ResearchFailure.BadReply, none.Failure);
        Assert.Equal(2, srv.Seen_().Length);        // one try with each tool, no more
    }

    [Theory]
    [InlineData(401, ModelFailure.Unauthorized)]
    [InlineData(429, ModelFailure.RateLimited)]
    [InlineData(500, ModelFailure.Server)]
    public async Task Provider_errors_become_a_failure_without_text(int status, ModelFailure expected)
    {
        using var srv = new FakeModelServer();
        srv.Handler = r => new FakeModelServer.Reply(status, "{\"error\":\"sk-leak-1234\"}");
        var step = await new ResearchWriter(Model(srv), "zh-TW").ResearchAsync(Hsinchu, Now, Players, default);
        Assert.Equal(ResearchFailure.Model, step.Failure);
        Assert.Equal(expected, step.Model);
    }

    [Fact]
    public async Task A_slow_provider_times_out()
    {
        using var srv = new FakeModelServer();
        srv.Handler = r => new FakeModelServer.Reply(200, "{}", 1500);
        var m = new AnthropicMessagesModel(_http, srv.Base, "claude-haiku-5-5", "off", "k", TimeSpan.FromMilliseconds(300));
        var step = await new ResearchWriter(m, "zh-TW").ResearchAsync(Hsinchu, Now, Players, default);
        Assert.Equal(ModelFailure.Timeout, step.Model);
    }

    [Fact]
    public async Task The_openai_slot_searches_too()
    {
        using var srv = new FakeModelServer();
        string url = "https://news.example.com/christmas";
        string text = Answer(Fact("新竹的聖誕市集到年底每天開放，有熱可可和手作", url));
        srv.Handler = r => new FakeModelServer.Reply(200, JsonSerializer.Serialize(new
        {
            status = "completed",
            output = new object[]
            {
                new { type = "web_search_call", action = new { type = "search", query = "q", sources = new[] { new { url } } } },
                new { type = "message", content = new[] { new { type = "output_text", text, annotations = Array.Empty<object>() } } },
            },
            usage = new { input_tokens = 30000, output_tokens = 1500 },
        }));
        var m = new OpenAiResponsesModel(_http, srv.Base, "gpt-6-luna", "low", "fake", TimeSpan.FromSeconds(10));
        var step = await new ResearchWriter(m, "zh-TW").ResearchAsync(Hsinchu, Now, Players, default);
        Assert.True(step.Ok);
        using var body = JsonDocument.Parse(Assert.Single(srv.Seen_()).Body);
        Assert.Equal("web_search", body.RootElement.GetProperty("tools")[0].GetProperty("type").GetString());
        Assert.Equal(1, step.Searches);
        Assert.Equal(url, Assert.Single(step.Facts).SourceUrl);
    }

    [Fact]
    public async Task The_openai_slot_streams_and_reads_the_final_response_of_the_stream()
    {
        using var srv = new FakeModelServer();
        var done = JsonSerializer.Serialize(new
        {
            type = "response.completed",
            response = new
            {
                status = "completed",
                output = new object[] { new { type = "message", content = new[] { new { type = "output_text", text = "聖誕快樂，衝啊！" } } } },
                usage = new { input_tokens = 29, output_tokens = 46 },
            },
        });
        srv.Handler = r => new FakeModelServer.Reply(200,
            "event: response.created\ndata: {\"type\":\"response.created\"}\n\n" +
            "event: response.output_text.delta\ndata: {\"type\":\"response.output_text.delta\",\"delta\":\"聖誕\"}\n\n" +
            "event: response.completed\ndata: " + done + "\n\n");
        var m = new OpenAiResponsesModel(_http, srv.Base, "gpt-6-luna", "low", null, TimeSpan.FromSeconds(10));
        var reply = await m.CompleteAsync("host", "line", 200, default);
        Assert.True(reply.Ok);
        Assert.Equal("聖誕快樂，衝啊！", reply.Text);
        Assert.Equal(46, reply.OutputTokens);
        using var body = JsonDocument.Parse(Assert.Single(srv.Seen_()).Body);
        Assert.True(body.RootElement.GetProperty("stream").GetBoolean());

        srv.Handler = r => new FakeModelServer.Reply(200, "event: response.created\ndata: {\"type\":\"response.created\"}\n\n");
        Assert.Equal(ModelFailure.BadReply, (await m.CompleteAsync("host", "line", 200, default)).Failure);   // cut off before the end
    }

    [Fact]
    public void Search_slots_force_thinking_off_for_haiku()
    {
        var store = new EndpointStore(Path.Combine(_dir, "e.json"), new DpapiKeyProtector());
        store.Update(c => c with { Anthropic = c.Anthropic with { Enabled = true, Reasoning = "high" } });
        Assert.NotNull(TextModels.CreateSearch(store, SlotIds.Anthropic, _http));
        store.Update(c => c with { Anthropic = c.Anthropic with { Enabled = false } });
        Assert.Null(TextModels.CreateSearch(store, SlotIds.Anthropic, _http));
    }

    [Fact]
    public async Task Plain_requests_still_carry_no_tools()
    {
        using var srv = new FakeModelServer();
        await Model(srv).CompleteAsync("sys", "hi", 50, default);
        Assert.DoesNotContain("tools", Assert.Single(srv.Seen_()).Body);
    }
}
