using System.Numerics;
using PartyElephant.Game.Highlights;
using PartyElephant.Game.Minigames;

namespace PartyElephant.Tests;

/// <summary>The shot limits of the kart games' TV (game/src/Minigames/Common/Logic/ShotLimit.cs): no lens more than 40 degrees over its subject kart, no
/// subject kart over 38 % of the frame height; the candidate angles of the picker, the clear-view swing and the highlight rigs keep to them.</summary>
public class GameShotLimitTests
{
    private const double Dt = 1 / 60.0;
    private const float Cap = ShotLimit.MaxElevationDeg;
    private static readonly Vector3 Aim = new(0, 0.8f, 0);

    [Fact]
    public void A_lens_within_the_limit_is_left_alone()
    {
        var p = new Vector3(0, 2.6f, 7f);
        Assert.Equal(p, ShotLimit.CapElevation(p, Aim));
        Assert.True(ShotLimit.ElevationDeg(p, Aim) < 15f);
    }

    [Theory]
    [InlineData(0f, 20.6f, 7f)]       // the reported shot: the Leader chase lifted 18 m straight up
    [InlineData(0f, 13.6f, 7f)]
    [InlineData(0.01f, 18f, 0f)]      // straight over the kart
    [InlineData(3f, 15f, -2f)]
    public void A_steep_lens_comes_down_onto_the_limit(float x, float y, float z)
    {
        var p = new Vector3(x, y, z);
        var r = ShotLimit.CapElevation(p, Aim, away: new Vector3(0, 0, 1));
        Assert.True(ShotLimit.ElevationDeg(r, Aim) <= Cap + 0.01f, $"{ShotLimit.ElevationDeg(r, Aim)}");
        Assert.True(ShotLimit.ElevationDeg(r, Aim) > Cap - 2f, "no lower than needed");
        // the same distance from the subject (the framing keeps its size)
        Assert.Equal((p - Aim).Length(), (r - Aim).Length(), 2);
    }

    [Fact]
    public void A_floor_that_keeps_the_lens_up_makes_it_step_back_instead()
    {
        // a hill crest round the subject: the lens may not be lower than 9 m
        Vector3 Floor(Vector3 v) => v with { Y = MathF.Max(v.Y, 9f) };
        var r = ShotLimit.CapElevation(new Vector3(0, 12f, 4f), Aim, floor: Floor);
        Assert.True(r.Y >= 9f);
        Assert.True(ShotLimit.ElevationDeg(r, Aim) <= Cap + 0.01f, $"{ShotLimit.ElevationDeg(r, Aim)}");
    }

    [Fact]
    public void The_chase_framing_is_inside_the_fill_limit_and_the_zoomed_overhead_is_not()
    {
        var kart = new SightKart(1, Vector3.Zero, 0);
        // the Leader chase: 7 m behind, 2.6 m up, 55 degrees
        float chase = ShotLimit.Fill(new Vector3(0, 2.6f, 7f), new Vector3(0, 0.8f, -6f), 55f, kart);
        Assert.InRange(chase, 0.15f, ShotLimit.MaxFill);
        // the reported shot: 20 m over the kart, the lens narrowed so a 1.5 m kart fills 22 % (FrameFov): the roof fills about half the picture
        var cam = new Vector3(0, 20.6f, 7f);
        float zoomFov = 2f * MathF.Atan(1.5f / (0.22f * 2f * (cam - new Vector3(0, 0.7f, 0)).Length())) * 180f / MathF.PI;
        Assert.True(ShotLimit.Fill(cam, Aim, zoomFov, kart) > 0.4f);
        float min = ShotLimit.MinFov(cam, Aim, kart);
        Assert.True(min > zoomFov);
        Assert.InRange(ShotLimit.Fill(cam, Aim, min, kart), ShotLimit.MaxFill - 0.02f, ShotLimit.MaxFill + 0.005f);
    }

    [Fact]
    public void The_fill_counts_only_the_part_inside_the_frame()
    {
        var kart = new SightKart(1, Vector3.Zero, 0);
        // a lens inside the kart fills the frame; one looking away from it sees a share of nothing
        Assert.Equal(1f, ShotLimit.Fill(new Vector3(0, 0.8f, 0), new Vector3(0, 0.8f, -5), 55f, kart));
        Assert.True(ShotLimit.Fill(new Vector3(0, 2.6f, 7f), new Vector3(0, 30f, 7.5f), 55f, kart) < 0.05f);
    }

    [Fact]
    public void No_picker_candidate_looks_down_more_than_the_limit()
    {
        Assert.NotEmpty(SightPicker.CandidateAngles);
        foreach (var c in SightPicker.CandidateAngles) Assert.True(c.Phi <= Cap - 2f, $"{c.Name} at {c.Phi} degrees");
        Assert.DoesNotContain(SightPicker.CandidateAngles, c => c.Name is "overhead" or "high");
    }

