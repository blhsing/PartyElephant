using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Tests;

public class MinigameSizzleTests
{
    private static MinigameSimTests.Harness Game(int n, int seed, BotSkill level = BotSkill.Hard)
    {
        var h = new MinigameSimTests.Harness("sizzle", n, seed, practice: false);
        foreach (var p in h.Players) h.Levels[p.PlayerId] = level;
        return h;
    }

    private static int Place(MinigameSimTests.Harness h, int playerId) => h.Game.Results.Single(r => r.PlayerId == playerId).Place;

    [Fact]
    public void Round_ends_when_everyone_has_finished_and_ranks_by_finishing_order()
    {
        var h = Game(6, 2);
        SizzleFrame? last = null;
        int ticks = h.RunToEnd(MinigameSimTests.MaxTicksPublic, _ => last = (SizzleFrame)h.Game.Snapshot());
        Assert.True(h.Game.IsFinished);
        Assert.True(ticks < SizzleCube.CapSeconds * 60, "should end before the cap");
        Assert.All(last!.Pn, p => { Assert.Equal(4, p.S); Assert.True(p.Fp > 0); });
        // the round ends on the tick the last player finished
        Assert.Equal(last.Pn.Max(p => p.Ft), last.Tm, 2);
        // places follow finishing time; equal times share the place
        foreach (var a in last.Pn)
        {
            Assert.Equal(a.Fp, Place(h, a.Id));
            Assert.Equal(1 + last.Pn.Count(b => b.Ft < a.Ft), a.Fp);
        }
        MinigameSimTests.AssertValidPlacements(h.Players, h.Game.Results);
    }

    [Fact]
    public void At_the_cap_unfinished_players_rank_below_finishers_and_tie_when_equal()
    {
        var h = Game(5, 3);
        int idle1 = h.Players[1].PlayerId, idle2 = h.Players[3].PlayerId;
        h.Idle.Add(idle1); h.Idle.Add(idle2);      // never flip: one face cooks (and burns), same progress → tie
        int ticks = h.RunToEnd(MinigameSimTests.MaxTicksPublic);
        Assert.Equal((int)(SizzleCube.CapSeconds * 60), ticks);
        var f = (SizzleFrame)h.Game.Snapshot();
        int finishers = f.Pn.Count(p => p.Fp > 0);
        Assert.Equal(3, finishers);
        Assert.Equal(Place(h, idle1), Place(h, idle2));
        Assert.Equal(finishers + 1, Place(h, idle1));
        foreach (var p in f.Pn.Where(p => p.Fp > 0)) Assert.True(Place(h, p.Id) <= finishers);
        MinigameSimTests.AssertValidPlacements(h.Players, h.Game.Results);
    }

    [Fact]
    public void The_very_last_cook_gets_at_most_ten_more_seconds()
    {
        var h = Game(4, 5);
        int idle = h.Players[2].PlayerId;
        h.Idle.Add(idle);                          // never flips: the only one left cooking once the others finish
        float lastFinish = 0;
        int ticks = h.RunToEnd(MinigameSimTests.MaxTicksPublic, _ =>
        {
            var f = (SizzleFrame)h.Game.Snapshot();
            lastFinish = f.Pn.Where(p => p.Id != idle).Max(p => p.Ft);
        });
        Assert.True(h.Game.IsFinished);
        Assert.True(ticks < SizzleCube.CapSeconds * 60, "should not wait for the cap");
        Assert.Equal(lastFinish + SizzleCube.LastCookSeconds, ticks / 60f, 1);
        Assert.Equal(4, Place(h, idle));           // last place, as it would be anyway
        MinigameSimTests.AssertValidPlacements(h.Players, h.Game.Results);
    }

    [Fact]
    public void Unfinished_rank_by_faces_then_by_the_face_on_the_pan()
    {
        // one bot plays Easy, one idles: at the cap whoever cooked more faces ranks higher
        var h = Game(3, 4);
        int easy = h.Players[1].PlayerId, idle = h.Players[2].PlayerId;
        h.Levels[easy] = BotSkill.Easy;
        h.Idle.Add(idle);
        int faceEasy = 0, faceIdle = 0;
        h.RunToEnd(MinigameSimTests.MaxTicksPublic, _ =>
        {
            var f = (SizzleFrame)h.Game.Snapshot();
            faceEasy = f.Pn[1].Nd; faceIdle = f.Pn[2].Nd;
        });
        Assert.True(h.Game.IsFinished);
        var fr = (SizzleFrame)h.Game.Snapshot();
        if (fr.Pn[1].Fp == 0 && faceEasy > faceIdle) Assert.True(Place(h, easy) < Place(h, idle));
        Assert.Equal(3, Place(h, idle));
    }

