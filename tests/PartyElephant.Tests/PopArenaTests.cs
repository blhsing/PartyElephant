using PartyElephant.Core.Minigames;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>Jingle Pop arena data: loader, validator, ground queries (docs/POP_ARENA.md).</summary>
public class PopArenaTests
{
    private readonly ITestOutputHelper _out;
    public PopArenaTests(ITestOutputHelper o) => _out = o;

    [Fact]
    public void Snow_globe_is_valid()
    {
        var a = System.Text.Json.JsonSerializer.Deserialize<PopArena>(PopArenas.GlobeJson(), PopArenaLoader.ReadOptions)!;
        var errs = PopArenaValidator.Validate(a);
        foreach (var e in errs) _out.WriteLine(e);
        Assert.Empty(errs);
    }
    private static PopArena Globe() => PopArenaLoader.Load(PopArenas.Read("PartyElephant.Core.Pop.snow_globe.json"));

    [Fact]
    public void The_loader_round_trips_and_rejects_unknown_fields()
    {
        var a = Globe();
        var b = PopArenaLoader.Load(PopArenaLoader.ToJson(a));
        Assert.Equal(a.Floors.Length, b.Floors.Length);
        Assert.Equal(a.Elements.Length, b.Elements.Length);
        Assert.False(PopArenaLoader.TryLoad("{\"id\":\"x\",\"bogus\":1}", out _, out var errs));
        Assert.NotEmpty(errs);
    }

    [Fact]
    public void The_globe_has_three_levels_and_a_rich_set_of_traps()
    {
        var a = Globe();
        var ys = a.Floors.Select(f => f.Y).Concat(a.Ramps.Select(r => r.Y1)).Concat(a.Spirals.Select(s => s.Y1)).ToList();
        Assert.True(ys.Max() - ys.Min() >= 8f);
        var kinds = a.Elements.Select(e => e.Kind).ToHashSet();
        foreach (var k in new[] { "spinBlade", "swingArm", "trapdoor", "conveyor", "rotatingDisc", "snowballCannon", "icicle", "train", "giftBox", "launchPad", "drum", "icePlate", "boostStrip", "slowStrip", "press", "switchPlate" })
            Assert.Contains(k, kinds);
        Assert.NotEmpty(a.Spirals);
        Assert.Contains(a.Floors, f => f.LiftPeriod > 0);
        Assert.NotEmpty(a.Landmarks);
        Assert.NotEmpty(a.Dressing);
    }

