using PartyElephant.Core;
using PartyElephant.Core.Broadcast;
using PartyElephant.Game.Commentary;

namespace PartyElephant.Tests;

/// <summary>The moment tracker of the live broadcast (plan 4.6), driven by real sessions.</summary>
public class GameMomentTests
{
    private static string Name(string id) => "Game " + id;

    private static List<MomentKind> Kinds(IEnumerable<Moment> ms) => ms.Select(m => m.Kind).ToList();

    private static Session Lobby(int rounds = 1, bool we = false)
    {
        var opt = CoreKit.Options(onCreate: g => g.FixedPlace = id => id);
        return CoreKit.NewSession(options: opt, settings: CoreKit.Settings(rounds) with { WhiteElephant = we });
    }

    [Fact]
    public void Greeting_once_when_the_lobby_is_empty_then_welcomes_by_name_after_a_short_settle()
    {
        var s = Lobby();
        var t = new MomentTracker(Name);
        Assert.Equal([MomentKind.LobbyGreeting], Kinds(t.Observe(s.GetView(), 0, true)));
        Assert.Empty(t.Observe(s.GetView(), 1, true));                    // only once
        s.Join("小艾");
        Assert.Empty(t.Observe(s.GetView(), 2, true));                    // waits to see whether others join
        s.Join("阿斌");
        var m = t.Observe(s.GetView(), 3.6, true).Single();
        Assert.Equal(MomentKind.Welcome, m.Kind);
        Assert.Equal(["小艾", "阿斌"], m.Names);                          // joiners together
        Assert.Empty(t.Observe(s.GetView(), 4, true));                    // nobody twice
        s.Join("電電");
        Assert.Empty(t.Observe(s.GetView(), 5, true));                    // a gap between welcomes
        Assert.Equal(["電電"], t.Observe(s.GetView(), 9.8, true).Single().Names);
    }

    [Fact]
    public void Players_already_there_are_not_welcomed_and_a_demo_opened_with_them_is_not_either()
    {
        var s = Lobby();
        s.Join("小艾");
        var t = new MomentTracker(Name);
        Assert.Empty(t.Observe(s.GetView(), 0, true));                    // the TV opened with someone in: no greeting, no welcome
        Assert.Empty(t.Observe(s.GetView(), 3, true));
        var d = new MomentTracker(Name);
        var v = s.GetView() with { Demo = true };
        Assert.Empty(d.Observe(v, 0, true));
    }

    [Fact]
    public void Not_allowed_means_no_moment_and_the_greeting_is_still_owed_afterwards()
    {
        var s = Lobby();
        var t = new MomentTracker(Name);
        Assert.Empty(t.Observe(s.GetView(), 0, false));
        Assert.Empty(t.Observe(s.GetView(), 5, false));
        Assert.Equal([MomentKind.LobbyGreeting], Kinds(t.Observe(s.GetView(), 6, true)));
        s.Join("小艾");
        Assert.Empty(t.Observe(s.GetView(), 7, false));                   // joined while silent: not welcomed later either
        Assert.Empty(t.Observe(s.GetView(), 20, true));
    }

    [Fact]
    public void Before_a_game_and_round_result_once_each_with_the_winner()
    {
        var s = Lobby(rounds: 2);
        var p = new[] { s.Join("小艾"), s.Join("阿斌") };
        var t = new MomentTracker(Name);
        t.Observe(s.GetView(), 0, true);
        s.Start();
        s.RunUntil(x => x.Phase == Phase.Practice);
        var before = t.Observe(s.GetView(), 1, true).Single();
        Assert.Equal(MomentKind.BeforeGame, before.Kind);
        Assert.Equal("Game g1", before.GameName.Replace("g2", "g1").Replace("g3", "g1").Replace("g4", "g1"));
        Assert.Empty(t.Observe(s.GetView(), 1.1, true));
        s.ReadyAll();
        s.RunUntil(x => x.Phase == Phase.RoundResults);
        var res = t.Observe(s.GetView(), 2, true).Single();
        Assert.Equal(MomentKind.RoundResult, res.Kind);
        Assert.Equal("小艾", res.Who);                                    // FixedPlace = id: the first player is first
        Assert.Empty(t.Observe(s.GetView(), 2.1, true));
        s.Next();
        s.RunUntil(x => x.Phase == Phase.Practice);
        Assert.Equal(MomentKind.BeforeGame, t.Observe(s.GetView(), 5, true).Single().Kind);   // the next round
    }

