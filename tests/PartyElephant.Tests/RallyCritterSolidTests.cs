using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>No critter is a ghost: a kart driven at full speed into each one is stopped, thrown back or turned aside, or it knocks the being
/// flat (the only way past). The user's report: "is the huge snowman on the track solid? I think I just saw a kart driving through it": the
/// SnowmanRoller's snowman had no body (only its ball did). The critters' fixed parts (the gate posts, the yeti's boulder, the elf's present
/// pile) are colliders (RallyObstacles.CritterFixtures), and the validator's rule 28 finds none missing on both tracks and their mirrors.</summary>
public class RallyCritterSolidTests(ITestOutputHelper log)
{
    private static RallyTrack Santa => RallyTracks.Get(RallyTracks.DefaultId);

    /// <summary>A kart at 25 m/s aimed at a spot <paramref name="lat"/> m across the road at the critter, 16 m before it; every tick the distance from
    /// its centre to <paramref name="target"/> (the critter's body where it is now) is measured.</summary>
    private (float MinGap, float SpeedAfter, float Since, float Moved) DriveAt(RallyElementKind kind, Func<RallyCritter, float> lat, Func<JingleRally, RallyElementRt, (float X, float Z, float R)> target, int slot = 0)
    {
        var g = new JingleRally { Options = new RallyOptions { Track = Santa, NoObstacles = false, Santa = false, Items = false, NoTalents = true, NoLooseProps = true } };
        var players = MinigameSimTests.MakePlayers(1);
        int pid = players[0].PlayerId;
        g.Start(players, 3, true);
        g.DebugGhost(pid, 0);
        var m = g.Model;
        var e = m.Pieces.SelectMany(p => p.Elements).First(x => x.Kind == kind && x.Critter is not null);
        var c = e.Critter!;
        g.DebugPlace(pid, m.RelToStart(e.Smid - 16f), lat(c), 25f);
        float minGap = 99f, since = -1f, moved = 0f, speedAfter = 25f;
        int seq = 0;
        for (int t = 0; t < 90; t++)
        {
            g.Tick(new Dictionary<int, PlayerInput> { [pid] = new PlayerInput(0, 0, Buttons.A, 0, 0, 0, ++seq) });
            var k = g.GetKart(pid);
            var (x, z, r) = target(g, e);
            float gap = MathF.Sqrt((k.X - x) * (k.X - x) + (k.Z - z) * (k.Z - z)) - r - JingleRally.KartRadius;
            minGap = MathF.Min(minGap, gap);
            var kn = g.DebugKnock(e, slot);
            if (kn.Since >= 0f) { since = MathF.Max(since, kn.Since); moved = MathF.Max(moved, MathF.Sqrt(kn.Dx * kn.Dx + kn.Dz * kn.Dz)); }
            // the kart's speed along the road once it is level with the critter (past it means it got through)
            float along = (k.X - c.Ox) * c.Tx + (k.Z - c.Oz) * c.Tz;
            if (along > -1f && speedAfter == 25f) speedAfter = k.Forward;
        }
        return (minGap, speedAfter, since, moved);
    }

    private static (float, float, float) Being(JingleRally g, RallyElementRt e, int slot, float r)
    {
        var c = e.Critter!;
        Span<CritterBeing> b = stackalloc CritterBeing[16];
        int n = RallyCritters.Beings(c, g.ElementClock, b);
        var kn = g.DebugKnock(e, slot);
        var be = b[Math.Min(slot, n - 1)];
        return (be.X + kn.Dx, be.Z + kn.Dz, r);
    }

    [Fact]
    public void A_kart_driving_into_the_snowman_is_thrown_back_and_knocks_its_head_off()
    {
        var (gap, speed, since, moved) = DriveAt(RallyElementKind.SnowmanRoller, c => c.Side * (c.Half + RallyCritters.SnowmanOut), (g, e) => Being(g, e, 0, JingleRally.PhysOf(e.Kind).Radius));
        log.WriteLine($"snowman: closest {gap:F2} m (negative = overlap), speed level with it {speed:F1} m/s, reaction {since:F2} s, moved {moved:F2} m");
        // never through it: the kart is stopped and thrown back, or (a glancing line) turned round it at a fraction of its speed
        Assert.True(gap > -0.35f, $"the kart drove {-gap:F2} m into the snowman");
        Assert.True(speed < 18f, $"the kart kept {speed:F1} m/s of its 25 m/s past the snowman");
        Assert.True(since >= 0f, "a hard hit sets off the snowman's hit reaction");
        Assert.InRange(moved, 0.05f, 2f);                     // it barely moves: far heavier than a kart
    }

