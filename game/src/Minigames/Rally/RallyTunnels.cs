using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Additive part of <see cref="RallyTrackScene"/>: the tunnels, built as heavy structures. Every stretch of a piece whose section has a
/// ceiling becomes a run with
/// <list type="bullet">
/// <item>a masonry headwall at each mouth (<c>wk_tunnel_headwall</c>, brick with sandstone dressings for the warm halls: voussoir arch,
/// keystone with a wreath, quoins, string course, date stone, parapet, snow and icicles; 3 m deep) and two flared wing walls retaining the hill;</item>
/// <item>the hill over the bore: a snowy plateau about 0.36 x the ceiling above the crown, shoulders and stepped rock slopes falling to the terrain,
/// merged over a neighbouring tunnel, cut back to a rock face where another road needs the room, rock-cut end faces beside the headwalls, firs on top;</item>
/// <item>the bore lining: rock-cut (cold halls) or rubble-stone (warm) bays recessed 0.35 m behind dressed-stone ribs every 10 m, wet streaks,
/// a grated gutter along each wall, lanterns on the ribs, fir garlands and bows.</item>
/// </list>
/// The drivable bore is untouched: the ribs stand exactly where the old wall was and everything else lies outside it. The hill and the lining
/// draw in their own chunk layer whose camera dissolve never goes below 28 % (semi-transparent, never gone), and <see cref="MassFloor"/> keeps the
/// broadcast cameras out of the hills.
/// </summary>
public sealed partial class RallyTrackScene
{
    private sealed record TunnelRun(RallyTrackModel M, float SA, float SB, float C, TunnelStyle St, bool PortalA, bool PortalB, string Lights, string Kind)
    {
        /// <summary>An unpaved shortcut's bore ("ice": an ice cave over a frozen creek, "adit": a raw rock adit with timber sets): no masonry.</summary>
        public bool Natural => Kind != "";
    }

    /// <summary>The kind of bore a section's trail asks for: "ice" (creek), "adit" (dirt, gravel, snowmobile track) or "" (a masonry tunnel).</summary>
    private static string BoreKind(string trail) => trail == "creek" ? "ice" : trail is "dirt" or "gravel" or "snowmobile" ? "adit" : "";

    /// <summary>A cross-section of a tunnel hill: road centre, unit tangent and right vector, bore half width and ceiling, and the hill profile on
    /// each side as (lateral distance from the centre line, height over the road) from the crown outward.</summary>
    private sealed class MassStation
    {
        public Vector3 C, T, R; public float H, Ceil; public float[] Dr = [], Yr = [], Dl = [], Yl = [];
        public float Reach;
    }

    private readonly List<MassStation> _mass = new();
    private readonly Dictionary<(int, int), List<MassStation>> _massGrid = new();
    private readonly List<(string Prop, Vector3 Pos, float Yaw, float Scale)> _tunnelTrees = new();
    private const float MassCell = 24f, RibPitch = 10f, RibWidth = 1.1f, Recess = 0.35f, MouthFlush = 3.2f;

    private void BuildAllTunnels()
    {
        var runs = new List<TunnelRun>();
        foreach (var piece in Model.Pieces) CollectRuns(piece, runs);
        // every road sample of every piece, for the room checks of the hills and the wing walls
        var roads = new List<(Vector3 P, float Half, int Piece, float S, bool Bore)>();
        foreach (var piece in Model.Pieces)
            for (int i = 0; i < piece.Count; i++)
            {
                float u = piece.U[i];
                if (!piece.HasGroundAtU(u)) continue;
                bool bore = piece.Data.Sections[SectionIndexAt(piece.Data, u)].Ceiling > 0;
                roads.Add((new Vector3(piece.X[i], piece.Y[i], piece.Z[i]), piece.Half[i], piece.PieceIndex, piece.S[i], bore));
            }
        foreach (var r in runs)
        {
            if (r.Natural) NaturalBore(r); else BuildBore(r);
            BuildMass(r, runs, roads);
            if (r.PortalA) { if (r.Natural) NaturalMouth(r, r.SA, true); else Portal(r, r.SA, true, roads); }
            if (r.PortalB) { if (r.Natural) NaturalMouth(r, r.SB, false); else Portal(r, r.SB, false, roads); }
        }
        foreach (var st in _mass)
        {
            var key = ((int)MathF.Floor(st.C.X / MassCell), (int)MathF.Floor(st.C.Z / MassCell));
            if (!_massGrid.TryGetValue(key, out var l)) _massGrid[key] = l = new();
            l.Add(st);
        }
        if (runs.Count > 0) Log.Info("rally", $"tunnels: {runs.Count} runs, {_mass.Count} hill stations, {_tunnelTrees.Count} firs on the hills, {TunnelMouths.Count} mouths");
    }

    /// <summary>Consecutive tunnel segments of a piece, each with its portals (a run that closes a loop has no portal at the seam).</summary>
    private static void CollectRuns(RallyTrackModel m, List<TunnelRun> runs)
    {
        int segs = m.IsOpen ? m.Count - 1 : m.Count;
        int start = -1; float c = 0; string lights = ""; string id = ""; string kind = "";
        bool Inside(int i, out RallySection sec)
        {
            float u1 = i + 1 < m.Count ? m.U[i + 1] : m.Data.Points.Length;
            float um = (m.U[i] + u1) * 0.5f;
            sec = m.Data.Sections[SectionIndexAt(m.Data, um)];
            float s0 = m.S[i], s1 = i + 1 < m.Count ? m.S[i + 1] : m.Length;
            return sec.Ceiling > 0 && m.HasGroundAtU(um) && s1 - s0 > 1e-3f;
        }
        for (int i = 0; i <= segs; i++)
        {
            RallySection? sec = null;
            if (i < segs && Inside(i, out var found)) sec = found;
            if (sec is not null)
            {
                if (start < 0) { start = i; c = sec.Ceiling; lights = sec.Lights; id = sec.Id; kind = BoreKind(sec.Trail); }
                c = Math.Max(c, sec.Ceiling);
                continue;
            }
            if (start < 0) continue;
            float sa = m.S[start], sb = i < m.Count ? m.S[i] : m.Length;
            bool closesLoop = !m.IsOpen && i >= segs;
            runs.Add(new TunnelRun(m, sa, sb, c, StyleOf(lights, id), true, !closesLoop, lights, kind));
            start = -1;
        }
    }

    private static float Wob(float s, float k) => 0.5f * MathF.Sin(s * 0.17f + k * 2.3f) + 0.3f * MathF.Sin(s * 0.41f + k * 1.1f) + 0.2f * MathF.Sin(s * 1.13f + k * 0.7f);
    private static float Hash(float a, float b) { float v = MathF.Sin(a * 12.9898f + b * 78.233f) * 43758.547f; return v - MathF.Floor(v); }

    // ------------------------------------------------------------------ the bore lining

    /// <summary>The vaulted bore of a run: profile (lateral fraction, height) with the wall split at 1.1 m for the wet base course.</summary>
    private static List<(float Lat, float Y)> BoreProfile(float c)
    {
        float wallTop = c * 0.5f;
        var prof = new List<(float, float)> { (-1f, 0f), (-1f, 1.1f), (-1f, wallTop) };
        const int arcN = 7;
        for (int k = 1; k <= arcN; k++) { float th = MathF.PI / 2 * k / arcN; prof.Add((-MathF.Cos(th), wallTop + (c - wallTop) * MathF.Sin(th))); }
        for (int k = arcN - 1; k >= 0; k--) { float th = MathF.PI / 2 * k / arcN; prof.Add((MathF.Cos(th), wallTop + (c - wallTop) * MathF.Sin(th))); }
        prof.Add((1f, 1.1f)); prof.Add((1f, 0f));
        return prof;
    }

