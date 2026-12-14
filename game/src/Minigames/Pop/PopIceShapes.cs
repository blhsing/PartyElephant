using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Natural shapes for Jingle Pop's round ice (the sim's discs stay discs): the lobed outline of <see cref="PopOutline"/> (within 9 % of the radius) for the
/// ice zones painted into the terrain, the raised ice plates and the rink / frost items, a frost band feathered in from the edge, and a crack network
/// that spreads from an off-centre impact point (a few wandering primary cracks with side branches and short web arcs) instead of a centred star.
/// Outline angle convention (as pop3d.js): a = 0 north, clockwise; the point is (x + sin a * r, z - cos a * r).
/// </summary>
public static class PopIceShapes
{
    /// <summary>The ice plates' outline seed (one mesh, each plate turned by <see cref="PlateYaw"/>); pop3d.js PLATE_SEED.</summary>
    public const double PlateSeed = 7.3;
    /// <summary>The rink item's outline seed; pop3d.js RINK_SEED.</summary>
    public const double RinkSeed = 3.1;
    /// <summary>Where on a plate (unit radius, plate space) the cracks start.</summary>
    public static readonly Vector2 CrackOrigin = new(0.22f, 0.12f);

    public static float Angle(float dx, float dz) => MathF.Atan2(dx, -dz);

    /// <summary>A plate's heading from its centre (pop3d.js plateYaw): the drawn plate is turned by -yaw about +Y, as the phone's drawAt.</summary>
    public static float PlateYaw(float x, float z) { double s = PopOutline.Seed(x, z); return (float)((s - Math.Floor(s)) * Math.Tau); }

    /// <summary>Soft ice weight of an ice disc zone with its natural outline (<see cref="PopOutline.ZoneScale"/>, as the sim): 0.5 on the outline, rising to 1 (falling to 0) over half of
    /// <paramref name="ramp"/> metres inside (outside), so the terrain's 1 m vertex grid interpolates the outline smoothly and the shader can ragged it.</summary>
    public static float Weight(PopAreaBase a, float x, float z, float ramp)
    {
        float dx = x - a.X, dz = z - a.Z, r = a.R * PopOutline.ZoneScale(a.X, a.Z, Angle(dx, dz));
        return Math.Clamp(0.5f + (r - MathF.Sqrt(dx * dx + dz * dz)) / ramp, 0f, 1f);
    }

    private static float Chip(double seed, float a) => 1f + 0.025f * MathF.Sin(17f * a + (float)seed * 5f) + 0.015f * MathF.Sin(31f * a + (float)seed * 2f);

    private static Vector3 P(double seed, float a, float k, float y) { float r = k * PopOutline.Scale(seed, a); return new Vector3(MathF.Sin(a) * r, y, -MathF.Cos(a) * r); }

