using PartyElephant.Core.Broadcast;
using PartyElephant.Core.Minigames;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>
/// The pacing of the live hosts (Core <see cref="Director"/>, shared by every minigame): the talk budget, per-kind cooldowns,
/// priority, the stale-event drop, banter in the quiet stretches and equal turns, checked on single events and on a synthetic
/// busy 36-kart Rally (and the other games) run through the director the way the TV does.
/// </summary>
public class CoreCommentaryPacingTests(ITestOutputHelper output)
{
    private static Director NewDirector(string lang = "zh-TW", int seed = 1, string game = "rally")
    {
        var v = new LineValidator(lang);
        v.SetRoster(Names);
        var d = new Director(lang, new Random(seed), v);
        d.ResetGame(game, 0);
        return d;
    }

    private static readonly string[] Names = Enumerable.Range(1, 36).Select(i => "車手" + ChineseNumber.From(i)).ToArray();

    private static BroadcastEvent Ev(string kind, float sig, int player = 1, string game = "rally") =>
        new(game, kind, 0, player, Names[(player - 1) % Names.Length], null, sig);

    // ---- single rules ----

    [Fact]
    public void Tiers_let_only_the_big_moments_cut_through()
    {
        Assert.Equal(Director.CallTier.Key, Director.TierOf(EventFeed.Winner("rally", 1, 1, "甲")));
        Assert.Equal(Director.CallTier.Key, Director.TierOf(EventFeed.From("rally", new FrameEvent(1, "finish", 1, 1f), _ => "甲")!));
        Assert.Equal(Director.CallTier.Major, Director.TierOf(EventFeed.From("rally", new FrameEvent(1, "overtake", 1, 1f), _ => "甲")!));      // a lead change
        Assert.Equal(Director.CallTier.Major, Director.TierOf(EventFeed.From("rally", new FrameEvent(1, "crash", 1, 18f), _ => "甲")!));       // a big crash
        Assert.Equal(Director.CallTier.Major, Director.TierOf(EventFeed.From("pop", new FrameEvent(1, "elim", 1, 3f), _ => "甲")!));           // an elimination
        Assert.Equal(Director.CallTier.Routine, Director.TierOf(EventFeed.From("rally", new FrameEvent(1, "overtake", 1, 14f), _ => "甲")!)); // a pass in the pack
        Assert.Equal(Director.CallTier.Routine, Director.TierOf(EventFeed.From("rally", new FrameEvent(1, "itemUse", 1, 0f), _ => "甲")!));
        Assert.Equal(Director.CallTier.Routine, Director.TierOf(EventFeed.From("bumper", new FrameEvent(1, "hit", 1, 5f), _ => "甲")!));
    }

    [Fact]
    public void Routine_events_are_not_called_one_by_one_but_summed_up_now_and_then()
    {
        var d = NewDirector();
        var outcomes = new List<string>();
        d.Outcome = outcomes.Add;
        d.Spoken(0, 0.5);
        int calls = 0, summaries = 0;
        for (double t = 1; t < 30; t += 0.25)
        {
            d.Push(Ev("bump", 0.3f, 1 + (int)(t * 4) % 36), t);
            if (d.Poll(t, false, false) is { } r)
            {
                if (r.Kind == LineKind.Call) calls++;
                if (r.Kind == LineKind.Summary) summaries++;
                d.Spoken(t, 2.5);
                t += 2.5;
            }
        }
        Assert.Equal(0, calls);
        Assert.Equal(1, summaries);
        Assert.Contains("batched", outcomes);
    }

    [Fact]
    public void The_talk_budget_stops_major_calls_but_not_the_key_ones()
    {
        var d = NewDirector();
        var outcomes = new List<string>();
        d.Outcome = outcomes.Add;
        d.Spoken(29, 30);                                         // 30 of the last 60 s were speech: over the budget
        Assert.True(d.TalkShare(60) >= Director.BudgetMax);
        d.Push(Ev("overtake", 0.8f), 60);
        Assert.Null(d.Poll(60, false, false));
        Assert.Contains("dropped:budget", outcomes);
        d.Push(EventFeed.Winner("rally", 1, 2, Names[1]), 60.1);
        var w = d.Poll(60.1, false, false);
        Assert.NotNull(w);
        Assert.Contains(Names[1], w!.Text);

        // and banter does not start while the budget is used up, but does once the minute has room again
        var b = NewDirector();
        b.Spoken(20, 25);
        for (double t = 45; t < 50; t += 0.5) Assert.Null(b.Poll(t, false, false));
        SpeechRequest? later = null;
        for (double t = 60; t < 100 && later is null; t += 0.5) later = b.Poll(t, false, false);
        Assert.NotNull(later);
        Assert.Equal(LineKind.Banter, later!.Kind);
    }

