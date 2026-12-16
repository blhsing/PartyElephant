using System.Text.Json;
using PartyElephant.Core;
using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Tests;

/// <summary>Time of day (setting rallyTimeOfDay) and the sunset run's light (docs/RALLY.md "Time of day").</summary>
public class RallyTimeOfDayTests
{
    private static readonly JsonSerializerOptions Json = CoreJson.Options;

    private static JingleRally Start(int n, int seed, RallyOptions o, bool practice = false)
    {
        var g = new JingleRally { Options = o };
        g.Start(MinigameSimTests.MakePlayers(n), seed, practice);
        return g;
    }

    private static void Step(JingleRally g, int seed)
    {
        var inputs = new Dictionary<int, PlayerInput>();
        foreach (var id in ((RallyFrame)g.Snapshot()).K.Select(k => k.Id)) inputs[id] = g.BotInput(id, new Random(seed * 31 + id + g.TickNo), BotSkill.Expert);
        g.Tick(inputs);
    }

    [Fact]
    public void Random_picks_day_sunset_and_night_from_the_seed_with_equal_odds_and_the_mirror_stays_its_own_coin()
    {
        var counts = new Dictionary<RallyTimeOfDay, int>();
        int mirrored = 0;
        const int seeds = 600;
        for (int seed = 1; seed <= seeds; seed++)
        {
            var o = new RallyOptions { RandomVariant = true };
            var a = JingleRally.PickVariant(o, seed);
            Assert.Equal(a, JingleRally.PickVariant(o, seed));                  // deterministic
            Assert.NotEqual(RallyTimeOfDay.Random, a.TimeOfDay);
            counts[a.TimeOfDay] = counts.GetValueOrDefault(a.TimeOfDay) + 1;
            if (a.Mirrored) mirrored++;
            // the mirror does not depend on the time-of-day setting
            foreach (var tod in Enum.GetValues<RallyTimeOfDay>())
                Assert.Equal(a.Mirrored, JingleRally.PickVariant(o with { TimeOfDay = tod }, seed).Mirrored);
        }
        Assert.Equal(3, counts.Count);
        Assert.All(counts.Values, c => Assert.InRange(c, seeds / 3 - 50, seeds / 3 + 50));
        Assert.InRange(mirrored, seeds / 2 - 60, seeds / 2 + 60);
    }

    [Theory]
    [InlineData(RallyTimeOfDay.Day)]
    [InlineData(RallyTimeOfDay.Sunset)]
    [InlineData(RallyTimeOfDay.Night)]
    public void A_fixed_setting_always_wins_and_reaches_the_frame(RallyTimeOfDay tod)
    {
        for (int seed = 1; seed <= 12; seed++)
        {
            var g = Start(2, seed, new RallyOptions { RandomVariant = true, TimeOfDay = tod });
            Assert.Equal(tod, g.TimeOfDay);
            var f = (RallyFrame)g.Snapshot();
            Assert.Equal(tod == RallyTimeOfDay.Night, f.Night);
            Assert.Equal(tod == RallyTimeOfDay.Sunset, f.Dk is not null);
            var v = (RallyView)g.PhoneView(MinigameSimTests.MakePlayers(2)[0].PlayerId, true)!;
            Assert.Equal(tod == RallyTimeOfDay.Night, v.Night);
            Assert.Equal(tod == RallyTimeOfDay.Sunset, v.Dk is not null);     // a full message of a sunset run carries dk
        }
    }

