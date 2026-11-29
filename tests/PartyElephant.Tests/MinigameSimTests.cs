using System.Text.Json;
using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

public class MinigameSimTests
{
    private readonly ITestOutputHelper _out;
    public MinigameSimTests(ITestOutputHelper output) => _out = output;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private const int MaxTicks = 400 * 60;
    internal const int MaxTicksPublic = MaxTicks;

    public static IEnumerable<object[]> GamesAndSizes()
    {
        foreach (var id in MinigameRegistry.Builtin)
            foreach (int n in new[] { 2, 8, 36 })
                yield return [id, n];
    }

    public static IEnumerable<object[]> GameIds() => MinigameRegistry.Builtin.Select(id => new object[] { id });

    internal static List<MinigamePlayer> MakePlayers(int n) =>
        Enumerable.Range(0, n).Select(i => new MinigamePlayer(100 + i * 3, i, $"Bot{i}", $"av{i}", true)).ToList();

    internal sealed class Harness
    {
        public readonly IMinigame Game;
        public readonly List<MinigamePlayer> Players;
        private readonly Dictionary<int, Random> _rngs;
        private readonly Dictionary<int, PlayerInput> _inputs = new();

        public Harness(string id, int n, int seed, bool practice)
        {
            Minigames.RegisterAll();
            Game = MinigameRegistry.Create(id);
            Players = MakePlayers(n);
            _rngs = Players.ToDictionary(p => p.PlayerId, p => new Random(seed * 31 + p.PlayerId));
            Game.Start(Players, seed, practice);
        }

        /// <summary>Players with these ids send Idle instead of bot input.</summary>
        public readonly HashSet<int> Idle = new();
        /// <summary>Bot skill per player id; players not listed use the old overload (= Normal).</summary>
        public readonly Dictionary<int, BotSkill> Levels = new();

        public void Step()
        {
            foreach (var p in Players)
                _inputs[p.PlayerId] = Idle.Contains(p.PlayerId) ? PlayerInput.Idle
                    : Levels.TryGetValue(p.PlayerId, out var lv) ? Game.BotInput(p.PlayerId, _rngs[p.PlayerId], lv)
                    : Game.BotInput(p.PlayerId, _rngs[p.PlayerId]);
            Game.Tick(_inputs);
        }

        public int RunToEnd(int maxTicks = MaxTicks, Action<int>? each = null)
        {
            int t = 0;
            while (!Game.IsFinished && t < maxTicks) { Step(); t++; each?.Invoke(t); }
            return t;
        }
    }

    internal static void AssertValidPlacements(IReadOnlyList<MinigamePlayer> players, IReadOnlyList<Placement> results)
    {
        Assert.Equal(players.Count, results.Count);
        Assert.Equal(players.Select(p => p.PlayerId).OrderBy(x => x), results.Select(r => r.PlayerId).OrderBy(x => x));
        foreach (var r in results)
        {
            Assert.InRange(r.Place, 1, players.Count);
            int better = results.Count(o => o.Place < r.Place);
            Assert.Equal(better + 1, r.Place);   // ties share a place, next place skips
        }
        Assert.Contains(results, r => r.Place == 1);
    }

    [Fact]
    public void RegisterAll_registers_the_four_builtins()
    {
        Minigames.RegisterAll();
        foreach (var id in MinigameRegistry.Builtin)
        {
            var g = MinigameRegistry.Create(id);
            Assert.Equal(id, g.Info.Id);
            Assert.Equal(1, g.Info.MinPlayers);
            Assert.Equal(36, g.Info.MaxPlayers);
            Assert.False(string.IsNullOrWhiteSpace(g.Info.NameZh));
        }
        Assert.Equal(ScreenLayout.Split, MinigameRegistry.Create("sizzle").Info.Layout);
        Assert.Equal(ControlScheme.PanFlick, MinigameRegistry.Create("sizzle").Info.Controls);
        Assert.True(MinigameRegistry.Create("glide").Info.NeedsMotion);
        Assert.Equal(ControlScheme.StickDash, MinigameRegistry.Create("bumper").Info.Controls);
    }