    /// <summary>A point of the bore lining at arc length s, recessed by r metres outward along the profile normal.</summary>
    private Vector3 BorePoint(RallyTrackModel m, float s, float h, float c, (float Lat, float Y) p, float r)
    {
        float wallTop = c * 0.5f, rise = c - wallTop;
        float nl, ny;
        if (p.Y <= wallTop + 1e-3f) { nl = MathF.Sign(p.Lat); ny = 0; }
        else
        {
            // the half ellipse lat = cos(th), y = wallTop + rise sin(th); normal in metres ~ (cos/h, sin/rise)
            float ct = p.Lat, st = Math.Max(0f, (p.Y - wallTop) / rise);
            nl = ct / h; ny = st / rise;
            float n = MathF.Sqrt(nl * nl + ny * ny); nl /= n; ny /= n;
        }
        return P(m, s, p.Lat * h + nl * r) + Vector3.Up * (p.Y + ny * r);
    }

    private void BuildBore(TunnelRun r)
    {
        var m = r.M; var up = Vector3.Up; float c = r.C; var st = r.St;
        var prof = BoreProfile(c);
        float wallTop = c * 0.5f;
        bool rock = st.Lamp.B > 0.9f && st.Lamp.R < 0.8f || !st.Lamps;
        // breakpoints: flush mouths, then bays between dressed ribs
        var ribs = new List<float>();
        for (float s = r.SA + MouthFlush + RibPitch * 0.5f; s < r.SB - MouthFlush - 2f; s += RibPitch) ribs.Add(s);
        var cuts = new List<(float S0, float S1, bool Bay)>();
        float a = r.SA;
        void Span(float s0, float s1, bool bay) { if (s1 - s0 > 0.05f) cuts.Add((s0, s1, bay)); }
        Span(a, Math.Min(r.SB, r.SA + MouthFlush), false); a = Math.Min(r.SB, r.SA + MouthFlush);
        foreach (float rs in ribs) { Span(a, rs - RibWidth / 2, true); Span(rs - RibWidth / 2, rs + RibWidth / 2, false); a = rs + RibWidth / 2; }
        float endFlush = Math.Max(a, r.SB - MouthFlush);
        Span(a, endFlush, true); Span(endFlush, r.SB, false);
        var bayA = rock ? new Color("A3A7B5") : st.Wall.Lightened(0.32f);
        var bayB = rock ? new Color("969AA9") : st.WallB.Lightened(0.28f);
        var dressed = rock ? new Color("D4CFC4") : new Color("DCCBB0");
        var dressedB = rock ? new Color("C4BFB3") : new Color("CDB99B");
        int ribNo = 0;
        foreach (var (s0, s1, bay) in cuts)
        {
            float rec = bay ? Recess : 0f;
            int n = Math.Max(1, (int)MathF.Ceiling((s1 - s0) / (bay ? 1.6f : 2.2f)));
            var mesh = M(Layer.Mass, P(m, (s0 + s1) / 2, 0));
            for (int j = 0; j < n; j++)
            {
                float sa = s0 + (s1 - s0) * j / n, sb = s0 + (s1 - s0) * (j + 1) / n;
                float ha = m.PositionAt(sa, 0).Half, hb = m.PositionAt(sb, 0).Half;
                var axis = (P(m, sa, 0) + P(m, sb, 0)) / 2 + up * (wallTop * 0.7f);
                // wet streaks: some strips of the bays run darker and glossier from the vault down
                float streak = bay ? Math.Clamp(Hash(MathF.Floor(sa / 1.6f), r.SA) * 2.2f - 1.2f, 0f, 1f) : 0f;
                for (int k = 0; k + 1 < prof.Count; k++)
                {
                    var (pa, pb) = (prof[k], prof[k + 1]);
                    var q0a = BorePoint(m, sa, ha, c, pa, rec); var q0b = BorePoint(m, sa, ha, c, pb, rec);
                    var q1b = BorePoint(m, sb, hb, c, pb, rec); var q1a = BorePoint(m, sb, hb, c, pa, rec);
                    var mid4 = (q0a + q0b + q1a + q1b) / 4f;
                    Color col;
                    if (bay)
                    {
                        mesh.Surf = rock ? RallySurfaces.Rock : RallySurfaces.Cobbles;
                        col = ((j + k) % 3 == 0 ? bayB : bayA);
                        bool baseCourse = MathF.Max(pa.Y, pb.Y) <= 1.11f;
                        if (baseCourse) col = col.Darkened(0.3f) with { A = 0.42f };           // the damp foot of the wall
                        else if (streak > 0) col = col.Darkened(0.22f * streak) with { A = 1f - 0.5f * streak };
                        else col = col with { A = 1f };
                    }
                    else
                    {
                        // dressed voussoirs of a rib (and the flush lining behind each headwall): alternating stones
                        mesh.Surf = RallySurfaces.Cobbles;
                        col = ((k + ribNo) % 2 == 0 ? dressed : dressedB) with { A = 1f };
                        if (MathF.Max(pa.Y, pb.Y) <= 1.11f) col = col.Darkened(0.18f) with { A = 0.6f };
                    }
                    mesh.Quad(q0a, q0b, q1b, q1a, col, false, axis - mid4);
                }
            }
            // the steps between a bay and its ribs: the depth of the recess shows as a ring of stone faces
            if (bay)
            {
                mesh.Surf = RallySurfaces.Cobbles;
                foreach (var (ss, dir) in new[] { (s0, 1f), (s1, -1f) })
                {
                    float hh = m.PositionAt(ss, 0).Half;
                    var t = P(m, ss + 0.5f, 0) - P(m, ss - 0.5f, 0); t = new Vector3(t.X, 0, t.Z).Normalized();
                    for (int k = 0; k + 1 < prof.Count; k++)
                    {
                        var f0 = BorePoint(m, ss, hh, c, prof[k], 0); var f1 = BorePoint(m, ss, hh, c, prof[k + 1], 0);
                        var r0 = BorePoint(m, ss, hh, c, prof[k], Recess + 0.02f); var r1 = BorePoint(m, ss, hh, c, prof[k + 1], Recess + 0.02f);
                        mesh.Quad(f0, f1, r1, r0, dressedB.Darkened(0.12f) with { A = 1f }, false, t * dir);
                    }
                }
            }
            else ribNo++;
            mesh.Surf = 0;
        }
        // grated gutters along both walls (on the road edge, nothing stands up into the lane)
        {
            float step = 4f;
            for (float s = r.SA + 0.2f; s < r.SB - 0.2f; s += step)
            {
                float s2 = Math.Min(r.SB - 0.2f, s + step);
                var gm = M(Layer.Mass, P(m, s, 0));
                gm.Surf = RallySurfaces.Steel;
                foreach (int sd in new[] { -1, 1 })
                {
                    float h0 = m.PositionAt(s, 0).Half, h1 = m.PositionAt(s2, 0).Half;
                    var lift = up * 0.03f;
                    gm.Quad(P(m, s, sd * (h0 - 0.5f)) + lift, P(m, s2, sd * (h1 - 0.5f)) + lift, P(m, s2, sd * (h1 - 0.04f)) + lift, P(m, s, sd * (h0 - 0.04f)) + lift,
                        new Color("2E3138") with { A = 0.35f }, false, up);
                    // the kerb stone between the gutter and the lane
                    gm.Surf = RallySurfaces.Cobbles;
                    gm.Quad(P(m, s, sd * (h0 - 0.62f)) + up * 0.035f, P(m, s2, sd * (h1 - 0.62f)) + up * 0.035f, P(m, s2, sd * (h0 - 0.5f)) + up * 0.035f, P(m, s, sd * (h0 - 0.5f)) + up * 0.035f,
                        new Color("B9B2A6") with { A = 1f }, false, up);
                    gm.Surf = RallySurfaces.Steel;
                }
                gm.Surf = 0;
            }
        }
        // lanterns on the ribs (alternating walls) and a festoon of fir garland with a bow under every second rib
        int side = 1;
        for (int i = 0; i < ribs.Count; i++)
        {
            float sm = ribs[i]; float hm = m.PositionAt(sm, 0).Half;
            side = -side;
            var inL = (P(m, sm, 1) - P(m, sm, 0)); inL = new Vector3(inL.X, 0, inL.Z).Normalized();
            var warm = new Color("FFB35C");
            var lp = P(m, sm, side * (hm - 0.35f)) + up * (wallTop * 0.95f);
            if (RallyProps.HasArt("deco_lantern_wall"))
            {
                const float ls = 1.7f;
                var toRoad = -inL * side;
                var mount = P(m, sm, side * (hm - 0.05f)) + up * (wallTop * 0.95f + 0.55f);
                var lx = up.Cross(toRoad).Normalized();
                PutRaw("deco_lantern_wall", new Transform3D(new Basis(lx * ls, up * ls, toRoad * ls), mount));
            }
            else
            {
                var dm = M(Layer.Decor, lp);
                dm.Cyl(0.04f, 0.04f, 0.5f, lp + up * 0.25f, Mg.Ink, 4);
                M(Layer.Twinkle, lp).Sphere(0.3f, lp, warm, new Vector3(1, 1.25f, 1), 8);
                dm.Cyl(0.0f, 0.32f, 0.22f, lp + up * 0.42f, new Color("3A241E"), 8);
            }
            AddSite(lp - inL * side * 0.4f, st.Lamps ? warm : st.Lamp, 15f, 1.9f);
            if (i % 2 == 1) Garland(m, sm, hm, prof);
        }
    }

