using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>Jingle Rally's critters (RallyCritters, Critter Country on Santa's Workshop Run): deterministic beings and hit bodies, the
/// mirrored track, the hits (spin, slow, the yeti's snow) and their events, bots that dodge some and get through all, and the roadside props
/// kept off the critters' banks. Docs: RALLY_TRACK.md "Critters", SANTA_WORKSHOP_RUN.md "Critter Country".</summary>
public class RallyCritterTests
{
    private readonly ITestOutputHelper _out;
    public RallyCritterTests(ITestOutputHelper output) => _out = output;

    private static RallyTrack Santa => RallyTracks.Get(RallyTracks.DefaultId);

    private static RallyElementRt[] Critters(RallyTrackModel m) => m.Pieces.SelectMany(p => p.Elements).Where(e => e.Critter is not null).ToArray();

    [Fact]
    public void The_default_track_has_one_critter_of_each_kind_and_stays_valid_with_them()
    {
        var t = Santa;
        Assert.Empty(RallyTrackValidator.Validate(t));
        Assert.Empty(RallyTrackValidator.Validate(t.Mirrored()));
        var m = RallyTracks.Model(t, false);
        var kinds = Critters(m).Select(e => e.Kind).OrderBy(k => k).ToArray();
        Assert.Equal(Enum.GetValues<RallyElementKind>().Where(RallyCritters.IsCritter).OrderBy(k => k).ToArray(), kinds);
        // Critter Country is the stretch after the carol section: every critter lies in the last 1.4 km of the lap
        foreach (var e in Critters(m)) Assert.InRange(m.RelToStart(e.Smid), 1900f, m.Length);
        Assert.InRange(m.Length, 3100f, 3600f);
    }

    [Fact]
    public void Beings_and_bodies_are_pure_functions_of_the_clock_and_mirror_with_the_track()
    {
        var a = RallyTracks.Model(Santa, false);
        var b = RallyTracks.Model(Santa, false);
        var mir = RallyTracks.Model(Santa.Mirrored(), false);
        var ca = Critters(a); var cb = Critters(b); var cm = Critters(mir);
        Assert.Equal(ca.Length, cm.Length);
        Span<CritterBeing> b1 = stackalloc CritterBeing[16], b2 = stackalloc CritterBeing[16], b3 = stackalloc CritterBeing[16];
        Span<CritterBody> d1 = stackalloc CritterBody[16], d2 = stackalloc CritterBody[16], d3 = stackalloc CritterBody[16];
        int checkedBodies = 0;
        for (int i = 0; i < ca.Length; i++)
        {
            var (x, y, z) = (ca[i].Critter!, cb[i].Critter!, cm[i].Critter!);
            Assert.Equal(x.Kind, z.Kind);
            for (float t = 0f; t < 60f; t += 0.37f)
            {
                int n1 = RallyCritters.Beings(x, t, b1), n2 = RallyCritters.Beings(y, t, b2), n3 = RallyCritters.Beings(z, t, b3);
                Assert.Equal(n1, n2); Assert.Equal(n1, n3);
                for (int k = 0; k < n1; k++)
                {
                    Assert.Equal(b1[k], b2[k]);
                    Assert.Equal(b1[k].State, b3[k].State);
                    Assert.Equal(b1[k].Along, b3[k].Along, 3);
                    // the mirrored track negates x and swaps the sides of the road (the side value): the snowman, the elf and the yeti stand
                    // mirrored. A herd crosses from the same side of the road's frame and the bauble swings first toward the frame's right
                    // (the right normal turns over with the mirror): the same motion, at the mirrored place
                    if (RallyCritters.IsHerd(x.Kind) || x.Kind == RallyElementKind.PendulumGate) { Assert.Equal(b1[k].Lat, b3[k].Lat, 3); continue; }
                    Assert.Equal(b1[k].X, -b3[k].X, 2);
                    Assert.Equal(b1[k].Z, b3[k].Z, 2);
                }
                int m1 = RallyCritters.Bodies(x, t, d1), m2 = RallyCritters.Bodies(y, t, d2), m3 = RallyCritters.Bodies(z, t, d3);
                Assert.Equal(m1, m2); Assert.Equal(m1, m3);
                for (int k = 0; k < m1; k++)
                {
                    Assert.Equal(d1[k], d2[k]);
                    checkedBodies++;
                    if (x.Kind != RallyElementKind.SnowmanRoller) continue;     // the snowball rolls mirrored; the others as their beings
                    Assert.Equal(d1[k].X, -d3[k].X, 2); Assert.Equal(d1[k].Z, d3[k].Z, 2); Assert.Equal(d1[k].Harm, d3[k].Harm);
                }
                Assert.Equal(RallyCritters.SnowCover(x, t), RallyCritters.SnowCover(z, t));
            }
        }
        Assert.True(checkedBodies > 100, $"bodies checked: {checkedBodies}");
    }

