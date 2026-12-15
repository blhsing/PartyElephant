using PartyElephant.Core;
using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Tests;

/// <summary>The kart pick before a kart game's practice (phase "pick"): colours unique, talents valid, nobody blocks, the picks reach the race.</summary>
public class SessionPickTests
{
    private static (Session S, List<IMinigame> Games, PlayerState A, PlayerState B) Rally(double pickSeconds = 40, string game = "rally")
    {
        Minigames.RegisterAll();
        var games = new List<IMinigame>();
        var s = new Session(new GameSettings { Rounds = 2, Minigames = [game], WhiteElephant = false, RallyLaps = 1, Language = "en", JumpInSeconds = 0 }, new SessionOptions
        {
            CountdownSeconds = 0.1, RoundResultsSeconds = 0.1, BotReadySeconds = 0.2, PickSeconds = pickSeconds,
            MinigameFactory = id => { var g = MinigameRegistry.Create(id); games.Add(g); return g; },
            InfoLookup = id => MinigameRegistry.Create(id).Info,
            KnownMinigames = () => [.. MinigameRegistry.Builtin, game],
        }, seed: 9);
        var a = s.Join("Ann"); var b = s.Join("Bob");
        s.AddBot(); s.AddBot();
        s.Start();
        return (s, games, a, b);
    }

    [Fact]
    public void A_kart_game_starts_with_the_pick_everyone_holding_a_free_colour_and_a_talent()
    {
        var (s, games, _, _) = Rally();
        Assert.Equal(Phase.Pick, s.Phase);
        Assert.Empty(games);                                   // the race is made after the pick
        var ps = s.State.Participants.Select(id => s.State.Players.Single(p => p.Id == id)).ToList();
        Assert.Equal(4, ps.Count);
        Assert.All(ps, p => Assert.True(p.Paint is >= 0 and < KartPaints.Count && KartTalents.IsValid(p.Talent)));
        Assert.Equal(ps.Count, ps.Select(p => p.Paint).Distinct().Count());
        // the players' own slot colours where they are free
        Assert.All(ps, p => Assert.Equal(p.Slot, p.Paint));
        var view = s.GetView();
        Assert.NotNull(view.PhaseEndsIn);
        Assert.All(view.Players.Where(p => s.State.Participants.Contains(p.Id)), p => Assert.True(p.Paint is not null && p.Talent is not null));
    }

    [Fact]
    public void A_colour_someone_holds_is_refused_and_bad_values_are_invalid()
    {
        var (s, _, a, b) = Rally();
        Assert.Equal(PickResult.Taken, s.SetPick(a.Id, b.Paint, null, null));
        Assert.Equal(PickResult.Invalid, s.SetPick(a.Id, 36, null, null));
        Assert.Equal(PickResult.Invalid, s.SetPick(a.Id, null, "jetpack", null));
        int free = Enumerable.Range(0, KartPaints.Count).First(c => s.State.Players.All(p => p.Paint != c));
        Assert.Equal(PickResult.Ok, s.SetPick(a.Id, free, "towHook", null));
        Assert.Equal(free, a.Paint);
        Assert.Equal("towHook", a.Talent);
        Assert.Contains(s.DrainEvents(), e => e.Name == "pick");
        // the old colour is free again
        Assert.Equal(PickResult.Ok, s.SetPick(b.Id, a.Slot, null, null));
    }

    [Fact]
    public void Practice_starts_when_everyone_is_ready_and_the_picks_reach_the_race()
    {
        var (s, games, a, b) = Rally();
        int free = Enumerable.Range(0, KartPaints.Count).Last(c => s.State.Players.All(p => p.Paint != c));
        Assert.Equal(PickResult.Ok, s.SetPick(a.Id, free, "switcheroo", true));
        s.SetPick(b.Id, null, "iceRink", true);
        Assert.Equal(PickResult.Ok, s.SetPick(b.Id, null, null, false));      // ready can be taken back
        for (int t = 0; t < 60; t++) s.Tick();
        Assert.Equal(Phase.Pick, s.Phase);                                       // Bob is not ready: still picking (bots are)
        s.SetPick(b.Id, null, null, true);
        s.RunUntil(x => x.Phase != Phase.Pick, maxTicks: 10);
        Assert.Equal(Phase.Practice, s.Phase);
        Assert.Contains(s.DrainEvents(), e => e.Name == "pickDone");
        Assert.All(s.State.Players, p => Assert.False(p.Ready));               // practice asks for its own Ready
        Assert.Equal(PickResult.NotNow, s.SetPick(a.Id, null, "groupHug", null));
        var race = Assert.IsType<JingleRally>(games.Single());
        Assert.Equal("switcheroo", race.TalentInfo(a.Id).Talent);
        Assert.Equal(free, race.TalentInfo(a.Id).Paint);
        Assert.Equal("iceRink", race.TalentInfo(b.Id).Talent);
        var k = ((RallyFrame)race.Snapshot()).K.Single(x => x.Id == a.Id);
        Assert.Equal(free, k.Pa);
        Assert.Equal(KartTalents.Switcheroo, k.Tal);
    }