    [Fact]
    public void Podium_third_second_first_on_the_reveal_schedule_then_the_sign_off()
    {
        var s = Lobby(rounds: 1, we: false);
        foreach (var n in new[] { "A", "B", "C", "D" }) s.Join(n);
        var t = new MomentTracker(Name);
        t.Observe(s.GetView(), 0, true);
        s.Start();
        s.PlayRound();
        s.Next();
        Assert.Equal(Phase.Podium, s.Phase);
        Assert.DoesNotContain(t.Observe(s.GetView(), 10, true), m => m.Kind is MomentKind.PodiumThird or MomentKind.PodiumSecond or MomentKind.PodiumFirst);
        var got = new List<Moment>();
        foreach (var at in new[] { 10.5, 11.0, 12.5, 13.0, 14.5, 20.0 }) got.AddRange(t.Observe(s.GetView(), at, true));
        Assert.Equal([MomentKind.PodiumThird, MomentKind.PodiumSecond, MomentKind.PodiumFirst], Kinds(got));
        Assert.Equal([3, 2, 1], got.Select(m => m.Place));
        var ranking = s.GetView().Players.OrderBy(p => p.Rank).Select(p => p.Name).ToList();
        Assert.Equal([ranking[2], ranking[1], ranking[0]], got.Select(m => m.Who));
        s.Next();
        Assert.Equal(Phase.Finished, s.Phase);
        Assert.Equal([MomentKind.SignOff], Kinds(t.Observe(s.GetView(), 30, true)));
        Assert.Empty(t.Observe(s.GetView(), 31, true));
    }

    [Fact]
    public void Gift_picker_and_steal_moments_come_from_the_gift_exchange()
    {
        var s = Lobby(rounds: 1, we: true);
        var p = Enumerable.Range(0, 3).Select(i => s.Join("P" + i)).ToList();
        var t = new MomentTracker(Name);
        t.Observe(s.GetView(), 0, true);
        s.Start();
        s.PlayRound();
        s.Next(); s.Next();
        Assert.Equal(Phase.WhiteElephant, s.Phase);
        var first = t.Observe(s.GetView(), 100, true).Single();
        Assert.Equal(MomentKind.GiftPicker, first.Kind);
        Assert.Equal(s.GetView().Players.First(x => x.Id == s.State.WhiteElephant!.Current).Name, first.Who);
        int cur = s.State.WhiteElephant!.Current!.Value;
        Assert.True(s.WeUnwrap(cur));
        var acc = s.AcceptPhoto(null)!;
        var next = t.Observe(s.GetView(), 101, true).Single();           // the next player is up
        Assert.Equal(MomentKind.GiftPicker, next.Kind);
        int thief = s.State.WhiteElephant!.Current!.Value;
        Assert.True(s.WeSteal(thief, acc.GiftId));
        var after = t.Observe(s.GetView(), 102, true);
        var steal = after.Single(m => m.Kind == MomentKind.GiftSteal);
        string Who(int id) => s.GetView().Players.First(x => x.Id == id).Name;
        Assert.Equal(Who(thief), steal.Who);
        Assert.Equal(Who(cur), steal.Other);
        Assert.DoesNotContain(t.Observe(s.GetView(), 103, true), m => m.Kind == MomentKind.GiftSteal);
    }
}
