using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>The arena dressing (PopDecor): placed by the sim, solid (tree trunks, snowmen, gift stacks, boulders, houses), clear of spawns,
/// item boxes and the train.</summary>
public class PopDecorTests(ITestOutputHelper output)
{
    private readonly ITestOutputHelper _out = output;

    private static JinglePop Game(int n)
    {
        var players = MinigameSimTests.MakePlayers(n).Select(p => p with { IsBot = false }).ToList();
        var g = new JinglePop { Options = new PopOptions { StartGraceSeconds = 0f, Cars = new Dictionary<int, string> { [100] = "dasher" } } };
        g.Start(players, 5, false);
        for (int i = 1; i < n; i++) g.DebugGhost(100 + i * 3, int.MaxValue / 2);     // the others stand still as ghosts: nothing else touches our kart
        g.DebugGhost(100, 0);
        return g;
    }

    private static KartContact.Body DecorBody(in PopDecorItem d) { var it = PopScenery.ItemOf(d, -50f); return PopScenery.Body(it, it.X, it.Z, it.Psi, 0f); }

    [Fact]
    public void Every_ring_has_its_dressing_and_it_is_the_same_in_every_game()
    {
        var a = PopArenas.Get("snow-globe");
        foreach (int n in new[] { 1, 9, 21, 36 })
        {
            var m1 = new PopArenaModel(a, n); var m2 = new PopArenaModel(a, n);
            _out.WriteLine($"{n} players (r {m1.Radius}): {m1.Decor.Length} props: " + string.Join(", ", m1.Decor.GroupBy(d => d.Kind).Select(g => $"{g.Key} {g.Count()}")));
            Assert.Equal(m1.Decor, m2.Decor);
            // the train's corridor (its bed and 3 m beyond, plus each prop's reach) covers the whole rim of the middle ring: no dressing there
            if (n == 9) Assert.DoesNotContain(m1.Decor, d => d.Kind is PopDecorKind.Fir or PopDecorKind.Boulder or PopDecorKind.GiftStack or PopDecorKind.Snowman);
            else Assert.True(m1.Decor.Count(d => d.Kind == PopDecorKind.Fir) >= 10, "rim firs");
            // nothing stands in the train's corridor (the TV's rule: it leaves out anything reaching the train's envelope)
            foreach (var d in m1.Decor)
                Assert.False(PopDecor.NearTrack(m1, d.X, d.Z, d.R > 0f ? d.R : 0f), $"{d.Kind} at ({d.X}, {d.Z}) in the train's corridor");
            // every prop is a scenery item (the last ones, in order)
            var items = m1.Scenery.Items;
            for (int i = 0; i < m1.Decor.Length; i++) Assert.Equal(PopScenery.ItemOf(m1.Decor[i], m1.MinY - 50f), items[items.Length - m1.Decor.Length + i]);
        }
    }

