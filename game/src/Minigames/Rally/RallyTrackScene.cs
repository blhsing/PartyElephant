using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The 3D track of Jingle Rally, generated from the same <see cref="RallyTrackModel"/> the sim drives on (so the road, the verge, the
/// ramps and the gaps cannot disagree with the physics). Partial class files:
/// <list type="bullet">
/// <item>this file: the road, the verge and the slab under it, the pylons under raised roads, the start gantry, gates, item boxes;</item>
/// <item><c>RallyTrackExtras.cs</c>: shortcut roads, tunnels (roof, walls, ribs, lamps), portals;</item>
/// <item><c>RallyDressing.cs</c>: the <c>dressing[]</c> hints of the track data turned into instanced props along the road;</item>
/// <item><c>RallyLandmarks.cs</c>: giant Santa, the factory, the tree, the rocket sleigh, the lodge, the bakery;</item>
/// <item><c>RallyElementViews.cs</c>: the moving elements, driven by the sim's element clock;</item>
/// <item><c>RallyAtmosphere.cs</c>: sun, sky, fog, glow, snowfall and the small pool of real lights.</item>
/// </list>
/// Static geometry is merged into chunks of 112 m (a few hundred draws at most, only the chunks in view are drawn), props are
/// <see cref="MultiMeshInstance3D"/>s with visibility ranges. No guard rails: the edge of the road is a snowy verge, then a drop.
/// </summary>
public sealed partial class RallyTrackScene
{
    public Node3D Root { get; } = new() { Name = "Track" };
    public RallyTrackModel Model { get; }
    public RallyTerrain Terrain { get; }
    public float GroundY { get; }
    /// <summary>Start line centre, forward direction (unit, XZ), and the half width there.</summary>
    public Vector3 StartPos { get; private set; }
    public Vector3 StartDir { get; private set; }
    public float StartHalf { get; private set; }
    /// <summary>Centre and half size (XZ) of the circuit, for cameras and the minimap.</summary>
    public Vector2 Min { get; private set; }
    public Vector2 Max { get; private set; }
    public MultiMeshInstance3D? Boxes { get; private set; }
    public Vector3[] BoxPos { get; private set; } = [];
    public bool[] BoxRisky { get; private set; } = [];
    public bool Night { get; }
    public int Seed { get; }

    private readonly bool _night;
    private readonly int _players;

    internal enum Layer { Road, Decor, Glow, Twinkle, Mass }
    private const float ChunkSize = 112f;
    private readonly Dictionary<(Layer, int, int), MgMesh> _chunks = new();

    internal MgMesh M(Layer l, Vector3 p)
    {
        var key = (l, (int)MathF.Floor(p.X / ChunkSize), (int)MathF.Floor(p.Z / ChunkSize));
        if (!_chunks.TryGetValue(key, out var m)) _chunks[key] = m = new MgMesh();
        return m;
    }

    private static readonly Color RoadA = new("4A4E5C"), RoadB = new("545866"), LaneWhite = new("F2EEF7"), EdgeCream = new("EDE3D3");
    private static readonly Color SnowC = new("E4EEFA"), DeepC = new("C3D8F0"), IceA = new("8FD0FF"), IceB = new("A9DBFF"),
        IcingA = new("FF9CC0"), IcingB = new("FFB9D2"), BoostA = new("FFC93C"), BoostB = new("FFE48A");
    private static readonly Color DeckCream = new("F1E3C8"), DeckBrown = new("A9683A"), DeckUnder = new("6B4128"), Gingerbread = new("B8743F"), Icing = new("FFF7EA");

    public RallyTrackScene(RallyTrackModel model, bool night, int playerCount)
    {
        Model = model;
        _night = night; Night = night; _players = playerCount;
        Seed = model.Data.Id.Aggregate(17, (a, c) => a * 31 + c) & 0x7FFFFFFF;
        float minY = float.MaxValue;
        float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
        for (int i = 0; i < model.Count; i++)
        {
            minY = Math.Min(minY, model.Y[i]);
            x0 = Math.Min(x0, model.X[i] - model.Half[i]); x1 = Math.Max(x1, model.X[i] + model.Half[i]);
            z0 = Math.Min(z0, model.Z[i] - model.Half[i]); z1 = Math.Max(z1, model.Z[i] + model.Half[i]);
        }
        GroundY = minY - 0.18f;
        Min = new Vector2(x0, z0); Max = new Vector2(x1, z1);
        var sp = model.PositionAt(model.StartS, 0);
        StartPos = new Vector3(sp.X, sp.Y, sp.Z);
        StartDir = new Vector3(sp.Tx, 0, sp.Tz);
        StartHalf = sp.Half;

        double t0 = Log.Now;
        RallyOcclusion.Ensure();
        RallyTrackModel.LegacyUnclampedBank = Args.Has("rally-ground-old");
        Terrain = new RallyTerrain(model, Seed);
        double tA = Log.Now;
        foreach (var piece in model.Pieces) BuildPiece(piece);
        double tB = Log.Now;
        foreach (var piece in model.Pieces) BuildSupports(piece);
        double tC = Log.Now;
        BuildTerrainNode();
        double tD = Log.Now;
        BuildStartAndGates(playerCount);
        BuildItemBoxes();
        BuildExtras();
        double t1 = Log.Now;
        BuildLandmarks();
        BuildRails();
        PlantTunnelTrees();
        foreach (var (zc, zr) in _zones) { Occluders.Add((zc, zr, 14f)); HardOccluders.Add((zc, zr, 14f)); }
        double t2 = Log.Now;
        BuildDressing();
        double t3 = Log.Now;
        BuildElementViews();
        FinishChunks();
        Log.Info("rally", $"scene: terrain data {(tA - t0) * 1000:0} ms, roads {(tB - tA) * 1000:0}, supports {(tC - tB) * 1000:0}, terrain mesh {(tD - tC) * 1000:0}, gates+tunnels {(t1 - tD) * 1000:0}, landmarks {(t2 - t1) * 1000:0}, dressing {(t3 - t2) * 1000:0}, elements+chunks {(Log.Now - t3) * 1000:0} ms");
        Log.Info("rally", $"{SupportCount} bridge columns (raised road elsewhere sits on embankments)");
        Log.Info("rally", RallyProps.Report());
        AuditMaterials();
    }

    // ------------------------------------------------------------------ audit

    /// <summary>Number of mesh instances found without a material (or with a plain white default) by the last <see cref="AuditMaterials"/>.</summary>
    public int UnmaterialedCount { get; private set; }

    /// <summary>Walks the built scene and logs every mesh that would draw with Godot's default white material (no override, no surface material),
    /// and every plain white StandardMaterial3D without texture. The count must stay zero.</summary>
    public int AuditMaterials()
    {
        int bad = 0, total = 0;
        var seen = new HashSet<string>();
        void Flag(Node n, string why) { bad++; if (seen.Add(n.Name + why) && seen.Count <= 12) Log.Warn("rally", $"audit: {n.GetPath()} {why}"); }
        bool Plain(Material? m) => m is null || (m is StandardMaterial3D sm && sm.AlbedoTexture is null && !sm.VertexColorUseAsAlbedo && sm.AlbedoColor.R > 0.93f && sm.AlbedoColor.G > 0.93f && sm.AlbedoColor.B > 0.93f && !sm.EmissionEnabled);
        static string Chain(Node n) { var sb = n.Name.ToString(); for (var p = n.GetParent(); p is not null; p = p.GetParent()) sb = p.Name + "/" + sb; return sb; }
        void Walk(Node n)
        {
            if (n is MeshInstance3D mi && mi.Mesh is { } mesh)
            {
                total++;
                if (Args.Value("rally-hide") is { Length: > 0 } hide && Chain(mi).Contains(hide)) mi.Visible = false;
                if (Args.Has("rally-dump-big") && mesh.GetAabb() is var ab && (ab.Size.Y > 6f && ab.Size.Length() > 30f))
                    Log.Info("rally", $"big {Chain(mi)} aabb {ab} at {mi.Position} mat {mi.MaterialOverride?.ResourcePath ?? mesh.SurfaceGetMaterial(0)?.GetClass()}");
                if (mi.MaterialOverride is null)
                    for (int s = 0; s < mesh.GetSurfaceCount(); s++)
                        if (Plain(mesh.SurfaceGetMaterial(s))) { Flag(mi, $"surface {s} has no material"); break; }
                if (mi.MaterialOverride is not null && Plain(mi.MaterialOverride)) Flag(mi, $"override is plain white ({mi.Mesh?.GetClass()} {mesh.GetSurfaceCount()} surf)");
            }
            else if (n is MultiMeshInstance3D mm && mm.Multimesh?.Mesh is { } mmesh)
            {
                total++;
                if (mm.MaterialOverride is null)
                    for (int s = 0; s < mmesh.GetSurfaceCount(); s++)
                        if (Plain(mmesh.SurfaceGetMaterial(s))) { Flag(mm, $"multimesh surface {s} has no material"); break; }
            }
            foreach (var c in n.GetChildren()) Walk(c);
        }
        Walk(Root);
        if (Args.Has("rally-dump-big")) foreach (var c in Root.GetChildren()) Log.Info("rally", $"root child {c.Name} ({c.GetClass()}) children {c.GetChildCount()}");
        UnmaterialedCount = bad;
        Log.Info("rally", $"material audit: {total} mesh instances, {bad} without a proper material");
        return bad;
    }

    // ------------------------------------------------------------------ helpers

    private float UAtS(RallyTrackModel m, float s)
    {
        s = m.WrapS(s);
        int lo = 0, hi = m.Count - 1;
        while (hi - lo > 1) { int mid = (lo + hi) / 2; if (m.S[mid] <= s) lo = mid; else hi = mid; }
        float span = m.S[lo + 1] - m.S[lo];
        float t = span > 1e-6f ? (s - m.S[lo]) / span : 0;
        return m.U[lo] + (m.U[lo + 1] - m.U[lo]) * Math.Clamp(t, 0, 1);
    }

    private static RallySurface SurfaceAt(RallyTrack d, float u, float lat)
    {
        for (int i = d.SurfaceZones.Length - 1; i >= 0; i--)
        {
            var z = d.SurfaceZones[i];
            if (u >= z.U0 && u <= z.U1 && lat >= z.LatMin && lat <= z.LatMax) return z.Surface;
        }
        foreach (var sec in d.Sections) if (u >= sec.U0 && u < sec.U1) return sec.Surface;
        return RallySurface.Road;
    }

    private static int SectionIndexAt(RallyTrack d, float u)
    {
        for (int i = 0; i < d.Sections.Length; i++) if (u >= d.Sections[i].U0 && u < d.Sections[i].U1) return i;
        return d.Sections.Length - 1;
    }

    /// <summary>Colour of a road surface; alpha is the roughness code of <c>rally_world</c> (1 matt, low = glossy).</summary>
    private static Color Surf(RallySurface s, int k, float s0) => s switch
    {
        RallySurface.Snow => SnowC with { A = 0.95f },
        RallySurface.DeepSnow => DeepC with { A = 1f },
        RallySurface.Ice => ((k / 2) % 2 == 0 ? IceA : IceB) with { A = 0.18f },
        RallySurface.Icing => (((int)(s0 / 5)) % 2 == 0 ? IcingA : IcingB) with { A = 0.35f },
        RallySurface.Boost => (((int)(s0 / 3)) % 2 == 0 ? BoostA : BoostB) with { A = 0.3f },
        RallySurface.Mud => MudC with { A = 1f },
        RallySurface.Slush => SlushC with { A = 0.55f },
        RallySurface.Oil => (k % 2 == 0 ? OilA : OilB) with { A = 0.08f },
        RallySurface.Jelly => (k % 2 == 0 ? JellyA : JellyB) with { A = 0.22f },
        _ => ((k % 2 == 0) ? RoadA : RoadB) with { A = 0.78f },
    };

    private static Vector3 P(RallyTrackModel m, float s, float d)
    {
        var p = m.PositionAt(s, d);
        return new Vector3(p.X, p.Y, p.Z);
    }

    private static Color Verge(string ground, int k) => ground switch
    {
        "grass" => k % 2 == 0 ? new Color("C9D9C0") : new Color("BFD1B6"),
        "frozen" => new Color("BFE3FA") with { A = 0.25f },
        "rock" => k % 2 == 0 ? new Color("B8BDCB") : new Color("AEB4C4"),
        _ => k % 2 == 0 ? new Color("F2F7FF") : new Color("E9F1FC"),
    };

    // ------------------------------------------------------------------ the road, the verge and the slab under them

    /// <summary>Road ribbon, verge strips, cornice and underside for one road piece (the main loop or a shortcut).</summary>
    private void BuildPiece(RallyTrackModel m)
    {
        var up = Vector3.Up;
        bool main = m.Parent is null;
        float bias = main ? 0f : 0.035f;
        int segs = m.IsOpen ? m.Count - 1 : m.Count;
        float[] b = main ? [-1f, -0.94f, -0.8f, -0.5f, -0.03f, 0.03f, 0.5f, 0.8f, 0.94f, 1f] : [-1f, -0.92f, -0.03f, 0.03f, 0.92f, 1f];
        float slab = 1.15f;
        bool GroundSeg(int idx)
        {
            idx = ((idx % segs) + segs) % segs;
            float uu1 = idx + 1 < m.Count ? m.U[idx + 1] : m.Data.Points.Length;
            return m.HasGroundAtU((m.U[idx] + uu1) * 0.5f);
        }
        bool prevGround = m.IsOpen || GroundSeg(segs - 1);
        for (int i = 0; i < segs; i++)
        {
            float s0 = m.S[i], s1 = i + 1 < m.Count ? m.S[i + 1] : m.Length;
            float u1 = i + 1 < m.Count ? m.U[i + 1] : m.Data.Points.Length;
            if (s1 - s0 < 1e-3f) continue;
            float um = (m.U[i] + u1) * 0.5f;
            bool ground = m.HasGroundAtU(um);
            if (!ground) { prevGround = false; continue; }
            bool lastOfRun = i + 1 < segs ? !GroundSeg(i + 1) : (!m.IsOpen && !GroundSeg(0));
            int secIx = SectionIndexAt(m.Data, um);
            var sec = m.Data.Sections[secIx];
            var pl0 = m.PositionAt(s0, 0); var pl1 = m.PositionAt(s1, 0);
            float h0 = pl0.Half, h1 = pl1.Half;
            var mesh = M(Layer.Road, P(m, (s0 + s1) / 2, 0));

            // lateral cells of the road
            for (int j = 0; j < b.Length - 1; j++)
            {
                float l0 = b[j], l1 = b[j + 1], lm = (l0 + l1) / 2;
                var surf = SurfaceAt(m.Data, um, lm);
                Color col = Surf(surf, i + j, (s0 + s1) / 2);
                bool edgeCell = j == 0 || j == b.Length - 2;
                if (surf == RallySurface.Road)
                {
                    if (edgeCell) col = EdgeCream with { A = 0.8f };
                    else if (Math.Abs(lm) < 0.05f) col = (i / 2) % 2 == 0 ? LaneWhite with { A = 0.7f } : RoadA with { A = 0.78f };
                    else if (i % 2 == 1) col = RoadA.Darkened(0.04f) with { A = 0.78f };
                }
                else if (edgeCell && surf != RallySurface.Boost) col = col.Lerp(EdgeCream, 0.45f) with { A = col.A };
                // snow dust blown onto the shoulder lanes: patchy drifts along the kerbs, heavier where the wind gathers it
                bool dust = main && surf == RallySurface.Road && Math.Abs(lm) > 0.8f && !edgeCell;
                float dustAmt = 0f;
                if (dust)
                {
                    float n1 = MathF.Sin(i * 0.37f + (lm < 0 ? 1.3f : 4.1f)) * 0.5f + 0.5f, n2 = MathF.Sin(i * 1.13f + lm * 7f) * 0.5f + 0.5f;
                    dustAmt = Math.Clamp(0.18f + 0.62f * n1 * (0.5f + 0.5f * n2), 0f, 0.85f);
                    col = col.Lerp(new Color("EEF3FB"), dustAmt) with { A = 0.9f };
                }
                var yb = up * bias;
                mesh.Surf = dust && dustAmt > 0.45f ? RallySurfaces.Snow : surf switch { RallySurface.Road => RallySurfaces.Asphalt, RallySurface.Snow or RallySurface.DeepSnow => RallySurfaces.Packed, RallySurface.Ice => RallySurfaces.Ice, RallySurface.Slush => RallySurfaces.Packed, RallySurface.Mud => RallySurfaces.Cobbles, _ => 0 };
                if (surf == RallySurface.Road && edgeCell)
                {
                    // festive kerb: red and white blocks every 1.5 m, a little raised paint line
                    int nk = Math.Max(1, (int)MathF.Round((s1 - s0) / 1.5f));
                    for (int q = 0; q < nk; q++)
                    {
                        float ta = (float)q / nk, tb = (float)(q + 1) / nk;
                        float sa = s0 + (s1 - s0) * ta, sb = s0 + (s1 - s0) * tb;
                        float ha = h0 + (h1 - h0) * ta, hb = h0 + (h1 - h0) * tb;
                        bool red = ((i * 131 + q) & 1) == 0;
                        var kc = (red ? new Color("D9342B") : new Color("F7F2E8")) with { A = 0.7f };
                        mesh.Quad(P(m, sa, l0 * ha) + yb, P(m, sa, l1 * ha) + yb, P(m, sb, l1 * hb) + yb, P(m, sb, l0 * hb) + yb, kc, false, up);
                    }
                    continue;
                }
                mesh.Quad(P(m, s0, l0 * h0) + yb, P(m, s0, l1 * h0) + yb, P(m, s1, l1 * h1) + yb, P(m, s1, l0 * h1) + yb, col, false, up);
                if (surf == RallySurface.Road && !edgeCell && Math.Abs(lm) > 0.2f && Math.Abs(lm) < 0.4f)
                {
                    // worn tyre tracks: two darker strips along each lane
                    var yt = up * 0.012f;
                    foreach (float tc in new[] { lm - 0.07f, lm + 0.07f })
                    {
                        var tcol = new Color("1E1B2B") with { A = 0.62f };
                        mesh.Quad(P(m, s0, (tc - 0.022f) * h0) + yb + yt, P(m, s0, (tc + 0.022f) * h0) + yb + yt, P(m, s1, (tc + 0.022f) * h1) + yb + yt, P(m, s1, (tc - 0.022f) * h1) + yb + yt, tcol, false, up);
                    }
                }
            }

            // verge, cornice, slab sides and underside
            float outerL = h0, outerR = h0;
            float oL1 = h1, oR1 = h1;
            bool tunnel = sec.Ceiling > 0;
            for (int side = -1; side <= 1; side += 2)
            {
                var edge = side < 0 ? sec.LeftEdge : sec.RightEdge;
                float e0 = h0, e1 = h1;
                if (edge == RallyEdge.Verge && !tunnel)
                {
                    float lim0 = m.VergeLimit(secIx, h0), lim1 = m.VergeLimit(secIx, h1);
                    var vc = Verge(sec.VergeGround, i);
                    var yb = up * (bias - 0.02f);
                    mesh.Surf = sec.VergeGround == "frozen" ? RallySurfaces.Ice : sec.VergeGround == "rock" ? RallySurfaces.Cobbles : RallySurfaces.Snow;
                    mesh.Quad(P(m, s0, side * h0) + yb, P(m, s0, side * lim0) + yb, P(m, s1, side * lim1) + yb, P(m, s1, side * h1) + yb, vc, false, up);
                    // rounded cornice: a bevel down and in, in the same snow
                    var c0 = P(m, s0, side * (lim0 + 0.45f)) + up * (bias - 0.55f); var c1 = P(m, s1, side * (lim1 + 0.45f)) + up * (bias - 0.55f);
                    var t0 = P(m, s0, side * lim0) + yb; var t1 = P(m, s1, side * lim1) + yb;
                    var outward = (P(m, s0, side * (lim0 + 1f)) - P(m, s0, side * lim0)).Normalized() + up * 0.6f;
                    mesh.Quad(t0, c0, c1, t1, vc.Darkened(0.04f), false, outward);
                    e0 = lim0 + 0.45f; e1 = lim1 + 0.45f;
                    if (sec.VergeGround == "frozen") mesh.Quad(c0, c0 - up * 0.6f, c1 - up * 0.6f, c1, new Color("9FD4F2"), false, outward);
                }
                else if (edge is RallyEdge.Wall or RallyEdge.Shoulder) { LegacyWall(m, s0, s1, h0, h1, side, edge, sec, i); }
                if (side < 0) { outerL = e0; oL1 = e1; } else { outerR = e0; oR1 = e1; }
            }
            // the slab: side faces (icing band over gingerbread) and the underside
            mesh.Surf = RallySurfaces.Gingerbread;
            var dk = DeckUnder;
            var l0b = P(m, s0, -outerL) + up * (bias - 0.55f); var l1b = P(m, s1, -oL1) + up * (bias - 0.55f);
            var r0b = P(m, s0, outerR) + up * (bias - 0.55f); var r1b = P(m, s1, oR1) + up * (bias - 0.55f);
            var l0d = l0b - up * (slab - 0.55f); var l1d = l1b - up * (slab - 0.55f); var r0d = r0b - up * (slab - 0.55f); var r1d = r1b - up * (slab - 0.55f);
            var l0m = l0b - up * 0.32f; var l1m = l1b - up * 0.32f; var r0m = r0b - up * 0.32f; var r1m = r1b - up * 0.32f;
            var rightN = P(m, (s0 + s1) / 2, 1f) - P(m, (s0 + s1) / 2, 0f); rightN = new Vector3(rightN.X, 0, rightN.Z).Normalized();
            mesh.Quad(l0b, l1b, l1m, l0m, Icing, false, -rightN).Quad(l0m, l1m, l1d, l0d, DeckBrown, false, -rightN);
            mesh.Quad(r0b, r1b, r1m, r0m, Icing, false, rightN).Quad(r0m, r1m, r1d, r0d, DeckBrown, false, rightN);
            mesh.Quad(l0d, l1d, r1d, r0d, dk, false, -up);
            // end caps (the lip of a ramp, the edge of a ravine)
            if (!prevGround) DeckCap(m, s0, outerL, outerR, slab, flip: true, mesh);
            if (lastOfRun) DeckCap(m, s1, oL1, oR1, slab, flip: false, mesh);
            mesh.Surf = 0;
            prevGround = true;
        }
    }

    private void DeckCap(RallyTrackModel m, float s, float oL, float oR, float slab, bool flip, MgMesh mesh)
    {
        var up = Vector3.Up;
        // not the start line of the lap or the mouth of a road that continues
        var pl = m.PositionAt(s, 0);
        var fwd = new Vector3(pl.Tx, 0, pl.Tz) * (flip ? -1 : 1);
        var a = P(m, s, -oL) + up * -0.55f; var c = P(m, s, oR) + up * -0.55f;
        var a0 = P(m, s, -oL); var c0 = P(m, s, oR);
        mesh.Quad(a0 + up * -0.0f, c0, c + up * 0f, a, Icing, false, fwd);
        mesh.Quad(a, c, c - up * (slab - 0.55f), a - up * (slab - 0.55f), DeckBrown, false, fwd);
    }

    private void LegacyWall(RallyTrackModel m, float s0, float s1, float h0, float h1, int side, RallyEdge edge, RallySection sec, int k)
    {
        var up = Vector3.Up;
        float outer0 = h0, outer1 = h1;
        if (edge == RallyEdge.Shoulder) { outer0 += sec.ShoulderWidth; outer1 += sec.ShoulderWidth; }
        float th = 0.55f, ht = edge == RallyEdge.Wall ? 1.1f : 0.8f;
        var c = (k / 2) % 2 == 0 ? Mg.Red : Mg.Snow;
        var mesh = M(Layer.Decor, P(m, s0, 0));
        Vector3 i0 = P(m, s0, side * outer0), i1 = P(m, s1, side * outer1), o0 = P(m, s0, side * (outer0 + th)), o1 = P(m, s1, side * (outer1 + th));
        Vector3 h = up * ht;
        var inward = (P(m, s0, side * (outer0 - 1)) - i0).Normalized();
        mesh.Quad(i0, i1, i1 + h, i0 + h, c, false, inward).Quad(i0 + h, i1 + h, o1 + h, o0 + h, c.Lightened(0.1f), false, up).Quad(o0, o1, o1 + h, o0 + h, c.Darkened(0.12f), false, -inward);
    }

    // ------------------------------------------------------------------ pylons under raised roads

    /// <summary>Support columns built under bridges (crossings and spans); raised road elsewhere sits on a snow embankment.</summary>
    public int SupportCount { get; private set; }

    private readonly List<(int Piece, float A, float B)> _bridgeSpans = new();

    private void BuildSupports(RallyTrackModel m)
    {
        // spans that carry a trestle or stone arch of the art set get no procedural columns
        var artSpans = new List<(float A, float B)>();
        for (int si = 0; si < m.Data.Sections.Length; si++)
        {
            var sec = m.Data.Sections[si];
            if (sec.Dressing.Any(d => d.Kind is "trestleBridge" or "stoneArchBridge"))
                artSpans.Add((m.SAtU(sec.U0), m.SAtU(si == m.Data.Sections.Length - 1 ? m.Data.Points.Length : sec.U1)));
        }
        var up = Vector3.Up;
        bool old = Args.Has("rally-old-supports");     // the earlier pylon-forest rules, for before / after comparisons
        float step = old ? 14f : 20f;      // a trestle bent every 20 m, and only where the road truly spans open air (a crossing); embankments carry the rest
        float slab = 1.15f;
        for (float s = step * 0.5f; s < m.Length; s += step)
        {
            float u = UAtS(m, s);
            if (!m.HasGroundAtU(u)) continue;
            int secIx = SectionIndexAt(m.Data, u);
            if (artSpans.Any(sp => s >= sp.A - 6f && s <= sp.B + 6f)) continue;
            var pl = m.PositionAt(s, 0);
            float half = pl.Half;
            var l = P(m, s, -half * 0.58f); var r = P(m, s, half * 0.58f);
            float tl = Terrain.Height(l.X, l.Z), tr = Terrain.Height(r.X, r.Z);
            float deckBottom = pl.Y - slab;
            if (deckBottom - Math.Min(tl, tr) < (old ? 1.6f : 3.4f)) continue;
            SupportCount += 2;
            // a cross beam under the deck and two gingerbread columns with icing rings
            var mid = (l + r) / 2;
            var mesh = M(Layer.Decor, mid);
            mesh.Surf = RallySurfaces.Gingerbread;
            float yaw = Mathf.Atan2(-(r - l).Z, (r - l).X);
            float w = (r - l).Length() + 2.4f;
            mesh.Box(new Vector3(w, 0.8f, 1.7f), new Vector3(mid.X, deckBottom - 0.4f, mid.Z), DeckBrown, new Vector3(0, Mathf.RadToDeg(yaw), 0));
            mesh.Box(new Vector3(w + 0.2f, 0.18f, 1.9f), new Vector3(mid.X, deckBottom - 0.82f, mid.Z), Icing, new Vector3(0, Mathf.RadToDeg(yaw), 0));
            foreach (var (p, th) in new[] { (l, tl), (r, tr) })
            {
                float top = deckBottom - 0.8f, bot = th - 0.4f, hgt = top - bot;
                float rad = hgt > 14f ? 0.85f : 0.62f;
                int bands = Math.Max(1, (int)MathF.Round(hgt / 2.4f));
                float bh = hgt / bands;
                for (int k = 0; k < bands; k++)
                {
                    mesh.Cyl(rad, rad, bh, new Vector3(p.X, bot + bh * (k + 0.5f), p.Z), Gingerbread, 8, null, false);
                    mesh.Cyl(rad + 0.09f, rad + 0.09f, 0.28f, new Vector3(p.X, bot + bh * k + 0.14f, p.Z), Icing, 8, null, true);
                }
                mesh.Cyl(rad + 0.09f, rad + 0.09f, 0.28f, new Vector3(p.X, top - 0.14f, p.Z), Icing, 8);
                mesh.Cyl(rad * 1.5f, rad * 1.7f, 0.7f, new Vector3(p.X, th + 0.1f, p.Z), Mg.Snow, 10);
            }
            // tall pylons get an X brace between the pair
            float tallest = deckBottom - Math.Min(tl, tr);
            if (tallest > 9f)
            {
                float y0 = Math.Min(tl, tr) + 1f, y1 = deckBottom - 2f;
                var dl = new Vector3(l.X, y0, l.Z); var dr = new Vector3(r.X, y1, r.Z);
                Brace(mesh, dl, dr); Brace(mesh, new Vector3(l.X, y1, l.Z), new Vector3(r.X, y0, r.Z));
            }
            mesh.Surf = 0;
        }
        _ = up;
    }

    private static void Brace(MgMesh mesh, Vector3 a, Vector3 b)
    {
        var d = b - a; float len = d.Length();
        if (len < 0.1f) return;
        var z = d / len;
        var x = z.Cross(Vector3.Up); if (x.LengthSquared() < 1e-4f) x = Vector3.Right; x = x.Normalized();
        var y = z.Cross(x).Normalized();
        mesh.Add(new BoxMesh { Size = new Vector3(0.32f, 0.32f, len) }, new Transform3D(new Basis(x, y, z), (a + b) / 2), DeckBrown);
    }

    // ------------------------------------------------------------------ the snow field

    private void BuildTerrainNode()
    {
        var chunks = Terrain.BuildChunks();
        var mat = RallySurfaces.Apply(Mg.Mat("rally_snow"));
        if (_night) { mat.SetShaderParameter("snow", new Color("B8C6EA")); mat.SetShaderParameter("shade", new Color("5C6BA8")); }
        var tnode = new Node3D { Name = "Terrain" };
        Root.AddChild(tnode);
        foreach (var (mesh, centre) in chunks)
        {
            mesh.SurfaceSetMaterial(0, mat);
            // snow receives the shadows of the drifts, props and pylons, and the tall ground casts onto the road below
            tnode.AddChild(new MeshInstance3D { Mesh = mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.On, GIMode = GeometryInstance3D.GIModeEnum.Disabled });
        }
        // beyond the terrain mesh: a flat plane so the horizon is never bare
        var plane = new MeshInstance3D
        {
            Name = "FarSnow", Mesh = new PlaneMesh { Size = new Vector2(6000, 6000) }, MaterialOverride = mat,
            Position = new Vector3((Terrain.MinX + Terrain.MaxX) / 2, -0.2f, (Terrain.MinZ + Terrain.MaxZ) / 2), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, ExtraCullMargin = 4000,
        };
        Root.AddChild(plane);
    }

    // ------------------------------------------------------------------ start / finish, grid, gates

    private void BuildStartAndGates(int players)
    {
        var m = Model;
        float sS = m.StartS;
        float half = m.PositionAt(sS, 0).Half;
        var up = Vector3.Up;
        var road = M(Layer.Road, StartPos);

        // chequered line across the road
        int cols = Math.Max(8, (int)(half * 2 / 1.1f));
        for (int rw = 0; rw < 2; rw++)
            for (int c = 0; c < cols; c++)
            {
                float l0 = -half + 2 * half * c / cols, l1 = -half + 2 * half * (c + 1) / cols;
                float s0 = sS - 1 + rw, s1 = sS + rw;
                var col = ((c + rw) % 2 == 0 ? Colors.White : new Color("2A2140")) with { A = 0.7f };
                road.Quad(P(m, s0, l0) + up * 0.05f, P(m, s0, l1) + up * 0.05f, P(m, s1, l1) + up * 0.05f, P(m, s1, l0) + up * 0.05f, col, false, up);
            }

        // grid boxes: one white bracket per slot
        for (int slot = 0; slot < Math.Max(4, Math.Min(36, players)); slot++)
        {
            var (gs, gd) = m.GridSlot(slot);
            float bl = 3.4f, bw = 2.2f;
            void Line(float ds0, float dd0, float ds1, float dd1)
            {
                float t = 0.12f;
                road.Quad(P(m, gs + ds0, gd + dd0 - t) + up * 0.04f, P(m, gs + ds0, gd + dd0 + t) + up * 0.04f, P(m, gs + ds1, gd + dd1 + t) + up * 0.04f, P(m, gs + ds1, gd + dd1 - t) + up * 0.04f, new Color("F2EEF7") with { A = 0.7f }, false, up);
            }
            Line(-bl / 2, -bw / 2, -bl / 2, bw / 2);
            Line(-bl / 2, -bw / 2, bl / 2 * 0.2f, -bw / 2);
            Line(-bl / 2, bw / 2, bl / 2 * 0.2f, bw / 2);
        }

        // the gantry: candy-striped pillars and a beam with a chequered banner and a golden star
        float gh = 7.5f;
        var l = P(m, sS, -half - 1.2f); var r = P(m, sS, half + 1.2f);
        var fwd = new Vector3(StartDir.X, 0, StartDir.Z);
        var dec = M(Layer.Decor, StartPos);
        foreach (var p in new[] { l, r })
            for (int k = 0; k < 8; k++) dec.Cyl(0.45f, 0.45f, gh / 8f, p + up * (gh / 8f * (k + 0.5f)), k % 2 == 0 ? Mg.Red : Mg.Snow, 10);
        var mid = (l + r) / 2 + up * gh;
        float span = (r - l).Length();
        var yaw = Mathf.Atan2(-(r - l).Z, (r - l).X);
        for (int k = 0; k < 14; k++)
        {
            float f = (k + 0.5f) / 14f;
            var pos = l.Lerp(r, f) + up * (gh + 0.5f);
            dec.Box(new Vector3(span / 14f, 1.4f, 1.4f), pos, k % 2 == 0 ? Mg.Red : Mg.Snow, new Vector3(0, Mathf.RadToDeg(yaw), 0));
        }
        int bc = 14;
        for (int rr = 0; rr < 2; rr++)
            for (int c = 0; c < bc; c++)
            {
                var a0 = l.Lerp(r, c / (float)bc) + up * (gh - 0.2f - rr * 0.9f);
                var a1 = l.Lerp(r, (c + 1) / (float)bc) + up * (gh - 0.2f - rr * 0.9f);
                var col = (c + rr) % 2 == 0 ? Colors.White : new Color("2A2140");
                dec.Quad(a0, a1, a1 - up * 0.9f, a0 - up * 0.9f, col, true, fwd);
            }
        dec.Star(1.1f, 0.5f, 0.4f, mid + up * 1.7f, Mg.Gold, 5, new Vector3(0, Mathf.RadToDeg(yaw) + 90, 0));
        AddSite(mid + up * 2f, new Color("FFE2A8"), 22f, 2.5f);

        // checkpoint gates: a pair of striped poles and a golden knob
        for (int i = 0; i < m.Data.Checkpoints.Length; i++)
        {
            float s = m.SAtU(m.Data.Checkpoints[i].U);
            var pl = m.PositionAt(s, 0);
            foreach (int sd in new[] { -1, 1 })
            {
                var p = P(m, s, sd * (pl.Half + 0.8f));
                var gm = M(Layer.Decor, p);
                for (int k = 0; k < 5; k++) gm.Cyl(0.13f, 0.13f, 0.6f, p + up * (0.3f + k * 0.6f), k % 2 == 0 ? Mg.Red : Mg.Snow, 8);
                M(Layer.Glow, p).Sphere(0.22f, p + up * 3.1f, Mg.Gold, null, 8);
            }
        }
    }

    // ------------------------------------------------------------------ item boxes

    /// <summary>Wrapping styles of the item boxes: body, ribbon, bow, pattern (0 plain, 1 candy stripes, 2 polka dots, 3 snowflake band).</summary>
    private static readonly (string Body, string Ribbon, string Bow, int Pattern)[] BoxStyles =
    {
        ("D93A3A", "F5D060", "FFD84A", 0),   // red with gold
        ("2E9B57", "E8352F", "FF4A3D", 0),   // green with red
        ("2F6FD0", "E9EEF5", "FFFFFF", 3),   // blue with silver and snowflakes
        ("8E4FC9", "FF9EC8", "FFB3D6", 2),   // purple with pink dots
        ("F4F0E6", "D8362F", "E8352F", 1),   // candy stripes
        ("F08A2A", "2B6CC4", "3A83E0", 2),   // orange with blue dots
        ("1FA8A0", "F5D060", "FFD84A", 1),   // teal stripes
    };
    private const int RiskyStyle = 7;

    private static MgMesh BoxMesh((string Body, string Ribbon, string Bow, int Pattern) st, bool risky)
    {
        var body = new Color(risky ? "F2364B" : st.Body); var rib = new Color(risky ? "FFFFFF" : st.Ribbon); var bow = new Color(risky ? "FFFFFF" : st.Bow);
        var mesh = new MgMesh();
        mesh.Box(new Vector3(0.9f, 0.9f, 0.9f), Vector3.Zero, body);
        mesh.Box(new Vector3(0.96f, 0.2f, 0.96f), new Vector3(0, 0.36f, 0), body.Darkened(0.12f));     // the lid
        mesh.Box(new Vector3(0.96f, 0.96f, 0.18f), Vector3.Zero, rib);
        mesh.Box(new Vector3(0.18f, 0.96f, 0.96f), Vector3.Zero, rib);
        if (!risky)
            switch (st.Pattern)
            {
                case 1:   // candy stripes
                    for (int k = -1; k <= 1; k += 2)
                        for (int a = 0; a < 2; a++)
                            mesh.Box(new Vector3(a == 0 ? 0.92f : 0.05f, 0.92f, a == 0 ? 0.05f : 0.92f), new Vector3(a == 0 ? 0 : k * 0.34f, 0, a == 0 ? k * 0.34f : 0), rib);
                    break;
                case 2:   // polka dots
                    foreach (var p in new[] { new Vector3(0.45f, 0.18f, 0.2f), new Vector3(-0.45f, -0.2f, -0.18f), new Vector3(0.2f, -0.2f, 0.45f), new Vector3(-0.18f, 0.2f, -0.45f), new Vector3(0.45f, -0.22f, -0.22f), new Vector3(-0.45f, 0.2f, 0.22f) })
                        mesh.Sphere(0.09f, p, new Color("FFF6D8"), new Vector3(p.X != 0 && MathF.Abs(p.X) > 0.4f ? 0.4f : 1f, 1f, MathF.Abs(p.Z) > 0.4f ? 0.4f : 1f), 6);
                    break;
                case 3:   // snowflake band: little white crosses on the front and back
                    foreach (int k in new[] { -1, 1 })
                    {
                        var c = new Vector3(0, 0.2f, k * 0.46f);
                        mesh.Box(new Vector3(0.22f, 0.04f, 0.03f), c, Colors.White); mesh.Box(new Vector3(0.04f, 0.22f, 0.03f), c, Colors.White);
                        mesh.Box(new Vector3(0.16f, 0.04f, 0.03f), c, Colors.White, new Vector3(0, 0, 45)); mesh.Box(new Vector3(0.16f, 0.04f, 0.03f), c, Colors.White, new Vector3(0, 0, -45));
                    }
                    break;
            }
        // the bow: two loops, a knot and two tails
        mesh.Sphere(0.17f, new Vector3(0.17f, 0.6f, 0), bow, new Vector3(1.1f, 0.75f, 0.55f), 8);
        mesh.Sphere(0.17f, new Vector3(-0.17f, 0.6f, 0), bow, new Vector3(1.1f, 0.75f, 0.55f), 8);
        mesh.Sphere(0.1f, new Vector3(0, 0.56f, 0), bow.Darkened(0.2f), null, 6);
        mesh.Box(new Vector3(0.07f, 0.03f, 0.32f), new Vector3(0.1f, 0.5f, 0.2f), bow.Darkened(0.1f), new Vector3(0, 25, 0));
        mesh.Box(new Vector3(0.07f, 0.03f, 0.32f), new Vector3(-0.1f, 0.5f, 0.2f), bow.Darkened(0.1f), new Vector3(0, -25, 0));
        return mesh;
    }

    private readonly List<(MultiMeshInstance3D Mm, List<int> Ids)> _boxGroups = new();

    private void BuildItemBoxes()
    {
        var m = Model;
        var boxes = m.Data.ItemBoxes;
        if (boxes.Length == 0) return;
        BoxPos = new Vector3[boxes.Length];
        BoxRisky = new bool[boxes.Length];
        var groups = new List<int>[BoxStyles.Length + 1];
        for (int i = 0; i < boxes.Length; i++)
        {
            float s = m.SAtU(boxes[i].U);
            var pl = m.PositionAt(s, boxes[i].Lateral * m.PositionAt(s, 0).Half);
            BoxPos[i] = new Vector3(pl.X, pl.Y + 0.58f, pl.Z);       // a 0.9 m box just clear of the road (bottom ~0.1 m up, see AnimateBoxes)
            BoxRisky[i] = boxes[i].Risky;
            int g = boxes[i].Risky ? RiskyStyle : (i * 5 + (int)(boxes[i].U * 13f)) % BoxStyles.Length;
            (groups[g == RiskyStyle ? BoxStyles.Length : g] ??= new()).Add(i);
        }
        for (int g = 0; g < groups.Length; g++)
        {
            if (groups[g] is not { Count: > 0 } ids) continue;
            bool risky = g == BoxStyles.Length;
            var mm = Mg.Multi(BoxMesh(BoxStyles[risky ? 0 : g], risky).Build(), ids.Count, Mg.Mat("mg_toon", ("shade_value", 0.9f), ("emission", new Color(0.1f, 0.08f, 0.05f))), "ItemBoxes" + g);
            for (int k = 0; k < ids.Count; k++) mm.Multimesh.SetInstanceColor(k, Colors.White);
            _boxGroups.Add((mm, ids));
            Root.AddChild(mm);
            Boxes ??= mm;
        }
    }

    private double[]? _boxGone;
    private const double BoxRespawn = 6.0;

    /// <summary>A kart driving through an item box takes it: it vanishes and grows back after a few seconds.</summary>
    public void TouchBoxes(IEnumerable<Vector3> karts, double time)
    {
        if (BoxPos is null) return;
        _boxGone ??= Enumerable.Repeat(-1e9, BoxPos.Length).ToArray();
        foreach (var p in karts)
            for (int i = 0; i < BoxPos.Length; i++)
            {
                if (time - _boxGone[i] < BoxRespawn) continue;
                var b = BoxPos[i];
                if (Math.Abs(p.Y - b.Y) < 2.2f && new Vector2(p.X - b.X, p.Z - b.Z).LengthSquared() < 1.7f * 1.7f) _boxGone[i] = time;
            }
    }

    /// <summary>Spins and bobs the item boxes (call every frame); a taken box is gone until it grows back.</summary>
    public void AnimateBoxes(double time)
    {
        foreach (var (mm, ids) in _boxGroups)
            for (int k = 0; k < ids.Count; k++)
            {
                int i = ids[k];
                float s = _boxGone is null ? 1f : GiftScale((float)(time - _boxGone[i]), (float)BoxRespawn);
                if (s < 0.01f) { mm.Multimesh.SetInstanceTransform(k, new Transform3D(Basis.FromScale(Vector3.One * 1e-4f), BoxPos[i])); continue; }
                float bob = (Mathf.Sin((float)time * 2.2f + i * 1.7f) * 0.5f + 0.5f) * 0.07f;      // never below the rest height
                var basis = new Basis(Vector3.Up, (float)time * 1.6f + i).Rotated(Vector3.Right, 0.08f).Scaled(Vector3.One * s);
                mm.Multimesh.SetInstanceTransform(k, new Transform3D(basis, BoxPos[i] + new Vector3(0, bob, 0)));
            }
    }

    // ------------------------------------------------------------------ finishing

    /// <summary>Turns every merged chunk into a node (shadows on for the road and decor, off for glow).</summary>
    private void FinishChunks()
    {
        var road = RallySurfaces.Apply(Mg.Mat("rally_world", ("grain", 0.09f), ("occlude_on", 0f)));
        var decor = RallySurfaces.Apply(Mg.Mat("rally_world", ("grain", 0.05f)));
        var glow = Mg.Mat("rally_glow", ("energy", 2.4f));
        var twinkle = Mg.Mat("rally_glow", ("energy", 2.6f), ("twinkle", 0.55f));
        var mass = RallySurfaces.Apply(Mg.Mat("rally_world", ("grain", 0.05f), ("occlude_floor", 0.28f)));     // tunnel hills and linings: semi-transparent at most
        var holder = new Node3D { Name = "Chunks" };
        Root.AddChild(holder);
        foreach (var (key, mesh) in _chunks)
        {
            if (mesh.VertexCount == 0) continue;
            var (layer, cx, cz) = key;
            var mat = layer switch { Layer.Road => road, Layer.Decor => decor, Layer.Mass => mass, Layer.Glow => glow, _ => twinkle };
            var n = mesh.Instance(mat, $"{layer}_{cx}_{cz}");
            n.CastShadow = layer is Layer.Road or Layer.Decor or Layer.Mass ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;
            holder.AddChild(n);
        }
        _chunks.Clear();
    }
}
