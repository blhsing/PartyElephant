using PartyElephant.Core.Broadcast;

namespace PartyElephant.Tests;

/// <summary>The hosts and the instant replay (highlight layer): the replay call, the review after it, nothing talked over, templates.</summary>
public class CoreReplayCommentaryTests
{
    private static Director NewDirector(string lang = "zh-TW", int seed = 1)
    {
        var v = new LineValidator(lang);
        v.SetRoster(["小明", "Ada"]);
        var d = new Director(lang, new Random(seed), v) { GameId = "rally", BanterOn = false };      // the replay calls alone (banter is in CoreCommentaryPacingTests)
        d.ResetGame("rally", 0);
        return d;
    }

    private static BroadcastEvent Ev(string kind, double at, int player = 1, string name = "小明", float sig = 0.45f) => new("rally", kind, (int)(at * 60), player, name, null, sig);

    [Fact]
    public void A_replay_is_called_by_one_host_and_reviewed_by_the_other_after_it()
    {
        foreach (var lang in new[] { "zh-TW", "en" })
        {
            var d = NewDirector(lang);
            d.Poll(10, false, false);
            d.ReplayStarted("crash", 1, "Ada", 10.2);
            var call = d.Poll(10.3, false, false);
            Assert.NotNull(call);
            Assert.Equal(HostSeat.PlayByPlay, call!.Seat);
            Assert.Contains(call.Text, TemplateLines.Candidates(lang, "rally", "replay"));
            // the replay runs: no review yet
            Assert.Null(d.Poll(12, false, false));
            d.Spoken(10.3, 1.5);
            d.ReplayEnded(16);
            Assert.Null(d.Poll(16.1, false, false));            // a short breath first
            var review = d.Poll(16.6, false, false);
            Assert.NotNull(review);
            Assert.Equal(HostSeat.Colour, review!.Seat);
            Assert.False(review.IsPlayByPlay);
            Assert.Contains(review.Text, TemplateLines.Candidates(lang, "rally", "review.crash"));
            Assert.Null(d.Poll(17.5, false, false));            // said once
        }
    }

    [Fact]
    public void Live_calls_that_are_not_big_are_dropped_while_a_replay_plays_but_a_big_one_goes_through()
    {
        var d = NewDirector();
        d.Poll(10, false, false);
        d.ReplayStarted("overtake", 1, "小明", 10);
        d.Poll(10.1, false, false);                             // the replay call
        d.Spoken(10.1, 1.2);
        d.Push(Ev("overtake", 11), 11);
        Assert.Null(d.Poll(11.3, false, false));                // dropped: the inset shows it
        Assert.True(d.ReplayActive);
        d.Push(Ev("finish", 12, 2, "Ada", 0.95f), 12);
        var big = d.Poll(12.1, false, false);
        Assert.NotNull(big);
        Assert.Equal("finish", Kinds(big!, "rally"));
    }

    private static string Kinds(SpeechRequest r, string game)
    {
        foreach (var k in new[] { "finish", "overtake", "crash", "replay" })
            if (TemplateLines.Candidates("zh-TW", game, k).Select(t => t.Replace("{name}", "Ada")).Contains(r.Text)) return k;
        return "?";
    }

    [Fact]
    public void The_review_waits_for_a_live_call_and_is_dropped_when_it_gets_stale_or_the_talk_budget_is_used_up()
    {
        var d = NewDirector();
        d.Poll(10, false, false);
        d.ReplayStarted("jump", 1, "小明", 10);
        d.Poll(10.1, false, false);
        d.ReplayEnded(14);
        d.Push(Ev("finish", 14.1, 2, "Ada", 0.95f), 14.1);       // a live call arrives first
        var first = d.Poll(14.2, false, false);
        Assert.NotNull(first);
        Assert.True(first!.IsPlayByPlay);
        Assert.Null(d.Poll(14.5, true, false));                  // while it is spoken the review stays quiet
        d.Spoken(14.2, 2);
        Assert.NotEqual(first.Seat, d.Poll(17, false, false)!.Seat);      // the other host reviews

        // a late review: past its patience nothing is said
        var d2 = NewDirector();
        d2.Poll(10, false, false);
        d2.ReplayStarted("crash", 1, "小明", 10);
        d2.ReplayEnded(12);
        var late = d2.Poll(12 + Director.ReviewPatience + 1, false, false);
        Assert.True(late is null || !TemplateLines.Candidates("zh-TW", "rally", "review.crash").Contains(late.Text));

        // a talk budget that is used up: no review
        var d3 = NewDirector();
        d3.Poll(10, false, false);
        for (int i = 0; i < 6; i++) d3.Spoken(10 + i * 10, 9.5);
        d3.ReplayStarted("crash", 1, "小明", 70);
        d3.ReplayEnded(72);
        var none = d3.Poll(73, false, false);
        Assert.True(none is null || !TemplateLines.Candidates("zh-TW", "rally", "review.crash").Contains(none.Text));
    }

    [Fact]
    public void No_dead_air_tip_or_banter_request_while_a_replay_or_its_review_is_pending()
    {
        var d = NewDirector();
        d.UseWriter = true;
        d.BanterOn = true;
        d.Poll(10, false, false);
        Assert.True(d.WantsBanter(20, false));
        d.ReplayStarted("crash", 1, "小明", 20);
        Assert.False(d.WantsBanter(30, false));
        d.ReplayEnded(31);
        Assert.False(d.WantsBanter(32, false));                  // the review is still due
    }

    [Fact]
    public void Replay_and_review_templates_exist_in_both_languages_and_pass_the_validator()
    {
        foreach (var lang in new[] { "zh-TW", "en" })
        {
            var v = new LineValidator(lang);
            Assert.NotEmpty(TemplateLines.Candidates(lang, "rally", "replay"));
            foreach (var t in TemplateLines.Candidates(lang, "rally", "replay")) Assert.True(v.Check(t, playByPlay: true).Ok, t);
            foreach (var k in Director.ReviewKinds)
            {
                var pool = TemplateLines.Candidates(lang, "rally", "review." + k);
                Assert.NotEmpty(pool);
                Assert.All(pool, t => Assert.True(v.Check(t, playByPlay: false).Ok, t));
            }
        }
    }

    [Fact]
    public void The_same_review_is_not_repeated_back_to_back()
    {
        var d = NewDirector("en", 7);
        d.Poll(10, false, false);
        var said = new List<string>();
        double t = 10;
        for (int i = 0; i < 2; i++)
        {
            d.ReplayStarted("crash", 1, "Ada", t);
            d.Poll(t + 0.1, false, false);
            d.ReplayEnded(t + 5);
            var r = d.Poll(t + 5.6, false, false);
            Assert.NotNull(r);
            said.Add(r!.Text);
            t += 30;
        }
        Assert.NotEqual(said[0], said[1]);
    }
}
