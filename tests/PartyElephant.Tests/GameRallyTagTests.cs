using PartyElephant.Game.Rally;

namespace PartyElephant.Tests;

/// <summary>
/// Name tags on the broadcast (<see cref="RallyTagRule"/>): every kart in view has one, live and in a replay. The user's reports: in a tunnel
/// replay (side by side) the kart in front had no tag, and in a Toyland orbit replay a kart beside the lens had none, because a replay tagged only
/// the event's two karts; and the one tag shown floated high over its kart.
/// </summary>
public class GameRallyTagTests
{
    [Fact]
    public void A_third_kart_in_a_replay_shot_has_its_tag()
    {
        // the kart ahead in the tunnel, 25 m from the lens, is neither the event's actor nor its other kart
        Assert.True(RallyTagRule.Shows(state: 0, camDist: 25f, eventKart: false));
        // airborne, drifting, finished (dimmed) karts keep theirs
        foreach (int st in new[] { 1, 2, 3, 4, 5 }) Assert.True(RallyTagRule.Shows(st, 25f));
    }

    [Fact]
    public void The_events_karts_keep_their_tags_at_any_distance_others_only_in_range()
    {
        Assert.True(RallyTagRule.Shows(0, 200f, eventKart: true));
        Assert.False(RallyTagRule.Shows(0, RallyTagRule.Range + 1f));
        Assert.True(RallyTagRule.Shows(0, RallyTagRule.Range - 1f));
    }

    [Fact]
    public void A_kart_out_of_the_race_has_no_tag()
    {
        Assert.False(RallyTagRule.Shows(6, 5f));
        Assert.False(RallyTagRule.Shows(6, 5f, eventKart: true));
    }

    [Fact]
    public void The_tag_sits_just_over_the_kart()
    {
        // the cars are 0.7 to 1.2 m tall: the anchor is above the tallest and well below the old 2.3 m (a metre of sky in a close replay lens)
        Assert.InRange(RallyTagRule.Anchor, 1.2f, 1.6f);
    }
}
