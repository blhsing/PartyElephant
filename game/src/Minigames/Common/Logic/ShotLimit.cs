using System;
using System.Numerics;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The two hard limits of every TV shot of one kart (Jingle Rally and Jingle Pop: live director shots, highlight and guard rigs, the replay camera and the
/// corner inset; docs/BROADCAST_HIGHLIGHTS.md, "Shot limits"). Godot-free.
/// <list type="bullet">
/// <item>No near-top-down view: the lens is at most <see cref="MaxElevationDeg"/> above the subject (the angle of the line from the subject's middle to the
/// lens over the horizontal). A lens above that is moved down onto the cone round the subject at the same distance, or back along the ground, never up.</item>
/// <item>No extreme zoom: the subject's box fills at most <see cref="MaxFill"/> of the frame height (<see cref="MinFov"/>), so the road and the surroundings
/// stay in the picture.</item>
/// </list>
/// The wide establishing shots of the pack (the Rally helicopter overview, Pop's overview) are not shots of one kart and are left alone.
/// </summary>
public static class ShotLimit
{
    /// <summary>The steepest a lens may look down on its subject kart (degrees over the horizontal).</summary>
    public const float MaxElevationDeg = 40f;
    /// <summary>The largest share of the frame height one subject kart may fill.</summary>
    public const float MaxFill = 0.38f;

    private static float Deg(float d) => d * MathF.PI / 180f;
    private static float ToDeg(float r) => r * 180f / MathF.PI;

    /// <summary>The angle (degrees) of the line from <paramref name="aim"/> (the subject's middle) to <paramref name="cam"/> over the horizontal; 90 straight above.</summary>
    public static float ElevationDeg(Vector3 cam, Vector3 aim)
    {
        var d = cam - aim;
        float h = MathF.Sqrt(d.X * d.X + d.Z * d.Z);
        return ToDeg(MathF.Atan2(d.Y, h));
    }

    /// <summary>
    /// Moves a lens that is more than <paramref name="maxDeg"/> over <paramref name="aim"/> onto the limit: first down onto the cone at the same distance (the
    /// framing stays the same size), then, when the floor (<paramref name="floor"/>: the caller's lens floor, it only ever lifts) put it back over the limit,
    /// back along the ground away from the subject, and as the last resort down to the cone's height over where it stands. A lens straight over the subject
    /// steps back along <paramref name="away"/> (the horizontal direction from the subject to the lens to use; default the rig's own bearing).
    /// Returns the lens unchanged when it is within the limit.
    /// </summary>
    public static Vector3 CapElevation(Vector3 cam, Vector3 aim, float maxDeg = MaxElevationDeg, Func<Vector3, Vector3>? floor = null, Vector3? away = null)
    {
        float tanMax = MathF.Tan(Deg(maxDeg)), target = Deg(maxDeg - 0.5f), tanT = MathF.Tan(target);
        var p = cam;
        for (int i = 0; i < 6; i++)
        {
            var d = p - aim;
            float hl = MathF.Sqrt(d.X * d.X + d.Z * d.Z);
            if (d.Y <= hl * tanMax + 1e-3f) return p;
            Vector3 dir;
            if (hl > 0.05f) dir = new Vector3(d.X / hl, 0, d.Z / hl);
            else if (away is { } a && a.X * a.X + a.Z * a.Z > 1e-4f) dir = Vector3.Normalize(new Vector3(a.X, 0, a.Z));
            else dir = Vector3.UnitZ;
            if (i == 0)
            {
                float len = d.Length();
                p = aim + (dir * MathF.Cos(target) + Vector3.UnitY * MathF.Sin(target)) * len;
            }
            else if (i <= 3)
            {
                float need = d.Y / tanT;
                p = new Vector3(aim.X + dir.X * need, p.Y, aim.Z + dir.Z * need);
            }
            else p = new Vector3(p.X, aim.Y + hl * tanT, p.Z);
            if (floor is not null) p = floor(p);
        }
        return p;
    }

    /// <summary>The kart's box seen by a lens at <paramref name="cam"/> aimed at <paramref name="look"/>: its extent across the frame's vertical, in units of the
    /// tangent of the angle (independent of the field of view); and the part of it inside a frame of <paramref name="fovDeg"/> when given. Infinite when a
    /// corner is at or behind the lens.</summary>
    private static (float Full, float Clipped) Extent(Vector3 cam, Vector3 look, in SightKart k, float fovDeg)
    {
        var f = look - cam;
        if (f.LengthSquared() < 1e-6f) return (float.PositiveInfinity, float.PositiveInfinity);
        f = Vector3.Normalize(f);
        var r = Vector3.Cross(f, Vector3.UnitY);
        r = r.LengthSquared() < 1e-6f ? Vector3.UnitX : Vector3.Normalize(r);
        var u = Vector3.Cross(r, f);
        float lo = float.MaxValue, hi = float.MinValue;
        for (int i = 0; i < 8; i++)
        {
            var c = k.Pos + k.Right * ((i & 1) == 0 ? -k.HalfWidth : k.HalfWidth) + new Vector3(0, (i & 2) == 0 ? 0f : k.Height, 0) + k.Fwd * ((i & 4) == 0 ? -k.HalfLength : k.HalfLength);
            var d = c - cam;
            float z = Vector3.Dot(d, f);
            if (z < 0.05f) return (float.PositiveInfinity, float.PositiveInfinity);
            float y = Vector3.Dot(d, u) / z;
            lo = MathF.Min(lo, y); hi = MathF.Max(hi, y);
        }
        float t = MathF.Tan(Deg(fovDeg) * 0.5f);
        return (hi - lo, Math.Clamp(hi, -t, t) - Math.Clamp(lo, -t, t));
    }

    /// <summary>The share of the frame height (0..1) the kart's box fills in a lens at <paramref name="cam"/> aimed at <paramref name="look"/> with a vertical
    /// field of view of <paramref name="fovDeg"/> (the part inside the frame; 1 when the lens is inside or right against the kart).</summary>
    public static float Fill(Vector3 cam, Vector3 look, float fovDeg, in SightKart k)
    {
        var (full, clipped) = Extent(cam, look, k, fovDeg);
        if (!float.IsFinite(full)) return 1f;
        return Math.Clamp(clipped / (2f * MathF.Tan(Deg(fovDeg) * 0.5f)), 0f, 1f);
    }

    /// <summary>The narrowest vertical field of view (degrees) at which the kart fills at most <paramref name="maxFill"/> of the frame height (at most
    /// <paramref name="maxFov"/>).</summary>
    public static float MinFov(Vector3 cam, Vector3 look, in SightKart k, float maxFill = MaxFill, float maxFov = 100f)
    {
        var (full, _) = Extent(cam, look, k, 60f);
        if (!float.IsFinite(full)) return maxFov;
        return MathF.Min(maxFov, ToDeg(2f * MathF.Atan(full / (2f * maxFill))));
    }
}
