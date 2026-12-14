using System;
using Godot;

namespace PartyElephant.Game.Minigames.Shared;

/// <summary>Lens helpers shared by the TV cameras.</summary>
public static class FrameKeep
{
    /// <summary>The smallest vertical field of view that keeps <paramref name="subject"/> inside the middle <paramref name="share"/> of the frame height for a
    /// lens at <paramref name="cam"/> aimed at <paramref name="look"/> (at most 80 degrees; 0 when degenerate).</summary>
    public static float Fov(Vector3 cam, Vector3 look, Vector3 subject, float share = 0.7f)
    {
        var a = look - cam; var b = subject - cam;
        if (a.LengthSquared() < 0.01f || b.LengthSquared() < 0.01f) return 0;
        float ang = a.Normalized().AngleTo(b.Normalized());
        if (ang >= MathF.PI / 2 - 0.01f) return 0;          // behind the lens: nothing to keep
        return Math.Min(80f, Mathf.RadToDeg(2f * MathF.Atan(MathF.Tan(ang) / share)));
    }
}
