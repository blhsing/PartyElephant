using PartyElephant.Core;

namespace PartyElephant.Tests;

public class CorePlayerTests
{
    [Theory]
    [InlineData("Ben", "ben ")]
    [InlineData("Ben", "Ｂｅｎ")]
    [InlineData("Ben", "  BEN")]
    [InlineData("小明", " 小明　")]
    [InlineData("ｶﾀｶ", "カタカ")] // 4 full-width katakana would exceed the width budget
    public void Names_clash_ignoring_case_spaces_and_width(string a, string b)
    {
        Assert.True(NameRules.Same(a, b));
        var s = CoreKit.NewSession();
        s.Join(a, "a1", "k1");
        var r = s.Hello("k2", b, "a2");
        Assert.Contains(RejectReason.NameTaken, r.Rejects);
        Assert.Null(r.Player!.Name);
        Assert.False(r.Player.Registered);
        Assert.True(s.IsNameTaken(b));
    }

    [Fact]
    public void Names_are_cleaned_and_limited()
    {
        Assert.Equal("A B", NameRules.Clean("  A   B \t"));
        Assert.Equal(NameRules.MaxLength, NameRules.Clean(new string('x', 40)).Length);
        Assert.False(NameRules.IsValid("   "));
    }

    [Fact]
    public void Avatars_are_exclusive_and_repicking_frees_the_old_one()
    {
        var s = CoreKit.NewSession();
        var a = s.Join("Ann", "cat");
        var r = s.Hello("kb", "Bob", "cat");
        Assert.Contains(RejectReason.AvatarTaken, r.Rejects);
        var b = r.Player!;
        Assert.Null(b.AvatarId);
        Assert.Null(s.SetAvatar(a.Id, "dog"));
        Assert.Null(s.SetAvatar(b.Id, "cat"));
        Assert.True(b.Registered);
        Assert.Equal(RejectReason.AvatarTaken, s.SetAvatar(a.Id, "cat"));
        Assert.Contains("dog", s.TakenAvatars);
        Assert.Equal(RejectReason.Invalid, s.SetAvatar(a.Id, "bot:1"));
    }

    [Fact]
    public void Rename_locks_at_start_but_late_joiner_may_edit_while_waiting()
    {
        var s = CoreKit.NewSession();
        var a = s.Join("Ann");
        Assert.Null(s.SetName(a.Id, "Annie"));
        Assert.True(s.Start());
        Assert.Equal(RejectReason.Locked, s.SetName(a.Id, "Anne"));
        Assert.Equal(RejectReason.Locked, s.SetAvatar(a.Id, "zzz"));

        var late = s.Join("Lou");
        Assert.True(late.Late);
        Assert.Null(s.SetName(late.Id, "Louis"));
        Assert.Null(s.SetAvatar(late.Id, "owl"));
        Assert.Equal(RejectReason.NameTaken, s.SetName(late.Id, "ANNIE"));
    }

    [Fact]
    public void Same_key_reconnects_as_same_player()
    {
        var s = CoreKit.NewSession();
        var a = s.Join("Ann");
        s.SetConnected(a.Id, false);
        var r = s.Hello("key-Ann", "Other", "other");
        Assert.Same(a, r.Player);
        Assert.Equal("Ann", a.Name);
        Assert.True(a.Connected);
    }

    [Fact]
    public void Quit_in_lobby_frees_name_and_avatar_quit_in_game_keeps_them()
    {
        var s = CoreKit.NewSession();
        var a = s.Join("Ann", "cat");
        var b = s.Join("Bob", "dog");
        Assert.True(s.Quit(a.Id));
        Assert.Null(s.Player(a.Id));
        Assert.False(s.IsNameTaken("ann"));
        Assert.DoesNotContain("cat", s.TakenAvatars);

        var c = s.Join("Cat", "cat");
        Assert.True(s.Start());
        s.PlayRound();
        Assert.True(s.Quit(b.Id));
        Assert.True(b.Left);
        Assert.Contains("dog", s.TakenAvatars);
        Assert.True(s.IsNameTaken("bob"));
        Assert.Contains(s.Ranking(), p => p.Id == b.Id);
        // Coming back on the same phone: resumes as themselves from the next minigame.
        var r = s.Hello("key-Bob");
        Assert.Same(b, r.Player);
        Assert.True(r.Returned);
        Assert.False(b.Left);
        Assert.True(b.Late);
        _ = c;
    }

