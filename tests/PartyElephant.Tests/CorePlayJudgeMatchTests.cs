using System.Text.Json;
using PartyElephant.Core;
using PartyElephant.Core.Broadcast;
using PartyElephant.Core.Minigames;
using PartyElephant.Game.Commentary;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>Good plays end to end: a real Jingle Pop bot match, its TV frames through the feed and the judge, the director calling them.</summary>
public class CorePlayJudgeMatchTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData("en", 3)]
    [InlineData("zh-TW", 5)]
    public void A_bot_match_yields_judged_plays_and_rate_limited_play_calls(string lang, int seed)
    {
        var m = new PopBotsTests.Match(12, seed);
        var feed = new FrameFeed { Judge = new PlayJudge("pop"), Lang = lang };
        var v = new LineValidator(lang);
        var names = m.Players.ToDictionary(p => p.PlayerId, p => "P" + p.PlayerId);
        v.SetRoster(names.Values);
        var d = new Director(lang, new Random(seed), v) { GameId = "pop" };
        d.ResetGame("pop", 0);
        var kinds = new Dictionary<string, int>();
        var playCalls = new List<(double At, string Text)>();
        var said = new List<string>();
        double speakingUntil = 0;
        for (int t = 0; t < 60 * 400 && !m.G.IsFinished; t++)
        {
            m.Step();
            if (t % 2 != 0) continue;
            double now = m.Ticks / 60.0;
            var frame = JsonSerializer.SerializeToElement(m.G.Snapshot(), m.G.Snapshot().GetType(), CoreJson.Options);
            foreach (var e in feed.Take("pop", frame, id => names.GetValueOrDefault(id)))
            {
                if (e.Play is { } p) kinds[p.Kind] = kinds.GetValueOrDefault(p.Kind) + 1;
                d.Push(e, now);
            }
            bool speaking = now < speakingUntil;
            if (d.Poll(now, speaking, false) is { } r)
            {
                d.Spoken(now, 1.8);
                speakingUntil = now + 1.8;
                said.Add($"{now,6:F1} {(r.IsPlayByPlay ? "pbp" : "colour")}: {r.Text}");
                if (r.IsPlayByPlay && TemplateLines.All().Any(x => x.Lang == lang && x.Key.StartsWith("*.play.") && Matches(x.Text, r.Text))) playCalls.Add((now, r.Text));
            }
        }
        output.WriteLine($"{m.Ticks / 60.0:F0} s, plays judged: {string.Join(", ", kinds.Select(k => $"{k.Key} {k.Value}"))}; play calls {playCalls.Count}");
        foreach (var s in said.Where(s => s.Contains("pbp") ? playCalls.Any(p => s.EndsWith(p.Text)) : true).Take(40)) output.WriteLine(s);
        Assert.NotEmpty(kinds);
        Assert.NotEmpty(playCalls);
        for (int i = 1; i < playCalls.Count; i++) Assert.True(playCalls[i].At - playCalls[i - 1].At >= Director.PlayGapBig - 0.01);
    }

    private static bool Matches(string template, string line)
    {
        var parts = System.Text.RegularExpressions.Regex.Split(template, @"\{(?:name|item)\}").Select(System.Text.RegularExpressions.Regex.Escape);
        return System.Text.RegularExpressions.Regex.IsMatch(line, "^" + string.Join(".+", parts) + "$");
    }
}
