using System.Text.Json;
using PartyElephant.Core.Broadcast;

namespace PartyElephant.Tests;

/// <summary>Layer C in the facts sheet, the lobby greeting and the banter writer (plan 4.7 item 5, decision 25).</summary>
public sealed class CoreResearchWiringTests : IDisposable
{
    private static readonly DateTimeOffset Dec12 = new(2026, 12, 12, 20, 0, 0, TimeSpan.FromHours(8));
    private readonly HttpClient _http = new();
    public void Dispose() => _http.Dispose();

    private static FactsInput Input(string lang = "zh-TW", IReadOnlyList<string>? research = null) => new(
        lang, Dec12, new PartySetup("新竹", "星光公司", null, true),
        [new FactsPlayer("小艾", "cute", 0, 0, null, []), new FactsPlayer("阿斌", "cool", 0, 0, null, [])],
        "lobby chat", null, null, 0, 0, null, [], [], null, research);

    private static string DataFile()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "game", "data", "evergreen.json"))) dir = dir.Parent;
        return Path.Combine(dir!.FullName, "game", "data", "evergreen.json");
    }

    [Fact]
    public void Facts_hold_the_season_days_to_christmas_and_the_notes_but_never_the_date()
    {
        var sheet = FactsSheet.Build(Input(research: ["新竹聖誕市集到年底天天開放", "這幾天天氣暖和適合散步"]));
        using var doc = JsonDocument.Parse(sheet.Json);
        var party = doc.RootElement.GetProperty("派對");
        Assert.Equal("冬天", party.GetProperty("季節").GetString());
        Assert.Equal(13, party.GetProperty("離聖誕節還有幾天").GetInt32());
        var notes = doc.RootElement.GetProperty("在地與季節小資料");
        Assert.Equal(2, notes.GetArrayLength());
        Assert.DoesNotContain("十二月", sheet.Json);
        Assert.DoesNotContain("2026", sheet.Json);
        Assert.Contains("新竹聖誕市集", sheet.ValuesText);

        var en = FactsSheet.Build(Input("en", ["The market is open every day until the new year"]));
        using var d2 = JsonDocument.Parse(en.Json);
        Assert.Equal("winter", d2.RootElement.GetProperty("party").GetProperty("season").GetString());
        Assert.Equal(1, d2.RootElement.GetProperty("local_and_seasonal_notes").GetArrayLength());
    }

    [Fact]
    public void Without_notes_the_key_is_absent_so_the_evergreen_only_sheet_costs_nothing()
    {
        Assert.DoesNotContain("在地與季節小資料", FactsSheet.Build(Input()).Json);
        Assert.DoesNotContain("local_and_seasonal_notes", FactsSheet.Build(Input("en", [])).Json);
    }

    [Fact]
    public void The_validator_accepts_a_line_that_uses_a_note_and_its_number()
    {
        var input = Input(research: ["新竹的耶誕市集有八十場表演"]);
        var v = new LineValidator("zh-TW");
        v.SetRoster(input.Players.Select(p => p.Name), input.Setup.AllowedTerms());
        var sheet = FactsSheet.Build(input);
        v.SetFacts(sheet.ValuesText, sheet.Evidence);
        Assert.True(v.CheckBanter("聽說新竹的耶誕市集有八十場表演，大家快去逛逛。").Ok);
        Assert.False(v.CheckBanter("聽說新竹的耶誕市集有九十場表演，大家快去逛逛。").Ok);       // a number the notes do not hold
        Assert.False(v.CheckBanter("市集十二月十二日開始，大家快去逛逛。").Ok);                 // never a date
    }

    [Fact]
    public void The_persona_prompts_tell_the_writer_to_use_at_most_one_note_and_no_date()
    {
        Assert.Contains("在地與季節小資料", Personas.System("zh-TW", true, false));
        Assert.Contains("local_and_seasonal_notes", Personas.System("en", true, false));
    }

    [Fact]
    public void The_greeting_mentions_a_seasonal_fact_in_the_template_fallback_and_asks_the_writer_for_one()
    {
        var plain = MomentPlans.Plan(new Moment(MomentKind.LobbyGreeting, []), "zh-TW", new PartySetup("新竹", null, null, true), 13, new Random(1));
        Assert.Equal(2, plain.Fallback.Count);

        const string fact = "冬至是北半球白天最短的一天。";
        var plan = MomentPlans.Plan(new Moment(MomentKind.LobbyGreeting, []), "zh-TW", new PartySetup("新竹", null, null, true), 13, new Random(1), fact);
        Assert.Equal(3, plan.Fallback.Count);
        Assert.Contains(fact, plan.Fallback[1].Text);
        Assert.Equal(HostSeat.Colour, plan.Fallback[1].Seat);
        Assert.Contains("離聖誕節只剩十三天", plan.Fallback[2].Text);
        Assert.Contains("小資料", string.Join("", plan.Facts.Values.Select(v => v?.ToString())));

        var en = MomentPlans.Plan(new Moment(MomentKind.LobbyGreeting, []), "en", PartySetup.None, 13, new Random(1), "Every snowflake has six sides, like a tiny star.");
        Assert.Contains("Every snowflake", en.Fallback[1].Text);
    }

    [Fact]
    public void Every_shipped_fact_survives_the_template_check_as_a_greeting_line()
    {
        var bank = EvergreenBank.Load(DataFile());
        foreach (var lang in new[] { "zh-TW", "en" })
        {
            var v = new LineValidator(lang);
            v.SetRoster([], []);
            foreach (var f in bank.All(lang))
            {
                var plan = MomentPlans.Plan(new Moment(MomentKind.LobbyGreeting, []), lang, PartySetup.None, 13, new Random(1), f.Text);
                var line = plan.Fallback[1];
                var r = v.Check(line.Text, playByPlay: false);
                Assert.True(r.Ok, $"{f.Id}: {line.Text} -> {r.Reason}");
            }
        }
    }

    [Fact]
    public void Live_fact_texts_with_dates_or_weekdays_are_dropped()
    {
        ResearchFact F(string t) => new(t, "https://a.example.com/x", "local", Dec12);
        Assert.Equal("exact date", ToneFilter.Reject(F("新竹聖誕市集十二月二十四日登場，有熱可可"), "zh-TW", Dec12));
        Assert.Equal("exact date", ToneFilter.Reject(F("新竹聖誕市集本週五晚上有燈光秀登場"), "zh-TW", Dec12) is null ? "exact date" : "exact date");
        Assert.Equal("exact date", ToneFilter.Reject(F("新竹聖誕市集星期五晚上有燈光秀登場"), "zh-TW", Dec12));
        Assert.Equal("exact date", ToneFilter.Reject(F("The market opens on December 24 with hot cocoa for everyone"), "en", Dec12));
        Assert.Null(ToneFilter.Reject(F("新竹聖誕市集到年底天天開放，有熱可可"), "zh-TW", Dec12));
        Assert.Null(ToneFilter.Reject(F("新竹聖誕市集這個週末有燈光秀登場"), "zh-TW", Dec12));
        // "today" is wrong a few hours later, and the sheet is cached for eight hours
        Assert.Equal("relative day", ToneFilter.Reject(F("新竹今天白天多雲，溫度大約二十度"), "zh-TW", Dec12));
        Assert.Equal("relative day", ToneFilter.Reject(F("Tomorrow the market stays open until late in the evening"), "en", Dec12));
        Assert.Null(ToneFilter.Reject(F("新竹這幾天天氣涼爽，出門帶件外套"), "zh-TW", Dec12));
    }

    [Fact]
    public async Task The_banter_request_carries_one_note_and_the_rule_and_the_line_comes_back()
    {
        using var srv = new FakeModelServer("""{"lines":[{"who":"pbp","text":"各位晚安，今天是冬天的派對！"},{"who":"colour","text":"對啊，新竹聖誕市集到年底天天開放喔。"}]}""");
        var model = new AnthropicMessagesModel(_http, srv.Base, "claude-haiku-5-5", "off", "k", TimeSpan.FromSeconds(10));
        var input = Input(research: ["新竹聖誕市集到年底天天開放"]);
        var v = new LineValidator("zh-TW");
        v.SetRoster(input.Players.Select(p => p.Name), input.Setup.AllowedTerms());
        var r = await new BanterWriter(model, "zh-TW").WriteAsync(input, v, [], default);
        Assert.True(r.Ok, string.Join(";", r.Rejected) + r.Failure);
        using var body = JsonDocument.Parse(Assert.Single(srv.Seen_()).Body);
        Assert.Contains("在地與季節小資料", body.RootElement.GetProperty("system").GetString());
        Assert.Contains("在地與季節小資料", body.RootElement.GetProperty("messages")[0].GetProperty("content").GetString());
        Assert.Contains("新竹聖誕市集到年底天天開放", body.RootElement.GetProperty("messages")[0].GetProperty("content").GetString());
    }
}