    [Fact]
    public void Quit_mid_minigame_counts_as_eliminated_and_keeps_points()
    {
        CoreFakeMinigame? game = null;
        var s = CoreKit.NewSession(rounds: 2, options: CoreKit.Options(durationTicks: 300, onCreate: g => game = g));
        var a = s.Join("Ann");
        var b = s.Join("Bob");
        var c = s.Join("Cid");
        s.Start();
        s.ReadyAll();
        s.RunUntil(x => x.Phase == Phase.Playing);
        s.Quit(c.Id);
        s.RunUntil(x => x.Phase == Phase.RoundResults);
        var last = s.State.Rounds.Single();
        Assert.Equal(3, last.Placements.Count);
        Assert.Equal(3, last.Placements.Single(p => p.PlayerId == c.Id).Place);
        Assert.Equal(0, c.RoundPoints[0]);
        s.Next();
        s.RunUntil(x => x.Phase == Phase.Practice);
        Assert.DoesNotContain(c.Id, s.State.Participants);
        Assert.Equal(2, game!.Players.Count);
        _ = (a, b);
    }

    [Fact]
    public void Kick_only_while_paused_and_bans_the_phone()
    {
        var s = CoreKit.NewSession();
        var a = s.Join("Ann");
        var b = s.Join("Bob");
        Assert.False(s.Kick(b.Id));
        s.Pause();
        Assert.True(s.Kick(b.Id));
        Assert.Null(s.Player(b.Id));
        var r = s.Hello("key-Bob", "Bob", "x");
        Assert.Null(r.Player);
        Assert.Equal(RejectReason.Kicked, r.Rejects.Single());
        _ = a;
    }

    [Fact]
    public void A_kicked_lobby_player_can_be_unblocked_and_join_again()
    {
        var s = CoreKit.NewSession();
        s.Join("Ann");
        var b = s.Join("Bob");
        s.Pause();
        Assert.True(s.Kick(b.Id));
        var k = Assert.Single(s.GetView().Kicked!);
        Assert.Equal("Bob", k.Name);
        Assert.True(s.Unkick(k.Id));
        Assert.Empty(s.GetView().Kicked!);
        Assert.False(s.Unkick(k.Id));
        var r = s.Hello("key-Bob", "Bob", "x");
        Assert.NotNull(r.Player);
        Assert.DoesNotContain(RejectReason.Kicked, r.Rejects);
    }

    [Fact]
    public void A_player_kicked_mid_game_comes_back_as_themselves_when_unblocked()
    {
        var s = CoreKit.NewSession();
        s.Join("Ann");
        var b = s.Join("Bob");
        s.Start();
        s.PlayRound();
        int points = b.TotalPoints;
        s.Pause();
        Assert.True(s.Kick(b.Id));
        Assert.Equal(RejectReason.Kicked, s.Hello("key-Bob").Rejects.Single());
        Assert.True(s.Unkick(s.GetView().Kicked!.Single().Id));
        var r = s.Hello("key-Bob");
        Assert.Equal(b.Id, r.Player!.Id);
        Assert.False(r.Player.Left);
        Assert.False(r.Player.Kicked);
        Assert.Equal(points, r.Player.TotalPoints);
    }

    [Fact]
    public void Claim_moves_a_fresh_phone_onto_a_disconnected_player()
    {
        var s = CoreKit.NewSession();
        var a = s.Join("Ann", "cat", "portal-key");
        s.Start();
        s.SetConnected(a.Id, false);
        var fresh = s.Hello("browser-key", "Ann", "cat").Player!;
        Assert.False(fresh.Registered);
        var claimed = s.Claim(fresh.Id, a.Id);
        Assert.Same(a, claimed);
        Assert.Contains("browser-key", a.Keys);
        Assert.Null(s.Player(fresh.Id));
        Assert.Same(a, s.Hello("browser-key").Player);
    }

    [Fact]
    public void Full_game_rejects_new_phones_but_a_lobby_bot_makes_room()
    {
        var s = CoreKit.NewSession();
        for (int i = 0; i < 36; i++) Assert.NotNull(s.AddBot());
        Assert.Null(s.AddBot());
        var h = s.Join("Hum");                       // lobby: a human replaces a bot
        Assert.Equal(35, s.Players.Count(p => p.IsBot));
        s.Start();
        s.AddBot();                                  // back to 36 (late bot)
        Assert.Equal(RejectReason.Full, s.Hello("new").Rejects.Single());
        _ = h;
    }
}