    [Fact]
    public void Quits_finished_players_keep_their_place_and_the_last_unfinished_quitting_ends_the_round()
    {
        var h = Game(4, 5);
        int idle = h.Players[3].PlayerId;
        h.Idle.Add(idle);
        int quitterDone = -1;
        // run until two bots have finished, then let one finisher and one cooking bot quit
        for (int t = 0; t < 120 * 60 && quitterDone < 0; t++)
        {
            h.Step();
            var f = (SizzleFrame)h.Game.Snapshot();
            var done = f.Pn.Where(p => p.Fp > 0).ToList();
            if (done.Count >= 1) quitterDone = done[0].Id;
        }
        Assert.True(quitterDone >= 0);
        h.Game.Eliminate(quitterDone);
        Assert.False(h.Game.IsFinished);
        h.Game.Eliminate(idle);                    // a cooking player quits: ranks below everyone still cooking
        h.RunToEnd(MinigameSimTests.MaxTicksPublic);
        Assert.True(h.Game.IsFinished);
        Assert.True(h.Game.Results.Max(r => r.Place) == Place(h, idle));
        Assert.True(Place(h, quitterDone) <= 2, "a finisher who quits keeps the finishing place");
        MinigameSimTests.AssertValidPlacements(h.Players, h.Game.Results);
    }

    [Fact]
    public void First_finisher_gets_win_later_finishers_a_lighter_cue()
    {
        var h = Game(4, 6);
        var cues = new List<(int Tick, int Player, string Haptic)>();
        int tick = 0;
        h.RunToEnd(MinigameSimTests.MaxTicksPublic, _ =>
        {
            tick++;
            foreach (var p in h.Players)
            {
                var fb = h.Game.PhoneFeedback(p.PlayerId);
                if (fb.Haptic is Haptics.Win or Haptics.Go) cues.Add((tick, p.PlayerId, fb.Haptic));
            }
        });
        var f = (SizzleFrame)h.Game.Snapshot();
        Assert.All(f.Pn.Where(p => p.Fp == 1), p => Assert.Contains(cues, c => c.Player == p.Id && c.Haptic == Haptics.Win));
        Assert.All(f.Pn.Where(p => p.Fp > 1), p => Assert.Contains(cues, c => c.Player == p.Id && c.Haptic == Haptics.Go));
        Assert.Equal(f.Pn.Count(p => p.Fp == 1), cues.Count(c => c.Haptic == Haptics.Win));   // no second win at the end
    }

    // ---- the rigid-body cube in the pan (SizzlePhysics) ----

    private static SizzlePhysics Settled(float tx = 0, float ty = 0, int ticks = 40)
    {
        var p = new SizzlePhysics();
        p.Reset();
        p.SetTilt(tx, ty);
        for (int t = 0; t < ticks; t++) p.Step(SimBase.Dt);
        return p;
    }

    /// <summary>Run until the cube rests (or is lost, or 3 s pass); the local face index on the pan floor.</summary>
    private static int RunToRest(SizzlePhysics p, out bool lost)
    {
        for (int t = 0; t < 180; t++)
        {
            p.Step(SimBase.Dt);
            if (p.Lost) break;
            if (t > 30 && p.RelSpeed < 0.02f && p.RelSpin < 0.1f && p.Touching >= 3 && !p.Tossing) break;
        }
        lost = p.Lost;
        return SizzleCube.FaceToward(p.Q, -p.PanUp, out _);
    }

    [Fact]
    public void A_resting_cube_stays_put_on_a_level_pan()
    {
        var p = Settled();
        var x0 = p.X; var q0 = p.Q;
        for (int t = 0; t < 600; t++) p.Step(SimBase.Dt);
        Assert.False(p.Lost);
        Assert.True((p.X - x0).Length() < 0.003f, $"drifted {(p.X - x0).Length()}");
        Assert.True(MathF.Abs(System.Numerics.Quaternion.Dot(p.Q, q0)) > 0.9999f);
        Assert.Equal(SizzlePhysics.Cube / 2, p.X.Y, 2);
        // a slight tilt (below the oil's slide angle) holds it too
        p.SetTilt(0.15f, -0.1f);
        var x1 = p.LocalPos;
        for (int t = 0; t < 300; t++) p.Step(SimBase.Dt);
        Assert.True((p.LocalPos - x1).Length() < 0.02f, $"slid {(p.LocalPos - x1).Length()} on the pan");
    }