    [Theory]
    [InlineData(PopDecorKind.Fir)]
    [InlineData(PopDecorKind.Snowman)]
    [InlineData(PopDecorKind.GiftStack)]
    [InlineData(PopDecorKind.Boulder)]
    [InlineData(PopDecorKind.Cottage)]
    public void A_kart_driven_into_a_prop_bounces_off_it_and_never_drives_into_it(PopDecorKind kind)
    {
        var g = Game(21);
        var m = g.Model;
        int car = KartPackMeasure.ShapeIndex("dasher");
        // the first prop of the kind with a clear straight run of 12 m to it from the arena side
        PopDecorItem? pick = null; float sx = 0, sz = 0, head = 0;
        foreach (var d in m.Decor.Where(d => d.Kind == kind))
        {
            float r = MathF.Sqrt(d.X * d.X + d.Z * d.Z), ux = -d.X / r, uz = -d.Z / r;
            float e = d.R > 0f ? d.R : MathF.Sqrt(d.Hx * d.Hx + d.Hz * d.Hz);
            float x0 = d.X + ux * (e + 12f), z0 = d.Z + uz * (e + 12f);
            bool clear = true;
            for (float s = e + 2.5f; s <= e + 12f && clear; s += 0.5f) clear = !m.Scenery.Blocked(d.X + ux * s, d.Z + uz * s, 0f, 1.2f);
            if (!clear || MathF.Abs(m.GroundAt(x0, z0, 1f, null).Y) > 0.05f) continue;
            pick = d; sx = x0; sz = z0; head = MathF.Atan2(d.X - x0, -(d.Z - z0));
            break;
        }
        Assert.True(pick.HasValue, $"a {kind} with a clear run-up");
        var p = pick.Value;
        var pb = DecorBody(p);
        g.DebugPlace(100, sx, sz, head, 16f, 0f);
        float worst = 0f, closest = 99f, back = 0f;
        for (int t = 1; t <= 3 * 60; t++)
        {
            g.Tick(new Dictionary<int, PlayerInput> { [100] = new PlayerInput(0, 0, Buttons.A, 0, 0, 0, t) });
            var k = g.GetKart(100);
            var kb = KartContact.Body.Kart(KartShapes.For(car), 1f, k.X, k.Z, k.Heading, 0, 0, 0);
            if (KartContact.Manifold(kb, pb, out _, out _, out float d, out _, out _)) worst = MathF.Max(worst, d);
            closest = MathF.Min(closest, MathF.Sqrt((k.X - p.X) * (k.X - p.X) + (k.Z - p.Z) * (k.Z - p.Z)));
            var (vx, vz, _) = g.DebugMotion(100);
            back = MathF.Max(back, -(vx * MathF.Sin(head) - vz * MathF.Cos(head)));
        }
        var end = g.GetKart(100);
        float along = (end.X - p.X) * MathF.Sin(head) - (end.Z - p.Z) * MathF.Cos(head);
        _out.WriteLine($"{kind} at ({p.X:F1}, {p.Z:F1}) r {p.R:F2} box {p.Hx:F2} x {p.Hz:F2}: closest centre {closest:F2} m, worst overlap {worst * 100:F2} cm, bounced back at {back:F1} m/s, ends {along:F2} m along the run past it");
        Assert.True(worst < 0.02f, $"overlap {worst}");
        Assert.True(closest < (p.R > 0f ? p.R : MathF.Min(p.Hx, p.Hz)) + 2.2f, "reached it");
        Assert.True(along < 0f, "stayed on the arena side of it");
        Assert.True(back > 1f, "bounced off");
        Assert.Equal(3, end.Balloons);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(9)]
    [InlineData(21)]
    [InlineData(36)]
    public void Spawns_and_item_boxes_are_clear_of_the_dressing(int n)
    {
        var g = Game(n);
        var m = g.Model;
        var bodies = m.Decor.Select(d => DecorBody(d)).ToArray();
        float worstSpawn = 99f, worstBox = 99f;
        var f = (PopFrame)g.Snapshot();
        foreach (var p in MinigameSimTests.MakePlayers(n))
        {
            var k = g.GetKart(p.PlayerId);
            var kb = KartContact.Body.Kart(KartShapes.For(f.K.First(x => x.Id == p.PlayerId).Car), 1f, k.X, k.Z, k.Heading, 0, 0, 0);
            kb.R += 0.5f; kb.Bound += 0.5f;
            foreach (var b in bodies) Assert.False(KartContact.Manifold(kb, b, out _, out _, out _, out _, out _), $"start of {p.PlayerId} at ({k.X:F1}, {k.Z:F1}) within 0.5 m of a prop");
            foreach (var d in m.Decor) worstSpawn = MathF.Min(worstSpawn, MathF.Sqrt((k.X - d.X) * (k.X - d.X) + (k.Z - d.Z) * (k.Z - d.Z)));
        }
        foreach (var box in m.Boxes)
            for (float t = 0f; t < 60f; t += 0.5f)
            {
                var (bx, bz) = m.BoxPos(box, t);
                var cb = KartContact.Body.Circle(2f, 1f, bx, bz, 0, 0);
                foreach (var b in bodies) Assert.False(KartContact.Manifold(cb, b, out _, out _, out _, out _, out _), $"item box {box.Id} within 2 m of a prop");
                foreach (var d in m.Decor) worstBox = MathF.Min(worstBox, MathF.Sqrt((bx - d.X) * (bx - d.X) + (bz - d.Z) * (bz - d.Z)));
                if (box.Spin == 0f) break;
            }
        // the train's cutting stays open
        var tr = m.Elements.FirstOrDefault(e => e.Kind == "train");
        if (tr is not null)
        {
            float R = tr.Data.V("radius", 50f), half = tr.Data.V("width", 5f) * 0.5f + 0.3f;
            foreach (var d in m.Decor)
            {
                float r = MathF.Sqrt(d.X * d.X + d.Z * d.Z), e = d.R > 0f ? d.R : MathF.Sqrt(d.Hx * d.Hx + d.Hz * d.Hz);
                Assert.True(r - e >= R + half - 1e-3f || r + e <= R - half + 1e-3f, $"{d.Kind} at ({d.X:F1}, {d.Z:F1}) reaches the train's cutting");
            }
        }
        _out.WriteLine($"{n} players: {m.Decor.Length} props; nearest prop centre to a start {worstSpawn:F1} m, to an item box {worstBox:F1} m");
    }

    [Fact]
    public void The_arena_still_validates_with_the_dressing()
    {
        var errs = PopArenaValidator.Validate(PopArenas.Get("snow-globe"));
        Assert.True(errs.Count == 0, string.Join("\n", errs));
    }
}