    [Theory]
    [MemberData(nameof(GamesAndSizes))]
    public void Bots_finish_with_valid_placements(string id, int n)
    {
        foreach (int seed in new[] { 1, 2, 3 })
        {
            var h = new Harness(id, n, seed, practice: false);
            int ticks = h.RunToEnd();
            Assert.True(h.Game.IsFinished, $"{id} n={n} seed={seed} did not finish in {ticks / 60} s");
            AssertValidPlacements(h.Players, h.Game.Results);
            int winners = h.Game.Results.Count(r => r.Place == 1);
            _out.WriteLine($"{id} n={n} seed={seed}: {ticks / 60.0:F1} s, winners={winners}, " +
                           $"places={string.Join(",", h.Game.Results.Select(r => r.Place).Distinct())}");
            // ticking after the end changes nothing
            var before = JsonSerializer.Serialize(h.Game.Results, Json);
            h.Step();
            Assert.Equal(before, JsonSerializer.Serialize(h.Game.Results, Json));
        }
    }

    [Theory]
    [MemberData(nameof(GameIds))]
    public void Single_player_game_finishes(string id)
    {
        var h = new Harness(id, 1, 7, practice: false);
        h.RunToEnd();
        Assert.True(h.Game.IsFinished);
        Assert.Equal([new Placement(h.Players[0].PlayerId, 1)], h.Game.Results);
    }

    [Theory]
    [MemberData(nameof(GameIds))]
    public void Practice_never_finishes_and_players_come_back(string id)
    {
        var h = new Harness(id, 6, 11, practice: true);
        for (int k = 1; k < 6; k += 2) h.Idle.Add(h.Players[k].PlayerId);   // idle players get eliminated
        var kinds = new HashSet<string>();
        h.RunToEnd(4 * 60 * 60, t =>
        {
            if (t % 10 == 0)
            {
                var doc = JsonSerializer.SerializeToElement(h.Game.Snapshot(), Json);
                foreach (var e in doc.GetProperty("ev").EnumerateArray()) kinds.Add(e.GetProperty("k").GetString()!);
            }
        });
        Assert.False(h.Game.IsFinished);
        Assert.Empty(h.Game.Results);
        if (id == "sizzle") Assert.Contains("flip", kinds);
        else Assert.Contains("spawn", kinds);   // an eliminated player respawned
        _out.WriteLine($"{id} practice events: {string.Join(",", kinds)}");
    }

    [Fact]
    public void Practice_idle_players_respawn()
    {
        // An idle glider gets hit until out, then respawns ~2 s later; repeated.
        var h = new Harness("glide", 1, 5, practice: true);
        int spawns = 0;
        for (int t = 0; t < 3 * 60 * 60; t++)
        {
            h.Game.Tick(new Dictionary<int, PlayerInput> { [h.Players[0].PlayerId] = PlayerInput.Idle });
            if (t % 10 == 0)
            {
                var doc = JsonSerializer.SerializeToElement(h.Game.Snapshot(), Json);
                spawns = Math.Max(spawns, doc.GetProperty("ev").EnumerateArray().Count(e => e.GetProperty("k").GetString() == "spawn"));
                if (spawns > 0) break;
            }
        }
        Assert.False(h.Game.IsFinished);
        Assert.True(spawns > 0);
    }

    [Theory]
    [MemberData(nameof(GameIds))]
    public void Eliminate_ranks_quitters_last_in_quit_order(string id)
    {
        var h = new Harness(id, 6, 3, practice: false);
        for (int t = 0; t < 30; t++) h.Step();
        int first = h.Players[2].PlayerId, second = h.Players[4].PlayerId;
        h.Game.Eliminate(first);
        for (int t = 0; t < 10; t++) h.Step();
        h.Game.Eliminate(second);
        h.Game.Eliminate(second);          // twice is harmless
        h.Game.Eliminate(9999);            // unknown is harmless
        h.RunToEnd();
        Assert.True(h.Game.IsFinished);
        AssertValidPlacements(h.Players, h.Game.Results);
        int pFirst = h.Game.Results.Single(r => r.PlayerId == first).Place;
        int pSecond = h.Game.Results.Single(r => r.PlayerId == second).Place;
        Assert.Equal(6, pFirst);
        Assert.Equal(5, pSecond);
        Assert.Equal("out", h.Game.PhoneFeedback(first).State);
    }

