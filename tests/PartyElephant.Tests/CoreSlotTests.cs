using PartyElephant.Core;

namespace PartyElephant.Tests;

public class CoreSlotTests
{
    [Fact]
    public void Slots_are_lowest_free_stable_through_the_game_and_match_minigame_slots()
    {
        CoreFakeMinigame? game = null;
        var s = CoreKit.NewSession(rounds: 3, options: CoreKit.Options(onCreate: g => game = g));
        var a = s.Join("A"); var b = s.Join("B"); var c = s.Join("C");
        Assert.Equal([0, 1, 2], new[] { a.Slot, b.Slot, c.Slot });
        s.Quit(b.Id);                         // leaving in the lobby frees the slot
        var d = s.Join("D");
        Assert.Equal(1, d.Slot);
        s.Start();
        var e = s.Join("E");                  // late joiner
        Assert.Equal(3, e.Slot);
        s.PlayRound();
        s.Quit(c.Id);                         // quitting in a game keeps the slot
        var f = s.Join("F");
        Assert.Equal(4, f.Slot);
        Assert.Equal(2, c.Slot);
        s.SetConnected(a.Id, false);          // away keeps it too
        s.Hello("key-A");
        Assert.Equal(0, a.Slot);
        s.Next();
        s.RunUntil(x => x.Phase == Phase.Practice);
        var view = s.GetView().Players.ToDictionary(p => p.Id, p => p.Slot);
        Assert.All(game!.Roster, mp => Assert.Equal(view[mp.PlayerId], mp.Slot));
        Assert.Equal(2, view[c.Id]);
        var r = Session.FromJson(s.ToJson(), CoreKit.Options());
        Assert.Equal(view, r.GetView().Players.ToDictionary(p => p.Id, p => p.Slot));
    }

    [Fact]
    public void New_game_repacks_connected_players_by_join_order()
    {
        var s = CoreKit.NewSession(settings: CoreKit.Settings(1) with { WhiteElephant = false });
        var a = s.Join("A"); var b = s.Join("B"); var c = s.Join("C");
        s.Start();
        s.PlayRound();
        s.Quit(a.Id);
        s.Next(); s.Next();
        s.NewGame();
        Assert.Equal([(b.Id, 0), (c.Id, 1)], s.Players.Select(p => (p.Id, p.Slot)));
        Assert.Equal(2, s.Join("D").Slot);
    }

    [Fact]
    public void Bots_take_real_exclusive_avatars_deterministically()
    {
        string[] catalog = ["f-cute-01", "f-cute-02", "m-cool-01", "m-evil-01"];
        Session Make(int seed) => new(CoreKit.Settings(), CoreKit.Options() with { AvatarIds = () => catalog }, seed);
        var s1 = Make(5);
        s1.Join("Ann", "m-cool-01");
        var bots = Enumerable.Range(0, 3).Select(_ => s1.AddBot()!).ToList();
        var firstPicks = bots.Select(b => b.AvatarId).ToList();
        Assert.All(bots, b => Assert.Contains(b.AvatarId, catalog));
        Assert.Equal(4, s1.Players.Select(p => p.AvatarId).Distinct().Count());
        Assert.Equal(["m-cool-01"], s1.TakenAvatars); // phones see bot-held avatars as free
        Assert.All(bots, b => Assert.True(s1.GetPlayerView(b.Id)!.IsBot));
        // A human may take a bot-held avatar: the bot switches (catalog full here, so to bot:N) and the display is told.
        var taken = bots[0].AvatarId!;
        var bob = s1.Hello("k2", "Bob", taken);
        Assert.Empty(bob.Rejects);
        Assert.Equal(taken, bob.Player!.AvatarId);
        Assert.StartsWith(Session.BotAvatarPrefix, bots[0].AvatarId);
        Assert.Contains(s1.DrainEvents(), e => e.Name == "botAvatarChanged");
        var s2 = Make(5);
        s2.Join("Ann", "m-cool-01");
        Assert.Equal(firstPicks, Enumerable.Range(0, 3).Select(_ => s2.AddBot()!.AvatarId)); // deterministic
    }
}
