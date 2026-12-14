using PartyElephant.Core.Broadcast;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Tests;

/// <summary>Good use of items and talents: the judge (from frame events and positions) and the hosts' reaction to it.</summary>
public class CorePlayJudgeTests
{
    private const int Hz = 60;

    private static FrameEvent Ev(int t, string k, int p, float? v = null, int? q = null) => new(t, k, p, v, q);

    private static Dictionary<int, PlayState> At(params (int Id, float X, float Z, int Place)[] karts) =>
        karts.ToDictionary(k => k.Id, k => new PlayState(k.X, k.Z, 0f, k.Place, 3));

    private static List<GoodPlay> Run(PlayJudge j, params (int Tick, FrameEvent[] Events, Dictionary<int, PlayState>? States)[] frames)
    {
        var all = new List<GoodPlay>();
        foreach (var (tick, evs, st) in frames) all.AddRange(j.Feed(evs, tick, st));
        return all;
    }

    // ---- judging ----

    [Fact]
    public void An_item_hit_from_range_is_a_good_play_and_names_the_item()
    {
        var j = new PlayJudge("pop");
        var states = At((1, 0, 0, 3), (2, 0, -34, 2), (3, 50, 50, 1));
        var plays = Run(j,
            (100, [Ev(100, "itemUse", 1, PopItems.Snowball)], states),
            (130, [Ev(130, "pop", 2, PopCause.Snowball, 1), Ev(130, "itemHit", 2, PopCause.Snowball, 1)], states));
        var p = Assert.Single(plays);
        Assert.Equal("far", p.Kind);
        Assert.Equal(1, p.PlayerId);
        Assert.Equal(2, p.OtherId);
        Assert.Equal(PopItems.Snowball, p.ItemId);
        Assert.False(p.IsTalent);
        Assert.InRange(p.Range!.Value, 33f, 35f);
        Assert.True(p.Score >= PlayJudge.MinScore);
        Assert.Equal("Snowball", PlayNames.Of("en", "pop", p.ItemId, false));
        Assert.Equal("雪球", PlayNames.Of("zh-TW", "pop", p.ItemId, false));
    }

    [Fact]
    public void A_close_ordinary_hit_is_not_a_play_but_a_hit_on_the_leader_is()
    {
        var j = new PlayJudge("pop");
        var near = At((1, 0, 0, 3), (2, 0, -5, 2));
        Assert.Empty(Run(j,
            (100, [Ev(100, "itemUse", 1, PopItems.Snowball)], near),
            (110, [Ev(110, "pop", 2, PopCause.Snowball, 1), Ev(110, "itemHit", 2, PopCause.Snowball, 1)], near)));

        var j2 = new PlayJudge("pop");
        var leader = At((1, 0, 0, 3), (2, 0, -5, 1));
        var plays = Run(j2,
            (100, [Ev(100, "itemUse", 1, PopItems.Snowball)], leader),
            (110, [Ev(110, "pop", 2, PopCause.Snowball, 1)], leader));
        Assert.Equal("leader", Assert.Single(plays).Kind);
    }

    [Fact]
    public void A_guard_put_up_just_in_time_that_blocks_a_hit_is_a_save_an_old_one_is_not()
    {
        var j = new PlayJudge("pop");
        var plays = Run(j,
            (100, [Ev(100, "itemUse", 2, PopItems.BaubleShield)], null),
            (100 + 2 * Hz, [Ev(100 + 2 * Hz, "shield", 2, PopCause.Snowball, 1)], null));
        var p = Assert.Single(plays);
        Assert.Equal("save", p.Kind);
        Assert.Equal(2, p.PlayerId);
        Assert.Equal(PopItems.BaubleShield, p.ItemId);

        var old = new PlayJudge("pop");
        Assert.Empty(Run(old,
            (100, [Ev(100, "itemUse", 2, PopItems.BaubleShield)], null),
            (100 + 7 * Hz, [Ev(100 + 7 * Hz, "shield", 2, PopCause.Snowball, 1)], null)));
    }

    [Fact]
    public void A_reflect_that_pops_the_thrower_is_the_defenders_play_not_a_throw()
    {
        var j = new PlayJudge("pop");
        var plays = Run(j,
            (100, [Ev(100, "itemUse", 2, PopItems.MirrorStar), Ev(100, "itemUse", 1, PopItems.Snowball)], null),
            (120, [Ev(120, "reflect", 2, PopCause.Snowball, 1), Ev(120, "pop", 1, PopCause.Snowball, 2)], null));
        var p = Assert.Single(plays);
        Assert.Equal("reflect", p.Kind);
        Assert.Equal(2, p.PlayerId);
        Assert.Equal(PopItems.MirrorStar, p.ItemId);
        Assert.True(p.Score > 0.6f);
    }

