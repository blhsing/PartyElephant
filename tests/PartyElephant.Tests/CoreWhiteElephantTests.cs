using PartyElephant.Core;

namespace PartyElephant.Tests;

public class CoreWhiteElephantTests
{
    /// <summary>Players P0..Pn-1 where P0 wins every round and P(n-1) is last → WE order is Pn-1 … P0.</summary>
    private static (Session s, List<PlayerState> players) AtWhiteElephant(int n = 4, int stealLimit = 2,
        StealLimitScope scope = StealLimitScope.PerOwner, Action<Session, List<PlayerState>>? beforePodium = null)
    {
        var opt = CoreKit.Options(onCreate: g => g.FixedPlace = id => id);
        var settings = CoreKit.Settings(1) with { StealLimit = stealLimit, StealLimitScope = scope, WhiteElephant = true };
        var s = CoreKit.NewSession(options: opt, settings: settings);
        var players = Enumerable.Range(0, n).Select(i => s.Join("P" + i)).ToList();
        s.Start();
        s.PlayRound();
        beforePodium?.Invoke(s, players);
        s.Next();
        Assert.Equal(Phase.Podium, s.Phase);
        s.Next();
        Assert.Equal(Phase.WhiteElephant, s.Phase);
        return (s, players);
    }

    private static string Unwrap(Session s, int playerId)
    {
        Assert.True(s.WeUnwrap(playerId));
        Assert.Equal(WeTurnState.AwaitingPhoto, s.State.WhiteElephant!.Turn);
        var acc = s.AcceptPhoto(fromPlayerId: null);
        Assert.NotNull(acc);
        Assert.False(acc!.Retake);
        return acc.GiftId;
    }

    [Fact]
    public void Worst_ranked_goes_first_and_unwrap_waits_for_a_photo()
    {
        var (s, p) = AtWhiteElephant();
        var we = s.State.WhiteElephant!;
        Assert.Equal(p.Select(x => x.Id).Reverse(), we.Order);
        Assert.Equal(p[3].Id, we.Current);
        Assert.Null(s.AcceptPhoto(p[0].Id)); // nobody asked for a photo yet
        Assert.False(s.WeUnwrap(p[0].Id));  // not their turn
        var g = Unwrap(s, p[3].Id);
        Assert.Equal(p[3].Id, we.Gifts.Single().OwnerId);
        Assert.Equal(p[2].Id, we.Current);
        Assert.StartsWith(s.State.GameId, g);
    }

    [Fact]
    public void Robbed_player_goes_next_and_cannot_steal_back_immediately()
    {
        var (s, p) = AtWhiteElephant();
        var g1 = Unwrap(s, p[3].Id);
        Assert.True(s.WeSteal(p[2].Id, g1));
        var we = s.State.WhiteElephant!;
        Assert.Equal(p[3].Id, we.Current);
        Assert.Equal(g1, s.GetWhiteElephantView()!.ForbiddenGiftId);
        Assert.DoesNotContain(g1, s.StealableGifts());
        Assert.False(s.WeSteal(p[3].Id, g1));
        Unwrap(s, p[3].Id);
        Assert.Equal(p[1].Id, we.Current); // chain over: next fresh turn
        // In a new chain the old gift may be stolen back.
        Assert.Contains(g1, s.StealableGifts());
    }

    [Fact]
    public void Per_gift_limit_locks_gift_after_n_steals()
    {
        var (s, p) = AtWhiteElephant(n: 4, stealLimit: 1, scope: StealLimitScope.PerGift);
        var g1 = Unwrap(s, p[3].Id);          // P3 has g1
        Assert.True(s.WeSteal(p[2].Id, g1));  // P2 takes g1 (1 steal) → locked
        Assert.True(s.GetWhiteElephantView()!.Gifts.Single().Locked);
        var g2 = Unwrap(s, p[3].Id);          // P3 unwraps g2
        Assert.DoesNotContain(g1, s.StealableGifts()); // P1's turn: g1 locked
        Assert.Contains(g2, s.StealableGifts());
    }

