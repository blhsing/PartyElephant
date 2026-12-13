using System.Numerics;
using PartyElephant.Game.Highlights;
using PartyElephant.Game.Pop;
using PartyElephant.Game.Rally;

namespace PartyElephant.Tests;

/// <summary>The winner's celebration shot: the rig (in front at eye height, then round the side, ending behind) and how the Rally and Pop directors
/// fit it in (it cuts in at once, runs its course, then the race is filmed again).</summary>
public class GameCelebrateShotTests
{
    private const double Dt = 1 / 60.0;

    [Fact]
    public void The_rig_opens_in_front_at_eye_height_swings_round_one_side_and_ends_behind_rigid_to_the_kart()
    {
        var rigs = new CamRigs { SmoothHeight = false };
        var pos = Vector3.Zero; float heading = 0f, speed = 12f;      // driving north (-Z)
        float maxStep = 0, maxJerk = 0;
        Vector3? prevStep = null;
        Vector3? prevRel = null;
        bool sawSide = false;
        for (double t = 0; t <= CamRigs.CelebrateSeconds; t += Dt)
        {
            pos += new Vector3(MathF.Sin(heading), 0, -MathF.Cos(heading)) * speed * (float)Dt;
            var k = new HlKart(7, pos, heading, speed, 5, 1);
            var p = rigs.Celebrate(k, t, 1f, Dt);
            var rel = p.Pos - pos;
            var fwd = new Vector3(MathF.Sin(heading), 0, -MathF.Cos(heading));
            float ahead = Vector3.Dot(rel with { Y = 0 }, fwd), right = Vector3.Dot(rel with { Y = 0 }, new Vector3(-fwd.Z, 0, fwd.X));
            if (t < 1.5)
            {
                Assert.True(ahead > 4.2f, $"in front at {t:0.00}: {ahead:0.0}");
                Assert.InRange(rel.Y, 1.2f, 1.8f);                       // the driver's eye height
                Assert.True(p.Look.Y - pos.Y < rel.Y, "looking back at the face, not over it");
            }
            if (t > 3.2 && t < 3.8 && right > 4f) sawSide = true;      // halfway round: beside the kart, on the chosen side
            if (t > CamRigs.CelebrateFront + CamRigs.CelebrateSwing + 0.1) Assert.True(ahead < -6f, $"behind at the end: {ahead:0.0}");
            if (prevRel is { } pr)
            {
                var step = rel - pr;
                maxStep = MathF.Max(maxStep, step.Length());
                if (prevStep is { } ps) maxJerk = MathF.Max(maxJerk, (step - ps).Length());
                prevStep = step;
            }
            prevRel = rel;
        }
        Assert.True(sawSide);
        Assert.True(maxStep < 0.2f, $"an unhurried swing (largest step {maxStep:0.000} m per frame)");
        Assert.True(maxJerk < 0.012f, $"eased, no jolt relative to the kart (largest change of step {maxJerk:0.0000} m)");
    }

    private static readonly DirTrack Track = new(1000f, 3, Vector3.Zero);

    [Fact]
    public void The_rally_director_cuts_to_the_winner_at_once_then_films_the_race_again()
    {
        var d = new RallyShotDirector();
        var karts = new List<DirKart>
        {
            new(1, new Vector3(0, 0, -10), 0, 13, 1, 5, 3010, true),            // the winner, cruising after the line
            new(2, new Vector3(3, 0, 300), 0, 25, 2, 0, 2700, false),
            new(3, new Vector3(6, 0, 304), 0, 25, 3, 0, 2696, false),           // a close fight for second
        };
        for (int i = 0; i < 30; i++) d.Update(1 / 30.0, 100 + i / 30.0, true, false, karts, Track);
        Assert.NotEqual(ShotKind.Celebrate, d.Kind);
        d.Celebrate(1);
        d.Update(1 / 30.0, 101.1, true, false, karts, Track);
        Assert.Equal(ShotKind.Celebrate, d.Kind);
        Assert.Equal(1, d.Target);
        for (double t = 0; t < CamRigs.CelebrateSeconds - 0.2; t += 1 / 30.0) d.Update(1 / 30.0, 101.2 + t, true, false, karts, Track);
        Assert.Equal(ShotKind.Celebrate, d.Kind);                                   // a crash elsewhere does not cut the moment short
        for (double t = 0; t < 1.0; t += 1 / 30.0) d.Update(1 / 30.0, 108 + t, true, false, karts, Track);
        Assert.NotEqual(ShotKind.Celebrate, d.Kind);                                // then the rest of the race
        Assert.False(d.Celebrating);
    }

    [Fact]
    public void The_pop_director_cuts_to_the_winner_at_once()
    {
        var d = new PopShotDirector();
        var karts = new List<PopDirKart> { new(1, new Vector3(0, 0, 0), 0, 7, 3, 0, false, false, 1), new(2, new Vector3(20, 0, 0), 0, 0, 0, 7, false, false, 2) };
        var arena = new PopArenaInfo(60, 60, Vector3.Zero);
        for (int i = 0; i < 60; i++) d.Update(1 / 30.0, true, false, karts, arena, 30, false);
        d.Celebrate(1);
        d.Update(1 / 30.0, true, false, karts, arena, 30, false);
        Assert.Equal(PopShot.Celebrate, d.Kind);
        Assert.Equal(1, d.Target);
    }
}
