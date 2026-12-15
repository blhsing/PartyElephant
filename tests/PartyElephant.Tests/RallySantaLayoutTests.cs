using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Tests;

/// <summary>
/// Santa's Workshop Run layout (tools/rally_map/gen_santa_workshop_run.mjs, docs/SANTA_WORKSHOP_RUN.md): speed strips that cover a third to a half of
/// the road, so going over or round them is a choice; rows of four to six item boxes across the road, evenly spaced, that bots line their way
/// through; gift box elements that are back a second after a kart opens them.
/// </summary>
public class RallySantaLayoutTests
{
    private static RallyTrack Santa => RallyTracks.Get(RallyTracks.DefaultId);

    [Fact]
    public void Every_speed_strip_covers_a_third_to_a_half_of_the_road_and_leaves_plain_road_beside_it()
    {
        var strips = Santa.Elements.Where(e => SpeedStrips.IsStripKind(e.Kind)).ToArray();
        Assert.True(strips.Length >= 15, $"{strips.Length} strips");
        foreach (var e in strips)
        {
            float share = (e.LatMax - e.LatMin) / 2f;               // lateral is a fraction of the half width
            Assert.InRange(share, 0.33f, 0.5f);
            float free = MathF.Max(e.LatMin + 1f, 1f - e.LatMax) / 2f;
            Assert.True(free >= 0.25f, $"{e.Id}: only {free:P0} of the road beside it");
        }
    }
}