    private void Garland(RallyTrackModel m, float sm, float hm, List<(float Lat, float Y)> prof)
    {
        var up = Vector3.Up;
        // the arch part of the profile only (skip the two wall points at each end)
        int k0 = 3, k1 = prof.Count - 4;
        if (RallyProps.HasArt("deco_tunnel_garland"))
        {
            const float gs = 1.5f;
            for (int k = k0; k < k1; k++)
            {
                var pa = prof[k]; var pb = prof[k + 1];
                var a = P(m, sm, pa.Lat * (hm - 0.2f)) + up * (pa.Y - 0.25f); var b = P(m, sm, pb.Lat * (hm - 0.2f)) + up * (pb.Y - 0.25f);
                var d = b - a; float len = d.Length(); if (len < 0.01f) continue;
                var z = d / len; var x = up.Cross(z).Normalized(); var y = z.Cross(x);
                PutRaw("deco_tunnel_garland", new Transform3D(new Basis(x * gs, y * gs, z * len * 1.08f), (a + b) / 2));
            }
            var pl = m.PositionAt(sm, 0);
            var facing = -new Vector3(pl.Tx, 0, pl.Tz).Normalized();
            var bx = up.Cross(facing).Normalized();
            float crown = prof[prof.Count / 2].Y;
            PutRaw("deco_tunnel_bow", new Transform3D(new Basis(bx * 2.2f, up * 2.2f, facing * 2.2f), P(m, sm, 0) + up * (crown - 0.3f) - facing * 0.15f));
        }
        else
        {
            var wire = M(Layer.Decor, P(m, sm, 0)); var bulbs = M(Layer.Twinkle, P(m, sm, 0));
            for (int k = k0; k < k1; k++)
            {
                var pa = prof[k]; var pb = prof[k + 1];
                var a = P(m, sm, pa.Lat * (hm - 0.2f)) + up * (pa.Y - 0.18f); var b = P(m, sm, pb.Lat * (hm - 0.2f)) + up * (pb.Y - 0.18f);
                var d = b - a; float len = d.Length(); if (len < 0.01f) continue;
                var z = d / len; var x = z.Cross(up).Normalized(); var y = z.Cross(x);
                wire.Add(new BoxMesh { Size = new Vector3(0.34f, 0.3f, len * 1.06f) }, new Transform3D(new Basis(x, y, z), (a + b) / 2), k % 2 == 0 ? new Color("1F4D2B") : new Color("2A6A38"));
                Bulb(bulbs, (a + b) / 2 - up * 0.2f, 0.08f, Fairy[(k + (int)sm) % Fairy.Length]);
            }
        }
    }

    // ------------------------------------------------------------------ the hill

    /// <summary>Height of the hill's plateau over the road for a ceiling: level with the headwall's parapet (10.9 m over an 8 m bore).</summary>
    private static float HillTop(float c) => c * 1.36f;
    /// <summary>Half width of the headwall face (12 m over a 14 m bore, scaled with the bore).</summary>
    private static float WallHalf(float h) => h * 12f / 7f;

