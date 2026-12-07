using System.Numerics;
using System.Text.Json;
using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

public class MinigameGlideTests
{
    private readonly ITestOutputHelper _out;
    public MinigameGlideTests(ITestOutputHelper output) => _out = output;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record LongRun(GlideAcademy Game, int ReachChecks, int Fallbacks, int MaxFrameBytes, List<string> Failures);

    /// <summary>36 invincible bots for <paramref name="seconds"/>, checking every swarm independently from the frames:
    /// from where each glider was when the swarm spawned, some clear spot must be reachable at the arrival frame.</summary>
    private static LongRun RunLong(int seed, int seconds, int n = 36)
    {
        var g = new GlideAcademy { Invincible = true };
        var players = MinigameSimTests.MakePlayers(n);
        var rngs = players.ToDictionary(p => p.PlayerId, p => new Random(seed * 31 + p.PlayerId));
        g.Start(players, seed, practice: false);
        var inputs = new Dictionary<int, PlayerInput>();
        var atSpawn = new Dictionary<int, List<Vector2>>();
        var failures = new List<string>();
        int checks = 0, maxBytes = 0;
        for (int t = 1; t <= seconds * 60 && !g.IsFinished; t++)
        {
            foreach (var p in players) inputs[p.PlayerId] = g.BotInput(p.PlayerId, rngs[p.PlayerId]);
            g.Tick(inputs);
            var f = (GlideFrame)g.Snapshot();
            if (t % 15 == 0) maxBytes = Math.Max(maxBytes, JsonSerializer.SerializeToUtf8Bytes(f, Json).Length);
            foreach (var s in f.Sw)
            {
                if (s.Ag == 0)
                    atSpawn[s.Id] = f.G.Where(b => b.S <= 1).Select(b => new Vector2(b.X, b.Y)).ToList();
                else if (s.Ag == s.Ta && atSpawn.Remove(s.Id, out var gliders))
                {
                    checks++;
                    foreach (var p in UnreachableGliders(s, f.R, gliders))
                        failures.Add($"swarm {s.Id} k={s.K} m=[{string.Join(",", s.M.Select(m => m.P))}] glider at {p}");
                }
            }
        }
        return new LongRun(g, checks, g.SwarmLog.Count(l => l.Fallback), maxBytes, failures);
    }