    [Fact]
    public void Every_critter_telegraphs_before_it_acts()
    {
        foreach (var e in Critters(RallyTracks.Model(Santa, false)))
        {
            var c = e.Critter!;
            if (c.Kind == RallyElementKind.PendulumGate) continue;       // always swinging, seen from far off
            int prev = RallyCritters.Phase(c, 0f, out _);
            bool sawActive = false;
            for (float t = 0.01f; t < 3f * c.Period; t += 0.01f)
            {
                int ph = RallyCritters.Phase(c, t, out _);
                if (ph == 2 && prev != 2) { Assert.Equal(1, prev); sawActive = true; }
                prev = ph;
            }
            Assert.True(sawActive, $"{e.Data.Id} acts");
            Assert.InRange(c.Warn, 1.2f, 2.5f);
        }
    }

    [Fact]
    public void Roadside_props_keep_off_the_critters_banks()
    {
        var m = RallyTracks.Model(Santa, false);
        var obs = RallyObstacles.Of(m);
        foreach (var e in Critters(m))
            foreach (var (x, z, r) in RallyCritters.Footprint(e.Critter!))
                foreach (var o in obs.Items)
                {
                    if (o.Kind == RallyObstacleKind.CritterFixture) continue;           // the critter's own fixed parts (gate posts, the yeti's boulder, the elf's presents)
                    float dx = o.X - x, dz = o.Z - z;
                    Assert.True(dx * dx + dz * dz >= (r + o.R) * (r + o.R) - 1e-3f, $"{o.Kind} at ({o.X:F1}, {o.Z:F1}) stands in the way of {e.Data.Id}");
                }
    }

    /// <summary>A kart parked across a critter's path is hit within a few cycles: the event names the critter kind, a spin or a slow.</summary>
    [Theory]
    [InlineData(RallyElementKind.PendulumGate, 0f, true)]
    [InlineData(RallyElementKind.ReindeerCrossing, 0f, true)]
    [InlineData(RallyElementKind.PenguinParade, 0f, false)]
    [InlineData(RallyElementKind.ToySoldiers, 0f, false)]
    [InlineData(RallyElementKind.SnowmanRoller, 0f, true)]
    public void A_kart_in_the_way_is_hit_and_the_hit_is_announced(RallyElementKind kind, float lat, bool spins)
    {
        var g = new JingleRally { Options = new RallyOptions { Track = Santa, NoObstacles = true, Santa = false } };
        var players = MinigameSimTests.MakePlayers(1);
        g.Start(players, 3, true);
        g.DebugGhost(players[0].PlayerId, 0);
        var m = g.Model;
        var e = Critters(m).First(x => x.Kind == kind);
        var c = e.Critter!;
        float s = e.Smid + (kind == RallyElementKind.SnowmanRoller ? c.Slant * c.Half : 0f);
        int seq = 0, hits = 0, ticks = 0;
        bool spun = false;
        var seen = new HashSet<(int, string)>();
        for (; ticks < 60 * (int)(c.Period * 3f + 4f) && hits == 0; ticks++)
        {
            if (ticks % 30 == 0) g.DebugPlace(players[0].PlayerId, m.RelToStart(s), lat * c.Half, 0f);   // parked: back in place every half second
            g.Tick(new Dictionary<int, PlayerInput> { [players[0].PlayerId] = new PlayerInput(0, 0, Buttons.None, 0, 0, 0, ++seq) });
            foreach (var ev in ((RallyFrame)g.Snapshot()).Ev)
                if (seen.Add((ev.T, ev.K)) && ev.K == "hazard" && ev.P == players[0].PlayerId) { hits++; Assert.Equal((int)kind, (int)(ev.V ?? -1)); }
            if (hits > 0) spun = g.GetKart(players[0].PlayerId).State is "spin" or "spinning" || MathF.Abs(g.GetKart(players[0].PlayerId).Speed) > 0.5f;
        }
        _out.WriteLine($"{kind}: hit after {ticks / 60f:F1} s");
        Assert.Equal(1, hits);
        if (spins) Assert.True(spun, "a spin-out knocks the kart moving");
    }