    [Fact]
    public void A_missed_throw_is_not_a_good_play_and_comes_back_once_as_a_waste()
    {
        var j = new PlayJudge("pop");
        var states = At((1, 0, 0, 2), (2, 0, -30, 1));
        var plays = Run(j,
            (100, [Ev(100, "itemUse", 1, PopItems.Snowball)], states),
            (100 + 3 * Hz, [], states),
            (100 + 6 * Hz, [], states),
            (100 + 7 * Hz, [], states));
        var p = Assert.Single(plays);
        Assert.True(p.Waste);
        Assert.Equal(1, p.PlayerId);
        Assert.True(p.Score < PlayJudge.MinScore);

        // a throw that found someone is never a waste
        var hit = new PlayJudge("pop");
        var hp = Run(hit,
            (100, [Ev(100, "itemUse", 1, PopItems.Snowball)], states),
            (130, [Ev(130, "pop", 2, PopCause.Snowball, 1)], states),
            (100 + 7 * Hz, [], states));
        Assert.DoesNotContain(hp, x => x.Waste);
        // and a defensive item is never a waste
        var shield = new PlayJudge("pop");
        Assert.Empty(Run(shield, (100, [Ev(100, "itemUse", 1, PopItems.BaubleShield)], states), (100 + 7 * Hz, [], states)));
    }

    [Fact]
    public void A_talent_that_leads_to_a_steal_or_a_pop_counts_and_names_the_talent()
    {
        int rush = Array.IndexOf(PopTalents.Ids, "sugarRush");
        var j = new PlayJudge("pop");
        var plays = Run(j,
            (100, [Ev(100, "talent", 1, rush)], null),
            (100 + 2 * Hz, [Ev(100 + 2 * Hz, "steal", 1, 1, 2), Ev(100 + 2 * Hz, "pop", 2, PopCause.Ram, 1)], null));
        var p = Assert.Single(plays);
        Assert.Equal("talent", p.Kind);
        Assert.True(p.IsTalent);
        Assert.Equal("Sugar Rush", PlayNames.Of("en", "pop", p.ItemId, true));

        // too late: nothing
        var late = new PlayJudge("pop");
        Assert.Empty(Run(late, (100, [Ev(100, "talent", 1, rush)], null), (100 + 6 * Hz, [Ev(100 + 6 * Hz, "steal", 1, 1, 2)], null)));
    }

    [Fact]
    public void An_item_that_takes_the_last_balloon_is_a_finish_and_one_that_pops_several_is_a_multi()
    {
        var j = new PlayJudge("pop");
        var plays = Run(j,
            (100, [Ev(100, "itemUse", 1, PopItems.PresentBomb)], null),
            (200, [Ev(200, "pop", 2, PopCause.Bomb, 1), Ev(200, "elim", 2, PopCause.Bomb, 1)], null));
        var f = Assert.Single(plays);
        Assert.Equal("finish", f.Kind);
        Assert.Equal(PopItems.PresentBomb, f.ItemId);

        var m = new PlayJudge("pop");
        var multi = Run(m,
            (100, [Ev(100, "itemUse", 1, PopItems.PresentBomb)], null),
            (200, [Ev(200, "pop", 2, PopCause.Bomb, 1), Ev(200, "pop", 3, PopCause.Bomb, 1), Ev(200, "pop", 4, PopCause.Bomb, 1)], null));
        var mp = Assert.Single(multi);
        Assert.Equal("multi", mp.Kind);
        Assert.Equal(3, mp.Victims);
    }

    [Fact]
    public void A_boost_that_leaves_a_close_chaser_behind_is_an_escape()
    {
        int rush = Array.IndexOf(PopTalents.Ids, "sugarRush");
        var j = new PlayJudge("pop");
        // heading 0 = facing -Z; the chaser sits 6 m behind (+Z)
        var before = At((1, 0, 0, 2), (2, 0, 6, 1));
        var after = At((1, 0, -60, 2), (2, 0, -20, 1));
        var plays = Run(j,
            (100, [Ev(100, "talent", 1, rush)], before),
            (100 + 3 * Hz, [], after));
        var p = Assert.Single(plays);
        Assert.Equal("escape", p.Kind);
        Assert.Equal(2, p.OtherId);

        // the chaser keeps up: no escape
        var k = new PlayJudge("pop");
        Assert.Empty(Run(k, (100, [Ev(100, "talent", 1, rush)], before), (100 + 3 * Hz, [], At((1, 0, -60, 2), (2, 0, -50, 1)))));
    }

    // ---- the hosts ----