    /// <summary>A raised ice plate of unit radius with the natural outline: a flat top (UV = top view) at +0.17 and a slightly tapered side down to -0.17.</summary>
    public static ArrayMesh Plate(double seed, int n = 96)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        void V(Vector3 p, Vector3 nrm) { st.SetNormal(nrm); st.SetUV(new Vector2(p.X * 0.5f + 0.5f, p.Z * 0.5f + 0.5f)); st.AddVertex(p); }
        for (int j = 0; j < n; j++)
        {
            float a0 = Mathf.Tau * j / n, a1 = Mathf.Tau * (j + 1) / n;
            // the lobed outline plus a fine chipped edge (a few % only)
            float j0 = Chip(seed, a0), j1 = Chip(seed, a1);
            Vector3 t0 = P(seed, a0, j0, 0.17f), t1 = P(seed, a1, j1, 0.17f), b0 = P(seed, a0, 0.96f * j0, -0.17f), b1 = P(seed, a1, 0.96f * j1, -0.17f);
            // clockwise seen from above / outside (Godot's front faces)
            V(new Vector3(0, 0.17f, 0), Vector3.Up); V(t0, Vector3.Up); V(t1, Vector3.Up);
            var sn = new Vector3(MathF.Sin((a0 + a1) / 2), 0.15f, -MathF.Cos((a0 + a1) / 2)).Normalized();
            V(t0, sn); V(b1, sn); V(t1, sn);
            V(t0, sn); V(b0, sn); V(b1, sn);
        }
        st.GenerateTangents();
        return st.Commit();
    }

    /// <summary>The crack network of a plate in plate space (unit radius) relative to <see cref="CrackOrigin"/>, clipped to the outline: place it at
    /// the plate's centre plus the turned origin times the radius, scaled by the radius (a smaller scale = cracks still spreading).</summary>
    public static ArrayMesh Cracks(double seed, int rngSeed = 31)
    {
        var rnd = new Random(rngSeed);
        var m = new MgMesh();
        var dark = new Color("142838"); var pale = new Color("D8ECF8");
        var o = CrackOrigin;
        bool Inside(Vector2 p) => p.Length() < 0.95f * PopOutline.Scale(seed, Angle(p.X, p.Y));
        void Seg(Vector2 a, Vector2 b, float w0, float w1)
        {
            var d = (b - a).Normalized(); var s = new Vector2(-d.Y, d.X);
            Vector3 A(Vector2 p, Vector2 off) => new(p.X - o.X + off.X, 0, p.Y - o.Y + off.Y);
            // a pale frosted lip either side of the dark fissure
            m.Quad(A(a, -s * w0 * 2f), A(a, s * w0 * 2f), A(b, s * w1 * 2f), A(b, -s * w1 * 2f), pale, true, Vector3.Up);
            var lift = new Vector3(0, 0.004f, 0);
            m.Quad(A(a, -s * w0) + lift, A(a, s * w0) + lift, A(b, s * w1) + lift, A(b, -s * w1) + lift, dark, true, Vector3.Up);
        }
        // walks from p along heading h until it leaves the plate or runs out; returns the points
        List<Vector2> Walk(Vector2 p, float h, float len, float w, float wander, int depth)
        {
            var pts = new List<Vector2> { p };
            float done = 0, step = 0.07f;
            while (done < len)
            {
                h += (float)(rnd.NextDouble() - 0.5) * wander + (rnd.NextDouble() < 0.08 ? (float)(rnd.NextDouble() - 0.5) * 1.1f : 0f);     // brittle: mostly straight, with a kink now and then
                var q = p + new Vector2(MathF.Sin(h), -MathF.Cos(h)) * step;
                if (!Inside(q)) break;
                float t0 = done / len, t1 = (done + step) / len;
                Seg(p, q, w * (1f - 0.75f * t0), w * (1f - 0.75f * t1));
                p = q; done += step; pts.Add(p);
                if (depth < 2 && rnd.NextDouble() < (depth == 0 ? 0.16 : 0.08))
                {
                    float side = rnd.NextDouble() < 0.5 ? -1f : 1f;
                    Walk(p, h + side * (0.45f + 0.5f * (float)rnd.NextDouble()), (0.12f + 0.3f * (float)rnd.NextDouble()) * (depth == 0 ? 1f : 0.6f),
                        w * 0.55f * (1f - 0.75f * t1), wander * 1.2f, depth + 1);
                }
            }
            return pts;
        }
        // a few primaries at uneven angles, most running out to the edge
        int n = 6;
        var prim = new List<(List<Vector2> P, float H)>();
        float h0 = (float)rnd.NextDouble() * Mathf.Tau;
        for (int i = 0; i < n; i++)
        {
            float h = h0 + Mathf.Tau * i / n + (float)(rnd.NextDouble() - 0.5) * 0.8f;
            prim.Add((Walk(o, h, 0.8f + 0.9f * (float)rnd.NextDouble(), 0.02f + 0.008f * (float)rnd.NextDouble(), 0.3f, 0), h));
        }
        // a few partial concentric fractures: short jagged cracks leaving a primary sideways (no closed web)
        for (int k = 0; k < 5; k++)
        {
            var (pts, h) = prim[rnd.Next(n)];
            if (pts.Count < 4) continue;
            var p0 = pts[2 + rnd.Next(Math.Min(pts.Count - 2, 8))];
            float side = rnd.NextDouble() < 0.5 ? -1f : 1f;
            Walk(p0, h + side * (1.3f + 0.4f * (float)rnd.NextDouble()), 0.12f + 0.22f * (float)rnd.NextDouble(), 0.011f, 0.6f, 2);
        }
        // two long stress cracks elsewhere on the plate
        for (int k = 0; k < 2; k++)
        {
            float a = (float)rnd.NextDouble() * Mathf.Tau;
            var start = new Vector2(MathF.Sin(a), -MathF.Cos(a)) * 0.85f * PopOutline.Scale(seed, a);
            Walk(start, a + Mathf.Pi + (float)(rnd.NextDouble() - 0.5), 0.5f + 0.4f * (float)rnd.NextDouble(), 0.016f, 0.7f, 1);
        }
        return m.Build();
    }

    /// <summary>A flat patch of unit radius with the natural outline (rink, frost items): <paramref name="body"/> colour inside, a frost band feathered
    /// (jagged) in from the edge in <paramref name="frost"/>, fading to clear at the very edge. Vertex colours carry the alpha.</summary>
    public static ArrayMesh Patch(double seed, Color body, Color frost, float band = 0.16f, int n = 96)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var clear = new Color(frost, 0f);
        float Jag(float a) => 1f + 0.035f * MathF.Sin(11f * a + (float)seed * 7f) + 0.025f * MathF.Sin(19f * a + (float)seed * 3f) + 0.015f * MathF.Sin(37f * a + (float)seed);
        (float K, Color C, bool J)[] rings = [(0f, body, false), (0.55f, body, false), (1f - band, body, true), (1f - band * 0.45f, frost, true), (1f, clear, false)];
        var verts = new List<(Vector3 P, Color C)>();
        foreach (var (k, c, jag) in rings)
            for (int j = 0; j < n; j++)
            {
                float a = Mathf.Tau * j / n, kk = k * (jag ? Jag(a) : 1f);
                verts.Add((P(seed, a, Math.Min(kk, 0.995f), 0f), c));
            }
        void V(int i) { st.SetColor(verts[i].C); st.SetNormal(Vector3.Up); st.SetUV(new Vector2(verts[i].P.X * 0.5f + 0.5f, verts[i].P.Z * 0.5f + 0.5f)); st.AddVertex(verts[i].P); }
        for (int r = 0; r < rings.Length - 1; r++)
            for (int j = 0; j < n; j++)
            {
                int a0 = r * n + j, a1 = r * n + (j + 1) % n, b0 = a0 + n, b1 = a1 + n;
                V(a0); V(b0); V(a1);     // clockwise from above (front face: lit from above)
                V(a1); V(b0); V(b1);
            }
        st.GenerateTangents();
        return st.Commit();
    }
}
