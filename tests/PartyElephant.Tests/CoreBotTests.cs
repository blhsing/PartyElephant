using PartyElephant.Core;
using PartyElephant.Core.Contracts;

namespace PartyElephant.Tests;

public class CoreBotTests
{
    private static int Bots(Session s) => s.Players.Count(p => p.IsBot && !p.Left);

    [Fact]
    public void Lobby_bots_follow_the_total_live()
    {
        var s = CoreKit.NewSession();
        s.ChangeSettings(s.Settings with { TotalPlayers = 4 });
        Assert.Equal(4, Bots(s));
        var a = s.Join("Ann");
        Assert.Equal(3, Bots(s));
        s.Join("Bob");
        Assert.Equal(2, Bots(s));
        s.Quit(a.Id);
        Assert.Equal(3, Bots(s));
        s.ChangeSettings(s.Settings with { TotalPlayers = 2 });
        Assert.Equal(1, Bots(s));
        s.ChangeSettings(s.Settings with { TotalPlayers = null });
        Assert.Equal(0, Bots(s));
        Assert.DoesNotContain(s.Players, p => p.IsBot);
    }

    [Fact]
    public void Mid_game_raise_adds_late_bots_and_lowering_removes_bots_at_the_round_break()
    {
        var s = CoreKit.NewSession(rounds: 4, settings: CoreKit.Settings(4) with { TotalPlayers = 3 });
        s.Join("Hum");
        Assert.Equal(2, Bots(s));
        s.Start();
        s.ChangeSettings(s.Settings with { TotalPlayers = 5 });
        Assert.Equal(4, Bots(s));
        Assert.Equal(2, s.Players.Count(p => p.IsBot && p.Late));
        s.Join("Late");                                  // a late human adds to the total; no bot leaves
        Assert.Equal(4, Bots(s));
        s.PlayRound();
        s.ChangeSettings(s.Settings with { TotalPlayers = 2 });
        Assert.Equal(4, Bots(s));                        // not before the round break
        var scored = s.Players.Where(p => p.IsBot && p.RoundPoints.Count > 0).ToList();
        Assert.NotEmpty(scored);
        s.Next();                                        // round break
        Assert.Equal(0, Bots(s));                        // the 2 humans already meet the total
        Assert.All(s.Players.Where(p => p.IsBot), p => Assert.True(p.Left));
        Assert.All(scored, p => Assert.NotEmpty(p.RoundPoints)); // points kept, still ranked
        Assert.Equal(6, s.Ranking().Count);
    }

    [Fact]
    public void Turning_the_total_off_mid_game_removes_bots_at_the_next_break()
    {
        var s = CoreKit.NewSession(rounds: 3, settings: CoreKit.Settings(3) with { TotalPlayers = 3 });
        s.Join("Hum");
        s.Start();
        s.PlayRound();
        s.ChangeSettings(s.Settings with { TotalPlayers = null });
        Assert.Equal(2, Bots(s));
        s.Next();
        Assert.Equal(0, Bots(s));
    }

    [Fact]
    public void Humans_win_name_and_avatar_clashes_with_bots()
    {
        var s = new Session(CoreKit.Settings(), CoreKit.Options() with { AvatarIds = () => ["av1", "av2", "av3"] }, 1);
        var bot = s.AddBot()!;
        var botName = bot.Name!;
        var botAvatar = bot.AvatarId!;
        Assert.Contains(botName, Session.BotNames.SelectMany(n => new[] { n.Zh, n.En }));
        var h = s.Join(botName.ToUpperInvariant(), botAvatar);
        Assert.Equal(botAvatar, h.AvatarId);
        Assert.NotEqual(botAvatar, bot.AvatarId);
        Assert.False(NameRules.Same(botName, bot.Name));
        var ev = s.DrainEvents().Select(e => e.Name).ToList();
        Assert.Contains("botRenamed", ev);
        Assert.Contains("botAvatarChanged", ev);
        for (int i = 0; i < 30; i++) s.AddBot();
        Assert.Equal(s.Players.Count, s.Players.Select(p => NameRules.Key(p.Name)).Distinct().Count());
        Assert.Equal(s.Players.Count, s.Players.Select(p => p.AvatarId).Distinct().Count());
    }

    [Fact]
    public void Bot_names_follow_the_tv_language()
    {
        var s = CoreKit.NewSession(settings: CoreKit.Settings() with { Language = "zh-TW", TotalPlayers = 4 });
        var zhNames = Session.BotNames.Select(n => n.Zh).ToHashSet();
        var enNames = Session.BotNames.Select(n => n.En).ToHashSet();
        Assert.All(s.Players.Where(p => p.IsBot), p => Assert.Contains(p.Name!, zhNames));
        var ids = s.Players.Where(p => p.IsBot).ToDictionary(p => p.Id, p => p.Name!);
        s.DrainEvents();
        s.ChangeSettings(s.Settings with { Language = "en" });
        foreach (var bot in s.Players.Where(p => p.IsBot))
        {
            Assert.Contains(bot.Name!, enNames);
            Assert.Equal(Session.BotNames.Single(n => n.Zh == ids[bot.Id]).En, bot.Name); // same bot, translated
        }
        Assert.Contains("botRenamed", s.DrainEvents().Select(e => e.Name));
        s.ChangeSettings(s.Settings with { Language = "zh-TW" });
        Assert.All(s.Players.Where(p => p.IsBot), p => Assert.Equal(ids[p.Id], p.Name));
    }

