using System;
using System.Collections.Generic;
using System.Numerics;

namespace PartyElephant.Game.Minigames.Shared;

/// <summary>
/// A solid the camera must not sit in or see through: a yawed box or a vertical cylinder (world space, y up). Godot-free (System.Numerics) so it can be unit tested.
/// For a box, <see cref="Hx"/>/<see cref="Hz"/> are the half sizes in the volume's own frame (yaw about +Y); for a cylinder <see cref="Hx"/> is the radius.
/// </summary>
public readonly struct OccluderVolume
{
    public readonly bool Round;
    public readonly float X, Z, Yaw, Hx, Hz, Y0, Y1;

    private OccluderVolume(bool round, float x, float z, float yaw, float hx, float hz, float y0, float y1)
    { Round = round; X = x; Z = z; Yaw = yaw; Hx = hx; Hz = hz; Y0 = y0; Y1 = y1; }

    public static OccluderVolume Cylinder(float x, float z, float radius, float y0, float y1) => new(true, x, z, 0f, radius, radius, y0, y1);
    public static OccluderVolume Box(float x, float z, float yaw, float hx, float hz, float y0, float y1) => new(false, x, z, yaw, hx, hz, y0, y1);

    public float CenterY => (Y0 + Y1) * 0.5f;
    /// <summary>Radius of a sphere that encloses the volume.</summary>
    public float BoundRadius => MathF.Sqrt((Round ? Hx * Hx : Hx * Hx + Hz * Hz) + (Y1 - Y0) * (Y1 - Y0) * 0.25f);

    private Vector3 ToLocal(Vector3 p)
    {
        float dx = p.X - X, dz = p.Z - Z;
        if (Round) return new Vector3(dx, p.Y, dz);
        float c = MathF.Cos(Yaw), s = MathF.Sin(Yaw);
        // rotation about +Y by Yaw maps local x to (cos, -sin); inverse here
        return new Vector3(dx * c - dz * s, p.Y, dx * s + dz * c);
    }

    public bool Contains(Vector3 p, float pad = 0f)
    {
        if (p.Y < Y0 - pad || p.Y > Y1 + pad) return false;
        var l = ToLocal(p);
        return Round ? l.X * l.X + l.Z * l.Z <= (Hx + pad) * (Hx + pad) : MathF.Abs(l.X) <= Hx + pad && MathF.Abs(l.Z) <= Hz + pad;
    }

    /// <summary>Does the segment a-b pass through the volume (grown by <paramref name="pad"/>)?</summary>
    public bool SegmentHits(Vector3 a, Vector3 b, float pad = 0f)
    {
        var la = ToLocal(a); var lb = ToLocal(b);
        var d = lb - la;
        float lo = 0f, hi = 1f;
        if (!Slab(la.Y, d.Y, Y0 - pad, Y1 + pad, ref lo, ref hi)) return false;
        if (Round)
        {
            float r = Hx + pad;
            float A = d.X * d.X + d.Z * d.Z, B = 2f * (la.X * d.X + la.Z * d.Z), C = la.X * la.X + la.Z * la.Z - r * r;
            if (A < 1e-9f) return C <= 0f;
            float disc = B * B - 4f * A * C;
            if (disc < 0f) return false;
            float sq = MathF.Sqrt(disc), t0 = (-B - sq) / (2f * A), t1 = (-B + sq) / (2f * A);
            lo = MathF.Max(lo, t0); hi = MathF.Min(hi, t1);
            return lo <= hi;
        }
        return Slab(la.X, d.X, -Hx - pad, Hx + pad, ref lo, ref hi) && Slab(la.Z, d.Z, -Hz - pad, Hz + pad, ref lo, ref hi) && lo <= hi;
    }

    private static bool Slab(float o, float d, float min, float max, ref float lo, ref float hi)
    {
        if (MathF.Abs(d) < 1e-9f) return o >= min && o <= max;
        float t0 = (min - o) / d, t1 = (max - o) / d;
        if (t0 > t1) (t0, t1) = (t1, t0);
        lo = MathF.Max(lo, t0); hi = MathF.Min(hi, t1);
        return lo <= hi;
    }

    /// <summary>Horizontal push that takes <paramref name="p"/> (inside the grown volume) to its surface plus pad; returns p unchanged when outside.</summary>
    public Vector3 PushOutXZ(Vector3 p, float pad)
    {
        if (!Contains(p, pad)) return p;
        var l = ToLocal(p);
        float c = MathF.Cos(Yaw), s = MathF.Sin(Yaw);
        float nx, nz;
        if (Round)
        {
            float len = MathF.Sqrt(l.X * l.X + l.Z * l.Z);
            float dx = len < 1e-4f ? 1f : l.X / len, dz = len < 1e-4f ? 0f : l.Z / len;
            nx = dx * (Hx + pad + 0.01f); nz = dz * (Hx + pad + 0.01f);
            return new Vector3(X + nx, p.Y, Z + nz);
        }
        float ox = Hx + pad - MathF.Abs(l.X), oz = Hz + pad - MathF.Abs(l.Z);
        float px = l.X, pz = l.Z;
        if (ox < oz) px = MathF.Sign(l.X == 0 ? 1 : l.X) * (Hx + pad + 0.01f); else pz = MathF.Sign(l.Z == 0 ? 1 : l.Z) * (Hz + pad + 0.01f);
        // local -> world
        return new Vector3(X + px * c + pz * s, p.Y, Z - px * s + pz * c);
    }
}

