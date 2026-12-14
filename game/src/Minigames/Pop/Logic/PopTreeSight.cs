using System;
using System.Collections.Generic;
using System.Numerics;

// Plain logic: the giant Christmas tree in the middle of the Snow Globe as a camera obstacle. No Godot types (unit tested).
namespace PartyElephant.Game.Pop;

/// <summary>
/// The tree's real silhouette as a solid of revolution: a radius per height band, measured from the model's vertices (the trunk, the skirt of
/// branches, the ornaments and the star), so a camera can tell whether its line of sight to a kart runs through the tree. The camera solids of
/// the arena (<c>OccluderVolume</c>) are deliberately conservative stand-ins; this is the shape the viewer actually sees.
/// </summary>
public sealed class PopTreeShape
{
    public float X { get; }
    public float Z { get; }
    public float Y0 { get; }
    public float Y1 { get; }
    /// <summary>Radius of band i (heights Y0 + i * band .. Y0 + (i + 1) * band).</summary>
    public IReadOnlyList<float> Radii => _r;
    public float MaxRadius { get; }
    private readonly float[] _r;
    private readonly float _band;

    public PopTreeShape(float x, float z, float y0, float y1, float[] radii)
    {
        X = x; Z = z; Y0 = y0; Y1 = Math.Max(y1, y0 + 0.1f); _r = radii;
        _band = (Y1 - Y0) / Math.Max(1, radii.Length);
        float m = 0f; foreach (var r in radii) m = Math.Max(m, r);
        MaxRadius = m;
    }

    /// <summary>The profile from model points (world space): per band the <paramref name="quantile"/> of the horizontal distance from the axis
    /// (a few stray needle tips or a dangling ornament do not make the tree wider than it looks).</summary>
    public static PopTreeShape FromPoints(IEnumerable<Vector3> points, float x, float z, float bandHeight = 0.25f, float quantile = 0.93f)
    {
        float y0 = float.MaxValue, y1 = float.MinValue;
        var pts = new List<Vector3>();
        foreach (var p in points) { pts.Add(p); y0 = Math.Min(y0, p.Y); y1 = Math.Max(y1, p.Y); }
        if (pts.Count == 0) return new PopTreeShape(x, z, 0, 1, new float[1]);
        int bands = Math.Max(1, (int)MathF.Ceiling((y1 - y0) / bandHeight));
        var lists = new List<float>[bands];
        for (int i = 0; i < bands; i++) lists[i] = new List<float>();
        float h = Math.Max(0.1f, y1 - y0);
        foreach (var p in pts)
        {
            int b = Math.Clamp((int)((p.Y - y0) / h * bands), 0, bands - 1);
            float dx = p.X - x, dz = p.Z - z;
            lists[b].Add(MathF.Sqrt(dx * dx + dz * dz));
        }
        var r = new float[bands];
        for (int i = 0; i < bands; i++)
        {
            var l = lists[i];
            if (l.Count == 0) { r[i] = -1f; continue; }
            l.Sort();
            r[i] = l[Math.Min(l.Count - 1, (int)(l.Count * quantile))];
        }
        // a band without samples (only possible between sparse points) takes the larger of its neighbours
        for (int i = 0; i < bands; i++) if (r[i] < 0f) { float a = 0f, b = 0f; for (int j = i - 1; j >= 0; j--) if (r[j] >= 0f) { a = r[j]; break; } for (int j = i + 1; j < bands; j++) if (r[j] >= 0f) { b = r[j]; break; } r[i] = Math.Max(a, b); }
        return new PopTreeShape(x, z, y0, y1, r);
    }

    /// <summary>The silhouette radius at height <paramref name="y"/> (0 above the star or below the ground), per band (no smearing: the hollow under
    /// the lowest skirt of branches, where the karts drive, stays open up to the rim).</summary>
    public float RadiusAt(float y)
    {
        if (y < Y0 || y > Y1) return 0f;
        return _r[Math.Clamp((int)((y - Y0) / _band), 0, _r.Length - 1)];
    }

    /// <summary>The height of the lowest branches (the first band wider than <paramref name="minRadius"/>): below it only the trunk stands.</summary>
    public float CanopyBottom(float minRadius = 4f)
    {
        for (int i = 0; i < _r.Length; i++) if (_r[i] > minRadius) return Y0 + i * _band;
        return Y1;
    }