    [Fact]
    public void No_clear_view_candidate_looks_down_more_than_the_limit()
    {
        var basePos = new Vector3(0, 2.6f, 7f);
        Assert.NotEmpty(ShotLimit.ClearViewAngles);
        for (int i = 0; i < ShotLimit.ClearViewAngles.Length; i++)
        {
            Assert.True(ShotLimit.ClearViewAngles[i].ElevDeg <= Cap - 2f);
            var c = ShotLimit.ClearViewSpot(Aim, basePos, i);
            Assert.True(ShotLimit.ElevationDeg(c, Aim) <= Cap - 1f, $"candidate {i} at {ShotLimit.ElevationDeg(c, Aim)} degrees");
            Assert.True((c - Aim).Length() >= (basePos - Aim).Length() - 0.01f, "never closer than the rig");
        }
    }

    [Fact]
    public void The_picker_keeps_to_the_limit_when_the_lens_floor_lifts_its_angle_and_in_a_packed_field()
    {
        var p = new SightPicker();
        var subject = new SightKart(1, Vector3.Zero, 0);
        // karts all round the subject (a packed field): only high angles are clear
        var karts = new List<SightKart> { subject };
        int id = 2;
        foreach (var (x, z) in new[] { (0f, 3.6f), (3.2f, 0f), (-3.2f, 0f), (0f, -3.6f), (3f, 3.4f), (-3f, 3.4f), (3f, -3.4f), (-3f, -3.4f) })
            karts.Add(new SightKart(id++, new Vector3(x, 0, z), 0));
        // a lens floor 5 m up everywhere (a bank beside the road)
        Vector3 Place(Vector3 v) => v with { Y = MathF.Max(v.Y, 5f) };
        float worst = 0;
        for (int i = 0; i < 240; i++)
        {
            var (pos, _) = p.Step(1, new Vector3(0, 2.6f, 7f), new Vector3(0, 0.8f, -6f), subject, null, karts, Place, null, Dt);
            if (p.Active) worst = MathF.Max(worst, ShotLimit.ElevationDeg(pos, Aim));
        }
        Assert.True(p.Switches > 0);
        Assert.True(worst <= Cap + 0.01f, $"{worst} degrees");
    }

    [Fact]
    public void Every_highlight_rig_stays_under_the_limit()
    {
        // (not the onboard lens: it sits on the kart and looks ahead along the road, a driver's view, not a view of the kart)
        var rigs = new[] { CamRig.Chase, CamRig.Battle, CamRig.Orbit, CamRig.Heli, CamRig.Crane, CamRig.LongLens, CamRig.LowTight, CamRig.ItemLaunch, CamRig.Celebrate, CamRig.Finish, CamRig.Rail };
        foreach (var rig in rigs)
            foreach (float speed in new[] { 0f, 12f, 30f })
                foreach (int side in new[] { 1, -1 })
                foreach (bool close in new[] { false, true })
                {
                    var cr = new CamRigs();
                    float worst = -90;
                    for (double t = 0; t < 8; t += Dt)
                    {
                        var pos = new Vector3(0, 0, -(float)t * speed);
                        var s = new HlKart(1, pos, 0, speed, 0, 1);
                        HlKart? o = rig is CamRig.Battle or CamRig.Heli ? new HlKart(2, pos + new Vector3(2.5f, 0, 3f), 0, speed, 0, 2) : null;
                        var rin = new RigIn(rig, t, s, o, Vector3.Zero, new Vector3(0, 0, -1), side, null, new Vector3(0, 0, -60), new Vector3(0, 0, -1), 8f, 0f, close);
                        var pose = cr.Compute(rin, Dt);
                        worst = MathF.Max(worst, ShotLimit.ElevationDeg(pose.Pos, pos + new Vector3(0, 0.8f, 0)));
                    }
                    Assert.True(worst <= Cap, $"{rig} at {speed} m/s, side {side}, close {close}: {worst:0.0} degrees");
                }
    }
    [Fact]
    public void A_lens_right_behind_the_head_is_pushed_back_and_the_whole_kart_comes_into_the_frame()
    {
        var kart = new SightKart(1, Vector3.Zero, 0);
        // the reported Leader shot: the lens about 1 m behind the driver's head, the kart cut off at the bottom of the frame
        var cam = new Vector3(0, 1.9f, 2.6f);
        var look = new Vector3(0, 1.2f, -10f);
        Assert.False(ShotLimit.WholeInFrame(cam, look, 55f, kart));
        var r = ShotLimit.KeepDistance(cam, Aim);
        Assert.True((r - Aim).Length() >= ShotLimit.MinDistance - 0.01f);
        Assert.True(r.Z > cam.Z, "pushed back along its own bearing");
        Assert.True(ShotLimit.ElevationDeg(r, Aim) <= Cap);
        float fov = MathF.Max(55f, ShotLimit.MinFov(r, look, kart));
        Assert.True(ShotLimit.WholeInFrame(r, look, fov, kart));
        Assert.True(ShotLimit.Fill(r, look, fov, kart) <= ShotLimit.MaxFill + 0.005f);
        // a lens far enough away is left alone
        Assert.Equal(new Vector3(0, 4f, 12f), ShotLimit.KeepDistance(new Vector3(0, 4f, 12f), Aim));
    }

