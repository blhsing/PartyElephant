using PartyElephant.Core;

namespace PartyElephant.Tests;

public class CoreJumpInTests
{
    /// <summary>P0 best … P(n-1) worst; white elephant with a jump-in countdown of <paramref name="seconds"/>.</summary>
    private static (Session s, List<PlayerState> p) AtWhiteElephant(int n = 4, int seconds = 5)
    {
        var opt = CoreKit.Options(onCreate: g => g.FixedPlace = id => id);
        var s = CoreKit.NewSession(options: opt, settings: CoreKit.Settings(1) with { JumpInSeconds = seconds });
        var p = Enumerable.Range(0, n).Select(i => s.Join("P" + i)).ToList();
        s.Start();
        s.PlayRound();
        s.Next();
        s.Next();
        Assert.Equal(Phase.WhiteElephant, s.Phase);
        return (s, p);
    }

    private static string Unwrap(Session s, int id)
    {
        Assert.True(s.WeUnwrap(id));
        return s.AcceptPhoto(null)!.GiftId;
    }

    private static WhiteElephantState We(Session s) => s.State.WhiteElephant!;

    [Fact]
    public void Window_opens_before_the_first_turn_and_expires_to_the_next_in_line()
    {
        var (s, p) = AtWhiteElephant();
        Assert.Equal(WeTurnState.JumpWindow, We(s).Turn);
        Assert.Null(We(s).Current);
        var v = s.GetWhiteElephantView()!;
        Assert.Equal(p[3].Id, v.NextInLineId);
        Assert.Equal([p[2].Id, p[1].Id, p[0].Id], v.JumpEligible);
        Assert.Equal(5, v.JumpSecondsLeft!.Value, 1);
        Assert.False(v.CanUnwrap);
        Assert.Contains(s.DrainEvents(), e => e.Name == "weJumpWindow");
        for (int i = 0; i < 5 * 60; i++) s.Tick();
        Assert.Equal(p[3].Id, We(s).Current);
        Assert.Equal(WeTurnState.Choosing, We(s).Turn);
    }

    [Fact]
    public void First_request_wins_and_the_jumpers_later_turn_is_consumed()
    {
        var (s, p) = AtWhiteElephant();
        // Two requests arrive in the same tick: the first one processed wins.
        Assert.Null(s.WeJump(p[1].Id));
        Assert.Equal("taken", s.WeJump(p[0].Id));
        Assert.Equal("taken", s.WeJump(p[2].Id));
        Assert.Equal(p[1].Id, We(s).Current);
        Assert.Equal(p[1].Id, s.GetWhiteElephantView()!.JumpedBy);
        Assert.Equal(p[3].Id, s.GetWhiteElephantView()!.JumpedOver);
        Assert.DoesNotContain(p[1].Id, We(s).Queue);
        Assert.Contains(s.DrainEvents(), e => e.Name == "weJumped");

        Unwrap(s, p[1].Id);
        // The skipped player stays next in line; a new countdown starts; the jumper is no longer eligible.
        Assert.Equal(WeTurnState.JumpWindow, We(s).Turn);
        Assert.Equal(p[3].Id, We(s).NextInLine);
        Assert.Equal([p[2].Id, p[0].Id], s.JumpEligible(p[3].Id));
        Assert.Equal("notEligible", s.WeJump(p[1].Id));
    }

    [Fact]
    public void Ineligible_requests_are_rejected()
    {
        var (s, p) = AtWhiteElephant();
        Assert.Equal("notEligible", s.WeJump(p[3].Id)); // the next player themself
        s.Quit(p[0].Id);
        Assert.Equal("notEligible", s.WeJump(p[0].Id)); // quit
        s.WeSkipCountdown();
        var g = Unwrap(s, p[3].Id);
        // Next is P2: P3 ranks lower and has had a turn.
        Assert.Equal(p[2].Id, We(s).NextInLine);
        Assert.Equal("notEligible", s.WeJump(p[3].Id));
        s.WeSkipCountdown();
        // A robbed player goes next with no countdown, so nobody can jump in.
        Assert.True(s.WeSteal(p[2].Id, g));
        Assert.Equal(p[3].Id, We(s).Current);
        Assert.Equal(WeTurnState.Choosing, We(s).Turn);
        Assert.Equal("notOpen", s.WeJump(p[1].Id));
    }

    [Fact]
    public void Lower_ranked_player_still_waiting_cannot_jump()
    {
        var (s, p) = AtWhiteElephant();
        s.WeSkipCountdown();
        Assert.True(s.WeCancelTurn()); // host skips P3 to the end of the queue
        Assert.Equal(WeTurnState.JumpWindow, We(s).Turn);
        Assert.Equal(p[2].Id, We(s).NextInLine);
        Assert.Equal("notEligible", s.WeJump(p[3].Id));
        Assert.Null(s.WeJump(p[0].Id));
    }

    [Fact]
    public void Zero_means_no_window_and_best_ranked_next_gets_none()
    {
        var (s, p) = AtWhiteElephant(seconds: 0);
        Assert.Equal(p[3].Id, We(s).Current);
        Assert.Equal("notOpen", s.WeJump(p[0].Id));

        var (s2, q) = AtWhiteElephant(n: 2);
        s2.WeSkipCountdown();
        Unwrap(s2, q[1].Id);
        Assert.Equal(q[0].Id, We(s2).Current); // the best-ranked player is next: nobody can jump ahead
    }

    [Fact]
    public void Setting_changes_apply_mid_exchange()
    {
        var (s, p) = AtWhiteElephant(seconds: 5);
        s.ChangeSettings(s.Settings with { JumpInSeconds = 0 });
        s.Tick();
        Assert.Equal(p[3].Id, We(s).Current); // turning it off ends the running window
        Unwrap(s, p[3].Id);
        Assert.Equal(p[2].Id, We(s).Current);
        s.ChangeSettings(s.Settings with { JumpInSeconds = 2 });
        Unwrap(s, p[2].Id);
        Assert.Equal(WeTurnState.JumpWindow, We(s).Turn);
        Assert.Equal(2, s.GetWhiteElephantView()!.JumpSecondsLeft!.Value, 1);
        s.ChangeSettings(s.Settings with { JumpInSeconds = 1 }); // shortening clamps the running window
        for (int i = 0; i < 61; i++) s.Tick();
        Assert.Equal(p[1].Id, We(s).Current);
    }

    [Fact]
    public void Pause_freezes_the_countdown_and_restore_restarts_it()
    {
        var (s, p) = AtWhiteElephant(seconds: 5);
        for (int i = 0; i < 120; i++) s.Tick();
        s.Pause();
        for (int i = 0; i < 600; i++) s.Tick();
        Assert.Equal(WeTurnState.JumpWindow, We(s).Turn);
        var r = Session.FromJson(s.ToJson(), CoreKit.Options());
        Assert.Equal(WeTurnState.JumpWindow, r.State.WhiteElephant!.Turn);
        Assert.Equal(5 * 60, r.State.WhiteElephant.JumpTicks);
        foreach (var pl in p) r.Hello("key-" + pl.Name);
        r.Resume();
        Assert.Null(r.WeJump(p[0].Id));
        Assert.Equal(p[0].Id, r.State.WhiteElephant.Current);
    }
}
