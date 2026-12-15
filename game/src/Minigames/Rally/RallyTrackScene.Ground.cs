using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Additive part of <see cref="RallyTrackScene"/>: the ground painted over the road ribbon.
/// <list type="bullet">
/// <item><b>Surface zones</b> (ice, snow, slush, mud, oil, jelly...) are not cut as rectangles: each is the region where a noisy distance
/// field to the zone's true boundary is below zero (marching squares on a 0.5 m grid), so the edge wanders 1 to 2 m either side of the sim's
/// boundary, breaks up into patches, and melts into a ring of wet dark asphalt; snow reaches onto the road in wind-drawn tongues and ice
/// thins into frost streaks. Boost zones are pads: asphalt with green glowing, running chevrons (<c>rally_boost</c>); speed strips the same, green (boost) or red on a
/// syrup-dark tint (slow).</item>
/// <item><b>Unpaved shortcuts</b> (<see cref="RallySection.Trail"/>): the ground of the trail itself (dirt, packed snow, a frozen creek bed,
/// gravel) with ragged snowy edges, ruts and sled tracks, frozen puddles, an ice ribbon down the creek; the trail fades out where it meets the
/// asphalt of the main road; trailside props (logs, stones, reeds, marker poles, split-rail fences, a hand-painted sign).</item>
/// </list>
/// </summary>
public sealed partial class RallyTrackScene
{
    // ------------------------------------------------------------------ noise