    [Fact]
    public void A_kind_cools_down_for_everyone_and_for_the_same_player_longer()
    {
        var d = NewDirector();
        var outcomes = new List<string>();
        d.Outcome = outcomes.Add;
        d.BanterOn = false;                                            // only the calls here
        d.Push(Ev("fell", 0.6f, 1), 1);
        Assert.NotNull(d.Poll(1, false, false));
        d.Spoken(1, 2);
        double t = 1 + Director.CallGapSeconds + 0.5;               // past the gap between calls, inside the kind's cooldown
        d.Push(Ev("fell", 0.6f, 2), t);
        Assert.Null(d.Poll(t, false, false));
        Assert.Contains("dropped:cooldown", outcomes);
        outcomes.Clear();
        t = 1 + Director.KindCooldown + 0.5;                          // after the kind's cooldown, but the first player again: still cooling
        Assert.True(t - 1 < Director.SameEventCooldown);
        d.Push(Ev("fell", 0.6f, 1), t);
        Assert.Null(d.Poll(t, false, false));
        Assert.Contains("dropped:cooldown", outcomes);
        d.Push(Ev("fell", 0.6f, 3), t + 0.2);                          // another player: called
        Assert.NotNull(d.Poll(t + 0.2, false, false));
    }

    [Fact]
    public void When_events_compete_only_the_best_is_called_and_the_rest_are_dropped()
    {
        var d = NewDirector();
        var outcomes = new List<string>();
        d.Outcome = outcomes.Add;
        d.Push(Ev("crash", 0.8f, 1), 5);
        d.Push(Ev("overtake", 0.8f, 2), 5);
        d.Push(Ev("finish", 0.95f, 3), 5);
        var r = d.Poll(5, false, false)!;
        Assert.Contains(Names[2], r.Text);                             // the finish for first beats the rest
        d.Spoken(5, 2);
        for (double t = 7.1; t < 9; t += 0.1) Assert.True(d.Poll(t, false, false) is null or { Kind: not LineKind.Call });
        Assert.Equal(2, outcomes.Count(o => o == "dropped:priority"));
    }

    [Fact]
    public void A_call_that_cannot_start_in_time_is_dropped_not_queued()
    {
        var d = NewDirector();
        var outcomes = new List<string>();
        d.Outcome = outcomes.Add;
        d.Push(Ev("overtake", 0.8f), 10);
        for (double t = 10; t < 12; t += 0.1) Assert.Null(d.Poll(t, speaking: true, speakingBanter: true));   // a major call does not cut banter
        d.Spoken(9, 3);
        Assert.Null(d.Poll(13, false, false));
        Assert.Contains("dropped:stale", outcomes);

        // a key event does cut the banter, with an interruption phrase
        d.Push(EventFeed.Winner("rally", 1, 4, Names[3]), 20);
        var cut = d.Poll(20.1, speaking: true, speakingBanter: true);
        Assert.NotNull(cut);
        Assert.True(cut!.Interrupt);
    }

    [Fact]
    public void Silence_comes_before_a_major_call()
    {
        var d = NewDirector();
        d.Spoken(4, 1);                                                // a line ended at 5
        d.Push(Ev("overtake", 0.8f), 5.2);
        Assert.Null(d.Poll(5.2, false, false));                        // too soon after the last line
        Assert.NotNull(d.Poll(5 + Director.CallSilence + 0.05, false, false));
    }

    [Fact]
    public void Without_a_writer_quiet_stretches_get_a_two_host_exchange()
    {
        foreach (var lang in new[] { "zh-TW", "en" })
            foreach (var game in new[] { "rally", "pop", "sizzle", "glide", "trapdoor", "bumper" })
            {
                var d = NewDirector(lang, 3, game);
                var lines = new List<SpeechRequest>();
                for (double t = 0; t < 30 && lines.Count < 2; t += 0.1)
                    if (d.Poll(t, false, false) is { } r) { lines.Add(r); d.Spoken(t, 2); t += 2; }
                Assert.True(lines.Count >= 2, $"{lang} {game}");
                Assert.All(lines, l => Assert.Equal(LineKind.Banter, l.Kind));
                Assert.NotEqual(lines[0].Seat, lines[1].Seat);           // one sets up, the other answers
            }
    }