    [Theory]
    [InlineData("glide")]
    [InlineData("trapdoor")]
    [InlineData("bumper")]
    public void Eliminating_all_but_one_ends_the_game(string id)
    {
        var h = new Harness(id, 4, 9, practice: false);
        h.Step();
        h.Game.Eliminate(h.Players[0].PlayerId);
        h.Game.Eliminate(h.Players[1].PlayerId);
        Assert.False(h.Game.IsFinished);
        h.Game.Eliminate(h.Players[3].PlayerId);
        Assert.True(h.Game.IsFinished);
        Assert.Equal(1, h.Game.Results.Single(r => r.PlayerId == h.Players[2].PlayerId).Place);
        Assert.Equal(4, h.Game.Results.Single(r => r.PlayerId == h.Players[0].PlayerId).Place);
        Assert.Equal(2, h.Game.Results.Single(r => r.PlayerId == h.Players[3].PlayerId).Place);
    }

    [Fact]
    public void Eliminate_in_practice_keeps_running()
    {
        foreach (var id in MinigameRegistry.Builtin)
        {
            var h = new Harness(id, 3, 4, practice: true);
            h.Game.Eliminate(h.Players[0].PlayerId);
            h.Game.Eliminate(h.Players[1].PlayerId);
            h.Game.Eliminate(h.Players[2].PlayerId);
            h.RunToEnd(600);
            Assert.False(h.Game.IsFinished);
        }
    }

    [Theory]
    [MemberData(nameof(GameIds))]
    public void Snapshot_serializes_small_at_36(string id)
    {
        var h = new Harness(id, 36, 21, practice: false);
        int max = 0;
        h.RunToEnd(MaxTicks, t =>
        {
            if (t % 15 != 0) return;
            string json = JsonSerializer.Serialize(h.Game.Snapshot(), Json);
            max = Math.Max(max, System.Text.Encoding.UTF8.GetByteCount(json));
        });
        _out.WriteLine($"{id}: largest frame {max} bytes");
        Assert.True(max > 0);
        Assert.True(max < 8 * 1024, $"{id} frame {max} bytes");
        // the final frame after the end, too
        Assert.True(JsonSerializer.Serialize(h.Game.Snapshot(), Json).Length < 8 * 1024);
    }

    [Theory]
    [MemberData(nameof(GameIds))]
    public void Same_seed_same_game(string id)
    {
        string Run()
        {
            var h = new Harness(id, 8, 42, practice: false);
            h.RunToEnd();
            return JsonSerializer.Serialize(h.Game.Results, Json) + JsonSerializer.Serialize(h.Game.Snapshot(), Json);
        }
        Assert.Equal(Run(), Run());
    }

    [Theory]
    [MemberData(nameof(GameIds))]
    public void Phone_feedback_is_available_for_everyone(string id)
    {
        var h = new Harness(id, 4, 8, practice: false);
        for (int t = 0; t < 300; t++) h.Step();
        foreach (var p in h.Players)
        {
            var fb = h.Game.PhoneFeedback(p.PlayerId);
            Assert.False(string.IsNullOrEmpty(fb.State));
        }
        Assert.Equal("spectate", h.Game.PhoneFeedback(-5).State);
    }

    [Fact]
    public void Bots_do_not_always_produce_the_same_winner()
    {
        foreach (var id in MinigameRegistry.Builtin)
        {
            var winners = new HashSet<int>();
            for (int seed = 1; seed <= 8; seed++)
            {
                var h = new Harness(id, 8, seed, practice: false);
                h.RunToEnd();
                foreach (var r in h.Game.Results.Where(r => r.Place == 1)) winners.Add(r.PlayerId);
            }
            _out.WriteLine($"{id}: distinct winners over 8 seeds = {winners.Count}");
            Assert.True(winners.Count >= 2, id);
        }
    }

    [Theory]
    [InlineData("sizzle", "cooking,flipNow,land,win")]
    [InlineData("glide", "hit,warning,out,win")]
    [InlineData("trapdoor", "tap,out,win")]
    [InlineData("bumper", "bump,dash,out,win")]
    public void Haptics_are_emitted_one_shot(string id, string expected)
    {
        var h = new Harness(id, 8, 5, practice: false);
        var seen = new HashSet<string>();
        int maxRun = 0;
        var run = new Dictionary<int, int>();
        h.RunToEnd(MaxTicks, _ =>
        {
            foreach (var p in h.Players)
            {
                var fb = h.Game.PhoneFeedback(p.PlayerId);
                if (fb.Haptic != null)
                {
                    seen.Add(fb.Haptic);
                    Assert.InRange(fb.HapticStrength, 0f, 1f);
                    run[p.PlayerId] = run.GetValueOrDefault(p.PlayerId) + 1;
                    if (!h.Game.IsFinished) maxRun = Math.Max(maxRun, run[p.PlayerId]);
                }
                else run[p.PlayerId] = 0;
            }
        });
        _out.WriteLine($"{id}: {string.Join(",", seen)}");
        foreach (var e in expected.Split(',')) Assert.Contains(e, seen);
        Assert.True(maxRun <= 3, $"haptic repeated on {maxRun} consecutive ticks");
    }

