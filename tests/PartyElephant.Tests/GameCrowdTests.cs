using PartyElephant.Core;
using PartyElephant.Core.Broadcast;
using PartyElephant.Game.Commentary;

namespace PartyElephant.Tests;

/// <summary>The crowd (plan 4.10): mapping table, take picker, rules, bed blend, ducking, gate and the shipped sample list.</summary>
public class GameCrowdTests
{
    private static string AudioDir()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            string p = Path.Combine(d.FullName, "game", "assets", "audio");
            if (Directory.Exists(p)) return p;
        }
        throw new DirectoryNotFoundException("game/assets/audio");
    }

    private static CrowdBank Shipped() => CrowdBank.Parse(File.ReadAllText(Path.Combine(AudioDir(), "crowd", "crowd.json")));

    // ---- the shipped sample list ----

    [Fact]
    public void Every_referenced_sample_file_exists()
    {
        var bank = Shipped();
        var files = bank.AllFiles().ToList();
        Assert.NotEmpty(files);
        foreach (var f in files) Assert.True(File.Exists(Path.Combine(AudioDir(), f.Replace('/', Path.DirectorySeparatorChar))), "missing " + f);
        Assert.Equal(files.Count, files.Distinct().Count());
    }

    [Fact]
    public void Every_bed_and_every_oneshot_kind_has_what_the_plan_needs()
    {
        var bank = Shipped();
        foreach (var b in Enum.GetValues<CrowdBed>()) Assert.True(bank.Beds.ContainsKey(b), "bed " + b);
        foreach (var k in Enum.GetValues<CrowdKind>()) Assert.True(bank.Takes(k) >= 3, $"{k} has {bank.Takes(k)} takes");
    }

    [Fact]
    public void Every_crowd_file_is_listed_in_the_sources_table_of_AUDIO_md()
    {
        string doc = File.ReadAllText(Path.Combine(AudioDir(), "..", "..", "..", "docs", "AUDIO.md"));
        foreach (var f in Shipped().AllFiles()) Assert.Contains(Path.GetFileName(f), doc);
    }

    [Fact]
    public void Bank_parses_unknown_ids_away_and_keeps_gain()
    {
        var bank = CrowdBank.Parse("""{"beds":{"murmur":{"file":"a.wav","gain_db":-2},"nope":{"file":"x.wav"}},"oneshots":{"cheer":[{"file":"c1.wav"},{"file":"c2.wav","gain_db":1.5}],"zzz":[{"file":"q.wav"}]}}""");
        Assert.Equal(-2f, bank.Beds[CrowdBed.Murmur].GainDb);
        Assert.Single(bank.Beds);
        Assert.Equal(2, bank.Takes(CrowdKind.Cheer));
        Assert.Equal(1.5f, bank.OneShots[CrowdKind.Cheer][1].GainDb);
        Assert.Equal(0, bank.Takes(CrowdKind.Boo));
    }

    // ---- take picker ----

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    public void Never_the_same_take_twice_in_a_row(int takes)
    {
        var p = new TakePicker(new Random(7));
        int prev = -1;
        var seen = new HashSet<int>();
        for (int i = 0; i < 2000; i++)
        {
            int t = p.Next(CrowdKind.Cheer, takes);
            Assert.InRange(t, 0, takes - 1);
            Assert.NotEqual(prev, t);
            seen.Add(t);
            prev = t;
        }
        Assert.Equal(takes, seen.Count);      // all takes get used
    }

    [Fact]
    public void Picker_remembers_per_kind_and_handles_one_or_no_take()
    {
        var p = new TakePicker(new Random(1));
        Assert.Equal(-1, p.Next(CrowdKind.Gasp, 0));
        Assert.Equal(0, p.Next(CrowdKind.Gasp, 1));
        Assert.Equal(0, p.Next(CrowdKind.Gasp, 1));
    }

    // ---- mapping ----

    [Theory]
    [InlineData("fell", 0.85f)]
    [InlineData("out", 0.9f)]
    [InlineData("lost", 0.7f)]
    [InlineData("hit", 0.9f)]
    [InlineData("crash", 1f)]
    [InlineData("pop", 0.9f)]
    [InlineData("done", 0.9f)]
    [InlineData("finish", 1f)]
    [InlineData("winner", 1f)]
    public void A_player_who_loses_or_falls_is_never_booed(string kind, float sig)
    {
        Assert.DoesNotContain(CrowdMap.ForEvent(kind, sig), c => c.Kind == CrowdKind.Boo);
    }

    [Fact]
    public void Boos_come_only_from_villain_kinds()
    {
        foreach (var kind in CrowdMap.EventKinds)
            foreach (float sig in new[] { 0f, 0.3f, 0.6f, 1f })
                if (CrowdMap.ForEvent(kind, sig).Any(c => c.Kind == CrowdKind.Boo))
                    Assert.Contains(kind, CrowdMap.VillainEvents);
        foreach (MomentKind m in Enum.GetValues<MomentKind>())
            if (CrowdMap.ForMoment(m).Any(c => c.Kind == CrowdKind.Boo)) Assert.Equal(MomentKind.GiftSteal, m);
        Assert.Contains(CrowdMap.ForEvent("steal", 0.6f), c => c.Kind == CrowdKind.Boo);
        Assert.Contains(CrowdMap.ForMoment(MomentKind.GiftSteal), c => c.Kind == CrowdKind.Boo);
    }

    [Fact]
    public void Mapping_covers_the_triggers_of_the_plan()
    {
        Assert.Contains(CrowdMap.ForEvent("overtake", 0.7f), c => c.Kind == CrowdKind.Cheer);
        Assert.Contains(CrowdMap.ForEvent("crash", 0.8f), c => c.Kind == CrowdKind.Gasp);
        Assert.Contains(CrowdMap.ForEvent("pop", 0.6f), c => c.Kind == CrowdKind.Ooh);
        Assert.Contains(CrowdMap.ForEvent("fell", 0.85f), c => c.Kind == CrowdKind.Gasp);
        Assert.Contains(CrowdMap.ForEvent("out", 0.85f), c => c.Kind == CrowdKind.Groan);
        Assert.Contains(CrowdMap.ForEvent("finish", 0.9f), c => c.Kind == CrowdKind.Cheer);
        Assert.Contains(CrowdMap.ForEvent("photofinish", 1f), c => c.Kind == CrowdKind.Roar);
        Assert.Contains(CrowdMap.ForEvent("winner", 1f), c => c.Kind == CrowdKind.Roar);
        Assert.Contains(CrowdMap.ForMoment(MomentKind.PodiumFirst), c => c.Kind == CrowdKind.Roar);
        Assert.Contains(CrowdMap.ForMoment(MomentKind.PodiumThird), c => c.Kind == CrowdKind.Applause);
        Assert.Contains(CrowdMap.ForMoment(MomentKind.PodiumSecond), c => c.Kind == CrowdKind.Cheer);
        Assert.Equal(CrowdKind.Chant, CrowdMap.Countdown().Single().Kind);
        Assert.Equal(CrowdKind.Laugh, CrowdMap.AfterJoke().Single().Kind);
    }

    [Fact]
    public void Quiet_events_and_unknown_kinds_give_nothing()
    {
        Assert.Empty(CrowdMap.ForEvent("land", 0.1f));
        Assert.Empty(CrowdMap.ForEvent("spawn", 1f));
        Assert.Empty(CrowdMap.ForEvent("crash", 0.1f));
        Assert.Empty(CrowdMap.ForMoment(MomentKind.LobbyGreeting));
    }

    [Fact]
    public void Every_event_kind_of_the_feed_that_matters_has_a_row()
    {
        // the kinds EventFeed turns into broadcast events with a call-worthy score
        foreach (var kind in new[] { "done", "lost", "out", "hit", "fell", "flung", "shoved", "pop" })
            Assert.NotEmpty(CrowdMap.ForEvent(kind, 0.9f));
    }

    [Fact]
    public void Mapping_gains_a_group_per_row_with_sane_values()
    {
        foreach (var kind in CrowdMap.EventKinds)
            foreach (var c in CrowdMap.ForEvent(kind, 1f))
            {
                Assert.InRange(c.Delay, 0, 2);
                Assert.InRange(c.Level, 0.1f, 1.2f);
                Assert.InRange(c.Probability, 0.05, 1);
            }
    }

    // ---- brain: queue, rules, takes ----

    private static CrowdBrain Brain(int seed = 3, int takes = 3) => new(new Random(seed), _ => takes, (_, _) => 1.0);

    [Fact]
    public void An_event_gives_its_plays_in_order_after_the_delays()
    {
        var b = Brain();
        b.Event("winner", 1f, 0);
        var first = b.Tick(0);
        Assert.Equal(CrowdKind.Roar, Assert.Single(first).Kind);
        Assert.Empty(b.Tick(0.5));
        var later = b.Tick(1.25);
        Assert.Equal(CrowdKind.Applause, Assert.Single(later).Kind);
    }

    [Fact]
    public void A_cue_that_is_too_late_is_dropped()
    {
        var b = Brain();
        b.Event("winner", 1f, 0);
        Assert.Single(b.Tick(0));
        Assert.Empty(b.Tick(5));        // the applause was due at 1.2 s; at 5 s the moment has passed
        Assert.Equal(0, b.Waiting);
    }

    [Fact]
    public void Same_kind_respects_its_cooldown_and_the_global_gap()
    {
        var b = Brain();
        b.Event("overtake", 0.7f, 0);
        var p = b.Tick(0);
        Assert.Contains(p, x => x.Kind == CrowdKind.Cheer);
        b.Event("overtake", 0.7f, 0.2);
        Assert.DoesNotContain(b.Tick(0.2), x => x.Kind == CrowdKind.Cheer);
        b.Clear();
        var rules = new CrowdRules();
        rules.Started(CrowdKind.Cheer, 10, 1);
        Assert.False(rules.Allow(CrowdKind.Gasp, 10.1));                 // global gap
        Assert.True(rules.Allow(CrowdKind.Gasp, 10.5));
        Assert.False(rules.Allow(CrowdKind.Cheer, 10.5 + 0.3));          // per-kind cooldown
        Assert.True(rules.Allow(CrowdKind.Cheer, 10 + CrowdRules.Cooldown(CrowdKind.Cheer) + 0.1));
    }

    [Fact]
    public void Overlap_is_capped()
    {
        var rules = new CrowdRules();
        double t = 0;
        foreach (var k in new[] { CrowdKind.Cheer, CrowdKind.Gasp, CrowdKind.Ooh, CrowdKind.Laugh })
        {
            Assert.True(rules.Allow(k, t));
            rules.Started(k, t, 5);
            t += 0.5;
        }
        Assert.False(rules.Allow(CrowdKind.Boo, t));
        Assert.True(rules.Allow(CrowdKind.Boo, 6));
    }

    [Fact]
    public void Small_reactions_have_a_budget_but_big_ones_do_not()
    {
        var rules = new CrowdRules();
        var kinds = new[] { CrowdKind.Cheer, CrowdKind.Gasp, CrowdKind.Ooh, CrowdKind.Laugh, CrowdKind.Groan, CrowdKind.Boo };
        double t = 0;
        int started = 0;
        foreach (var k in kinds)
        {
            if (rules.Allow(k, t)) { rules.Started(k, t, 0.5); started++; }
            t += 1.0;
        }
        Assert.Equal(CrowdRules.BudgetCount, started);               // the sixth small one in 10 s is held back
        Assert.True(rules.Allow(CrowdKind.Roar, t));                 // a roar always may
        rules.Started(CrowdKind.Roar, t, 1);
        Assert.True(rules.Allow(CrowdKind.Cheer, t + 6));            // the old starts have left the 10 s window
    }

    [Fact]
    public void A_big_event_goes_past_the_budget_of_small_reactions()
    {
        var b = new CrowdBrain(new Random(5), _ => 3, (_, _) => 0.5);
        double t = 0;
        // five small ooh/cheer/gasp... fill the budget
        foreach (var k in new[] { "bump", "hit", "pop", "overtake", "freeze", "hit" }) { b.Event(k, 0.5f, t); b.Tick(t); t += 1.1; }
        b.Event("fell", 0.85f, t);       // a big moment: gasp
        var plays = b.Tick(t);
        plays.AddRange(b.Tick(t + 0.5));
        Assert.Contains(plays, p => p.Kind == CrowdKind.Gasp);
    }

    [Fact]
    public void Playing_the_same_kind_again_never_repeats_the_take()
    {
        var b = Brain(seed: 11);
        int prev = -1;
        double now = 0;
        for (int i = 0; i < 300; i++)
        {
            b.Event("done", 0.9f, now);
            foreach (var p in b.Tick(now).Where(p => p.Kind == CrowdKind.Cheer))
            {
                Assert.NotEqual(prev, p.Take);
                prev = p.Take;
            }
            now += 2;
        }
        Assert.NotEqual(-1, prev);
    }

    [Fact]
    public void A_kind_without_files_plays_nothing()
    {
        var b = new CrowdBrain(new Random(1), k => k == CrowdKind.Gasp ? 0 : 3);
        b.Event("fell", 0.85f, 0);
        Assert.DoesNotContain(b.Tick(0), p => p.Kind == CrowdKind.Gasp);
    }

    [Fact]
    public void Joke_tag_and_countdown_and_moments_queue_their_kinds()
    {
        var b = Brain();
        b.JokeTag(0);
        Assert.Empty(b.Tick(0.1));
        Assert.Equal(CrowdKind.Laugh, Assert.Single(b.Tick(0.3)).Kind);
        b.Countdown(10);
        Assert.Equal(CrowdKind.Chant, Assert.Single(b.Tick(10)).Kind);
        b.Moment(MomentKind.PodiumThird, 20);
        Assert.Equal(CrowdKind.Applause, Assert.Single(b.Tick(20)).Kind);
    }

    [Fact]
    public void Queue_is_bounded()
    {
        var b = Brain();
        for (int i = 0; i < 100; i++) b.Event("winner", 1f, 0);
        Assert.True(b.Waiting <= 8);
    }

    // ---- tag ----

    [Theory]
    [InlineData("That was a good one [laugh]", "That was a good one", true)]
    [InlineData("好笑吧（笑）", "好笑吧", true)]
    [InlineData("nothing here", "nothing here", false)]
    public void Laugh_tag_is_stripped(string input, string expected, bool laugh)
    {
        Assert.Equal(expected, CrowdTag.Strip(input, out bool l));
        Assert.Equal(laugh, l);
    }

    [Fact]
    public void Writer_json_laugh_flag_is_read()
    {
        var lines = BanterWriter.Parse("""{"lines":[{"who":"pbp","text":"a","laugh":true},{"who":"colour","text":"b"}]}""", "en");
        Assert.True(lines[0].Laugh);
        Assert.False(lines[1].Laugh);
    }

    // ---- bed blend ----

    [Fact]
    public void Bed_follows_excitement_calm_to_roaring()
    {
        var (m0, l0, r0) = BedBlender.Target(0);
        Assert.True(m0 > 0.9 && l0 < 0.05 && r0 < 0.01);
        var (m5, l5, r5) = BedBlender.Target(0.5);
        Assert.True(l5 > m5 * 0.5 && r5 < 0.2);
        var (m1, l1, r1) = BedBlender.Target(1);
        Assert.True(r1 > 0.95 && l1 < 0.05 && m1 >= 0.35);      // the murmur never falls silent
    }

    [Fact]
    public void Bed_smoothing_rises_faster_than_it_falls_and_converges()
    {
        var b = new BedBlender();
        for (int i = 0; i < 600; i++) b.Update(1 / 60.0, 1);
        Assert.True(b.Level(CrowdBed.Roaring) > 0.95);
        double hi = b.Level(CrowdBed.Roaring);
        for (int i = 0; i < 60; i++) b.Update(1 / 60.0, 0);
        double after = b.Level(CrowdBed.Roaring);
        Assert.True(after < hi && after > 0.3, "falls slowly: " + after);
        for (int i = 0; i < 1200; i++) b.Update(1 / 60.0, 0);
        Assert.True(b.Level(CrowdBed.Roaring) < 0.01);
        Assert.True(b.Level(CrowdBed.Murmur) > 0.95);
    }

    [Fact]
    public void Bed_levels_stay_in_range_for_any_excitement()
    {
        for (double x = -0.5; x <= 1.5; x += 0.05)
        {
            var (m, l, r) = BedBlender.Target(x);
            foreach (var v in new[] { m, l, r }) Assert.InRange(v, 0, 1);
        }
        Assert.Equal(-80f, BedBlender.Db(0));
    }

    // ---- ducking ----

    private static void Run(CrowdDucker d, double seconds, float speechDb)
    {
        for (double t = 0; t < seconds; t += 1 / 60.0) d.Update(1 / 60.0, speechDb);
    }

    [Fact]
    public void Crowd_ducks_under_speech_and_returns_afterwards()
    {
        var d = new CrowdDucker();
        Run(d, 2, -80);
        Assert.Equal(0f, d.GainDb, 1);
        Run(d, 1, -20);
        Assert.True(d.Speaking);
        Assert.True(d.GainDb < CrowdDucker.DuckDb * 0.95f);
        Assert.True(d.OneShotGainDb > d.GainDb && d.OneShotGainDb < 0);    // reactions are ducked less
        Run(d, 0.2, -80);                                                  // a pause between two words does not release it
        Assert.True(d.Speaking);
        Run(d, 3, -80);
        Assert.False(d.Speaking);
        Assert.True(d.Duck < 0.02);
    }

    [Fact]
    public void Crowd_swells_in_the_gap_then_settles()
    {
        var d = new CrowdDucker();
        Run(d, 1, -20);
        Run(d, 0.5 + CrowdDucker.SwellAfter, -80);        // hold time, then the wait
        Run(d, CrowdDucker.SwellRise, -80);
        Assert.True(d.GainDb > 1f, "swell " + d.GainDb);
        Run(d, 12, -80);
        Assert.Equal(0f, d.GainDb, 1);
    }

    [Fact]
    public void No_swell_before_anything_was_said_and_speech_cancels_it()
    {
        var d = new CrowdDucker();
        Run(d, 10, -80);
        Assert.Equal(0f, d.GainDb, 2);
        Run(d, 0.1, -20);
        Run(d, 3, -80);
        double swell = d.Swell;
        Assert.True(swell > 0);
        Run(d, 1, -20);
        Assert.True(d.Swell < swell);
        Assert.True(d.GainDb < 0);
    }

    [Fact]
    public void Ducking_threshold_ignores_a_silent_bus()
    {
        var d = new CrowdDucker();
        Run(d, 3, CrowdDucker.SpeechThresholdDb - 5);
        Assert.False(d.Speaking);
    }

    // ---- gate ----

    [Theory]
    [InlineData(true, 0.8, true)]
    [InlineData(true, 1.0, true)]
    [InlineData(true, 0.0, false)]
    [InlineData(false, 0.8, false)]
    [InlineData(false, 0.0, false)]
    public void Crowd_exists_only_with_commentary_on_and_volume_above_zero(bool on, double vol, bool expected) =>
        Assert.Equal(expected, CrowdGate.Enabled(on, vol));

    [Fact]
    public void Bed_phases()
    {
        Assert.True(CrowdGate.BedPhase(Phase.Playing));
        Assert.True(CrowdGate.BedPhase(Phase.Countdown));
        Assert.True(CrowdGate.BedPhase(Phase.Podium));
        Assert.False(CrowdGate.BedPhase(Phase.Lobby));
        Assert.False(CrowdGate.BedPhase(Phase.RoundResults));       // the ranking between minigames has no crowd noise
        Assert.False(CrowdGate.BedPhase(Phase.Practice));
    }

    // ---- director feed for the crowd ----

    [Fact]
    public void Director_observe_raises_excitement_without_asking_for_speech()
    {
        var d = new Director("en", new Random(1), new LineValidator("en"));
        d.ResetGame("trapdoor", 0);
        Assert.Equal(0, d.Excitement(0), 3);
        d.Observe(new BroadcastEvent("trapdoor", "fell", 1, 0, "Ann", null, 0.85f), 0);
        Assert.True(d.Excitement(0) > 0.5);
        Assert.Null(d.Poll(0.1, false, false));      // nothing was queued for a call
    }
}