    private void BuildMass(TunnelRun r, List<TunnelRun> runs, List<(Vector3 P, float Half, int Piece, float S, bool Bore)> roads)
    {
        var m = r.M; var up = Vector3.Up; float c = r.C;
        // (a masonry run's hill starts inside the headwall; a natural mouth is the hill's own face, flush with the end of the bore)
        float inset = r.Natural ? 0.02f : 1.2f;
        float sA = r.SA + inset, sB = r.SB - inset;
        if (sB - sA < 1f) return;
        int n = Math.Max(2, (int)MathF.Ceiling((sB - sA) / 2.5f));
        float top = HillTop(c);
        // nearby road samples only
        var c0 = P(m, (sA + sB) / 2, 0); float reach = (sB - sA) / 2 + 90f;
        var near = new List<(Vector3 P, float Half, int Piece, float S, bool Bore)>();
        foreach (var q in roads) if (new Vector2(q.P.X - c0.X, q.P.Z - c0.Z).Length() < reach) near.Add(q);
        var stations = new List<MassStation>();
        const int Fixed = 5, Slope = 9;
        for (int j = 0; j <= n; j++)
        {
            float s = sA + (sB - sA) * j / n;
            var pl = m.PositionAt(s, 0);
            float h = pl.Half;
            var cen = new Vector3(pl.X, pl.Y, pl.Z);
            var tan = new Vector3(pl.Tx, 0, pl.Tz).Normalized();
            var right = new Vector3(-pl.Tz, 0, pl.Tx).Normalized();
            var stn = new MassStation { C = cen, T = tan, R = right, H = h, Ceil = c };
            for (int sd = -1; sd <= 1; sd += 2)
            {
                // probe outward: another tunnel bore close by is covered by the plateau, an open road stops the hill with a rock face
                float covered = 0f, clip = 999f;
                for (float d = h + 0.5f; d < h + 46f; d += 1f)
                {
                    var q = cen + right * (sd * d);
                    foreach (var o in near)
                    {
                        if (o.Piece == m.PieceIndex && MathF.Abs(o.S - s) < 34f) continue;
                        float dx = q.X - o.P.X, dz = q.Z - o.P.Z;
                        float dist = MathF.Sqrt(dx * dx + dz * dz);
                        if (MathF.Abs(o.P.Y - cen.Y) > top + 2f) continue;
                        if (o.Bore) { if (dist < o.Half + 1.5f) covered = Math.Max(covered, d); }
                        else if (dist < o.Half + 3.2f) { clip = Math.Min(clip, d - 1.2f); }
                    }
                    if (clip < 900f) break;
                }
                float plat = Math.Max(h + 4.5f, WallHalf(h) + 0.6f);
                if (covered > 0) plat = Math.Max(plat, covered + 4f);
                var ds = new List<float>(); var ys = new List<float>();
                // the hill rises over the headwalls: level with the parapet at the mouths, a rounded hump further in
                float mound = Math.Min(1f, Math.Min(s - sA, sB - s) / 11f);
                mound = mound * mound * (3f - 2f * mound) * c * (0.85f + 0.2f * Wob(s * 0.21f, sd * 2f + 0.5f));
                float tp = top + mound;
                float w0 = Wob(s, sd * 3f) * 0.25f;
                ds.Add(0); ys.Add(tp + 0.5f + w0);
                ds.Add(h * 0.55f); ys.Add(tp + 0.42f + w0 * 0.8f);
                ds.Add(h * 1.05f); ys.Add(tp + 0.25f + Wob(s, sd * 5f) * 0.2f - mound * 0.06f);
                ds.Add(plat - 1.4f); ys.Add(tp + 0.05f + Wob(s, sd * 7f) * 0.25f - mound * 0.2f);
                ds.Add(plat); ys.Add(tp - 0.45f + Wob(s, sd * 9f) * 0.2f - mound * 0.3f);
                // the slope down to the ground: a band of rock cliff under the plateau's rim, then a snowy apron to the foot
                float yS = ys[^1] - 1.0f - 0.4f * MathF.Abs(Wob(s * 0.7f, sd * 4f)), dS = plat + 1.0f;
                float Ground(float d) => Terrain.Height(cen.X + right.X * sd * d, cen.Z + right.Z * sd * d) - cen.Y;
                float yCliff = yS - (yS - Ground(dS)) * (0.42f + 0.12f * Wob(s * 0.5f, sd * 6f));
                var path = new List<(float D, float Y)> { (dS, yS) };
                {
                    float yy = yS;
                    for (float d = dS + 0.6f; d < dS + 70f; d += 0.6f)
                    {
                        yy -= 0.6f * (yy > yCliff ? 1.5f : 0.5f);
                        path.Add((d, yy));
                        if (yy < Ground(d) - 0.6f) break;
                    }
                }
                float limit = Math.Max(clip, h + 0.6f);
                for (int k = 0; k < Slope; k++)
                {
                    float f = (k + 1f) / Slope;
                    var (d, y) = path[Math.Min(path.Count - 1, (int)MathF.Round(f * (path.Count - 1)))];
                    if (k == 0) (d, y) = path[0];
                    d += Wob(s * 0.9f, sd * 13f + k) * 0.9f * f;
                    y += Wob(s * 1.3f, sd * 11f + k) * 0.35f * (1f - f * 0.5f);
                    if (k == Slope - 1) { d = Math.Min(d + 1.2f, limit); y = Math.Min(Ground(d), y) - 1.4f; }
                    d = Math.Max(d, ds[^1] + 0.3f);
                    y = Math.Min(y, ys[^1] - 0.12f);           // always falling outward
                    ds.Add(d); ys.Add(y);
                }
                // a hill cut back by a neighbouring road: everything past the clip line drops as a rock face
                for (int k = 1; k < ds.Count; k++) if (ds[k] > clip) { ds[k] = Math.Max(clip, ds[k - 1] + 0.05f); if (k == ds.Count - 1) ys[k] = Ground(ds[k]) - 1.4f; }
                if (sd > 0) { stn.Dr = ds.ToArray(); stn.Yr = ys.ToArray(); } else { stn.Dl = ds.ToArray(); stn.Yl = ys.ToArray(); }
                stn.Reach = Math.Max(stn.Reach, ds[^1]);
            }
            stations.Add(stn);
        }
        _mass.AddRange(stations);
        // the surface: quads between stations; snow where the face is flat enough to hold it, rock where it is steep
        var snowA = new Color("EEF3FC"); var snowB = new Color("E3EBF8");
        var rockA = new Color("B3B6C2"); var rockB = new Color("A4A8B6");
        Vector3 Pt(MassStation stn, int sd, int k) { var dd = sd > 0 ? stn.Dr : stn.Dl; var yy = sd > 0 ? stn.Yr : stn.Yl; return stn.C + stn.R * (sd * dd[k]) + Vector3.Up * yy[k]; }
        for (int j = 0; j + 1 < stations.Count; j++)
        {
            var a = stations[j]; var b = stations[j + 1];
            var mesh = M(Layer.Mass, (a.C + b.C) / 2);
            for (int sd = -1; sd <= 1; sd += 2)
            {
                int cnt = Math.Min((sd > 0 ? a.Dr : a.Dl).Length, (sd > 0 ? b.Dr : b.Dl).Length);
                bool prevSnow = true;
                for (int k = 0; k + 1 < cnt; k++)
                {
                    var p0 = Pt(a, sd, k); var p1 = Pt(a, sd, k + 1); var p2 = Pt(b, sd, k + 1); var p3 = Pt(b, sd, k);
                    var nrm = (p1 - p0).Cross(p3 - p0); var hint = a.R * sd + up * 0.9f;
                    if (nrm.Dot(hint) < 0) nrm = -nrm;
                    nrm = nrm.Normalized();
                    // the last quad dives under the ground: it keeps the look of the one above it
                    // (once the snowy apron under the cliff band has begun it stays snow down to the foot)
                    bool snow = k == cnt - 2 ? prevSnow : nrm.Y > 0.8f || k < 3 || (k > Fixed + 1 && prevSnow && nrm.Y > 0.55f);
                    prevSnow = snow;
                    mesh.Surf = snow ? RallySurfaces.Snow : RallySurfaces.Rock;
                    var col = snow ? (((j + k) % 2 == 0 ? snowA : snowB) with { A = 1f }) : (((j / 2 + k) % 2 == 0 ? rockA : rockB).Darkened(0.05f * (k % 3)) with { A = 1f });
                    mesh.Quad(p0, p1, p2, p3, col, false, hint);
                }
            }
            mesh.Surf = 0;
        }
        // the ends of the hill beside and above the headwalls: rock-cut faces down to the ground
        foreach (var (stn, outDir, portal, sEnd) in new[] { (stations[0], -stations[0].T, r.PortalA, r.SA), (stations[^1], stations[^1].T, r.PortalB, r.SB) })
        {
            var mesh = M(Layer.Mass, stn.C);
            mesh.Surf = RallySurfaces.Rock;
            float wallTopY = c * 11.45f / 8f;              // top of the headwall's coping
            bool nat = portal && r.Natural;
            float wh = nat ? stn.H + 0.5f : WallHalf(stn.H);
            float ArchY(float d) => d >= stn.H ? 0f : c * 0.5f + c * 0.5f * MathF.Sqrt(Math.Max(0f, 1f - d * d / (stn.H * stn.H)));
            bool ice = r.Kind == "ice";
            // how far out the natural mouth's rock face reaches before the end of the hill slopes out over the ground (the skirt)
            float natBound = ice ? IceBase(stn.H) + 0.5f : stn.H + 0.5f;
            for (int sd = -1; sd <= 1; sd += 2)
            {
                var dd = sd > 0 ? stn.Dr : stn.Dl; var yy = sd > 0 ? stn.Yr : stn.Yl;
                for (int k = 0; k + 1 < dd.Length; k++)
                {
                    var p0 = Pt(stn, sd, k); var p1 = Pt(stn, sd, k + 1);
                    if (nat && dd[k] < natBound)
                    {
                        // a natural mouth: the face of the hill comes down to the arch of the bore, or (over the creek) to the jagged outline
                        // of the frozen fall that grows out of the rock around it (see IceMouth)
                        int sub = ice ? 12 : 6;
                        for (int u = 0; u < sub; u++)
                        {
                            float fa = (float)u / sub, fb = (u + 1f) / sub;
                            float da = dd[k] + (dd[k + 1] - dd[k]) * fa, db = dd[k] + (dd[k + 1] - dd[k]) * fb;
                            float ya = yy[k] + (yy[k + 1] - yy[k]) * fa, yb = yy[k] + (yy[k + 1] - yy[k]) * fb;
                            var ta = stn.C + stn.R * (sd * da); var tb = stn.C + stn.R * (sd * db);
                            float Low(float d, Vector3 t)
                            {
                                if (ice) { float it = IceTop(d, sd, sEnd, stn.H, c); if (it >= 0f) return it; }
                                else if (d < stn.H) return ArchY(d);
                                return Math.Min(0f, Terrain.Height(t.X, t.Z) - stn.C.Y - 1.5f);
                            }
                            float la = Low(da, ta), lb = Low(db, tb);
                            if (ya <= la && yb <= lb) continue;
                            mesh.Surf = RallySurfaces.Rock;
                            var ncol = ((u + k) % 2 == 0 ? new Color("9C968C") : new Color("8F897F")) with { A = 1f };
                            // the face bellies out irregularly between its top and its foot (flat again where the skirt takes over)
                            float Bump(float d) => (0.35f + 0.4f * (0.5f + 0.5f * MathF.Sin(d * 1.3f + sEnd * 0.7f + sd)) + 0.2f * MathF.Sin(d * 3.9f + sEnd))
                                * Math.Clamp((natBound - d) / 2.5f, 0f, 1f);
                            float lA = Math.Min(la, ya), lB = Math.Min(lb, yb);
                            // past the rock face's reach the foot already slopes out, like the skirt beyond (no step at the seam)
                            float skA = da > natBound ? Math.Min((ya - lA) * 0.9f, (da - natBound) * 0.7f) : 0f;
                            float skB = db > natBound ? Math.Min((yb - lB) * 0.9f, (db - natBound) * 0.7f) : 0f;
                            var midA = ta + up * ((ya + lA) * 0.5f) + outDir * (Bump(da) + skA * 0.5f); var midB = tb + up * ((yb + lB) * 0.5f) + outDir * (Bump(db) + skB * 0.5f);
                            mesh.Quad(ta + up * ya, tb + up * yb, midB, midA, ncol, false, outDir + up * 0.3f);
                            mesh.Quad(midA, midB, tb + up * lB + outDir * skB, ta + up * lA + outDir * skA, ncol.Darkened(0.05f) with { A = 1f }, false, outDir - up * 0.2f);
                        }
                        mesh.Surf = RallySurfaces.Rock;
                        continue;
                    }
                    float lowA, lowB;
                    if (portal && !nat && dd[k + 1] <= wh) { lowA = lowB = wallTopY - 0.3f; if (yy[k] < lowA && yy[k + 1] < lowB) continue; }
                    else
                    {
                        lowA = Terrain.Height(p0.X, p0.Z) - stn.C.Y - 1.5f; lowB = Terrain.Height(p1.X, p1.Z) - stn.C.Y - 1.5f;
                        if (portal && dd[k] < wh) lowA = Math.Min(lowA, 0f);
                    }
                    // beside the headwall the end of the hill slopes out over the ground (behind the wing walls' line, 35 degrees off the
                    // face) instead of standing as a sheer cut
                    float Skirt(int kk, float low)
                    {
                        if (!portal && dd[kk] < stn.H + 0.5f) return 0f;
                        float lat = nat ? dd[kk] - natBound : portal ? dd[kk] - wh : dd[kk] - stn.H - 0.5f;
                        if (lat <= 0f) return 0f;
                        float len = Math.Min((yy[kk] - low) * 0.9f, lat * 0.7f);
                        // never over a road in front of the hill
                        var foot = stn.C + stn.R * (sd * dd[kk]);
                        for (float t = 1f; t <= len; t += 1f)
                        {
                            var q = foot + outDir * t;
                            foreach (var o in roads)
                            {
                                if (o.Bore) continue;
                                float dx = q.X - o.P.X, dz = q.Z - o.P.Z;
                                if (dx * dx + dz * dz < (o.Half + 1.6f) * (o.Half + 1.6f) && MathF.Abs(o.P.Y - stn.C.Y) < 14f) return Math.Max(0f, t - 1.6f);
                            }
                        }
                        return Math.Max(0f, len);
                    }
                    var b0 = stn.C + stn.R * (sd * dd[k]) + up * Math.Min(lowA, yy[k]);
                    var b1 = stn.C + stn.R * (sd * dd[k + 1]) + up * Math.Min(lowB, yy[k + 1]);
                    if (!(portal && !nat && dd[k + 1] <= wh))
                    {
                        float la = Skirt(k, lowA), lb = Skirt(k + 1, lowB);
                        b0 += outDir * la; b1 += outDir * lb;
                        b0.Y = Math.Min(b0.Y, Terrain.Height(b0.X, b0.Z) - 1.2f); b1.Y = Math.Min(b1.Y, Terrain.Height(b1.X, b1.Z) - 1.2f);                    }
                    var col = ((k % 2 == 0) ? new Color("A7AAB7") : new Color("9DA1AF")) with { A = 1f };
                    mesh.Quad(p0, p1, b1, b0, col, false, outDir);
                }
            }
            mesh.Surf = 0;
        }
        // firs on the plateau and the slopes, a few snow rocks on the ledges (planted after the rail cameras, see PlantTunnelTrees)
        string[] firs = ["deco_fir_large", "wk_fir_large_b", "deco_fir_medium", "wk_fir_medium_b", "wk_fir_medium_c", "deco_fir_small", "wk_fir_large_c"];
        for (int j = 1; j + 1 < stations.Count; j++)
        {
            var stn = stations[j];
            for (int sd = -1; sd <= 1; sd += 2)
            {
                float hsh = Hash(stn.C.X * 0.37f + sd, stn.C.Z * 0.29f);
                if (hsh < 0.42f) continue;
                var dd = sd > 0 ? stn.Dr : stn.Dl; var yy = sd > 0 ? stn.Yr : stn.Yl;
                // a point between the crown and the foot (mostly on the plateau)
                float f = Hash(stn.C.Z, stn.C.X + sd * 3f);
                int k = f < 0.55f ? 1 + (int)(f / 0.55f * 3f) : 4 + (int)((f - 0.55f) / 0.45f * Math.Max(1, dd.Length - 7));
                k = Math.Clamp(k, 1, dd.Length - 3);
                float t = Hash(stn.C.X, stn.C.Z * 1.7f);
                float d = dd[k] + (dd[k + 1] - dd[k]) * t, y = yy[k] + (yy[k + 1] - yy[k]) * t;
                var pos = stn.C + stn.R * (sd * d) + up * (y - 0.15f);
                string prop = firs[(int)(hsh * 97) % firs.Length];
                _tunnelTrees.Add((prop, pos, hsh * 40f, 0.85f + 0.45f * Hash(d, y)));
                if (k > 5 && Hash(y, d) > 0.6f) _tunnelTrees.Add(("deco_snow_rock", pos + stn.T * 1.6f, hsh * 13f, 1.1f));
            }
        }
    }

