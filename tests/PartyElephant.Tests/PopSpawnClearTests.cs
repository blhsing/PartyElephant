using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>Jingle Pop placements keep clear of every collider (starts, carries back after a fall, gremlins at the rim), a kart or gremlin found
/// inside a solid is pushed out (JinglePop.FreeEmbedded), and a gremlin stalled head-on against the carousel tree turns round (GremlinStall).
/// The user's report: "my gremlin was spawned in the tree trunk in the middle, unable to move".</summary>
public class PopSpawnClearTests(ITestOutputHelper output)
{
    private readonly ITestOutputHelper _out = output;

    /// <summary>Every player-count band of the arena (core 1-8, middle 9-20, full 21-36) and its edges.</summary>
    public static readonly TheoryData<int> Counts = new() { 1, 2, 4, 8, 9, 12, 20, 21, 28, 36 };

    /// <summary>The shortfall (m, 0 = clear) of a kart or gremlin centred at (x, z) on ground <paramref name="y"/> from keeping <paramref name="clear"/>
    /// off every solid (at its pose now; gate leaves left out: they open and shut) and every scenery item that stops it (PopScenery.Blocked).</summary>
    private static string? Blocker(JinglePop g, float x, float z, float y, float clear)
    {
        var m = g.Model;
        foreach (var s in m.Solids)
        {
            if (s.Gate != "" || y + PopScenery.KartTop < s.Y0 || y > s.Y1) continue;
            var (px, pz, ph) = m.SolidPose(s, g.TickNo / 60f);
            if (PopGeom.Contains(s with { X = px, Z = pz, Heading = ph }, x, z, clear)) return "solid " + s.Id;
        }
        return m.Scenery.Blocked(x, z, y, clear) ? "scenery" : null;
    }

    private static List<MinigamePlayer> Players(int n) => MinigameSimTests.MakePlayers(n);

    [Theory]
    [MemberData(nameof(Counts))]
    public void Starts_carries_and_gremlins_keep_clear_of_every_collider(int n)
    {
        // a short match: the closing zone comes in early, so the gremlin ring shrinks while the test runs
        const float tol = 0.1f;
        int checks = 0, bad = 0;
        for (int seed = 1; seed <= 3; seed++)
        {
            var g = new JinglePop { Options = new PopOptions { TimeLimitSeconds = 50 } };
            var players = Players(n);
            g.Start(players, seed, false);
            foreach (var p in players)
            {
                var k = g.GetKart(p.PlayerId);
                var why = Blocker(g, k.X, k.Z, k.Y, JinglePop.SpawnClear - tol);
                checks++;
                if (why != null) { bad++; _out.WriteLine($"n {n} seed {seed}: start of {p.PlayerId} at ({k.X:F2}, {k.Z:F2}) is against {why}"); }
            }
            var rng = players.ToDictionary(p => p.PlayerId, p => new Random(seed * 131 + p.PlayerId));
            var inp = new Dictionary<int, PlayerInput>();
            int next = 0;
            for (int t = 0; t < 60 * 45 && !g.IsFinished; t++)
            {
                foreach (var p in players) inp[p.PlayerId] = g.BotInput(p.PlayerId, rng[p.PlayerId], BotSkill.Hard);
                g.Tick(inp);
                var f = (PopFrame)g.Snapshot();
                foreach (var e in f.Ev)
                {
                    if (e.T != f.T || e.K is not ("respawn" or "gremlin" or "gremlinBack")) continue;
                    var k = g.GetKart(e.P);
                    float clear = (e.K == "respawn" ? JinglePop.KartRadius : JinglePop.GremlinRadius) + JinglePop.SpawnMargin - tol;
                    var why = Blocker(g, k.X, k.Z, k.Y, clear);
                    checks++;
                    if (why != null) { bad++; _out.WriteLine($"n {n} seed {seed} t {t}: {e.K} of {e.P} at ({k.X:F2}, {k.Z:F2}) is against {why}"); }
                }
                // and a gremlin respawn for one player every 0.4 s (every slot, every tick of the zone's stages)
                if (t % 24 == 0)
                {
                    var p = players[next++ % n];
                    if (g.GetKart(p.PlayerId).State is "falling" or "carried" or "gone") continue;
                    g.DebugRespawnGremlin(p.PlayerId);
                    var k = g.GetKart(p.PlayerId);
                    var why = Blocker(g, k.X, k.Z, k.Y, JinglePop.GremlinRadius + JinglePop.SpawnMargin - tol);
                    checks++;
                    if (why != null) { bad++; _out.WriteLine($"n {n} seed {seed} t {t}: respawned gremlin {p.PlayerId} at ({k.X:F2}, {k.Z:F2}) is against {why}"); }
                }
            }
        }
        _out.WriteLine($"{n} players: {checks} placements checked, {bad} against a collider");
        Assert.True(checks > 3 * n);
        Assert.Equal(0, bad);
    }

