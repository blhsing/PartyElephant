using PartyElephant.Core.Minigames;
using Xunit;

namespace PartyElephant.Tests;

/// <summary>The natural outline of the round ice (PopOutline): the plates' and rink's drawn wobble stays within 9 % of their sim discs, the ice
/// surface zones are lobed (0.8..1.2) in the sim itself, it is stable per patch, and it matches the phone's copy (popmodel.js popOutline;
/// web/test/pop-test.mjs checks the same golden values).</summary>
public class PopOutlineTests
{
    [Fact]
    public void Stays_near_the_sim_disc_but_is_not_round()
    {
        foreach (var (x, z) in new[] { (21.0, 0.0), (0.0, 21.0), (-21.0, 0.0), (0.0, -21.0), (-31.0, 28.0), (-38.0, -19.0), (24.0, 20.0) })
        {
            double seed = PopOutline.Seed(x, z), lo = 9, hi = 0, area = 0;
            const int n = 720;
            for (int i = 0; i < n; i++)
            {
                float s = PopOutline.Scale(seed, i * Math.Tau / n);
                lo = Math.Min(lo, s); hi = Math.Max(hi, s); area += s * s / n;
            }
            Assert.InRange(lo, 1 - PopOutline.MaxWobble, 1.0);
            Assert.InRange(hi, 1.0, 1 + PopOutline.MaxWobble);
            Assert.True(hi - lo > 0.08, $"patch at ({x},{z}) is too round: {lo:0.000}..{hi:0.000}");
            Assert.InRange(area, 0.97, 1.03);      // the visible area is the sim's area within 3 %
        }
    }

    [Fact]
    public void Is_deterministic_and_varies_per_patch()
    {
        double a = PopOutline.Seed(21, 0), b = PopOutline.Seed(-21, 0);
        Assert.Equal(PopOutline.Scale(a, 1.3), PopOutline.Scale(a, 1.3));
        Assert.NotEqual(PopOutline.Scale(a, 1.3), PopOutline.Scale(b, 1.3));
        Assert.Equal(PopOutline.Scale(a, 0.0), PopOutline.Scale(a, Math.Tau), 5);
    }

    [Fact]
    public void Ice_zones_have_the_lobed_outline_in_the_sim()
    {
        var m = new PopArenaModel(PopArenaLoader.Load(PopArenas.Read("PartyElephant.Core.Pop.snow_globe.json")), 1);
        var iceE = m.Zones.Single(z => z.Id == "iceE");
        Assert.Equal(1.145736, PopOutline.ZoneScale(21, 0, 73 * Math.PI / 180), 5);     // a lobe reaching out
        Assert.Equal(0.820436, PopOutline.ZoneScale(21, 0, 156 * Math.PI / 180), 5);    // a bay
        RallySurface At(double deg, float d)
        {
            float x = iceE.X + MathF.Sin((float)(deg * Math.PI / 180)) * d, z = iceE.Z - MathF.Cos((float)(deg * Math.PI / 180)) * d;
            var g = m.GroundAt(x, z, 0.5f, null);
            return m.SurfaceAt(x, z, g.Y, g);
        }
        Assert.Equal(RallySurface.Ice, At(73, iceE.R * 1.1f));      // outside the old disc, inside the lobe
        Assert.NotEqual(RallySurface.Ice, At(156, iceE.R * 0.9f));  // inside the old disc, in the bay
        double area = 0;
        for (int i = 0; i < 720; i++) { double s = PopOutline.ZoneScale(iceE.X, iceE.Z, i * Math.Tau / 720); area += s * s / 720; Assert.InRange(s, 1 - PopOutline.ZoneWobble, 1 + PopOutline.ZoneWobble); }
        Assert.InRange(area, 0.97, 1.03);     // the same amount of ice as the old disc
    }

    [Fact]
    public void Matches_the_phone_golden_values()
    {
        double s = PopOutline.Seed(21, 0);
        Assert.Equal(4.133, s, 9);
        Assert.Equal(0.949113, PopOutline.Scale(s, 0), 5);
        Assert.Equal(1.033572, PopOutline.Scale(s, 1), 5);
        Assert.Equal(0.953183, PopOutline.Scale(s, 2.5), 5);
        Assert.Equal(1.020827, PopOutline.Scale(s, 4), 5);
        Assert.Equal(0.986636, PopOutline.Scale(7.3, 1), 5);
        Assert.Equal(0.964624, PopOutline.Scale(3.1, 5), 5);
    }
    [Theory]
    [InlineData(1)]
    [InlineData(9)]
    [InlineData(21)]
    public void No_boost_strip_or_launch_pad_lies_on_the_ice(int players)
    {
        // A chevron decal over the lobed ice reads as floating and mixes two surfaces: keep a 0.75 m gap.
        var a = PopArenaLoader.Load(PopArenas.Read("PartyElephant.Core.Pop.snow_globe.json"));
        var m = new PopArenaModel(a, players);
        var ice = m.Zones.Where(z => z.Surface == RallySurface.Ice).ToArray();
        var bad = new List<string>();
        foreach (var e in a.Elements.Where(e => e.MinPlayers <= players && e.Kind is "boostStrip" or "launchPad"))
        {
            var b = PopGeom.Bounds(e);
            for (float x = b.Item1 - 1; x <= b.Item3 + 1; x += 0.25f)
                for (float z = b.Item2 - 1; z <= b.Item4 + 1; z += 0.25f)
                    if (PopGeom.Contains(e, x, z, 0.75f))
                        foreach (var zn in ice)
                            if (PopOutline.ZoneContains(zn, x, z)) { bad.Add($"{e.Id} on {zn.Id} at ({x:0.0},{z:0.0})"); goto next; }
            next:;
        }
        Assert.True(bad.Count == 0, string.Join("; ", bad));
    }
}