    [Fact]
    public void Bot_skill_global_and_per_bot_reach_the_minigame_and_the_view()
    {
        var games = new List<CoreFakeMinigame>();
        var s = CoreKit.NewSession(options: CoreKit.Options(onCreate: games.Add), settings: CoreKit.Settings(2) with { BotSkill = BotSkill.Hard });
        var hum = s.Join("Hum");
        var b1 = s.AddBot()!;
        var b2 = s.AddBot()!;
        Assert.True(s.SetBotSkill(b2.Id, BotSkill.Easy));
        Assert.False(s.SetBotSkill(hum.Id, BotSkill.Easy));
        s.Start();
        s.PlayRound();
        var seen = games.SelectMany(g => g.SkillsSeen).ToList();
        Assert.Contains((b1.Id, BotSkill.Hard), seen);
        Assert.Contains((b2.Id, BotSkill.Easy), seen);
        Assert.DoesNotContain(seen, x => x.PlayerId == b1.Id && x.Skill != BotSkill.Hard);
        var v = s.GetView().Players.ToDictionary(p => p.Id);
        Assert.Equal(BotSkill.Easy, v[b2.Id].BotSkill);
        Assert.Equal(BotSkill.Easy, v[b2.Id].BotSkillOverride);
        Assert.Equal(BotSkill.Hard, v[b1.Id].BotSkill);
        Assert.Null(v[b1.Id].BotSkillOverride);
        Assert.Null(v[hum.Id].BotSkill);
    }

    [Fact]
    public void Bots_never_take_part_in_the_white_elephant()
    {
        var one = CoreKit.NewSession(settings: CoreKit.Settings(1) with { TotalPlayers = 5 });
        one.Join("Solo");
        one.Start(); one.PlayRound(); one.Next(); one.Next();
        Assert.Equal(Phase.Finished, one.Phase); // fewer than two humans: skipped
        Assert.Null(one.State.WhiteElephant);

        var two = CoreKit.NewSession(settings: CoreKit.Settings(1) with { TotalPlayers = 6 });
        var a = two.Join("A");
        var b = two.Join("B");
        two.Start(); two.PlayRound(); two.Next(); two.Next();
        Assert.Equal(Phase.WhiteElephant, two.Phase);
        Assert.Equal(new[] { a.Id, b.Id }.OrderBy(x => x), two.State.WhiteElephant!.Order.OrderBy(x => x));
    }

    private static Session Demo() =>
        new(CoreKit.Settings(2) with { TotalPlayers = 4 }, CoreKit.Options(durationTicks: 30) with { DemoPodiumSeconds = 0.2 }, 3);

    [Fact]
    public void Demo_plays_itself_skips_practice_loops_and_never_finishes()
    {
        var s = Demo();
        Assert.Equal(4, Bots(s));
        Assert.True(s.Start());
        Assert.True(s.State.Demo);
        Assert.True(s.GetView().Demo);
        Assert.Equal(Phase.Countdown, s.Phase); // practice skipped
        var first = s.State.GameId;
        var seen = new HashSet<Phase>();
        s.RunUntil(x => { seen.Add(x.Phase); return x.State.GameId != first && x.Phase == Phase.Playing; }, 20_000);
        Assert.Contains(Phase.Podium, seen);
        Assert.DoesNotContain(Phase.Practice, seen);
        Assert.DoesNotContain(Phase.Finished, seen);
        Assert.DoesNotContain(Phase.WhiteElephant, seen);
        Assert.True(s.State.Demo);
    }

    [Fact]
    public void Phone_joining_a_demo_returns_to_the_lobby_at_the_next_round_break()
    {
        var s = Demo();
        s.Start();
        var h = s.Join("Hum");
        Assert.True(h.Late);
        s.RunUntil(x => x.Phase == Phase.RoundResults, 5_000);
        s.Next();
        Assert.Equal(Phase.Lobby, s.Phase);
        Assert.False(s.State.Demo);
        Assert.Equal(3, Bots(s));
        Assert.Contains(s.Players, p => p.Id == h.Id && !p.Late);
    }

    [Fact]
    public void Host_can_stop_a_demo_at_once()
    {
        var s = Demo();
        s.Start();
        Assert.True(s.StopDemo());
        Assert.Equal(Phase.Lobby, s.Phase);
        Assert.False(s.StopDemo());
    }
}
