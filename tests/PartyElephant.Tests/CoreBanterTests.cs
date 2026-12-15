using System.Text.Json;
using PartyElephant.Core;
using PartyElephant.Core.Broadcast;

namespace PartyElephant.Tests;

public sealed class CoreBanterTests : IDisposable
{
    private static readonly DateTimeOffset Dec7 = new(2026, 12, 7, 20, 0, 0, TimeSpan.Zero);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pe_banter_tests", Guid.NewGuid().ToString("N"));
    private readonly HttpClient _http = new();

    public void Dispose() { _http.Dispose(); try { Directory.Delete(_dir, true); } catch { } }

    private static PlayerRecord Rec(int games = 12, int wins = 3, int podiums = 5) =>
        new() { Name = "小艾", GamesPlayed = games, Wins = wins, Podiums = podiums, BestRank = 1, BestRankField = 4, LastSeen = Dec7.AddDays(-14), Avatars = new() { ["f-cute-01"] = 3 } };

    private static FactsInput Input(string lang = "zh-TW", PartySetup? setup = null, IReadOnlyCollection<string>? evidence = null,
        IReadOnlyDictionary<string, object?>? moment = null, PlayerRecord? history = null) => new(
        lang, Dec7, setup ?? new PartySetup("新竹", "Acme", null, true),
        [new FactsPlayer("小艾", "cute", 12, 1, history, ["第二局滑翔學院：第二名"]), new FactsPlayer("阿斌", "cool", 8, 2, null, []), new FactsPlayer("電電", "evil", 5, 3, null, [])],
        "quiet tip", "滑翔學院", "躲開障礙飛得最久", 3, 8, moment, evidence ?? [], []);

    private static LineValidator Validator(FactsInput i, bool jokes = true)
    {
        var v = new LineValidator(i.Lang);
        v.SetRoster(i.Players.Select(p => p.Name), i.Setup.AllowedTerms());
        var sheet = FactsSheet.Build(i);
        v.SetFacts(sheet.ValuesText, sheet.Evidence);
        v.SetNameJokes(jokes);
        return v;
    }

    // ---------------------------------------------------------------- the validator's banter rules

    [Theory]
    [InlineData("小艾今天手氣不錯，這局穩了啦。", true)]
    [InlineData("歡迎來到Acme的聖誕派對，新竹的朋友們！", true)]
    [InlineData("阿艾今天手氣不錯。", false)]                       // altered name (小艾 → 阿艾)
    [InlineData("斌斌看起來很緊張。", false)]                        // altered name (阿斌 → 斌斌)
    [InlineData("小明今天也來了。", false)]                          // a person nobody told us about
    [InlineData("今天是十二月七日，大家好。", false)]                // no exact date
    [InlineData("星期一的派對最棒了。", false)]
    [InlineData("這個影片很給力。", false)]                           // mainland wording
    [InlineData("電電今天好胖喔。", false)]                           // looks
    [InlineData("小艾的媽媽一定很驕傲。", false)]                     // family
    [InlineData("電電真是笨手笨腳。", false)]                         // unkind
    [InlineData("小艾已經連贏二十場了。", false)]                     // a number the facts do not hold (and a claim)
    public void Banter_rules_in_chinese(string line, bool ok)
    {
        var v = Validator(Input(evidence: ["win"], history: Rec()));
        var r = v.CheckBanter(line);
        Assert.True(r.Ok == ok, $"{line} -> {r.Reason}");
    }

    [Fact]
    public void Numbers_must_come_from_the_facts_and_days_to_christmas_is_one_of_them()
    {
        var v = Validator(Input(history: Rec()));
        Assert.True(v.CheckBanter("離聖誕節只剩十八天了，小艾已經玩了十二場。").Ok);
        Assert.False(v.CheckBanter("小艾已經玩了三十場。").Ok);
    }

