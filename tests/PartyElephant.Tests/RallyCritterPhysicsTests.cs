using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>Critters as dynamic bodies (JingleRally.CritterPhysics.cs): a kart driven into a herd knocks the beings it touches by mass (a penguin
/// flies far, a reindeer barely stumbles), the same run gives the same knocks, every knocked being stays on the ground it may stand on (never
/// past the verge, in a cliff or under the road) and walks back onto its route, where it is calm again. Docs: RALLY_TRACK.md "Critters".</summary>
public class RallyCritterPhysicsTests(ITestOutputHelper log)
{
    private static RallyTrack Santa => RallyTracks.Get(RallyTracks.DefaultId);
    private static RallyElementRt Crit(RallyTrackModel m, RallyElementKind k) => m.Pieces.SelectMany(p => p.Elements).First(e => e.Kind == k && e.Critter is not null);

    /// <summary>One kart run at full speed into the herd while it is on the road; returns the frames' knock lists of every tick and the sim.</summary>
    private static (List<RallyCritKnock[]?> Frames, JingleRally G, RallyElementRt E) DriveInto(RallyElementKind kind, bool mirrored = false, int ticksAfter = 60 * 10)
    {
        var g = new JingleRally { Options = new RallyOptions { Track = mirrored ? Santa.Mirrored() : Santa, NoObstacles = true, Santa = false, Items = false, NoTalents = true } };
        var players = MinigameSimTests.MakePlayers(1);
        int pid = players[0].PlayerId;
        g.Start(players, 5, true);
        g.DebugGhost(pid, 0);
        var m = g.Model;
        var e = Crit(m, kind);
        var c = e.Critter!;
        var idle = new Dictionary<int, PlayerInput> { [pid] = PlayerInput.Idle };
        // wait until the herd will be in the middle of its crossing in 0.6 s (the kart's run-in)
        float cross = RallyCritters.CrossTime(c);
        int guard = 0;
        while (guard++ < 60 * 60)
        {
            int ph = RallyCritters.Phase(c, g.ElementClock + 0.6f, out float into);
            if (ph == 2 && into > cross * 0.35f && into < cross * 0.4f) break;
            g.Tick(idle);
        }
        // aim at the middle being of the file where it will be
        Span<CritterBeing> b = stackalloc CritterBeing[16];
        int n = RallyCritters.Beings(c, g.ElementClock + 0.6f, b);
        float lat = b[n / 2].Lat;
        g.DebugPlace(pid, m.RelToStart(e.Smid - 15f), lat, 25f);
        var frames = new List<RallyCritKnock[]?>();
        int seq = 0;
        for (int t = 0; t < ticksAfter; t++)
        {
            g.Tick(new Dictionary<int, PlayerInput> { [pid] = new PlayerInput(0, 0, Buttons.A, 0, 0, 0, ++seq) });
            frames.Add(((RallyFrame)g.Snapshot()).Cr);
        }
        return (frames, g, e);
    }

    [Theory]
    [InlineData(RallyElementKind.PenguinParade)]
    [InlineData(RallyElementKind.ToySoldiers)]
    [InlineData(RallyElementKind.ReindeerCrossing)]
    public void A_kart_knocks_the_beings_it_hits_and_they_walk_back_onto_their_route(RallyElementKind kind)
    {
        var (frames, g, e) = DriveInto(kind);
        var knocked = frames.Where(f => f is not null).SelectMany(f => f!).ToList();
        Assert.NotEmpty(knocked);
        float far = knocked.Max(k => MathF.Sqrt(k.Dx * k.Dx + k.Dz * k.Dz)), high = knocked.Max(k => k.Dy);
        int beings = knocked.Select(k => k.B).Distinct().Count();
        log.WriteLine($"{kind}: {beings} beings knocked, thrown up to {far:F1} m, {high:F2} m high, first {frames.FindIndex(f => f is not null) / 60f:F2} s, calm after {frames.FindLastIndex(f => f is not null) / 60f:F2} s");
        // every being is calm (back on its route) before the end
        Assert.Null(frames[^1]);
        for (int b = 0; b < 8 && b < RallyCritters.BeingCount(e.Critter!); b++) Assert.True(g.DebugKnock(e, b).Since < 0f);
    }

    [Fact]
    public void Knocks_scale_with_mass_a_penguin_flies_further_than_a_reindeer()
    {
        float Far(RallyElementKind k) => DriveInto(k).Frames.Where(f => f is not null).SelectMany(f => f!).Max(x => MathF.Sqrt(x.Dx * x.Dx + x.Dz * x.Dz));
        float penguin = Far(RallyElementKind.PenguinParade), reindeer = Far(RallyElementKind.ReindeerCrossing);
        log.WriteLine($"penguin {penguin:F1} m, reindeer {reindeer:F1} m");
        Assert.True(penguin > reindeer * 1.8f, $"penguin {penguin:F1} m vs reindeer {reindeer:F1} m");
        Assert.InRange(reindeer, 0.3f, 8f);
    }

    [Fact]
    public void Pushes_are_deterministic()
    {
        var a = DriveInto(RallyElementKind.ToySoldiers).Frames;
        var b = DriveInto(RallyElementKind.ToySoldiers).Frames;
        Assert.Equal(a.Count, b.Count);
        for (int i = 0; i < a.Count; i++)
        {
            Assert.Equal(a[i] is null, b[i] is null);
            if (a[i] is null) continue;
            Assert.Equal(a[i]!, b[i]!);
        }
    }

    /// <summary>Over a whole race of bots with items (karts, items in play and knocked beings all pushing), no knocked being ever lies beyond the
    /// ground it may stand on (the verge's end or its queue across the road, 14 m along it) or below the ground, and each is calm again within
    /// a few seconds of its last knock.</summary>
    [Theory]
    [InlineData(false, 12)]
    [InlineData(true, 12)]
    [InlineData(false, 36)]
    [InlineData(true, 36)]
    public void Knocked_beings_stay_on_their_ground_and_always_recover(bool mirrored, int bots)
    {
        var g = new JingleRally { Options = new RallyOptions { Track = mirrored ? Santa.Mirrored() : Santa, Laps = 1, FinishCountdownSeconds = 60f, LastKartSeconds = 60f, Santa = false } };
        var players = MinigameSimTests.MakePlayers(bots);
        g.Start(players, 9, false);
        var m = g.Model;
        var crit = m.Pieces.SelectMany(p => p.Elements).Where(e => e.Critter is not null).ToDictionary(e => (m.Pieces.ToList().IndexOf(m.Pieces.First(p => p.Elements.Contains(e))), e.Index));
        var rngs = players.ToDictionary(p => p.PlayerId, p => new Random(p.PlayerId * 7 + 1));
        var inputs = new Dictionary<int, PlayerInput>();
        var since = new Dictionary<(int, int, int), int>();
        int knocks = 0, worstStay = 0, worstRun = 0;
        string worstStayWhat = "", worstRunWhat = "";
        // what a being off its route has around it: its critter, slot, knock, and the karts within 30 m (for the failure message)
        string What(RallyCritter c, RallyCritKnock k, int run) => $"{c.Kind} being {k.B} (run {run / 60f:F1} s, {k.S:F1} s since its knock, off by ({k.Dx:F1}, {k.Dz:F1}) m, " +
            $"{(k.Bk == 1 ? "walking back" : "reacting")}) at t {g.ElementClock:F1} s; karts within 30 m: " +
            string.Join(", ", players.Select(p => g.GetKart(p.PlayerId)).Where(x => (x.X - c.Ox) * (x.X - c.Ox) + (x.Z - c.Oz) * (x.Z - c.Oz) < 900f)
                .Select(x => $"{x.PlayerId} lat {x.D:F1} v {x.Speed:F1} {x.State}"));
        Span<CritterBeing> bs = stackalloc CritterBeing[16];
        for (int t = 0; t < 60 * 240 && !g.IsFinished; t++)
        {
            foreach (var p in players) inputs[p.PlayerId] = g.BotInput(p.PlayerId, rngs[p.PlayerId], BotSkill.Easy);
            g.Tick(inputs);
            var f = (RallyFrame)g.Snapshot();
            var now = new HashSet<(int, int, int)>();
            foreach (var k in f.Cr ?? [])
            {
                var e = crit[(k.P, k.E)]; var c = e.Critter!;
                var key = (k.P, k.E, k.B);
                now.Add(key);
                if (!since.ContainsKey(key)) { since[key] = t; knocks++; }
                // seconds since its last knock (a being knocked again and again by the field is not stuck), and the whole run of knocks
                if ((int)(k.S * 60f) > worstStay) { worstStay = (int)(k.S * 60f); worstStayWhat = What(c, k, t - since[key]); }
                if (t - since[key] > worstRun) { worstRun = t - since[key]; if (worstRun % 30 == 0 || worstRun > 60 * 25) worstRunWhat = What(c, k, worstRun); }
                Assert.True(k.Dy >= 0f, $"under the ground: {k}");
                if (k.B >= RallyCritters.BeingCount(c) || c.Kind == RallyElementKind.PendulumGate) continue;
                int n = RallyCritters.Beings(c, g.ElementClock, bs);
                if (k.B >= n) continue;
                float x = bs[k.B].X + k.Dx - c.Ox, z = bs[k.B].Z + k.Dz - c.Oz;
                float lat = x * c.Nx + z * c.Nz, along = x * c.Tx + z * c.Tz;
                Assert.True(MathF.Abs(lat) <= g.DebugKnockLimit(e) + 0.05f, $"{c.Kind} being {k.B} {lat:F1} m across, limit {g.DebugKnockLimit(e):F1}");
                Assert.True(MathF.Abs(along) <= 14.05f + MathF.Abs(bs[k.B].Along), $"{c.Kind} being {k.B} {along:F1} m along");
            }
            foreach (var key in since.Keys.Where(x => !now.Contains(x)).ToList()) since.Remove(key);
        }
        log.WriteLine($"{(mirrored ? "mirrored" : "track")}, {bots} bots: {knocks} knocks, longest off its route after a knock {worstStay / 60f:F1} s, longest run of knocks {worstRun / 60f:F1} s");
        Assert.True(knocks > 0, "the field knocks some critters");
        log.WriteLine($"  longest after a knock: {worstStayWhat}");
        log.WriteLine($"  longest run: {worstRunWhat}");
        Assert.True(worstStay < 60 * 10, $"a being stayed off its route {worstStay / 60f:F1} s after its last knock: {worstStayWhat}");
        // knocked again and again by the field it may stay off its route longer, but not for ever
        Assert.True(worstRun < 60 * 30, $"a being stayed off its route {worstRun / 60f:F1} s: {worstRunWhat}");
    }
}
