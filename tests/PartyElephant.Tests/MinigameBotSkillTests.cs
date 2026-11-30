using System.Text.Json;
using PartyElephant.Core.Contracts;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

public class MinigameBotSkillTests
{
    private readonly ITestOutputHelper _out;
    public MinigameBotSkillTests(ITestOutputHelper output) => _out = output;

    private static readonly BotSkill[] Levels = [BotSkill.Easy, BotSkill.Normal, BotSkill.Hard, BotSkill.Expert];

    public static IEnumerable<object[]> GameIds() => MinigameRegistry.Builtin.Select(id => new object[] { id });

    [Theory]
    [MemberData(nameof(GameIds))]
    public void Mixed_skill_games_rank_expert_hard_normal_easy(string id)
    {
        const int n = 8, seeds = 48;
        var placeSum = Levels.ToDictionary(l => l, _ => 0.0);
        var count = Levels.ToDictionary(l => l, _ => 0);
        int expertWins = 0;
        for (int seed = 1; seed <= seeds; seed++)
        {
            var h = new MinigameSimTests.Harness(id, n, seed, practice: false);
            // rotate levels over slots each seed so no level owns a lucky start position
            for (int k = 0; k < n; k++) h.Levels[h.Players[k].PlayerId] = Levels[(k + seed) % 4];
            h.RunToEnd();
            Assert.True(h.Game.IsFinished);
            MinigameSimTests.AssertValidPlacements(h.Players, h.Game.Results);
            foreach (var r in h.Game.Results)
            {
                var lv = h.Levels[r.PlayerId];
                placeSum[lv] += r.Place; count[lv]++;
            }
            if (h.Game.Results.Any(r => r.Place == 1 && h.Levels[r.PlayerId] == BotSkill.Expert)) expertWins++;
        }
        var avg = Levels.ToDictionary(l => l, l => placeSum[l] / count[l]);
        _out.WriteLine($"{id}: " + string.Join(", ", Levels.Select(l => $"{l} {avg[l]:F2}")) + $"; expert won {expertWins}/{seeds}");
        Assert.True(avg[BotSkill.Expert] < avg[BotSkill.Hard], "expert < hard");
        Assert.True(avg[BotSkill.Hard] < avg[BotSkill.Normal], "hard < normal");
        Assert.True(avg[BotSkill.Normal] < avg[BotSkill.Easy], "normal < easy");
        Assert.True(expertWins >= seeds / 2, $"expert won only {expertWins}/{seeds}");
    }

    [Fact]
    public void Expert_does_not_win_every_game()
    {
        int games = 0, expertWins = 0;
        foreach (var id in MinigameRegistry.Builtin)
            for (int seed = 1; seed <= 6; seed++)
            {
                var h = new MinigameSimTests.Harness(id, 8, 100 + seed, practice: false);
                for (int k = 0; k < 8; k++) h.Levels[h.Players[k].PlayerId] = Levels[(k + seed) % 4];
                h.RunToEnd();
                games++;
                if (h.Game.Results.Where(r => r.Place == 1).All(r => h.Levels[r.PlayerId] == BotSkill.Expert)) expertWins++;
            }
        _out.WriteLine($"expert-only wins {expertWins}/{games}");
        Assert.True(expertWins < games);
    }

    [Theory]
    [MemberData(nameof(GameIds))]
    public void Easy_only_games_finish(string id)
    {
        foreach (int n in new[] { 2, 8, 36 })
        {
            var h = new MinigameSimTests.Harness(id, n, 5, practice: false);
            foreach (var p in h.Players) h.Levels[p.PlayerId] = BotSkill.Easy;
            int ticks = h.RunToEnd();
            Assert.True(h.Game.IsFinished, $"{id} n={n} easy bots did not finish");
            MinigameSimTests.AssertValidPlacements(h.Players, h.Game.Results);
            _out.WriteLine($"{id} n={n} easy: {ticks / 60.0:F1} s");
        }
    }

    [Theory]
    [MemberData(nameof(GameIds))]
    public void Old_overload_is_normal(string id)
    {
        string Run(bool explicitNormal)
        {
            var h = new MinigameSimTests.Harness(id, 6, 9, practice: false);
            if (explicitNormal) foreach (var p in h.Players) h.Levels[p.PlayerId] = BotSkill.Normal;
            h.RunToEnd();
            return JsonSerializer.Serialize(h.Game.Results) + JsonSerializer.Serialize(h.Game.Snapshot());
        }
        Assert.Equal(Run(false), Run(true));
    }
}