    [Fact]
    public void Claim_words_need_an_event_or_a_fact_behind_them()
    {
        var none = Validator(Input());
        Assert.False(none.CheckBanter("阿斌剛剛偷了小艾的禮物。").Ok);
        Assert.False(none.CheckBanter("電電奪冠了。").Ok);
        Assert.False(none.CheckBanter("小艾掉下去了。").Ok);
        Assert.True(none.CheckBanter("小艾和阿斌準備好了嗎？").Ok);
        var backed = Validator(Input(evidence: ["steal", "win", "fall"]));
        Assert.True(backed.CheckBanter("阿斌剛剛偷了小艾的禮物。").Ok);
        Assert.True(backed.CheckBanter("電電奪冠了。").Ok);
        // a word that is in the facts themselves (the rules text) is backed: 躲開障礙 is not a claim, 撞 is
        var rules = Validator(Input(moment: new Dictionary<string, object?> { ["說明"] = "把對手撞到場外" }));
        Assert.True(rules.CheckBanter("小心，別撞到喔。").Ok);
        Assert.False(Validator(Input()).CheckBanter("小心，別撞到喔。").Ok);
    }

    [Fact]
    public void A_record_in_the_history_backs_win_and_podium_words()
    {
        var i = Input(history: Rec());
        var sheet = FactsSheet.Build(i);
        Assert.Contains("win", sheet.Evidence);
        Assert.Contains("podium", sheet.Evidence);
        Assert.DoesNotContain("win", FactsSheet.Build(Input(history: Rec(wins: 0, podiums: 0))).Evidence);
    }

    [Fact]
    public void Name_jokes_are_rejected_when_the_switch_is_off()
    {
        var line = "電電的名字聽起來像電池，要充電囉。";
        Assert.True(Validator(Input(), jokes: true).CheckBanter(line).Ok);
        var off = Validator(Input(setup: new PartySetup(null, null, null, false)), jokes: false);
        Assert.False(off.CheckBanter(line).Ok);
        Assert.True(off.CheckBanter("電電準備好了嗎？").Ok);
    }

    [Fact]
    public void A_line_close_to_one_said_before_is_a_repeat()
    {
        var v = Validator(Input());
        v.SetMemory(["電電的名字像電池，要充電囉！"]);
        Assert.False(v.CheckBanter("電電的名字像電池要充電囉").Ok);
        Assert.True(v.CheckBanter("阿斌今天看起來很有精神。").Ok);
        Assert.True(Similarity.Same("Careful out there, the ice is slippery!", "careful out there the ice is slippery", true));
        Assert.False(Similarity.Same("Good luck everyone", "That was a wild finish tonight", true));
    }

    [Fact]
    public void English_banter_rules()
    {
        var i = Input("en", new PartySetup("Hsinchu", "Acme", null, true), evidence: ["win"]);
        var v = Validator(i);
        Assert.True(v.CheckBanter("Alright Acme, who is taking this round?").Ok);
        Assert.False(v.CheckBanter("Mike is looking sharp tonight.").Ok);             // not on the roster
        Assert.False(v.CheckBanter("Tonight is Monday, December seventh.").Ok);       // exact date
        Assert.False(v.CheckBanter("今天加油").Ok);                                    // Chinese in an English line
        Assert.False(v.CheckBanter("What a loser move.").Ok);
        Assert.False(v.CheckBanter("You stole that gift fair and square.").Ok);       // no steal event
        Assert.False(v.CheckBanter("Everyone has played 40 games.").Ok);              // number not in the facts
    }

    [Fact]
    public void Chinese_digits_for_templates_and_numerals_in_the_facts()
    {
        Assert.Equal("十八", ChineseNumber.From(18));
        Assert.Equal("二十五", ChineseNumber.From(25));
        Assert.Equal("九", ChineseNumber.From(9));
        Assert.Equal("一百零五", ChineseNumber.From(105));
        Assert.Equal(new HashSet<int> { 12, 3, 8 }, NumberWords.IntsIn("十二場 3 兩週 8").Where(x => x != 2).ToHashSet());
    }

