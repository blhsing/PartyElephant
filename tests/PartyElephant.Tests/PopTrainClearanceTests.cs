using PartyElephant.Core.Minigames;
using Xunit;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>Every solid the karts meet in Jingle Pop is one the TV draws: the TV leaves nothing out of the scene for the train's sake (it used to
/// drop any scattered rock or present reaching the train's envelope, which left part of the ridge rock solid and invisible), so the sim's
/// solids, the gift mound's bank, the tunnel jambs and the dressing must all keep out of the envelope themselves.</summary>
public class PopTrainClearanceTests(ITestOutputHelper output)
{
    private readonly ITestOutputHelper _out = output;

    /// <summary>Nearest and farthest horizontal distance of an item's footprint from the arena centre (the train's ring is centred there).</summary>
    private static (float Near, float Far) RadialRange(in PopScenery.Item it)
    {
        if (it.Hl == 0f && it.R > 0f)
        {
            float d = MathF.Sqrt(it.X * it.X + it.Z * it.Z);
            return (MathF.Max(0f, d - it.R), d + it.R);
        }
        // the rect in its own frame: u along the heading (sin, -cos), v across (cos, sin)
        float s = MathF.Sin(it.Psi), c = MathF.Cos(it.Psi);
        float ou = -(it.X * s - it.Z * c), ov = -(it.X * c + it.Z * s);       // the arena centre in the item's frame
        float cu = Math.Clamp(ou, -it.Hl, it.Hl), cv = Math.Clamp(ov, -it.Hw, it.Hw);
        float near = MathF.Sqrt((ou - cu) * (ou - cu) + (ov - cv) * (ov - cv));
        float far = 0f;
        for (int a = -1; a <= 1; a += 2)
            for (int b = -1; b <= 1; b += 2)
            {
                float du = a * it.Hl - ou, dv = b * it.Hw - ov;
                far = MathF.Max(far, MathF.Sqrt(du * du + dv * dv));
            }
        return (near, far);
    }

    [Theory]
    [InlineData(9)]
    [InlineData(12)]
    [InlineData(21)]
    [InlineData(36)]
    public void No_solid_reaches_into_the_trains_envelope(int players)
    {
        var m = new PopArenaModel(PopArenas.Get("snow-globe"), players);
        var sc = m.Scenery;
        Assert.True(sc.TrainR > 0f, "the arena has its train at this size");
        float lo = sc.TrainR - PopScenery.TrainEnvelopeHalf, hi = sc.TrainR + PopScenery.TrainEnvelopeHalf;
        // the tunnel jambs frame the train's bore (by design right beside it): the TV draws them with the portal, never left out
        var tunnels = m.Data.Landmarks.Where(l => l.Kind == "trainTunnel").ToArray();
        bool Jamb(in PopScenery.Item it)
        {
            foreach (var l in tunnels)
                if (MathF.Abs(MathF.Abs(it.X - l.X) - PopScenery.JambOffset * PopScenery.TunnelScale) < 0.01f && MathF.Abs(it.Z - l.Z) < 0.01f) return true;
            return false;
        }
        int n = 0;
        var bad = new List<string>();
        foreach (var it in sc.Items)
        {
            // raised ground is terrain (the train runs through it in its cutting and tunnels); a spinning solid turns round its own centre
            if (it.Ground) continue;
            if (it.Solid >= 0 && m.Solids[it.Solid].Spin != 0f) continue;
            if (it.Top < PopScenery.TrainEnvelopeFloor || it.Solid < 0 && Jamb(it)) continue;
            n++;
            var (near, far) = RadialRange(it);
            if (near < hi && far > lo)
                bad.Add($"{(it.Solid >= 0 ? m.Solids[it.Solid].Id : "item")} at ({it.X:0.0}, {it.Z:0.0}): r {near:0.00}..{far:0.00}");
        }
        _out.WriteLine($"{players} players: {n} solids checked against r {lo:0.00}..{hi:0.00}");
        foreach (var b in bad) _out.WriteLine("  " + b);
        Assert.Empty(bad);
    }
}
