using PartyElephant.Core.Minigames;
using PartyElephant.Game.Minigames;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>
/// No snow over the road: the drawn terrain mesh, the drawn verge strips of the other roads and the shortcuts' own lanes never lie above a
/// road's surface (its whole width, kerbs included) by more than a step a kart drives over, on both tracks and their mirrored variants.
/// The user's report: on Santa's Workshop Run (Floe Hop rejoin, main road around s 1490..1505) the shortcut came down onto the main road
/// 1.7 m above its kerb, with its 11 m verge flat across the main lane, and the karts drove under that slab.
/// </summary>
public class RallySnowOverRoadTests(ITestOutputHelper log)
{
    public static TheoryData<string, bool> Tracks() => new()
    {
        { RallyTracks.DefaultId, false }, { RallyTracks.DefaultId, true }, { RallyTracks.ToylandId, false }, { RallyTracks.ToylandId, true },
    };

    [Theory, MemberData(nameof(Tracks))]
    public void No_drawn_verge_lies_over_another_road(string id, bool mirrored)
    {
        var m = RallyTracks.Model(RallyTracks.Get(id), mirrored);
        var bad = RallyVergeDraw.SnowOverRoad(m).Where(b => b.Excess > JingleRally.StepUp).ToList();
        foreach (var b in bad.Take(10)) log.WriteLine($"+{b.Excess:0.00} m {b.Where}");
        Assert.Empty(bad);
    }

    [Fact]
    public void The_check_sees_the_full_verges_the_renderers_used_to_draw()
    {
        // the shortcuts' verges reach over the main road beside every mouth on Santa's Workshop Run: without the cut the check fails
        var m = RallyTracks.Model(RallyTracks.Get(RallyTracks.DefaultId), false);
        var full = RallyVergeDraw.SnowOverRoad(m, useCuts: false);
        log.WriteLine($"{full.Count} road points under a full verge, worst +{full[0].Excess:0.00} m {full[0].Where}");
        Assert.Contains(full, b => b.Excess > 1f);
    }

    [Theory, MemberData(nameof(Tracks))]
    public void The_terrain_mesh_stays_below_every_road(string id, bool mirrored)
    {
        var m = RallyTracks.Model(RallyTracks.Get(id), mirrored);
        int seed = m.Data.Id.Aggregate(17, (a, c) => a * 31 + c) & 0x7FFFFFFF;      // RallyTrackScene.Seed
        var field = new RallyTerrainField(m, seed);
        var (x0, z0, _, _) = field.GridBox();
        var corner = new Dictionary<(int, int), float>();
        float Corner(int i, int j) => corner.TryGetValue((i, j), out var h) ? h : corner[(i, j)] = field.Height(x0 + i * RallyTerrainField.Cell, z0 + j * RallyTerrainField.Cell);
        float Mesh(float x, float z)
        {
            float gx = (x - x0) / RallyTerrainField.Cell, gz = (z - z0) / RallyTerrainField.Cell;
            int i = (int)MathF.Floor(gx), j = (int)MathF.Floor(gz);
            float fx = gx - i, fz = gz - j;
            float hp = Corner(i, j), hq = Corner(i + 1, j), hr = Corner(i, j + 1), ht = Corner(i + 1, j + 1);
            return fx + fz <= 1f ? hp + fx * (hq - hp) + fz * (hr - hp) : ht + (1 - fx) * (hr - ht) + (1 - fz) * (hq - ht);
        }
        var bad = new List<(float Ex, string Where)>();
        int n = 0;
        foreach (var p in m.Pieces)
            for (float s = 0; s < p.Length; s += 1f)
            {
                var c = p.PositionAt(s, 0);
                if (!c.HasGround) continue;
                for (float f = -1f; f <= 1.001f; f += 0.25f)
                {
                    var q = p.PositionAt(s, f * c.Half);
                    float ex = Mesh(q.X, q.Z) - q.Y;
                    n++;
                    if (ex > 0.02f) bad.Add((ex, $"{(p.RouteId == "" ? "main" : p.RouteId)} s={s:0} d={f * c.Half:0.0}"));
                }
            }
        bad.Sort((a, b) => b.Ex.CompareTo(a.Ex));
        log.WriteLine($"{n} road points, {bad.Count} under the terrain mesh");
        foreach (var b in bad.Take(10)) log.WriteLine($"+{b.Ex:0.00} m {b.Where}");
        // the sim's own check agrees: the grid sampler matches the field's GridHeight
        var probe = m.PositionAt(m.Length * 0.37f, 0);
        Assert.Equal(field.GridHeight(probe.X, probe.Z), Mesh(probe.X, probe.Z), 3);
        Assert.Empty(bad);
    }

    [Theory, MemberData(nameof(Tracks))]
    public void The_far_snow_plane_stays_below_every_road_and_verge(string id, bool mirrored)
    {
        // the user's report: on Santa's Workshop Run the karts sank into the ground at Penguin Point (the hairpin round the frozen pond, road
        // at height 0 banked 10.6 degrees): the flat plane drawn beyond the terrain lay at -0.2 m, over the inside lane and its verge
        var m = RallyTracks.Model(RallyTracks.Get(id), mirrored);
        float plane = RallyTerrainField.FarPlaneY(m);
        float lowest = float.MaxValue; string where = "";
        foreach (var p in m.Pieces)
            for (float s = 0; s < p.Length; s += 1f)
            {
                var c = p.PositionAt(s, 0);
                if (!c.HasGround) continue;
                var tp = p.Project(c.X, c.Z);
                float lim = p.VergeLimit(tp.Section, c.Half);
                for (float d = -lim; d <= lim + 0.01f; d += 1f)
                {
                    float y = p.PositionAt(s, d).Y;
                    if (y < lowest) { lowest = y; where = $"{(p.RouteId == "" ? "main" : p.RouteId)} s={s:0} d={d:0.0}"; }
                }
            }
        log.WriteLine($"far plane {plane:0.00} m, lowest drivable ground {lowest:0.00} m at {where}");
        Assert.True(plane < lowest - 1f, $"the far plane at {plane:0.00} m is less than 1 m under the ground at {where} ({lowest:0.00} m)");
        if (id == RallyTracks.DefaultId) Assert.True(lowest < -0.2f - 1f, "Penguin Point's inside verge lies well under the old plane height (-0.2 m)");
    }
}