    [Fact]
    public void With_a_writer_the_director_asks_for_banter_and_says_none_of_its_own()
    {
        var d = NewDirector();
        d.UseWriter = true;
        Assert.False(d.WantsBanter(1, false));
        Assert.True(d.WantsBanter(Director.QuietSeconds + 0.1, false));
        Assert.False(d.WantsBanter(Director.QuietSeconds + 0.1, speaking: true));
        Assert.Null(d.Poll(Director.QuietSeconds + 0.1, false, false));
        d.QueueBusy = true;
        Assert.False(d.WantsBanter(Director.QuietSeconds + 0.2, false));
    }

    [Fact]
    public void Leads_alternate_and_the_other_host_answers()
    {
        var d = NewDirector(seed: 5);
        var seats = new List<HostSeat>();
        double t = 0;
        for (int i = 0; i < 6; i++)
        {
            t += Director.KindCooldown + 1;
            d.Push(Ev(i % 2 == 0 ? "overtake" : "crash", 0.8f, i + 1), t);
            var r = d.Poll(t, false, false)!;
            seats.Add(r.Seat);
            d.Spoken(t, 2.5);
        }
        Assert.Equal(3, seats.Count(s => s == HostSeat.PlayByPlay));
        for (int i = 1; i < seats.Count; i++) Assert.NotEqual(seats[i - 1], seats[i]);

        var air = new Airtime();
        air.Spoken(0, 10, HostSeat.PlayByPlay);
        Assert.Equal(HostSeat.Colour, air.Lead());
        air.Spoken(10, 10, HostSeat.Colour);
        Assert.Equal(HostSeat.PlayByPlay, air.Lead());                  // even: the one who did not speak last
    }

    [Fact]
    public void A_moment_can_be_opened_by_either_host()
    {
        var plan = MomentPlans.Plan(new Moment(MomentKind.GiftSteal, ["甲"], Other: "乙"), "zh-TW", PartySetup.None, null, new Random(1));
        Assert.Equal(HostSeat.PlayByPlay, plan.Key[0].Seat);
        var swapped = MomentPlans.Orient(plan, HostSeat.Colour);
        Assert.Equal(HostSeat.Colour, swapped.Key[0].Seat);
        Assert.Equal(HostSeat.PlayByPlay, swapped.Fallback[0].Seat);
        Assert.Same(plan, MomentPlans.Orient(plan, HostSeat.PlayByPlay));
    }

    [Fact]
    public void Every_banter_line_passes_the_validator()
    {
        foreach (var (lang, text) in BanterPool.All(["rally", "pop", "sizzle", "glide", "trapdoor", "bumper"]))
        {
            var v = new LineValidator(lang);
            Assert.True(v.Check(text, playByPlay: false).Ok, $"{lang}: {text} ({v.Check(text, false).Reason})");
        }
        foreach (var (lang, key, text) in TemplateLines.All().Where(x => x.Key.EndsWith(".summary")))
            Assert.True(new LineValidator(lang).Check(text, playByPlay: false).Ok, $"{lang} {key}: {text}");
    }

    // ---- the ranking screen and the podium ----

    [Fact]
    public void The_ranking_screen_gets_a_quick_exchange_that_ends_before_its_countdown()
    {
        foreach (var lang in new[] { "zh-TW", "en" })
        {
            var rows = new List<StandingRow> { new(1, "小明", 1, 30), new(2, "Ada", 2, 28), new(3, "Tom", 3, 10), new(4, "小華", 4, 5) };
            var before = new Dictionary<int, int> { [1] = 2, [2] = 1, [3] = 3, [4] = 4 };
            var v = new LineValidator(lang);
            v.SetRoster(["小明", "Ada", "Tom", "小華"]);
            var lines = RankingLines.Plan(lang, "Tom", lang == "en" ? "Jingle Rally" : "叮噹飆車", rows, before, 10, HostSeat.Colour, new Random(1));
            Assert.Equal(2, lines.Count);
            Assert.Equal(HostSeat.Colour, lines[0].Seat);                  // the host whose turn it is opens
            Assert.Equal(HostSeat.PlayByPlay, lines[1].Seat);              // the other one answers
            Assert.Contains("Tom", lines[0].Text);
            Assert.Contains("小明", lines[1].Text);                         // a lead change
            Assert.All(lines, l => Assert.True(v.Check(l.Text, false).Ok, l.Text));
            // planned by estimated length: the exchange ends before the countdown, with a margin
            string svc = lang == "en" ? "en" : "zh";
            double t = RankingLines.Latency;
            foreach (var l in lines) t += SpeechCacheMath.EstimateSeconds(svc, l.Text) + RankingLines.Gap + RankingLines.Latency;
            Assert.True(t - RankingLines.Gap - RankingLines.Latency <= 10 - RankingLines.Margin);
            // little time left: only what fits, nothing cut
            Assert.True(RankingLines.Plan(lang, "Tom", null, rows, before, 4, HostSeat.Colour, new Random(1)).Count <= 1);
            Assert.Empty(RankingLines.Plan(lang, "Tom", null, rows, before, 1.5, HostSeat.Colour, new Random(1)));
        }
    }

