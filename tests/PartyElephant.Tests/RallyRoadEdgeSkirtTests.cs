using PartyElephant.Core.Minigames;
using PartyElephant.Game.Minigames;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>
/// No slit under a road's edge: where the drawn terrain (the 4 m mesh, <see cref="RallyTerrainField.GridHeight"/>) lies below the bottom of a
/// verge's slab (1.15 m under the road), the snow skirt under the cornice (<see cref="RallyTerrainField.SkirtBottom"/>, drawn by
/// RallyTrackScene.BuildPiece) reaches into the terrain along the whole segment, not only at its ends, on both tracks and their mirrors.
/// The user's report: tears along Yeti Ridge on Santa's Workshop Run, where the embankment falls away from the raised road and the gingerbread
/// slab and a slit of sky showed between the road's edge and the snow.
/// </summary>
public class RallyRoadEdgeSkirtTests(ITestOutputHelper log)
{
    public static TheoryData<string, bool> Tracks() => new()
    {
        { RallyTracks.DefaultId, false }, { RallyTracks.DefaultId, true }, { RallyTracks.ToylandId, false }, { RallyTracks.ToylandId, true },
    };

    /// <summary>The slab under a verge reaches this far below the road (RallyTrackScene.BuildPiece: slab 1.15 m, the cornice foot 0.55 m down).</summary>
    private const float SlabBelowFoot = 0.6f;

    [Theory, MemberData(nameof(Tracks))]
    public void The_skirt_under_every_raised_road_edge_reaches_into_the_terrain(string id, bool mirrored)
    {
        var m = RallyTracks.Model(RallyTracks.Get(id), mirrored);
        int seed = m.Data.Id.Aggregate(17, (a, c) => a * 31 + c) & 0x7FFFFFFF;      // RallyTrackScene.Seed
        var field = new RallyTerrainField(m, seed);
        int edges = 0, open = 0, deep = 0;
        var bad = new List<(float Gap, string Where)>();
        foreach (var p in m.Pieces)
        {
            int segs = p.IsOpen ? p.Count - 1 : p.Count;
            for (int i = 0; i < segs; i++)
            {
                float s0 = p.S[i], s1 = i + 1 < p.Count ? p.S[i + 1] : p.Length;
                float u1 = i + 1 < p.Count ? p.U[i + 1] : p.Data.Points.Length;
                if (s1 - s0 < 1e-3f || !p.HasGroundAtU((p.U[i] + u1) * 0.5f)) continue;
                int secIx = p.SectionAt(i);
                var sec = p.Data.Sections[secIx];
                if (sec.Ceiling > 0) continue;
                foreach (int side in new[] { -1, 1 })
                {
                    if ((side < 0 ? sec.LeftEdge : sec.RightEdge) != RallyEdge.Verge) continue;
                    float lim0 = p.VergeLimit(secIx, p.PositionAt(s0, 0).Half) + p.LandAt(i, side), lim1 = p.VergeLimit(secIx, p.PositionAt(s1, 0).Half) + p.LandAt(i + 1, side);     // with the land (RallyLand), as BuildPiece
                    // the skirt's two columns (as BuildPiece draws them) and its bottom edge between them
                    var f0 = p.PositionAt(s0, side * (lim0 + 0.45f)); var f1 = p.PositionAt(s1, side * (lim1 + 0.45f));
                    var o0 = p.PositionAt(s0, side * (lim0 + 0.85f)); var o1 = p.PositionAt(s1, side * (lim1 + 0.85f));
                    float slab0 = f0.Y - SlabBelowFoot, slab1 = f1.Y - SlabBelowFoot;
                    bool skirt = field.SkirtEdge(o0.X, o0.Z, slab0, o1.X, o1.Z, slab1, out float b0, out float b1);
                    // a segment that runs onto a bridge or over a ravine's lip spans open air at one end: its deck edge is the bridge's (not checked)
                    float ga = field.GridHeight(o0.X, o0.Z), gb = field.GridHeight(o1.X, o1.Z);
                    if (slab0 - ga > RallyTerrainField.SkirtMax || slab1 - gb > RallyTerrainField.SkirtMax) { deep++; continue; }
                    // the terrain checked between the skirt's sample points too (eighths of the segment)
                    for (float f = 0f; f <= 1.001f; f += 0.125f)
                    {
                        edges++;
                        float ox = o0.X + (o1.X - o0.X) * f, oz = o0.Z + (o1.Z - o0.Z) * f;
                        float g = field.GridHeight(ox, oz);
                        if (float.IsNaN(g)) continue;
                        float slab = slab0 + (slab1 - slab0) * f;
                        if (slab - g <= 0.05f) continue;                // the terrain reaches the slab: nothing to close
                        if (slab - g > RallyTerrainField.SkirtMax) { deep++; continue; }   // a bridge or a ravine's lip: open air under the deck
                        open++;
                        float bottom = skirt ? b0 + (b1 - b0) * f : slab;
                        if (bottom > g - 0.05f) bad.Add((bottom - g, $"{(p.RouteId == "" ? "main" : p.RouteId)} {sec.Id} s={s0 + (s1 - s0) * f:0.0} side={side}"));
                    }
                }
            }
        }
        bad.Sort((a, b) => b.Gap.CompareTo(a.Gap));
        log.WriteLine($"{id}{(mirrored ? " mirrored" : "")}: {edges} edge points, {open} over a drop the skirt closes, {deep} over open air (bridges), {bad.Count} with a slit");
        foreach (var b in bad.Take(10)) log.WriteLine($"  slit {b.Gap:0.00} m at {b.Where}");
        Assert.Empty(bad);
    }

    [Fact]
    public void Yeti_ridge_has_edges_over_a_drop_that_need_the_skirt()
    {
        // the report's place: without the skirt the slab's bottom hangs over the snow along a good share of the ridge's edges
        var m = RallyTracks.Model(RallyTracks.Get(RallyTracks.DefaultId), false);
        int seed = m.Data.Id.Aggregate(17, (a, c) => a * 31 + c) & 0x7FFFFFFF;
        var field = new RallyTerrainField(m, seed);
        var sec = m.Data.Sections.First(x => x.Id == "ridge");
        int secIx = Array.IndexOf(m.Data.Sections, sec);
        float sa = m.SAtU(sec.U0), sb = m.SAtU(sec.U1);
        int n = 0, hang = 0, closed = 0;
        for (float s = sa; s < sb; s += 1f)
            foreach (int side in new[] { -1, 1 })
            {
                float lim = m.VergeLimit(secIx, m.PositionAt(s, 0).Half) + m.LandAtS(s, side);
                var f = m.PositionAt(s, side * (lim + 0.45f)); var o = m.PositionAt(s, side * (lim + 0.85f));
                float g = field.GridHeight(o.X, o.Z), slab = f.Y - SlabBelowFoot;
                n++;
                if (slab - g > 0.05f) { hang++; if (field.SkirtBottom(o.X, o.Z, slab) < g) closed++; }
            }
        log.WriteLine($"ridge: {hang} of {n} edge points over a drop, {closed} closed by the skirt");
        Assert.True(hang > n / 10, "the ridge's raised edges hang over the snow");
        Assert.Equal(hang, closed);
    }
}