    // ---------------------------------------------------------------- slang and prompts

    [Fact]
    public void Production_slang_has_no_hokkien_sound_words_and_the_prompts_carry_the_rules()
    {
        string[] hokkien = ["凍未條", "台語味"];
        foreach (var (word, meaning, example) in Personas.SlangZh)
            foreach (var h in hokkien) Assert.DoesNotContain(h, word + meaning + example);
        Assert.Contains(Personas.SlangZh, s => s.Word == "母湯");              // decision 26: allowed
        Assert.Contains(Personas.SlangZh, s => s.Word == "好家在");
        var zh = Personas.System("zh-TW", nameJokes: true, hasGroup: true);
        foreach (var h in hokkien) Assert.DoesNotContain(h, zh);
        Assert.Contains("不要用只有用台語發音才讀得通的字", zh);            // the instruction against Hokkien-only words
        Assert.Contains("不要念出完整日期", zh);                                 // decision 25
        Assert.Contains("不要夾雜英文", zh);                                      // decision 22
        Assert.Contains("不可以談外貌", zh);
        Assert.Contains("團體名稱只可以用來打招呼或道別", zh);
        Assert.DoesNotContain("團體名稱只可以", Personas.System("zh-TW", true, false));
        Assert.Contains("不要拿任何人的名字開玩笑", Personas.System("zh-TW", nameJokes: false, hasGroup: false));
        var en = Personas.System("en", true, true);
        Assert.Contains("never say the exact date", en, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("English only", en);
        Assert.Contains("pbp", en);
        // every sample of Chinese slang is a line the validator accepts (spoken Chinese, no Latin letters)
        var v = new LineValidator("zh-TW");
        foreach (var (_, _, example) in Personas.SlangZh) Assert.True(v.Check(example, false).Ok, example);
    }

    // ---------------------------------------------------------------- the facts sheet

    [Fact]
    public void Days_to_christmas_but_never_the_date()
    {
        Assert.Equal(18, FactsSheet.DaysToChristmas(Dec7));
        Assert.Equal(0, FactsSheet.DaysToChristmas(new DateTimeOffset(2026, 12, 25, 9, 0, 0, TimeSpan.Zero)));
        Assert.Null(FactsSheet.DaysToChristmas(new DateTimeOffset(2026, 12, 26, 9, 0, 0, TimeSpan.Zero)));
        Assert.Null(FactsSheet.DaysToChristmas(new DateTimeOffset(2026, 6, 1, 9, 0, 0, TimeSpan.Zero)));
        var sheet = FactsSheet.Build(Input(history: Rec()));
        Assert.Contains("\"離聖誕節還有幾天\":18", sheet.Json);
        Assert.DoesNotContain("2026", sheet.Json);
        Assert.DoesNotContain("12月", sheet.Json);
        Assert.DoesNotContain("星期", sheet.Json);
        Assert.Equal("2週前", FactsSheet.Ago(Dec7.AddDays(-14), Dec7, "zh-TW").Replace("兩", "2"));
        Assert.Equal("yesterday", FactsSheet.Ago(Dec7.AddDays(-1), Dec7, "en"));
    }

    [Fact]
    public void Facts_hold_roster_standings_story_history_party_game_and_the_rules_summary()
    {
        var sheet = FactsSheet.Build(Input(history: Rec(), moment: new Dictionary<string, object?> { ["x"] = "y" }));
        using var doc = JsonDocument.Parse(sheet.Json);
        var root = doc.RootElement;
        Assert.Equal("quiet tip", root.GetProperty("情境").GetString());
        Assert.Equal("新竹", root.GetProperty("派對").GetProperty("地點").GetString());
        Assert.Equal("Acme", root.GetProperty("派對").GetProperty("團體").GetString());
        var p0 = root.GetProperty("玩家")[0];
        Assert.Equal("小艾", p0.GetProperty("名字").GetString());
        Assert.Equal(1, p0.GetProperty("名次").GetInt32());
        Assert.Equal(12, p0.GetProperty("紀錄").GetProperty("場數").GetInt32());
        Assert.Equal("cute", p0.GetProperty("紀錄").GetProperty("最愛頭像風格").GetString());
        Assert.Equal("第二局滑翔學院：第二名", p0.GetProperty("近況")[0].GetString());
        Assert.Equal("第一次玩", root.GetProperty("玩家")[1].GetProperty("紀錄").GetString());
        Assert.Equal("滑翔學院", root.GetProperty("目前遊戲").GetProperty("名稱").GetString());
        Assert.Equal("3/8", root.GetProperty("目前遊戲").GetProperty("第幾局").GetString());
        Assert.Equal("y", root.GetProperty("這一刻").GetProperty("x").GetString());
        Assert.Contains("小艾", sheet.Names);
        // no party setup: no place and no group in the facts, so no line can take one from anywhere else
        var bare = JsonDocument.Parse(FactsSheet.Build(Input(setup: PartySetup.None)).Json).RootElement.GetProperty("派對");
        Assert.False(bare.TryGetProperty("地點", out _));
        Assert.False(bare.TryGetProperty("團體", out _));
        // English keys for English games
        Assert.Contains("\"players\"", FactsSheet.Build(Input("en")).Json);
    }

    // ---------------------------------------------------------------- reply parsing

    [Fact]
    public void Replies_parse_as_json_fenced_json_or_labelled_lines()
    {
        var json = "{\"lines\":[{\"who\":\"pbp\",\"text\":\"來囉！\"},{\"who\":\"colour\",\"text\":\"欸欸欸，別急。\"}]}";
        var a = BanterWriter.Parse(json, "zh-TW");
        Assert.Equal([HostSeat.PlayByPlay, HostSeat.Colour], a.Select(l => l.Seat));
        Assert.Equal("欸欸欸，別急。", a[1].Text);
        Assert.Equal(2, BanterWriter.Parse("```json\n" + json + "\n```", "zh-TW").Count);
        var labelled = BanterWriter.Parse("主播：來囉！\n球評：別急啦。", "zh-TW");
        Assert.Equal([HostSeat.PlayByPlay, HostSeat.Colour], labelled.Select(l => l.Seat));
        Assert.Equal(2, BanterWriter.Parse("Play-by-play: Here we go!\nColour: Told you so.", "en").Count);
        Assert.Empty(BanterWriter.Parse("sorry, I cannot do that", "en"));
        Assert.Empty(BanterWriter.Parse("{ broken", "en"));
    }

    // ---------------------------------------------------------------- the writer against the fake model server

    private (BanterWriter writer, FakeModelServer srv, EndpointStore store) Rig(string lang, Func<int, string> reply, int delayMs = 0, TimeSpan? timeout = null)
    {
        var srv = new FakeModelServer();
        int n = 0;
        srv.Handler = _ => new FakeModelServer.Reply(200, FakeModelServer.ResponsesJson(reply(n++)), delayMs);
        var store = new EndpointStore(Path.Combine(_dir, "e.json"), new DpapiKeyProtector());
        store.Update(c => c with { OpenAi = c.OpenAi with { Enabled = true, Address = srv.Base.ToString(), Model = "gpt-6-luna" } });
        store.SetKey(SlotIds.OpenAi, "sk-test-FAKE-key-0001");
        var model = TextModels.Create(store, SlotIds.OpenAi, _http, timeout)!;
        return (new BanterWriter(model, lang), srv, store);
    }

    private static string Exchange(params (string who, string text)[] lines) =>
        JsonSerializer.Serialize(new { lines = lines.Select(l => new { l.who, l.text }) });

    [Fact]
    public async Task A_good_exchange_is_returned_and_the_request_carries_facts_and_rules_but_not_the_key()
    {
        var (w, srv, _) = Rig("zh-TW", _ => Exchange(("pbp", "來囉，小艾今天手感超威的！"), ("colour", "欸欸欸，阿斌也別小看喔。")));
        using var _s = srv;
        var i = Input(history: Rec());
        var v = Validator(i);
        var r = await w.WriteAsync(i, v, ["之前說過的一句話"], CancellationToken.None);
        Assert.True(r.Ok);
        Assert.Equal(1, r.Attempts);
        Assert.Equal(2, r.Lines.Count);
        Assert.Equal(HostSeat.Colour, r.Lines[1].Seat);
        var body = JsonDocument.Parse(srv.Seen_().Single().Body).RootElement;
        Assert.Contains("新竹", body.GetProperty("input")[0].GetProperty("content")[0].GetProperty("text").GetString());
        Assert.Contains("小艾", body.GetProperty("input")[0].GetProperty("content")[0].GetProperty("text").GetString());
        Assert.Contains("之前說過的一句話", body.GetProperty("input")[0].GetProperty("content")[0].GetProperty("text").GetString());
        Assert.Contains("叮噹派對", body.GetProperty("instructions").GetString());
        Assert.Equal("low", body.GetProperty("reasoning").GetProperty("effort").GetString());
        Assert.DoesNotContain("FAKE-key", srv.Seen_().Single().Body);
    }

    [Fact]
    public async Task Bad_lines_are_dropped_and_the_writer_asks_again()
    {
        var replies = new[]
        {
            Exchange(("pbp", "阿艾今天手氣不錯。"), ("colour", "今天是十二月七日。"), ("pbp", "歡迎小明！")),      // all three rejected
            Exchange(("pbp", "電電準備好了嗎？"), ("colour", "阿斌今天很有精神喔。")),
        };
        var (w, srv, _) = Rig("zh-TW", n => replies[Math.Min(n, 1)]);
        using var _s = srv;
        var i = Input();
        var r = await w.WriteAsync(i, Validator(i), [], CancellationToken.None);
        Assert.True(r.Ok);
        Assert.Equal(2, r.Attempts);
        Assert.Equal(3, r.Rejected.Count);
        // the second request tells the model why the first was rejected
        string second = JsonDocument.Parse(srv.Seen_()[1].Body).RootElement.GetProperty("input")[0].GetProperty("content")[0].GetProperty("text").GetString()!;
        Assert.Contains("上一版不合格", second);
    }

    [Fact]
    public async Task One_good_line_among_bad_ones_is_dropped_down_to_the_good_ones()
    {
        var (w, srv, _) = Rig("zh-TW", _ => Exchange(("pbp", "電電準備好了嗎？"), ("colour", "阿艾別緊張。"), ("pbp", "小艾加油，阿斌也加油！")));
        using var _s = srv;
        var i = Input();
        var r = await w.WriteAsync(i, Validator(i), [], CancellationToken.None);
        Assert.Equal(["電電準備好了嗎？", "小艾加油，阿斌也加油！"], r.Lines.Select(l => l.Text));
        Assert.Equal(1, r.Attempts);
    }

    [Fact]
    public async Task Nothing_usable_after_every_try_gives_no_lines_and_never_throws()
    {
        var (w, srv, _) = Rig("zh-TW", _ => Exchange(("pbp", "阿艾你好"), ("colour", "再見小明")));
        using var _s = srv;
        var i = Input();
        var r = await w.WriteAsync(i, Validator(i), [], CancellationToken.None);
        Assert.False(r.Ok);
        Assert.Equal(BanterWriter.MaxAttempts, r.Attempts);
        Assert.Equal(ModelFailure.BadReply, r.Failure);
    }

    [Fact]
    public async Task Timeouts_and_errors_fall_back_without_retrying_the_network()
    {
        var (w, srv, store) = Rig("zh-TW", _ => "x", delayMs: 1500, timeout: TimeSpan.FromMilliseconds(150));
        using var _s = srv;
        var i = Input();
        var r = await w.WriteAsync(i, Validator(i), [], CancellationToken.None);
        Assert.False(r.Ok);
        Assert.Equal(ModelFailure.Timeout, r.Failure);
        Assert.Equal(1, r.Attempts);

        srv.Handler = _ => new FakeModelServer.Reply(500, "{}");
        var model = TextModels.Create(store, SlotIds.OpenAi, _http)!;
        var r2 = await new BanterWriter(model, "zh-TW").WriteAsync(i, Validator(i), [], CancellationToken.None);
        Assert.Equal(ModelFailure.Server, r2.Failure);
        Assert.Equal(1, r2.Attempts);

        // the overall budget ends a slow try too
        srv.Handler = _ => new FakeModelServer.Reply(200, FakeModelServer.ResponsesJson("{}"), 3000);
        var slow = await new BanterWriter(model, "zh-TW").WriteAsync(i, Validator(i), [], CancellationToken.None, budget: TimeSpan.FromMilliseconds(200));
        Assert.False(slow.Ok);
        Assert.Equal(ModelFailure.Timeout, slow.Failure);
    }

    // ---------------------------------------------------------------- moments

    [Theory]
    [InlineData("zh-TW")]
    [InlineData("en")]
    public void Every_moment_plan_passes_the_validator_in_both_languages(string lang)
    {
        var setup = new PartySetup("新竹", "Acme", null, true);
        var v = new LineValidator(lang);
        v.SetRoster(["小艾", "Ann", "阿斌"], setup.AllowedTerms());
        var rng = new Random(1);
        foreach (MomentKind k in Enum.GetValues<MomentKind>())
        {
            var names = lang == "en" ? new[] { "Ann", "Bob" } : new[] { "小艾", "阿斌" };
            v.SetRoster(names, setup.AllowedTerms());
            var plan = MomentPlans.Plan(new Moment(k, names, "bumper", lang == "en" ? "Bumper Bash" : "撞撞大賽", names[1], 1), lang, setup, 18, rng);
            foreach (var l in plan.Key.Concat(plan.Fallback))
            {
                Assert.True(v.Check(l.Text, playByPlay: false).Ok, $"{lang} {k}: {l.Text} -> {v.Check(l.Text, false).Reason}");
                if (lang != "en") Assert.DoesNotMatch("[0-9]", l.Text);
            }
            Assert.NotEmpty(plan.Key.Concat(plan.Fallback));
        }
    }

    [Fact]
    public void Key_moments_stay_templates_the_group_is_named_only_when_set_and_the_days_are_in_characters()
    {
        var withGroup = MomentPlans.Plan(new Moment(MomentKind.LobbyGreeting, []), "zh-TW", new PartySetup("新竹", "Acme", null, true), 18, new Random(1));
        Assert.Contains("Acme", withGroup.Fallback[0].Text);
        Assert.Contains("十八", withGroup.Fallback[1].Text);
        var plain = MomentPlans.Plan(new Moment(MomentKind.LobbyGreeting, []), "zh-TW", PartySetup.None, null, new Random(1));
        Assert.DoesNotContain("Acme", plain.Fallback[0].Text);
        Assert.DoesNotContain("聖誕節只剩", plain.Fallback[1].Text);
        var picker = MomentPlans.Plan(new Moment(MomentKind.GiftPicker, ["小艾"]), "zh-TW", PartySetup.None, null, new Random(1));
        Assert.False(picker.Writer);                                    // the picker call is a template only
        Assert.Contains("小艾", picker.Key[0].Text);
        var third = MomentPlans.Plan(new Moment(MomentKind.PodiumThird, ["電電"]), "zh-TW", PartySetup.None, null, new Random(1));
        Assert.Equal("第三名是電電！", third.Key[0].Text);
        var first = MomentPlans.Plan(new Moment(MomentKind.PodiumFirst, ["小艾"]), "zh-TW", PartySetup.None, null, new Random(1));
        Assert.Equal(Delivery.Dramatic, first.Key[0].Delivery);
        Assert.False(first.Writer);
        var many = MomentPlans.Plan(new Moment(MomentKind.Welcome, ["小艾", "阿斌", "電電"]), "zh-TW", PartySetup.None, null, new Random(1));
        Assert.Contains("小艾、阿斌和電電", many.Key[0].Text);
    }

    // ---------------------------------------------------------------- the speech queue

    private static MomentPlan Plan(bool writer = true) => new(MomentKind.Welcome, [new BanterLine(HostSeat.PlayByPlay, "歡迎小艾")], [new BanterLine(HostSeat.Colour, "備用句")],
        writer, 5, 30, "x", new Dictionary<string, object?>());

    [Fact]
    public void Queue_speaks_banter_only_when_allowed_one_line_at_a_time_with_a_gap()
    {
        var q = new LineQueue();
        q.AddBanter([new(HostSeat.PlayByPlay, "一"), new(HostSeat.Colour, "二")], 0);
        Assert.Null(q.Next(1, speaking: false, banterAllowed: false));
        Assert.Equal("一", q.Next(1, false, true)!.Text);
        Assert.Null(q.Next(1.1, false, true));                    // the gap after a line
        Assert.Null(q.Next(2, speaking: true, true));             // still speaking
        Assert.True(q.Busy);                                      // an exchange is half spoken: the director holds its calls
        Assert.Null(q.Next(2.1, false, false));                   // a short breath after the line ends
        Assert.Equal("二", q.Next(2.1 + LineQueue.LineGap, false, false)!.Text);    // the exchange runs on once started
        Assert.Equal(0, q.Count);
        Assert.False(q.Busy);

        // a new exchange waits a little longer after the last line
        q.AddBanter([new(HostSeat.Colour, "三")], 3);
        Assert.Null(q.Next(3, speaking: true, true));
        Assert.Null(q.Next(3.1, false, true));
        Assert.Null(q.Next(3.1 + LineQueue.LineGap + 0.1, false, true));
        Assert.Equal("三", q.Next(3.1 + LineQueue.ItemGap + 0.05, false, true)!.Text);
    }

    [Fact]
    public void Queue_drops_banter_on_interrupt_and_when_stale_but_keeps_moments()
    {
        var q = new LineQueue();
        q.AddBanter([new(HostSeat.PlayByPlay, "banter")], 0, expiresIn: 10);
        q.AddMoment(Plan(writer: false), 0, writerAvailable: false);
        q.Interrupted();
        Assert.Equal(0, q.BanterWaiting);
        Assert.Equal("歡迎小艾", q.Next(1, false, false)!.Text);       // a moment does not wait for a quiet spell
        q.AddBanter([new(HostSeat.PlayByPlay, "old")], 0, expiresIn: 10);
        Assert.Equal("備用句", q.Next(3, false, true)!.Text);            // the fallback of the moment (no writer)
        Assert.Null(q.Next(30, false, true));                          // the stale banter is gone
        Assert.Equal(0, q.Count);
    }

    [Fact]
    public void A_moment_waits_for_its_writer_then_uses_the_exchange_or_after_the_wait_the_fallback()
    {
        var q = new LineQueue();
        int token = q.AddMoment(Plan(), 0, writerAvailable: true);
        Assert.NotEqual(0, token);
        Assert.Equal("歡迎小艾", q.Next(0.1, false, false)!.Text);    // the key line goes at once
        Assert.Null(q.Next(2, false, false));                          // waiting for the writer
        q.Settle(token, [new(HostSeat.Colour, "寫手的句子")]);
        Assert.Equal("寫手的句子", q.Next(2.5, false, false)!.Text);

        var q2 = new LineQueue();
        q2.AddMoment(Plan(), 0, true);
        Assert.Equal("歡迎小艾", q2.Next(0.1, false, false)!.Text);
        Assert.Null(q2.Next(4.9, false, false));
        Assert.Equal("備用句", q2.Next(5.1, false, false)!.Text);      // no answer in time: the fallback

        var q3 = new LineQueue();
        int t3 = q3.AddMoment(Plan(), 0, true);
        q3.Next(0.1, false, false);
        q3.Settle(t3, null);                                           // the writer failed: the fallback at once
        Assert.Equal("備用句", q3.Next(1, false, false)!.Text);
    }

    // ---------------------------------------------------------------- story so far

    [Fact]
    public void Story_tracks_events_results_evidence_and_highlights()
    {
        var s = new StoryTracker();
        string Name(string g) => g == "bumper" ? "撞撞大賽" : g;
        s.StartRound(2, "bumper");
        s.Push(new BroadcastEvent("bumper", "fell", 10, 1, "小艾", null, 0.85f));
        s.Push(new BroadcastEvent("bumper", "hit", 12, 1, "小艾", null, 0.45f));
        s.Push(new BroadcastEvent("bumper", "hit", 14, 1, "小艾", null, 0.45f));
        s.Push(new BroadcastEvent("bumper", "land", 15, 1, "小艾", null, 0.1f));            // not a story event
        Assert.Contains("fall", s.Evidence);
        Assert.Contains("hit", s.Evidence);
        Assert.DoesNotContain("win", s.Evidence);
        s.RoundDone(2, "bumper", [(1, "小艾", 3), (2, "阿斌", 1)], field: 2);
        Assert.Contains("win", s.Evidence);
        var lines = s.Lines(1, "zh-TW", Name);
        Assert.Contains("第2局撞撞大賽：第3名", lines);
        Assert.Contains(lines, l => l.Contains("被撞到") && l.Contains("2次"));
        Assert.Contains(s.Lines(1, "en", Name), l => l.StartsWith("round 2"));
        s.Stolen("阿斌", "小艾");
        Assert.Contains("steal", s.Evidence);
        var hl = s.Highlights("zh-TW", Name);
        Assert.Contains("撞撞大賽：阿斌拿下這一局", hl);
        Assert.Contains(hl, h => h.Contains("拿走了小艾的禮物"));
        s.StartRound(3, "bumper");                                       // new round: round counts start again, the night stays
        Assert.DoesNotContain(s.Lines(1, "zh-TW", Name), l => l.StartsWith("這一局"));
        Assert.NotEmpty(s.Lines(1, "zh-TW", Name));
        s.Reset();
        Assert.Empty(s.Lines(1, "zh-TW", Name));
        Assert.Empty(s.Evidence);
    }
}

public class CoreResearchGuardTests
{
    [Fact]
    public void Research_queries_carry_the_place_the_topic_and_the_month_never_a_name_or_the_group()
    {
        var setup = new PartySetup("新竹", "Acme", null, true);
        var q = ResearchGuard.Query(setup, "聖誕市集", new DateTimeOffset(2026, 12, 7, 0, 0, 0, TimeSpan.Zero), "zh-TW");
        Assert.Equal("新竹 聖誕市集 2026年12月", q);
        Assert.DoesNotContain("Acme", q);
        Assert.True(ResearchGuard.IsSafe(q!, ["小艾", "Ann"], "Acme"));
        Assert.False(ResearchGuard.IsSafe("新竹 小艾 聖誕市集", ["小艾"], "Acme"));
        Assert.False(ResearchGuard.IsSafe("acme christmas party", ["小艾"], "Acme"));
        Assert.Equal("weather December 2026", ResearchGuard.Query(PartySetup.None, "weather", new DateTimeOffset(2026, 12, 7, 0, 0, 0, TimeSpan.Zero), "en"));
        Assert.Null(ResearchGuard.Query(setup, " ", DateTimeOffset.Now, "en"));
    }
}
