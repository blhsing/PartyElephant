using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>Slopes and ledges in Jingle Pop: a face steeper than <see cref="PopArenaModel.MaxClimbGrade"/> is a wall, a 20 degree ramp is climbed
/// (gravity slows the kart), and a kart driven off a 3 m ledge falls instead of being snapped down.</summary>
public class PopSlopeTests(ITestOutputHelper output)
{
    private readonly ITestOutputHelper _out = output;
    private const float Top = 3f;
    private static readonly float Tan20 = MathF.Tan(20f * MathF.PI / 180f), Tan60 = MathF.Tan(60f * MathF.PI / 180f);

    // a 3 m plateau (x -6..6, z -26..-14) on a flat floor: a 20 degree ramp up its south side, a 60 degree face (a steep ramp) on its east side, a bare drop on its west side
    private static PopArena TestArena() => new()
    {
        Id = "slopeTest",
        Rings = [new PopRing { Id = "core", R = 40f }],
        Rim = new PopRim { Kind = "wall", Height = 8f },
        Floors =
        [
            new PopFloor { Id = "floor", Shape = "disc", R = 40f, Y = 0f },
            new PopFloor { Id = "plateau", Shape = "rect", X = 0f, Z = -20f, Hx = 6f, Hz = 6f, Y = Top, Block = true, Support = "terrain" },
        ],
        Ramps =
        [
            new PopRamp { Id = "ramp20", X = 0f, Z = -14f + Top / Tan20, Heading = 0f, Length = Top / Tan20, Width = 6f, Y0 = 0f, Y1 = Top, Support = "terrain" },
            new PopRamp { Id = "face60", X = 6f + Top / Tan60, Z = -20f, Heading = -MathF.PI / 2f, Length = Top / Tan60, Width = 8f, Y0 = 0f, Y1 = Top, Support = "terrain" },
        ],
    };

    private static (JinglePop G, int Id) Game()
    {
        var g = new JinglePop { Options = new PopOptions { StartGraceSeconds = 0f, Arena = TestArena() } };
        var players = MinigameSimTests.MakePlayers(2);
        g.Start(players, 5, false);
        return (g, players[0].PlayerId);
    }

    private static Dictionary<int, PlayerInput> Inputs(int id, int seq, bool gas) => new()
    {
        [id] = new PlayerInput(0, 0, gas ? Buttons.A : Buttons.None, 0, 0, 0, seq),
        [id + 3] = new PlayerInput(0, 0, Buttons.None, 0, 0, 0, seq),
    };

    [Fact]
    public void A_kart_driven_at_a_steep_face_is_stopped_and_stays_on_the_ground()
    {
        Assert.True(Tan60 > PopArenaModel.MaxClimbGrade);
        var (g, id) = Game();
        g.DebugPlace(id, 20f, -20f, -MathF.PI / 2f, 15f, 0f);   // heading west, straight at the face
        float maxY = 0f, minX = 99f, bounce = 0f;
        for (int t = 1; t <= 3 * 60; t++)
        {
            g.Tick(Inputs(id, t, true));
            var k = g.GetKart(id);
            maxY = MathF.Max(maxY, k.Y); minX = MathF.Min(minX, k.X); bounce = MathF.Max(bounce, k.Vx);
        }
        var e = g.GetKart(id);
        _out.WriteLine($"60 degree face (foot at x {6f + Top / Tan60:F2}): closest x {minX:F2}, highest y {maxY:F2}, bounced back at {bounce:F1} m/s; ends at y {e.Y:F2}, grounded {e.Grounded}");
        Assert.True(maxY < PopArenaModel.StepUp + 0.05f, $"climbed the face to y {maxY}");
        Assert.True(minX > 6f, "never reached the plateau");
        Assert.True(bounce > 1f, "bounced off the face");
        Assert.True(e.Grounded && e.Y < 0.5f, "back on the floor");
    }

    [Fact]
    public void A_kart_drives_up_a_20_degree_ramp_and_gravity_slows_it()
    {
        Assert.True(Tan20 < PopArenaModel.MaxClimbGrade);
        float Coast(float z0, int ticks, out float topY)
        {
            var (g, id) = Game();
            g.DebugPlace(id, 0f, z0, 0f, 12f, 0f);   // heading north
            topY = 0f;
            for (int t = 1; t <= ticks; t++) { g.Tick(Inputs(id, t, false)); topY = MathF.Max(topY, g.GetKart(id).Y); }
            return g.GetKart(id).Speed;
        }
        // coasting 0.5 s up the ramp from its foot against coasting the same time on the flat (heading south, away from it)
        var (gf, idf) = Game(); gf.DebugPlace(idf, 0f, 0f, MathF.PI, 12f, 0f);
        for (int t = 1; t <= 30; t++) gf.Tick(Inputs(idf, t, false));
        float flatSpeed = gf.GetKart(idf).Speed;
        float uphill = Coast(-14f + Top / Tan20 + 0.3f, 30, out float coastY);
        // with the throttle held it reaches the plateau
        var (g2, id2) = Game();
        g2.DebugPlace(id2, 0f, 4f, 0f, 8f, 0f);
        float topY2 = 0f;
        for (int t = 1; t <= 4 * 60; t++) { g2.Tick(Inputs(id2, t, true)); var k = g2.GetKart(id2); topY2 = MathF.Max(topY2, k.Grounded ? k.Y : 0f); }
        _out.WriteLine($"coast 0.5 s from 12 m/s: flat {flatSpeed:F2} m/s, up the ramp {uphill:F2} m/s (to y {coastY:F2}); with the throttle the kart reaches y {topY2:F2}");
        Assert.True(topY2 > Top - 0.05f, "drives up onto the plateau");
        Assert.True(coastY > 1f, "coasts up the ramp");
        Assert.True(uphill < flatSpeed - 1f, "the slope slows it");
    }

    [Fact]
    public void A_kart_driven_off_a_3_m_ledge_falls()
    {
        var (g, id) = Game();
        g.DebugPlace(id, -3f, -20f, -MathF.PI / 2f, 10f, Top);   // on the plateau, heading west to its bare edge at x -6
        int airTicks = 0, landedAt = -1; float prevY = Top, worstStep = 0f, yLeaving = -1f;
        for (int t = 1; t <= 2 * 60; t++)
        {
            g.Tick(Inputs(id, t, true));
            var k = g.GetKart(id);
            if (!k.Grounded) { airTicks++; if (yLeaving < 0f) yLeaving = k.Y; }
            else if (airTicks > 0 && landedAt < 0) landedAt = t;
            worstStep = MathF.Max(worstStep, prevY - k.Y);
            prevY = k.Y;
        }
        var e = g.GetKart(id);
        _out.WriteLine($"off the ledge: {airTicks} ticks in the air (left at y {yLeaving:F2}), landed at tick {landedAt}, largest drop in one tick {worstStep:F2} m; ends at x {e.X:F1} y {e.Y:F2}");
        Assert.True(airTicks >= 20, $"airborne only {airTicks} ticks");   // a 3 m fall takes about 0.45 s at 15 m/s/s
        Assert.True(worstStep < 0.6f, $"snapped down {worstStep} m in one tick");
        Assert.True(landedAt > 0 && e.Grounded && e.Y < 0.3f && e.X < -6f, "lands on the floor below");
    }
}
