using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>A grounded kart's height is smooth: the projection onto the road is the exact inverse of <see cref="RallyTrackModel.PositionAt"/>
/// (continuous at any lateral offset), so the ground height under a kart has no steps at the samples of the centre line. A polyline projection
/// jumped (inside a bend) or stalled (outside it) at every sample when the kart was off the centre line, and the height followed: a centimetre
/// or more of jitter every couple of metres on a hill.</summary>
public class RallySmoothGroundTests(ITestOutputHelper output)
{
    private readonly ITestOutputHelper _out = output;

    [Theory]
    [InlineData("santa-workshop-run", false)]
    [InlineData("santa-workshop-run", true)]
    [InlineData("toyland-circuit", false)]
    public void Projection_is_the_inverse_of_PositionAt_at_any_lateral_offset(string id, bool mirrored)
    {
        foreach (var m in RallyTracks.Model(RallyTracks.Get(id), mirrored).Pieces)
        {
            float worstS = 0f, worstD = 0f;
            for (float s = 1f; s < m.Length - 1f; s += 0.37f)
                foreach (float lat in new[] { -0.95f, -0.5f, 0.5f, 0.95f })
                {
                    var c = m.PositionAt(s, 0f);
                    float d = lat * (c.Half + 4f);
                    var p = m.PositionAt(s, d);
                    var tp = m.Project(p.X, p.Z, -1, m.GroundHeight(m.Project(c.X, c.Z)) );
                    if (MathF.Abs(tp.S - s) > 5f) continue;                    // another road crosses here
                    worstS = MathF.Max(worstS, MathF.Abs(tp.S - s)); worstD = MathF.Max(worstD, MathF.Abs(tp.D - d));
                }
            _out.WriteLine($"{id}{(mirrored ? " mirrored" : "")} piece {m.PieceIndex}: worst S error {worstS * 1000:F1} mm, D error {worstD * 1000:F1} mm");
            Assert.True(worstS < 0.005f && worstD < 0.005f, $"piece {m.PieceIndex}: S off by {worstS} m, D by {worstD} m");
        }
    }

    /// <summary>Bots race two laps; on every grounded stretch (three grounded ticks in a row, moving) the second difference of the height
    /// (y[t] - (y[t-1] + y[t+1]) / 2) stays under a centimetre but at the few real kinks of the road (a ramp's foot, a step where a shortcut
    /// joins): under 1 % of the ticks, rms under 4 mm.</summary>
    [Theory]
    [InlineData("santa-workshop-run")]
    [InlineData("toyland-circuit")]
    public void A_grounded_karts_height_does_not_jitter(string id)
    {
        const int n = 8;
        var g = new JingleRally { Options = new RallyOptions { Laps = 2, TrackId = id, Santa = false, FinishCountdownSeconds = 30f, LastKartSeconds = 30f, NoTalents = true, Items = false } };   // the ground under the wheels, not talent or item knocks
        var players = MinigameSimTests.MakePlayers(n);
        var rngs = players.ToDictionary(p => p.PlayerId, p => new Random(31 * n + p.PlayerId));
        g.Start(players, 100 + n, false);
        var inputs = new Dictionary<int, PlayerInput>();
        var hist = players.Select(_ => new List<(float Y, bool Gr, float Sp, int Rt)>()).ToArray();
        for (int tick = 0; tick < 75 * 60 && !g.IsFinished; tick++)
        {
            foreach (var p in players) inputs[p.PlayerId] = g.BotInput(p.PlayerId, rngs[p.PlayerId], BotSkill.Normal);
            g.Tick(inputs);
            for (int i = 0; i < n; i++)
            {
                var k = g.GetKart(players[i].PlayerId);
                hist[i].Add((k.Y, k.Grounded && k.State is "drive" or "drift", k.Speed, k.Route.GetHashCode()));
            }
        }
        int triples = 0, over = 0, flips = 0; double sum2 = 0; float worst = 0f;
        foreach (var l in hist)
            for (int t = 1; t < l.Count - 1; t++)
            {
                if (!(l[t - 1].Gr && l[t].Gr && l[t + 1].Gr) || l[t].Sp < 2f || l[t - 1].Rt != l[t + 1].Rt) continue;
                float dd = l[t].Y - (l[t - 1].Y + l[t + 1].Y) * 0.5f;
                triples++; sum2 += dd * dd; worst = MathF.Max(worst, MathF.Abs(dd));
                if (MathF.Abs(dd) > 0.01f) over++;
                float d1 = l[t].Y - l[t - 1].Y, d2 = l[t + 1].Y - l[t].Y;
                if (d1 * d2 < 0f && MathF.Abs(d1) > 0.003f && MathF.Abs(d2) > 0.003f) flips++;
            }
        double rms = Math.Sqrt(sum2 / Math.Max(1, triples));
        float secs = hist[0].Count / 60f * n;
        _out.WriteLine($"{id}: {triples} grounded ticks, height second difference rms {rms * 1000:F2} mm, over 1 cm {over} ({100.0 * over / triples:F2} %), worst {worst * 100:F1} cm, " +
                       $"up/down reversals {flips / secs:F3} per kart-second");
        Assert.True(over < triples / 100, $"{over} of {triples} ticks jump more than 1 cm");
        Assert.True(rms < 0.004, $"rms {rms} m");
        Assert.True(flips / secs < 0.2f, "no up and down oscillation");
    }
}