    [Fact]
    public void The_yetis_snow_slows_a_kart_driving_through_it()
    {
        var g = new JingleRally { Options = new RallyOptions { Track = Santa, NoObstacles = true, Santa = false } };
        var players = MinigameSimTests.MakePlayers(1);
        int pid = players[0].PlayerId;
        g.Start(players, 3, true);
        g.DebugGhost(pid, 0);
        var m = g.Model;
        var e = Critters(m).First(x => x.Kind == RallyElementKind.Yeti);
        var c = e.Critter!;
        // wait for the slide to lie on the road, then drive through it on the yeti's side
        int seq = 0, ticks = 0;
        var idle = new Dictionary<int, PlayerInput> { [pid] = PlayerInput.Idle };
        while (RallyCritters.SnowCover(c, g.ElementClock + 1.2f) < c.Cover && ticks++ < 60 * 30) g.Tick(idle);
        float lat = c.Side * c.Half * 0.75f;
        g.DebugPlace(pid, m.RelToStart(c.S0 - 22f), lat, 20f);
        float vIn = 0f, vMin = 99f; bool hazard = false;
        var seen = new HashSet<(int, string)>();
        for (int t = 0; t < 120; t++)
        {
            g.Tick(new Dictionary<int, PlayerInput> { [pid] = new PlayerInput(0, 0, Buttons.A, 0, 0, 0, ++seq) });
            var k = g.GetKart(pid);
            if (t == 30) vIn = k.Speed;
            if (t > 30) vMin = MathF.Min(vMin, k.Speed);
            foreach (var ev in ((RallyFrame)g.Snapshot()).Ev) if (seen.Add((ev.T, ev.K)) && ev.K == "hazard" && ev.P == pid) { hazard = true; Assert.Equal((int)RallyElementKind.Yeti, (int)(ev.V ?? -1)); }
        }
        _out.WriteLine($"in {vIn:F1} m/s, slowest {vMin:F1} m/s");
        Assert.True(hazard, "the slide is announced");
        Assert.True(vMin < vIn * 0.85f, $"slowed: {vIn:F1} -> {vMin:F1}");
    }

    /// <summary>Bots of every level get through Critter Country: they finish a lap, some critters hit them, the better ones dodge some, and no kart
    /// is stuck at a critter for long.</summary>
    [Theory]
    [InlineData(BotSkill.Easy)]
    [InlineData(BotSkill.Normal)]
    [InlineData(BotSkill.Expert)]
    public void Bots_get_through_critter_country(BotSkill skill)
    {
        // how many critters a field meets varies from race to race (an expert field of 8: 1 to 9 hits, mean 5): the counts are over three races
        var r = new[] { 21, 22, 23 }.AsParallel().AsOrdered().Select(seed => CritterRace(skill, seed)).ToArray();
        int hits = r.Sum(x => x.Hits), dodges = r.Sum(x => x.Dodges);
        Assert.True(hits + dodges > 0, "the bots meet the critters");
        if (skill == BotSkill.Easy) Assert.True(hits > 0, "the critters catch weak drivers");
        if (skill == BotSkill.Normal) Assert.True(dodges > 0, "skilled bots dodge some");
        if (skill == BotSkill.Expert) Assert.True(hits <= 8 * r.Length, $"experts mostly keep clear ({hits} hits in {r.Length} races of 8)");
    }

    private (int Hits, int Dodges) CritterRace(BotSkill skill, int seed)
    {
        var g = new JingleRally { Options = new RallyOptions { Track = Santa, Laps = 1, FinishCountdownSeconds = 150f, LastKartSeconds = 150f, Items = false, NoTalents = true } };
        var players = MinigameSimTests.MakePlayers(8);
        g.Start(players, seed, false);
        var m = g.Model;
        var crit = Critters(m).Select(e => m.RelToStart(e.Smid)).ToArray();
        var rngs = players.ToDictionary(p => p.PlayerId, p => new Random(p.PlayerId * 13 + 5 + (seed - 21) * 977));
        var inputs = new Dictionary<int, PlayerInput>();
        var lastProg = players.ToDictionary(p => p.PlayerId, _ => -1e9f);
        var stillSince = players.ToDictionary(p => p.PlayerId, _ => 0);
        int hits = 0, dodges = 0, worstStall = 0; float worstAt = 0;
        var seen = new HashSet<(int, string, int)>();
        int t = 0;
        for (; t < 60 * 300 && !g.IsFinished; t++)
        {
            foreach (var p in players) inputs[p.PlayerId] = g.BotInput(p.PlayerId, rngs[p.PlayerId], skill);
            g.Tick(inputs);
            foreach (var ev in ((RallyFrame)g.Snapshot()).Ev)
                if (seen.Add((ev.T, ev.K, ev.P))) { if (ev.K == "hazard") hits++; else if (ev.K == "dodge") dodges++; }
            if (t % 30 != 0) continue;
            foreach (var p in players)
            {
                var k = g.GetKart(p.PlayerId);
                if (k.Finished) continue;
                if (k.Progress > lastProg[p.PlayerId] + 3f) { lastProg[p.PlayerId] = k.Progress; stillSince[p.PlayerId] = t; continue; }
                float loc = ((k.Progress % m.Length) + m.Length) % m.Length;
                // a stall within 40 m of a critter
                if (crit.Any(r => MathF.Abs(r - loc) < 40f) && t - stillSince[p.PlayerId] > worstStall) { worstStall = t - stillSince[p.PlayerId]; worstAt = loc; }
            }
        }
        _out.WriteLine($"{skill}: {t / 60f:F0} s, critter hits {hits}, dodges {dodges}, worst stall near a critter {worstStall / 60f:F1} s at {worstAt:F0} m");
        Assert.True(players.All(p => g.GetKart(p.PlayerId).Finished), "every bot finishes the lap");
        Assert.True(worstStall < 60 * 8, $"stuck {worstStall / 60f:F1} s near a critter at {worstAt:F0} m");
        return (hits, dodges);
    }
}