    [Fact]
    public void Nobody_blocks_the_pick_it_times_out_and_the_host_can_start_it()
    {
        var (s, _, _, _) = Rally(pickSeconds: 1);
        s.RunUntil(x => x.Phase == Phase.Practice, maxTicks: 75);
        var (s2, _, _, _) = Rally();
        Assert.True(s2.ForceStart());
        Assert.Equal(Phase.Practice, s2.Phase);
    }

    [Fact]
    public void The_next_round_keeps_the_picks()
    {
        var (s, _, a, _) = Rally();
        int free = Enumerable.Range(0, KartPaints.Count).Last(c => s.State.Players.All(p => p.Paint != c));
        s.SetPick(a.Id, free, "sootCloud", null, "cometsled");
        s.ForceStart();
        // (a whole one-lap race of Santa's Workshop Run, 3.4 km: the bots finish in about 2.5 to 3 min, the idle people after the countdown)
        s.RunUntil(x => { if (x.Phase == Phase.Practice) x.ReadyAll(); return x.Phase == Phase.RoundResults; }, maxTicks: 60 * 60 * 10);
        s.Next();
        s.RunUntil(x => x.Phase == Phase.Pick, maxTicks: 600);
        Assert.Equal(free, a.Paint);
        Assert.Equal("sootCloud", a.Talent);
        Assert.Equal("cometsled", a.Car);                                         // the chosen car stays (the session's garage)
    }

    [Fact]
    public void Jingle_Pop_has_the_pick_too_and_a_demo_skips_it()
    {
        var (s, games, a, _) = Rally(game: "pop");
        Assert.Equal(Phase.Pick, s.Phase);
        s.SetPick(a.Id, null, "towHook", null);
        s.ForceStart();
        var pop = Assert.IsType<JinglePop>(games.Single());
        Assert.Equal("towHook", pop.Options.Talents![a.Id]);

        Minigames.RegisterAll();
        var demo = new Session(new GameSettings { Rounds = 1, Minigames = ["rally"], WhiteElephant = false, RallyLaps = 1, Language = "en" }, new SessionOptions
        {
            CountdownSeconds = 0.1, RoundResultsSeconds = 0.1, BotReadySeconds = 0.1,
            InfoLookup = id => MinigameRegistry.Create(id).Info,
            KnownMinigames = () => [.. MinigameRegistry.Builtin, "rally"],
        }, seed: 3);
        for (int i = 0; i < 4; i++) demo.AddBot();
        demo.Start();
        Assert.NotEqual(Phase.Pick, demo.Phase);
        Assert.All(demo.State.Participants, id => Assert.NotNull(demo.State.Players.Single(p => p.Id == id).Paint));
    }

    [Fact]
    public void The_kart_each_player_races_is_known_at_the_pick_and_is_the_one_the_race_uses()
    {
        foreach (var game in new[] { "rally", "pop" })
        {
            var (s, games, a, b) = Rally(game: game);
            Assert.Equal(Phase.Pick, s.Phase);
            var ps = s.State.Participants.Select(id => s.State.Players.Single(p => p.Id == id)).ToList();
            // people drive the Dasher, bots their seeded car; the views carry it for the pick screens
            Assert.All(ps.Where(p => !p.IsBot), p => Assert.Equal("dasher", p.Car));
            Assert.All(ps.Where(p => p.IsBot), p => Assert.Equal(Session.SeededCar(s.State.MinigameSeed, p.Id), p.Car));
            var view = s.GetView();
            Assert.All(ps, p => Assert.Equal(p.Car, view.Players.Single(v => v.Id == p.Id).Car));
            s.ForceStart();
            var cars = games.Single() switch { JingleRally r => r.Options.Cars, JinglePop pp => pp.Options.Cars, _ => null };
            Assert.NotNull(cars);
            Assert.All(ps, p => Assert.Equal(p.Car, cars![p.Id]));
        }
        // seeded: spread over the six cars, the same for the same seed and player
        var seen = Enumerable.Range(0, 400).Select(i => Session.SeededCar(i * 7919, 3)).ToHashSet();
        Assert.Equal(RallyCars.All.Count, seen.Count);
        Assert.Equal(Session.SeededCar(42, 5), Session.SeededCar(42, 5));
    }