/// <summary>Pure camera clearance geometry: ray tests and push-out against a heightfield and <see cref="OccluderVolume"/>s.</summary>
public static class CameraClearance
{
    /// <summary>True when the segment a-b stays above the terrain (plus <paramref name="pad"/>) and misses every volume.</summary>
    public static bool LineClear(Vector3 a, Vector3 b, Func<float, float, float> heightAt, IReadOnlyList<OccluderVolume> volumes, float step = 1.0f, float pad = 0.1f)
    {
        foreach (var v in volumes) if (v.SegmentHits(a, b, pad)) return false;
        float len = Vector3.Distance(a, b);
        int n = Math.Max(1, (int)(len / step));
        for (int i = 1; i < n; i++)
        {
            var p = Vector3.Lerp(a, b, i / (float)n);
            if (p.Y < heightAt(p.X, p.Z) + pad) return false;
        }
        return true;
    }

    /// <summary>The lowest y a camera may have at (x,z): terrain plus <paramref name="clearance"/>, or above the top of a volume it is over.</summary>
    public static float SafeY(float x, float z, Func<float, float, float> heightAt, IReadOnlyList<OccluderVolume> volumes, float clearance = 1.6f)
    {
        float y = heightAt(x, z) + clearance;
        var p = new Vector3(x, 0, z);
        foreach (var v in volumes)
        {
            var q = new Vector3(x, v.CenterY, z);
            if (v.Contains(q, clearance * 0.5f)) y = MathF.Max(y, v.Y1 + clearance);
        }
        return y;
    }

    /// <summary>
    /// Moves <paramref name="cam"/> out of terrain, volumes and above the dome ceiling, and pulls it toward <paramref name="subject"/> until the line to the subject is clear.
    /// </summary>
    public static Vector3 PushOut(Vector3 cam, Vector3 subject, float radius, Func<float, float, float> heightAt, Func<float, float, float>? ceilingAt,
        IReadOnlyList<OccluderVolume> volumes, float maxRadius)
    {
        var p = cam;
        for (int pass = 0; pass < 4; pass++)
        {
            foreach (var v in volumes)
            {
                if (!v.Contains(p, radius)) continue;
                var side = v.PushOutXZ(p, radius);
                // go over the top when that is the shorter way
                float up = v.Y1 + radius - p.Y;
                float sideDist = new Vector2(side.X - p.X, side.Z - p.Z).Length();
                p = up < sideDist ? new Vector3(p.X, v.Y1 + radius, p.Z) : side;
            }
            float r = MathF.Sqrt(p.X * p.X + p.Z * p.Z);
            if (r > maxRadius) { float k = maxRadius / r; p = new Vector3(p.X * k, p.Y, p.Z * k); }
            float minY = SafeY(p.X, p.Z, heightAt, volumes, radius);
            if (p.Y < minY) p.Y = minY;
            if (ceilingAt is not null) { float cy = ceilingAt(p.X, p.Z) - radius - 0.4f; if (p.Y > cy && cy > minY) p.Y = cy; }
        }
        // slide toward the subject until the view is clear
        if (!LineClear(subject, p, heightAt, volumes, 0.75f, radius * 0.5f))
        {
            float len = Vector3.Distance(subject, p);
            int n = Math.Max(2, (int)(len / 0.5f));
            var best = subject + Vector3.Normalize(p - subject) * MathF.Min(len, radius + 1f);
            for (int i = n; i >= 1; i--)
            {
                var q = Vector3.Lerp(subject, p, i / (float)n);
                if (LineClear(subject, q, heightAt, volumes, 0.75f, radius * 0.5f) && !InsideAny(q, volumes, radius) && q.Y >= SafeY(q.X, q.Z, heightAt, volumes, radius)) { best = q; break; }
            }
            p = best;
        }
        return p;
    }

    public static bool InsideAny(Vector3 p, IReadOnlyList<OccluderVolume> volumes, float pad)
    {
        foreach (var v in volumes) if (v.Contains(p, pad)) return true;
        return false;
    }
}

/// <summary>Pure fade maths for <c>OccluderFade</c>: how hidden should a prop be given the cameras and the subjects they follow.</summary>
public static class OcclusionMath
{
    public static float DistToSegment(Vector3 p, Vector3 a, Vector3 b, out float t)
    {
        var ab = b - a; float l2 = ab.LengthSquared();
        t = l2 < 1e-6f ? 0f : Math.Clamp(Vector3.Dot(p - a, ab) / l2, 0f, 1f);
        return Vector3.Distance(p, a + ab * t);
    }

    private static float Smooth(float x) { x = Math.Clamp(x, 0f, 1f); return x * x * (3f - 2f * x); }

    /// <summary>0 = fully visible, 1 = fully faded. Faded when within ~3 m of a camera or inside the capsule between a camera and a subject.</summary>
    public static float FadeAmount(Vector3 center, float radius, IReadOnlyList<Vector3> cams, IReadOnlyList<Vector3> subjects, float nearDist = 3f, float coneRadius = 2.2f)
    {
        radius *= 0.6f;   // bounding spheres overstate thin props (trees, houses); fade by the body, not the bound
        float amt = 0f;
        foreach (var c in cams)
        {
            float d = Vector3.Distance(center, c) - radius;
            amt = MathF.Max(amt, 1f - Smooth((d - nearDist) / 2.5f));
            foreach (var s in subjects)
            {
                float len = Vector3.Distance(c, s);
                if (len < 1e-3f) continue;
                float ds = DistToSegment(center, c, s, out float t);
                if (t * len > len - 1.5f - radius * 0.5f) continue;   // behind or around the subject: leave it
                amt = MathF.Max(amt, 1f - Smooth((ds - radius - coneRadius) / 2.0f));
            }
        }
        return amt;
    }
}