    /// <summary>Plants the firs and rocks of the tunnel hills (after the rail cameras exist, so none stands in a rail camera's view).</summary>
    private void PlantTunnelTrees()
    {
        foreach (var (prop, pos, yaw, scale) in _tunnelTrees)
            if (RallyProps.HasArt(prop) || prop.StartsWith("deco_")) Put(prop, pos, yaw, scale);
        _tunnelTrees.Clear();
    }

    /// <summary>Lowest height a camera may take at <paramref name="p"/>: the hill surface plus a margin when the point lies inside a tunnel hill
    /// (outside the bore), else negative infinity.</summary>
    public float MassFloor(Vector3 p, float margin = 1.6f)
    {
        if (_mass.Count == 0) return float.NegativeInfinity;
        int cx = (int)MathF.Floor(p.X / MassCell), cz = (int)MathF.Floor(p.Z / MassCell);
        float best = float.NegativeInfinity;
        for (int gx = -2; gx <= 2; gx++)
            for (int gz = -2; gz <= 2; gz++)
            {
                if (!_massGrid.TryGetValue((cx + gx, cz + gz), out var l)) continue;
                foreach (var st in l)
                {
                    var rel = p - st.C;
                    float along = rel.X * st.T.X + rel.Z * st.T.Z;
                    if (MathF.Abs(along) > 1.6f) continue;
                    float lat = rel.X * st.R.X + rel.Z * st.R.Z;
                    float y = rel.Y;
                    if (MathF.Abs(lat) < st.H - 0.2f && y < st.Ceil - 0.3f && y > -2f) return float.NegativeInfinity;     // inside the bore: fine
                    var dd = lat >= 0 ? st.Dr : st.Dl; var yy = lat >= 0 ? st.Yr : st.Yl;
                    float a = MathF.Abs(lat);
                    if (dd.Length == 0 || a > dd[^1]) continue;
                    float top = yy[0];
                    for (int k = 0; k + 1 < dd.Length; k++)
                        if (a >= dd[k] && a <= dd[k + 1]) { float t = (a - dd[k]) / Math.Max(1e-3f, dd[k + 1] - dd[k]); top = yy[k] + (yy[k + 1] - yy[k]) * t; break; }
                    if (y < top + margin) best = Math.Max(best, st.C.Y + top + margin);
                }
            }
        return best;
    }