    [Fact]
    public void A_player_chooses_a_car_it_races_and_keeps_it_for_the_next_kart_round()
    {
        foreach (var game in new[] { "rally", "pop" })
        {
            var (s, games, a, b) = Rally(game: game);
            Assert.Equal(PickResult.Invalid, s.SetPick(a.Id, null, null, null, "rocket"));
            Assert.Equal("dasher", a.Car);
            s.DrainEvents();
            Assert.Equal(PickResult.Ok, s.SetPick(a.Id, null, null, null, "snowplow"));
            Assert.Equal("snowplow", a.Car);
            Assert.Equal("snowplow", s.GetView().Players.Single(p => p.Id == a.Id).Car);
            Assert.Contains(s.DrainEvents(), e => e.Name == "pick");
            Assert.Equal("snowplow", s.RallyGarage[a.Id]);
            // a bot keeps its seeded car
            var bot = s.State.Players.First(p => p.IsBot);
            Assert.Equal(Session.SeededCar(s.State.MinigameSeed, bot.Id), bot.Car);
            s.ForceStart();
            var cars = games.Single() switch { JingleRally r => r.Options.Cars, JinglePop pp => pp.Options.Cars, _ => null };
            Assert.Equal("snowplow", cars![a.Id]);
            Assert.Equal("dasher", cars[b.Id]);
            // outside the pick it is refused
            Assert.Equal(PickResult.NotNow, s.SetPick(a.Id, null, null, null, "windup"));
        }
        // the next kart round starts with the same car: The_next_round_keeps_the_picks
    }

    [Fact]
    public void Car_sheets_come_from_the_physics_and_the_phone_has_the_same()
    {
        var dasher = RallyCarSheet.For(RallyCars.Dasher, "rally");
        Assert.All(dasher.Bars, v => Assert.Equal(3f, v));
        Assert.Empty(dasher.Pros); Assert.Empty(dasher.Cons);
        // Rally-only scales change the picture: the Comet Sled starts slowly, the Snowplow grips on ice, the Big Stocking jumps higher
        var comet = RallyCarSheet.For(RallyCars.CometSled, "rally");
        Assert.True(comet.Bars[1] < RallyCarSheet.For(RallyCars.CometSled, "pop").Bars[1]);
        Assert.Contains("speed", comet.Pros); Assert.Contains("accel", comet.Cons);
        Assert.True(comet.Ice < 1f);
        Assert.True(RallyCarSheet.For(RallyCars.Snowplow, "rally").Ice > RallyCarSheet.For(RallyCars.Snowplow, "pop").Ice);
        Assert.Equal(1.15f, RallyCarSheet.For(RallyCars.BigStocking, "rally").Jump);
        Assert.Equal(1f, RallyCarSheet.For(RallyCars.BigStocking, "pop").Jump);
        Assert.Equal(3f, RallyCarSheet.Place(RallyCar.TopSpeed, 26f));
        Assert.Equal(0.5f, RallyCarSheet.Place(RallyCar.RallyAcceleration, 26.25f), 3);
        // every car has at least one pro and one con (a car worth choosing and a reason not to), except the all-round Dasher
        foreach (var c in RallyCars.All.Skip(1))
            foreach (var g in new[] { "rally", "pop" })
            {
                var sh = RallyCarSheet.For(c, g);
                Assert.NotEmpty(sh.Pros); Assert.NotEmpty(sh.Cons);
            }
        // the phone's copy (web/play/data/cars.json); PE_WRITE_CARS=1 rewrites it
        var file = Path.Combine(RepoRoot(), "web", "play", "data", "cars.json");
        if (Environment.GetEnvironmentVariable("PE_WRITE_CARS") == "1") File.WriteAllText(file, RallyCarSheet.Json());
        Assert.Equal(RallyCarSheet.Json().ReplaceLineEndings("\n"), File.ReadAllText(file).ReplaceLineEndings("\n"));
    }

    private static string RepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "PartyElephant.sln"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("repo root not found");
    }

    [Fact]
    public void Games_with_other_controls_have_no_pick()
    {
        var s = CoreKit.NewSession(rounds: 1);
        s.Join("Ann");
        s.Start();
        Assert.NotEqual(Phase.Pick, s.Phase);
    }
}
