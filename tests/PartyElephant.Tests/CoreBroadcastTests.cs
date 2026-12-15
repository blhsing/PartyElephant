using PartyElephant.Core;
using PartyElephant.Core.Broadcast;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Tests;

public class CoreBroadcastTests
{
    private static string DataFile(string name)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "game", "data", name))) dir = dir.Parent;
        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, "game", "data", name);
    }

    private static Director NewDirector(string lang = "zh-TW", int seed = 1, params string[] names)
    {
        var v = new LineValidator(lang);
        v.SetRoster(names);
        return new Director(lang, new Random(seed), v) { GameId = "bumper" };
    }

    private static BroadcastEvent Ev(string kind, double at, int player = 1, string name = "小明", string game = "bumper", float sig = 0.85f) =>
        new(game, kind, (int)(at * 60), player, name, null, sig);

    // ---- catalogue ----

    [Fact]
    public void Catalogue_has_both_seats_and_the_approved_defaults()
    {
        var c = VoiceCatalogue.Load(DataFile("voices.json"));
        Assert.Equal("pbp_hotblood", c.DefaultPlayByPlay);
        Assert.Equal("col_cheery", c.DefaultColour);
        Assert.Equal(8, c.Voices.Count(v => v.Seat == HostSeat.PlayByPlay));
        Assert.Equal(8, c.Voices.Count(v => v.Seat == HostSeat.Colour));
        Assert.True(c.Find("pbp_hotblood")!.Approved);
        Assert.True(c.Find("col_cheery")!.Approved);
        Assert.All(c.Voices, v =>
        {
            foreach (var level in Enum.GetValues<Delivery>())
            {
                Assert.True(v.DeliveryZh.ContainsKey(level), $"{v.Id} {level} zh");
                Assert.True(v.DeliveryEn.ContainsKey(level), $"{v.Id} {level} en");
            }
            Assert.False(string.IsNullOrWhiteSpace(v.LabelZh));
            Assert.False(string.IsNullOrWhiteSpace(v.LabelEn));
        });
        Assert.Contains("台湾腔", c.Find("pbp_hotblood")!.DescriptionZh);   // wording b2 of the accent test
        Assert.Contains("语速快", c.Find("pbp_hotblood")!.Instructions(Delivery.Shouting, "zh-TW"));
    }

    [Fact]
    public void Resolve_falls_back_and_never_gives_both_seats_one_voice()
    {
        var c = VoiceCatalogue.Load(DataFile("voices.json"));
        Assert.Equal("pbp_hotblood", c.Resolve(HostSeat.PlayByPlay, "gone", null).Id);
        Assert.Equal("col_cheery", c.Resolve(HostSeat.Colour, null, "pbp_hotblood").Id);
        var clash = c.Resolve(HostSeat.Colour, "pbp_hotblood", "pbp_hotblood");
        Assert.NotEqual("pbp_hotblood", clash.Id);
        Assert.Equal("col_cheery", clash.Id);
        Assert.DoesNotContain(c.PickerFor(HostSeat.Colour, "pbp_hotblood"), v => v.Id == "pbp_hotblood");
        Assert.True(c.PickerFor(HostSeat.Colour, null).First().Approved);
    }

    [Fact]
    public void Settings_carry_voice_choices_and_server_address()
    {
        var s = GameSettings.Default();
        Assert.Equal("pbp_hotblood", s.HostVoicePlayByPlay);
        Assert.Equal("col_cheery", s.HostVoiceColour);
        Assert.Null(s.BroadcastUrl);
        var n = (s with { HostVoiceColour = " ", BroadcastUrl = "  http://x:8700 " }).Normalized();
        Assert.Equal("col_cheery", n.HostVoiceColour);
        Assert.Equal("http://x:8700", n.BroadcastUrl);
        Assert.Null((s with { BroadcastUrl = " " }).Normalized().BroadcastUrl);
    }

    // ---- sample lines ----

    [Fact]
    public void Sample_lines_are_random_short_clean_and_never_repeat_back_to_back()
    {
        var bank = SampleLines.Load(DataFile("sample_lines.json"));
        Assert.True(bank.Count("zh-TW") >= 40);
        Assert.True(bank.Count("en") >= 40);
        var v = new LineValidator("zh-TW");
        foreach (var t in bank.All("zh-TW")) Assert.True(v.Check(t, true).Ok, t);
        var rng = new Random(3);
        string? prev = null; var seen = new HashSet<string>();
        for (int i = 0; i < 200; i++)
        {
            var l = bank.Next(i % 2 == 0 ? "zh-TW" : "en", rng)!;
            if (i >= 2) Assert.NotEqual(prev, l);
            if (i % 2 == 0) { prev = null; }
            seen.Add(l);
            prev = l;
        }
        Assert.True(seen.Count > 30);
    }

    [Fact]
    public void Sample_line_never_repeats_per_language()
    {
        var bank = SampleLines.Load(DataFile("sample_lines.json"));
        var rng = new Random(9);
        string? last = null;
        for (int i = 0; i < 300; i++) { var l = bank.Next("zh-TW", rng); Assert.NotEqual(last, l); last = l; }
    }

    // ---- validator ----

    [Theory]
    [InlineData("等等！", true)]
    [InlineData("小明衝出去啦！", true)]
    [InlineData("Wow 好猛！", false)]
    [InlineData("第1名是小明！", false)]
    [InlineData("你真是個白痴！", false)]
    [InlineData("這招太凍未條了！", false)]
    [InlineData("{name}掉下去了！", false)]
    [InlineData("", false)]
    public void Validator_zh(string text, bool ok) => Assert.Equal(ok, new LineValidator("zh-TW").Check(text, true).Ok);

    [Fact]
    public void Validator_allows_roster_names_with_latin_letters_and_enforces_budgets()
    {
        var v = new LineValidator("zh-TW");
        v.SetRoster(["Amy88"]);
        Assert.True(v.Check("Amy88衝出去啦！", true).Ok);
        Assert.False(v.Check("Bob衝出去啦！", true).Ok);
        Assert.False(v.Check(new string('好', LineValidator.MaxZhPlayByPlay + 1), true).Ok);
        Assert.True(v.Check(new string('好', LineValidator.MaxZhPlayByPlay + 1), false).Ok);
        var en = new LineValidator("en");
        Assert.True(en.Check("Amy falls through! Ouch!", true).Ok);
        Assert.False(en.Check("What a stupid move!", true).Ok);
        Assert.False(en.Check(string.Join(' ', Enumerable.Repeat("word", 25)), true).Ok);
    }

    [Fact]
    public void Every_template_line_passes_the_validator_once_a_name_is_filled_in()
    {
        foreach (var lang in new[] { "zh-TW", "en" })
        {
            var v = new LineValidator(lang);
            v.SetRoster(["小明"]);
            foreach (var (l, key, text) in TemplateLines.All().Where(t => t.Lang == lang))
            {
                bool pbp = !(key.EndsWith(".idle") || key.EndsWith(".react"));
                // {item}: the longest item name (good plays), so the length budget holds for every item
                var filled = text.Replace("{name}", lang == "en" ? "Tom" : "小明").Replace("{item}", lang == "en" ? "Mistletoe Magnet" : "裝飾球護盾");
                if (lang == "en") v.SetRoster(["Tom"]);
                var r = v.Check(filled, pbp);
                Assert.True(r.Ok, $"{lang} {key}: {filled} ({r.Reason})");
            }
        }
    }

    [Fact]
    public void Templates_cover_every_event_kind_of_the_four_games()
    {
        foreach (var (game, kinds) in new Dictionary<string, string[]>
        {
            ["sizzle"] = ["done", "lost", "cooked", "hit", "land", "start", "idle"],
            ["glide"] = ["out", "hit", "bump", "start", "idle"],
            ["trapdoor"] = ["fell", "flung", "shoved", "freeze", "count", "brake", "shove", "land", "start", "idle"],
            ["bumper"] = ["fell", "pop", "hit", "dash", "land", "start", "idle"],
            ["rally"] = ["overtake", "crash", "boost", "lap", "lastLap", "finish", "lastCall", "fell", "start", "idle"],
            ["pop"] = ["pop", "steal", "elim", "fall", "zone", "shake", "gremlin", "reflect", "bang", "start", "idle"],
        })
            foreach (var kind in kinds)
                foreach (var lang in new[] { "zh-TW", "en" })
                    Assert.NotEmpty(TemplateLines.Candidates(lang, game, kind));
        foreach (var kind in new[] { "winner", "react", "interrupt" })
            Assert.NotEmpty(TemplateLines.Candidates("zh-TW", "sizzle", kind));
    }

    // ---- event feed ----

    [Fact]
    public void Feed_scores_rally_events_by_their_value()
    {
        string? Name(int id) => "Ada";
        float S(string kind, float v) => EventFeed.From("rally", new FrameEvent(10, kind, 3, v), Name)?.Significance ?? -1f;
        Assert.True(S("finish", 1) >= BroadcastEvent.BigAt);
        Assert.True(S("finish", 3) >= BroadcastEvent.BigAt);
        Assert.True(S("finish", 9) < EventFeed.MinSignificance);
        Assert.True(S("overtake", 1) >= BroadcastEvent.BigAt);
        Assert.InRange(S("overtake", 6), EventFeed.MinSignificance, 0.5f);
        Assert.True(S("overtake", 20) < EventFeed.MinSignificance);
        Assert.True(S("crash", 15) >= BroadcastEvent.BigAt);
        Assert.InRange(S("crash", 10), EventFeed.MinSignificance, 0.7f);
        Assert.True(S("boost", 3) >= EventFeed.MinSignificance);
        Assert.True(S("boost", 1) < EventFeed.MinSignificance);
        Assert.True(S("lastCall", 0) >= BroadcastEvent.BigAt);
        Assert.True(S("fell", 0) >= EventFeed.MinSignificance);
        Assert.True(S("lap", 1) < EventFeed.MinSignificance);
        Assert.Null(EventFeed.From("rally", new FrameEvent(10, "end", -1), Name));
        Assert.Equal("Ada", EventFeed.From("rally", new FrameEvent(10, "crash", 3, 12f), Name)!.Name);
    }

    [Fact]
    public void Feed_scores_events_and_skips_bookkeeping_and_soft_landings()
    {
        string? Name(int id) => id == 7 ? "小明" : null;
        var fell = EventFeed.From("bumper", new FrameEvent(100, "fell", 7), Name)!;
        Assert.True(fell.Big);
        Assert.Equal("小明", fell.Name);
        Assert.Null(EventFeed.From("bumper", new FrameEvent(100, "spawn", 7), Name));
        Assert.Null(EventFeed.From("bumper", new FrameEvent(100, "land", 7, 2f), Name));
        Assert.NotNull(EventFeed.From("bumper", new FrameEvent(100, "land", 7, 9f), Name));
        Assert.True(EventFeed.From("bumper", new FrameEvent(1, "hit", 7, 20f), Name)!.Significance
                    > EventFeed.From("bumper", new FrameEvent(1, "hit", 7), Name)!.Significance);
        Assert.Null(EventFeed.From("trapdoor", new FrameEvent(1, "swarm", -1), Name));
        Assert.Null(EventFeed.From("glide", new FrameEvent(1, "swarm", -1), Name));
    }

    // ---- director ----

    [Fact]
    public void Play_by_play_is_spoken_by_the_play_by_play_host_with_the_name()
    {
        var d = NewDirector(names: "小明");
        d.Push(Ev("fell", 1.0), 1.0);
        var r = d.Poll(1.1, false, false);
        Assert.NotNull(r);
        Assert.Equal(HostSeat.PlayByPlay, r!.Seat);
        Assert.True(r.IsPlayByPlay);
        Assert.Contains("小明", r.Text);
        Assert.False(r.Interrupt);
        Assert.Null(d.Poll(1.2, false, false));      // one event, one line
    }

    [Fact]
    public void A_stale_event_is_dropped_and_small_events_never_start_a_call()
    {
        var d = NewDirector(names: "小明");
        d.Push(Ev("fell", 1.0), 1.0);
        Assert.Null(d.Poll(1.0 + Director.StaleSeconds + 0.1, false, false));
        d.Push(Ev("dash", 5.0, sig: 0.15f), 5.0);
        Assert.Null(d.Poll(5.1, false, false));
    }

    [Fact]
    public void Play_by_play_is_not_queued_behind_play_by_play_but_survives_until_stale()
    {
        var d = NewDirector(names: "小明");
        d.Push(Ev("fell", 1.0), 1.0);
        Assert.Null(d.Poll(1.1, speaking: true, speakingBanter: false));     // busy with a call
        var late = d.Poll(1.4, false, false);                                // call ended inside the window
        Assert.NotNull(late);
        d.Push(Ev("fell", 3.0, player: 2), 3.0);
        Assert.Null(d.Poll(3.0 + Director.StaleSeconds + 0.2, false, false)); // too late
    }

    [Fact]
    public void A_key_event_cuts_banter_with_an_interruption_phrase_but_a_major_one_waits()
    {
        var d = NewDirector(names: "小明");
        d.Push(Ev("fell", 1.0, sig: 0.95f), 1.0);
        var cut = d.Poll(1.1, speaking: true, speakingBanter: true);
        Assert.NotNull(cut);
        Assert.True(cut!.Interrupt);
        Assert.False(string.IsNullOrEmpty(cut.InterruptPhrase));

        var d2 = NewDirector(names: "小明");
        d2.Push(Ev("fell", 1.0), 1.0);
        Assert.Null(d2.Poll(1.1, speaking: true, speakingBanter: true));     // waits for the banter line to end
        Assert.NotNull(d2.Poll(1.3, false, false));                           // banter ended, still fresh
    }

    [Fact]
    public void The_same_call_is_not_repeated_within_the_cooldown()
    {
        var d = NewDirector(names: "小明");
        d.Push(Ev("fell", 1.0), 1.0);
        Assert.NotNull(d.Poll(1.0, false, false));
        d.Push(Ev("fell", 2.0), 2.0);
        Assert.Null(d.Poll(2.0, false, false));                              // same kind, same player, 1 s later
        double t = 1.0 + Director.SameEventCooldown + 0.5;
        d.Push(Ev("fell", t), t);
        Assert.NotNull(d.Poll(t, false, false));
    }

    [Fact]
    public void Delivery_follows_excitement_and_a_winner_is_dramatic()
    {
        var d = NewDirector(names: "小明");
        Assert.Equal(Delivery.Lively, d.DeliveryFor(null, 0));
        d.Push(Ev("fell", 1.0), 1.0);
        Assert.True(d.Excitement(1.0) > 0.4);
        Assert.Equal(Delivery.Shouting, d.DeliveryFor(null, 1.0));
        Assert.Equal(Delivery.Lively, d.DeliveryFor(null, 60.0));            // faded out
        Assert.Equal(Delivery.Dramatic, d.DeliveryFor(EventFeed.Winner("bumper", 1, 1, "小明"), 60.0));
    }

    [Fact]
    public void Dead_air_brings_banter_between_the_hosts_and_the_talk_budget_caps_it()
    {
        var d = NewDirector(names: "小明");
        d.ResetGame("bumper", 0);
        Assert.Null(d.Poll(1.0, false, false));
        var opener = d.Poll(Director.QuietSeconds + 0.1, false, false);
        Assert.NotNull(opener);
        Assert.Equal(LineKind.Banter, opener!.Kind);
        Assert.False(opener.IsPlayByPlay);
        Assert.Null(d.Poll(Director.QuietSeconds + 0.5, true, true));        // while it is spoken nothing follows
        d.Spoken(Director.QuietSeconds + 0.6, 2);
        var answer = d.Poll(Director.QuietSeconds + 3.1, false, false);      // then the other host answers
        Assert.NotNull(answer);
        Assert.NotEqual(opener.Seat, answer!.Seat);

        var d2 = NewDirector(names: "小明");
        d2.ResetGame("bumper", 0);
        d2.Spoken(0, 50);                                                     // 50 of the last 60 s were speech
        Assert.True(d2.TalkShare(60) > Director.BudgetMax);
        Assert.Null(d2.Poll(60, false, false));
        d2.Spoken(60, 0.1);
    }

    [Fact]
    public void With_a_writer_dead_air_asks_for_banter_instead_of_a_tip()
    {
        var d = NewDirector(names: "小明");
        d.UseWriter = true;
        d.ResetGame("glide", 0);
        Assert.False(d.WantsBanter(1, false));
        Assert.True(d.WantsBanter(Director.QuietSeconds + 0.1, false));
        Assert.Null(d.Poll(Director.QuietSeconds + 0.1, false, false));
        Assert.False(d.WantsBanter(Director.QuietSeconds + 0.1, speaking: true));
    }

    [Fact]
    public void A_big_moment_sometimes_gets_a_colour_reaction_and_lines_do_not_repeat_soon()
    {
        int reacted = 0;
        for (int seed = 0; seed < 40; seed++)
        {
            var d = NewDirector(seed: seed, names: "小明");
            d.Push(Ev("fell", 1.0), 1.0);
            Assert.NotNull(d.Poll(1.0, false, false));
            var r = d.Poll(1.0 + Director.ReactDelay + 0.1, false, false);
            if (r is not null) { reacted++; Assert.Equal(HostSeat.Colour, r.Seat); Assert.False(r.IsPlayByPlay); }
        }
        Assert.InRange(reacted, 8, 32);

        var d3 = NewDirector(names: "小明");
        var said = new List<string>();
        for (int i = 0; i < 6; i++)
        {
            double t = i * (Director.KindCooldown + 1);
            d3.Push(Ev("fell", t, player: i + 1), t);
            said.Add(d3.Poll(t, false, false)!.Text.Replace("小明", ""));
        }
        Assert.True(said.Distinct().Count() >= 2);
    }

    [Fact]
    public void The_same_phrase_never_comes_twice_in_a_row_whatever_name_fills_it_and_tips_wait_before_coming_back()
    {
        for (int seed = 0; seed < 20; seed++)
        {
            var d = NewDirector(seed: seed, names: "小明");
            string? last = null;
            for (int i = 0; i < 12; i++)
            {
                double t = i * 4.0;
                d.Push(Ev("fell", t, player: i + 1), t);
                var r = d.Poll(t, false, false);
                if (r is null) continue;
                string phrase = System.Text.RegularExpressions.Regex.Replace(r.Text, "小明|某位玩家", "");
                Assert.NotEqual(last, phrase);
                last = phrase;
            }
        }
        var idle = NewDirector(seed: 3);
        idle.GameId = "rally";
        var tips = new List<string>();
        for (double t = 0; t < Director.IdleRepeatSeconds; t += 0.5)
            if (idle.Poll(t, false, false) is { } r) { Assert.DoesNotContain(r.Text, tips); tips.Add(r.Text); idle.Spoken(t, 2); }
        Assert.NotEmpty(tips);
    }

    [Fact]
    public void English_games_get_english_lines()
    {
        var d = NewDirector("en", names: "Amy");
        d.Push(new BroadcastEvent("trapdoor", "fell", 60, 3, "Amy", null, 0.85f), 1.0);
        var r = d.Poll(1.0, false, false)!;
        Assert.Contains("Amy", r.Text);
        Assert.Matches("[A-Za-z]", r.Text);
    }
}
