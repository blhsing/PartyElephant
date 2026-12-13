using System;
using System.Numerics;

namespace PartyElephant.Game.Pop;

/// <summary>How the TV draws the snow globe's Shake (the sim's <c>sk</c>).</summary>
public static class PopGlobeShake
{
    /// <summary>Offset (m) and rotation (degrees, Godot's YXZ order) of the globe's contents (terrain, props, item boxes) at time
    /// <paramref name="t"/> with the shake faded in to <paramref name="a"/> (0..1). Always zero: the karts, their shadows and the cameras
    /// live in the sim's frame, so the ground has to stay there too. (It used to jolt and tilt by 0.7 degrees at about 7 Hz, which moved
    /// the rim of the largest arena up and down by more than a metre under karts that did not move, and a camera following a kart saw
    /// the whole world shake.)</summary>
    public static (Vector3 Pos, Vector3 RotDeg) Contents(float t, float a) => (Vector3.Zero, Vector3.Zero);

    /// <summary>Offset (m) and rotation (degrees) of the room beyond the glass (mantelpiece, lace runner, candles): seen from inside the
    /// globe, the room is what jolts while a hand shakes it. A translation only (a tilt would swing the far mantel edge by metres), and never up (the mantel top would come through the globe's collar).</summary>
    public static (Vector3 Pos, Vector3 RotDeg) Room(float t, float a) =>
        (new Vector3(MathF.Sin(t * 47f) * 0.18f, -(0.5f + 0.5f * MathF.Sin(t * 53f + 1f)) * 0.10f, MathF.Cos(t * 41f) * 0.18f) * a, Vector3.Zero);

    /// <summary>Where a point of the globe's contents is drawn under <see cref="Contents"/>, as an offset from where the sim has it.</summary>
    public static Vector3 ContentsOffset(Vector3 p, float t, float a)
    {
        var (pos, rot) = Contents(t, a);
        const float D = MathF.PI / 180f;
        // Godot's basis from Euler YXZ applied to a column vector is Ry * Rx * Rz; System.Numerics uses row vectors, so the order flips
        var m = Matrix4x4.CreateRotationZ(rot.Z * D) * Matrix4x4.CreateRotationX(rot.X * D) * Matrix4x4.CreateRotationY(rot.Y * D);
        return Vector3.Transform(p, m) + pos - p;
    }
}
