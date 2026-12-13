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
    [Fact]
    public void The_event_feed_scores_pops_by_cause_and_names_the_victim()
    {
        string? Name(int id) => "Ada";
        float S(string kind, float v) => PartyElephant.Core.Broadcast.EventFeed.From("pop", new FrameEvent(10, kind, 3, v, 4), Name)?.Significance ?? -1f;
        Assert.True(S("elim", PopCause.Snowball) > S("pop", PopCause.Snowball));
        Assert.True(S("pop", PopCause.Bomb) > S("pop", PopCause.Zone));
        Assert.True(S("elim", PopCause.Zone) < S("elim", PopCause.Robin));
        Assert.Equal("Ada", PartyElephant.Core.Broadcast.EventFeed.From("pop", new FrameEvent(10, "steal", 3, 1f, 4), Name)!.Name);
        Assert.Equal(-1f, S("nonsense", 0));
    }

    [Fact]
    public void A_bot_match_only_emits_documented_event_kinds_and_every_pop_names_a_cause()
    {
        var known = new HashSet<string> { "pop", "steal", "elim", "fall", "respawn", "block", "shield", "reflect", "smash", "boost", "jump", "landHard", "item", "itemUse", "itemHit", "bang", "hazard",
            "zone", "zoneWarn", "shake", "shakeEnd", "gate", "gateShut", "gateOpen", "plateBreak", "plateCrack", "gift", "pad", "drum", "strip", "gremlin", "gremlinBack", "gremFell", "gremKill",
            "burst", "ramGremlin", "wound", "inflate", "talent", "switch", "end", "train", "flip", "righting", "upright", "santaStart", "giftDrop", "santaEnd", "santaGift", "win" };
        var m = new Match(16, 7);
        var seen = new HashSet<string>();
        for (int t = 0; t < 60 * 120 && !m.G.IsFinished; t++)
        {
            m.Step();
            foreach (var e in ((PopFrame)m.G.Snapshot()).Ev)
            {
                seen.Add(e.K);
                if (e.K == "pop") Assert.InRange((int)(e.V ?? 0), 1, 13);
            }
        }
        _out.WriteLine(string.Join(",", seen.OrderBy(s => s)));
        Assert.Empty(seen.Where(s => !known.Contains(s)));
        Assert.Contains("pop", seen); Assert.Contains("elim", seen); Assert.Contains("item", seen);
    }
}