    [Fact]
    public void Without_random_variants_the_night_flag_decides_as_before()
    {
        Assert.Equal(RallyTimeOfDay.Night, Start(1, 3, new RallyOptions { Night = true }).TimeOfDay);
        Assert.Equal(RallyTimeOfDay.Day, Start(1, 3, new RallyOptions()).TimeOfDay);
        Assert.Equal(RallyTimeOfDay.Sunset, Start(1, 3, new RallyOptions { Night = true, TimeOfDay = RallyTimeOfDay.Sunset }).TimeOfDay);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void The_target_light_is_monotonic_afternoon_at_the_start_golden_at_half_distance_and_night_by_three_quarters(int laps)
    {
        const float L = 1000f;
        float prev = -1;
        for (float tot = -50; tot <= laps * L + 200; tot += 5)
        {
            float d = JingleRally.DuskTarget(tot, L, laps);
            Assert.InRange(d, 0f, 1f);
            Assert.True(d >= prev, $"target went back at {tot} m");
            Assert.True(d - prev <= 0.02f || prev < 0, $"target jumped at {tot} m");          // smooth: no step anywhere
            prev = d;
        }
        float At(float share) => JingleRally.DuskTarget(share * laps * L, L, laps);
        Assert.Equal(0f, At(0));
        Assert.True(At(0.25f) < 0.2f);                                                         // a quarter in: still the afternoon
        Assert.InRange(At(0.5f), 0.4f, 0.6f);                                                  // half distance: golden hour
        Assert.True(At(0.5f) < JingleRally.LightsOnAt);
        Assert.True(At(0.6f) < JingleRally.LightsOnAt);                                        // the lamps come on in the third quarter
        Assert.True(At(0.7f) >= JingleRally.LightsOnAt);
        Assert.Equal(1f, At(0.75f));                                                           // the last quarter is a night race
        Assert.Equal(1f, At(1f));
        Assert.Equal(0f, JingleRally.LampLevel(0.5f));
        Assert.Equal(1f, JingleRally.LampLevel(1f));
    }

    [Fact]
    public void The_light_at_a_share_of_the_race_is_the_same_for_one_to_five_laps()
    {
        const float L = 1234f;
        for (float share = 0; share <= 1.001f; share += 0.01f)
        {
            float one = JingleRally.DuskTarget(share * L, L, 1);
            for (int laps = 2; laps <= 5; laps++)
                Assert.Equal(one, JingleRally.DuskTarget(share * laps * L, L, laps), 4);
        }
        // night by about 72..75 % of the distance in every race length, not before 65 %
        for (int laps = 1; laps <= 5; laps++)
        {
            Assert.Equal(1f, JingleRally.DuskTarget(0.75f * laps * L, L, laps));
            Assert.True(JingleRally.DuskTarget(0.65f * laps * L, L, laps) < 1f);
        }
    }

    [Fact]
    public void The_smoothing_never_goes_back_and_is_rate_limited()
    {
        float d = 0.3f;
        Assert.Equal(0.3f, JingleRally.DuskStep(d, 0.1f, 1f / 60));
        Assert.Equal(0.3f + JingleRally.DuskRate / 60, JingleRally.DuskStep(d, 1f, 1f / 60), 5);
        Assert.Equal(0.31f, JingleRally.DuskStep(d, 0.31f, 1f));
    }

    [Fact]
    public void A_sunset_race_gets_darker_with_the_leader_and_is_night_by_three_quarters_with_one_lights_on_event()
    {
        const int laps = 2;
        var g = Start(3, 11, new RallyOptions { Laps = laps, TimeOfDay = RallyTimeOfDay.Sunset, FinishCountdownSeconds = 5f, Santa = false });
        int prevWire = -1, lightsOn = 0, lightsLap = 0, nightTick = -1, finalLapTick = -1, lastLight = -1, finishTick = -1;
        float prevDusk = -1, duskAtHalf = -1;
        var seenEv = new HashSet<(int, string)>();
        for (int t = 0; t < 60 * 60 * 4 && !g.IsFinished; t++)
        {
            Step(g, 11);
            Assert.True(g.Dusk >= prevDusk, "the light went back");
            Assert.True(g.Dusk - Math.Max(0, prevDusk) <= JingleRally.DuskRate / 60f + 1e-5f, "the light jumped");
            prevDusk = g.Dusk;
            var f = (RallyFrame)g.Snapshot();
            Assert.NotNull(f.Dk);
            Assert.True(f.Dk!.Value >= prevWire);
            Assert.InRange(f.Dk.Value, 0, 255);
            prevWire = f.Dk.Value;
            int leaderLap = f.K.Where(k => k.Pl == 1).Select(k => k.Lp).FirstOrDefault();
            if (finalLapTick < 0 && f.Ev.Any(e => e.K == "lastLap")) { finalLapTick = g.TickNo; duskAtHalf = g.Dusk; }
            if (finishTick < 0 && f.Ev.Any(e => e.K == "finish")) finishTick = g.TickNo;
            if (nightTick < 0 && f.Dk == 255) { nightTick = g.TickNo; Assert.Equal(laps, leaderLap); }
            foreach (var e in f.Ev)
                if (seenEv.Add((e.T, e.K)) && e.K == "lightsOn") { lightsOn++; lightsLap = (int)(e.V ?? 0); lastLight = e.T; Assert.True(e.P >= 0); }
            if (g.TickNo == 15 * 60) Assert.True(g.Dusk < 0.1f, $"15 s in, lap 1: still the afternoon ({g.Dusk:0.00})");
        }
        Assert.True(finalLapTick > 0, "nobody reached the final lap");
        Assert.True(finishTick > finalLapTick, "nobody finished");
        Assert.InRange(duskAtHalf, 0.35f, 0.6f);                                               // half distance (2 laps): golden hour
        Assert.True(nightTick > finalLapTick, "night came before half distance");
        // night at about 72 % of the distance: about 44 % into the second (flying) lap, well before the finish
        double into = (nightTick - finalLapTick) / (double)(finishTick - finalLapTick);
        Assert.InRange(into, 0.25, 0.7);
        Assert.Equal(1, lightsOn);
        Assert.Equal(laps, lightsLap);
        Assert.InRange(lastLight, finalLapTick, nightTick);
    }

    [Fact]
    public void The_phone_gets_dk_in_full_messages_while_it_changes_and_once_a_second()
    {
        var g = Start(2, 5, new RallyOptions { Laps = 2, TimeOfDay = RallyTimeOfDay.Sunset, Santa = false });
        int id = MinigameSimTests.MakePlayers(2)[0].PlayerId;
        int with = 0, without = 0, lastWire = 0;
        for (int t = 0; t < 60 * 50; t++)
        {
            Step(g, 5);
            var v = (RallyView)g.PhoneView(id, false)!;
            if (v.Dk is { } dk) { with++; Assert.Equal(g.DuskWire, dk); lastWire = dk; } else without++;
        }
        Assert.True(with > 0 && without > 0, $"with {with}, without {without}");
        Assert.True(g.DuskWire > 0, "the light should have moved in 50 s");
        Assert.Equal(g.DuskWire, ((RallyView)g.PhoneView(id, true)!).Dk);
        // a day race never carries it
        var d = Start(2, 5, new RallyOptions { TimeOfDay = RallyTimeOfDay.Day });
        Assert.Null(((RallyView)d.PhoneView(id, true)!).Dk);
        Assert.DoesNotContain("\"dk\"", JsonSerializer.Serialize(d.Snapshot(), Json));
        Assert.Contains("\"dk\":", JsonSerializer.Serialize(g.Snapshot(), Json));
    }

    [Fact]
    public void The_setting_normalizes_serializes_and_reaches_the_race()
    {
        Assert.Equal(RallyTimeOfDay.Random, GameSettings.Default().RallyTimeOfDay);
        Assert.Equal(RallyTimeOfDay.Random, new GameSettings { RallyTimeOfDay = (RallyTimeOfDay)42 }.Normalized().RallyTimeOfDay);
        Assert.Equal(RallyTimeOfDay.Sunset, new GameSettings { RallyTimeOfDay = RallyTimeOfDay.Sunset }.Normalized().RallyTimeOfDay);
        Assert.Contains("\"rallyTimeOfDay\":\"random\"", CoreJson.Serialize(GameSettings.Default()));
        Assert.Equal(RallyTimeOfDay.Night, CoreJson.Deserialize<GameSettings>("{\"rallyTimeOfDay\":\"night\"}")!.RallyTimeOfDay);
        Assert.Equal(RallyTimeOfDay.Random, CoreJson.Deserialize<GameSettings>("{\"rounds\":3}")!.RallyTimeOfDay);     // old settings files

        PartyElephant.Core.Minigames.Minigames.RegisterAll();
        var games = new List<JingleRally>();
        var s = new Session(new GameSettings { Rounds = 1, Minigames = ["rally"], WhiteElephant = false, RallyTimeOfDay = RallyTimeOfDay.Sunset, Language = "en" }, new SessionOptions
        {
            CountdownSeconds = 0.1, RoundResultsSeconds = 0.1, BotReadySeconds = 0.1,
            MinigameFactory = id => { var g = MinigameRegistry.Create(id); if (g is JingleRally r) games.Add(r); return g; },
            InfoLookup = id => MinigameRegistry.Create(id).Info,              // info probes (the kart pick check) are not races
            KnownMinigames = () => [.. MinigameRegistry.Builtin, "rally"],
        }, seed: 5);
        for (int i = 0; i < 3; i++) s.AddBot();
        s.Start();
        Assert.NotEmpty(games);
        Assert.All(games, g => { Assert.Equal(RallyTimeOfDay.Sunset, g.Options.TimeOfDay); Assert.True(g.Options.RandomVariant); Assert.Equal(RallyTimeOfDay.Sunset, g.TimeOfDay); });
    }

    [Fact]
    public void The_lights_on_event_has_a_broadcast_line_in_both_languages()
    {
        var e = PartyElephant.Core.Broadcast.EventFeed.From("rally", new FrameEvent(10, "lightsOn", 3, 2), _ => "Ann");
        Assert.NotNull(e);
        Assert.True(e!.Significance >= PartyElephant.Core.Broadcast.EventFeed.MinSignificance);
        foreach (var lang in new[] { "en", "zh-TW" }) Assert.NotEmpty(PartyElephant.Core.Broadcast.TemplateLines.Candidates(lang, "rally", "lightsOn"));
    }
}
