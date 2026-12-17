using PartyElephant.Core;

namespace PartyElephant.Tests;

/// <summary>Santa's Bonus Sack: extra gifts given away by weighted draw during the exchange.</summary>
public class CoreBonusSackTests
{
    /// <summary>P0 best … P(n-1) worst; white elephant order is P(n-1) … P0.</summary>
    private static (Session s, List<PlayerState> p) AtWhiteElephant(int n = 6, int bonus = 2)
    {
        var opt = CoreKit.Options(onCreate: g => g.FixedPlace = id => id);
        var s = CoreKit.NewSession(options: opt,
            settings: CoreKit.Settings(1) with { WhiteElephant = true, BonusGifts = bonus });
        var p = Enumerable.Range(0, n).Select(i => s.Join("P" + i)).ToList();
        s.Start();
        s.PlayRound();
        s.Next();
        s.Next();
        Assert.Equal(Phase.WhiteElephant, s.Phase);
        return (s, p);
    }

    private static WhiteElephantState We(Session s) => s.State.WhiteElephant!;

    private static void UnwrapCurrent(Session s)
    {
        Assert.Equal(WeTurnState.Choosing, We(s).Turn);
        Assert.True(s.WeUnwrap(We(s).Current!.Value));
        Assert.NotNull(s.AcceptPhoto(null));
    }

    /// <summary>Runs the reveal countdown out and photographs the bonus gift; returns the winner.</summary>
    private static int SettleBonus(Session s)
    {
        Assert.Equal(WeTurnState.BonusDraw, We(s).Turn);
        int winner = We(s).BonusWinnerId!.Value;
        for (int i = 0; i < Session.BonusRevealSeconds * 60 + 5 && We(s).Turn == WeTurnState.BonusDraw; i++) s.Tick();
        Assert.Equal(WeTurnState.AwaitingPhoto, We(s).Turn);
        Assert.True(We(s).BonusPending);
        var acc = s.AcceptPhoto(null);
        Assert.NotNull(acc);
        var gift = We(s).Gifts.Single(g => g.Id == acc!.GiftId);
        Assert.True(gift.Bonus);
        Assert.Equal(winner, gift.OwnerId);
        return winner;
    }

    [Fact]
    public void Drops_are_spread_over_the_exchange_and_resume_it()
    {
        var (s, _) = AtWhiteElephant(n: 6, bonus: 2); // thresholds: after 2 and 4 unwraps
        UnwrapCurrent(s);
        Assert.Equal(WeTurnState.Choosing, We(s).Turn);
        UnwrapCurrent(s);
        Assert.Equal(WeTurnState.BonusDraw, We(s).Turn);
        Assert.Contains(s.DrainEvents(), e => e.Name == "bonusDraw");
        var view = s.GetWhiteElephantView()!;
        Assert.NotNull(view.BonusWeights);
        Assert.Contains(We(s).BonusWinnerId!.Value, view.BonusWeights!.Keys); // odds include the winner
        Assert.Equal(6, view.BonusWeights.Count);
        int w1 = SettleBonus(s);
        Assert.Equal(WeTurnState.Choosing, We(s).Turn); // exchange resumes
        UnwrapCurrent(s);
        UnwrapCurrent(s);
        Assert.Equal(WeTurnState.BonusDraw, We(s).Turn);
        int w2 = SettleBonus(s);
        Assert.NotEqual(w1, w2); // one per player
        UnwrapCurrent(s);
        UnwrapCurrent(s);
        Assert.Equal(WeTurnState.Done, We(s).Turn);
        Assert.Equal(Phase.Finished, s.Phase);
        Assert.Equal(0, We(s).BonusRemaining);
        Assert.Equal(2, We(s).Gifts.Count(g => g.Bonus));
        Assert.Equal(6, We(s).Gifts.Count(g => !g.Bonus));
        var h = s.BuildHistory();
        Assert.Equal(2, h.Gifts.Count(g => g.Bonus));
    }

    [Fact]
    public void Bonus_gift_is_not_stealable_and_winner_still_takes_their_turn()
    {
        var (s, _) = AtWhiteElephant(n: 4, bonus: 3); // first drop after the first unwrap
        UnwrapCurrent(s);
        Assert.Equal(WeTurnState.BonusDraw, We(s).Turn);
        int winner = SettleBonus(s);
        var bonus = We(s).Gifts.Single(g => g.Bonus);
        // Whoever is choosing now cannot steal the bonus gift, and it shows locked.
        Assert.DoesNotContain(bonus.Id, s.StealableGifts());
        Assert.True(s.GetWhiteElephantView()!.Gifts.Single(g => g.GiftId == bonus.Id).Locked);
        // The winner is still in the queue unless they already hold an exchanged gift.
        bool holdsNormal = We(s).Gifts.Any(g => !g.Bonus && g.OwnerId == winner);
        Assert.Equal(!holdsNormal, We(s).Queue.Contains(winner) || We(s).Current == winner);
    }

    [Fact]
    public void Remaining_gifts_are_drawn_at_the_end_of_the_exchange()
    {
        var (s, _) = AtWhiteElephant(n: 3, bonus: 3);
        // Steal chains keep unwraps low; whatever remains must still be given away before Done.
        int guard = 0;
        while (s.Phase == Phase.WhiteElephant && guard++ < 50)
        {
            if (We(s).Turn == WeTurnState.BonusDraw) SettleBonus(s);
            else if (We(s).Turn == WeTurnState.Choosing) UnwrapCurrent(s);
            else break;
        }
        Assert.Equal(Phase.Finished, s.Phase);
        Assert.Equal(3, We(s).Gifts.Count(g => g.Bonus));
        Assert.Equal(3, We(s).BonusWinners.Distinct().Count());
    }

