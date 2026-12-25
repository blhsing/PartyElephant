using System;
using System.Linq;
using PartyElephant.Core.Minigames;
using Xunit;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>Real bot matches: after the win the winner's victory cruise keeps it moving (never parked against a wall or a bank).</summary>
public class PopCelebrateBotsTests
{
    private readonly ITestOutputHelper _out;
    public PopCelebrateBotsTests(ITestOutputHelper o) => _out = o;

    /// <summary>Which wall a winner happens to stop at depends on the whole match, so one match tells little: a winner wedges for 1.5 s in 2 to 4 % of
    /// them (84 matches measured, 2026-12-25). Sixteen matches, at most two such.</summary>
    [Fact]
    public void In_bot_matches_the_winner_keeps_cruising_through_the_celebration()
    {
        var trouble = Enumerable.Range(1, 16).AsParallel().Select(CelebrationTrouble).Where(x => x is not null).ToArray();
        Assert.True(trouble.Length <= 2, string.Join("; ", trouble));
    }

    private string? CelebrationTrouble(int seed)
    {
        var m = new PopBotsTests.Match(12, seed);
        for (int t = 0; t < 60 * 240 && !m.G.Celebrating && !m.G.IsFinished; t++) m.Step();
        Assert.True(m.G.Celebrating, "the match ends with a celebration");
        int w = m.G.WinnerId;
        if (w < 0)
        {
            // a legitimate draw: the last karts went out together, nobody is left standing (JinglePop.EndMatch; the TV skips the winner's
            // celebration and shows the results after the cruise time). Then there is no cruise to check.
            var f = (PopFrame)m.G.Snapshot();
            _out.WriteLine($"seed {seed}: nobody left standing (states {string.Join(",", f.K.Select(k => k.S))})");
            Assert.DoesNotContain(f.K, k => k.S <= 4 && k.B > 0);
            return null;
        }
        PopKart K() => ((PopFrame)m.G.Snapshot()).K.Single(k => k.Id == w);
        var k0 = K();
        float px = k0.X, pz = k0.Z, path = 0; int slow = 0, worstSlow = 0, ticks = 0;
        while (m.G.Celebrating && !m.G.IsFinished)
        {
            m.Step(); ticks++;
            var k = K();
            float d = MathF.Sqrt((k.X - px) * (k.X - px) + (k.Z - pz) * (k.Z - pz));
            path += d; px = k.X; pz = k.Z;
            slow = ticks > 90 && d * 60 < 2.5f ? slow + 1 : 0;
            worstSlow = Math.Max(worstSlow, slow);
        }
        _out.WriteLine($"seed {seed}: winner {w} start ({k0.X:0.0},{k0.Z:0.0}) path {path:0.0} m in {ticks / 60f:0.0} s, longest slow spell {worstSlow / 60f:0.00} s");
        return path <= 18f ? $"seed {seed}: the winner drove {path:0.0} m" : worstSlow >= 90 ? $"seed {seed}: stuck for {worstSlow / 60f:0.00} s" : null;
    }

    [Fact]
    public void A_winner_in_a_walled_pocket_drives_out_through_its_gap_instead_of_spinning_against_the_wall()
    {
        // seed 6's arena has a pocket of maze walls (x -9..9, z 40.6..48; open only at its two 3 m corner gaps to the north) too small for any cruise
        // circle: the winner used to pick a circle beyond the south wall and spin against it for the whole celebration
        var m = new PopBotsTests.Match(12, 6);
        for (int t = 0; t < 60 * 240 && !m.G.Celebrating && !m.G.IsFinished; t++) m.Step();
        Assert.True(m.G.Celebrating, "the match ends with a celebration");
        int w = m.G.WinnerId;
        Assert.Contains(m.G.Model.Solids, s => s.Shape == "rect" && s.X == 0f && s.Z == 40f && s.Hx == 6f);   // (the pocket's south wall)
        m.G.DebugPlace(w, -2f, 44f, MathF.PI * 0.75f, 5f);         // in the pocket, heading for its south wall
        float px = -2f, pz = 44f, path = 0; int slow = 0, worstSlow = 0, ticks = 0; bool outside = false;
        while (m.G.Celebrating && !m.G.IsFinished)
        {
            m.Step(); ticks++;
            var k = m.G.GetKart(w);
            float d = MathF.Sqrt((k.X - px) * (k.X - px) + (k.Z - pz) * (k.Z - pz));
            path += d; px = k.X; pz = k.Z;
            slow = ticks > 30 && d * 60 < 2.5f ? slow + 1 : 0;
            worstSlow = Math.Max(worstSlow, slow);
            if (k.Z > 50.5f || MathF.Abs(k.X) > 11.5f) outside = true;
        }
        _out.WriteLine($"path {path:0.0} m in {ticks / 60f:0.0} s, longest slow spell {worstSlow / 60f:0.00} s, left the pocket {outside}");
        Assert.True(outside, "the winner never left the pocket");
        Assert.True(path > 18f, $"the winner drove {path:0.0} m");
        Assert.True(worstSlow < 90, $"stuck for {worstSlow / 60f:0.00} s");
    }
}
