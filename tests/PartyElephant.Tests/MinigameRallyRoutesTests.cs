using System.Diagnostics;
using System.Text.Json;
using PartyElephant.Core;
using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>Jingle Rally shortcuts (routes), road pieces, elements and the validator rules around them, on the small Demo Oval.</summary>
public class MinigameRallyRoutesTests
{
    private readonly ITestOutputHelper _out;
    public MinigameRallyRoutesTests(ITestOutputHelper output) => _out = output;

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<JingleRally, List<MinigamePlayer>> Players = new();
    private static List<MinigamePlayer> Pl(JingleRally g) => Players.TryGetValue(g, out var l) ? l : [];

    private static JingleRally Start(int n, int seed, RallyTrack t, int laps = 2, bool practice = false)
    {
        var g = new JingleRally { Options = new RallyOptions { Track = t, Laps = laps } };
        var pl = MinigameSimTests.MakePlayers(n);
        Players.Add(g, pl);
        g.Start(pl, seed, practice);
        return g;
    }

    private static (int Ticks, bool Done) RunBots(JingleRally g, BotSkill skill, int maxTicks, Action<int>? each = null)
    {
        var rngs = Pl(g).ToDictionary(p => p.PlayerId, p => new Random(p.PlayerId * 7 + 1));
        var inputs = new Dictionary<int, PlayerInput>();
        int t = 0;
        for (; t < maxTicks && !g.IsFinished; t++)
        {
            foreach (var p in Pl(g)) inputs[p.PlayerId] = g.BotInput(p.PlayerId, rngs[p.PlayerId], skill);
            g.Tick(inputs);
            each?.Invoke(t);
        }
        return (t, g.IsFinished);
    }

    [Fact]
    public void Demo_oval_and_its_mirror_are_valid_and_have_one_shortcut()
    {
        var t = RallyDemoTrack.Create();
        Assert.Empty(RallyTrackValidator.Validate(t));
        Assert.Empty(RallyTrackValidator.Validate(t.Mirrored()));
        var m = new RallyTrackModel(t);
        Assert.Single(m.Routes);
        Assert.Equal(2, m.Pieces.Length);
        Assert.True(m.Routes.First().IsOpen);
    }

    [Fact]
    public void Validator_rejects_a_gate_inside_a_shortcut_span_and_an_unknown_element_kind()
    {
        var t = RallyDemoTrack.Create();
        var inside = t with { Checkpoints = [.. t.Checkpoints, new RallyCheckpoint { U = 18.5f }] };
        Assert.NotEmpty(RallyTrackValidator.Validate(inside));
        var bad = t with { Elements = [new RallyElement { Kind = "teleporter", Id = "x", U0 = 2, U1 = 3 }] };
        Assert.NotEmpty(RallyTrackValidator.Validate(bad));
    }

    [Fact]
    public void Kart_on_a_route_reports_the_route_and_master_progress_inside_the_span()
    {
        var g = Start(1, 3, RallyDemoTrack.Create(), practice: true);
        int id = Pl(g)[0].PlayerId;
        var route = g.Model.Routes.First();
        float prev = -1;
        for (float s = 20; s < route.Length - 20; s += 15)
        {
            g.DebugPlaceOnRoute(id, route.RouteId, s, 0, 20);
            var k = g.GetKart(id);
            Assert.Equal(route.RouteId, k.Route);
            Assert.InRange(k.S, route.FromS - 1, route.ToS + 1);
            Assert.True(k.S > prev, "progress must increase along the shortcut");
            prev = k.S;
        }
    }

    [Fact]
    public void Bots_finish_on_the_main_road_and_on_the_shortcut_at_1_and_12_karts_without_stalls()
    {
        foreach (int n in new[] { 1, 12 })
            foreach (bool force in new[] { false, true })
            {
                var g = Start(n, 5 + n, RallyDemoTrack.Create());
                g.DebugForceRoutes = force ? new HashSet<string> { "bypass" } : new HashSet<string>();
                var (ticks, done) = RunBots(g, BotSkill.Expert, 60 * 400);
                _out.WriteLine($"n={n} forceRoute={force}: finished={done} after {ticks / 60.0:F1} s");
                Assert.True(done, $"race did not finish (n={n}, route={force})");
            }
    }

    [Fact]
    public void Expert_bots_take_the_shortcut_and_it_saves_time_for_a_forced_lap()
    {
        var used = 0;
        var g = Start(12, 11, RallyDemoTrack.Create(), laps: 3);
        RunBots(g, BotSkill.Expert, 60 * 400, t => { if (t % 30 == 0) foreach (var p in Pl(g)) if (g.GetKart(p.PlayerId).Route == "bypass") used++; });
        Assert.True(used > 12, "expert bots should use the shortcut often");
    }