    [Fact]
    public void The_podium_builds_up_to_each_reveal_reacts_with_a_stat_and_closes_with_banter()
    {
        foreach (var lang in new[] { "zh-TW", "en" })
        {
            string Game(string id) => lang == "en" ? "Jingle " + id : id switch { "rally" => "叮噹飆車", "pop" => "叮噹爆爆樂", _ => "撞撞大賽" };
            var entries = new List<PodiumEntry>
            {
                new(1, "小明", PodiumShow.Stat(lang, [(1, "rally", 1), (2, "pop", 1), (3, "bumper", 4)], 8, null, 40, Game)),
                new(2, "Ada", PodiumShow.Stat(lang, [(1, "rally", 6), (2, "pop", 2), (3, "bumper", 1)], 8, null, 30, Game)),
                new(3, "Tom", PodiumShow.Stat(lang, [(1, "rally", 3)], 8, lang == "en" ? "hit Ada with the Snowball from about 30 m away" : "用雪球從大約三十公尺外打中Ada", 20, Game)),
            };
            Assert.Contains(lang == "en" ? "two round wins" : "贏了兩局", entries[0].Stat);
            Assert.Contains(lang == "en" ? "comeback" : "追上來", entries[1].Stat);
            Assert.Contains(lang == "en" ? "Snowball" : "雪球", entries[2].Stat);
            var show = new PodiumShow(lang, entries, HostSeat.PlayByPlay, new Random(2));
            var v = new LineValidator(lang);
            v.SetRoster(["小明", "Ada", "Tom"]);
            Assert.All(show.Lines, l => Assert.True(v.Check(l, false).Ok, l));

            var said = new List<(double At, BanterLine Line)>();
            int revealed = 4;
            double speakingUntil = 0;
            for (double t = 0; t < 120; t += 0.1)
            {
                // the screen: each reveal waits until the hosts are ready for it
                int nextPlace = revealed - 1;
                if (nextPlace >= 1 && !show.HoldsReveal(nextPlace, t)) { revealed = nextPlace; show.Revealed(nextPlace, t); }
                bool speaking = t < speakingUntil;
                if (show.Next(t, speaking) is { } line) { said.Add((t, line)); speakingUntil = t + 0.8 + SpeechCacheMath.EstimateSeconds(lang == "en" ? "en" : "zh", line.Text); }
            }
            foreach (var s in said) output.WriteLine($"{s.At:0.0} {s.Line.Seat} {s.Line.Text}"); output.WriteLine($"revealed {revealed}");
            Assert.True(show.Done);
            Assert.Equal(9, said.Count);                                    // three build-ups, three reactions, two banter lines, the celebration
            Assert.Contains("Tom", said[1].Line.Text);
            Assert.Contains("Ada", said[3].Line.Text);
            Assert.Contains("小明", said[5].Line.Text);
            Assert.Equal(5, said.Count(s => s.Line.Seat == HostSeat.Colour) + (said.Count(s => s.Line.Seat == HostSeat.PlayByPlay) == 4 ? 0 : 99));
            for (int i = 1; i < said.Count; i++) Assert.True(said[i].At - said[i - 1].At > 1.0, "pauses between the steps");
        }
    }

    // ---- a whole round, synthetic ----

