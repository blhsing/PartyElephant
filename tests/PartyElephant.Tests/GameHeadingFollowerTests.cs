using System.Numerics;
using PartyElephant.Game.Highlights;

namespace PartyElephant.Tests;

/// <summary>The follow-camera heading: travel direction, held through spins, slides and hits, capped turn rate (game/src/Broadcast/Logic/HeadingFollower.cs).</summary>
public class GameHeadingFollowerTests
{
    private const double Dt = 1 / 60.0;

    [Fact]
    public void Follows_the_direction_of_travel_on_a_curve_and_starts_on_the_heading()
    {
        var f = new HeadingFollower();
        var p = new Vector3(0, 0, 0); float h = 0;
        float y0 = f.Follow(1, p, h, 3.2f, false, Dt);
        Assert.Equal(0f, y0, 3);
        for (int i = 0; i < 600; i++)
        {
            h += 0.3f * (float)Dt;                    // 17 deg/s curve at 20 m/s
            p += new Vector3(MathF.Sin(h), 0, -MathF.Cos(h)) * 20f * (float)Dt;
            f.Follow(1, p, h, 3.2f, false, Dt);
        }
        Assert.InRange(MathF.Abs(MathF.IEEERemainder(f.Yaw - h, 2 * MathF.PI)), 0f, 0.4f);
    }

    [Fact]
    public void A_forced_spin_does_not_turn_the_camera()
    {
        var f = new HeadingFollower();
        var p = new Vector3(0, 0, 0); float h = 0;
        for (int i = 0; i < 120; i++) { p += new Vector3(0, 0, -20f * (float)Dt); f.Follow(1, p, h, 3.2f, false, Dt); }
        float before = f.Yaw, maxStep = 0;
        for (int i = 0; i < 180; i++)                  // three seconds of a 720 deg/s spin while still sliding forward
        {
            h += 12.5f * (float)Dt;
            p += new Vector3(0, 0, -15f * (float)Dt);
            float prev = f.Yaw; f.Follow(1, p, h, 3.2f, false, Dt);
            maxStep = MathF.Max(maxStep, MathF.Abs(MathF.IEEERemainder(f.Yaw - prev, 2 * MathF.PI)));
        }
        Assert.InRange(MathF.Abs(MathF.IEEERemainder(f.Yaw - before, 2 * MathF.PI)), 0f, 0.15f);
        Assert.InRange(maxStep / (float)Dt, 0f, 60f * MathF.PI / 180f + 0.01f);
    }

    [Fact]
    public void A_hit_holds_the_heading_and_the_camera_turn_rate_is_capped_and_eases_back()
    {
        var f = new HeadingFollower();
        var p = new Vector3(0, 0, 0);
        for (int i = 0; i < 120; i++) { p += new Vector3(0, 0, -20f * (float)Dt); f.Follow(1, p, 0, 3.2f, false, Dt); }
        for (int i = 0; i < 60; i++) { p += new Vector3(0, 0, -20f * (float)Dt); f.Follow(1, p, 2.5f, 3.2f, true, Dt); }      // a hit: tumbling flag, body yaw thrown around
        Assert.InRange(MathF.Abs(MathF.IEEERemainder(f.Yaw, 2 * MathF.PI)), 0f, 0.05f);
        float maxRate = 0;
        // the kart now genuinely drives off 90 degrees to the right: the camera follows, never faster than 60 deg/s
        for (int i = 0; i < 400; i++)
        {
            p += new Vector3(20f * (float)Dt, 0, 0);
            float prev = f.Yaw; f.Follow(1, p, MathF.PI / 2, 3.2f, false, Dt);
            maxRate = MathF.Max(maxRate, MathF.Abs(MathF.IEEERemainder(f.Yaw - prev, 2 * MathF.PI)) / (float)Dt);
        }
        Assert.InRange(maxRate, 0f, 60f * MathF.PI / 180f + 0.02f);
        Assert.InRange(MathF.Abs(MathF.IEEERemainder(f.Yaw - MathF.PI / 2, 2 * MathF.PI)), 0f, 0.1f);
    }

    [Fact]
    public void A_slow_kart_holds_and_a_teleport_resets()
    {
        var f = new HeadingFollower();
        f.Follow(1, Vector3.Zero, 0, 3f, false, Dt);
        for (int i = 0; i < 120; i++) f.Follow(1, Vector3.Zero, 1.0f, 3f, false, Dt);       // standing still, body turned: the camera stays
        Assert.InRange(MathF.Abs(f.Yaw), 0f, 0.05f);
        float y = f.Follow(1, new Vector3(100, 0, 0), 2f, 3f, false, Dt);                  // a respawn far away
        Assert.Equal(2f, y, 2);
    }
}