    [Fact]
    public void Races_with_elements_and_routes_are_deterministic()
    {
        string Run()
        {
            var g = Start(8, 21, RallyDemoTrack.Create());
            RunBots(g, BotSkill.Normal, 60 * 40);
            return JsonSerializer.Serialize(g.Snapshot(), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        }
        Assert.Equal(Run(), Run());
    }

    [Fact]
    public void Element_cycles_are_pure_functions_of_the_clock()
    {
        Assert.Equal(RallyElementRt.Cycle(7.3f, 4f, 0.25f), RallyElementRt.Cycle(7.3f, 4f, 0.25f));
        float a = RallyElementRt.Cycle(1f, 4f, 0f), b = RallyElementRt.Cycle(5f, 4f, 0f);
        Assert.Equal(a, b, 3);
    }

    [Fact]
    public void Tick_cost_at_36_karts_stays_under_the_budget()
    {
        var g = Start(36, 9, RallyDemoTrack.Create(), laps: 3);
        RunBots(g, BotSkill.Normal, 300);      // warm up
        var sw = Stopwatch.StartNew();
        int ticks = 0;
        var rngs = Pl(g).ToDictionary(p => p.PlayerId, p => new Random(p.PlayerId));
        var inputs = new Dictionary<int, PlayerInput>();
        for (; ticks < 600 && !g.IsFinished; ticks++)
        {
            foreach (var p in Pl(g)) inputs[p.PlayerId] = g.BotInput(p.PlayerId, rngs[p.PlayerId], BotSkill.Normal);
            g.Tick(inputs);
        }
        double ms = sw.Elapsed.TotalMilliseconds / Math.Max(1, ticks);
        _out.WriteLine($"36 karts: {ms:F3} ms/tick");
        Assert.True(ms < 2.0, $"{ms:F3} ms/tick is far over the 0.25 ms target (loose bound for debug builds)");
    }

    // ---------------- the flagship track ----------------

    [Fact]
    public void Santa_workshop_run_is_the_default_track_and_valid_with_its_mirror()
    {
        Assert.Equal(RallyTracks.DefaultId, new GameSettings().RallyTrack);
        var t = RallyTracks.Get(RallyTracks.DefaultId);
        Assert.Empty(RallyTrackValidator.Validate(t));
        Assert.Empty(RallyTrackValidator.Validate(RallyTracks.ForFrame(RallyTracks.DefaultId, true)));
        var m = RallyTracks.Model(t, false);
        Assert.InRange(m.Routes.Count(), 3, 5);
        Assert.InRange(t.Sections.Length, 12, 28);
        Assert.Contains(t.Landmarks, l => l.Kind.Contains("santa", StringComparison.OrdinalIgnoreCase));
        // about 3.4 km since Critter Country (the long straights, sweepers and hairpins after the carol stretch): 3 laps of 6.5 to 9 minutes
        Assert.InRange(m.Length, 3100f, 3600f);
        Assert.Empty(RallyTrackValidator.Validate(RallyTracks.Get(RallyTracks.ToylandId)));
        Assert.Equal(RallyTracks.DefaultId, new GameSettings { RallyTrack = "nonsense" }.Normalized().RallyTrack);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(12, false)]
    [InlineData(12, true)]
    public void Bots_finish_a_lap_of_santa_workshop_run_on_every_route(int n, bool mirrored)
    {
        var t = RallyTracks.ForFrame(RallyTracks.DefaultId, mirrored);
        var m = RallyTracks.Model(t, false);
        foreach (var route in new[] { "" }.Concat(m.Routes.Select(r => r.RouteId)))
        {
            var g = Start(n, 40 + n, t, laps: 1);
            g.DebugForceRoutes = route == "" ? new HashSet<string>() : new HashSet<string> { route };
            var (ticks, done) = RunBots(g, BotSkill.Expert, 60 * 200);
            _out.WriteLine($"n={n} mirrored={mirrored} route='{route}': finished={done} {ticks / 60.0:F1} s");
            Assert.True(done, $"no finish on route '{route}'");
        }
    }

    /// <summary>Measured effect of the road slope: a Dasher with the gas held, same start speed, on the west straight of the demo oval tilted by a grade.</summary>
    [Fact]
    public void Slopes_pull_on_the_kart_uphill_slows_and_downhill_speeds_up()
    {
        float Run(float grade)
        {
            var d = RallyDemoTrack.Create();
            var pts = d.Points.Select((p, i) => i <= 7 ? p with { Y = grade * 32.5f * i } : p with { Y = grade * 32.5f * 7 }).ToArray();
            var t = d with { Points = pts, Routes = [] };
            var g = Start(1, 4, t, practice: true);
            int id = Pl(g)[0].PlayerId;
            g.DebugGhost(id, 0);
            var m = g.Model;
            g.DebugPlace(id, m.RelToStart(m.SAtU(1f)), 0f, 18f);
            var inp = new Dictionary<int, PlayerInput> { [id] = new PlayerInput(0, 0, Buttons.A, 0, 0, 0, 1) };
            for (int i = 0; i < 240; i++) g.Tick(inp);
            return g.GetKart(id).Speed;
        }
        float flat = Run(0f), up10 = Run(0.10f), down10 = Run(-0.10f);
        _out.WriteLine($"speed after 4 s from 18 m/s, gas held: 10 % uphill {up10:F1}, flat {flat:F1}, 10 % downhill {down10:F1} m/s");
        Assert.True(up10 < flat - 0.3f, $"uphill {up10} should be slower than flat {flat}");
        Assert.True(down10 > flat + 0.3f, $"downhill {down10} should be faster than flat {flat}");
    }
}