    /// <summary>One synthetic round through the director as the TV runs it: 10 polls a second, a speech service that starts a
    /// line <paramref name="latency"/> s after it is asked for and speaks at the planner's estimated rate, a key call cutting a line.</summary>
    private static (CommentaryStats Stats, List<string> Outcomes, int Offered) Simulate(string game, int karts, double seconds, int seed, string lang = "zh-TW", double latency = 0.6)
    {
        var rng = new Random(seed);
        var d = NewDirector(lang, seed, game);
        var outcomes = new List<string>();
        d.Outcome = outcomes.Add;
        var stats = new CommentaryStats();
        stats.Begin(game, 0);
        (SpeechRequest Req, double Start, double End)? line = null;
        int offered = 0;
        string? Name(int id) => Names[id % Names.Length];
        d.Push(EventFeed.Start(game, 0), 0);
        for (double t = 0; t < seconds; t += 0.1)
        {
            foreach (var fe in SyntheticEvents(game, karts, t, seconds, rng))
                if (EventFeed.From(game, fe, Name) is { } e) { offered++; d.Push(e, t); }
            if (t >= seconds - 0.1) d.Push(EventFeed.Winner(game, 0, 1, Names[0]), t);
            if (line is { } l && t >= l.End)
            {
                d.Spoken(l.Start, l.End - l.Start, l.Req.Seat);
                stats.Line(l.Start, l.End - l.Start, l.Req.Seat, l.Req.Kind);
                line = null;
            }
            bool speaking = line is not null;
            var r = d.Poll(t, speaking, speaking && !line!.Value.Req.IsPlayByPlay);
            if (r is null) continue;
            if (line is { } cut)
            {
                double heard = Math.Max(0, t - cut.Start);
                if (heard > 0) { d.Spoken(cut.Start, heard, cut.Req.Seat); stats.Line(cut.Start, heard, cut.Req.Seat, cut.Req.Kind); }
            }
            double start = t + latency;
            line = (r, start, start + SpeechCacheMath.EstimateSeconds(lang == "en" ? "en" : "zh", r.Text));
        }
        stats.End(seconds);
        return (stats, outcomes, offered);
    }

    /// <summary>
    /// A busy stream: per kart about one event every 6 s in Rally (36 karts: about six a second), the kinds and values of a real race
    /// (passes all over the field, a few for the lead, crashes, items, boosts, falls, the final lap and the finishes at the end).
    /// </summary>
    private static IEnumerable<FrameEvent> SyntheticEvents(string game, int karts, double t, double length, Random rng)
    {
        int tick = (int)(t * 60);
        double perKart = 0.1 / 6;
        for (int k = 0; k < karts; k++)
        {
            if (rng.NextDouble() >= perKart) continue;
            int p = k + 1;
            double x = rng.NextDouble();
            yield return game switch
            {
                "rally" => x switch
                {
                    < 0.30 => new FrameEvent(tick, "overtake", p, rng.NextDouble() < 0.04 ? 1 : 2 + rng.Next(karts - 1)),
                    < 0.45 => new FrameEvent(tick, "crash", p, rng.NextDouble() < 0.1 ? 16f : 8f),
                    < 0.60 => new FrameEvent(tick, "boost", p, rng.Next(4)),
                    < 0.72 => new FrameEvent(tick, "itemUse", p, rng.Next(12)),
                    < 0.84 => new FrameEvent(tick, "itemHit", p, rng.Next(12)),
                    < 0.90 => new FrameEvent(tick, "bump", p),
                    < 0.95 => new FrameEvent(tick, "jump", p),
                    < 0.98 => new FrameEvent(tick, "dodge", p),
                    _ => new FrameEvent(tick, "fell", p),
                },
                "pop" => x switch
                {
                    < 0.45 => new FrameEvent(tick, "pop", p, rng.Next(14)),
                    < 0.60 => new FrameEvent(tick, "steal", p),
                    < 0.68 => new FrameEvent(tick, "elim", p, rng.Next(14)),
                    < 0.80 => new FrameEvent(tick, "itemUse", p),
                    < 0.90 => new FrameEvent(tick, "fall", p),
                    _ => new FrameEvent(tick, "boost", p),
                },
                "sizzle" => x switch { < 0.5 => new FrameEvent(tick, "cooked", p), < 0.6 => new FrameEvent(tick, "lost", p), < 0.8 => new FrameEvent(tick, "hit", p, 5f), _ => new FrameEvent(tick, "land", p, 8f) },
                "glide" => x switch { < 0.2 => new FrameEvent(tick, "out", p), < 0.6 => new FrameEvent(tick, "hit", p, 5f), _ => new FrameEvent(tick, "bump", p) },
                "trapdoor" => x switch { < 0.1 => new FrameEvent(tick, "fell", p), < 0.3 => new FrameEvent(tick, "flung", p), < 0.6 => new FrameEvent(tick, "shoved", p, 5f), _ => new FrameEvent(tick, "shove", p) },
                _ => x switch { < 0.1 => new FrameEvent(tick, "fell", p), < 0.3 => new FrameEvent(tick, "pop", p, 5f), < 0.7 => new FrameEvent(tick, "hit", p, 8f), _ => new FrameEvent(tick, "dash", p) },
            };
        }
        if (game == "rally")
        {
            if (Math.Abs(t - length * 0.66) < 0.05) yield return new FrameEvent(tick, "lastLap", 1);
            if (t > length * 0.66 && t < length * 0.7 && rng.NextDouble() < 0.3) yield return new FrameEvent(tick, "lastLap", 1 + rng.Next(karts));
            if (Math.Abs(t - (length - 20)) < 0.05) { yield return new FrameEvent(tick, "finish", 1, 1); yield return new FrameEvent(tick, "lastCall", -1); }
            if (t > length - 20 && rng.NextDouble() < 0.08) yield return new FrameEvent(tick, "finish", 2 + rng.Next(karts - 1), 2 + rng.Next(karts - 1));
        }
    }

