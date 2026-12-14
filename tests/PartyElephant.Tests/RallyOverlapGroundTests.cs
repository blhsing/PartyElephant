using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Tests;

/// <summary>Where a shortcut runs beside the main road past its mouth, its deck overlaps the main road's verge. A kart on that verge must drive on
/// the higher surface, not under the other road (Santa's Workshop Run, the Northern Lights Veil fork near (-86, 13.6, -290): the main verge there is
/// about 0.7 m below the shortcut's road). Docs: RALLY.md "Road pieces".</summary>
public class RallyOverlapGroundTests
{
    [Theory]
    [InlineData(-15f, 0f)]
    [InlineData(-13f, -0.08f)]
    [InlineData(-16f, 0.08f)]
    public void Kart_on_main_verge_under_veil_road_is_not_buried(float d, float heading)
    {
        var g = new JingleRally { Options = new RallyOptions { Track = RallyTracks.Get("santa-workshop-run"), NoObstacles = true } };
        var players = MinigameSimTests.MakePlayers(1);
        var p = players[0];
        g.Start(players, 4, true);
        g.DebugGhost(p.PlayerId, 0);
        var m = g.Model;
        // the main road just before the overlap (main s about 387 is under the veil road's centre)
        var probe = m.Project(-86f, -290f, -1, 13.6f);
        Assert.True(MathF.Abs(probe.D) > probe.Half, "the probe point is on the main road's verge");
        g.DebugPlace(p.PlayerId, m.RelToStart(probe.S - 8f), d, 12f, heading);
        int under = 0, onOther = 0;
        for (int t = 0; t < 90; t++)
        {
            g.Tick(new Dictionary<int, PlayerInput> { [p.PlayerId] = new PlayerInput(0f, 0, Buttons.A, 0, 0, 0, t + 1) });
            var k = g.GetKart(p.PlayerId);
            if (!k.Grounded) continue;
            foreach (var q in g.Pieces)
            {
                var tp = q.Project(k.X, k.Z, -1, k.Y);
                if (MathF.Abs(tp.D) > tp.Half || !q.HasGround(tp)) continue;
                float gy = q.GroundHeight(tp);
                if (gy - k.Y > 0.1f && gy - k.Y < 2f) under++;     // a road deck just above the kart: it is buried in it
                if (q != m && k.Route == q.RouteId) onOther++;
            }
        }
        Assert.Equal(0, under);
        Assert.True(onOther > 0, "the kart drove onto the shortcut's road where it overlaps the verge");
    }
}