    private static Director NewDirector(string lang, int seed = 1)
    {
        var v = new LineValidator(lang);
        v.SetRoster(["小明", "Ada", "Tom"]);
        var d = new Director(lang, new Random(seed), v) { GameId = "pop" };
        d.ResetGame("pop", 0);
        d.Poll(0, false, false);
        return d;
    }

    private static BroadcastEvent Play(string kind, double at, string name = "Ada", string? item = "Snowball", float score = 0.65f, int player = 1) =>
        new("pop", "play." + kind, (int)(at * Hz), player, name, "Tom", score)
        { Item = item, Play = new GoodPlay(kind, player, 2, (int)(at * Hz), score, PopItems.Snowball, false, 34f) };

    private static BroadcastEvent Raw(string kind, double at, int player, string name, float sig = 0.3f) => new("pop", kind, (int)(at * Hz), player, name, null, sig);

    [Fact]
    public void A_good_play_is_called_at_once_naming_the_player_and_the_item_and_replaces_the_plain_pop_call()
    {
        foreach (var lang in new[] { "en", "zh-TW" })
        {
            string item = lang == "en" ? "Snowball" : "雪球";
            for (int seed = 1; seed <= 6; seed++)
            {
                var d = NewDirector(lang, seed);
                d.Push(Raw("pop", 10, 2, "Tom"), 10);
                d.Push(Play("far", 10, item: item), 10);
                var call = d.Poll(10.05, false, false);
                Assert.NotNull(call);
                Assert.Equal(HostSeat.PlayByPlay, call!.Seat);
                Assert.True(call.IsPlayByPlay);
                Assert.Contains("Ada", call.Text);
                Assert.Contains(item, call.Text);
                Assert.Contains(TemplateLines.Candidates(lang, "pop", "play.far"), t => t.Replace("{name}", "Ada").Replace("{item}", item) == call.Text);
                d.Spoken(10.05, 1.2);
                // the plain "Tom loses a balloon" call of the same moment is gone
                for (double t = 11.3; t < 12; t += 0.1)
                {
                    var next = d.Poll(t, false, false);
                    Assert.True(next is null || !next.IsPlayByPlay, next?.Text);
                }
            }
        }
    }

    [Fact]
    public void Without_an_item_name_the_call_uses_a_line_that_does_not_name_one()
    {
        var d = NewDirector("en");
        d.Push(Play("far", 10, item: null), 10);
        var call = d.Poll(10.05, false, false);
        Assert.NotNull(call);
        Assert.DoesNotContain("{item}", call!.Text);
        Assert.Contains("Ada", call.Text);
    }

    [Fact]
    public void Play_calls_are_rate_limited_and_the_plain_call_stays_when_one_is_skipped()
    {
        var d = NewDirector("en");
        d.Push(Play("far", 10), 10);
        Assert.NotNull(d.Poll(10.05, false, false));
        d.Spoken(10.05, 1.5);
        // three seconds later: too soon for another play, the plain pop is called instead
        d.Push(Raw("pop", 13, 3, "Tom", 0.4f), 13);
        d.Push(Play("leader", 13, name: "Tom", player: 3), 13);
        var second = d.Poll(13.05, false, false);
        Assert.NotNull(second);
        Assert.Contains(TemplateLines.Candidates("en", "pop", "pop"), t => t.Replace("{name}", "Tom") == second!.Text);
        d.Spoken(13.05, 1.2);
        // past the gap a play is called again
        double t2 = 10.05 + Director.PlayGapSeconds + 0.5;
        d.Push(Play("leader", t2, name: "Tom", player: 3), t2);
        var third = d.Poll(t2 + 0.05, false, false);
        Assert.NotNull(third);
        Assert.Contains("Tom", third!.Text);
        Assert.Contains(TemplateLines.Candidates("en", "pop", "play.leader"), t => t.Replace("{name}", "Tom").Replace("{item}", "Snowball") == third.Text);
    }

    [Fact]
    public void The_same_play_line_is_not_repeated_back_to_back()
    {
        var d = NewDirector("en", 3);
        var said = new List<string>();
        double t = 10;
        for (int i = 0; i < 6; i++)
        {
            d.Push(Play("far", t), t);
            var call = d.Poll(t + 0.05, false, false);
            if (call is { IsPlayByPlay: true }) said.Add(call.Text);
            d.Spoken(t + 0.05, 1.5);
            for (double u = t + 1.6; u < t + 4; u += 0.5) d.Poll(u, false, false);      // let any colour review pass
            t += Director.PlayGapSeconds + 1;
        }
        Assert.True(said.Count >= 4);
        for (int i = 1; i < said.Count; i++) Assert.NotEqual(said[i - 1], said[i]);
    }

