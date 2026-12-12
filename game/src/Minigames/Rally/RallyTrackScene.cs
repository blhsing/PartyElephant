using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The 3D track of Jingle Rally, generated from the same <see cref="RallyTrackModel"/> the sim drives on (so the road, the walls,
/// the open edges, the ramps and the gaps cannot disagree with the physics): the road ribbon with its surfaces, walls and
/// shoulders, edge posts on open edges, the pit under every gap, the start / finish gantry with the grid boxes, checkpoint gates,
/// item boxes and some scenery. Everything is a few vertex-coloured meshes with the shared toon shader (docs/DESIGN.md §2 palette):
/// about a dozen draw calls for the whole circuit. Blender props are a later step; this is the primitive stand-in.
/// </summary>
public sealed partial class RallyTrackScene
{
    public Node3D Root { get; } = new() { Name = "Track" };
    public RallyTrackModel Model { get; }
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

    private readonly bool _night;
    private readonly MgMesh _road = new(), _walls = new(), _decor = new(), _pit = new();

    private static readonly Color RoadA = new("5A5470"), RoadB = new("625C7A"), LaneWhite = new("F2EEF7"), EdgeCream = new("EDE3D3");
    private static readonly Color SnowC = new("DCEBFA"), DeepC = new("C3D8F0"), IceA = new("8FD0FF"), IceB = new("A9DBFF"),
        IcingA = new("FF9CC0"), IcingB = new("FFB9D2"), BoostA = new("FFC93C"), BoostB = new("FFE48A"), Skirt = new("B4CBE8"), SkirtDark = new("94ABD0");

    public RallyTrackScene(RallyTrackModel model, bool night, int playerCount)
    {
        Model = model;
        _night = night;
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

        BuildRoad();
        BuildGapsAndGround();
        BuildStartAndGates(playerCount);
        BuildScenery();
        BuildItemBoxes();
        BuildExtras();

        var toon = Mg.Toon();
        if (night) toon.SetShaderParameter("tint", new Color(0.62f, 0.66f, 1.0f));
        toon.SetShaderParameter("shade_value", night ? 0.62f : 0.78f);
        Root.AddChild(_road.Instance(toon, "Road"));
        Root.AddChild(_walls.Instance(toon, "Walls"));
        Root.AddChild(_decor.Instance(toon, "Decor"));
        if (_pit.VertexCount > 0) Root.AddChild(_pit.Instance(toon, "Pits"));
    }

    // ------------------------------------------------------------------ helpers

    private float UAtS(float s)
    {
        var m = Model;
        s = m.WrapS(s);
        int lo = 0, hi = m.Count - 1;
        while (hi - lo > 1) { int mid = (lo + hi) / 2; if (m.S[mid] <= s) lo = mid; else hi = mid; }
        float span = m.S[lo + 1] - m.S[lo];
        float t = span > 1e-6f ? (s - m.S[lo]) / span : 0;
        return m.U[lo] + (m.U[lo + 1] - m.U[lo]) * Math.Clamp(t, 0, 1);
    }

    private RallySurface SurfaceAt(float u, float lat)
    {
        var d = Model.Data;
        for (int i = d.SurfaceZones.Length - 1; i >= 0; i--)
        {
            var z = d.SurfaceZones[i];
            if (u >= z.U0 && u <= z.U1 && lat >= z.LatMin && lat <= z.LatMax) return z.Surface;
        }
        foreach (var sec in d.Sections) if (u >= sec.U0 && u < sec.U1) return sec.Surface;
        return RallySurface.Road;
    }

    private RallySection SectionAt(float u)
    {
        foreach (var sec in Model.Data.Sections) if (u >= sec.U0 && u < sec.U1) return sec;
        return Model.Data.Sections[^1];
    }

    private static Color Surf(RallySurface s, int k, float s0) => s switch
    {
        RallySurface.Snow => SnowC,
        RallySurface.DeepSnow => DeepC,
        RallySurface.Ice => (k / 2) % 2 == 0 ? IceA : IceB,
        RallySurface.Icing => ((int)(s0 / 5)) % 2 == 0 ? IcingA : IcingB,
        RallySurface.Boost => ((int)(s0 / 3)) % 2 == 0 ? BoostA : BoostB,
        RallySurface.Mud => MudC,
        RallySurface.Slush => SlushC,
        RallySurface.Oil => k % 2 == 0 ? OilA : OilB,
        RallySurface.Jelly => k % 2 == 0 ? JellyA : JellyB,
        _ => (k % 2 == 0) ? RoadA : RoadB,
    };

    private Vector3 P(float s, float d)
    {
        var p = Model.PositionAt(s, d);
        return new Vector3(p.X, p.Y, p.Z);
    }

    /// <summary>The runs of road between the gaps, as arc-length intervals.</summary>
    private List<(float A, float B)> Runs()
    {
        var gaps = Model.Data.Gaps.Select(g => (A: Model.SAtU(g.U0), B: Model.SAtU(g.U1))).OrderBy(g => g.A).ToList();
        var runs = new List<(float, float)>();
        float cur = 0;
        foreach (var g in gaps)
        {
            if (g.A > cur + 0.01f) runs.Add((cur, g.A));
            cur = Math.Max(cur, g.B);
        }
        if (cur < Model.Length - 0.01f) runs.Add((cur, Model.Length));
        // the run that ends at the end of the lap and the one that starts at 0 are one stretch of road: a seam is harmless
        return runs;
    }

    // ------------------------------------------------------------------ road, walls, shoulders

    private void BuildRoad()
    {
        var m = Model;
        var up = Vector3.Up;
        foreach (var (ra, rb) in Runs())
        {
            int n = Math.Max(1, (int)MathF.Ceiling((rb - ra) / 2f));
            for (int k = 0; k < n; k++)
            {
                float s0 = ra + (rb - ra) * k / n, s1 = ra + (rb - ra) * (k + 1) / n;
                float sm = (s0 + s1) / 2, um = UAtS(sm);
                var a = m.PositionAt(s0, 0);
                float half0 = a.Half, half1 = m.PositionAt(s1, 0).Half;
                var sec = SectionAt(um);

                // lateral cells: left edge strip, lanes, centre line, right edge strip
                float[] b = [-1f, -0.94f, -0.5f, -0.03f, 0.03f, 0.5f, 0.94f, 1f];
                for (int j = 0; j < b.Length - 1; j++)
                {
                    float l0 = b[j], l1 = b[j + 1], lm = (l0 + l1) / 2;
                    var surf = SurfaceAt(um, lm);
                    Color col = Surf(surf, k + j, sm);
                    if (surf == RallySurface.Road)
                    {
                        if (j is 0 or 6) col = EdgeCream;
                        else if (j == 3) col = (k / 2) % 2 == 0 ? LaneWhite : RoadA;
                        else if (j is 1 or 5 && k % 2 == 1) col = RoadA.Darkened(0.04f);
                    }
                    else if (j is 0 or 6 && surf != RallySurface.Boost) col = col.Lerp(EdgeCream, 0.45f);
                    float y = 0.0f;
                    _road.Quad(P(s0, l0 * half0) + up * y, P(s0, l1 * half0) + up * y, P(s1, l1 * half1) + up * y, P(s1, l0 * half1) + up * y, col, false, up);
                }

                // sides
                Side(s0, s1, half0, half1, right: false, sec.LeftEdge, sec.ShoulderWidth, k);
                Side(s0, s1, half0, half1, right: true, sec.RightEdge, sec.ShoulderWidth, k);
            }
            // end caps (the lip of a ramp, the edge of a ravine, the drop under the road)
            foreach (var (sEnd, flip) in new[] { (ra, true), (rb, false) })
            {
                if (ra <= 0.01f && flip) continue;                       // the start of the lap is not a cliff
                if (rb >= m.Length - 0.01f && !flip) continue;
                float half = m.PositionAt(sEnd, 0).Half;
                var l = P(sEnd, -half); var r = P(sEnd, half);
                var ld = new Vector3(l.X, GroundY, l.Z); var rd = new Vector3(r.X, GroundY, r.Z);
                var fwd = new Vector3(m.PositionAt(sEnd, 0).Tx, 0, m.PositionAt(sEnd, 0).Tz) * (flip ? -1 : 1);
                _road.Quad(l, r, rd, ld, SkirtDark, false, fwd);
            }
        }
    }

    private void Side(float s0, float s1, float half0, float half1, bool right, RallyEdge edge, float shoulder, int k)
    {
        float sg = right ? 1 : -1;
        var up = Vector3.Up;
        float outer0 = half0, outer1 = half1;
        if (edge == RallyEdge.Shoulder)
        {
            // deep snow beside the road, a wall at its outer edge
            float w0 = half0 + shoulder, w1 = half1 + shoulder;
            _road.Quad(P(s0, sg * half0) - up * 0.04f, P(s0, sg * w0) - up * 0.04f, P(s1, sg * w1) - up * 0.04f, P(s1, sg * half1) - up * 0.04f, DeepC, false, up);
            outer0 = w0; outer1 = w1;
        }
        if (edge is RallyEdge.Wall or RallyEdge.Shoulder)
        {
            float th = 0.55f, ht = edge == RallyEdge.Wall ? 1.1f : 0.8f;
            var c = (k / 2) % 2 == 0 ? Mg.Red : Mg.Snow;
            Vector3 i0 = P(s0, sg * outer0), i1 = P(s1, sg * outer1);
            Vector3 o0 = P(s0, sg * (outer0 + th)), o1 = P(s1, sg * (outer1 + th));
            Vector3 h = up * ht;
            var inward = (P(s0, sg * (outer0 - 1)) - i0).Normalized();
            _walls.Quad(i0, i1, i1 + h, i0 + h, c, false, inward);                                   // face toward the road
            _walls.Quad(i0 + h, i1 + h, o1 + h, o0 + h, c.Lightened(0.1f), false, up);               // top
            _walls.Quad(o0, o1, o1 + h, o0 + h, c.Darkened(0.12f), false, -inward);                  // outside
            // skirt down to the ground under the wall (a causeway on raised stretches)
            SkirtQuad(o0, o1, -inward);
        }
        else
        {
            // open edge: a thin curb and a post every few metres so the rim reads from far away
            Vector3 i0 = P(s0, sg * half0), i1 = P(s1, sg * half1), o0 = P(s0, sg * (half0 + 0.5f)), o1 = P(s1, sg * (half1 + 0.5f));
            _road.Quad(i0, o0, o1, i1, k % 2 == 0 ? Mg.Gold : Mg.Snow, false, up);
            var outward = (o0 - i0).Normalized();
            SkirtQuad(o0, o1, outward);
            if (k % 3 == 0) _walls.Cyl(0.16f, 0.2f, 1.1f, o0 + up * 0.55f, k % 6 == 0 ? Mg.Red : Mg.Snow, 8).Sphere(0.24f, o0 + up * 1.15f, Mg.Gold, null, 8);
        }
    }

    /// <summary>A vertical face from the top edge a-b down to the snow field, facing <paramref name="facing"/>.</summary>
    private void SkirtQuad(Vector3 a, Vector3 b, Vector3 facing)
    {
        float top = Math.Min(a.Y, b.Y);
        if (top - GroundY < 0.12f) return;
        _walls.Quad(a, b, new Vector3(b.X, GroundY, b.Z), new Vector3(a.X, GroundY, a.Z), Skirt, false, facing);
    }

    // ------------------------------------------------------------------ gaps (ravines) and the snow field

    private readonly List<(Vector2 C, Vector2 T, float HL, float HW)> _gapBoxes = new();

    private void BuildGapsAndGround()
    {
        var m = Model;
        foreach (var g in m.Data.Gaps)
        {
            float sa = m.SAtU(g.U0), sb = m.SAtU(g.U1);
            var pa = m.PositionAt(sa, 0); var pb = m.PositionAt(sb, 0);
            var c = new Vector2((pa.X + pb.X) / 2, (pa.Z + pb.Z) / 2);
            var t = new Vector2(pb.X - pa.X, pb.Z - pa.Z);
            float len = t.Length();
            if (len < 0.5f) continue;
            t /= len;
            float hw = Math.Max(pa.Half, pb.Half) + 2.5f;
            _gapBoxes.Add((c, t, len / 2, hw));
            // the pit: four walls and a dark floor under the cut-out
            var n = new Vector2(-t.Y, t.X);
            Vector3 V(float al, float ac, float y) => new(c.X + t.X * al + n.X * ac, y, c.Y + t.Y * al + n.Y * ac);
            float hl = len / 2, bottom = GroundY - 10f;
            Color wallTop = new("4B3F8F"), wallBot = new("1E1840");
            void Wall(Vector3 p0, Vector3 p1, Vector3 facing)
            {
                var d0 = new Vector3(p0.X, bottom, p0.Z); var d1 = new Vector3(p1.X, bottom, p1.Z);
                var mid0 = new Vector3(p0.X, (GroundY + bottom) / 2, p0.Z); var mid1 = new Vector3(p1.X, (GroundY + bottom) / 2, p1.Z);
                _pit.Quad(p0, p1, mid1, mid0, wallTop, false, facing).Quad(mid0, mid1, d1, d0, wallBot, false, facing);
            }
            Wall(V(-hl, -hw, GroundY), V(-hl, hw, GroundY), new Vector3(t.X, 0, t.Y));
            Wall(V(hl, -hw, GroundY), V(hl, hw, GroundY), new Vector3(-t.X, 0, -t.Y));
            Wall(V(-hl, -hw, GroundY), V(hl, -hw, GroundY), new Vector3(n.X, 0, n.Y));
            Wall(V(-hl, hw, GroundY), V(hl, hw, GroundY), new Vector3(-n.X, 0, -n.Y));
            _pit.Quad(V(-hl, -hw, bottom), V(hl, -hw, bottom), V(hl, hw, bottom), V(-hl, hw, bottom), new Color("120E2A"), false, Vector3.Up);
        }

        var mat = Mg.Mat("rally_ground");
        mat.SetShaderParameter("gap_count", Math.Min(4, _gapBoxes.Count));
        var a = new Godot.Collections.Array<Vector4>(); var bb = new Godot.Collections.Array<Vector4>();
        for (int i = 0; i < 4; i++)
        {
            if (i < _gapBoxes.Count)
            {
                var g = _gapBoxes[i];
                a.Add(new Vector4(g.C.X, g.C.Y, g.T.X, g.T.Y)); bb.Add(new Vector4(g.HL, g.HW, 0, 0));
            }
            else { a.Add(Vector4.Zero); bb.Add(Vector4.Zero); }
        }
        mat.SetShaderParameter("gap_a", a);
        mat.SetShaderParameter("gap_b", bb);
        if (_night)
        {
            mat.SetShaderParameter("snow", new Color("A8B8DE"));
            mat.SetShaderParameter("snow_far", new Color("7B88BC"));
        }
        var cx = (Min.X + Max.X) / 2; var cz = (Min.Y + Max.Y) / 2;
        Root.AddChild(new MeshInstance3D
        {
            Name = "Snow", Mesh = new PlaneMesh { Size = new Vector2(2600, 2600) }, MaterialOverride = mat,
            Position = new Vector3(cx, GroundY, cz), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = 4000,
        });
    }

    // ------------------------------------------------------------------ start / finish, grid, gates

    private void BuildStartAndGates(int players)
    {
        var m = Model;
        float sS = m.StartS;
        float half = m.PositionAt(sS, 0).Half;
        var up = Vector3.Up;

        // chequered line across the road
        int cols = Math.Max(8, (int)(half * 2 / 1.1f));
        for (int rw = 0; rw < 2; rw++)
            for (int c = 0; c < cols; c++)
            {
                float l0 = -half + 2 * half * c / cols, l1 = -half + 2 * half * (c + 1) / cols;
                float s0 = sS - 1 + rw, s1 = sS + rw;
                var col = (c + rw) % 2 == 0 ? Colors.White : new Color("2A2140");
                _road.Quad(P(s0, l0) + up * 0.05f, P(s0, l1) + up * 0.05f, P(s1, l1) + up * 0.05f, P(s1, l0) + up * 0.05f, col, false, up);
            }

        // grid boxes: one white bracket per slot (up to the number of players)
        for (int slot = 0; slot < Math.Max(4, Math.Min(36, players)); slot++)
        {
            var (gs, gd) = m.GridSlot(slot);
            float bl = 3.4f, bw = 2.2f;
            void Line(float ds0, float dd0, float ds1, float dd1)
            {
                float t = 0.12f;
                _road.Quad(P(gs + ds0, gd + dd0 - t) + up * 0.04f, P(gs + ds0, gd + dd0 + t) + up * 0.04f, P(gs + ds1, gd + dd1 + t) + up * 0.04f, P(gs + ds1, gd + dd1 - t) + up * 0.04f, new Color("F2EEF7"), false, up);
            }
            Line(-bl / 2, -bw / 2, -bl / 2, bw / 2);   // rear
            Line(-bl / 2, -bw / 2, bl / 2 * 0.2f, -bw / 2);
            Line(-bl / 2, bw / 2, bl / 2 * 0.2f, bw / 2);
        }

        // the gantry
        float gh = 7.5f;
        var l = P(sS, -half - 1.2f); var r = P(sS, half + 1.2f);
        var fwd = new Vector3(StartDir.X, 0, StartDir.Z);
        foreach (var p in new[] { l, r })
            for (int k = 0; k < 8; k++) _decor.Cyl(0.45f, 0.45f, gh / 8f, p + up * (gh / 8f * (k + 0.5f)), k % 2 == 0 ? Mg.Red : Mg.Snow, 10);
        var mid = (l + r) / 2 + up * gh;
        float span = (r - l).Length();
        var yaw = Mathf.Atan2(-(r - l).Z, (r - l).X);
        for (int k = 0; k < 14; k++)
        {
            float f = (k + 0.5f) / 14f;
            var pos = l.Lerp(r, f) + up * (gh + 0.5f);
            _decor.Box(new Vector3(span / 14f, 1.4f, 1.4f), pos, k % 2 == 0 ? Mg.Red : Mg.Snow, new Vector3(0, Mathf.RadToDeg(yaw), 0));
        }
        // chequered banner under the beam
        int bc = 14;
        for (int rr = 0; rr < 2; rr++)
            for (int c = 0; c < bc; c++)
            {
                var a0 = l.Lerp(r, c / (float)bc) + up * (gh - 0.2f - rr * 0.9f);
                var a1 = l.Lerp(r, (c + 1) / (float)bc) + up * (gh - 0.2f - rr * 0.9f);
                var col = (c + rr) % 2 == 0 ? Colors.White : new Color("2A2140");
                _decor.Quad(a0, a1, a1 - up * 0.9f, a0 - up * 0.9f, col, true, fwd);
            }
        _decor.Sphere(0.9f, mid + up * 1.4f, Mg.Gold, null, 12);
        _ = mid;

        // gift stacks as the grandstands on both sides of the start straight
        for (int side = -1; side <= 1; side += 2)
            for (int i = 0; i < 9; i++)
            {
                float s = sS - 30 + i * 8f;
                float hh = 1.3f + Mg.Hash(i * 7 + (side + 2)) * 1.9f;
                var p = P(s, side * (half + 5.5f + (i % 2) * 1.4f));
                _decor.Gift(new Vector3(p.X, p.Y, p.Z), new Vector3(2.8f, hh, 2.8f), Mg.Party[(i + side + 3) % 6], i % 2 == 0 ? Mg.Gold : Mg.Snow, i * 31);
            }

        // checkpoint gates: a pair of striped poles and a flag
        for (int i = 0; i < m.Data.Checkpoints.Length; i++)
        {
            float s = m.SAtU(m.Data.Checkpoints[i].U);
            var pl = m.PositionAt(s, 0);
            foreach (int sd in new[] { -1, 1 })
            {
                var p = P(s, sd * (pl.Half + 0.8f));
                for (int k = 0; k < 5; k++) _decor.Cyl(0.13f, 0.13f, 0.6f, p + up * (0.3f + k * 0.6f), k % 2 == 0 ? Mg.Red : Mg.Snow, 8);
                _decor.Sphere(0.2f, p + up * 3.1f, Mg.Gold, null, 8);
            }
        }
    }

    // ------------------------------------------------------------------ scenery

    private void BuildScenery()
    {
        var m = Model;
        int n = 0;
        for (float s = 0; s < m.Length; s += 15.5f)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                n++;
                float hs = Mg.Hash(n * 13 + 5), hd = Mg.Hash(n * 29 + 7), hk = Mg.Hash(n * 17 + 3);
                var pl = m.PositionAt(s + hs * 8, 0);
                var sec = SectionAt(UAtS(s));
                float reach = pl.Half + (side > 0 ? (sec.RightEdge == RallyEdge.Shoulder ? sec.ShoulderWidth : 0) : (sec.LeftEdge == RallyEdge.Shoulder ? sec.ShoulderWidth : 0)) + 3.2f + hd * 13f;
                var pos = P(s + hs * 8, side * reach);
                if (TooClose(pos, s + hs * 8)) continue;
                pos.Y = GroundY;
                float elevation = P(s + hs * 8, 0).Y - GroundY;
                if (elevation > 0.5f) continue;                         // no trees growing out of a causeway wall
                if (hk < 0.58f) _decor.Pine(pos, 3f + Mg.Hash(n * 5) * 3.2f, 1.2f + Mg.Hash(n * 11) * 0.7f, hk < 0.2f ? Mg.DeepPine : Mg.Pine);
                else if (hk < 0.75f) _decor.CandyCane(pos, 2.3f, 0.14f, Mg.Hash(n) * 360);
                else if (hk < 0.9f) _decor.Gift(pos, new Vector3(1.4f, 1.1f, 1.4f) * (0.8f + Mg.Hash(n * 3) * 0.7f), Mg.Party[n % 6], Mg.Gold, n * 37);
                else
                {
                    _decor.Sphere(0.85f, pos + new Vector3(0, 0.8f, 0), Mg.Snow, null, 10).Sphere(0.6f, pos + new Vector3(0, 1.9f, 0), Mg.Snow, null, 10).Sphere(0.42f, pos + new Vector3(0, 2.75f, 0), Mg.Snow, null, 10);
                    _decor.Cyl(0.0f, 0.1f, 0.5f, pos + new Vector3(0, 2.75f, 0.45f), Mg.Tangerine, 8, new Vector3(90, 0, 0)).Cyl(0.3f, 0.34f, 0.4f, pos + new Vector3(0, 3.3f, 0), Mg.Red, 10);
                }
            }
        }
    }

    private bool TooClose(Vector3 p, float s)
    {
        // any other stretch of the lap (more than 90 m away along it) within a wall-plus-margin of this spot rules it out
        var m = Model;
        for (int i = 0; i < m.Count; i++)
        {
            float ds = Math.Abs(m.S[i] - s);
            ds = Math.Min(ds, m.Length - ds);
            if (ds < 90f) continue;
            float dx = m.X[i] - p.X, dz = m.Z[i] - p.Z;
            float need = m.Half[i] + 9f;
            if (dx * dx + dz * dz < need * need) return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ item boxes

    private void BuildItemBoxes()
    {
        var m = Model;
        var boxes = m.Data.ItemBoxes;
        if (boxes.Length == 0) return;
        BoxPos = new Vector3[boxes.Length];
        BoxRisky = new bool[boxes.Length];
        var mesh = new MgMesh();
        mesh.Box(new Vector3(0.9f, 0.9f, 0.9f), Vector3.Zero, Colors.White);
        mesh.Box(new Vector3(0.96f, 0.96f, 0.2f), Vector3.Zero, new Color("FFC93C"));
        mesh.Box(new Vector3(0.2f, 0.96f, 0.96f), Vector3.Zero, new Color("FFC93C"));
        mesh.Sphere(0.2f, new Vector3(0, 0.55f, 0), new Color("FFC93C"), null, 8);
        var mm = Mg.Multi(mesh.Build(), boxes.Length, Mg.Mat("mg_toon", ("shade_value", 0.9f)), "ItemBoxes");
        for (int i = 0; i < boxes.Length; i++)
        {
            float s = m.SAtU(boxes[i].U);
            var pl = m.PositionAt(s, boxes[i].Lateral * m.PositionAt(s, 0).Half);
            BoxPos[i] = new Vector3(pl.X, pl.Y + 1.15f, pl.Z);
            BoxRisky[i] = boxes[i].Risky;
            var tint = boxes[i].Risky ? new Color("F2364B") : new Color("FFFFFF");
            mm.Multimesh.SetInstanceColor(i, Mg.Lin(tint));
        }
        Boxes = mm;
        Root.AddChild(mm);
    }

    /// <summary>Spins and bobs the item boxes (call every frame).</summary>
    public void AnimateBoxes(double time)
    {
        if (Boxes is null) return;
        for (int i = 0; i < BoxPos.Length; i++)
        {
            float bob = Mathf.Sin((float)time * 2.2f + i * 1.7f) * 0.12f;
            var basis = new Basis(Vector3.Up, (float)time * 1.6f + i).Rotated(Vector3.Right, 0.35f);
            Boxes.Multimesh.SetInstanceTransform(i, new Transform3D(basis, BoxPos[i] + new Vector3(0, bob, 0)));
        }
    }
}
