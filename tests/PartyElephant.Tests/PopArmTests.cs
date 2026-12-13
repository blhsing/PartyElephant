using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>The arms of the spinning blades and the swinging nutcracker are solid: a kart or a gremlin in their sweep is shoved clear on every pass
/// and never left inside an arm; the hazard penalty still comes once per cooldown (karts only).</summary>
public class PopArmTests(ITestOutputHelper output)
{
    private readonly ITestOutputHelper _out = output;

    private static JinglePop Game(int n)
    {
        var players = MinigameSimTests.MakePlayers(n).Select(p => p with { IsBot = false }).ToList();
        var g = new JinglePop { Options = new PopOptions { StartGraceSeconds = 0f, Cars = new Dictionary<int, string> { [100] = "dasher" } } };
        g.Start(players, 5, false);
        for (int i = 1; i < n; i++) g.DebugGhost(100 + i * 3, int.MaxValue / 2);
        g.DebugGhost(100, 0);
        return g;
    }

    [Fact]
    public void Arm_capsules_match_the_drawn_arms()
    {
        var m = new PopArenaModel(PopArenas.Get("snow-globe"), 21);
        var bodies = new KartContact.Body[8];
        foreach (var e in m.Elements.Where(e => e.Code is PopEl.Blade or PopEl.Arm))
        {
            var r = e.Rt;
            const float t = 1.37f;
            int n = JinglePop.ArmCapsules(r, t, bodies);
            Assert.Equal(Math.Max(1, r.Arms), n);
            for (int a = 0; a < n; a++)
            {
                var b = bodies[a];
                var (ex, ez) = r.ArmEnd(t, a);
                // the inner segment runs from the pivot to the arm's end; the radius is half the drawn thickness
                Assert.Equal(r.CenterX, b.X - b.Fx * b.Il, 3); Assert.Equal(r.CenterZ, b.Z - b.Fz * b.Il, 3);
                Assert.Equal(ex, b.X + b.Fx * b.Il, 3); Assert.Equal(ez, b.Z + b.Fz * b.Il, 3);
                Assert.Equal(MathF.Max(0.5f, r.Thick * 1.4f) * 0.5f, b.R, 4);
                // the velocity of the arm's end is the turning rate times the length, across the arm
                float w = JinglePop.ArmRate(r, t), h = 1e-3f;
                var (ex1, ez1) = r.ArmEnd(t + h, a); var (ex0, ez0) = r.ArmEnd(t - h, a);
                float vx = b.Vx - b.W * (ez - b.Z), vz = b.Vz + b.W * (ex - b.X);
                Assert.Equal((ex1 - ex0) / (2 * h), vx, 1); Assert.Equal((ez1 - ez0) / (2 * h), vz, 1);
                Assert.Equal(w, b.W);
            }
        }
    }