    [Fact]
    public void Per_owner_limit_protects_a_player_robbed_n_times()
    {
        var (s, p) = AtWhiteElephant(n: 5, stealLimit: 1, scope: StealLimitScope.PerOwner);
        var we = s.State.WhiteElephant!;
        var g1 = Unwrap(s, p[4].Id);          // P4: g1
        Assert.True(s.WeSteal(p[3].Id, g1));  // P4 robbed once → P4's future gift is locked; g1 now with P3 (P3 never robbed)
        var g2 = Unwrap(s, p[4].Id);          // P4: g2 (P4 already robbed once → g2 locked)
        Assert.Equal(p[2].Id, we.Current);
        var stealable = s.StealableGifts();
        Assert.Contains(g1, stealable);
        Assert.DoesNotContain(g2, stealable);
        Assert.True(s.GetWhiteElephantView()!.Gifts.Single(g => g.GiftId == g2).Locked);
    }

    [Fact]
    public void Lowering_the_steal_limit_mid_exchange_locks_gifts()
    {
        var (s, p) = AtWhiteElephant(n: 4, stealLimit: 3, scope: StealLimitScope.PerGift);
        var g1 = Unwrap(s, p[3].Id);
        s.WeSteal(p[2].Id, g1);
        Unwrap(s, p[3].Id);
        Assert.Contains(g1, s.StealableGifts());
        s.ChangeSettings(s.Settings with { StealLimit = 1 });
        Assert.DoesNotContain(g1, s.StealableGifts());
    }

    [Fact]
    public void Quitters_are_skipped_and_exchange_finishes_when_everyone_has_a_gift()
    {
        var (s, p) = AtWhiteElephant(n: 4, beforePodium: (s, p) => s.Quit(p[2].Id));
        var we = s.State.WhiteElephant!;
        Assert.DoesNotContain(p[2].Id, we.Order);
        Unwrap(s, p[3].Id);
        Assert.Equal(p[1].Id, we.Current);
        Unwrap(s, p[1].Id);
        s.Quit(p[0].Id); // current player quits during the exchange
        Assert.Equal(WeTurnState.Done, we.Turn);
        Assert.Equal(Phase.Finished, s.Phase);
        var h = s.BuildHistory();
        Assert.Equal(2, h.Gifts.Count);
        Assert.All(h.Gifts, g => Assert.Equal(g.GiftId, g.PhotoId));
    }

    [Fact]
    public void Robbed_player_who_quit_ends_the_chain()
    {
        var (s, p) = AtWhiteElephant(n: 4);
        var g1 = Unwrap(s, p[3].Id);
        s.Quit(p[3].Id);
        Assert.True(s.WeSteal(p[2].Id, g1));
        Assert.Equal(p[1].Id, s.State.WhiteElephant!.Current);
    }

    [Fact]
    public void Retake_replaces_the_photo_of_the_selected_gift_first()
    {
        var (s, p) = AtWhiteElephant();
        var g1 = Unwrap(s, p[3].Id);
        Assert.True(s.RequestRetake(g1));
        Assert.True(s.WeUnwrap(p[2].Id));
        var acc = s.AcceptPhoto(p[0].Id)!;
        Assert.True(acc.Retake);
        Assert.Equal(g1, acc.GiftId);
        Assert.Equal(2, acc.PhotoVersion);
        var acc2 = s.AcceptPhoto(p[0].Id)!; // the pending unwrap gets the next photo
        Assert.False(acc2.Retake);
        Assert.Equal(p[2].Id, s.State.WhiteElephant!.Gifts.Single(g => g.Id == acc2.GiftId).OwnerId);
        Assert.False(s.RequestRetake("nope"));
    }

    [Fact]
    public void Host_cancel_returns_to_choosing_or_skips()
    {
        var (s, p) = AtWhiteElephant();
        Assert.True(s.WeUnwrap(p[3].Id));
        Assert.True(s.WeCancelTurn());
        Assert.Equal(WeTurnState.Choosing, s.State.WhiteElephant!.Turn);
        Assert.True(s.WeCancelTurn());
        Assert.Equal(p[2].Id, s.State.WhiteElephant.Current);
        Assert.Equal(p[3].Id, s.State.WhiteElephant.Queue.Last());
    }

    [Fact]
    public void No_white_elephant_goes_straight_to_finished()
    {
        var s = CoreKit.NewSession(settings: CoreKit.Settings(1) with { WhiteElephant = false });
        s.Join("A");
        s.Start();
        s.PlayRound();
        s.Next();
        s.Next();
        Assert.Equal(Phase.Finished, s.Phase);
        Assert.Null(s.State.WhiteElephant);
    }
}
