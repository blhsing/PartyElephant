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
    /// Moves a lens that is more than <paramref name="maxDeg"/> over <paramref name="aim"/> onto the limit, never far: first down onto the cone at the same
    /// distance (the framing stays the same size); when the floor (<paramref name="floor"/>: the caller's lens floor, it only ever lifts) puts it back over
    /// the limit, back along the ground, at most to 1.6 times its distance (10 m more at least); then round the kart on the cone (45 to 180 degrees either way);
    /// last, the lowest of those spots. A lens straight over the subject steps back along <paramref name="away"/> (the horizontal direction from the subject
    /// to the lens to use). Returns the lens unchanged when it is within the limit.
    /// </summary>
    /// <remarks>A pull-back that followed the floor up a slope behind it without a bound once carried a replay lens 170 m away.</remarks>
    public static Vector3 CapElevation(Vector3 cam, Vector3 aim, float maxDeg = MaxElevationDeg, Func<Vector3, Vector3>? floor = null, Vector3? away = null)
    {
        float tanMax = MathF.Tan(Deg(maxDeg)), target = Deg(maxDeg - 0.5f), tanT = MathF.Tan(target);
        bool Ok(Vector3 q) { var e = q - aim; return e.Y <= MathF.Sqrt(e.X * e.X + e.Z * e.Z) * tanMax + 1e-3f; }
        float Excess(Vector3 q) { var e = q - aim; return e.Y - MathF.Sqrt(e.X * e.X + e.Z * e.Z) * tanMax; }
        Vector3 F(Vector3 q) => floor is null ? q : floor(q);
        if (Ok(cam)) return cam;
        var d0 = cam - aim;
        float hl0 = MathF.Sqrt(d0.X * d0.X + d0.Z * d0.Z), len = MathF.Max(d0.Length(), 1f);
        Vector3 dir;
        if (hl0 > 0.05f) dir = new Vector3(d0.X / hl0, 0, d0.Z / hl0);
        else if (away is { } a && a.X * a.X + a.Z * a.Z > 1e-4f) dir = Vector3.Normalize(new Vector3(a.X, 0, a.Z));
        else dir = Vector3.UnitZ;
        Vector3 OnCone(Vector3 dh, float r) => aim + (dh * MathF.Cos(target) + Vector3.UnitY * MathF.Sin(target)) * r;
        Vector3 best = cam; float bestEx = Excess(cam);
        bool Try(Vector3 q)
        {
            if (Ok(q)) { best = q; return true; }
            float ex = Excess(q);
            if (ex < bestEx) { bestEx = ex; best = q; }
            return false;
        }
        // 1. down onto the cone at the same distance
        var p = F(OnCone(dir, len));
        if (Try(p)) return p;
        // 2. back along the ground, a bounded distance
        float maxH = MathF.Max(len * 1.6f, len + 10f) * MathF.Cos(target);
        for (int i = 0; i < 4; i++)
        {
            var e = p - aim;
            float need = MathF.Min(e.Y / tanT, maxH);
            p = F(new Vector3(aim.X + dir.X * need, p.Y, aim.Z + dir.Z * need));
            if (Try(p)) return p;
            if (need >= maxH) break;
        }
        // 3. round the kart on the cone
        foreach (float deg in new[] { 45f, -45f, 90f, -90f, 135f, -135f, 180f })
        {
            float c = MathF.Cos(Deg(deg)), s = MathF.Sin(Deg(deg));
            var dh = new Vector3(dir.X * c + dir.Z * s, 0, -dir.X * s + dir.Z * c);
            var q = F(OnCone(dh, len));
            if (Try(q)) return q;
        }
        return best;
    }

    /// <summary>
    /// The angles a follow lens tries, in this order, when a hill or a landmark hides its subject (Rally's clear view): a turn round the kart from the rig's
    /// own bearing (degrees, about the vertical), the elevation over the subject's middle (degrees, never over the limit) and the distance as a
    /// factor of the rig's own: low and three-quarter angles at the rig's distance first, then moderately raised cranes, then longer lenses from further
    /// back. Never a lift straight up from the rig's pose (that looked down on the roof from 60 to 70 degrees).
    /// </summary>
    public static readonly (float Yaw, float ElevDeg, float Dist)[] ClearViewAngles =
    [
        (0, 24, 1f), (22, 16, 1f), (-22, 16, 1f), (22, 26, 1.15f), (-22, 26, 1.15f), (45, 18, 1.1f), (-45, 18, 1.1f), (0, 32, 1.5f),
        (45, 30, 1.35f), (-45, 30, 1.35f), (70, 22, 1.2f), (-70, 22, 1.2f), (100, 18, 1.1f), (-100, 18, 1.1f), (0, 20, 2.4f), (0, 36, 2.2f),
        (70, 34, 1.8f), (-70, 34, 1.8f), (140, 22, 1.1f), (-140, 22, 1.1f),
    ];

    /// <summary>Where clear-view candidate <paramref name="i"/> puts the lens for a rig at <paramref name="basePos"/> filming <paramref name="aim"/> (the
    /// rig's distance, at least 6 m and at most 20 m, times the candidate's factor).</summary>
    public static Vector3 ClearViewSpot(Vector3 aim, Vector3 basePos, int i)
    {
        var (yaw, el, df) = ClearViewAngles[i];
        var rel = basePos - aim;
        var h = new Vector3(rel.X, 0, rel.Z);
        h = h.LengthSquared() < 1e-4f ? Vector3.UnitZ : Vector3.Normalize(h);
        float a = Deg(yaw), c = MathF.Cos(a), s = MathF.Sin(a);
        var dir = new Vector3(h.X * c + h.Z * s, 0, -h.X * s + h.Z * c);       // turned about the vertical (as Godot's Rotated(Up, a))
        float r = Math.Clamp(rel.Length(), 6f, 20f) * df, e = Deg(el);
        return aim + (dir * MathF.Cos(e) + Vector3.UnitY * MathF.Sin(e)) * r;
    }

    /// <summary>The kart's corners in a lens at <paramref name="cam"/> aimed at <paramref name="look"/>: the bounds of their screen coordinates in units of the
    /// tangent of the angle off the lens axis (independent of the field of view). False when a corner is at or behind the lens.</summary>
    private static bool Bounds(Vector3 cam, Vector3 look, in SightKart k, out float xLo, out float xHi, out float yLo, out float yHi)
    {
        xLo = yLo = float.MaxValue; xHi = yHi = float.MinValue;
        var f = look - cam;
        if (f.LengthSquared() < 1e-6f) return false;
        f = Vector3.Normalize(f);
        var r = Vector3.Cross(f, Vector3.UnitY);
        r = r.LengthSquared() < 1e-6f ? Vector3.UnitX : Vector3.Normalize(r);
        var u = Vector3.Cross(r, f);
        for (int i = 0; i < 8; i++)
        {
            var c = k.Pos + k.Right * ((i & 1) == 0 ? -k.HalfWidth : k.HalfWidth) + new Vector3(0, (i & 2) == 0 ? 0f : k.Height, 0) + k.Fwd * ((i & 4) == 0 ? -k.HalfLength : k.HalfLength);
            var d = c - cam;
            float z = Vector3.Dot(d, f);
            if (z < 0.05f) return false;
            float x = Vector3.Dot(d, r) / z, y = Vector3.Dot(d, u) / z;
            xLo = MathF.Min(xLo, x); xHi = MathF.Max(xHi, x); yLo = MathF.Min(yLo, y); yHi = MathF.Max(yHi, y);
        }
        return true;
    }

    /// <summary>The share of the frame height (0..1) the kart's box fills in a lens at <paramref name="cam"/> aimed at <paramref name="look"/> with a vertical
    /// field of view of <paramref name="fovDeg"/> (the part inside the frame; 1 when the lens is inside or right against the kart).</summary>
    public static float Fill(Vector3 cam, Vector3 look, float fovDeg, in SightKart k)
    {
        if (!Bounds(cam, look, k, out _, out _, out float lo, out float hi))
            // the lens in the kart or right against it fills the frame
            return (k.Centre - cam).Length() < k.Radius + 1f ? 1f : 0f;       // (a kart partly behind a lens further off is mostly out of the picture)
        float t = MathF.Tan(Deg(fovDeg) * 0.5f);
        return Math.Clamp((Math.Clamp(hi, -t, t) - Math.Clamp(lo, -t, t)) / (2f * t), 0f, 1f);
    }

    /// <summary>True when every corner of the kart is inside a frame of <paramref name="fovDeg"/> (vertical) and <paramref name="aspect"/> (width over height).</summary>
    public static bool WholeInFrame(Vector3 cam, Vector3 look, float fovDeg, in SightKart k, float aspect = 16f / 9f)
    {
        if (!Bounds(cam, look, k, out float xLo, out float xHi, out float yLo, out float yHi)) return false;
        float t = MathF.Tan(Deg(fovDeg) * 0.5f);
        return yLo >= -t && yHi <= t && xLo >= -t * aspect && xHi <= t * aspect;
    }

    /// <summary>
    /// The narrowest vertical field of view (degrees, at most <paramref name="maxFov"/>) at which the kart fills at most <paramref name="maxFill"/> of the frame
    /// height and its whole box is inside the middle <paramref name="frameShare"/> of the frame (<paramref name="aspect"/> width over height). 0 (no limit)
    /// when a corner is behind the lens: no field of view brings it in (<see cref="KeepDistance"/> keeps the lens off the kart).
    /// </summary>
    public static float MinFov(Vector3 cam, Vector3 look, in SightKart k, float maxFill = MaxFill, float aspect = 16f / 9f, float frameShare = 0.94f, float maxFov = 90f)
    {
        if (!Bounds(cam, look, k, out float xLo, out float xHi, out float yLo, out float yHi)) return 0f;
        float fill = (yHi - yLo) / (2f * maxFill);
        float frame = MathF.Max(MathF.Max(-yLo, yHi), MathF.Max(-xLo, xHi) / aspect) / frameShare;
        return MathF.Min(maxFov, ToDeg(2f * MathF.Atan(MathF.Max(fill, frame))));
    }

    /// <summary>The nearest a lens may be to the middle of its subject kart on a follow or chase shot (m).</summary>
    public const float MinDistance = 5f;

    /// <summary>The nearest a lens at <paramref name="cam"/> may be to <paramref name="aim"/>: <paramref name="min"/> level with the kart, up to 3 m more
    /// looking down (the roof is seen as well as the side; nearer, no field of view under 90 degrees keeps the kart under the fill limit).</summary>
    public static float MinDistanceAt(Vector3 cam, Vector3 aim, float min = MinDistance)
    {
        var d = cam - aim;
        float l = d.Length();
        return l > 1e-3f ? min + 3f * Math.Clamp(d.Y / l, 0f, 1f) : min;
    }

    /// <summary>Pushes a lens nearer than <paramref name="min"/> to <paramref name="aim"/> (the kart's middle) out to that distance, on its own bearing (or
    /// <paramref name="away"/> when straight over it) and at its own elevation, kept between 5 degrees and the limit; the caller's floor last.</summary>
    public static Vector3 KeepDistance(Vector3 cam, Vector3 aim, float min = MinDistance, Func<Vector3, Vector3>? floor = null, Vector3? away = null)
    {
        var d = cam - aim;
        float l = d.Length();
        min = MinDistanceAt(cam, aim, min);
        if (l >= min) return cam;
        float hl = MathF.Sqrt(d.X * d.X + d.Z * d.Z);
        Vector3 dir;
        if (hl > 0.05f) dir = new Vector3(d.X / hl, 0, d.Z / hl);
        else if (away is { } a && a.X * a.X + a.Z * a.Z > 1e-4f) dir = Vector3.Normalize(new Vector3(a.X, 0, a.Z));
        else dir = Vector3.UnitZ;
        float e = Math.Clamp(MathF.Atan2(d.Y, hl), Deg(5f), Deg(MaxElevationDeg - 0.5f));
        var p = aim + (dir * MathF.Cos(e) + Vector3.UnitY * MathF.Sin(e)) * min;
        return floor is null ? p : floor(p);
    }
}
