using System.Numerics;
using PartyElephant.Game.Highlights;
using PartyElephant.Game.Pop;

namespace PartyElephant.Tests;

/// <summary>The Jingle Pop TV's centre tree as a camera obstacle (game/src/Minigames/Pop/Logic/PopTreeSight.cs): silhouette, sight-line test, orbit
/// solver; and the director moving on from a shot whose view is blocked.</summary>
public class GamePopTreeTests
{
    // a cone-shaped tree like the arena's: 24 m tall, 7 m skirt at the bottom, trunk 0.6 m
    private static PopTreeShape Tree()
    {
        var pts = new List<Vector3>();
        for (int i = 0; i <= 240; i++)
        {
            float y = i * 0.1f;
            float r = MathF.Max(0.6f, 7f * (1f - y / 24f));
            for (int a = 0; a < 24; a++) { float an = a * MathF.Tau / 24; pts.Add(new Vector3(MathF.Sin(an) * r, y, MathF.Cos(an) * r)); }
        }
        return PopTreeShape.FromPoints(pts, 0, 0);
    }

    [Fact]
    public void Shape_FollowsTheConeProfile()
    {
        var t = Tree();
        Assert.InRange(t.RadiusAt(1f), 6.0f, 7.0f);
        Assert.InRange(t.RadiusAt(12f), 3.2f, 3.8f);
        Assert.Equal(0f, t.RadiusAt(30f));
        Assert.InRange(t.MaxRadius, 6.5f, 7.0f);
    }

    [Fact]
    public void SightLine_ThroughTheTreeAndBeside()
    {
        var t = Tree();
        var kart = new Vector3(0, 1.2f, 15);
        Assert.True(t.Blocks(new Vector3(0, 4, -12), kart));             // straight through the trunk
        Assert.False(t.Blocks(new Vector3(9, 3, 15), kart));              // from the side, away from the tree
        Assert.False(t.Blocks(new Vector3(12, 3, -12), new Vector3(12, 1.2f, 15)));   // a parallel line 12 m off the axis
        Assert.True(t.Penetration(new Vector3(0, 4, -12), kart) > 3f);
        Assert.True(t.Penetration(new Vector3(9, 3, 15), kart) < -1f);
        // a camera high above the star looking down misses the tree
        Assert.False(t.Blocks(new Vector3(0, 40, 22), kart));
    }

    [Fact]
    public void Orbit_FindsTheNearestClearAngleAndKeepsItsSide()
    {
        var t = Tree();
        var kart = new Vector3(0, 0, 12);
        var chest = kart + new Vector3(0, 1.2f, 0);
        var offset = new Vector3(0, 3, -9);   // the camera behind the kart, looking at it across the tree
        var pts = new List<Vector3> { chest };
        float? turn = PopTreeOrbit.Solve(t, kart, offset, pts, 0f, 0);
        Assert.NotNull(turn);
        Assert.InRange(MathF.Abs(turn!.Value), 0.3f, 2.1f);
        var cam = kart + PopTreeOrbit.Rotate(offset, turn.Value);
        Assert.False(t.Blocks(cam, chest, 1.0f));
        // already turned to one side: it keeps that side rather than swinging over to the other
        float? again = PopTreeOrbit.Solve(t, kart, offset, pts, turn.Value * 0.5f, MathF.Sign(turn.Value));
        Assert.NotNull(again);
        Assert.Equal(MathF.Sign(turn.Value), MathF.Sign(again!.Value));
        // a clear angle stays as it is
        Assert.Equal(turn.Value, PopTreeOrbit.Solve(t, kart, offset, pts, turn.Value, 0));
    }