    [Theory]
    [InlineData("bladeA", false)]
    [InlineData("bladeB", false)]
    [InlineData("nutcracker", false)]
    [InlineData("bladeA", true)]
    [InlineData("bladeB", true)]
    [InlineData("nutcracker", true)]
    public void A_kart_or_gremlin_parked_in_the_sweep_is_shoved_clear_on_every_pass_and_never_left_inside(string id, bool gremlin)
    {
        var g = Game(21);
        var m = g.Model;
        var e = m.Elements.Single(x => x.Data.Id == id);
        var r = e.Rt;
        int car = KartPackMeasure.ShapeIndex("dasher");
        if (gremlin) g.DebugMakeGremlin(100, e.X + 30f, e.Z);
        var start = g.GetKart(100);
        float parkX = start.X, parkZ = start.Z;
        // the spot: in the middle of the swing (blades: anywhere on the circle), at 60 % of the arm's length
        float th = r.Heading + r.BaseAngle, rr = r.Length * 0.6f;
        float px = e.X + MathF.Sin(th) * rr, pz = e.Z - MathF.Cos(th) * rr;
        var arms = new KartContact.Body[8];
        KartContact.Body Me(PopKartInfo k) => gremlin ? KartContact.Body.Circle(JinglePop.GremlinRadius, 1f, k.X, k.Z, 0, 0)
                                                      : KartContact.Body.Kart(KartShapes.For(car), 1f, k.X, k.Z, k.Heading, 0, 0, 0);
        float Depth(PopKartInfo k, float t, float inflate = 0f)
        {
            var me = Me(k); me.R += inflate; me.Bound += inflate;
            int n = JinglePop.ArmCapsules(r, t, arms);
            float d = 0f;
            for (int a = 0; a < n; a++) if (KartContact.Manifold(me, arms[a], out _, out _, out float dd, out _, out _)) d = MathF.Max(d, dd);
            return d;
        }
        var idle = new Dictionary<int, PlayerInput> { [100] = new PlayerInput(0, 0, 0, 0, 0, 0, 0) };
        float worst = 0f; int pops = 0, passes = 0, tick = 0;
        for (int pass = 0; pass < 4; pass++)
        {
            // wait (parked away) until the arms are well clear of the spot over the next ticks, then park in the sweep (across the arm, then along it)
            float hd = pass % 2 == 0 ? th + MathF.PI * 0.5f : th;
            g.DebugPlace(100, parkX, parkZ, 0f);
            for (int w = 0; w < 600; w++)
            {
                g.Tick(idle); tick++;
                var probe = new PopKartInfo(100, px, e.Y, pz, hd, 0, 0, 0, 0, true, 3, 0, "drive", false, false, false, false, "", "", 0, 0, 0f);
                float tn = g.ClockSeconds + 1f / SimBase.Hz;
                if (Depth(probe, tn, 1.2f) == 0f && Depth(probe, tn + 0.15f, 0.6f) == 0f) break;
            }
            if (!gremlin) { g.DebugSetBalloons(100, 3); g.DebugInvuln(100, 0); }
            g.DebugPlace(100, px, pz, hd, 0f, e.Y);
            int balloons0 = g.GetKart(100).Balloons;
            float moved = 0f, top = 0f; int tumbles = 0;
            for (int s = 0; s < 4 * SimBase.Hz; s++)
            {
                g.Tick(idle); tick++;
                var k = g.GetKart(100);
                float d = Depth(k, g.ClockSeconds);
                worst = MathF.Max(worst, d);
                Assert.True(d < 0.01f, $"{id} {(gremlin ? "gremlin" : "kart")} inside the arm by {d * 100:F1} cm at pass {pass} tick {s} ({k.X:F2}, {k.Z:F2})");
                moved = MathF.Max(moved, MathF.Sqrt((k.X - px) * (k.X - px) + (k.Z - pz) * (k.Z - pz)));
                top = MathF.Max(top, k.Speed);
                if (!gremlin && g.DebugBody(100).Tumbling) tumbles++;
                if (moved > 1f && Depth(k, g.ClockSeconds, 1.5f) == 0f && s > SimBase.Hz) break;
            }
            Assert.True(moved > 0.5f, $"{id}: shoved on pass {pass} (moved {moved:F2} m)");
            Assert.True(top > 1f, $"{id}: given the arm's speed on pass {pass} (top {top:F1} m/s)");
            if (!gremlin && g.GetKart(100).Balloons < balloons0) pops++;
            passes++;
            _out.WriteLine($"{id} {(gremlin ? "gremlin" : "kart")} pass {pass}: shoved {moved:F2} m, top speed {top:F1} m/s, state {g.GetKart(100).State}, tumbling ticks {tumbles}");
        }
        _out.WriteLine($"{id}: {passes} passes, worst overlap after a tick {worst * 100:F2} cm, {pops} balloons popped");
        Assert.True(worst < 0.01f);
        if (gremlin) Assert.Equal("gremlin", g.GetKart(100).State is "wound" ? "gremlin" : g.GetKart(100).State);
        else Assert.True(pops >= 1, "the hazard penalty still applies");
    }

    [Fact]
    public void A_gremlin_on_the_train_track_is_shoved_aside_and_never_left_inside_a_car()
    {
        var g = Game(21);
        var tr = g.Model.Elements.Single(x => x.Code == PopEl.Train);
        var d = tr.Data;
        float R = d.V("radius", 50f), dir = d.V("omega", 0.16f) >= 0 ? 1f : -1f;
        float a = JinglePop.TrainCarAngles(d, g.ClockSeconds)[0] + dir * 0.35f;
        float px = MathF.Sin(a) * R, pz = -MathF.Cos(a) * R;
        g.DebugMakeGremlin(100, px, pz);
        g.DebugPlace(100, px, pz, 0f, 0f, tr.Y);
        var cars = new KartContact.Body[16];
        var idle = new Dictionary<int, PlayerInput> { [100] = new PlayerInput(0, 0, 0, 0, 0, 0, 0) };
        float worst = 0f, moved = 0f;
        for (int s = 0; s < 6 * SimBase.Hz; s++)
        {
            g.Tick(idle);
            var k = g.GetKart(100);
            var me = KartContact.Body.Circle(JinglePop.GremlinRadius, 1f, k.X, k.Z, 0, 0);
            int n = JinglePop.TrainCars(d, g.ClockSeconds, cars);
            for (int c = 0; c < n; c++) if (KartContact.Manifold(me, cars[c], out _, out _, out float dd, out _, out _)) worst = MathF.Max(worst, dd);
            moved = MathF.Max(moved, MathF.Sqrt((k.X - px) * (k.X - px) + (k.Z - pz) * (k.Z - pz)));
        }
        _out.WriteLine($"gremlin on the track: shoved {moved:F2} m, worst overlap with a car after a tick {worst * 100:F2} cm");
        Assert.True(moved > 1f, "shoved by the train");
        Assert.True(worst < 0.01f, $"inside a car by {worst * 100:F1} cm");
    }
}
