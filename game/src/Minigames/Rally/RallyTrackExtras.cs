using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Additive part of <see cref="RallyTrackScene"/>: tunnels (a roof, walls, ribs, a lit strip, hanging lamps and a portal at each end; the
/// colours follow the section's <c>lights</c> hint: warm workshop hall, cool brick flue, dark oven chute), and the fork signs in front of every
/// shortcut. The shortcut roads themselves are built by <c>BuildPiece</c> like the main road.
/// </summary>
public sealed partial class RallyTrackScene
{
    private static readonly Color MudC = new("7A5A3C"), SlushC = new("B7C4CF"), OilA = new("2B2438"), OilB = new("3A3050"), JellyA = new("FF6E8A"), JellyB = new("FF93A8"),
        PlateC = new("FFC93C"), HazardC = new("E8505B"), MetalC = new("9AA3B5");

    private void BuildExtras()
    {
        foreach (var piece in Model.Pieces) BuildTunnels(piece);
        foreach (var route in Model.Routes) BuildForkSign(route);
    }

    private readonly record struct TunnelStyle(Color Wall, Color WallB, Color Roof, Color Rib, Color Strip, bool Lamps, Color Lamp);

    private static TunnelStyle StyleOf(string lights, string sectionId) => lights switch
    {
        "warm" when sectionId == "works" => new TunnelStyle(new Color("F4E3C6"), new Color("E7CFA4"), new Color("D9B98A"), new Color("A9683A"), new Color("FFD58A"), true, new Color("FFC878")),
        "warm" => new TunnelStyle(new Color("5A3B30"), new Color("4B3027"), new Color("3A241E"), new Color("2A1A16"), new Color("FF9A3C"), true, new Color("FF8A2B")),
        "cool" => new TunnelStyle(new Color("9A4A3A"), new Color("8A4032"), new Color("6E3A33"), new Color("B8B2A8"), new Color("9EDCFF"), true, new Color("B8E6FF")),
        "dark" => new TunnelStyle(new Color("30283F"), new Color("282236"), new Color("201B2E"), new Color("3E3454"), new Color("6C5AD8"), false, new Color("8E7AFF")),
        _ => new TunnelStyle(new Color("5E5873"), new Color("524C66"), new Color("423C58"), new Color("7A7199"), new Color("FFE9B5"), true, new Color("FFE9B5")),
    };

    /// <summary>Roof, walls, ribs, light strips and portals over every stretch of a piece whose section has a ceiling.</summary>
    private void BuildTunnels(RallyTrackModel m)
    {
        var up = Vector3.Up;
        int segs = m.IsOpen ? m.Count - 1 : m.Count;
        float sinceRib = 99f, sinceLamp = 99f; int lampSide = 1;
        bool prevIn = false;
        for (int i = 0; i < segs; i++)
        {
            float s0 = m.S[i], s1 = i + 1 < m.Count ? m.S[i + 1] : m.Length;
            float u1 = i + 1 < m.Count ? m.U[i + 1] : m.Data.Points.Length;
            float um = (m.U[i] + u1) * 0.5f;
            int si = SectionIndexAt(m.Data, um);
            var sec = m.Data.Sections[si];
            bool inside = sec.Ceiling > 0 && m.HasGroundAtU(um) && s1 - s0 > 1e-3f;
            if (!inside) { prevIn = false; sinceRib = 99f; continue; }
            var st = StyleOf(sec.Lights, sec.Id);
            float c = sec.Ceiling;
            var pl0 = m.PositionAt(s0, 0); var pl1 = m.PositionAt(s1, 0);
            float h0 = pl0.Half, h1 = pl1.Half;
            var cu = up * c;
            var mesh = M(Layer.Decor, P(m, s0, 0));
            bool alt = (i / 3) % 2 == 0;
            // inside: roof (faces down), walls (face the road), outside: snowy roof and wall skin
            var inL = (P(m, s0, 1) - P(m, s0, 0)); inL = new Vector3(inL.X, 0, inL.Z).Normalized();
            // a vaulted bore: straight walls to half height, then a round arch to the crown; brick courses (rock in the cold halls)
            float wallTop = c * 0.5f;
            var prof = new List<(float Lat, float Y)> { (-1f, 0f), (-1f, wallTop) };
            const int arcN = 7;
            for (int k = 1; k <= arcN; k++) { float th = MathF.PI / 2 * k / arcN; prof.Add((-MathF.Cos(th), wallTop + (c - wallTop) * MathF.Sin(th))); }
            for (int k = arcN - 1; k >= 0; k--) { float th = MathF.PI / 2 * k / arcN; prof.Add((MathF.Cos(th), wallTop + (c - wallTop) * MathF.Sin(th))); }
            prof.Add((1f, 0f));
            bool rock = st.Lamp.B > 0.9f && st.Lamp.R < 0.8f || !st.Lamps;
            // an unpaved shortcut's bore: an ice cave over the frozen creek, a raw rock adit (with timber sets) on a dirt track
            bool iceCave = sec.Trail == "creek", adit = sec.Trail is "dirt" or "gravel" or "snowmobile";
            if (adit) rock = true;
            mesh.Surf = iceCave ? RallySurfaces.Ice : rock ? RallySurfaces.Rock : RallySurfaces.Cobbles;
            var centreS0 = P(m, s0, 0); var centreS1 = P(m, s1, 0);
            for (int k = 0; k + 1 < prof.Count; k++)
            {
                var (pa, pb) = (prof[k], prof[k + 1]);
                var q0a = P(m, s0, pa.Lat * h0) + up * pa.Y; var q0b = P(m, s0, pb.Lat * h0) + up * pb.Y;
                var q1b = P(m, s1, pb.Lat * h1) + up * pb.Y; var q1a = P(m, s1, pa.Lat * h1) + up * pa.Y;
                var mid4 = (q0a + q0b + q1a + q1b) / 4f;
                var inward = ((centreS0 + centreS1) / 2 + up * (wallTop * 0.7f)) - mid4;
                var col = iceCave ? (alt ? new Color("A9D8F2") : new Color("BFE4F8")).Lightened(k >= 2 ? 0.15f : 0f) with { A = 0.25f }
                    : adit ? (alt ? new Color("9C9488") : new Color("8D867C"))
                    : rock ? (alt ? new Color("C9CCD8") : new Color("B7BBCB")) : (alt ? st.Wall : st.WallB).Lightened(k >= 2 ? 0.45f : 0.35f);
                mesh.Quad(q0a, q0b, q1b, q1a, col, false, inward);
            }
            mesh.Surf = 0;
            // the outside
            float top = c + 1.1f;
            mesh.Surf = RallySurfaces.Snow;
            mesh.Quad(P(m, s0, -h0 - 1.0f) + up * top, P(m, s1, -h1 - 1.0f) + up * top, P(m, s1, h1 + 1.0f) + up * top, P(m, s0, h0 + 1.0f) + up * top, new Color("EEF4FF") with { A = 1f }, false, up);
            mesh.Quad(P(m, s0, -h0 - 1.0f) + up * top, P(m, s0, -h0) + cu, P(m, s1, -h1) + cu, P(m, s1, -h1 - 1.0f) + up * top, st.Roof.Lightened(0.1f), false, -inL + up);
            mesh.Quad(P(m, s0, h0) + cu, P(m, s0, h0 + 1.0f) + up * top, P(m, s1, h1 + 1.0f) + up * top, P(m, s1, h1) + cu, st.Roof.Lightened(0.1f), false, inL + up);
            mesh.Surf = 0;
            RockSkin(mesh, m, s0, s1, h0, h1, top, i);
            // light strips along the top corners
            var glow = M(Layer.Glow, P(m, s0, 0));
            foreach (int sd in new[] { -1, 1 })
            {
                var a0 = P(m, s0, sd * (h0 - 0.5f)) + up * (c - 0.35f); var a1 = P(m, s1, sd * (h1 - 0.5f)) + up * (c - 0.35f);
                glow.Quad(a0, a0 + up * 0.22f, a1 + up * 0.22f, a1, st.Strip, true, -inL * sd);
            }
            // warm lanterns every 9 m, alternating walls, and a festoon of fir garland over the vault every 16 m (no rib pillars); the art set's
            // wall lantern, fir rope and velvet bow when their glbs are there (procedural stand-ins otherwise)
            sinceRib += s1 - s0; sinceLamp += s1 - s0;
            if (sinceLamp >= 9f)
            {
                sinceLamp = 0; lampSide = -lampSide;
                float sm = (s0 + s1) / 2;
                var lp = P(m, sm, lampSide * (h0 - 0.35f)) + up * (wallTop * 0.95f);
                var warm = new Color("FFB35C");
                if (RallyProps.HasArt("deco_lantern_wall"))
                {
                    // the iron-and-glass wall lantern of the art set: plate on the wall, bracket (local +Z) out toward the road
                    const float ls = 1.7f;
                    var toRoad = -inL * lampSide;
                    var mount = P(m, sm, lampSide * (h0 - 0.05f)) + up * (wallTop * 0.95f + 0.55f);
                    var lx = up.Cross(toRoad).Normalized();
                    PutRaw("deco_lantern_wall", new Transform3D(new Basis(lx * ls, up * ls, toRoad * ls), mount));
                }
                else
                {
                    mesh.Cyl(0.04f, 0.04f, 0.5f, lp + up * 0.25f, Mg.Ink, 4);
                    M(Layer.Twinkle, lp).Sphere(0.3f, lp, warm, new Vector3(1, 1.25f, 1), 8);
                    mesh.Cyl(0.0f, 0.32f, 0.22f, lp + up * 0.42f, new Color("3A241E"), 8);
                }
                AddSite(lp - inL * lampSide * 0.4f, warm, 15f, 1.9f);
            }
            if (adit && sinceRib >= 3.6f)
            {
                // timber sets: two props against the walls and a cap beam under the crown, every 3.6 m, like an old woodcutters' adit
                sinceRib = 0;
                float sm = (s0 + s1) / 2; var hm = (h0 + h1) / 2;
                var pl = m.PositionAt(sm, 0);
                float yawT = Mathf.RadToDeg(MathF.Atan2(pl.Tx, pl.Tz));
                var wood = M(Layer.Decor, P(m, sm, 0));
                wood.Surf = RallySurfaces.Planks;
                var timber = (i % 3 == 0 ? new Color("6E5038") : new Color("7C5B40"));
                float postH = c * 0.82f;
                foreach (int sd in new[] { -1, 1 })
                {
                    var foot = P(m, sm, sd * (hm - 0.35f));
                    wood.Box(new Vector3(0.34f, postH, 0.34f), foot + up * (postH / 2), timber, new Vector3(0, yawT, 0));
                }
                var capL = P(m, sm, -(hm - 0.1f)) + up * postH; var capR = P(m, sm, hm - 0.1f) + up * postH;
                var capMid = (capL + capR) / 2 + up * 0.17f;
                wood.Box(new Vector3((capR - capL).Length() + 0.3f, 0.36f, 0.4f), capMid, timber.Darkened(0.08f), new Vector3(0, yawT, 0));
                wood.Surf = 0;
            }
            if (!adit && !iceCave && sinceRib >= 16f)
            {
                sinceRib = 0;
                float sm = (s0 + s1) / 2; var hm = (h0 + h1) / 2;
                if (RallyProps.HasArt("deco_tunnel_garland"))
                {
                    // the fir rope of the art set strung over the vault, one segment per profile edge (stretched to the edge), a velvet bow
                    // at the crown facing the oncoming karts
                    const float gs = 1.5f;
                    for (int k = 2; k + 1 < prof.Count - 2; k++)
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
                    PutRaw("deco_tunnel_bow", new Transform3D(new Basis(bx * 2.2f, up * 2.2f, facing * 2.2f), P(m, sm, 0) + up * (c - 0.3f) - facing * 0.15f));
                }
                else
                {
                    var wire = M(Layer.Decor, P(m, sm, 0)); var bulbs = M(Layer.Twinkle, P(m, sm, 0));
                    for (int k = 2; k + 1 < prof.Count - 2; k++)
                    {
                        var pa = prof[k]; var pb = prof[k + 1];
                        var a = P(m, sm, pa.Lat * (hm - 0.2f)) + up * (pa.Y - 0.18f); var b = P(m, sm, pb.Lat * (hm - 0.2f)) + up * (pb.Y - 0.18f);
                        var d = b - a; float len = d.Length(); if (len < 0.01f) continue;
                        var z = d / len; var x = z.Cross(up).Normalized(); var y = z.Cross(x);
                        wire.Add(new BoxMesh { Size = new Vector3(0.34f, 0.3f, len * 1.06f) }, new Transform3D(new Basis(x, y, z), (a + b) / 2), k % 2 == 0 ? new Color("1F4D2B") : new Color("2A6A38"));
                        Bulb(bulbs, (a + b) / 2 - up * 0.2f, 0.08f, Fairy[(k + (int)sm) % Fairy.Length]);
                    }
                    var crown = P(m, sm, 0) + up * (c - 0.45f);
                    wire.Sphere(0.28f, crown, new Color("D8362F"), new Vector3(1.6f, 0.9f, 0.8f), 8);
                }
            }
            if (!prevIn && !iceCave) Portal(m, s0, h0, c, st, flip: true, adit);
            bool nextIn = false;
            if (i + 1 < segs)
            {
                float uN = (m.U[i + 1] + (i + 2 < m.Count ? m.U[i + 2] : m.Data.Points.Length)) * 0.5f;
                var sN = m.Data.Sections[SectionIndexAt(m.Data, uN)];
                nextIn = sN.Ceiling > 0 && m.HasGroundAtU(uN);
            }
            if (!nextIn && !(i + 1 >= segs && !m.IsOpen) && !iceCave) Portal(m, s1, h1, c, st, flip: false, adit);
            prevIn = true;
        }
    }

    /// <summary>The outer face of a tunnel or gallery: three rock strata that step back as they rise, each with a snow ledge, cold grey stone
    /// (the cobble texture) with a wobbling face, instead of one flat painted wall.</summary>
    private void RockSkin(MgMesh mesh, RallyTrackModel m, float s0, float s1, float h0, float h1, float top, int i)
    {
        var up = Vector3.Up;
        float[] push = { 2.7f, 1.7f, 0.9f };                  // how far each stratum stands out from the roof edge
        static float Wob(float s, int k) => 0.38f * MathF.Sin(s * 0.21f + k * 2.1f) + 0.22f * MathF.Sin(s * 0.53f + k) + 0.1f * MathF.Sin(s * 1.37f + k * 0.7f);
        var rockA = new Color("B9BCC8"); var rockB = new Color("CCCDD6");
        for (int side = -1; side <= 1; side += 2)
        {
            var outward = (P(m, s0, side * (h0 + 2f)) - P(m, s0, side * h0)); outward = new Vector3(outward.X, 0, outward.Z).Normalized();
            for (int k = 0; k < 3; k++)
            {
                float y0 = top * k / 3f, y1 = top * (k + 1) / 3f;
                float o0 = push[k], o1 = push[k];
                float a0 = h0 + o0 + Wob(s0, k), a1 = h1 + o1 + Wob(s1, k);
                var col = (k + (i / 4)) % 2 == 0 ? rockA : rockB;
                // the face of the stratum (runs from the foot of this stratum up to its ledge)
                mesh.Surf = RallySurfaces.Rock;
                var p00 = P(m, s0, side * a0) + up * y0; var p01 = P(m, s1, side * a1) + up * y0;
                var p10 = P(m, s0, side * a0) + up * y1; var p11 = P(m, s1, side * a1) + up * y1;
                if (side < 0) mesh.Quad(p00, p01, p11, p10, col.Darkened(0.04f * k), false, -outward);
                else mesh.Quad(p01, p00, p10, p11, col.Darkened(0.04f * k), false, outward);
                // the snow ledge on top, running back to the next stratum
                float b0 = k < 2 ? h0 + push[k + 1] + Wob(s0, k + 1) : h0 + 1.0f, b1 = k < 2 ? h1 + push[k + 1] + Wob(s1, k + 1) : h1 + 1.0f;
                mesh.Surf = RallySurfaces.Snow;
                var l00 = P(m, s0, side * a0) + up * (y1 + 0.05f); var l01 = P(m, s1, side * a1) + up * (y1 + 0.05f);
                var l10 = P(m, s0, side * b0) + up * (y1 + 0.05f); var l11 = P(m, s1, side * b1) + up * (y1 + 0.05f);
                if (side < 0) mesh.Quad(l00, l01, l11, l10, new Color("F2F6FF"), false, up);
                else mesh.Quad(l01, l00, l10, l11, new Color("F2F6FF"), false, up);
            }
        }
        mesh.Surf = 0;
    }

    /// <summary>A frame in the mouth of a tunnel: two pillars with the hall colours, a lintel with bunting and lamps.</summary>
    private void Portal(RallyTrackModel m, float s, float half, float c, TunnelStyle st, bool flip, bool adit = false)
    {
        if (adit) { TimberPortal(m, s, half, c, flip); return; }
        var up = Vector3.Up;
        var pl = m.PositionAt(s, 0);
        var fwd = new Vector3(pl.Tx, 0, pl.Tz) * (flip ? -1 : 1);
        var right = new Vector3(-pl.Tz, 0, pl.Tx);
        var centre = new Vector3(pl.X, pl.Y, pl.Z) + fwd * 0.2f;
        // the decorated frame of the art set: hall (the works), oven, flue or mill by the tunnel's lighting
        string portal = st.Lamp.R > 0.95f && st.Lamp.G > 0.75f && st.Lamp.B < 0.6f ? "wk_portal_hall" : st.Lamp.R < 0.8f && st.Lamp.B > 0.9f ? "wk_portal_flue" : st.Lamp.R > 0.5f && st.Lamp.B > 0.9f ? "wk_portal_mill" : "wk_portal_oven";
        var art = RallyProps.Get(portal);
        if (art.FromGlb)
        {
            float sx = (half * 2 + 3f) / Math.Max(1f, art.Size.X), sy = (c + 1.6f) / Math.Max(1f, art.Size.Y);
            Put(portal, centre, Mathf.Atan2(-fwd.X, -fwd.Z) + Mathf.Pi, sy, null, sx / sy);
            return;
        }
        var mesh = M(Layer.Decor, centre);
        float yawDeg = Mathf.RadToDeg(Mathf.Atan2(-right.Z, right.X));
        for (int sd = -1; sd <= 1; sd += 2)
        {
            var p = centre + right * sd * (half + 0.9f);
            for (int k = 0; k < 6; k++) mesh.Box(new Vector3(1.8f, c / 6f + 0.4f, 1.8f), p + up * (c / 12f + k * c / 6f + 0.2f), k % 2 == 0 ? Mg.Red : Mg.Snow, new Vector3(0, yawDeg, 0));
        }
        mesh.Box(new Vector3(half * 2 + 4.4f, 1.5f, 2f), centre + up * (c + 0.3f), st.Rib, new Vector3(0, yawDeg, 0));
        mesh.Box(new Vector3(half * 2 + 4.6f, 0.35f, 2.2f), centre + up * (c + 1.1f), Mg.Snow, new Vector3(0, yawDeg, 0));
        int lamps = Math.Max(5, (int)(half * 2 / 2.4f));
        var bulbs = M(Layer.Twinkle, centre);
        for (int k = 0; k < lamps; k++)
        {
            float f = (k + 0.5f) / lamps;
            var lp = centre + right * (-half + 2 * half * f) + fwd * 1.1f + up * (c - 0.4f);
            bulbs.Sphere(0.22f, lp, Fairy[k % Fairy.Length], null, 6);
        }
        AddSite(centre + fwd * 2f + up * (c - 1f), st.Lamp, 20f, 2.0f);
    }

    /// <summary>The mouth of an adit on a dirt shortcut: the art set's timber portal when its glb is there, otherwise two log posts, a cap log with
    /// a snow load, diagonal braces and a hanging lantern.</summary>
    private void TimberPortal(RallyTrackModel m, float s, float half, float c, bool flip)
    {
        var up = Vector3.Up;
        var pl = m.PositionAt(s, 0);
        var fwd = new Vector3(pl.Tx, 0, pl.Tz) * (flip ? -1 : 1);
        var right = new Vector3(-pl.Tz, 0, pl.Tx);
        var centre = new Vector3(pl.X, pl.Y, pl.Z) + fwd * 0.3f;
        var art = RallyProps.Get("wk_portal_timber");
        if (art.FromGlb)
        {
            float sx = (half * 2 + 3f) / Math.Max(1f, art.Size.X), sy = (c + 1.6f) / Math.Max(1f, art.Size.Y);
            Put("wk_portal_timber", centre, Mathf.Atan2(-fwd.X, -fwd.Z) + Mathf.Pi, sy, null, sx / sy);
            AddSite(centre + fwd * 1.5f + up * (c - 1f), new Color("FFB35C"), 12f, 1.4f);
            return;
        }
        var mesh = M(Layer.Decor, centre);
        mesh.Surf = RallySurfaces.Planks;
        float yawDeg = Mathf.RadToDeg(Mathf.Atan2(-right.Z, right.X));
        var log = new Color("6A4B34");
        foreach (int sd in new[] { -1, 1 })
        {
            var p = centre + right * sd * (half + 0.5f);
            mesh.Cyl(0.36f, 0.42f, c + 0.6f, p + up * ((c + 0.6f) / 2), log, 10);
            var brace0 = p + up * (c - 1.4f); var brace1 = centre + right * sd * (half - 1.1f) + up * (c + 0.1f);
            Brace(mesh, brace0, brace1);
        }
        mesh.Cyl(0.4f, 0.4f, half * 2 + 2.4f, centre + up * (c + 0.45f), log.Darkened(0.1f), 10, new Vector3(0, yawDeg, 90));
        mesh.Surf = RallySurfaces.Snow;
        mesh.Sphere(1f, centre + up * (c + 0.85f), new Color("F1F6FF"), new Vector3(half + 1.1f, 0.28f, 0.55f), 12);
        mesh.Surf = 0;
        var lp = centre + up * (c - 0.5f) + fwd * 0.5f;
        M(Layer.Twinkle, lp).Sphere(0.24f, lp, new Color("FFB35C"), new Vector3(1, 1.3f, 1), 8);
        AddSite(lp + fwd * 0.6f, new Color("FFB35C"), 12f, 1.4f);
    }

    // ------------------------------------------------------------------ fork signs

    private readonly List<(Label3D Label, string Zh, string En)> _signLabels = new();

    private void BuildForkSign(RallyTrackModel route)
    {
        var r = route.Route;
        if (r is null) return;
        var main = Model;
        float sFork = main.SAtU(r.FromU);
        var up = Vector3.Up;
        // a board on two posts a little before the fork, on the side the shortcut leaves on
        float sSign = sFork - 26f;
        var routeStart = route.PositionAt(0, 0);
        var mainAtFork = main.PositionAt(sFork, 0);
        float lateral = (routeStart.X - mainAtFork.X) * (-mainAtFork.Tz) + (routeStart.Z - mainAtFork.Z) * mainAtFork.Tx;
        var routeEnd = route.PositionAt(Math.Min(route.Length, 60f), 0);
        float latEnd = (routeEnd.X - mainAtFork.X) * (-mainAtFork.Tz) + (routeEnd.Z - mainAtFork.Z) * mainAtFork.Tx;
        int sgn = latEnd >= 0 ? 1 : -1;
        var pl = main.PositionAt(sSign, 0);
        var basePos = P(main, sSign, sgn * (pl.Half + 2.6f));
        var tan = new Vector3(pl.Tx, 0, pl.Tz);
        var col = r.Kind switch { "jump" => new Color("38B6FF"), "factory" => new Color("FF8A1F"), "tunnel" => new Color("8A5CF6"), _ => new Color("27B36A") };
        string signArt = r.Kind switch { "jump" => "wk_sign_fork_floe_hop", "factory" => "wk_sign_fork_molasses_mill", "tunnel" => "wk_sign_fork_oven_express", _ => "wk_sign_fork_chute" };
        // an unpaved shortcut is announced by a hand-painted board on a rough post, not a workshop sign
        bool trail = Array.Exists(route.Data.Sections, x => x.Trail != "");
        if (trail && RallyProps.HasArt("wk_trail_sign")) signArt = "wk_trail_sign";
        var art = RallyProps.Get(signArt);
        float yaw = Mathf.Atan2(-tan.X, -tan.Z) + Mathf.Pi;          // the board faces the oncoming karts
        if (art.FromGlb) { Put(signArt, basePos, Mathf.Atan2(-tan.X, -tan.Z), 1f); }
        else
        {
            var mesh = M(Layer.Decor, basePos);
            var side = new Vector3(-tan.Z, 0, tan.X);
            foreach (float o in new[] { -1.7f, 1.7f }) mesh.Cyl(0.12f, 0.14f, 5f, basePos + side * o + up * 2.5f, Mg.WoodDark, 6);
            var bc = basePos + up * 3.9f;
            float yd = Mathf.RadToDeg(Mathf.Atan2(-side.Z, side.X));
            mesh.Box(new Vector3(4.2f, 2.2f, 0.28f), bc, col, new Vector3(0, yd, 0));
            mesh.Box(new Vector3(4.5f, 0.3f, 0.4f), bc + up * 1.2f, Mg.Snow, new Vector3(0, yd, 0));
            // arrow: a triangle pointing toward the side the shortcut leaves on
            var face = -tan * 0.18f;
            var ac = bc + face * 0.2f;
            var dir = side * sgn;
            M(Layer.Glow, basePos).Quad(ac + dir * 1.3f + face, ac - dir * 0.2f + up * 0.7f + face, ac - dir * 0.2f - up * 0.7f + face, ac + dir * 1.3f + face, new Color("FFF6E5"), true, null);
            mesh.Box(new Vector3(1.4f, 0.4f, 0.2f), ac - dir * 0.9f + face, new Color("FFF6E5"), new Vector3(0, yd, 0));
        }
        var lbl = new Label3D
        {
            Text = r.NameEn, Font = Mg.Font, FontSize = 64, PixelSize = 0.009f, Modulate = Colors.White, OutlineSize = 10, OutlineModulate = Mg.Ink,
            Position = basePos + up * (signArt == "wk_trail_sign" ? art.Height + 0.45f : 4.6f) - tan * 0.35f, Rotation = new Vector3(0, yaw, 0), NoDepthTest = false, Shaded = false, DoubleSided = true,
        };
        Root.AddChild(lbl);
        _signLabels.Add((lbl, r.NameZh, r.NameEn));
        AddSite(basePos + up * 5.6f, col.Lightened(0.3f), 12f, 1.0f);
    }

    /// <summary>Signs follow the language setting (call when the language changes or once per scene).</summary>
    public void UpdateLanguage()
    {
        foreach (var (l, zh, en) in _signLabels) l.Text = I18n.Pick(en, zh);
    }
}
