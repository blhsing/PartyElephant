using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>The blades and swinging arms of Jingle Rally are solid: a kart parked in an arm's sweep is shoved clear by every pass (never left
/// inside the arm's capsule), takes the hazard penalty once per cooldown, and the capsule is the size the TV draws.</summary>
public class RallyArmTests(ITestOutputHelper output)
{
    private readonly ITestOutputHelper _out = output;

    public static IEnumerable<object[]> Arms()
    {
        foreach (var id in RallyTracks.Ids)
        {
            var m = RallyTracks.Model(RallyTracks.Get(id), false);
            foreach (var p in m.Pieces)
                foreach (var e in p.Elements)
                    if (e.Kind is RallyElementKind.SpinBlade or RallyElementKind.SwingArm)
                        foreach (float frac in new[] { 0.45f, 0.85f })
                            yield return [id, p.PieceIndex, e.Index, frac];
        }
    }

    [Fact]
    public void The_arm_capsule_is_the_drawn_arm()
    {
        var m = RallyTracks.Model(RallyTracks.Get(RallyTracks.DefaultId), false);
        foreach (var e in m.Elements.Where(e => e.Kind is RallyElementKind.SpinBlade or RallyElementKind.SwingArm))
        {
            // RallyElementViews: the cane is 0.55 x thick round with a 0.75 x thick ball at the end and a hook; the sleeve 0.62 to 0.9 x thick,
            // the mitten's fingers to length + 0.95
            if (e.Kind == RallyElementKind.SpinBlade) { Assert.InRange(e.ArmRadius, e.Thick * 0.55f, e.Thick * 0.75f); Assert.InRange(e.ArmLength + e.ArmRadius, e.Length + e.Thick * 1.5f, e.Length + e.Thick * 2.1f); }
            else { Assert.InRange(e.ArmRadius, e.Thick * 0.8f, e.Thick * 0.95f); Assert.InRange(e.ArmLength + e.ArmRadius, e.Length + 0.8f, e.Length + 1.2f); }
            Assert.True(e.Arms >= 1);
        }
    }

    [Theory]
    [MemberData(nameof(Arms))]
    public void A_kart_parked_in_an_arms_sweep_is_shoved_clear_by_every_pass(string id, int piece, int index, float frac)
    {
        var g = new JingleRally { Options = new RallyOptions { TrackId = id, Santa = false, NoObstacles = false } };
        g.Start([new MinigamePlayer(100, 0, "A", "av", false)], 4, true);
        g.DebugGhost(100, 0);
        var m = g.Model.Pieces[piece];
        var e = m.Elements[index];
        var shape = KartShapes.For(RallyCars.All.Select(c => c.Id).ToList().IndexOf(g.GetKart(100).Car));
        // a point the arm sweeps: along the middle of its swing (a swinging arm) or into the road (a blade), frac of the way out
        float dir = e.Kind == RallyElementKind.SwingArm ? e.Heading + e.BaseAngle : e.Heading + MathF.PI / 2 * -MathF.Sign(e.LatMid == 0 ? 1 : e.LatMid);
        float rho = MathF.Max(e.ArmLength * frac, e.PostRadius + shape.Bound + 0.3f);
        float px = e.CenterX + MathF.Sin(dir) * rho, pz = e.CenterZ - MathF.Cos(dir) * rho;
        var tpP = m.Project(px, pz);
        string route = m.RouteId;
        float r = e.ArmRadius, half = e.ArmLength * 0.5f;

        float AxisDistance(float x, float z, float t, out float depth)
        {
            float best = float.MaxValue; depth = 0f;
            var k = g.GetKart(100);
            for (int a = 0; a < e.Arms; a++)
            {
                float ang = e.Heading + e.ArmAngle(t) + a * MathF.Tau / e.Arms, ux = MathF.Sin(ang), uz = -MathF.Cos(ang);
                float ex = e.CenterX + ux * e.ArmLength, ez = e.CenterZ + uz * e.ArmLength;
                best = MathF.Min(best, RallyElementRt.DistPointSegment(x, z, e.CenterX, e.CenterZ, ex, ez));
                var cap = KartContact.Body.Kinematic(half + r, r, e.CenterX + ux * half, e.CenterZ + uz * half, ang, 0, 0, 0);
                cap.R = r; cap.Il = half; cap.Iw = 0; cap.Bound = half + r;
                var kb = KartContact.Body.Kart(shape, 1f, k.X, k.Z, k.Heading, 0, 0, 0);
                if (KartContact.Manifold(kb, cap, out _, out _, out float d, out _, out _)) depth = MathF.Max(depth, d);
            }
            return best;
        }

        int passes = 0, shoved = 0, hits = 0, ticks = 0;
        float worst = 0f, minShove = float.MaxValue;
        bool parked = false; int parkedAt = 0, passTick = -1;
        var report = new List<string>();
        var hitTicks = new HashSet<int>();
        while (passes < 4 && ticks < 60 * 40)
        {
            float tNow = g.TickNo * JingleRally.Dt;
            // park the kart (at rest, along the road) whenever the arm is well clear of the spot
            if (!parked && passTick < 0 && AxisDistance(px, pz, tNow, out _) > r + shape.Bound + 0.3f)
            {
                g.DebugPlaceOnRoute(100, route, tpP.S, tpP.D, 0f);
                parked = true; parkedAt = ticks;
            }
            g.Tick(new Dictionary<int, PlayerInput> { [100] = new PlayerInput(0, 0, Buttons.None, 0, 0, 0, ticks + 1) });
            ticks++;
            float t = g.TickNo * JingleRally.Dt;
            var k = g.GetKart(100);
            AxisDistance(px, pz, t, out float depth);
            if (k.State == "drive" || k.State == "air" || k.State == "drift") worst = MathF.Max(worst, depth);
            foreach (var ev in ((RallyFrame)g.Snapshot()).Ev) if (ev.K == "hit" && ev.P == 100) hitTicks.Add(ev.T);
            if (parked && passTick < 0 && depth > 0f || parked && passTick < 0 && MathF.Sqrt((k.X - px) * (k.X - px) + (k.Z - pz) * (k.Z - pz)) > 0.3f)
                passTick = ticks;                                                   // the arm reached the kart
            if (passTick >= 0 && ticks - passTick == 30)
            {
                float moved = MathF.Sqrt((k.X - px) * (k.X - px) + (k.Z - pz) * (k.Z - pz));
                passes++;
                if (moved > 1.5f) shoved++;
                minShove = MathF.Min(minShove, moved);
                report.Add($"{moved:F1} m");
                parked = false; passTick = -1;
            }
        }
        hits = hitTicks.Count;
        _out.WriteLine($"{id} piece {piece} {e.Kind} {e.Data.Id} (length {e.Length}, thick {e.Thick}: capsule r {r:F2} to {e.ArmLength:F2} m), parked {rho:F1} m out: " +
                       $"{passes} passes, shoved {string.Join(", ", report)}; hazard hits {hits}; worst overlap after a tick {worst * 100:F2} cm");
        Assert.Equal(4, passes);
        Assert.Equal(passes, shoved);
        Assert.True(worst < 0.02f, $"inside the arm by {worst} m");
        Assert.True(hits >= 1, "the hazard penalty");
        var ht = hitTicks.Order().ToArray();
        for (int j = 1; j < ht.Length; j++) Assert.True(ht[j] - ht[j - 1] >= JingleRally.HazardCooldownTicks, "the penalty at most once per cooldown");
    }
}
