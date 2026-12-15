using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>The hand-authored Toyland Circuit (Data/toyland_circuit.json): structure, variants and a bot lap.</summary>
public class RallyToylandCircuitTests
{
    private readonly ITestOutputHelper _out;
    public RallyToylandCircuitTests(ITestOutputHelper output) => _out = output;

    private static readonly string[] SectionIds = ["giftWrap", "gingerbread", "candyCane", "frozenLake", "toyTrain", "skiJump", "avalanche", "greatTree"];

    [Fact]
    public void Hand_authored_track_loads_with_the_eight_sections_in_plan_order_and_a_lap_of_about_1050_m()
    {
        var t = ToylandCircuitData.Load();
        Assert.Equal(SectionIds, t.Sections.Select(s => s.Id));
        Assert.All(t.Sections, s => Assert.False(string.IsNullOrWhiteSpace(s.NameZh) || string.IsNullOrWhiteSpace(s.NameEn)));
        var m = new RallyTrackModel(t);
        _out.WriteLine($"lap {m.Length:F0} m, {t.Points.Length} points, {t.Checkpoints.Length} checkpoints, {t.ItemBoxes.Length} item boxes, {t.Features.Length} features");
        Assert.InRange(m.Length, 1000f, 1100f);
        Assert.True(t.Points.Max(p => p.W) >= 12f);
        Assert.InRange(t.Points.Min(p => p.W), 6f, 12f);
        
        var surfaces = t.Sections.Select(s => s.Surface).Concat(t.SurfaceZones.Select(z => z.Surface)).ToHashSet();
        Assert.Contains(RallySurface.Ice, surfaces); Assert.Contains(RallySurface.Icing, surfaces); Assert.Contains(RallySurface.Snow, surfaces);
        Assert.NotEmpty(t.Ramps); Assert.NotEmpty(t.Gaps);
        Assert.Contains(t.ItemBoxes, b => b.Risky);
        foreach (var kind in new[] { "shortcut", "railSwitch", "icePlate", "trainCrossing", "bell", "bauble" })
            Assert.Contains(t.Features, f => f.Kind == kind);
    }

    [Fact]
    public void Features_round_trip_and_the_mirrored_variant_flips_them()
    {
        var t = ToylandCircuitData.Load();
        var again = RallyTrackLoader.Load(RallyTrackLoader.ToJson(t));
        Assert.Equal(t.Features.Length, again.Features.Length);
        Assert.Equal(t.Features.Select(f => (f.Kind, f.Id, f.U0, f.U1)), again.Features.Select(f => (f.Kind, f.Id, f.U0, f.U1)));
        var mir = t.Mirrored();
        Assert.Equal(t.Features.Length, mir.Features.Length);
        for (int i = 0; i < t.Features.Length; i++)
        {
            Assert.Equal(-t.Features[i].LatMax, mir.Features[i].LatMin);
            Assert.Equal(-t.Features[i].LatMin, mir.Features[i].LatMax);
        }
        Assert.Contains("features[0].kind", string.Join("|", RallyTrackValidator.Validate(t with { Features = [new RallyFeature { Kind = "" }] })));
    }

    [Fact]
    public void Mirrored_and_night_variants_are_valid_and_a_bot_laps_both()
    {
        var t = ToylandCircuitData.Load();
        var mir = t.Mirrored();
        Assert.Empty(RallyTrackValidator.Validate(mir));
        Assert.Empty(RallyTrackValidator.Validate(RallyTrackLoader.Load(RallyTrackLoader.ToJson(mir))));
        var a = new RallyTrackModel(t); var b = new RallyTrackModel(mir);
        Assert.InRange(MathF.Abs(a.Length - b.Length), 0f, 0.5f);
        foreach (var (mirrored, night) in new[] { (false, false), (true, false), (false, true), (true, true) })
        {
            var g = new JingleRally { Options = new RallyOptions { Laps = 1, Track = t, Mirrored = mirrored, Night = night } };
            var players = MinigameSimTests.MakePlayers(4);
            var rngs = players.ToDictionary(p => p.PlayerId, p => new Random(p.PlayerId));
            g.Start(players, 7, false);
            Assert.Equal(mirrored, g.Mirrored); Assert.Equal(night, g.Night);
            var inputs = new Dictionary<int, PlayerInput>();
            for (int tk = 0; tk < 150 * 60 && !g.IsFinished; tk++)
            {
                foreach (var p in players) inputs[p.PlayerId] = g.BotInput(p.PlayerId, rngs[p.PlayerId], BotSkill.Normal);
                g.Tick(inputs);
            }
            Assert.True(g.IsFinished, $"mirrored={mirrored} night={night}");
            var f = (RallyFrame)g.Snapshot();
            Assert.All(f.K, k => Assert.True(k.Ft > 0));
            Assert.Equal(night, f.Night); Assert.Equal(mirrored, f.Mir);
        }
    }

    [Fact]
    public void A_normal_bot_laps_in_22_to_29_seconds_and_easy_is_slower_than_expert()
    {
        var t = ToylandCircuitData.Load();
        double Lap(BotSkill s)
        {
            var g = new JingleRally { Options = new RallyOptions { Laps = 3, Track = t } };
            var players = MinigameSimTests.MakePlayers(1);
            var rng = new Random(5);
            g.Start(players, 101, false);
            var inputs = new Dictionary<int, PlayerInput>();
            for (int tk = 0; tk < 400 * 60 && !g.IsFinished; tk++) { inputs[players[0].PlayerId] = g.BotInput(players[0].PlayerId, rng, s); g.Tick(inputs); }
            Assert.True(g.IsFinished, s.ToString());
            return ((RallyFrame)g.Snapshot()).K[0].Ft / 3.0;
        }
        double easy = Lap(BotSkill.Easy), normal = Lap(BotSkill.Normal), expert = Lap(BotSkill.Expert);
        _out.WriteLine($"lap (3-lap average incl. standing start): easy {easy:F1} s, normal {normal:F1} s, expert {expert:F1} s");
        Assert.InRange(normal, 22.0, 29.0);       // 40 to 52 s at the old pace, 1.8 times slower
        Assert.InRange(easy / expert, 1.1, 1.35);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void The_ravines_are_cleared_at_speed_and_a_slow_kart_falls(int gapIndex)
    {
        var t = ToylandCircuitData.Load();
        float Run(float speed, int ticks)
        {
            var g = new JingleRally { Options = new RallyOptions { Track = t } };
            var players = MinigameSimTests.MakePlayers(1);
            g.Start(players, 4, true);
            var m = g.Model; int id = players[0].PlayerId;
            float u = gapIndex == 0 ? t.Ramps[0].U0 - 0.1f : t.Gaps[gapIndex].U0 - 0.5f;
            g.DebugPlace(id, m.RelToStart(m.SAtU(u)), 0f, speed);
            g.DebugGhost(id, 0);
            int fell = 0;
            var inputs = new Dictionary<int, PlayerInput> { [id] = new PlayerInput(0, 0, Buttons.A, 0, 0, 0, 1) };
            for (int i = 0; i < ticks; i++)
            {
                inputs[id] = new PlayerInput(0, 0, Buttons.A, 0, 0, 0, i + 2);
                g.Tick(inputs);
                if (((RallyFrame)g.Snapshot()).Ev.Any(e => e.K == "fell" && e.P == id)) fell++;
            }
            return fell;
        }
        Assert.Equal(0f, Run(26f, 150));
        Assert.True(Run(11f, 600) > 0, "a slow kart falls into the ravine");     // 600 ticks: the slow strips on the track delay the later fall a little
    }
}
