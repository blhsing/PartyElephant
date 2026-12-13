using System;
using System.Numerics;
using PartyElephant.Game.Pop;
using Xunit;

namespace PartyElephant.Tests;

/// <summary>The snow globe's Shake on the TV: the ground the karts drive on must not move under them (a camera following a kart
/// saw the whole arena jolt up and down by about a metre at 7 Hz while the kart stayed still); the shake shows in the room beyond the glass.</summary>
public class PopGlobeShakeTests
{
    [Fact]
    public void Ground_under_the_karts_stays_put_while_the_globe_shakes()
    {
        float worst = 0;
        // the largest arena (outer ring 88 m), the central dais, a ramp top
        Vector3[] pts = [new(88, 0, 0), new(0, 0, 88), new(-62, 0, -62), new(0, 0.4f, 9), new(30, 4.5f, -20)];
        for (int i = 0; i < 5 * 60; i++)
        {
            float t = i / 60f;
            foreach (var p in pts) worst = MathF.Max(worst, PopGlobeShake.ContentsOffset(p, t, 1f).Length());
        }
        Assert.True(worst < 0.01f, $"the arena moves {worst * 100:0.0} cm under the karts during the Shake");
    }

    [Fact]
    public void The_room_beyond_the_glass_shows_the_shake()
    {
        float peak = 0;
        for (int i = 0; i < 2 * 60; i++) peak = MathF.Max(peak, PopGlobeShake.Room(i / 60f, 1f).Pos.Length());
        Assert.True(peak > 0.05f, $"room shake peak {peak * 100:0.0} cm");
        Assert.Equal(Vector3.Zero, PopGlobeShake.Room(0.7f, 0f).Pos);
    }
}