    private static void Rejects(Func<PopArena, PopArena> edit, string fragment)
    {
        var errs = PopArenaValidator.Validate(edit(Globe()));
        Assert.Contains(errs, e => e.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void The_validator_rejects_a_missing_material_hint() =>
        Rejects(a => a with { Floors = [a.Floors[0] with { Material = "" }, .. a.Floors.Skip(1)] }, "material");

    [Fact]
    public void The_validator_rejects_guard_rail_looking_solids() =>
        Rejects(a => a with { Solids = [.. a.Solids, a.Solids[0] with { Id = "guardRailNorth", Note = "a steel guardrail" }] }, "guard");

    [Fact]
    public void The_validator_rejects_a_wall_long_enough_to_enclose_the_arena() =>
        Rejects(a => a with { Solids = [.. a.Solids, a.Solids.First(s => s.Shape == "rect") with { Id = "bigWall", Hx = 40f, Hz = 1f }] }, "no wall");

    [Fact]
    public void The_validator_rejects_a_too_steep_ramp() =>
        Rejects(a => a with { Ramps = [a.Ramps[0] with { Y1 = a.Ramps[0].Y0 + 20f }, .. a.Ramps.Skip(1)] }, "steeper");

    [Fact]
    public void The_validator_rejects_duplicate_ids() =>
        Rejects(a => a with { Floors = [.. a.Floors, a.Floors[0]] }, "duplicate");

    [Fact]
    public void The_validator_rejects_a_floor_nobody_can_reach()
    {
        Rejects(a => a with { Floors = [.. a.Floors, a.Floors[0] with { Id = "island", X = 60f, Z = 60f, R = 6f, Y = 5f, Reach = "ramp", MinPlayers = 1 }] }, "reach");
    }

    [Fact]
    public void The_validator_rejects_closings_that_do_not_shrink()
    {
        Rejects(a => a with { Closings = [new PopClosing { R = 20f, At = 0.4f, Warn = 8f }, new PopClosing { R = 30f, At = 0.6f, Warn = 8f }] }, "not smaller");
    }

    [Fact]
    public void The_model_is_baked_per_player_count_and_the_big_rings_need_the_players()
    {
        var a = Globe();
        var m1 = new PopArenaModel(a, 1); var m36 = new PopArenaModel(a, 36); var m12 = new PopArenaModel(a, 12);
        Assert.True(m1.Radius < m12.Radius && m12.Radius < m36.Radius);
        Assert.True(m36.Floors.Length >= m1.Floors.Length);
        Assert.Same(PopArenas.Model(a, 12), PopArenas.Model(a, 12));
        Assert.True(m36.GroundAt(0, 0, 50, null).Has);
        Assert.False(m36.GroundAt(m36.Radius + 30, 0, 50, null).Has);
    }

    [Fact]
    public void Swing_arms_swing_and_trapdoors_open()
    {
        var m = new PopArenaModel(Globe(), 36);
        foreach (var arm in m.Elements.Where(e => e.Kind == "swingArm"))
        {
            var r = arm.Rt; float lo = float.MaxValue, hi = float.MinValue;
            for (float t = 0; t < 20; t += 0.05f) { float a = r.ArmAngle(t); lo = MathF.Min(lo, a); hi = MathF.Max(hi, a); }
            Assert.True(hi - lo < MathF.PI, $"{arm.Data.Id} turns full circles");
            Assert.True(hi - lo > 0.3f, $"{arm.Data.Id} does not move");
        }
        foreach (var trap in m.Elements.Where(e => e.Kind == "trapdoor"))
        {
            int open = 0, n = 0;
            for (float t = 0; t < 30; t += 0.05f, n++) if (trap.Rt.TrapOpen(t)) open++;
            Assert.InRange(open / (float)n, 0.1f, 0.7f);
        }
    }
    [Fact]
    public void Every_raised_area_of_the_globe_rests_on_terrain_rock_ice_a_bridge_a_stack_or_a_cable()
    {
        var a = Globe();
        foreach (var f in a.Floors.Where(f => f.Y > 0.5f || f.LiftY > 0.5f)) Assert.Contains(f.Support, PopArenaValidator.Supports);
        foreach (var r in a.Ramps) Assert.Contains(r.Support, PopArenaValidator.Supports);
        foreach (var s in a.Spirals) Assert.Contains(s.Support, PopArenaValidator.Supports);
        Assert.True(a.Floors.Count(f => f.Support == "bridge") <= 2);
    }

    [Fact]
    public void The_validator_rejects_a_raised_floor_without_support_and_pillar_supported_ground() =>
        Rejects(a => a with { Floors = [.. a.Floors.Where(f => f.Id != "hillPlateau"), a.Floors.First(f => f.Id == "hillPlateau") with { Support = "" }] }, "support");

    [Fact]
    public void The_validator_rejects_pillars_and_lamp_posts()
    {
        Rejects(a => a with { Floors = [.. a.Floors, a.Floors.First(f => f.Id == "hillPlateau") with { Id = "deck2", Note = "rests on concrete pillars" }] }, "pillars");
        Rejects(a => a with { Dressing = [.. a.Dressing, new PopDressing { Kind = "lampPosts", On = "middleFloor", Material = "castIronLamp" }] }, "lamp posts");
    }
}