    [Fact]
    public void A_ring_covered_by_solids_sends_starts_and_gremlins_to_the_nearest_clear_spot()
    {
        // discs all round the start ring (29 m) and the gremlin ring (28 m): neither sliding along the ring nor walking round it finds room
        var globe = PopArenas.Get(null);
        var walls = Enumerable.Range(0, 40).Select(i =>
        {
            float a = MathF.Tau * i / 40f;
            return new PopSolid { Id = "block" + i, Shape = "disc", X = MathF.Sin(a) * 29f, Z = -MathF.Cos(a) * 29f, R = 3f, Y0 = 0f, Y1 = 3f };
        });
        var arena = globe with { Solids = [.. globe.Solids, .. walls] };
        var g = new JinglePop { Options = new PopOptions { Arena = arena, StartGraceSeconds = 0 } };
        var players = Players(6);
        g.Start(players, 4, false);
        foreach (var p in players)
        {
            var k = g.GetKart(p.PlayerId);
            float r = MathF.Sqrt(k.X * k.X + k.Z * k.Z);
            _out.WriteLine($"start {p.PlayerId}: ({k.X:F2}, {k.Z:F2}) r {r:F2}");
            Assert.Null(Blocker(g, k.X, k.Z, k.Y, JinglePop.SpawnClear - 0.05f));
            Assert.InRange(r, 20f, 26f);       // just inside the covered ring, not somewhere far
        }
        foreach (var p in players)
        {
            g.DebugRespawnGremlin(p.PlayerId);
            var k = g.GetKart(p.PlayerId);
            _out.WriteLine($"gremlin {p.PlayerId}: ({k.X:F2}, {k.Z:F2}) r {MathF.Sqrt(k.X * k.X + k.Z * k.Z):F2}");
            Assert.Null(Blocker(g, k.X, k.Z, k.Y, JinglePop.GremlinRadius + JinglePop.SpawnMargin - 0.05f));
            Assert.Equal(0f, g.DebugSolidDepth(p.PlayerId));
        }
    }

    public static readonly TheoryData<string, int, float, float> Embedded = new()
    {
        { "kart in the tree trunk", 4, 0.3f, 0.2f },
        { "kart at the tree's centre", 4, 0f, 0f },
        { "gremlin in the tree trunk", 4, -0.4f, 0.6f },
        { "gremlin at the tree's centre", 4, 0f, 0f },
        { "kart in a maze wall", 12, -14f, 40.2f },
        { "gremlin in a maze wall", 12, 14f, 39.9f },
    };

    [Theory]
    [MemberData(nameof(Embedded))]
    public void A_kart_or_gremlin_inside_a_solid_is_pushed_out_to_the_nearest_free_spot(string what, int n, float x, float z)
    {
        var g = new JinglePop { Options = new PopOptions { StartGraceSeconds = 0 } };
        var players = Players(n);
        g.Start(players, 5, false);
        for (int i = 1; i < n; i++) g.DebugPlace(players[i].PlayerId, -24f + 4f * (i % 12), 22f + 4f * (i / 12), 0f);
        int id = players[0].PlayerId;
        bool grem = what.StartsWith("gremlin");
        if (grem) g.DebugMakeGremlin(id, x, z);
        g.DebugPlace(id, x, z, 0.7f);
        Assert.True(g.DebugSolidDepth(id) > JinglePop.EmbedDepth, $"{what}: not inside to begin with");
        // the net alone (the contact solve frees most of these by itself: the net is for whatever it leaves)
        g.DebugFreeEmbedded();
        var k = g.GetKart(id);
        float moved = MathF.Sqrt((k.X - x) * (k.X - x) + (k.Z - z) * (k.Z - z));
        _out.WriteLine($"{what}: the net put it at ({k.X:F2}, {k.Z:F2}), moved {moved:F2} m, left inside {g.DebugSolidDepth(id) * 100:F1} cm");
        Assert.True(g.DebugSolidDepth(id) < 0.02f, $"{what}: still inside by {g.DebugSolidDepth(id):F2} m");
        Assert.True(moved < 4f, $"{what}: moved {moved:F2} m, not the nearest free spot");
        // and in the game: placed back inside, one tick frees it
        g.DebugPlace(id, x, z, 0.7f);
        g.Tick(new Dictionary<int, PlayerInput>());
        k = g.GetKart(id);
        Assert.True(g.DebugSolidDepth(id) < 0.02f, $"{what}: still inside by {g.DebugSolidDepth(id):F2} m after a tick");
        // and it stays out (a gremlin drives away on its gas)
        var inp = new Dictionary<int, PlayerInput>(); int seq = 0;
        for (int t = 0; t < 120; t++) { inp[id] = new PlayerInput(0.3f, 0, grem ? Buttons.A : Buttons.None, 0, 0, 0, ++seq); g.Tick(inp); Assert.True(g.DebugSolidDepth(id) < 0.02f); }
        k = g.GetKart(id);
        if (grem) Assert.True(k.Speed > 3f, $"{what}: stuck at {k.Speed:F2} m/s");
    }