    [Fact]
    public void A_slope_behind_the_lens_never_sends_it_far_away()
    {
        // the ground rises 1 m per metre behind the kart (+Z): every step back along the ground lifts the lens again
        Vector3 Floor(Vector3 v) => v with { Y = MathF.Max(v.Y, 1.5f + MathF.Max(0f, v.Z)) };
        var start = new Vector3(0, 12f, 6f);
        var r = ShotLimit.CapElevation(start, Aim, floor: Floor);
        Assert.True((r - Aim).Length() < 30f, $"the lens went {(r - Aim).Length():0} m away");
        // it found a spot round the kart where the ground is low instead
        Assert.True(ShotLimit.ElevationDeg(r, Aim) <= Cap + 0.01f, $"{ShotLimit.ElevationDeg(r, Aim)}");
    }

    [Fact]
    public void A_second_kart_far_away_does_not_drag_the_pair_framing_off_the_subject()
    {
        // a homing item from 200 m away: the chase, battle and helicopter rigs film the hit kart, not the middle of the track between the two
        foreach (var rig in new[] { CamRig.Chase, CamRig.Battle, CamRig.Heli })
        {
            var cr = new CamRigs();
            var s = new HlKart(1, Vector3.Zero, 0, 20, 0, 1);
            var far = new HlKart(2, new Vector3(150f, 0, 140f), 0, 20, 0, 2);
            var pose = cr.Compute(new RigIn(rig, 0.5, s, far, Vector3.Zero, new Vector3(0, 0, -1), 1, null, default, new Vector3(0, 0, -1), 8f, 0f), Dt);
            Assert.True((pose.Pos - s.Pos).Length() < 40f, $"{rig}: the lens is {(pose.Pos - s.Pos).Length():0} m from its kart");
        }
    }

    [Fact]
    public void Ordinary_shots_are_wide_and_only_a_moment_that_earns_it_gets_a_close_up()
    {
        Assert.False(HlTable.CloseUp(HlKind.Overtake));
        Assert.False(HlTable.CloseUp(HlKind.ItemUse));
        Assert.False(HlTable.CloseUp(HlKind.LeadChange));
        Assert.False(HlTable.CloseUp(HlKind.ItemHit));
        Assert.True(HlTable.MediumUp(HlKind.ItemHit));
        Assert.True(HlTable.MediumUp(HlKind.BalloonPop));
        Assert.True(HlTable.CloseUp(HlKind.Elimination));
        Assert.True(HlTable.CloseUp(HlKind.Crash));
        Assert.True(HlTable.CloseUp(HlKind.PhotoFinish));
        var kart = new SightKart(1, Vector3.Zero, 0);
        foreach (var rig in new[] { CamRig.Chase, CamRig.Battle, CamRig.Orbit, CamRig.ItemLaunch })
        {
            float Fill(bool close, bool medium = false)
            {
                var cr = new CamRigs();
                CamPose pose = default;
                for (int i = 0; i < 30; i++)
                    pose = cr.Compute(new RigIn(rig, i * Dt, new HlKart(1, Vector3.Zero, 0, 20, 0, 1), rig == CamRig.Battle ? new HlKart(2, new Vector3(2.5f, 0, 3f), 0, 20, 0, 2) : null,
                        Vector3.Zero, new Vector3(0, 0, -1), 1, null, default, new Vector3(0, 0, -1), 8f, 0f, close, medium), Dt);
                return ShotLimit.Fill(pose.Pos, pose.Look, pose.Fov, kart);
            }
            float wide = Fill(false), near = Fill(true), mid = Fill(false, true);
            Assert.True(mid > wide && mid < near, $"{rig}: the medium framing ({mid:0.00}) is between the wide ({wide:0.00}) and the close one ({near:0.00})");
            Assert.True(wide < 0.17f, $"{rig}: the wide framing fills {wide:0.00} of the frame height");
            Assert.True(near > wide, $"{rig}: the close-up is closer");
            Assert.True(near <= 0.40f, $"{rig}: the close-up fills {near:0.00}");
        }
    }
}
