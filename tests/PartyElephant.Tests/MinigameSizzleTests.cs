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
}