    private static float Hash01(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777215f;
        }
    }

    /// <summary>Smooth value noise in -1..1.</summary>
    private static float VNoise(float x, float y, int seed)
    {
        int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
        float fx = x - ix, fy = y - iy;
        fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
        float a = Hash01(ix, iy, seed), b = Hash01(ix + 1, iy, seed), c = Hash01(ix, iy + 1, seed), d = Hash01(ix + 1, iy + 1, seed);
        return (a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy) * 2f - 1f;
    }

    /// <summary>Two octaves of <see cref="VNoise"/>, roughly -1..1.</summary>
    private static float Fbm(float x, float y, int seed) => 0.64f * VNoise(x, y, seed) + 0.36f * VNoise(x * 2.17f + 17.3f, y * 2.17f - 9.1f, seed + 101);

    private static float Smooth(float a, float b, float x) { float t = Math.Clamp((x - a) / (b - a), 0f, 1f); return t * t * (3 - 2 * t); }

    // ------------------------------------------------------------------ the region painter (marching squares over a field)

    private delegate float GroundField(float s, float d);
    private delegate Color GroundColor(float s, float d, float f);

    private struct GV { public Vector3 P; public float F, S, D; }

    /// <summary>
    /// Paints the region <c>lo &lt; field(s, d) &lt; hi</c> of piece <paramref name="m"/> over arc length s0..s1 and lateral fractions qa..qb of the
    /// half width, <paramref name="lift"/> m above the road (plus the piece bias), one colour per corner from <paramref name="col"/>, texture
    /// layer <paramref name="surf"/>. A grid of about <paramref name="cell"/> m, blocks of 4 x 4 cells wholly inside drawn as one quad, edge cells
    /// clipped along the iso line, so the outline is smooth, not stepped. Stretches without ground (gaps) are skipped.
    /// </summary>
    private int Paint(RallyTrackModel m, float s0, float s1, float qa, float qb, GroundField field, float hi, GroundColor col, int surf, float lift,
        float lo = float.NegativeInfinity, float cell = 0.5f, Layer layer = Layer.Road)
    {
        if (s1 - s0 < 0.2f || qb - qa < 1e-3f) return 0;
        if (m.IsOpen) { s0 = Math.Max(0f, s0); s1 = Math.Min(m.Length, s1); if (s1 - s0 < 0.2f) return 0; }
        var up = Vector3.Up;
        float bias = (m.Parent is null ? 0f : 0.035f) + lift;
        int ns = Math.Max(1, (int)MathF.Ceiling((s1 - s0) / cell));
        float ds = (s1 - s0) / ns;
        float hmax = 0;
        for (int i = 0; i <= ns; i += 2) hmax = Math.Max(hmax, m.PositionAt(s0 + i * ds, 0).Half);
        int nq = Math.Max(1, (int)MathF.Ceiling((qb - qa) * hmax / cell));
        var g = new GV[ns + 1, nq + 1];
        var ground = new bool[ns];
        for (int i = 0; i <= ns; i++)
        {
            float s = s0 + i * ds;
            float half = m.PositionAt(s, 0).Half;
            for (int j = 0; j <= nq; j++)
            {
                float d = (qa + (qb - qa) * j / nq) * half;
                g[i, j] = new GV { P = P(m, s, d) + up * bias, F = field(s, d), S = s, D = d };
            }
            if (i < ns) ground[i] = m.HasGroundAtU(UAtS(m, s + ds * 0.5f));
        }
        int tris = 0;
        const int B = 4;
        var poly = new List<GV>(10); var tmp = new List<GV>(10);
        for (int bi = 0; bi < ns; bi += B)
            for (int bj = 0; bj < nq; bj += B)
            {
                int ei = Math.Min(ns, bi + B), ej = Math.Min(nq, bj + B);
                bool allIn = true, allHi = true, allLo = true, groundAll = true;
                for (int i = bi; i <= ei; i++)
                    for (int j = bj; j <= ej; j++)
                    {
                        float f = g[i, j].F;
                        allIn &= f < hi && f > lo; allHi &= f >= hi; allLo &= f <= lo;
                    }
                for (int i = bi; i < ei; i++) groundAll &= ground[i];
                if (allHi || allLo) continue;
                var mesh = M(layer, g[bi, bj].P);
                mesh.Surf = surf;
                if (allIn && groundAll)
                {
                    // one fan through every grid point of the block's rim (not a 4-corner quad): the clipped cells beside it share those points,
                    // so there is no T-junction, whose hairline cracks let the road show through the paint (thin dark tears in the snow zones)
                    poly.Clear();
                    for (int j = bj; j < ej; j++) poly.Add(g[bi, j]);
                    for (int i = bi; i < ei; i++) poly.Add(g[i, ej]);
                    for (int j = ej; j > bj; j--) poly.Add(g[ei, j]);
                    for (int i = ei; i > bi; i--) poly.Add(g[i, bj]);
                    var mid = g[(bi + ei) / 2, (bj + ej) / 2];
                    var c0 = col(mid.S, mid.D, mid.F);
                    var prev = col(poly[^1].S, poly[^1].D, poly[^1].F);
                    var pp = poly[^1].P;
                    foreach (var v in poly)
                    {
                        var cv = col(v.S, v.D, v.F);
                        mesh.TriC(mid.P, pp, v.P, c0, prev, cv, Vector3.Up);
                        pp = v.P; prev = cv;
                    }
                    tris += poly.Count; mesh.Surf = 0;
                    continue;
                }
                for (int i = bi; i < ei; i++)
                {
                    if (!ground[i]) continue;
                    for (int j = bj; j < ej; j++)
                    {
                        poly.Clear();
                        poly.Add(g[i, j]); poly.Add(g[i, j + 1]); poly.Add(g[i + 1, j + 1]); poly.Add(g[i + 1, j]);
                        Clip(poly, tmp, hi, true);
                        if (!float.IsNegativeInfinity(lo) && poly.Count >= 3) Clip(poly, tmp, lo, false);
                        if (poly.Count < 3) continue;
                        Emit(mesh, poly, col);
                        tris += poly.Count - 2;
                    }
                }
                mesh.Surf = 0;
            }
        return tris;
    }

    /// <summary>Sutherland-Hodgman clip of a convex cell polygon against f &lt; t (<paramref name="below"/>) or f &gt; t.</summary>
    private static void Clip(List<GV> poly, List<GV> tmp, float t, bool below)
    {
        tmp.Clear();
        int n = poly.Count;
        for (int k = 0; k < n; k++)
        {
            var a = poly[k]; var b = poly[(k + 1) % n];
            bool ain = below ? a.F < t : a.F > t, bin = below ? b.F < t : b.F > t;
            if (ain) tmp.Add(a);
            if (ain != bin)
            {
                float u = (t - a.F) / (b.F - a.F);
                tmp.Add(new GV { P = a.P.Lerp(b.P, u), F = t, S = a.S + (b.S - a.S) * u, D = a.D + (b.D - a.D) * u });
            }
        }
        poly.Clear(); poly.AddRange(tmp);
    }

    private static void Emit(MgMesh mesh, IReadOnlyList<GV> poly, GroundColor col)
    {
        var c0 = col(poly[0].S, poly[0].D, poly[0].F);
        var prev = col(poly[1].S, poly[1].D, poly[1].F);
        for (int k = 2; k < poly.Count; k++)
        {
            var ck = col(poly[k].S, poly[k].D, poly[k].F);
            mesh.TriC(poly[0].P, poly[k - 1].P, poly[k].P, c0, prev, ck, Vector3.Up);
            prev = ck;
        }
    }

    // ------------------------------------------------------------------ the paved road's own colours (shared with BuildPiece)

    private static readonly float[] MainCells = [-1f, -0.94f, -0.8f, -0.5f, -0.03f, 0.03f, 0.5f, 0.8f, 0.94f, 1f];
    private static readonly float[] RouteCells = [-1f, -0.92f, -0.03f, 0.03f, 0.92f, 1f];

    /// <summary>Colour (alpha = roughness code) and texture layer of a paved road cell: kerb blocks, lane paint, the alternating asphalt
    /// bands and the snow dust on the shoulders. <paramref name="kerbQ"/> is the 1.5 m block index along the segment (kerb cells).</summary>
    private static (Color Col, int Surf) PavedCell(RallySurface surf, int i, int j, float[] b, float s0, float s1, bool main, int kerbQ)
    {
        float l0 = b[j], l1 = b[j + 1], lm = (l0 + l1) / 2;
        Color col = Surf(surf, i + j, (s0 + s1) / 2);
        bool edgeCell = j == 0 || j == b.Length - 2;
        if (surf == RallySurface.Road)
        {
            if (edgeCell)
            {
                bool red = ((i * 131 + kerbQ) & 1) == 0;
                return ((red ? new Color("D9342B") : new Color("F7F2E8")) with { A = 0.7f }, RallySurfaces.Asphalt);
            }
            if (Math.Abs(lm) < 0.05f) col = (i / 2) % 2 == 0 ? LaneWhite with { A = 0.7f } : RoadA with { A = 0.78f };
            else if (i % 2 == 1) col = RoadA.Darkened(0.04f) with { A = 0.78f };
        }
        else if (edgeCell && surf != RallySurface.Boost) col = col.Lerp(EdgeCream, 0.45f) with { A = col.A };
        bool dust = main && surf == RallySurface.Road && Math.Abs(lm) > 0.8f && !edgeCell;
        float dustAmt = 0f;
        if (dust)
        {
            float n1 = MathF.Sin(i * 0.37f + (lm < 0 ? 1.3f : 4.1f)) * 0.5f + 0.5f, n2 = MathF.Sin(i * 1.13f + lm * 7f) * 0.5f + 0.5f;
            dustAmt = Math.Clamp(0.18f + 0.62f * n1 * (0.5f + 0.5f * n2), 0f, 0.85f);
            col = col.Lerp(new Color("EEF3FB"), dustAmt) with { A = 0.9f };
        }
        int layer = dust && dustAmt > 0.45f ? RallySurfaces.Snow : SurfLayer(surf);
        return (col, layer);
    }

    private static int SurfLayer(RallySurface surf) => surf switch
    {
        RallySurface.Road or RallySurface.Boost => RallySurfaces.Asphalt, RallySurface.Snow or RallySurface.DeepSnow => RallySurfaces.Packed, RallySurface.Ice => RallySurfaces.Ice,
        RallySurface.Slush => RallySurfaces.Packed, RallySurface.Mud => RallySurfaces.Dirt, RallySurface.Trail => RallySurfaces.Dirt, _ => 0,
    };

    private static int SegmentAt(RallyTrackModel m, float s)
    {
        s = m.WrapS(s);
        int lo = 0, hi = m.Count - 1;
        while (hi - lo > 1) { int mid = (lo + hi) / 2; if (m.S[mid] <= s) lo = mid; else hi = mid; }
        return lo;
    }

    /// <summary>What the road ribbon shows at (s, d) with no zone painted over it (the colour of the base cell there).</summary>
    private (Color Col, int Surf) BaseLook(RallyTrackModel m, float s, float d)
    {
        int i = SegmentAt(m, s);
        float u = UAtS(m, s);
        var sec = m.Data.Sections[SectionIndexAt(m.Data, u)];
        float half = m.PositionAt(s, 0).Half;
        if (sec.Trail != "") return TrailLook(sec.Trail, s, d, half);
        var b = m.Parent is null ? MainCells : RouteCells;
        float lm = Math.Clamp(d / Math.Max(half, 0.1f), -0.9999f, 0.9999f);
        int j = 0; while (j < b.Length - 2 && lm > b[j + 1]) j++;
        float s0 = m.S[i], s1 = i + 1 < m.Count ? m.S[i + 1] : m.Length;
        int nk = Math.Max(1, (int)MathF.Round((s1 - s0) / 1.5f));
        int q = Math.Clamp((int)((m.WrapS(s) - s0) / Math.Max(1e-3f, s1 - s0) * nk), 0, nk - 1);
        return PavedCell(sec.Surface, i, j, b, s0, s1, m.Parent is null, q);
    }

    // ------------------------------------------------------------------ surface zones with natural edges

    private readonly record struct ZoneLook(float Amp, float ScaleS, float ScaleD, float Wet, int Layer);

    private static ZoneLook LookOf(RallySurface s) => s switch
    {
        RallySurface.Ice => new(1.5f, 3.6f, 1.8f, 1.4f, RallySurfaces.Ice),
        // long soft tongues along the road (a short wavelength along it drew a row of teeth that read as tears in the asphalt); snow has no wet ring
        RallySurface.Snow => new(1.6f, 4.2f, 2.4f, 0f, RallySurfaces.Packed),
        RallySurface.DeepSnow => new(1.6f, 4.2f, 2.4f, 0f, RallySurfaces.Snow),
        RallySurface.Slush => new(1.4f, 3.8f, 2.0f, 1.6f, RallySurfaces.Packed),
        RallySurface.Mud => new(1.2f, 3.2f, 1.6f, 1.2f, RallySurfaces.Dirt),
        RallySurface.Oil => new(0.9f, 0.9f, 0.9f, 0f, 0),
        RallySurface.Jelly => new(0.7f, 0.8f, 0.8f, 0f, 0),
        RallySurface.Icing => new(0.6f, 0.9f, 0.9f, 0f, 0),
        RallySurface.Road => new(1.0f, 1.2f, 1.2f, 0f, RallySurfaces.Asphalt),
        RallySurface.Trail => new(1.2f, 1.2f, 1.2f, 0f, RallySurfaces.Dirt),
        _ => new(0.8f, 1f, 1f, 0f, 0),
    };

    /// <summary>Colour of a zone's surface at (s, d); <paramref name="f"/> is the field value (0 at the outline, negative inside): the last metre
    /// thins out (frosty thin ice, grey thin snow, dark wet slush).</summary>
    private static Color ZoneColor(RallySurface surf, float s, float d, float f, int seed)
    {
        float n = Fbm(s * 0.31f, d * 0.29f, seed + 7), n2 = Fbm(s * 0.9f + 4f, d * 0.8f, seed + 13);
        float edge = Smooth(-1.3f, 0f, f);
        switch (surf)
        {
            case RallySurface.Ice:
            {
                var c = IceA.Lerp(IceB, 0.5f + 0.5f * n);
                c = c.Lerp(new Color("5F9DCB"), Math.Clamp(n2 - 0.25f, 0f, 0.6f));             // black ice where it is clear and thick
                c = c.Lerp(new Color("E4F2FB"), edge * 0.8f);                                   // rimed and thin at the edge
                return c with { A = 0.14f + 0.36f * edge + 0.05f * n };
            }
            case RallySurface.Snow:
            case RallySurface.DeepSnow:
            {
                var c = (surf == RallySurface.Snow ? SnowC : DeepC).Lerp(new Color("D5E2F2"), 0.35f + 0.35f * n);
                c = c.Lerp(new Color("C9D1DC"), edge * 0.55f);                                  // a thin skin: the road shows through
                return c with { A = 0.95f };
            }
            case RallySurface.Slush:
            {
                var c = SlushC.Lerp(new Color("9AA8B6"), 0.5f + 0.5f * n).Lerp(new Color("5C6573"), edge * 0.6f);
                return c with { A = 0.5f - 0.25f * edge };
            }
            case RallySurface.Mud:
                return MudC.Lerp(new Color("5A4130"), 0.5f + 0.5f * n).Lerp(new Color("4A3A30"), edge * 0.5f) with { A = 0.75f - 0.3f * Math.Max(0f, n2) };
            case RallySurface.Oil: return (n > 0 ? OilA : OilB).Lerp(new Color("4A3E66"), Math.Max(0f, n2) * 0.5f) with { A = 0.08f };
            case RallySurface.Jelly: return JellyA.Lerp(JellyB, 0.5f + 0.5f * n) with { A = 0.22f };
            case RallySurface.Icing: return ((((int)(s / 5)) % 2 == 0) ? IcingA : IcingB) with { A = 0.35f };
            case RallySurface.Road: return RoadA.Lerp(RoadB, 0.5f + 0.5f * n) with { A = 0.78f };
            case RallySurface.Trail: return new Color("6B5340").Lerp(new Color("85694F"), 0.5f + 0.5f * n) with { A = 0.95f };
            default: return Surf(surf, 0, s);
        }
    }

    /// <summary>Every surface zone of the piece painted with a natural outline (and a wet ring where it melts onto asphalt); boost zones become pads.</summary>
    private void BuildZoneGround(RallyTrackModel m)
    {
        var data = m.Data;
        int total = 0;
        for (int zi = 0; zi < data.SurfaceZones.Length; zi++)
        {
            var z = data.SurfaceZones[zi];
            if (z.Surface == RallySurface.Boost) { BuildBoostPad(m, z); continue; }
            var look = LookOf(z.Surface);
            int seed = unchecked(Seed + m.PieceIndex * 977 + zi * 131);
            float uEnd = m.IsOpen ? data.Points.Length - 1 : data.Points.Length;
            float sA = m.SAtU(z.U0), sB = m.SAtU(Math.Min(z.U1, uEnd));
            if (sB <= sA) continue;
            float reach = look.Amp + look.Wet + 0.4f;
            float hMin = float.MaxValue;
            for (float s = sA; s <= sB; s += 4f) hMin = Math.Min(hMin, m.PositionAt(s, 0).Half);
            hMin = Math.Max(1f, Math.Min(hMin, m.PositionAt(sB, 0).Half));
            // on a paved road the paint stops inside the kerb: the red and white edge stays one clean line where the road meets its shoulder (a zone
            // reaching the edge used to cover the kerb, and its ragged outline read as tears in the road's edge)
            bool paved = data.Sections[SectionIndexAt(data, (z.U0 + z.U1) * 0.5f)].Trail == "";
            float qEdge = paved ? (m.Parent is null ? MainCells[^2] : RouteCells[^2]) : 1f;
            float qa = z.LatMin <= -0.999f ? -qEdge : Math.Max(-qEdge, z.LatMin - reach / hMin);
            float qb = z.LatMax >= 0.999f ? qEdge : Math.Min(qEdge, z.LatMax + reach / hMin);
            float A = look.Amp;
            GroundField field = (s, d) =>
            {
                float half = Math.Max(0.5f, m.PositionAt(s, 0).Half);
                float q = d / half;
                float dsOut = Math.Max(sA - s, s - sB);
                float dl = float.NegativeInfinity;
                if (z.LatMin > -0.999f) dl = (z.LatMin - q) * half;
                if (z.LatMax < 0.999f) dl = Math.Max(dl, (q - z.LatMax) * half);
                float sd = dsOut > 0 && dl > 0 ? MathF.Sqrt(dsOut * dsOut + dl * dl) : Math.Max(dsOut, dl);
                return sd + A * Fbm(s / look.ScaleS, d / look.ScaleD, seed);
            };
            float s0 = sA - reach, s1 = sB + reach;
            // where it melts onto the road: a ring of wet, darker, glossy ground under the zone, fading into the dry road
            if (look.Wet > 0)
            {
                bool mud = z.Surface == RallySurface.Mud;
                float wet = look.Wet;
                total += Paint(m, s0, s1, qa, qb, field, wet, (s, d, f) =>
                {
                    var (bc, _) = BaseLook(m, s, d);
                    var w = mud ? bc.Lerp(MudC, 0.55f) with { A = 0.6f } : bc.Darkened(0.42f) with { A = 0.16f };
                    float t = Smooth(0f, wet, f);
                    return w.Lerp(bc, t) with { A = w.A + (bc.A - w.A) * t };
                }, RallySurfaces.Asphalt, 0.006f, lo: -0.8f);
            }
            var surf = z.Surface;
            total += Paint(m, s0, s1, qa, qb, field, 0f, (s, d, f) => ZoneColor(surf, s, d, f, seed), look.Layer, 0.016f + 0.003f * (zi % 6));
            if (z.Surface == RallySurface.Ice) FrostStreaks(m, sA, sB, qa, qb, field, seed);
        }
        ZoneTriangles += total;
    }

    /// <summary>Triangles painted for the surface zones (diagnostic).</summary>
    public int ZoneTriangles { get; private set; }

    /// <summary>Thin white streaks of rime around the edge of an ice zone, lying along the road (the wind and the tyres draw them out).</summary>
    private void FrostStreaks(RallyTrackModel m, float sA, float sB, float qa, float qb, GroundField field, int seed)
    {
        var rng = new Random(seed * 7 + 3);
        var up = Vector3.Up;
        float bias = (m.Parent is null ? 0f : 0.035f) + 0.034f;
        float len = sB - sA + 6f;
        int n = (int)(len * 1.6f);
        for (int k = 0; k < n; k++)
        {
            float s = sA - 3f + (float)rng.NextDouble() * len;
            float half = m.PositionAt(s, 0).Half;
            float d = (qa + (qb - qa) * (float)rng.NextDouble()) * half;
            float f = field(s, d);
            if (f < -0.5f || f > 1.8f) continue;
            if (!m.HasGroundAtU(UAtS(m, s))) continue;
            float l = 0.7f + (float)rng.NextDouble() * 2.2f, w = 0.04f + (float)rng.NextDouble() * 0.1f, skew = ((float)rng.NextDouble() - 0.5f) * 0.5f;
            var mesh = M(Layer.Road, P(m, s, d));
            var c = new Color("EEF7FF") with { A = 0.55f };
            var a0 = P(m, s - l / 2, d - w - skew * l / 2) + up * bias; var a1 = P(m, s - l / 2, d + w - skew * l / 2) + up * bias;
            var b1 = P(m, s + l / 2, d + w * 0.3f + skew * l / 2) + up * bias; var b0 = P(m, s + l / 2, d - w * 0.3f + skew * l / 2) + up * bias;
            mesh.Surf = RallySurfaces.Snow;
            mesh.TriC(a0, a1, b1, c with { A = 0.7f }, c with { A = 0.7f }, c, up).TriC(a0, b1, b0, c with { A = 0.7f }, c, c, up);
            mesh.Surf = 0;
        }
    }

    // ------------------------------------------------------------------ boost pads

    private ShaderMaterial? _boostMat;
    private readonly Dictionary<string, ShaderMaterial> _stripMats = new();

    /// <summary>A boost zone: an asphalt pad following the road with green glowing chevrons that run in the driving direction and a soft lit rim
    /// (shader <c>rally_boost</c>; UV.x = metres across from the pad's centre, UV.y = metres along).</summary>
    private void BuildBoostPad(RallyTrackModel m, RallySurfaceZone z)
    {
        float uEnd = m.IsOpen ? m.Data.Points.Length - 1 : m.Data.Points.Length;
        _boostMat ??= RallySurfaces.Apply(Mg.Mat("rally_boost"));
        BuildChevronPad(m, m.SAtU(z.U0), m.SAtU(Math.Min(z.U1, uEnd)), z.LatMin, z.LatMax, _boostMat, $"BoostPad_{m.PieceIndex}_{z.U0:0.0}", new Color("5CFF8A"));
    }

    /// <summary>The speed strips of the piece (elements <c>boostStrip</c> / <c>slowStrip</c>) as chevron pads on the asphalt: green chevrons
    /// pointing the way a boost strip pushes (values.dir; 0 alternates), red chevrons pointing back at the kart on a syrup-dark slow strip.</summary>
    private void BuildSpeedStrips(RallyTrackModel m)
    {
        foreach (var e in m.Elements)
        {
            if (e.Kind is not (RallyElementKind.BoostStrip or RallyElementKind.SlowStrip)) continue;
            bool boost = e.Kind == RallyElementKind.BoostStrip;
            float dir = boost ? (e.Dir < 0 ? -1f : e.Dir > 0 ? 1f : 0f) : (e.Dir < 0 ? 1f : -1f);
            string key = $"{(boost ? "b" : "s")}{dir}";
            if (!_stripMats.TryGetValue(key, out var mat))
            {
                mat = RallySurfaces.Apply(boost
                    ? Mg.Mat("rally_boost", ("dir", dir))
                    : Mg.Mat("rally_boost", ("dir", dir), ("glow", new Color(1f, 0.16f, 0.10f)), ("core", new Color(1f, 0.72f, 0.64f)),
                        ("asphalt", new Color(0.36f, 0.19f, 0.13f)), ("run_speed", 0.7f)));
                _stripMats[key] = mat;
            }
            BuildChevronPad(m, e.S0, e.S1, e.LatMin, e.LatMax, mat, $"{(boost ? "BoostStrip" : "SlowStrip")}_{e.Data.Id}", boost ? new Color("5CFF8A") : new Color("FF5A48"));
        }
    }

    /// <summary>A chevron pad following the road from <paramref name="sA"/> to <paramref name="sB"/> over the lateral range (fractions of the
    /// half width), drawn with a <c>rally_boost</c> material.</summary>
    private void BuildChevronPad(RallyTrackModel m, float sA, float sB, float latMin, float latMax, ShaderMaterial mat, string name, Color site)
    {
        if (sB - sA < 0.3f) return;
        var up = Vector3.Up;
        float bias = (m.Parent is null ? 0f : 0.035f) + 0.05f;     // above every painted zone (they stack up to 0.04 m)
        var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var uv2 = new List<Vector2>(); var nrm = new List<Vector3>(); var idx = new List<int>();
        int n = Math.Max(2, (int)MathF.Ceiling((sB - sA) / 1.0f));
        float width = 0;
        const int across = 6;
        for (int k = 0; k <= n; k++)
        {
            float s = sA + (sB - sA) * k / n;
            float half = m.PositionAt(s, 0).Half;
            float la = latMin * half, lb = latMax * half, mid = (la + lb) / 2;
            width = Math.Max(width, lb - la);
            for (int j = 0; j <= across; j++)
            {
                float d = la + (lb - la) * j / across;
                verts.Add(P(m, s, d) + up * bias); nrm.Add(up);
                uvs.Add(new Vector2(d - mid, s - sA)); uv2.Add(new Vector2((lb - la) * 0.5f, sB - sA));
            }
        }
        for (int k = 0; k < n; k++)
            for (int j = 0; j < across; j++)
            {
                int a = k * (across + 1) + j, b = a + 1, c = a + across + 1, d = c + 1;
                idx.AddRange([a, c, b, b, c, d]);
            }
        var arr = new Godot.Collections.Array(); arr.Resize((int)Mesh.ArrayType.Max);
        arr[(int)Mesh.ArrayType.Vertex] = verts.ToArray(); arr[(int)Mesh.ArrayType.Normal] = nrm.ToArray();
        arr[(int)Mesh.ArrayType.TexUV] = uvs.ToArray(); arr[(int)Mesh.ArrayType.TexUV2] = uv2.ToArray(); arr[(int)Mesh.ArrayType.Index] = idx.ToArray();
        var mesh = new ArrayMesh(); mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arr);
        Root.AddChild(new MeshInstance3D { Name = name, Mesh = mesh, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        var c0 = P(m, (sA + sB) / 2, (latMin + latMax) * 0.5f * m.PositionAt((sA + sB) / 2, 0).Half);
        AddSite(c0 + up * 1.2f, site, 9f, 0.9f);
    }

    // ------------------------------------------------------------------ unpaved shortcuts

    /// <summary>Colour (alpha = roughness code) and texture layer of the trail ground itself at (s, d).</summary>
    private (Color Col, int Surf) TrailLook(string style, float s, float d, float half)
    {
        float n1 = Fbm(s * 0.13f, d * 0.35f, Seed + 31), n2 = Fbm(s * 0.55f + 3f, d * 0.8f, Seed + 37);
        float dust = Smooth(0.3f, 0.75f, n2);
        switch (style)
        {
            case "snowmobile":
                return (new Color("D7E2EF").Lerp(new Color("C3D1E2"), 0.5f + 0.5f * n1).Lerp(new Color("F1F6FD"), dust * 0.6f) with { A = 0.9f }, RallySurfaces.Packed);
            case "creek":
                return (new Color("8A8378").Lerp(new Color("6C665F"), 0.5f + 0.5f * n1).Lerp(new Color("E3E9F1"), dust * 0.75f) with { A = 0.92f }, RallySurfaces.Gravel);
            case "gravel":
                return (new Color("9C958A").Lerp(new Color("7C766D"), 0.5f + 0.5f * n1).Lerp(new Color("E6EBF2"), dust * 0.5f) with { A = 0.95f }, RallySurfaces.Gravel);
            default:   // dirt
                return (new Color("6E5642").Lerp(new Color("8A6E53"), 0.5f + 0.5f * n1).Lerp(new Color("D6DAE0"), dust * 0.7f) with { A = 0.96f }, RallySurfaces.Dirt);
        }
    }

    private static Color FreshSnow(float n) => new Color("F3F7FD").Lerp(new Color("DEE7F3"), 0.5f + 0.5f * n) with { A = 0.95f };

    /// <summary>The trail ground of every unpaved section of the piece (BuildPiece leaves those cells to this) and its painted details.</summary>
    private void BuildTrailGround(RallyTrackModel m)
    {
        var data = m.Data;
        var main = Model;
        for (int si = 0; si < data.Sections.Length; si++)
        {
            var sec = data.Sections[si];
            if (sec.Trail == "") continue;
            string style = sec.Trail;
            float uEnd = m.IsOpen ? data.Points.Length - 1 : data.Points.Length;
            float sA = m.SAtU(sec.U0), sB = m.SAtU(si == data.Sections.Length - 1 ? uEnd : Math.Min(sec.U1, uEnd));
            if (sB <= sA) continue;
            int seed = unchecked(Seed + m.PieceIndex * 401 + si * 53);
            bool tunnel = sec.Ceiling > 0;
            // the trail is drawn only off the asphalt of the main road: in the mouth of a shortcut it starts at the road edge, raggedly
            bool onMain(float s) => m.Parent is not null && (s < RallyTrackModel.MouthLength + 6f || s > m.Length - RallyTrackModel.MouthLength - 6f);
            GroundField baseField = (s, d) =>
            {
                if (!onMain(s)) return -10f;
                var p = m.PositionAt(s, d);
                var tp = main.Project(p.X, p.Z, -1, p.Y);
                float inside = tp.Half - MathF.Abs(tp.D);
                if (MathF.Abs(main.PositionAt(tp.S, tp.D).Y - p.Y) > 1.5f) return -10f;
                return inside + 0.55f + 0.7f * Fbm(s * 0.6f, d * 0.6f, seed + 5);
            };
            Paint(m, sA, sB, -1f, 1f, baseField, 0f, (s, d, f) =>
            {
                var (c, _) = TrailLook(style, s, d, m.PositionAt(s, 0).Half);
                return c;
            }, TrailLook(style, sA, 0, 1).Surf, 0f);

            // details by style
            switch (style)
            {
                case "dirt":
                    Ruts(m, sA, sB, seed, 0.33f, 0.62f, (k, s) => new Color("4E3D2F").Lerp(new Color("3E3128"), Hash01(k, 3, seed)) with { A = 0.62f }, RallySurfaces.Dirt, baseField);
                    CrownDust(m, sA, sB, seed, baseField);
                    if (!tunnel) Puddles(m, sA, sB, seed, 0.33f, baseField);
                    break;
                case "gravel":
                    Ruts(m, sA, sB, seed, 0.34f, 0.7f, (k, s) => new Color("8B857C").Lerp(new Color("A49E94"), Hash01(k, 3, seed)) with { A = 0.9f }, RallySurfaces.Gravel, baseField);
                    break;
                case "snowmobile":
                    Ruts(m, sA, sB, seed, 0.24f, 0.55f, (k, s) => ((int)(s / 0.32f) % 2 == 0 ? new Color("B8C8DB") : new Color("CAD7E6")) with { A = 0.82f }, RallySurfaces.Packed, baseField, 0.16f);
                    break;
                case "creek":
                    CreekIce(m, sA, sB, seed, tunnel, baseField);
                    break;
            }
            // ragged snowy edges: powder reaching in from both sides, in clumps and tongues
            if (!tunnel)
            {
                float edgeW = style == "creek" ? 1.0f : 0.8f;
                GroundField fringe = (s, d) =>
                {
                    float half = m.PositionAt(s, 0).Half;
                    float g = baseField(s, d);
                    if (g >= 0f) return 9f;
                    return (half - MathF.Abs(d)) - (edgeW + 0.65f * Fbm(s / 1.5f, d / 1.1f, seed + 17) + 0.25f * Fbm(s / 5f, d, seed + 19));
                };
                Paint(m, sA, sB, -1f, -0.45f, fringe, 0f, (s, d, f) => FreshSnow(Fbm(s * 0.7f, d, seed + 23)), RallySurfaces.Snow, 0.03f);
                Paint(m, sA, sB, 0.45f, 1f, fringe, 0f, (s, d, f) => FreshSnow(Fbm(s * 0.7f, d, seed + 23)), RallySurfaces.Snow, 0.03f);
            }
        }
    }

    /// <summary>Two wheel ruts (or sled tracks) that wander a little along the trail; <paramref name="lat"/> is their offset as a share of the half width.</summary>
    private void Ruts(RallyTrackModel m, float sA, float sB, int seed, float lat, float width, Func<int, float, Color> col, int surf, GroundField baseField, float step = 0.4f)
    {
        var up = Vector3.Up;
        float bias = (m.Parent is null ? 0f : 0.035f) + 0.011f;
        foreach (int side in new[] { -1, 1 })
        {
            float ph = side * 1.7f + seed * 0.01f;
            Vector3? pa = null, pb = null;
            int k = 0;
            for (float s = sA; s <= sB + 1e-3f; s += step, k++)
            {
                float half = m.PositionAt(s, 0).Half;
                float c = side * lat * half + 0.35f * MathF.Sin(s * 0.045f + ph) + 0.12f * Fbm(s * 0.2f, side, seed);
                float w = width * (0.8f + 0.35f * (0.5f + 0.5f * Fbm(s * 0.15f, side * 3f, seed + 1)));
                float taper = Smooth(sA, sA + 4f, s) * (1f - Smooth(sB - 4f, sB, s));
                bool off = !m.HasGroundAtU(UAtS(m, s)) || baseField(s, c) >= 0f;
                w *= off ? 0f : Math.Max(0.05f, taper);
                var a = P(m, s, c - w / 2) + up * bias; var b = P(m, s, c + w / 2) + up * bias;
                if (pa is { } a0 && pb is { } b0 && w > 0.02f)
                {
                    var mesh = M(Layer.Road, a);
                    mesh.Surf = surf;
                    var cc = col(k, s);
                    mesh.TriC(a0, b0, b, cc, cc, cc, up).TriC(a0, b, a, cc, cc, cc, up);
                    mesh.Surf = 0;
                }
                pa = a; pb = b;
            }
        }
    }

    /// <summary>The hump between the ruts of a dirt track: patches of old snow and frost along the middle.</summary>
    private void CrownDust(RallyTrackModel m, float sA, float sB, int seed, GroundField baseField)
    {
        GroundField crown = (s, d) => baseField(s, d) >= 0f ? 9f : MathF.Abs(d - 0.35f * MathF.Sin(s * 0.045f + seed * 0.01f)) - (0.35f + 0.55f * Fbm(s / 1.8f, d, seed + 41));
        Paint(m, sA, sB, -0.3f, 0.3f, crown, 0f, (s, d, f) => new Color("D3D8DF").Lerp(new Color("B9B4AA"), Smooth(-0.4f, 0f, f)) with { A = 0.94f }, RallySurfaces.Snow, 0.02f);
    }

    /// <summary>Frozen puddles in the ruts every few metres: a dark glassy ice lens with a frosted rim.</summary>
    private void Puddles(RallyTrackModel m, float sA, float sB, int seed, float lat, GroundField baseField)
    {
        var rng = new Random(seed + 77);
        var up = Vector3.Up;
        float bias = (m.Parent is null ? 0f : 0.035f) + 0.015f;
        for (float s = sA + 6f + (float)rng.NextDouble() * 6f; s < sB - 6f; s += 7f + (float)rng.NextDouble() * 9f)
        {
            int side = rng.Next(2) == 0 ? -1 : 1;
            float half = m.PositionAt(s, 0).Half;
            float c = side * lat * half + 0.35f * MathF.Sin(s * 0.045f + side * 1.7f + seed * 0.01f);
            if (!m.HasGroundAtU(UAtS(m, s)) || baseField(s, c) >= 0f) continue;
            float ra = 0.8f + (float)rng.NextDouble() * 1.3f, rb = 0.35f + (float)rng.NextDouble() * 0.3f;
            var centre = P(m, s, c) + up * bias;
            var mesh = M(Layer.Road, centre);
            mesh.Surf = RallySurfaces.Ice;
            const int N = 14;
            var rim = new Vector3[N];
            for (int k = 0; k < N; k++)
            {
                float a = k * Mathf.Tau / N;
                float r = 1f + 0.22f * Fbm(MathF.Cos(a) * 1.3f + s, MathF.Sin(a) * 1.3f, seed + k);
                rim[k] = P(m, s + MathF.Cos(a) * ra * r, c + MathF.Sin(a) * rb * r) + up * bias;
            }
            var mid = new Color("4D6A7E") with { A = 0.06f };
            var edge = new Color("C9DCE8") with { A = 0.4f };
            for (int k = 0; k < N; k++) mesh.TriC(centre, rim[k], rim[(k + 1) % N], mid, edge, edge, up);
            mesh.Surf = 0;
        }
    }

    /// <summary>The frozen creek: a meandering ribbon of clear ice over the pebbles, darker where it is deep, frosted at its banks, with gravel bars
    /// breaking through it.</summary>
    private void CreekIce(RallyTrackModel m, float sA, float sB, int seed, bool tunnel, GroundField baseField)
    {
        GroundField ice = (s, d) =>
        {
            if (baseField(s, d) >= 0f) return 9f;
            float half = m.PositionAt(s, 0).Half;
            float c = 0.14f * half * MathF.Sin(s * 0.05f + 0.7f);
            float w = (tunnel ? 0.78f : 0.6f) * half + 0.9f * Fbm(s * 0.16f, 0.5f, seed + 61);
            float bars = 1.4f * Math.Max(0f, Fbm(s * 0.22f + 7f, d * 0.5f, seed + 67) - 0.38f) * 3f;   // gravel bars breaking the ice
            return MathF.Abs(d - c) - w + bars;
        };
        Paint(m, sA, sB, -1f, 1f, ice, 0f, (s, d, f) =>
        {
            float n = Fbm(s * 0.35f, d * 0.4f, seed + 71);
            var c = new Color("7FB6D9").Lerp(new Color("3F6F92"), Smooth(0.1f, 0.7f, n) * 0.7f);
            float edge = Smooth(-0.9f, 0f, f);
            c = c.Lerp(new Color("DCEDF8"), edge * 0.85f);
            return c with { A = 0.1f + 0.4f * edge };
        }, RallySurfaces.Ice, 0.012f);
        // frost cracks and rime lines on the ice
        var rng = new Random(seed + 5);
        var up = Vector3.Up;
        float bias = (m.Parent is null ? 0f : 0.035f) + 0.02f;
        for (float s = sA + 2f; s < sB - 2f; s += 0.8f + (float)rng.NextDouble() * 1.6f)
        {
            float half = m.PositionAt(s, 0).Half;
            float d = ((float)rng.NextDouble() * 1.2f - 0.6f) * half;
            if (ice(s, d) > -0.4f || !m.HasGroundAtU(UAtS(m, s))) continue;
            float a = ((float)rng.NextDouble() - 0.5f) * 2.4f, l = 0.8f + (float)rng.NextDouble() * 1.8f, w = 0.025f + (float)rng.NextDouble() * 0.03f;
            float ca = MathF.Cos(a), sa = MathF.Sin(a);
            var mesh = M(Layer.Road, P(m, s, d));
            var col = new Color("F4FAFF") with { A = 0.5f };
            var p0 = P(m, s - ca * l / 2 + sa * w, d - sa * l / 2 - ca * w) + up * bias; var p1 = P(m, s - ca * l / 2 - sa * w, d - sa * l / 2 + ca * w) + up * bias;
            var p2 = P(m, s + ca * l / 2, d + sa * l / 2) + up * bias;
            mesh.TriC(p0, p1, p2, col, col, col with { A = 0.7f }, up);
        }
    }

    // ------------------------------------------------------------------ trailside props

    /// <summary>Props along the unpaved shortcuts: by style, fallen logs and stone clusters (dirt), marker poles (snowmobile), frozen reeds and
    /// stones on the banks (creek), split-rail fences (gravel and dirt). Never in a tunnel, a gap, a jump, or on another road.</summary>
    private void BuildTrailProps(RallyTrackModel m)
    {
        var data = m.Data;
        var main = Model;
        int placed = 0;
        for (int si = 0; si < data.Sections.Length; si++)
        {
            var sec = data.Sections[si];
            if (sec.Trail == "" || sec.Ceiling > 0) continue;
            float uEnd = m.IsOpen ? data.Points.Length - 1 : data.Points.Length;
            float sA = m.SAtU(sec.U0), sB = m.SAtU(si == data.Sections.Length - 1 ? uEnd : Math.Min(sec.U1, uEnd));
            var rng = new Random(unchecked(Seed + m.PieceIndex * 613 + si * 29));
            bool Free(Vector3 p, float r)
            {
                if (m.Parent is null) return true;
                var tp = main.Project(p.X, p.Z, -1, p.Y);
                if (MathF.Abs(tp.D) < tp.Half + 2.5f + r && MathF.Abs(main.PositionAt(tp.S, tp.D).Y - p.Y) < 4f) return false;
                return true;
            }
            bool OnJump(float s)
            {
                float u = UAtS(m, s);
                foreach (var r in data.Ramps) if (u > r.U0 - 0.3f && u < r.U1 + 0.6f) return true;
                foreach (var g in data.Gaps) if (u > g.U0 - 0.5f && u < g.U1 + 0.5f) return true;
                return false;
            }
            void Place(string prop, float s, int side, float beyond, float yawOff, float scale, bool along)
            {
                var pl = m.PositionAt(s, 0);
                float d = side * (pl.Half + beyond);
                var pos = P(m, s, d) + Vector3.Up * ((m.Parent is null ? 0f : 0.035f) - 0.04f);
                var info = RallyProps.Get(prop);
                if (!Free(pos, info.Radius * scale) || OnJump(s)) return;
                float yaw = along ? MathF.Atan2(-pl.Tz, pl.Tx) : MathF.Atan2(-pl.Tx, -pl.Tz);
                if (along && side < 0) yaw += MathF.PI;
                Put(prop, pos, yaw + yawOff, scale);
                placed++;
            }
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            switch (sec.Trail)
            {
                case "dirt":
                    for (float s = sA + R(4f, 10f); s < sB - 3f; s += R(9f, 15f))
                    {
                        int side = rng.Next(2) == 0 ? -1 : 1;
                        double r = rng.NextDouble();
                        if (r < 0.38) Place("wk_trail_log", s, side, R(1.4f, 2.6f), R(-0.25f, 0.25f), R(0.85f, 1.15f), true);
                        else if (r < 0.75) Place("wk_trail_stones", s, side, R(0.5f, 1.8f), R(0f, 6.28f), R(0.7f, 1.2f), false);
                        else Place("wk_trail_stones", s, -side, R(0.6f, 1.6f), R(0f, 6.28f), R(0.5f, 0.8f), false);
                    }
                    // a broken split-rail fence along part of one side, a couple of rails missing
                    {
                        int side = rng.Next(2) == 0 ? -1 : 1;
                        float f0 = sA + (sB - sA) * R(0.15f, 0.35f), f1 = Math.Min(sB - 4f, f0 + R(18f, 30f));
                        for (float s = f0; s < f1; s += 4.1f) if (rng.NextDouble() > 0.15) Place("wk_trail_fence", s + 2f, side, R(2.6f, 3.1f), R(-0.06f, 0.06f), 1f, true);
                    }
                    break;
                case "gravel":
                    for (float s = sA + 3f; s < sB - 3f; s += 4.1f) Place("wk_trail_fence", s + 2f, 1, 2.4f, R(-0.04f, 0.04f), 1f, true);
                    for (float s = sA + R(5f, 10f); s < sB - 3f; s += R(10f, 16f)) Place("wk_trail_stones", s, -1, R(0.5f, 1.5f), R(0f, 6.28f), R(0.6f, 1.1f), false);
                    break;
                case "snowmobile":
                    {
                        int side = 1;
                        for (float s = sA + R(6f, 10f); s < sB - 4f; s += R(16f, 21f)) { Place("wk_trail_marker", s, side, R(0.9f, 1.3f), R(-0.2f, 0.2f), R(0.95f, 1.1f), false); side = -side; }
                        for (float s = sA + R(8f, 14f); s < sB - 4f; s += R(18f, 30f)) Place("wk_trail_stones", s, rng.Next(2) == 0 ? -1 : 1, R(1.2f, 2.5f), R(0f, 6.28f), R(0.5f, 0.9f), false);
                    }
                    break;
                case "creek":
                    for (float s = sA + R(1f, 4f); s < sB - 2f; s += R(3.5f, 6.5f))
                        Place("wk_trail_reeds", s, rng.Next(2) == 0 ? -1 : 1, R(0.2f, 1.6f), R(0f, 6.28f), R(0.8f, 1.3f), false);
                    for (float s = sA + R(4f, 9f); s < sB - 3f; s += R(8f, 14f))
                        Place("wk_trail_stones", s, rng.Next(2) == 0 ? -1 : 1, R(0.4f, 1.4f), R(0f, 6.28f), R(0.6f, 1.2f), false);
                    break;
            }
        }
        TrailProps += placed;
    }

    /// <summary>Props placed along the unpaved shortcuts (diagnostic).</summary>
    public int TrailProps { get; private set; }

    /// <summary>The kinds of dressing a hidden trail does not get (festive string lights, lamp posts, bunting and presents belong to the road).</summary>
    private static readonly HashSet<string> NotOnTrails = ["lights", "lampPosts", "flags", "bunting", "giftStacks", "candyCanes", "cottages", "crowd", "garland", "snowmen"];
}