    /// <summary>
    /// How deep the segment <paramref name="a"/> (the camera) to <paramref name="b"/> (the subject) runs inside the tree: the largest
    /// <c>radius(y) * shrink - distance from the axis</c> along it, in metres (positive: the line passes through the tree; negative: the margin by which
    /// it misses). The last <paramref name="endSkip"/> metres at the subject are ignored (a kart under the tips of the lowest branches is still seen).
    /// </summary>
    public float Penetration(Vector3 a, Vector3 b, float shrink = 0.85f, float endSkip = 1.0f)
    {
        var d = b - a;
        float len = d.Length();
        if (len < 1e-3f) return -MaxRadius;
        // clip to the bounding cylinder (horizontal) and the height range
        float lo = 0f, hi = Math.Max(0f, 1f - endSkip / len);
        float ax = a.X - X, az = a.Z - Z;
        float A = d.X * d.X + d.Z * d.Z, B = 2f * (ax * d.X + az * d.Z), C = ax * ax + az * az - MaxRadius * MaxRadius;
        float best = -1e9f;
        if (A > 1e-6f)
        {
            float disc = B * B - 4f * A * C;
            if (disc < 0f) return ClosestMiss(a, d, A, ax, az);
            float sq = MathF.Sqrt(disc);
            lo = Math.Max(lo, (-B - sq) / (2f * A)); hi = Math.Min(hi, (-B + sq) / (2f * A));
        }
        else if (C > 0f) return ClosestMiss(a, d, A, ax, az);
        if (Math.Abs(d.Y) > 1e-6f)
        {
            float t0 = (Y0 - a.Y) / d.Y, t1 = (Y1 - a.Y) / d.Y;
            if (t0 > t1) (t0, t1) = (t1, t0);
            lo = Math.Max(lo, t0); hi = Math.Min(hi, t1);
        }
        else if (a.Y < Y0 || a.Y > Y1) return -MaxRadius;
        if (hi < lo) return ClosestMiss(a, d, A, ax, az);
        int n = Math.Max(2, (int)((hi - lo) * len / 0.35f));
        for (int i = 0; i <= n; i++)
        {
            float t = lo + (hi - lo) * i / n;
            var p = a + d * t;
            float px = p.X - X, pz = p.Z - Z;
            float pen = RadiusAt(p.Y) * shrink - MathF.Sqrt(px * px + pz * pz);
            if (pen > best) best = pen;
        }
        return best;
    }

    // a segment that misses the bounding cylinder: the (negative) margin by which it misses the widest band
    private float ClosestMiss(Vector3 a, Vector3 d, float A, float ax, float az)
    {
        float t = A > 1e-6f ? Math.Clamp(-(ax * d.X + az * d.Z) / A, 0f, 1f) : 0f;
        float px = ax + d.X * t, pz = az + d.Z * t;
        return -(MathF.Sqrt(px * px + pz * pz) - MaxRadius * 0.85f);
    }

    public bool Blocks(Vector3 cam, Vector3 subject, float margin = 0f) => Penetration(cam, subject) > -margin;
}

/// <summary>
/// Chooses how far a follow camera orbits about its subject so its line of sight misses the tree: the smallest turn (in 6-degree steps up to
/// <see cref="MaxTurnDeg"/>) at which the sight lines to the subject (and the second subject, now and a moment ahead) clear the tree by a margin. The
/// side it is already turning to wins a tie, so the camera never swings back and forth around the trunk.
/// </summary>
public static class PopTreeOrbit
{
    public const float MaxTurnDeg = 120f, StepDeg = 6f;

    /// <summary>
    /// <paramref name="offset"/>: camera minus subject point (the mount as the shot placed it). <paramref name="subjects"/>: the points the line of sight must reach
    /// (the subject's chest, a rival, the same a moment ahead). <paramref name="prefer"/>: -1, 0 or +1, the side already turned to. <paramref name="clear"/>: an extra
    /// test of the camera spot (terrain, other solids); may be null. Returns the turn in radians (about +Y), or null when no turn up to the limit is clear.
    /// </summary>
    public static float? Solve(PopTreeShape tree, Vector3 pivot, Vector3 offset, IReadOnlyList<Vector3> subjects, float current, int prefer, float margin = 1.2f,
        Func<Vector3, bool>? clear = null)
    {
        bool Ok(float turn)
        {
            var cam = pivot + Rotate(offset, turn);
            foreach (var s in subjects) if (tree.Penetration(cam, s) > -margin) return false;
            return clear is null || clear(cam);
        }
        // the current turn still works: keep it (no drift for its own sake)
        if (Ok(current)) return current;
        int steps = (int)(MaxTurnDeg / StepDeg);
        float step = StepDeg * MathF.PI / 180f;
        int first = prefer != 0 ? prefer : 0;
        for (int i = 1; i <= steps; i++)
        {
            // both sides at the same distance from the current turn, the preferred side first; without a preference the side away from the tree first
            int s0 = first != 0 ? first : AwaySide(tree, pivot, offset, current);
            foreach (int s in new[] { s0, -s0 })
            {
                float t = current + s * i * step;
                if (MathF.Abs(t) > MaxTurnDeg * MathF.PI / 180f + 1e-4f) continue;
                if (Ok(t)) return t;
            }
        }
        return null;
    }

    /// <summary>The orbit direction (+1 / -1) that swings the camera away from the tree's axis.</summary>
    public static int AwaySide(PopTreeShape tree, Vector3 pivot, Vector3 offset, float current)
    {
        var o = Rotate(offset, current);
        var toTree = new Vector2(tree.X - pivot.X, tree.Z - pivot.Z);
        // turning by +a moves the camera along (o.Z, -o.X) (a positive rotation about +Y); away from the tree is the side whose motion points away
        var tangent = new Vector2(o.Z, -o.X);
        return Vector2.Dot(tangent, toTree) > 0 ? -1 : 1;
    }

    /// <summary>Rotation about +Y (the same sense as Godot's <c>Vector3.Rotated(Vector3.Up, a)</c>).</summary>
    public static Vector3 Rotate(Vector3 v, float a)
    {
        float c = MathF.Cos(a), s = MathF.Sin(a);
        return new Vector3(v.X * c + v.Z * s, v.Y, -v.X * s + v.Z * c);
    }
}