    [Fact]
    public void Weights_favour_worse_rank_cheaper_gift_and_the_robbed()
    {
        var (s, p) = AtWhiteElephant(n: 4, bonus: 0);
        var we = We(s);
        // P3 (worst) unwraps a cheap gift; P2 steals it, P3 unwraps a dear one.
        UnwrapCurrent(s); // P3
        var cheap = we.Gifts.Single();
        Assert.True(s.SetGiftPrice(cheap.Id, cheap.PriceShot,
            new GiftPrice([], 100, 100, 0)));
        Assert.True(s.WeSteal(p[2].Id, cheap.Id)); // P2 holds the cheap gift, P3 robbed once
        UnwrapCurrent(s); // P3 again
        var dear = we.Gifts.First(g => g.Id != cheap.Id);
        Assert.True(s.SetGiftPrice(dear.Id, dear.PriceShot, new GiftPrice([], 1000, 1000, 0)));
        var w = s.BonusWeights();
        Assert.True(w[p[3].Id] > w[p[0].Id], "worst-ranked + robbed should beat best-ranked");
        Assert.True(w[p[2].Id] > w[p[1].Id], "cheaper current gift should beat no gift yet at a better rank");
        Assert.All(w.Values, x => Assert.True(x >= 1));
    }

    [Fact]
    public void Gift_pricing_off_means_price_is_not_a_factor()
    {
        var opt = CoreKit.Options(onCreate: g => g.FixedPlace = id => id);
        var s = CoreKit.NewSession(options: opt,
            settings: CoreKit.Settings(1) with { WhiteElephant = true, BonusGifts = 1, GiftPrices = false });
        var p = Enumerable.Range(0, 4).Select(i => s.Join("P" + i)).ToList();
        s.Start(); s.PlayRound(); s.Next(); s.Next();
        Assert.Equal(Phase.WhiteElephant, s.Phase);
        UnwrapCurrent(s); // P3 holds a gift with a (would-be) cheap estimate
        var g = We(s).Gifts.Single();
        Assert.True(s.SetGiftPrice(g.Id, g.PriceShot, new GiftPrice([], 10, 10, 0)));
        var w = s.BonusWeights();
        // Only rank separates them: P3 (worst) vs P0 (best) differ by exactly the rank part (2).
        Assert.Equal(2.0, w[p[3].Id] - w[p[0].Id], 6);
        // Turning pricing on makes the price count: P3's gift is the only priced one, so it is the
        // dearest (price part 0) while P0 has no gift yet (middle, price part 1).
        s.ChangeSettings(s.Settings with { GiftPrices = true });
        var w2 = s.BonusWeights();
        Assert.Equal(1.0, w2[p[3].Id] - w2[p[0].Id], 6);
    }

    [Fact]
    public void Host_cancel_returns_the_gift_to_the_sack()
    {
        var (s, _) = AtWhiteElephant(n: 4, bonus: 1); // threshold: after 2 unwraps
        UnwrapCurrent(s);
        UnwrapCurrent(s);
        Assert.Equal(WeTurnState.BonusDraw, We(s).Turn);
        Assert.True(s.WeCancelTurn()); // skip the reveal
        Assert.Equal(WeTurnState.AwaitingPhoto, We(s).Turn);
        Assert.True(We(s).BonusPending);
        Assert.True(s.WeCancelTurn()); // cancel the bonus photo: back into the sack
        Assert.Equal(1, We(s).BonusRemaining);
        Assert.Empty(We(s).BonusWinners);
        Assert.Equal(WeTurnState.Choosing, We(s).Turn);
    }

    [Fact]
    public void Winner_quitting_redraws_for_someone_else()
    {
        var (s, _) = AtWhiteElephant(n: 5, bonus: 1); // threshold: after 3 unwraps
        UnwrapCurrent(s);
        UnwrapCurrent(s);
        UnwrapCurrent(s);
        Assert.Equal(WeTurnState.BonusDraw, We(s).Turn);
        int winner = We(s).BonusWinnerId!.Value;
        s.Quit(winner);
        // Either redrawn at once (still due) or back to choosing with the gift in the sack.
        Assert.DoesNotContain(winner, We(s).BonusWinners);
        if (We(s).Turn == WeTurnState.BonusDraw)
        {
            Assert.NotEqual(winner, We(s).BonusWinnerId);
            SettleBonus(s);
        }
        else Assert.Equal(1, We(s).BonusRemaining);
    }

    [Fact]
    public void Changing_the_count_mid_exchange_tops_up_the_sack()
    {
        var (s, _) = AtWhiteElephant(n: 4, bonus: 0);
        UnwrapCurrent(s);
        Assert.Equal(WeTurnState.Choosing, We(s).Turn);
        s.ChangeSettings(s.Settings with { BonusGifts = 2 });
        Assert.Equal(2, We(s).BonusRemaining);
        int guard = 0;
        while (s.Phase == Phase.WhiteElephant && guard++ < 50)
        {
            if (We(s).Turn == WeTurnState.BonusDraw) SettleBonus(s);
            else if (We(s).Turn == WeTurnState.Choosing) UnwrapCurrent(s);
            else break;
        }
        Assert.Equal(Phase.Finished, s.Phase);
        Assert.Equal(2, We(s).Gifts.Count(g => g.Bonus));
    }

    [Fact]
    public void No_bonus_gifts_by_default()
    {
        var (s, _) = AtWhiteElephant(n: 3, bonus: 0);
        Assert.Equal(0, We(s).BonusRemaining);
        UnwrapCurrent(s);
        UnwrapCurrent(s);
        UnwrapCurrent(s);
        Assert.Equal(Phase.Finished, s.Phase);
        Assert.DoesNotContain(We(s).Gifts, g => g.Bonus);
    }
}
