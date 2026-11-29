using PartyElephant.Core;
using PartyElephant.Core.Contracts;

namespace PartyElephant.Tests;

public class CoreScoringTests
{
    [Fact]
    public void Points_are_number_of_participants_strictly_worse()
    {
        var pts = Scoring.RoundPoints([new(1, 1), new(2, 2), new(3, 2), new(4, 4)], [1, 2, 3, 4]);
        var byId = pts.ToDictionary(p => p.PlayerId);
        Assert.Equal(3, byId[1].Points);
        Assert.Equal(1, byId[2].Points);
        Assert.Equal(1, byId[3].Points);
        Assert.Equal(0, byId[4].Points);
        Assert.Equal(2, byId[3].Place);
        Assert.Equal(4, byId[4].Place);
    }

    [Fact]
    public void All_tied_score_zero_and_places_are_normalized()
    {
        var pts = Scoring.RoundPoints([new(1, 5), new(2, 5), new(3, 9)], [1, 2, 3]);
        Assert.All(pts.Where(p => p.PlayerId != 3), p => Assert.Equal((1, 1), (p.Place, p.Points)));
        Assert.Equal((3, 0), (pts.Single(p => p.PlayerId == 3).Place, pts.Single(p => p.PlayerId == 3).Points));
    }

    [Fact]
    public void Missing_participants_count_as_last_and_strangers_are_ignored()
    {
        var pts = Scoring.RoundPoints([new(1, 1), new(99, 1)], [1, 2, 3]);
        Assert.Equal(3, pts.Count);
        Assert.Equal(2, pts.Single(p => p.PlayerId == 1).Points);
        Assert.Equal(0, pts.Single(p => p.PlayerId == 2).Points);
        Assert.Equal(0, pts.Single(p => p.PlayerId == 3).Points);
    }

    [Fact]
    public void Ranking_total_then_squares_then_join_order()
    {
        // A: 3+1 = 4 (squares 10); B: 2+2 = 4 (squares 8); C: 4+0 = 4 (squares 16, joined last); D: 4+0 joined before C.
        var a = new PlayerState { Id = 1, Name = "A", AvatarId = "a", JoinSeq = 1, RoundPoints = { [0] = 3, [1] = 1 } };
        var b = new PlayerState { Id = 2, Name = "B", AvatarId = "b", JoinSeq = 2, RoundPoints = { [0] = 2, [1] = 2 } };
        var c = new PlayerState { Id = 3, Name = "C", AvatarId = "c", JoinSeq = 4, RoundPoints = { [0] = 4, [1] = 0 } };
        var d = new PlayerState { Id = 4, Name = "D", AvatarId = "d", JoinSeq = 3, RoundPoints = { [0] = 4 } };
        var e = new PlayerState { Id = 5, Name = "E", AvatarId = "e", JoinSeq = 0, RoundPoints = { [0] = 5 } };
        var rank = Scoring.Rank([a, b, c, d, e]).Select(p => p.Name!).ToArray();
        Assert.Equal(["E", "D", "C", "A", "B"], rank);
    }

    [Fact]
    public void Late_joiner_earns_nothing_for_missed_rounds_and_loses_ties_by_join_time()
    {
        var points = new Dictionary<int, int>();
        CoreFakeMinigame? current = null;
        var opt = CoreKit.Options(onCreate: g => { current = g; g.FixedPlace = id => id == 1 ? 1 : 2; });
        var s = CoreKit.NewSession(rounds: 3, options: opt);
        var p1 = s.Join("Ann");
        var p2 = s.Join("Bob");
        Assert.True(s.Start());
        s.PlayRound(); // round 1: Ann 1 point, Bob 0

        var late = s.Join("Cid");
        Assert.True(late.Late);
        Assert.DoesNotContain(late.Id, s.State.Participants);
        s.Next();
        s.RunUntil(x => x.Phase == Phase.Practice);
        Assert.Contains(late.Id, s.State.Participants);
        Assert.False(late.Late);
        s.ReadyAll();
        s.RunUntil(x => x.Phase == Phase.RoundResults);
        Assert.False(late.RoundPoints.ContainsKey(0));
        Assert.Equal(0, late.RoundPoints[1]);
        // Bob and Cid tie on 0 points and 0 squares in round 2; Bob joined first.
        var ranking = s.Ranking().Select(p => p.Name!).ToArray();
        Assert.Equal(["Ann", "Bob", "Cid"], ranking);
        var view = s.GetView();
        var cidView = view.Players.Single(p => p.Id == late.Id);
        Assert.Null(cidView.RoundPoints[0]);
        Assert.Equal(0, cidView.RoundPoints[1]);
        Assert.Equal(3, cidView.Rank);
    }
}