    [Fact]
    public void The_colour_host_sometimes_reviews_a_play_but_never_during_a_replay()
    {
        int reviewed = 0;
        for (int seed = 1; seed <= 12; seed++)
        {
            var d = NewDirector("en", seed);
            d.Push(Play("save", 10), 10);
            Assert.NotNull(d.Poll(10.05, false, false));
            d.Spoken(10.05, 1.2);
            for (double t = 11.3; t < 14; t += 0.1)
                if (d.Poll(t, false, false) is { } r)
                {
                    Assert.Equal(HostSeat.Colour, r.Seat);
                    Assert.Contains(r.Text, TemplateLines.Candidates("en", "pop", "review.play.save").Select(x => x.Replace("{name}", "Ada").Replace("{item}", "Snowball")));
                    reviewed++;
                    break;
                }
        }
        Assert.InRange(reviewed, 2, 11);

        for (int seed = 1; seed <= 12; seed++)
        {
            var d = NewDirector("en", seed);
            d.Push(Play("save", 10), 10);
            d.Poll(10.05, false, false);
            d.Spoken(10.05, 1.2);
            d.ReplayStarted("item", 1, "Ada", 10.8);
            d.Poll(10.9, false, false);                     // the replay call
            for (double t = 11.3; t < 14; t += 0.1)
                Assert.True(d.Poll(t, false, false) is null);
        }
    }

    [Fact]
    public void A_wasted_item_is_teased_lightly_by_the_colour_host_now_and_then_never_called()
    {
        int teased = 0;
        var teases = TemplateLines.Candidates("en", "pop", "play.waste").Select(x => x.Replace("{name}", "Ada").Replace("{item}", "Snowball")).ToHashSet();
        for (int seed = 1; seed <= 20; seed++)
        {
            var d = NewDirector("en", seed);
            var waste = new BroadcastEvent("pop", "play.waste", 600, 1, "Ada", null, 0.4f) { Item = "Snowball", Play = new GoodPlay("waste", 1, -1, 600, 0.4f, PopItems.Snowball, false) };
            d.Push(waste, 10);
            var r = d.Poll(10.1, false, false);
            if (r is null || !teases.Contains(r.Text)) continue;     // not teased this time (an idle tip may come instead)
            Assert.Equal(HostSeat.Colour, r.Seat);
            Assert.False(r.IsPlayByPlay);
            Assert.Contains("Ada", r.Text);
            teased++;
            // another waste soon after is left alone
            d.Spoken(10.1, 2);
            d.Push(waste with { Tick = 1500 }, 25);
            for (double t = 25.1; t < 29; t += 0.3)
                if (d.Poll(t, false, false) is { } again) { Assert.DoesNotContain(again.Text, teases); d.Spoken(t, 2); }
        }
        Assert.InRange(teased, 2, 16);
    }

    [Fact]
    public void Play_templates_exist_in_both_languages_with_and_without_the_item_and_pass_the_validator()
    {
        foreach (var lang in new[] { "zh-TW", "en" })
        {
            var v = new LineValidator(lang);
            v.SetRoster(["小明", "Tom"]);
            string longest = lang == "en" ? "Mistletoe Magnet" : "裝飾球護盾";
            foreach (var k in GoodPlay.Kinds)
            {
                var pool = TemplateLines.Candidates(lang, "pop", "play." + k);
                Assert.True(pool.Length >= 3, $"{lang} play.{k}");
                Assert.Contains(pool, t => !t.Contains("{item}"));
                Assert.Contains(pool, t => t.Contains("{item}"));
                bool pbp = k != "waste";
                foreach (var t in pool) Assert.True(v.Check(t.Replace("{name}", "小明").Replace("{name}", "Tom").Replace("{item}", longest), pbp).Ok, t);
                if (k == "waste") continue;
                var reviews = TemplateLines.Candidates(lang, "pop", "review.play." + k);
                Assert.True(reviews.Length >= 2, $"{lang} review.play.{k}");
                foreach (var t in reviews) Assert.True(v.Check(t, playByPlay: false).Ok, t);
            }
        }
    }

    [Fact]
    public void The_story_tracker_gives_the_writer_the_clever_plays_of_the_round()
    {
        var story = new StoryTracker();
        story.StartRound(1, "pop");
        story.Push(Play("far", 10));
        var lines = story.RecentPlays("en");
        var line = Assert.Single(lines);
        Assert.Contains("Ada", line);
        Assert.Contains("Snowball", line);
        Assert.Contains("34 m", line);
        Assert.Contains("hit", story.Evidence);
        Assert.Contains(story.Lines(1, "en", g => g), l => l.Contains("Snowball"));
        var zh = story.RecentPlays("zh-TW");
        Assert.Contains("三十四公尺", Assert.Single(zh));
    }
}