    private static IEnumerable<Vector2> UnreachableGliders(GlideSwarm s, float tunnelR, List<Vector2> gliders)
    {
        const float tol = 0.06f;   // frame rounding
        float lim = MathF.Max(0.1f, tunnelR - GlideAcademy.BodyRadius) + tol;
        float reach = GlideAcademy.ReachDistance(s.Ta) + tol;
        float margin = GlideAcademy.SafeMargin - tol;
        bool Safe(Vector2 q)
        {
            if (q.Length() > lim) return false;
            if (s.K == 0)
            {
                bool inGap = false;
                for (int k = 0; k + 2 < s.G.Length; k += 3)
                    if (Vector2.Distance(q, new Vector2(s.G[k], s.G[k + 1])) <= s.G[k + 2] - GlideAcademy.GapForgive - margin)
                    { inGap = true; break; }
                if (!inGap) return false;
            }
            for (int k = 0; k + 2 < s.B.Length; k += 3)
                if (Vector2.Distance(q, new Vector2(s.B[k], s.B[k + 1])) < s.B[k + 2] + GlideAcademy.HitRadius + margin) return false;
            return true;
        }
        var safe = new List<Vector2>();
        const float step = 0.2f;
        for (float x = -lim; x <= lim; x += step)
            for (float y = -lim; y <= lim; y += step)
                if (Safe(new Vector2(x, y))) safe.Add(new Vector2(x, y));
        foreach (var g0 in gliders)
        {
            var p = g0.Length() > lim ? g0 / g0.Length() * lim : g0;
            bool ok = Safe(p) || safe.Any(q => Vector2.Distance(q, p) <= reach);
            for (int k = 0; !ok && k + 2 < s.G.Length; k += 3)
            {
                // closest point of each gap (gaps can be smaller than the grid step)
                var c = new Vector2(s.G[k], s.G[k + 1]);
                float inner = s.G[k + 2] - GlideAcademy.GapForgive - margin - 0.01f;
                if (inner <= 0) continue;
                var d = p - c;
                var q = d.Length() > inner ? c + d / d.Length() * inner : p;
                ok = Vector2.Distance(q, p) <= reach && Safe(q);
            }
            if (!ok) yield return g0;
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Long_run_always_leaves_a_reachable_spot_and_stays_small(int seed)
    {
        var r = RunLong(seed, 240);
        _out.WriteLine($"seed {seed}: swarms={r.Game.SwarmLog.Count} checked={r.ReachChecks} fallbacks={r.Fallbacks} " +
                       $"maxFrame={r.MaxFrameBytes} B");
        Assert.True(r.ReachChecks > 100);
        Assert.True(r.Failures.Count == 0, string.Join("\n", r.Failures.Take(10)));
        Assert.True(r.MaxFrameBytes < 8 * 1024, $"{r.MaxFrameBytes} bytes");
    }

    [Fact]
    public void Patterns_appear_only_after_their_stage_and_all_appear()
    {
        var seen = new HashSet<string>();
        foreach (int seed in new[] { 1, 2, 3 })
        {
            var r = RunLong(seed, 240, n: 12);
            foreach (var l in r.Game.SwarmLog)
            {
                if (l.DifficultyTime < GlideMotion.FirstMotionSeconds) Assert.Empty(l.Patterns);
                if (l.DifficultyTime < GlideMotion.ComboSeconds) Assert.True(l.Patterns.Length <= 1 || l.Kind == 2);
                foreach (var name in l.Patterns)
                {
                    var p = Enum.GetValues<GlidePattern>().Single(x => GlideMotion.Name(x) == name);
                    Assert.True(GlideMotion.Unlock[p] <= l.DifficultyTime,
                        $"{name} at {l.DifficultyTime:F1} s, unlocks at {GlideMotion.Unlock[p]} s");
                    seen.Add(name);
                }
            }
            var combos = r.Game.SwarmLog.Count(l => l.Patterns.Length >= 2);
            var moving = r.Game.SwarmLog.Count(l => l.Patterns.Length >= 1);
            _out.WriteLine($"seed {seed}: swarms={r.Game.SwarmLog.Count} moving={moving} combined={combos}");
            Assert.True(combos > 0);
        }
        var all = Enum.GetValues<GlidePattern>().Where(p => p != GlidePattern.None).Select(GlideMotion.Name).ToList();
        _out.WriteLine("seen: " + string.Join(",", seen));
        Assert.Empty(all.Except(seen));
    }

    [Fact]
    public void Same_seed_same_swarms_and_motions()
    {
        string Run()
        {
            var r = RunLong(7, 120, n: 8);
            return JsonSerializer.Serialize(r.Game.SwarmLog, Json) + JsonSerializer.Serialize(r.Game.Snapshot(), Json);
        }
        Assert.Equal(Run(), Run());
    }

    [Fact]
    public void Bots_still_sometimes_survive_into_the_late_stages()
    {
        float longest = 0;
        foreach (int seed in new[] { 1, 2, 3, 4 })
        {
            var h = new MinigameSimTests.Harness("glide", 8, seed, practice: false);
            int ticks = h.RunToEnd();
            Assert.True(h.Game.IsFinished);
            longest = MathF.Max(longest, ticks / 60f);
            _out.WriteLine($"seed {seed}: {ticks / 60f:F1} s");
        }
        Assert.True(longest >= 55f, $"longest game {longest:F1} s");
    }

    [Fact]
    public void Motion_formulas_match_their_descriptions()
    {
        float r = 1;
        var b = new Vector2(1, 2);
        var slide = new GlideMotionSpec(GlidePattern.SlideH, 0, 2, 1.5f, 0, 0, default);
        Assert.Equal(b.X + 1.5f * MathF.Sin(2 * 0.3f), GlideMotion.Apply(slide, 0, b, b, ref r, 0.3f, 3).X, 4);
        var wind = new GlideMotionSpec(GlidePattern.Windmill, 0, MathF.PI / 2, 0, 0, 0, Vector2.Zero);
        var q = GlideMotion.Apply(wind, 0, new Vector2(1, 0), new Vector2(1, 0), ref r, 1f, 3);
        Assert.Equal(0, q.X, 3); Assert.Equal(1, q.Y, 3);
        var seek = new GlideMotionSpec(GlidePattern.Seek, 0, 1, 0, 0, 0, new Vector2(0, 0));
        q = GlideMotion.Apply(seek, 0, new Vector2(4, 0), new Vector2(4, 0), ref r, 2f, 3);
        Assert.Equal(2, q.X, 3);
        q = GlideMotion.Apply(seek, 0, new Vector2(4, 0), new Vector2(4, 0), ref r, 10f, 3);
        Assert.Equal(0, q.X, 3);   // stops at the target
        var pulse = new GlideMotionSpec(GlidePattern.Pulse, MathF.PI / 2, 0, 0.3f, 0, 0, default);
        float rr = 2;
        GlideMotion.Apply(pulse, 0, b, b, ref rr, 0, 3);
        Assert.Equal(2.6f, rr, 3);
        var pin = new GlideMotionSpec(GlidePattern.Pincers, 0, 0, 2, 0, 0, default);
        Assert.Equal(-3, GlideMotion.Apply(pin, 0, new Vector2(-1, 0), new Vector2(-1, 0), ref r, 0, 3).X, 3);
        Assert.Equal(-1, GlideMotion.Apply(pin, 0, new Vector2(-1, 0), new Vector2(-1, 0), ref r, 3, 3).X, 3);
    }
}
