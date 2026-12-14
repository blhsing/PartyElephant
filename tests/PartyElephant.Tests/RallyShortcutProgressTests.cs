using PartyElephant.Core.Minigames;
using PartyElephant.Game.Rally;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>
/// The race order on the TV (standings gap, the director's packs for the helicopter) measures a kart on a shortcut along that shortcut
/// (<see cref="RallyTrackModel.ProgressS"/>), not by projecting it onto the main loop: projected, a kart out on a shortcut jumped to whatever
/// main-loop stretch lay nearest and could make a fake "pack" with a kart it was nowhere near.
/// </summary>
public class RallyShortcutProgressTests(ITestOutputHelper log)
{
    public static TheoryData<string, bool> Tracks() => new()
    {
        { RallyTracks.DefaultId, false }, { RallyTracks.DefaultId, true }, { RallyTracks.ToylandId, false }, { RallyTracks.ToylandId, true },
    };

    [Theory, MemberData(nameof(Tracks))]
    public void A_kart_on_a_shortcut_moves_steadily_from_the_fork_to_the_rejoin(string id, bool mirrored)
    {
        var m = RallyTracks.Model(RallyTracks.Get(id), mirrored);
        foreach (var r in m.Routes)
        {
            float prev = -1;
            for (int i = 0; i < r.Count; i++)
            {
                // a kart on the centreline and one at half the lane out
                foreach (float f in new[] { 0f, 0.5f, -0.5f })
                {
                    var p = r.PositionAt(r.S[i], f * r.Half[i]);
                    float s = m.ProgressS(r, p.X, p.Z, p.Y);
                    Assert.InRange(s, r.FromS - 0.01f, r.ToS + 0.01f);
                    if (f == 0) { Assert.True(s >= prev - 0.01f, $"{r.RouteId} s={r.S[i]:0}: progress went back {prev:0.0} -> {s:0.0}"); prev = s; }
                }
            }
            log.WriteLine($"{id}{(mirrored ? " mirrored" : "")} {r.RouteId}: main s {r.FromS:0}..{r.ToS:0}, ends at {prev:0}");
        }
    }

    [Fact]
    public void Projected_onto_the_main_loop_a_shortcut_kart_was_off_by_more_than_a_pack()
    {
        // the reason for ProgressS: on Santa's Workshop Run the nearest main-loop point of a shortcut point is far from its place along the shortcut
        var m = RallyTracks.Model(RallyTracks.Get(RallyTracks.DefaultId), false);
        float worst = 0; string where = "";
        foreach (var r in m.Routes)
            for (int i = 0; i < r.Count; i++)
            {
                var p = r.PositionAt(r.S[i], 0);
                float old = m.Project(p.X, p.Z).S, now = m.ProgressS(r, p.X, p.Z, p.Y);
                if (Math.Abs(old - now) > worst) { worst = Math.Abs(old - now); where = $"{r.RouteId} s={r.S[i]:0}: projected {old:0}, along the route {now:0}"; }
            }
        log.WriteLine($"worst {worst:0} m apart: {where}");
        Assert.True(worst > RallyShotDirector.PackGap, $"worst {worst:0} m");
    }
}
