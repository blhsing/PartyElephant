using System.Numerics;
using PartyElephant.Game.Rally;

namespace PartyElephant.Tests;

/// <summary>The broadcast director of Jingle Rally: which shot, when to cut (game/src/Minigames/Rally/Logic).</summary>
public class GameRallyShotTests
{
    private static readonly DirTrack Track = new(1000f, 3, new Vector3(0, 0, 0));

    private static DirKart K(int id, int place, float progress, float speed = 25f, int state = 0, bool fin = false) =>
        new(id, new Vector3(id * 3f, 0, -progress), 0, speed, place, state, progress, fin);

    private static List<DirKart> Field(int n, float spacing = 40f)
    {
        var l = new List<DirKart>();
        for (int i = 0; i < n; i++) l.Add(K(i + 1, i + 1, 500 - i * spacing));
        return l;
    }

    private static void Run(RallyShotDirector d, double seconds, List<DirKart> karts, double t0 = 20, bool started = true, bool ended = false)
    {
        for (double t = 0; t < seconds; t += 1 / 30.0) d.Update(1 / 30.0, t0 + t, started, ended, karts, Track);
    }

    [Fact]
    public void The_grid_is_filmed_until_go_then_the_leader()
    {
        var d = new RallyShotDirector();
        var f = Field(4);
        Run(d, 2, f, 0, started: false);
        Assert.Equal(ShotKind.Grid, d.Kind);
        Run(d, 0.5, f, 20);
        Assert.Equal(ShotKind.Leader, d.Kind);
        Assert.Equal(1, d.Target);
    }

    [Fact]
    public void A_big_field_gets_the_helicopter_at_the_start()
    {
        var d = new RallyShotDirector();
        var f = Field(30, 4f);
        Run(d, 0.3, f, 1);
        Assert.Equal(ShotKind.Overview, d.Kind);
    }

    [Fact]
    public void A_close_fight_behind_a_far_leader_is_cut_to_after_the_minimum_dwell_but_not_before()
    {
        var d = new RallyShotDirector();
        var f = new List<DirKart> { K(1, 1, 700), K(2, 2, 500), K(3, 3, 495), K(4, 4, 300) };
        Run(d, 0.2, new List<DirKart> { K(1, 1, 700), K(2, 2, 400), K(3, 3, 300), K(4, 4, 200) });       // leader shot first
        Assert.Equal(ShotKind.Leader, d.Kind);
        Run(d, 1.0, f);
        Assert.Equal(ShotKind.Leader, d.Kind);            // under the minimum dwell: no cut yet
        Run(d, 3.0, f);
        Assert.Equal(ShotKind.Battle, d.Kind);
        Assert.Equal([2, 3], new[] { d.Target, d.Target2 });
    }

    [Fact]
    public void No_shot_is_shorter_than_the_minimum_dwell()
    {
        var d = new RallyShotDirector();
        var f = new List<DirKart> { K(1, 1, 700), K(2, 2, 500), K(3, 3, 495), K(4, 4, 300), K(5, 5, 100) };
        var cuts = new List<double>();
        double now = 0, last = 0;
        for (int i = 0; i < 30 * 120; i++)
        {
            now += 1 / 30.0;
            // the pair keeps changing places: noise on the fight
            f[1] = K(2, 2, 500 + (float)Math.Sin(now) * 6);
            f[2] = K(3, 3, 495 + (float)Math.Cos(now * 1.3) * 6);
            d.Update(1 / 30.0, now, true, false, f, Track);
            if (d.Cut) { if (cuts.Count > 0) Assert.True(now - last >= RallyShotDirector.MinDwell - 0.05, $"cut after {now - last:F2} s"); cuts.Add(now); last = now; }
        }
        Assert.True(cuts.Count >= 4, "the picture should keep changing");
    }

    [Fact]
    public void A_crash_at_the_front_is_shown_briefly_and_not_twice_in_a_row()
    {
        var d = new RallyShotDirector();
        var f = Field(8);
        Run(d, 5, f);
        d.Incident(2, new Vector3(5, 0, -460));
        Run(d, 0.2, f, 25);
        Assert.Equal(ShotKind.Crash, d.Kind);
        Run(d, 4.5, f, 26);
        Assert.NotEqual(ShotKind.Crash, d.Kind);
        d.Incident(3, new Vector3(5, 0, -420));
        Run(d, 0.3, f, 31);
        Assert.NotEqual(ShotKind.Crash, d.Kind);          // too soon after the last crash shot
    }

    [Fact]
    public void A_crash_far_down_the_field_of_a_big_race_is_ignored()
    {
        var d = new RallyShotDirector();
        var f = Field(20, 10f);
        Run(d, 14, f);
        d.Incident(18, new Vector3(0, 0, -300));
        Run(d, 0.5, f, 40);
        Assert.NotEqual(ShotKind.Crash, d.Kind);
    }

    [Fact]
    public void The_finish_line_camera_takes_over_on_the_last_lap_and_the_winner_at_the_end()
    {
        var d = new RallyShotDirector();
        var f = Field(6);
        Run(d, 5, f);
        f[0] = K(1, 1, 2950);         // 50 m before the end of three laps of 1000 m
        Run(d, 2.5, f, 30);
        Assert.Equal(ShotKind.FinishLine, d.Kind);
        Assert.Equal(1, d.Target);
        f[0] = K(1, 1, 3000, 25, 5, true);
        Run(d, 10, f, 40, ended: true);
        Assert.Equal(ShotKind.Winner, d.Kind);
        Assert.Equal(1, d.Target);
    }

    [Fact]
    public void Quitters_are_never_the_leader_to_film()
    {
        var d = new RallyShotDirector();
        var f = new List<DirKart> { K(1, 1, 700, 0, 6), K(2, 2, 500), K(3, 3, 300) };
        Run(d, 1, f);
        Assert.Equal(2, d.Target);
    }
}