    [Fact]
    public void A_gremlin_stalled_head_on_against_the_carousel_tree_turns_round_and_drives_off()
    {
        // what the user saw: a gremlin facing the trunk, on the gas, at a standstill: it could not turn (no speed) nor back off (no brake), and the
        // carousel turned it about the tree with it, still facing the trunk
        foreach (float steer in new[] { 0f, 1f, -0.6f })
        {
            var g = new JinglePop { Options = new PopOptions { StartGraceSeconds = 0 } };
            var players = Players(4);
            g.Start(players, 3, false);
            for (int i = 1; i < 4; i++) g.DebugPlace(players[i].PlayerId, -20f + 10f * i, 25f, 0f);
            int id = players[0].PlayerId;
            g.DebugMakeGremlin(id, 0f, -2.35f);
            g.DebugPlace(id, 0f, -2.35f, MathF.PI);          // touching the trunk (1.8 m + 0.5 m), facing it
            var inp = new Dictionary<int, PlayerInput>(); int seq = 0;
            float far = 0f, path = 0f, late = 0f, px = 0f, pz = -2.35f;
            for (int t = 0; t < 60 * 4; t++)
            {
                inp[id] = new PlayerInput(steer, 0, Buttons.A, 0, 0, 0, ++seq);
                g.Tick(inp);
                var k = g.GetKart(id);
                far = MathF.Max(far, MathF.Sqrt(k.X * k.X + k.Z * k.Z));
                float step = MathF.Sqrt((k.X - px) * (k.X - px) + (k.Z - pz) * (k.Z - pz)); px = k.X; pz = k.Z;
                path += step; if (t >= 60 * 3) late += step;
            }
            _out.WriteLine($"steer {steer}: farthest from the tree {far:F1} m, drove {path:F0} m, {late:F1} m in the last second");
            // (straight on it runs to the glass and turns round there too; on full lock it circles on the carousel: free, not far)
            Assert.True(far > 4f && (path > 25f || late > 6f), $"steer {steer}: still at the tree ({far:F1} m, {late:F1} m in the last second)");
        }
    }

    [Theory]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(12)]
    public void A_gremlin_back_at_the_rim_drives_off_clear_of_the_carousel(int n)
    {
        // it comes back facing a lane past the carousel: on the gas and not steering it never runs into the tree or a pole
        int stalls = 0;
        for (int r = 0; r < 24; r++)
        {
            var g = new JinglePop { Options = new PopOptions { StartGraceSeconds = 0 } };
            var players = Players(n);
            g.Start(players, 11 + r, false);
            int id = players[r % n].PlayerId;
            for (int t = 0; t < r * 7; t++) g.Tick(new Dictionary<int, PlayerInput>());
            g.DebugRespawnGremlin(id);
            var inp = new Dictionary<int, PlayerInput>(); int seq = 0;
            float closest = 99f;
            for (int t = 0; t < 60 * 3 && g.GetKart(id).State == "gremlin"; t++)
            {
                inp[id] = new PlayerInput(0f, 0, Buttons.A, 0, 0, 0, ++seq);
                g.Tick(inp);
                var k = g.GetKart(id);
                closest = MathF.Min(closest, MathF.Sqrt(k.X * k.X + k.Z * k.Z));
            }
            if (closest < 2.6f) { stalls++; _out.WriteLine($"respawn {r}: came within {closest:F2} m of the tree's centre"); }
        }
        Assert.Equal(0, stalls);
    }
}
