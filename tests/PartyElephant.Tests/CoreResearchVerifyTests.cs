using System.Text.Json;
using PartyElephant.Core.Broadcast;

namespace PartyElephant.Tests;

public sealed class CoreResearchVerifyTests : IDisposable
{
    private readonly HttpClient _http = new();
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 19, 0, 0, TimeSpan.FromHours(8));
    private static readonly PartySetup Hsinchu = new("新竹", "星光公司", null, true);
    private static readonly string[] Players = ["小美", "阿明"];
    public void Dispose() => _http.Dispose();

    private AnthropicMessagesModel Model(FakeModelServer s) => new(_http, s.Base, "claude-haiku-5-5", "off", "fake-key", TimeSpan.FromSeconds(10));

    private static readonly string[] Texts =
    [
        "新竹聖誕市集到年底天天開放", "冬季燈飾在公園點亮到十點", "親子手作課這個週末免費報名", "咖啡館推出限定熱可可", "這幾天天氣暖和適合散步", "夜間市集有烤地瓜香味",
    ];
    private static string Url(int i) => $"https://s{i}.example.com/p";

    private static string ResearchAnswer(int n = 6) => "```json\n{\"facts\":[" + string.Join(",", Enumerable.Range(0, n).Select(i => JsonSerializer.Serialize(new
    {
        text = Texts[i], topic = "local", source_title = "t", source_url = Url(i), date = "2026/12/3~2027/1/1",
    }))) + "]}\n```";

    private static FakeModelServer.Reply Verdict(string json, IEnumerable<string> urls) =>
        new(200, FakeModelServer.SearchMessagesJson(json, urls, 3));

    private static bool IsVerify(FakeModelServer.Seen r) => r.Body.Contains("事實查核員") || r.Body.Contains("fact-checker");

    [Fact]
    public async Task Only_explicitly_kept_facts_survive_and_the_request_names_nobody()
    {
        using var srv = new FakeModelServer();
        var urls = Enumerable.Range(0, 6).Select(Url).ToArray();
        srv.Handler = r => IsVerify(r)
            ? Verdict("好的。{\"verdicts\":[{\"i\":0,\"keep\":true,\"why\":\"ok\"},{\"i\":1,\"keep\":false,\"why\":\"old\"},{\"i\":2,\"keep\":true},{\"i\":3,\"keep\":true},{\"i\":4,\"keep\":\"yes\"}]}", urls)
            : Verdict(ResearchAnswer(), urls);
        var run = await ResearchPipeline.RunAsync(Model(srv), "zh-TW", Hsinchu, Now, Players, default);

        Assert.True(run.Ok);
        Assert.Equal(6, run.Candidates);
        Assert.Equal(3, run.Verified);           // 1 said false, 4 is not a real true, 5 was not mentioned
        Assert.Equal([Texts[0], Texts[2], Texts[3]], run.Sheet!.Facts.Select(f => f.Text).ToArray());
        Assert.Equal(SheetOrigin.Live, run.Sheet.Origin);
        Assert.Equal(Now + TimeSpan.FromHours(8), run.Sheet.ExpiresAt);
        Assert.Equal("新竹", run.Sheet.City);

        var seen = srv.Seen_();
        Assert.Equal(2, seen.Length);
        Assert.False(IsVerify(seen[0]));
        Assert.True(IsVerify(seen[1]));
        Assert.Contains("web_search", seen[1].Body);             // the checker searches too
        Assert.Contains(Url(0), seen[1].Body);
        foreach (var r in seen) foreach (var secret in new[] { "小美", "阿明", "星光公司" }) Assert.DoesNotContain(secret, r.Body);
        Assert.True(run.CostUsd > 0.04);
        Assert.Equal(3 + 3, run.Searches);
    }

    [Fact]
    public async Task Verification_failure_publishes_nothing()
    {
        using var srv = new FakeModelServer();
        var urls = Enumerable.Range(0, 6).Select(Url).ToArray();
        srv.Handler = r => IsVerify(r) ? new FakeModelServer.Reply(500, "{}") : Verdict(ResearchAnswer(), urls);
        var run = await ResearchPipeline.RunAsync(Model(srv), "zh-TW", Hsinchu, Now, Players, default);
        Assert.False(run.Ok);
        Assert.Null(run.Sheet);
        Assert.Equal(ResearchFailure.Model, run.Failure);
        Assert.Equal(ModelFailure.Server, run.Model);
    }

    [Fact]
    public async Task An_answer_without_verdicts_publishes_nothing()
    {
        using var srv = new FakeModelServer();
        var urls = Enumerable.Range(0, 6).Select(Url).ToArray();
        srv.Handler = r => IsVerify(r) ? Verdict("They all look fine to me.", urls) : Verdict(ResearchAnswer(), urls);
        var run = await ResearchPipeline.RunAsync(Model(srv), "zh-TW", Hsinchu, Now, Players, default);
        Assert.Null(run.Sheet);
        Assert.Equal(ResearchFailure.NotVerified, run.Failure);
    }

    [Fact]
    public async Task Fewer_than_three_confirmed_facts_publish_nothing()
    {
        using var srv = new FakeModelServer();
        var urls = Enumerable.Range(0, 6).Select(Url).ToArray();
        srv.Handler = r => IsVerify(r) ? Verdict("{\"verdicts\":[{\"i\":0,\"keep\":true},{\"i\":1,\"keep\":true}]}", urls) : Verdict(ResearchAnswer(), urls);
        var run = await ResearchPipeline.RunAsync(Model(srv), "zh-TW", Hsinchu, Now, Players, default);
        Assert.Null(run.Sheet);
        Assert.Equal(ResearchFailure.TooFew, run.Failure);
        Assert.Equal(2, run.Verified);
    }

    [Fact]
    public async Task Too_few_candidates_skip_the_verification_request()
    {
        using var srv = new FakeModelServer();
        var urls = Enumerable.Range(0, 6).Select(Url).ToArray();
        srv.Handler = r => Verdict(ResearchAnswer(2), urls);
        var run = await ResearchPipeline.RunAsync(Model(srv), "zh-TW", Hsinchu, Now, Players, default);
        Assert.Equal(ResearchFailure.TooFew, run.Failure);
        Assert.Single(srv.Seen_());
    }

    [Fact]
    public async Task A_research_failure_never_reaches_the_checker()
    {
        using var srv = new FakeModelServer();
        srv.Handler = r => new FakeModelServer.Reply(401, "{}");
        var run = await ResearchPipeline.RunAsync(Model(srv), "zh-TW", Hsinchu, Now, Players, default);
        Assert.Equal(ModelFailure.Unauthorized, run.Model);
        Assert.Single(srv.Seen_());
    }

    [Fact]
    public async Task A_fact_that_names_a_player_is_not_sent_to_the_checker()
    {
        using var srv = new FakeModelServer();
        srv.Handler = r => Verdict("{\"verdicts\":[{\"i\":0,\"keep\":true},{\"i\":1,\"keep\":true}]}", [Url(0), Url(1)]);
        var facts = new[]
        {
            new ResearchFact("小美公園的聖誕燈飾每晚亮到十點", Url(0), "local", Now),
            new ResearchFact("新竹聖誕市集到年底天天開放", Url(1), "local", Now),
        };
        var v = await new ResearchVerifier(Model(srv), "zh-TW").VerifyAsync(facts, Hsinchu, Now, Players, default);
        Assert.DoesNotContain("小美", Assert.Single(srv.Seen_()).Body);
        Assert.Equal([facts[1]], v.Kept);          // number 1 only: the unsafe fact kept its own number but was not sent
    }

    [Fact]
    public async Task English_pipeline_works_and_keeps_digits_as_written()
    {
        using var srv = new FakeModelServer();
        var urls = Enumerable.Range(0, 3).Select(Url).ToArray();
        string[] en = ["The Hsinchu Christmas market is open every day until the new year", "Lights in the city park stay on until ten at night", "The weekend craft class for children is free to join"];
        string answer = "{\"facts\":[" + string.Join(",", en.Select((t, i) => JsonSerializer.Serialize(new { text = t + " 3 stalls", topic = "local", source_url = urls[i], date = "unknown" }))) + "]}";
        srv.Handler = r => IsVerify(r)
            ? Verdict("{\"verdicts\":[{\"i\":0,\"keep\":true},{\"i\":1,\"keep\":true},{\"i\":2,\"keep\":true}]}", urls)
            : Verdict(answer, urls);
        var run = await ResearchPipeline.RunAsync(Model(srv), "en", Hsinchu, Now, Players, default);
        Assert.True(run.Ok);
        Assert.Contains("3 stalls", run.Sheet!.Facts[0].Text);
    }

    [Theory]
    [InlineData("{\"verdicts\":[{\"i\":0,\"keep\":true}]}", 1)]
    [InlineData("```json\n{\"verdicts\":[{\"i\":2,\"keep\":true},{\"i\":3,\"keep\":false}]}\n```", 1)]
    [InlineData("{\"verdicts\":[]}", 0)]
    public void Verdicts_parse(string text, int kept) => Assert.Equal(kept, ResearchVerifier.Verdicts(text)!.Count);

    [Fact]
    public void Verdicts_without_the_key_is_null() => Assert.Null(ResearchVerifier.Verdicts("{\"facts\":[]}"));

    [Fact]
    public async Task A_checker_that_found_no_pages_confirms_nothing()
    {
        using var srv = new FakeModelServer();
        var urls = Enumerable.Range(0, 6).Select(Url).ToArray();
        srv.Handler = r => IsVerify(r)
            ? Verdict("{\"verdicts\":[{\"i\":0,\"keep\":true},{\"i\":1,\"keep\":true},{\"i\":2,\"keep\":true}]}", [])
            : Verdict(ResearchAnswer(), urls);
        var run = await ResearchPipeline.RunAsync(Model(srv), "zh-TW", Hsinchu, Now, Players, default);
        Assert.Null(run.Sheet);
        Assert.Equal(ResearchFailure.NotVerified, run.Failure);
    }
}