    [Theory]
    [InlineData(1.6f)]
    [InlineData(1.9f)]
    [InlineData(2.3f)]
    public void A_deliberate_flick_lands_the_cube_on_a_new_face(float g)
    {
        var p = Settled();
        Assert.True(p.Toss(g, 0, 0));
        int down = RunToRest(p, out bool lost);
        Assert.False(lost);
        Assert.NotEqual(3, down);          // was −Y
        Assert.True(SizzleCube.FaceToward(p.Q, -p.PanUp, out float dot) == down && dot > 0.95f, "flat on a face");
    }

    [Theory]
    [InlineData(1f, 0f)]
    [InlineData(-1f, 0f)]
    [InlineData(0f, 1f)]
    [InlineData(0f, -1f)]
    public void Tilt_picks_the_way_the_cube_rolls(float ux, float uz)
    {
        // bots aim like this: tilt so the lifted edge is opposite the roll direction (−u), flick ≈ GoodFlick
        float tx = -ux * SizzleCube.BotTilt, ty = -uz * SizzleCube.BotTilt + SizzlePhysics.FarBias;
        var p = Settled(tx, ty, 30);
        p.Toss(SizzleCube.GoodFlick, tx, ty);
        p.SetTilt(0, 0);
        int down = RunToRest(p, out bool lost);
        Assert.False(lost);
        // a quarter turn toward u brings the face that pointed along u down (+X = 0, −X = 1, +Z = 4, −Z = 5)
        int toward = ux > 0 ? 0 : ux < 0 ? 1 : uz > 0 ? 4 : 5;
        Assert.Equal(toward, down);
    }

    [Fact]
    public void A_too_hard_flick_loses_the_cube()
    {
        foreach (float g in new[] { 3.6f, 4.5f, 6f })
        {
            var p = Settled();
            p.Toss(g, 0, 0);
            RunToRest(p, out bool lost);
            Assert.True(lost, $"flick {g} g should send the cube out");
        }
    }

    [Fact]
    public void A_badly_tilted_toss_loses_the_cube()
    {
        var p = Settled(1f, 0, 60);        // the pan held well tipped: the cube slid against the low wall
        p.Toss(2.6f, 1f, 0);
        RunToRest(p, out bool lost);
        Assert.True(lost);
    }

    [Fact]
    public void A_weak_flick_only_hops()
    {
        var p = Settled();
        p.Toss(0.9f, 0, 0);
        Assert.Equal(3, RunToRest(p, out bool lost));
        Assert.False(lost);
    }

    [Fact]
    public void Flick_input_is_clamped_for_fairness()
    {
        var a = Settled(); var b = Settled();
        a.Toss(SizzlePhysics.FlickMax, 0, 0);
        b.Toss(50f, 0, 0);
        for (int t = 0; t < 40; t++) { a.Step(SimBase.Dt); b.Step(SimBase.Dt); }
        Assert.Equal(a.X, b.X);
        Assert.Equal(a.Q, b.Q);
    }

    [Fact]
    public void The_simulation_is_deterministic()
    {
        string Run()
        {
            var h = Game(8, 9, BotSkill.Normal);
            var sb = new System.Text.StringBuilder();
            for (int t = 0; t < 900; t++)
            {
                h.Step();
                if (t % 30 == 0) sb.Append(System.Text.Json.JsonSerializer.Serialize(h.Game.Snapshot()));
            }
            return sb.ToString();
        }
        Assert.Equal(Run(), Run());
    }

    [Theory]
    [InlineData(BotSkill.Easy)]
    [InlineData(BotSkill.Normal)]
    [InlineData(BotSkill.Hard)]
    [InlineData(BotSkill.Expert)]
    public void Bots_finish_at_every_level(BotSkill level)
    {
        var h = Game(6, 12, level);
        int lost = 0;
        h.RunToEnd(MinigameSimTests.MaxTicksPublic, _ =>
        {
            var fr = (SizzleFrame)h.Game.Snapshot(); foreach (var e in fr.Ev) if (e.K == "lost" && e.T == fr.T) lost++;
        });
        var f = (SizzleFrame)h.Game.Snapshot();
        int finished = f.Pn.Count(p => p.Fp > 0);
        float slowest = f.Pn.Where(p => p.Fp > 0).Select(p => p.Ft).DefaultIfEmpty(0).Max();
        Assert.True(level == BotSkill.Easy ? finished >= 4 : finished == 6, $"{level}: {finished}/6 finished, {lost} cubes lost");
        if (level >= BotSkill.Hard) Assert.True(slowest < 60, $"{level}: slowest finisher {slowest} s");
    }
}