    [Theory]
    [InlineData(RallyElementKind.ElfThrower)]
    [InlineData(RallyElementKind.Yeti)]
    public void The_other_roadside_critters_are_solid(RallyElementKind kind)
    {
        float Out(RallyElementKind k) => k == RallyElementKind.ElfThrower ? RallyCritters.ElfOut : RallyCritters.YetiOut;
        var (gap, speed, since, moved) = DriveAt(kind, c => c.Side * (c.Half + Out(kind)), (g, e) => Being(g, e, 0, JingleRally.PhysOf(e.Kind).Radius));
        log.WriteLine($"{kind}: closest {gap:F2} m, speed level with it {speed:F1} m/s, knocked {since:F2} s, moved {moved:F2} m");
        // the elf is bowled flat (a light being: the way past it is to knock it over); the yeti on its boulder is not reached at all
        if (kind == RallyElementKind.ElfThrower) Assert.True(since >= 0f && moved > 0.5f || gap > -0.35f, "the kart passed through the elf");
        else Assert.True(gap > -0.35f, $"the kart drove {-gap:F2} m into the yeti");
    }

    [Fact]
    public void The_gate_posts_are_solid()
    {
        var (gap, speed, _, _) = DriveAt(RallyElementKind.PendulumGate, c => c.Half + RallyCritters.GatePostOut, (g, e) =>
        {
            var c = e.Critter!; var (x, z) = c.World(c.Half + RallyCritters.GatePostOut, 0f); return (x, z, 0.45f);
        });
        log.WriteLine($"gate post: closest {gap:F2} m, speed level with it {speed:F1} m/s");
        Assert.True(gap > -0.3f, $"the kart drove {-gap:F2} m into a gate post");
    }

    [Theory]
    [InlineData(RallyElementKind.ReindeerCrossing)]
    [InlineData(RallyElementKind.PenguinParade)]
    [InlineData(RallyElementKind.ToySoldiers)]
    public void A_herd_being_in_the_way_is_hit_or_knocked_never_passed_through(RallyElementKind kind)
    {
        // a being standing on the road in its crossing: the kart is spun or slowed by the hit and the being thrown aside
        var g = new JingleRally { Options = new RallyOptions { Track = Santa, Santa = false, Items = false, NoTalents = true, NoLooseProps = true } };
        var players = MinigameSimTests.MakePlayers(1);
        int pid = players[0].PlayerId;
        g.Start(players, 3, true);
        g.DebugGhost(pid, 0);
        var m = g.Model;
        var e = m.Pieces.SelectMany(p => p.Elements).First(x => x.Kind == kind && x.Critter is not null);
        var c = e.Critter!;
        var idle = new Dictionary<int, PlayerInput> { [pid] = PlayerInput.Idle };
        float cross = RallyCritters.CrossTime(c);
        for (int i = 0; i < 3600; i++) { int ph = RallyCritters.Phase(c, g.ElementClock + 0.6f, out float into); if (ph == 2 && into > cross * 0.35f && into < cross * 0.4f) break; g.Tick(idle); }
        Span<CritterBeing> b = stackalloc CritterBeing[16];
        int n = RallyCritters.Beings(c, g.ElementClock + 0.6f, b);
        int slot = n / 2;
        g.DebugPlace(pid, m.RelToStart(e.Smid - 15f), b[slot].Lat, 25f);
        float minGap = 99f, since = -1f;
        int seq = 0;
        var r = JingleRally.PhysOf(kind).Radius;
        for (int t = 0; t < 70; t++)
        {
            g.Tick(new Dictionary<int, PlayerInput> { [pid] = new PlayerInput(0, 0, Buttons.A, 0, 0, 0, ++seq) });
            var k = g.GetKart(pid);
            var (x, z, _) = Being(g, e, slot, r);
            var kn = g.DebugKnock(e, slot);
            if (kn.Since >= 0f) since = MathF.Max(since, kn.Since);
            if (kn.Since < 0f) minGap = MathF.Min(minGap, MathF.Sqrt((k.X - x) * (k.X - x) + (k.Z - z) * (k.Z - z)) - r - JingleRally.KartRadius);
        }
        log.WriteLine($"{kind}: knocked {since:F2} s, closest while standing {minGap:F2} m");
        Assert.True(since >= 0f, "the being in the kart's way was hit");
        Assert.True(minGap > -0.35f, $"the kart drove {-minGap:F2} m into a standing {kind}");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_validator_finds_no_ghost_critter_or_prop(bool mirrored)
    {
        var t = mirrored ? Santa.Mirrored() : Santa;
        Assert.Empty(RallyTrackValidator.Validate(t));
        var m = RallyTracks.Model(t, false);
        var fx = RallyObstacles.CritterFixtures(m).ToList();
        log.WriteLine($"{fx.Count} critter fixtures: {string.Join(", ", fx.Select(f => $"{f.Variant}@({f.X:F0},{f.Z:F0}) r {f.R}"))}");
        Assert.Equal(4, fx.Count);                             // two gate posts, the yeti's boulder, the elf's presents
        Assert.Empty(RallyLooseProps.Ghosts(m));
        var toy = RallyTracks.Get(RallyTracks.ToylandId);
        Assert.Empty(RallyTrackValidator.Validate(mirrored ? toy.Mirrored() : toy));
    }
}