    [Fact]
    public void Sizzle_level_is_cook_of_the_face_on_the_pan()
    {
        var h = new Harness("sizzle", 4, 6, practice: false);
        int idle = h.Players[3].PlayerId;
        h.Idle.Add(idle);                           // never flips: its face burns
        var states = new HashSet<string>();
        h.RunToEnd(MaxTicks, _ =>
        {
            foreach (var p in h.Players)
            {
                var fb = h.Game.PhoneFeedback(p.PlayerId);
                states.Add(fb.State!);
                if (fb.State is "cooking" or "flipNow")
                {
                    Assert.NotNull(fb.Level);
                    Assert.InRange(fb.Level!.Value, 0f, 2f);
                    if (fb.State == "flipNow") Assert.True(fb.Level >= 1f);
                    else Assert.True(fb.Level <= 1f);   // 0.997 rounds to 1.00
                }
                else Assert.Null(fb.Level);         // air, lost, done
            }
        });
        Assert.Equal(2f, h.Game.PhoneFeedback(idle).Level);
        Assert.Contains("air", states);
        Assert.Null(h.Game.PhoneFeedback(-1).Level);
    }

    [Fact]
    public void Sizzle_detail_maps_faces_to_down_up_front_right_back_left()
    {
        // local faces: 0 +X, 1 −X, 2 +Y, 3 −Y, 4 +Z, 5 −Z; front = −Z (toward the player)
        Assert.Equal([3, 2, 5, 0, 4, 1], SizzleCube.ViewFaces(System.Numerics.Quaternion.Identity));
        var rx = System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitX, MathF.PI / 2);   // +Y→+Z, +Z→−Y
        Assert.Equal([4, 5, 3, 0, 2, 1], SizzleCube.ViewFaces(rx));
        var rz = System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitZ, MathF.PI / 2);   // +X→+Y, +Y→−X
        Assert.Equal([1, 0, 5, 3, 4, 2], SizzleCube.ViewFaces(rz));
        var ry = System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitY, MathF.PI);       // half turn
        Assert.Equal([3, 2, 4, 1, 5, 0], SizzleCube.ViewFaces(ry));

        // live: an idle player's down face cooks, the rest stay raw; detail follows the frame's cook levels
        var h = new Harness("sizzle", 2, 3, practice: true);
        int me = h.Players[0].PlayerId;
        h.Idle.Add(me);
        for (int t = 0; t < 60; t++) h.Step();
        var fb = h.Game.PhoneFeedback(me);
        Assert.NotNull(fb.Detail);
        Assert.Equal(6, fb.Detail!.Count);
        Assert.Equal(fb.Level, fb.Detail[0]);
        Assert.True(fb.Detail[0] > 0.3f);
        Assert.All(fb.Detail.Skip(1), v => Assert.Equal(0f, v));
        // a bot's cube mid-air still reports its faces
        bool sawAir = false;
        for (int t = 0; t < 1200 && !sawAir; t++)
        {
            h.Step();
            var b = h.Game.PhoneFeedback(h.Players[1].PlayerId);
            if (b.State == "air") { sawAir = true; Assert.Equal(6, b.Detail!.Count); }
            if (b.State == "lost") Assert.Null(b.Detail);
        }
        Assert.True(sawAir);
    }

    [Fact]
    public void Ranking_ties_share_place()
    {
        var players = MakePlayers(5);
        var res = Ranking.FromKeys(players, [5, 9, 9, 1, 5]);
        Assert.Equal(1, res.Single(r => r.PlayerId == players[1].PlayerId).Place);
        Assert.Equal(1, res.Single(r => r.PlayerId == players[2].PlayerId).Place);
        Assert.Equal(3, res.Single(r => r.PlayerId == players[0].PlayerId).Place);
        Assert.Equal(3, res.Single(r => r.PlayerId == players[4].PlayerId).Place);
        Assert.Equal(5, res.Single(r => r.PlayerId == players[3].PlayerId).Place);
        AssertValidPlacements(players, res);
    }
}
