using System.Numerics;
using PartyElephant.Game.Minigames;

namespace PartyElephant.Tests;

/// <summary>The subject-in-view camera logic of the kart games: the occlusion score and the angle picker (game/src/Minigames/Common/Logic/KartSight.cs).</summary>
public class GameKartSightTests
{
    private const double Dt = 1 / 60.0;

    // the subject heads north (-Z); the rig films it from 7 m behind, 2.6 m up
    private static readonly Vector3 BasePos = new(0, 2.6f, 7f), BaseLook = new(0, 0.8f, -6f);

    [Fact]
    public void A_kart_between_the_camera_and_the_subject_hides_it_and_one_beside_does_not()
    {
        var subject = new SightKart(1, Vector3.Zero, 0);
        var blocker = new SightKart(2, new Vector3(0, 0, 3.6f), 0);
        var beside = new SightKart(3, new Vector3(4.5f, 0, 2f), 0);
        Assert.True(KartSight.HiddenByKarts(new Vector3(0, 1.2f, 8f), subject, [subject, blocker]) > 0.7f);
        Assert.Equal(0f, KartSight.HiddenByKarts(new Vector3(0, 1.2f, 8f), subject, [subject, beside]));
        // from high above the blocker no longer covers it
        Assert.True(KartSight.HiddenByKarts(new Vector3(0, 12f, 8f), subject, [subject, blocker]) < 0.3f);
    }

    [Fact]
    public void A_scenery_line_test_counts_too()
    {
        var subject = new SightKart(1, Vector3.Zero, 0);
        Assert.Equal(1f, KartSight.Hidden(BasePos, subject, [subject], (_, _) => false));
        Assert.Equal(0f, KartSight.Hidden(BasePos, subject, [subject], (_, _) => true));
    }

    [Fact]
    public void A_clear_shot_keeps_the_rig_pose_exactly()
    {
        var p = new SightPicker();
        var subject = new SightKart(1, Vector3.Zero, 0);
        for (int i = 0; i < 120; i++)
        {
            var (pos, look) = p.Step(1, BasePos, BaseLook, subject, null, [subject, new SightKart(2, new Vector3(6, 0, -3), 0)], null, null, Dt);
            Assert.Equal(BasePos, pos);
            Assert.Equal(BaseLook, look);
        }
        Assert.False(p.Active);
    }

    [Fact]
    public void A_blocked_subject_makes_the_camera_orbit_smoothly_to_a_clear_angle_after_the_grace_and_back_later()
    {
        var p = new SightPicker();
        var subject = new SightKart(1, Vector3.Zero, 0);
        var blocker = new SightKart(2, new Vector3(0, 0, 3.6f), 0);
        var karts = new[] { subject, blocker };
        Vector3 prev = BasePos;
        // the shot starts clear; then a kart pulls in behind the subject. A blink shorter than the grace does not move the camera
        Assert.Equal(BasePos, p.Step(1, BasePos, BaseLook, subject, null, [subject, blocker with { Pos = new Vector3(30, 0, 30) }], null, null, Dt).Pos);
        for (int i = 0; i < 12; i++) Assert.Equal(BasePos, p.Step(1, BasePos, BaseLook, subject, null, karts, null, null, Dt).Pos);
        Assert.True(p.BaseHidden >= 0.4f, $"base hidden {p.BaseHidden}");
        float maxStep = 0;
        for (int i = 0; i < 180; i++)
        {
            var (pos, _) = p.Step(1, BasePos, BaseLook, subject, null, karts, null, null, Dt);
            maxStep = MathF.Max(maxStep, (pos - prev).Length());
            prev = pos;
        }
        Assert.True(p.Active);
        Assert.NotNull(p.Chosen);
        Assert.True(p.OutHidden < 0.15f, $"still hidden {p.OutHidden} on {p.Chosen}");
        Assert.True(maxStep < 0.35f, $"camera jumped {maxStep} m in one frame");
        Assert.Equal(1, p.Switches);
        // the blocker drives off: after the hold and a clear second the camera returns to the rig's pose and hands over exactly
        var gone = new[] { subject, blocker with { Pos = new Vector3(30, 0, 30) } };
        bool back = false;
        for (int i = 0; i < 360 && !back; i++)
        {
            var (pos, _) = p.Step(1, BasePos, BaseLook, subject, null, gone, null, null, Dt);
            maxStep = MathF.Max(maxStep, (pos - prev).Length());
            prev = pos;
            back = !p.Active && pos == BasePos;
        }
        Assert.True(back);
        Assert.True(maxStep < 0.35f, $"camera jumped {maxStep} m in one frame");
    }

    [Fact]
    public void The_picker_keeps_the_second_kart_in_view_where_it_can()
    {
        var p = new SightPicker();
        var subject = new SightKart(1, Vector3.Zero, 0);
        var other = new SightKart(2, new Vector3(3.2f, 0, -1f), 0);
        // a blocker behind the subject, and a wall of karts on the right: the clear angles on the left would hide the other kart behind the subject
        var karts = new List<SightKart> { subject, other, new(3, new Vector3(0, 0, 3.6f), 0) };
        for (int i = 0; i < 200; i++) p.Step(1, BasePos, BaseLook, subject, other, karts, null, null, Dt);
        Assert.True(p.Active);
        Assert.True(KartSight.HiddenByKarts(PosOf(p, subject, other, karts), other, karts) < 0.5f);
    }

    [Fact]
    public void A_kart_about_to_cut_into_the_line_of_sight_starts_the_move_early()
    {
        var p = new SightPicker();
        var subject = new SightKart(1, Vector3.Zero, 0);
        var now = new[] { subject, new SightKart(2, new Vector3(6, 0, 3.6f), 0) };          // beside the line now
        var ahead = new[] { subject, new SightKart(2, new Vector3(0, 0, 3.6f), 0) };        // in it a moment later
        Assert.Equal(BasePos, p.Step(1, BasePos, BaseLook, subject, null, now, null, null, Dt, now).Pos);
        for (int i = 0; i < 30; i++) p.Step(1, BasePos, BaseLook, subject, null, now, null, null, Dt, ahead);
        Assert.Equal(0f, KartSight.HiddenByKarts(BasePos, subject, now));
        Assert.True(p.Active, "the picker waits for the kart to arrive");
    }

    private static Vector3 PosOf(SightPicker p, SightKart s, SightKart o, List<SightKart> k) => p.Step(1, BasePos, BaseLook, s, o, k, null, null, Dt).Pos;

    [Fact]
    public void A_new_shot_starts_on_the_rig_pose_when_clear_and_cuts_straight_to_a_clear_angle_when_not()
    {
        var p = new SightPicker();
        var subject = new SightKart(1, Vector3.Zero, 0);
        var karts = new[] { subject, new SightKart(2, new Vector3(0, 0, 3.6f), 0) };
        var cut = p.Step(1, BasePos, BaseLook, subject, null, karts, null, null, Dt).Pos;
        Assert.True(p.Active);
        Assert.NotEqual(BasePos, cut);
        Assert.True(KartSight.HiddenByKarts(cut, subject, karts) < 0.15f);
        // the next frames hold that angle (no glide from the blocked pose)
        Assert.True((p.Step(1, BasePos, BaseLook, subject, null, karts, null, null, Dt).Pos - cut).Length() < 0.05f);
        var clear = new[] { subject, new SightKart(2, new Vector3(30, 0, 30), 0) };
        Assert.Equal(BasePos, p.Step(2, BasePos, BaseLook, subject, null, clear, null, null, Dt).Pos);
        Assert.False(p.Active);
    }
}
