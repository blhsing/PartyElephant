using PartyElephant.Core;
using PartyElephant.Core.Broadcast;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>The prefetch planner and scheduler (plan 4.9): what to render ahead, in which order, within which bounds.</summary>
public class CorePrefetchTests(ITestOutputHelper output)
{
    private static string FindData(string file)
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "game", "data", file))) return Path.Combine(d.FullName, "game", "data", file);
        throw new FileNotFoundException(file);
    }

    private static readonly VoiceCatalogue Cat = VoiceCatalogue.Load(FindData("voices.json"));

    private static PrefetchInput Input(int players, string game = "sizzle", string lang = "zh-TW", bool party = true, int max = PrefetchPlanner.DefaultMaxClips, PartySetup? setup = null, IEnumerable<string>? names = null)
    {
        var list = (names ?? Enumerable.Range(1, players).Select(i => lang == "en" ? $"Player{i}x" : $"玩家{i}")).ToList();
        var pbp = Cat.Resolve(HostSeat.PlayByPlay, null, null);
        var col = Cat.Resolve(HostSeat.Colour, null, pbp.Id);
        return new PrefetchInput(Cat, pbp, col, lang, game, game, list, setup ?? PartySetup.None, 14, party, max);
    }

    private static readonly string[] Games = ["sizzle", "glide", "trapdoor", "bumper"];

    // ------------------------------------------------------------------ planner

    [Fact]
    public void Real_counts_per_game_for_4_12_and_36_players()
    {
        output.WriteLine("lang game players | uncapped | planned (cap 600) | cut | est. MB | start/idle/react generic | winner | event lines");
        foreach (var lang in new[] { "zh-TW", "en" })
            foreach (var game in Games)
                foreach (int n in new[] { 4, 12, 36 })
                {
                    var uncapped = PrefetchPlanner.Plan(Input(n, game, lang, max: 100_000));
                    var plan = PrefetchPlanner.Plan(Input(n, game, lang));
                    output.WriteLine($"{lang,-5} {game,-9} {n,2} | {uncapped.Items.Count,4} | {plan.Items.Count,3} | {plan.CutByCap,4} | {plan.EstimatedBytes / 1048576.0,5:0.0} | "
                        + $"{plan.Items.Count(i => i.Source.EndsWith(".start") || i.Source.EndsWith(".idle") || i.Source.EndsWith(".react"))} | {plan.Items.Count(i => i.Source.EndsWith(".winner"))} | "
                        + $"{plan.Items.Count(i => i.Source.StartsWith(game + ".") && !i.Source.EndsWith(".winner") && !i.Source.EndsWith(".start") && !i.Source.EndsWith(".idle") && !i.Source.EndsWith(".react"))} | moments {plan.Items.Count(i => i.Source.StartsWith("moment."))}");
                    Assert.True(plan.Items.Count <= 600);
                    Assert.True(uncapped.Items.Count >= plan.Items.Count);
                }
    }

    [Fact]
    public void The_plan_never_exceeds_the_cap_and_keeps_the_best_clips()
    {
        var full = PrefetchPlanner.Plan(Input(36, max: 100_000));
        var capped = PrefetchPlanner.Plan(Input(36, max: 200));
        Assert.Equal(200, capped.Items.Count);
        Assert.Equal(full.Items.Count - 200, capped.CutByCap);
        Assert.Equal(full.Items.Take(200).Select(i => i.Key), capped.Items.Select(i => i.Key));
        Assert.True(PrefetchPlanner.Plan(Input(36)).Items.Count <= PrefetchPlanner.DefaultMaxClips);
    }

    [Fact]
    public void Items_are_sorted_best_first_with_the_start_call_and_greeting_ahead_of_everything_named()
    {
        var plan = PrefetchPlanner.Plan(Input(4));
        for (int i = 1; i < plan.Items.Count; i++) Assert.True(plan.Items[i - 1].Priority >= plan.Items[i].Priority);
        Assert.StartsWith("sizzle.start", plan.Items[0].Source);
        int firstNamed = plan.Items.ToList().FindIndex(i => i.Text.Contains("玩家"));
        Assert.True(plan.Items.Take(firstNamed).Any(i => i.Source.EndsWith(".start")));
        Assert.True(plan.Items.Take(firstNamed).Any(i => i.Source.StartsWith("moment.LobbyGreeting")));
    }

    [Fact]
    public void Play_by_play_kinds_come_before_tips_and_big_events_before_small_ones()
    {
        var plan = PrefetchPlanner.Plan(Input(4, "sizzle"));
        int Pos(string source, Delivery? level = null) => plan.Items.ToList().FindIndex(i => i.Source == source && (level is null || i.Level == level));
        Assert.True(Pos("sizzle.done", Delivery.Shouting) < Pos("sizzle.cooked", Delivery.Lively));
        Assert.True(Pos("sizzle.done", Delivery.Shouting) < Pos("sizzle.lost", Delivery.Shouting));
        Assert.True(Pos("sizzle.cooked", Delivery.Lively) < Pos("sizzle.hit", Delivery.Lively));
        Assert.True(Pos("sizzle.lost", Delivery.Shouting) < Pos("sizzle.react", Delivery.Shouting));
    }

    [Fact]
    public void Levels_are_lively_and_shouting_and_dramatic_only_for_the_winner_and_first_place()
    {
        var plan = PrefetchPlanner.Plan(Input(6, max: 100_000));
        foreach (var i in plan.Items.Where(i => i.Level == Delivery.Dramatic))
            Assert.True(i.Source is "sizzle.winner" or "moment.PodiumFirst" or "moment.PodiumFirst.fallback", i.Source);
        Assert.DoesNotContain(plan.Items, i => i.Level == Delivery.Calm);
        // a big call is planned shouting first
        var done = plan.Items.Where(i => i.Source == "sizzle.done").ToList();
        Assert.Contains(done, i => i.Level == Delivery.Shouting);
        Assert.True(done.Where(i => i.Level == Delivery.Shouting).Min(i => -i.Priority) < done.Where(i => i.Level == Delivery.Lively).Min(i => -i.Priority));
    }

    [Fact]
    public void Every_name_gets_each_name_template_once_per_level_and_generic_lines_are_not_repeated()
    {
        var plan = PrefetchPlanner.Plan(Input(4, "bumper", max: 100_000));
        foreach (var name in new[] { "玩家1", "玩家4" })
            Assert.Equal(2, plan.Items.Count(i => i.Source == "bumper.fell" && i.Level == Delivery.Shouting && i.Text.Contains(name)));
        Assert.Equal(plan.Items.Count, plan.Items.Select(i => i.Key).Distinct().Count());
        // generic lines: start has 2 variants x 2 levels, once, whatever the number of players
        Assert.Equal(4, plan.Items.Count(i => i.Source == "bumper.start"));
        Assert.Equal(PrefetchPlanner.Plan(Input(36, "bumper", max: 100_000)).Items.Count(i => i.Source == "bumper.start"), 4);
    }

    [Fact]
    public void Kinds_that_can_never_be_called_are_not_rendered()
    {
        var plan = PrefetchPlanner.Plan(Input(4, "bumper", max: 100_000));
        Assert.DoesNotContain(plan.Items, i => i.Source is "bumper.land" or "bumper.dash");       // significance below the director's minimum
        Assert.DoesNotContain(plan.Items, i => i.Source is "sizzle.land");
        Assert.DoesNotContain(plan.Items, i => i.Text.Contains("{"));
    }

    [Fact]
    public void Texts_are_exactly_what_the_live_path_sends_and_keys_match()
    {
        var setup = new PartySetup("新竹", "ACME", "愛克米", true);
        var plan = PrefetchPlanner.Plan(Input(2, setup: setup, max: 100_000));
        // the group spelling hint replaces the group name in the sent text, as in BroadcastController.Say
        Assert.DoesNotContain(plan.Items, i => i.Text.Contains("ACME"));
        Assert.Contains(plan.Items, i => i.Text.Contains("愛克米"));
        foreach (var i in plan.Items)
        {
            var voice = Cat.Find(i.VoiceId)!;
            Assert.Equal(ClipKey.Compute(i.VoiceId, i.Level, "zh", i.Text, ClipKey.VoiceVersion(Cat, voice, i.Level, "zh")), i.Key);
            Assert.Equal(i.Seat == HostSeat.PlayByPlay ? Cat.Resolve(HostSeat.PlayByPlay, null, null).Id : Cat.Resolve(HostSeat.Colour, null, Cat.DefaultPlayByPlay).Id, i.VoiceId);
        }
    }

    [Fact]
    public void Names_that_fail_the_validator_are_skipped_and_duplicates_and_blanks_ignored()
    {
        // a name that makes every call too long for play-by-play, a blank, a duplicate
        string tooLong = new('長', 40);
        var plan = PrefetchPlanner.Plan(Input(0, "bumper", names: ["小明", "小明", "  ", tooLong], max: 100_000));
        Assert.DoesNotContain(plan.Items.Where(i => i.Source.StartsWith("bumper.")), i => i.Text.Contains(tooLong));
        Assert.Contains(plan.Items, i => i.Text.Contains("小明"));
        Assert.Equal(plan.Items.Count, plan.Items.Select(i => i.Key).Distinct().Count());
    }

    [Fact]
    public void English_names_with_latin_letters_pass_in_english_and_chinese_lines_hold_the_roster()
    {
        var en = PrefetchPlanner.Plan(Input(0, "glide", "en", names: ["Alice", "Bob"], max: 100_000));
        Assert.Contains(en.Items, i => i.Text.Contains("Alice") && i.Lang == "en");
        var zh = PrefetchPlanner.Plan(Input(0, "glide", "zh-TW", names: ["Alice", "小美"], max: 100_000));
        Assert.Contains(zh.Items, i => i.Text.Contains("Alice"));        // roster names may hold Latin letters
    }

    [Fact]
    public void Adding_a_name_adds_only_that_names_clips()
    {
        var before = PrefetchPlanner.Plan(Input(0, names: ["甲", "乙"], max: 100_000));
        var after = PrefetchPlanner.Plan(Input(0, names: ["甲", "乙", "丙"], max: 100_000));
        var keys = before.Items.Select(i => i.Key).ToHashSet();
        var added = after.Items.Where(i => !keys.Contains(i.Key)).ToList();
        Assert.NotEmpty(added);
        Assert.All(added, i => Assert.Contains("丙", i.Text));
        Assert.Empty(before.Items.Select(i => i.Key).Except(after.Items.Select(i => i.Key)));
    }

    [Fact]
    public void Changing_the_voice_changes_every_key()
    {
        var a = PrefetchPlanner.Plan(Input(3, max: 100_000));
        var otherVoice = Cat.Voices.First(v => v.Id != Cat.DefaultPlayByPlay && v.Id != Cat.DefaultColour);
        var input = Input(3, max: 100_000) with { PlayByPlay = otherVoice };
        var b = PrefetchPlanner.Plan(input);
        var pbpKeys = a.Items.Where(i => i.Seat == HostSeat.PlayByPlay).Select(i => i.Key).ToHashSet();
        Assert.Empty(b.Items.Where(i => i.Seat == HostSeat.PlayByPlay).Select(i => i.Key).Where(pbpKeys.Contains));
    }

    [Fact]
    public void Without_a_game_only_the_party_moments_are_planned_and_without_moments_only_the_game()
    {
        var moments = PrefetchPlanner.Plan(Input(3) with { GameId = null });
        Assert.All(moments.Items, i => Assert.StartsWith("moment.", i.Source));
        var game = PrefetchPlanner.Plan(Input(3, party: false));
        Assert.All(game.Items, i => Assert.StartsWith("sizzle.", i.Source));
        Assert.Empty(PrefetchPlanner.Plan(Input(0, party: false) with { GameId = null }).Items);
    }

    [Fact]
    public void Estimated_size_per_party_is_reported()
    {
        foreach (int n in new[] { 4, 12, 36 })
        {
            long total = 0, clips = 0;
            foreach (var game in Games) { var p = PrefetchPlanner.Plan(Input(n, game)); total += p.EstimatedBytes; clips += p.Items.Count; }
            output.WriteLine($"{n} players: 4 games at the cap -> {clips} clips (some shared), estimated {total / 1048576.0:0.0} MB if nothing is shared");
        }
        Assert.True(PrefetchPlanner.Plan(Input(36)).EstimatedBytes < 100L * 1048576);
    }

    [Fact]
    public void Later_games_come_after_the_selected_games_best_clips_and_share_the_cap()
    {
        var one = PrefetchPlanner.Plan(Input(4, "sizzle", max: 100_000));
        var all = PrefetchPlanner.Plan(Input(4, "sizzle", max: 100_000) with { LaterGames = ["glide", "trapdoor", "sizzle"] });
        Assert.True(all.Items.Count > one.Items.Count + 100);
        Assert.Equal(one.Items.Count, all.Items.Count(i => one.Items.Any(o => o.Key == i.Key)));
        double bestLater = all.Items.Where(i => !i.Source.StartsWith("sizzle.") && !i.Source.StartsWith("moment.")).Max(i => i.Priority);
        Assert.True(bestLater <= 10 * PrefetchPlanner.LaterGameShare + 1e-9);
        // the first done-calls of the selected game outrank every clip of the later games
        Assert.True(all.Items.Take(40).All(i => i.Source.StartsWith("sizzle.") || i.Source.StartsWith("moment.")));
        var capped = PrefetchPlanner.Plan(Input(36, "sizzle", max: 600) with { LaterGames = ["glide", "trapdoor", "bumper"] });
        Assert.Equal(600, capped.Items.Count);
        Assert.DoesNotContain(capped.Items, i => i.Source.StartsWith("glide.") && i.Text.Contains("玩家"));      // 36 players already fill the cap: only the later games' generic lines fit
    }

    // ------------------------------------------------------------------ scheduler

    [Fact]
    public void Scheduler_budget_limits_starts_but_a_cancelled_request_is_refunded()
    {
        var s = new PrefetchScheduler();
        s.SetPlan(SmallPlan(10), _ => false);
        s.SetBudget(3);
        double t = 0;
        var a = s.Next(t += 1)!; s.Completed(a.Key, true, false, t);
        var b = s.Next(t += 1)!;
        s.Completed(b.Key, false, true, t);                      // aborted for live speech: refunded
        Assert.Equal(2, s.BudgetLeft);
        var b2 = s.Next(t += 1)!; s.Completed(b2.Key, true, false, t);
        var c = s.Next(t += 1)!; s.Completed(c.Key, true, false, t);
        Assert.Null(s.Next(t += 1));
        Assert.True(s.Finished);                                  // budget used up: nothing more to wait for
        Assert.Equal(3, s.Ready);
    }

    private static PrefetchPlan SmallPlan(int n) =>
        new(Enumerable.Range(0, n).Select(i => new PrefetchItem(ClipKey.Compute("v", Delivery.Lively, "zh", "t" + i, "1"), HostSeat.PlayByPlay, "v", Delivery.Lively, "zh", "t" + i, 100 - i, "t")).ToList(), 0, n);

    [Fact]
    public void Scheduler_never_runs_more_than_two_requests_and_spaces_starts()
    {
        var s = new PrefetchScheduler();
        s.SetPlan(SmallPlan(10), _ => false);
        double t = 10;
        var a = s.Next(t);
        Assert.NotNull(a);
        Assert.Null(s.Next(t + 0.1));                         // too soon after the last start
        var b = s.Next(t + 0.3);
        Assert.NotNull(b);
        Assert.Null(s.Next(t + 5));                           // two in flight: cap
        Assert.Equal(2, s.InFlight);
        s.Completed(a!.Key, true, false, t + 6);
        Assert.NotNull(s.Next(t + 6));
        Assert.Equal(2, s.InFlight);
    }

    [Fact]
    public void Scheduler_serves_the_plan_in_order_and_skips_ready_items()
    {
        var plan = SmallPlan(5);
        var ready = new HashSet<string> { plan.Items[0].Key, plan.Items[2].Key };
        var s = new PrefetchScheduler();
        s.SetPlan(plan, ready.Contains);
        Assert.Equal(2, s.Ready);
        Assert.Equal(5, s.Total);
        var order = new List<string>();
        double t = 0;
        while (s.Next(t += 1) is { } i) { order.Add(i.Text); s.Completed(i.Key, true, false, t); }
        Assert.Equal(["t1", "t3", "t4"], order);
        Assert.True(s.Finished);
        Assert.Equal(5, s.Ready);
    }

    [Fact]
    public void Scheduler_yields_to_live_speech_and_waits_a_cooldown_afterwards()
    {
        var s = new PrefetchScheduler();
        s.SetPlan(SmallPlan(10), _ => false);
        var a = s.Next(1)!;
        s.SetLive(true, 2);
        Assert.True(s.ShouldAbort);                            // cancel what is in flight
        Assert.Null(s.Next(3));
        s.Completed(a.Key, false, true, 2.1);                  // aborted by us: not a failure, stays queued
        Assert.False(s.ShouldAbort);
        Assert.Null(s.Next(30));                               // live still active
        s.SetLive(false, 40);
        Assert.Null(s.Next(40.5));                             // inside the cooldown
        Assert.Null(s.Next(41.4));
        var again = s.Next(41.6);
        Assert.NotNull(again);
        Assert.Equal(a.Key, again!.Key);                       // the aborted item is first in line again
        Assert.Equal(0, s.Skipped);
    }

    [Fact]
    public void Scheduler_backs_off_after_failures_and_gives_up_on_an_item_after_two()
    {
        var s = new PrefetchScheduler();
        var plan = SmallPlan(3);
        s.SetPlan(plan, _ => false);
        double t = 100;
        var a = s.Next(t)!;
        s.Completed(a.Key, false, false, t);
        Assert.Null(s.Next(t + 1));                             // backing off 2 s
        var a2 = s.Next(t + 2.5)!;
        Assert.Equal(a.Key, a2.Key);                            // second attempt
        s.Completed(a2.Key, false, false, t + 3);
        Assert.Equal(1, s.Skipped);
        Assert.Null(s.Next(t + 4));                             // 4 s back-off
        var next = s.Next(t + 8)!;
        Assert.NotEqual(a.Key, next.Key);
        s.Completed(next.Key, true, false, t + 9);              // success resets the back-off
        Assert.NotNull(s.Next(t + 10));
    }

    [Fact]
    public void Scheduler_resumes_a_new_plan_and_drops_in_flight_items_that_are_no_longer_wanted()
    {
        var plan = SmallPlan(6);
        var s = new PrefetchScheduler();
        s.SetPlan(plan, _ => false);
        var a = s.Next(1)!;
        var b = s.Next(2)!;
        s.Completed(a.Key, true, false, 3);
        // roster changed: item b is gone from the plan, a is cached, a new item appeared
        var changed = new PrefetchPlan([.. plan.Items.Where(i => i.Key != b.Key), new PrefetchItem(ClipKey.Compute("v", Delivery.Lively, "zh", "new", "1"), HostSeat.PlayByPlay, "v", Delivery.Lively, "zh", "new", 200, "new")], 0, 6);
        var unwanted = s.SetPlan(changed, k => k == a.Key);
        Assert.Equal([b.Key], unwanted);
        Assert.Equal(1, s.Ready);
        Assert.Equal(0, s.InFlight);
        Assert.Equal("t2", s.Next(5)!.Text);                    // t0 is cached, t1 was dropped from the plan
    }

    [Fact]
    public void Scheduler_clear_returns_what_to_cancel_and_forgets_the_plan()
    {
        var s = new PrefetchScheduler();
        s.SetPlan(SmallPlan(4), _ => false);
        var a = s.Next(1)!;
        Assert.Equal([a.Key], s.Clear());
        Assert.Equal(0, s.Total);
        Assert.Null(s.Next(10));
        Assert.True(s.Finished);
    }

    [Fact]
    public void A_clip_lost_from_the_cache_is_wanted_again()
    {
        var plan = SmallPlan(2);
        var s = new PrefetchScheduler();
        s.SetPlan(plan, _ => true);
        Assert.True(s.Finished);
        s.Lost(plan.Items[1].Key);
        Assert.False(s.Finished);
        Assert.Equal("t1", s.Next(1)!.Text);
    }
}
