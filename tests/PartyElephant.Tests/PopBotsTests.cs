using System.Diagnostics;
using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

public class PopBotsTests(ITestOutputHelper output)
{
    private readonly ITestOutputHelper _out = output;

    internal sealed class Match
    {
        public readonly JinglePop G;
        public readonly List<MinigamePlayer> Players;
        private readonly Dictionary<int, Random> _rngs;
        private readonly Dictionary<int, PlayerInput> _in = new();
        public BotSkill Skill = BotSkill.Hard;
        public int Ticks, Pops, Elims, Steals, Falls;
        public Match(int n, int seed, PopOptions? o = null, bool practice = false)
        {
            G = new JinglePop { Options = o ?? new PopOptions() };
            Players = MinigameSimTests.MakePlayers(n);
            _rngs = Players.ToDictionary(p => p.PlayerId, p => new Random(seed * 31 + p.PlayerId));
            G.Start(Players, seed, practice);
        }
        public void Step()
        {
            foreach (var p in Players) _in[p.PlayerId] = G.BotInput(p.PlayerId, _rngs[p.PlayerId], Skill);
            G.Tick(_in);
            Ticks++;
            var f = (PopFrame)G.Snapshot();
            foreach (var e in f.Ev) if (e.T == f.T) { if (e.K == "pop") Pops++; else if (e.K == "elim") Elims++; else if (e.K == "steal") Steals++; else if (e.K == "fall") Falls++; }
        }
        public void Run(int max) { for (int t = 0; t < max && !G.IsFinished; t++) Step(); }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(12)]
    [InlineData(36)]
    public void Bots_finish_a_match(int n)
    {
        var m = new Match(n, 3);
        m.Run(60 * 400);
        double secs = m.Ticks / 60.0;
        _out.WriteLine($"{n} players: {secs:F1} s, finished {m.G.IsFinished}, pops {m.Pops} ({m.Pops / (secs / 60):F1}/min), elims {m.Elims}, steals {m.Steals}, falls {m.Falls}, alive {m.G.Alive}, gremlins {m.G.GremlinCount}");
        Assert.True(m.G.IsFinished);
    }
}