    [Fact]
    public void Shape_KeepsTheHollowUnderTheLowestBranches()
    {
        // the arena tree's shape: a trunk (r 2) up to the skirt at 3 m, a 10 m skirt there tapering to the star
        var pts = new List<Vector3>();
        for (int i = 0; i <= 30; i++) for (int a = 0; a < 16; a++) { float an = a * MathF.Tau / 16; pts.Add(new Vector3(MathF.Sin(an) * 2f, i * 0.1f, MathF.Cos(an) * 2f)); }
        for (int i = 30; i <= 240; i++)
        {
            float y = i * 0.1f, r = 10f * (1f - (y - 3f) / 21f);
            for (int a = 0; a < 24; a++) { float an = a * MathF.Tau / 24; pts.Add(new Vector3(MathF.Sin(an) * r, y, MathF.Cos(an) * r)); }
        }
        var t = PopTreeShape.FromPoints(pts, 0, 0);
        Assert.InRange(t.RadiusAt(1.5f), 1.8f, 2.2f);
        Assert.InRange(t.CanopyBottom(), 2.7f, 3.1f);
        var kart = new Vector3(0, 1.2f, 4);   // deep under the skirt
        Assert.False(t.Blocks(new Vector3(5, 2.4f, 12), kart));   // a camera below the branches sees it
        Assert.True(t.Blocks(new Vector3(0, 8, 15), kart));        // from above the skirt the branches hide it
    }

    [Fact]
    public void Orbit_RotationMatchesGodotsSense()
    {
        // Godot's Vector3.Rotated(Vector3.Up, +90 deg) takes +Z to +X
        var r = PopTreeOrbit.Rotate(new Vector3(0, 0, 1), MathF.PI / 2);
        Assert.InRange(r.X, 0.999f, 1.001f);
        Assert.InRange(MathF.Abs(r.Z), 0f, 1e-4f);
    }

    [Fact]
    public void Rails_SkipASpotBehindTheTree()
    {
        var t = Tree();
        var rails = new RailSet(new[] { new Vector3(0, 4, -40), new Vector3(30, 4, 40) });
        var kart = new Vector3(0, 0, 10);
        var fwd = new Vector3(0, 0, -1);   // driving toward the tree: the first spot is ahead, behind the tree
        Assert.Equal(0, rails.Pick(kart, fwd, minDist: 20)?.Index);
        rails.Blocked = (spot, k) => t.Blocks(spot, k + new Vector3(0, 1.2f, 0), 1.0f);
        Assert.Null(rails.Pick(kart, fwd, minDist: 20));
    }

    private static PopDirKart K(int id, float x, float z, int balloons = 3, float speed = 10) => new(id, new Vector3(x, 0, z), 0, speed, balloons, 0, false, false, id + 1);

    [Fact]
    public void Director_MovesOnFromABlockedShotAfterItsMinimumLength()
    {
        var arena = new PopArenaInfo(62, 62, Vector3.Zero);
        // a close duel (0, 1) and a second, slightly weaker duel elsewhere (2, 3)
        var karts = new[] { K(0, 20, 0, 1), K(1, 24, 0, 1), K(2, -30, 0), K(3, -36, 0) };
        var d = new PopShotDirector();
        for (int i = 0; i < 20; i++) d.Update(0.1, true, false, karts, arena, 150, false);
        var kind = d.Kind; int target = d.Target, shot = d.ShotNo;
        // blocked from now on: nothing changes before the minimum shot length...
        d.ViewBlocked = true;
        double age0 = d.ShotAge;
        while (d.ShotAge < PopShotDirector.MinDwell - 0.15) { d.Update(0.1, true, false, karts, arena, 150, false); if (d.ShotNo != shot) break; }
        Assert.True(d.ShotNo == shot || d.ShotAge >= PopShotDirector.MinDwell - 0.2 || age0 >= PopShotDirector.MinDwell, "no cut inside the minimum shot length");
        // ...then the director moves on within a second
        for (int i = 0; i < 12 && d.ShotNo == shot; i++) d.Update(0.1, true, false, karts, arena, 150, false);
        Assert.True(d.ShotNo != shot, $"still on {kind} of {target}");
    }
}