    /// <summary>True when a prop standing at (x, z) with its foot at yBase would be inside a tunnel hill or its headwalls (dressing keeps out).</summary>
    internal bool InTunnelHill(float x, float z, float yBase)
    {
        if (_mass.Count == 0) return false;
        var p = new Vector3(x, yBase, z);
        int cx = (int)MathF.Floor(x / MassCell), cz = (int)MathF.Floor(z / MassCell);
        for (int gx = -2; gx <= 2; gx++)
            for (int gz = -2; gz <= 2; gz++)
            {
                if (!_massGrid.TryGetValue((cx + gx, cz + gz), out var l)) continue;
                foreach (var st in l)
                {
                    var rel = p - st.C;
                    if (MathF.Abs(rel.X * st.T.X + rel.Z * st.T.Z) > 3.5f) continue;
                    float lat = MathF.Abs(rel.X * st.R.X + rel.Z * st.R.Z);
                    var dd = rel.X * st.R.X + rel.Z * st.R.Z >= 0 ? st.Dr : st.Dl;
                    if (dd.Length > 0 && lat < dd[^1] - 0.5f && rel.Y > -6f && rel.Y < st.Ceil * 2f) return true;
                }
            }
        foreach (var (pos, o, h, c) in TunnelMouths)
        {
            var rel = p - pos;
            float fwd = rel.X * o.X + rel.Z * o.Z, lat = MathF.Abs(rel.X * -o.Z + rel.Z * o.X);
            if (fwd > -3f && fwd < 8.5f && lat < WallHalf(h) + 8.5f && lat > h - 0.5f && MathF.Abs(rel.Y) < c * 2f) return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ the portals

    /// <summary>Every tunnel mouth: road centre at the mouth, the unit direction out of the tunnel, the half width and the ceiling.</summary>
    public readonly List<(Vector3 Pos, Vector3 Out, float Half, float Ceil)> TunnelMouths = new();

    /// <summary>The masonry headwall at a mouth (scaled to the bore: X by half / 7, Y by ceiling / 8), a foundation where the ground falls away,
    /// two wing walls flaring 35 degrees into the hillside (only where no road needs the room) and the light of the coach lanterns.</summary>
    private void Portal(TunnelRun r, float s, bool entry, List<(Vector3 P, float Half, int Piece, float S, bool Bore)> roads)
    {
        var m = r.M; var up = Vector3.Up;
        var pl = m.PositionAt(s, 0);
        var outDir = new Vector3(pl.Tx, 0, pl.Tz).Normalized() * (entry ? -1 : 1);
        var centre = new Vector3(pl.X, pl.Y, pl.Z);
        float half = pl.Half, c = r.C;
        TunnelMouths.Add((centre, outDir, half, c));
        bool warm = r.Lights == "warm";
        string wall = warm ? "wk_tunnel_headwall_brick" : "wk_tunnel_headwall";
        string wing = warm ? "wk_tunnel_wing_brick" : "wk_tunnel_wing";
        float sx = half / 7f, sy = c / 8f;
        var lat = up.Cross(outDir).Normalized();
        if (RallyProps.HasArt(wall))
        {
            RallyProps.SemiTransparent(wall, 0.28f);
            PutRaw(wall, new Transform3D(new Basis(lat * sx, up * sy, outDir), centre));
        }
        else
        {
            // stand-in: a thick stone frame
            var mesh = M(Layer.Mass, centre); mesh.Surf = RallySurfaces.Cobbles;
            float yawDeg = Mathf.RadToDeg(Mathf.Atan2(-lat.Z, lat.X));
            foreach (int sd in new[] { -1, 1 }) mesh.Box(new Vector3(WallHalf(half) - half, c * 1.36f, 3f), centre + lat * sd * (half + WallHalf(half)) / 2 - outDir * 1f + up * c * 0.68f, new Color("B8B4AC"), new Vector3(0, yawDeg, 0));
            mesh.Box(new Vector3(WallHalf(half) * 2, c * 0.36f, 3f), centre - outDir * 1f + up * c * 1.18f, new Color("B8B4AC"), new Vector3(0, yawDeg, 0));
            mesh.Surf = 0;
        }
        // foundation under the headwall where the ground lies lower than the road
        {
            float wh = WallHalf(half) + 0.9f * sx;
            var fm = M(Layer.Mass, centre); fm.Surf = RallySurfaces.Cobbles;
            foreach (int sd in new[] { -1, 1 })
            {
                float g0 = Terrain.Height(centre.X + lat.X * sd * (half + 1f), centre.Z + lat.Z * sd * (half + 1f));
                float g1 = Terrain.Height(centre.X + lat.X * sd * wh, centre.Z + lat.Z * sd * wh);
                float low = Math.Min(g0, g1) - 1f;
                if (low > centre.Y - 0.4f) continue;
                var col = new Color("A9A39A") with { A = 1f };
                Vector3 Q(float l, float f, float y) => new(centre.X + lat.X * sd * l + outDir.X * f, y, centre.Z + lat.Z * sd * l + outDir.Z * f);
                float yTop = centre.Y + 0.02f;
                float l0 = half + 0.05f, l1 = wh, f0 = 1.05f, f1 = -2.6f;
                fm.Quad(Q(l0, f0, yTop), Q(l1, f0, yTop), Q(l1, f0, low), Q(l0, f0, low), col, false, outDir);
                fm.Quad(Q(l1, f0, yTop), Q(l1, f1, yTop), Q(l1, f1, low), Q(l1, f0, low), col, false, lat * sd);
                fm.Quad(Q(l0, f1, yTop), Q(l0, f0, yTop), Q(l0, f0, low), Q(l0, f1, low), col, false, -lat * sd);
            }
            fm.Surf = 0;
        }
        // wing walls: from the corners of the headwall, out and forward
        if (RallyProps.HasArt(wing))
        {
            RallyProps.SemiTransparent(wing, 0.28f);
            float ang = Mathf.DegToRad(35f);
            foreach (int sd in new[] { -1, 1 })
            {
                var dir = (lat * sd * MathF.Cos(ang) + outDir * MathF.Sin(ang)).Normalized();
                var origin = centre + lat * sd * (WallHalf(half) + 0.35f * sx) + outDir * 0.15f;
                float len = 8f;
                bool ok = true;
                for (float t = 0; t <= len + 1f && ok; t += 1f)
                {
                    var q = origin + dir * t;
                    foreach (var o in roads)
                    {
                        if (o.Piece == m.PieceIndex && MathF.Abs(o.S - s) < 4f) continue;
                        if (MathF.Abs(o.P.Y - centre.Y) > c * 1.5f) continue;
                        if (new Vector2(q.X - o.P.X, q.Z - o.P.Z).Length() < o.Half + 1.6f) { ok = false; break; }
                    }
                }
                if (!ok) continue;
                var x = dir; var y = up * sy; var z = x.Cross(up).Normalized();
                if (new Basis(x, y, z).Determinant() < 0) z = -z;
                PutRaw(wing, new Transform3D(new Basis(x, y, z), origin));
            }
        }
        // the coach lanterns either side of the arch
        foreach (int sd in new[] { -1, 1 })
            AddSite(centre + lat * sd * (half + 2.35f * sx) + outDir * 1.8f + up * (5.3f * sy), new Color("FFB35C"), 16f, 1.8f);
        AddSite(centre + outDir * 3f + up * (c - 1f), r.St.Lamp, 20f, 1.6f);
    }

    // ------------------------------------------------------------------ natural bores (unpaved shortcuts)

    /// <summary>The bore of an unpaved shortcut: a smooth glassy ice cave over a frozen creek, or a raw rock adit (rough, uneven walls) held up by
    /// timber sets every 3.6 m with a hanging lantern on every third set. No ribs, gutters, garlands or masonry.</summary>
    private void NaturalBore(TunnelRun r)
    {
        var m = r.M; var up = Vector3.Up; float c = r.C;
        bool ice = r.Kind == "ice";
        var prof = BoreProfile(c);
        float wallTop = c * 0.5f;
        const float step = 1.6f;
        int n = Math.Max(1, (int)MathF.Ceiling((r.SB - r.SA) / step));
        // the roughness of the rock (or the ripples of the ice), shared by neighbouring quads: zero at the road edge so the floor stays closed
        float Rough(int i, int k)
        {
            var p = prof[k];
            if (p.Y < 0.05f) return 0f;
            bool end = i == 0 || i == n;
            float h = Hash(i * 1.7f + r.SA, k * 3.1f);
            return end ? 0.05f : ice ? 0.06f + 0.12f * h : 0.08f + 0.42f * h;
        }
        for (int i = 0; i < n; i++)
        {
            float sa = r.SA + (r.SB - r.SA) * i / n, sb = r.SA + (r.SB - r.SA) * (i + 1) / n;
            float ha = m.PositionAt(sa, 0).Half, hb = m.PositionAt(sb, 0).Half;
            var mesh = M(Layer.Mass, P(m, (sa + sb) / 2, 0));
            mesh.Surf = ice ? RallySurfaces.Ice : RallySurfaces.Rock;
            var axis = (P(m, sa, 0) + P(m, sb, 0)) / 2 + up * (wallTop * 0.7f);
            for (int k = 0; k + 1 < prof.Count; k++)
            {
                var q0a = BorePoint(m, sa, ha, c, prof[k], Rough(i, k)); var q0b = BorePoint(m, sa, ha, c, prof[k + 1], Rough(i, k + 1));
                var q1b = BorePoint(m, sb, hb, c, prof[k + 1], Rough(i + 1, k + 1)); var q1a = BorePoint(m, sb, hb, c, prof[k], Rough(i + 1, k));
                var mid4 = (q0a + q0b + q1a + q1b) / 4f;
                bool alt = (i + k) % 2 == 0;
                Color col = ice ? (alt ? new Color("A9D8F2") : new Color("BFE4F8")).Lightened(k >= 3 ? 0.15f : 0f) with { A = 0.25f }
                    : (alt ? new Color("9C9488") : new Color("8D867C")).Darkened(MathF.Max(prof[k].Y, prof[k + 1].Y) <= 1.11f ? 0.18f : 0f) with { A = 1f };
                mesh.Quad(q0a, q0b, q1b, q1a, col, false, axis - mid4);
            }
            mesh.Surf = 0;
        }
        if (ice)
        {
            // icicles hanging from the vault and a cold glow through the ice
            var drip = M(Layer.Decor, P(m, (r.SA + r.SB) / 2, 0));
            drip.Surf = RallySurfaces.Ice;
            for (float s = r.SA + 1.5f; s < r.SB - 1f; s += 2.3f)
            {
                float hm = m.PositionAt(s, 0).Half;
                float lat = (Hash(s, r.SA) * 1.4f - 0.7f);
                float y = wallTop + (c - wallTop) * MathF.Sqrt(Math.Max(0f, 1f - lat * lat)) - 0.05f;
                float len = 0.5f + 0.9f * Hash(r.SA, s);
                var top = P(m, s, lat * hm) + up * y;
                drip.Cyl(0.13f, 0.0f, len, top - up * (len / 2), new Color("D8F0FF") with { A = 0.25f }, 6);
            }
            drip.Surf = 0;
            for (float s = r.SA + 6f; s < r.SB - 3f; s += 12f) AddSite(P(m, s, 0) + up * (c * 0.6f), new Color("8FD4FF"), 13f, 1.1f);
            return;
        }
        // timber sets every 3.6 m: two props against the walls and a cap beam under the crown, like an old woodcutters' adit
        int set = 0;
        for (float s = r.SA + 2.4f; s < r.SB - 1.6f; s += 3.6f, set++)
        {
            float hm = m.PositionAt(s, 0).Half;
            var pl = m.PositionAt(s, 0);
            float yawT = Mathf.RadToDeg(MathF.Atan2(pl.Tx, pl.Tz));
            var wood = M(Layer.Decor, P(m, s, 0));
            wood.Surf = RallySurfaces.Planks;
            var timber = set % 3 == 0 ? new Color("6E5038") : new Color("7C5B40");
            float postH = c * 0.82f;
            foreach (int sd in new[] { -1, 1 })
            {
                var foot = P(m, s, sd * (hm - 0.35f));
                wood.Box(new Vector3(0.34f, postH, 0.34f), foot + up * (postH / 2), timber, new Vector3(0, yawT, 0));
            }
            var capL = P(m, s, -(hm - 0.1f)) + up * postH; var capR = P(m, s, hm - 0.1f) + up * postH;
            var capMid = (capL + capR) / 2 + up * 0.17f;
            wood.Box(new Vector3((capR - capL).Length() + 0.3f, 0.36f, 0.4f), capMid, timber.Darkened(0.08f), new Vector3(0, yawT, 0));
            wood.Surf = 0;
            if (set % 3 == 1)
            {
                var lp = capMid - up * 0.75f;
                M(Layer.Decor, lp).Cyl(0.02f, 0.02f, 0.55f, lp + up * 0.42f, Mg.Ink, 4);
                M(Layer.Twinkle, lp).Sphere(0.22f, lp, new Color("FFB35C"), new Vector3(1, 1.3f, 1), 8);
                AddSite(lp, new Color("FFB35C"), 11f, 1.3f);
            }
        }
    }

    /// <summary>The mouth of a natural bore: the hill's own rock (or ice) face closes down to the arch (see <see cref="BuildMass"/>); an adit gets the
    /// timber portal, an ice cave a fringe of icicles.</summary>
    private void NaturalMouth(TunnelRun r, float s, bool entry)
    {
        var m = r.M; var up = Vector3.Up;
        var pl = m.PositionAt(s, 0);
        var outDir = new Vector3(pl.Tx, 0, pl.Tz).Normalized() * (entry ? -1 : 1);
        var centre = new Vector3(pl.X, pl.Y, pl.Z);
        float half = pl.Half, c = r.C;
        TunnelMouths.Add((centre, outDir, half, c));
        if (r.Kind == "adit") { TimberPortal(m, s, half, c, entry); return; }
        IceMouth(m, s, outDir, c);
        AddSite(centre + outDir * 2.5f + up * (c - 1.2f), new Color("9EDCFF"), 14f, 1.2f);
    }

    /// <summary>Half width of the frozen fall around an ice-cave mouth at the ground (it spreads like a skirt below the springing).</summary>
    private static float IceBase(float h) => h + 3.2f;

    /// <summary>The top of the frozen fall around an ice-cave mouth at lateral distance d on side sd: a rounded, wavy arch about 1.6 m over the bore's
    /// crown, spreading to <see cref="IceBase"/> at the ground; negative past its foot. The hill's rock face comes down to this line.</summary>
    private static float IceTop(float d, int sd, float seed, float h, float c)
    {
        float w0 = h + 1.8f, wb = IceBase(h);
        if (d >= wb) return -1f;
        float ph = sd * 1.7f * Math.Min(1f, d / 2f);              // both sides agree at the crown
        float jag = 0.45f * MathF.Sin(d * 2.1f + seed * 0.37f + ph) + 0.3f * MathF.Sin(d * 5.3f + seed * 0.91f + ph * 0.6f) + 0.15f * MathF.Sin(d * 11.7f + seed + ph);
        float y;
        if (d <= w0) y = c * 0.5f + (c * 0.5f + 1.6f) * MathF.Sqrt(Math.Max(0f, 1f - d * d / (w0 * w0))) + jag;
        else y = (c * 0.5f + jag) * MathF.Pow(1f - (d - w0) / (wb - w0), 0.7f);
        float inner = d < h ? c * 0.5f + c * 0.5f * MathF.Sqrt(Math.Max(0f, 1f - d * d / (h * h))) : 0f;
        return Math.Max(y, d < h ? inner + 0.7f : 0.05f);
    }

    /// <summary>The frozen fall around an ice-cave mouth: a thick ring of ice between the bore's arch and the jagged outline in the rock (IceTop), bulging
    /// out up to ~1.7 m like an overhanging curtain and spreading over the ground at its foot, snow drifted along its top with an overhanging lip,
    /// a curtain of icicles under the arch and along the bulge, snowy rocks at its feet.</summary>
    private void IceMouth(RallyTrackModel m, float s, Vector3 outDir, float c)
    {
        var up = Vector3.Up;
        var pl = m.PositionAt(s, 0);
        var centre = new Vector3(pl.X, pl.Y, pl.Z);
        var right = new Vector3(-pl.Tz, 0, pl.Tx).Normalized();
        float h = pl.Half, w0 = h + 1.8f, wb = IceBase(h);
        var ice = M(Layer.Mass, centre); var drip = M(Layer.Decor, centre);
        Vector3 Q(int sd, float d, float y, float f) => centre + right * (sd * d) + up * y + outDir * f;
        float Inner(float d) => d < h ? c * 0.5f + c * 0.5f * MathF.Sqrt(Math.Max(0f, 1f - d * d / (h * h))) : -0.3f;
        float Bulge(float d, int sd) => (0.5f + 1.2f * (1f - d / wb)) * (0.85f + 0.3f * (0.5f + 0.5f * MathF.Sin(d * 3.7f + s * 0.53f + sd * Math.Min(1f, d / 2f))));
        var iceA = new Color("B4DDF4") with { A = 0.25f }; var iceB = new Color("A3D2EE") with { A = 0.25f }; var iceIn = new Color("8FC4E6") with { A = 0.3f };
        var snow = new Color("F1F6FF") with { A = 1f };
        for (int sd = -1; sd <= 1; sd += 2)
        {
            int i = 0;
            for (float da = 0f; da < wb - 0.02f; da += 0.45f, i++)
            {
                float db = Math.Min(wb - 0.01f, da + 0.45f);
                float ta = IceTop(da, sd, s, h, c), tb = IceTop(db, sd, s, h, c);
                float ia = Inner(da), ib = Inner(db), ba = Bulge(da, sd), bb = Bulge(db, sd);
                var oA = Q(sd, da, ta, 0f); var oB = Q(sd, db, tb, 0f);
                var mA = Q(sd, da, ia + (ta - ia) * 0.45f + 0.1f, ba); var mB = Q(sd, db, ib + (tb - ib) * 0.45f + 0.1f, bb);
                var nA = Q(sd, da, ia, ba * 0.75f); var nB = Q(sd, db, ib, bb * 0.75f);
                ice.Surf = RallySurfaces.Ice;
                ice.Quad(oA, oB, mB, mA, i % 2 == 0 ? iceA : iceB, false, outDir + up * 0.6f);
                ice.Quad(mA, mB, nB, nA, i % 2 == 0 ? iceB : iceA, false, outDir - up * 0.3f);
                if (da < h)
                {
                    // the soffit back into the bore
                    var aA = Q(sd, da, ia, -0.05f); var aB = Q(sd, db, ib, -0.05f);
                    var mid = (nA + nB + aA + aB) / 4f;
                    ice.Quad(nA, nB, aB, aA, iceIn, false, centre + up * (c * 0.45f) - mid);
                }
                // snow drifted along the top, with a lip over the bulge
                if (da < w0 * 0.85f)
                {
                    ice.Surf = RallySurfaces.Snow;
                    var sA = mA + up * 0.3f; var sB = mB + up * 0.3f;
                    ice.Quad(oA + up * 0.05f - outDir * 0.4f, oB + up * 0.05f - outDir * 0.4f, sB, sA, snow, false, up + outDir * 0.4f);
                    ice.Quad(sA, sB, mB + outDir * 0.22f - up * 0.12f, mA + outDir * 0.22f - up * 0.12f, snow, false, outDir + up * 0.2f);
                }
                // icicles: a curtain under the arch and longer ones down the bulge
                drip.Surf = RallySurfaces.Ice;
                if (da < h * 0.92f)
                {
                    float len = 0.4f + 0.9f * Hash(da * 3.1f + sd, s);
                    drip.Cyl(0.14f, 0f, len, nA - up * (len / 2), new Color("DDF2FF") with { A = 0.25f }, 6);
                }
                if (da < w0 && i % 2 == 0)
                {
                    float len = 0.6f + 1.4f * Hash(s, da * 2.3f + sd);
                    drip.Cyl(0.2f, 0f, len, mA + outDir * 0.1f - up * (len / 2), new Color("D2ECFF") with { A = 0.25f }, 6);
                }
            }
            _tunnelTrees.Add(("deco_snow_rock", Q(sd, wb + 0.7f, -0.2f, 0.9f), Hash(s, sd) * 40f, 1.1f));
        }
        ice.Surf = 0; drip.Surf = 0;
    }
}