    [Theory]
    [InlineData("rally", 36, 1)]
    [InlineData("rally", 36, 2)]
    [InlineData("rally", 8, 3)]
    [InlineData("pop", 36, 4)]
    [InlineData("pop", 8, 5)]
    [InlineData("sizzle", 8, 6)]
    [InlineData("glide", 8, 7)]
    [InlineData("trapdoor", 8, 8)]
    [InlineData("bumper", 8, 9)]
    public void A_busy_round_leaves_silence_room_for_banter_and_equal_turns(string game, int karts, int seed)
    {
        foreach (var lang in new[] { "zh-TW", "en" })
        {
            var (stats, outcomes, offered) = Simulate(game, karts, 180, seed, lang);
            var s = stats.Summarize(180);
            output.WriteLine($"{lang} {karts} karts, {offered} events: " + stats.Format(180) + "; outcomes " +
                string.Join(", ", outcomes.GroupBy(o => o).OrderBy(g => g.Key).Select(g => $"{g.Key}={g.Count()}")));
            Assert.InRange(s.SilenceShare, 0.40, 1.0);                          // speech at most about 60 % of the round, with real gaps
            Assert.True(s.LongestSilence < 25, $"longest silence {s.LongestSilence:0.0} s");    // but no dead stretch either
            Assert.True(s.CannedLines <= 3 + 180 / 12, $"{s.CannedLines} canned lines");      // at most about five a minute
            Assert.True(s.BanterShareOfSpeech >= 0.3, $"banter {s.BanterShareOfSpeech:P0} of speech");
            Assert.True(s.SecondsImbalance <= 0.2, $"host time gap {s.SecondsImbalance:P0}");
            Assert.True(s.LinesImbalance <= 0.2, $"host line gap {s.LinesImbalance:P0}");
            Assert.True(offered > 100 || game is not ("rally" or "pop") || karts < 36);
        }
    }

    [Fact]
    public void Over_a_long_party_the_hosts_share_the_air_within_ten_percent()
    {
        var d = NewDirector();
        var stats = new CommentaryStats();
        stats.Begin("party", 0);
        double now = 0;
        foreach (var (game, seed) in new[] { ("rally", 1), ("pop", 2), ("bumper", 3), ("rally", 4), ("sizzle", 5), ("trapdoor", 6) })
        {
            var (s, _, _) = Simulate(game, 36, 180, seed);
            var sum = s.Summarize(180);
            stats.Line(now, sum.PbpSeconds, HostSeat.PlayByPlay, LineKind.Call);
            stats.Line(now, sum.ColSeconds, HostSeat.Colour, LineKind.Call);
            now += 180;
        }
        // each round is balanced by itself (the director's airtime runs over the party in the game; here each round starts fresh)
        var all = stats.Summarize(now);
        output.WriteLine($"pbp {all.PbpSeconds:0} s, colour {all.ColSeconds:0} s, gap {all.SecondsImbalance:P0}");
        Assert.True(all.SecondsImbalance <= 0.1);
    }
}
