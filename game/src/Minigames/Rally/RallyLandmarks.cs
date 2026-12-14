using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The giant landmarks of the track data (<c>landmarks[]</c>): Santa, the tree, the glass toy factory, the rocket sleigh, the lake lodge, the
/// gingerbread bakery. When a glb of the prop registry exists (<c>landmark_santa.glb</c> ...) it is placed at the landmark's position and heading;
/// until then each one is composed here from primitives and the existing deco pieces (docs/RALLY_PROPS.md has the sizes the real art should keep).
/// </summary>
public sealed partial class RallyTrackScene
{
    public int LandmarkCount { get; private set; }

    /// <summary>A little transform-aware builder: local coordinates (x right, y up, z forward = the figure's front) into world space.</summary>
    private sealed class LM
    {
        public readonly Vector3 O; public readonly Basis B; public readonly MgMesh Solid, Glow, Twink;
        public LM(Vector3 o, float yaw, MgMesh solid, MgMesh glow, MgMesh twink) { O = o; B = new Basis(Vector3.Up, yaw); Solid = solid; Glow = glow; Twink = twink; }
        public Vector3 W(Vector3 l) => O + B * l;
        private Basis Rot(Vector3? deg) => deg is { } r ? B * Basis.FromEuler(new Vector3(Mathf.DegToRad(r.X), Mathf.DegToRad(r.Y), Mathf.DegToRad(r.Z))) : B;
        public void Box(Vector3 size, Vector3 l, Color c, Vector3? deg = null) => Solid.Add(new BoxMesh { Size = size }, new Transform3D(Rot(deg), W(l)), c);
        public void Cyl(float rt, float rb, float h, Vector3 l, Color c, int segs = 14, Vector3? deg = null) =>
            Solid.Add(new CylinderMesh { TopRadius = rt, BottomRadius = rb, Height = h, RadialSegments = segs, Rings = 1 }, new Transform3D(Rot(deg), W(l)), c);
        public void Ball(float r, Vector3 l, Color c, Vector3? scale = null, int segs = 14, MgMesh? into = null) =>
            (into ?? Solid).Add(new SphereMesh { Radius = r, Height = r * 2, RadialSegments = segs, Rings = Math.Max(4, segs / 2) }, new Transform3D(Rot(null) * Basis.FromScale(scale ?? Vector3.One), W(l)), c);
        public void Cone(float r, float h, Vector3 l, Color c, int segs = 14) => Cyl(0.02f, r, h, l, c, segs);
        public void Prism(Vector3 size, Vector3 l, Color c, Vector3? deg = null) => Solid.Add(new PrismMesh { Size = size, LeftToRight = 0.5f }, new Transform3D(Rot(deg), W(l)), c);
        public void Window(Vector3 size, Vector3 l, Color c) => Glow.Add(new BoxMesh { Size = size }, new Transform3D(Rot(null), W(l)), c);
        public void Lamp(float r, Vector3 l, Color c) => Ball(r, l, c, null, 8, Twink);
    }

    private LM Landmark(float x, float y, float z, float heading, string id)
    {
        var o = new Vector3(x, y, z);
        // local -Z is the front of the figure; heading 0 faces north (-Z), clockwise
        return new LM(o, -heading, M(Layer.Decor, o), M(Layer.Glow, o), M(Layer.Twinkle, o));
    }

    private static readonly string[] SantaPieces = ["wk_santa_body", "wk_santa_boots", "wk_santa_chimney", "wk_santa_sack_tunnel", "wk_santa_sleeve_arm", "wk_santa_wave_arm", "wk_santa_belt_ramp"];

    /// <summary>Places a landmark piece and keeps dressing out of its footprint (a row of circles covering the rotated bounds).</summary>
    private void PutLandmarkPiece(string stem, RallyProp art, float x, float gy, float z, float yaw, bool instance = true)
    {
        if (instance) Put(stem, new Vector3(x, gy, z), yaw, 1f);
        var b = art.Bounds;
        var basis = new Basis(Vector3.Up, yaw);
        float w = b.Size.X, d = b.Size.Z;
        float r = Math.Max(3f, Math.Min(w, d) * 0.5f);
        int nx = Math.Max(1, (int)MathF.Ceiling(w / (r * 1.4f))), nz = Math.Max(1, (int)MathF.Ceiling(d / (r * 1.4f)));
        for (int i = 0; i < nx; i++)
            for (int j = 0; j < nz; j++)
            {
                var local = new Vector3(b.Position.X + (i + 0.5f) * w / nx, 0, b.Position.Z + (j + 0.5f) * d / nz);
                var wp = new Vector3(x, gy - 2, z) + basis * local;
                _zones.Add((wp, r * 1.05f));
            }
    }

    /// <summary>A copy of the belt ramp's mesh with every vertex moved onto the track's ground (<see cref="SantaBeltDrape"/>).</summary>
    private Mesh DrapeBelt(Mesh src, Vector3 origin, float yaw)
    {
        var mesh = new ArrayMesh();
        float worst = 0;
        for (int s = 0; s < src.GetSurfaceCount(); s++)
        {
            var arrays = src.SurfaceGetArrays(s);
            var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var pts = new System.Numerics.Vector3[verts.Length];
            for (int i = 0; i < verts.Length; i++) pts[i] = new System.Numerics.Vector3(verts[i].X, verts[i].Y, verts[i].Z);
            var off = SantaBeltDrape.Offsets(Model, new System.Numerics.Vector3(origin.X, origin.Y, origin.Z), yaw, pts);
            for (int i = 0; i < verts.Length; i++) { verts[i].Y += off[i]; worst = Math.Max(worst, Math.Abs(off[i])); }
            arrays[(int)Mesh.ArrayType.Vertex] = verts;
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            mesh.SurfaceSetMaterial(s, src.SurfaceGetMaterial(s));
        }
        Log.Info("rally", $"santa belt ramp draped onto the road: vertices moved up to {worst:0.00} m");
        return mesh;
    }

    private void BuildLandmarks()
    {
        IndexRoads();
        foreach (var l in Model.Data.Landmarks)
        {
            float gy = l.Y;
            string stem = l.Kind switch
            {
                "santa" => "landmark_santa", "workshop" => "landmark_factory", "christmasTree" => "landmark_tree", "rocketSleigh" => "landmark_sleigh",
                "lakeLodge" => "landmark_lodge", "gingerbreadVillage" => "landmark_bakery", _ => "landmark_" + l.Kind,
            };
            if (l.Kind == "santa")
            {
                // Santa: seven pieces sharing one origin (body, boots, chimney, sack tunnel, sleeve arm, waving arm, belt ramp)
                bool any = false;
                // the pieces are fitted to the road's plan: on the mirrored track they are mirrored with it (RallyMirrorMesh)
                bool mir = Model.Data.Id.EndsWith("-mirror", StringComparison.Ordinal);
                foreach (var basePiece in SantaPieces)
                {
                    if (!RallyProps.Get(basePiece).FromGlb) continue;
                    string piece = RallyMirrorMesh.Name(basePiece, mir);
                    var pa = RallyProps.Get(piece);
                    any = true;
                    float pyaw = -l.Heading + Mathf.Pi;
                    // Santa's waving arm rocks at the shoulder (the Arm node of the art, +-0.29 rad)
                    if (basePiece == "wk_santa_wave_arm" && RallyProps.GetParts(basePiece, "Arm") is { } pm && pm.Parts.TryGetValue("Arm", out var arm))
                    {
                        var root = new Node3D { Name = "SantaWave", Position = new Vector3(l.X, gy, l.Z), Rotation = new Vector3(0, pyaw, 0) };
                        Root.AddChild(root);
                        var stat = pm.Static is null ? null : mir ? RallyMirrorMesh.Mirror(pm.Static) : pm.Static;
                        if (stat is not null) root.AddChild(new MeshInstance3D { Mesh = stat, CastShadow = GeometryInstance3D.ShadowCastingSetting.On });
                        var pivot = mir ? RallyMirrorMesh.Pivot(arm.Pivot) : arm.Pivot;
                        var armNode = new MeshInstance3D { Name = "Arm", Mesh = mir ? RallyMirrorMesh.Mirror(arm.Mesh) : arm.Mesh, Transform = pivot, CastShadow = GeometryInstance3D.ShadowCastingSetting.On };
                        root.AddChild(armNode);
                        _elementUpdaters.Add(t => armNode.Transform = pivot * new Transform3D(new Basis(Vector3.Right, 0.29f * MathF.Sin(3f * t)), Vector3.Zero));
                        PutLandmarkPiece(piece, pa, l.X, gy, l.Z, pyaw, instance: false);
                        continue;
                    }
                    if (basePiece == "wk_santa_belt_ramp" && !PartyElephant.Game.Minigames.Shared.KartAvatarSeat.FitOld)
                    {
                        // the deck was modelled on the first layout of the road: drape it onto the ground the karts drive on (SantaBeltDrape)
                        string draped = piece + "_draped";
                        RallyProps.Register(draped, new RallyProp { Name = draped, Near = DrapeBelt(pa.Near, new Vector3(l.X, gy, l.Z), pyaw), Bounds = pa.Bounds, FromGlb = true });
                        Put(draped, new Vector3(l.X, gy, l.Z), pyaw, 1f);
                        PutLandmarkPiece(piece, pa, l.X, gy, l.Z, pyaw, instance: false);
                        continue;
                    }
                    PutLandmarkPiece(piece, pa, l.X, gy, l.Z, pyaw);
                }
                if (any) { LandmarkCount++; continue; }
            }
            if (l.Kind == "gingerbreadWindmill" && BuildWindmill(l)) { LandmarkCount++; continue; }     // RallyCritterViews.cs: turning sails
            var art = RallyProps.Get(stem);
            if (art.FromGlb)
            {
                PutLandmarkPiece(stem, art, l.X, gy, l.Z, -l.Heading + Mathf.Pi);
                LandmarkCount++;
                continue;
            }
            switch (l.Kind)
            {
                case "santa": Santa(l); break;
                case "christmasTree": Tree(l); break;
                case "workshop": Factory(l); break;
                case "rocketSleigh": Sleigh(l); break;
                case "lakeLodge": Lodge(l); break;
                case "gingerbreadVillage": Bakery(l); break;
                default: continue;
            }
            LandmarkCount++;
        }
    }

    // ------------------------------------------------------------------ Santa

    private void Santa(RallyLandmark l)
    {
        float sc = l.Height / 43f;
        var m = Landmark(l.X, 0, l.Z, l.Heading, l.Id);
        float baseY(float lx, float lz) => Terrain.Height(m.W(new Vector3(lx, 0, lz)).X, m.W(new Vector3(lx, 0, lz)).Z);
        var coat = new Color("D8283C"); var coatD = new Color("B01F32"); var fur = new Color("FFFFFF"); var skin = new Color("FFC9A8"); var boot = new Color("2B2230"); var gold = new Color("FFC93C");
        float gx = 12.5f * sc;           // the legs stand either side of the road (the road is 16 wide and passes between them)
        _zones.Add((new Vector3(l.X, -50, l.Z), 26f * sc));
        foreach (int side in new[] { -1, 1 })
        {
            float gyBoot = baseY(side * gx, 0) - 0.5f;
            var b = new LM(new Vector3(m.O.X, gyBoot, m.O.Z), m.B.GetEuler().Y, m.Solid, m.Glow, m.Twink);
            b.Box(new Vector3(8.5f, 3.2f, 15f) * sc, new Vector3(side * gx, 1.6f * sc, -2.2f * sc), boot);                       // boot with toe forward
            b.Ball(4.7f * sc, new Vector3(side * gx, 3.2f * sc, -8.6f * sc), boot, new Vector3(1f, 0.55f, 1f));
            b.Box(new Vector3(9.4f, 1.2f, 15.6f) * sc, new Vector3(side * gx, 0.3f * sc, -2.2f * sc), new Color("F4F6FA"));       // white sole
            b.Cyl(4.6f * sc, 5.0f * sc, 6f * sc, new Vector3(side * gx, 6.4f * sc, 3.6f * sc), boot, 16);                          // boot shaft
            b.Cyl(5.4f * sc, 5.4f * sc, 1.8f * sc, new Vector3(side * gx, 9.8f * sc, 3.6f * sc), fur, 16);                        // fur cuff
            b.Cyl(4.6f * sc, 5.0f * sc, 17f * sc, new Vector3(side * gx, 18.7f * sc, 3.6f * sc), coat, 16);                        // trouser leg
        }
        float baseHeight = 27.5f * sc;
        // the coat: a wide hem over the hips, belly, chest, shoulders
        var o = new Vector3(m.O.X, Math.Max(baseY(0, 0), l.Y - 6) , m.O.Z);
        float roadY = Model.PositionAt(Model.SAtU(88.5f), 0).Y;
        float top = Math.Max(roadY + 7.5f, baseHeight);
        var t = new LM(new Vector3(m.O.X, 0, m.O.Z), m.B.GetEuler().Y, m.Solid, m.Glow, m.Twink);
        float hem = top;
        t.Cyl(14.5f * sc, 15.5f * sc, 3.2f * sc, new Vector3(0, hem, 0), fur, 24);                                                // fur hem of the coat
        t.Cyl(13f * sc, 14.5f * sc, 8f * sc, new Vector3(0, hem + 5.6f * sc, 0), coat, 24);
        t.Ball(12.5f * sc, new Vector3(0, hem + 10f * sc, -3.5f * sc), coat, new Vector3(1.05f, 0.95f, 1.0f), 20);               // the round belly
        t.Cyl(13.2f * sc, 13.2f * sc, 2.4f * sc, new Vector3(0, hem + 8.4f * sc, 0), boot, 24);                                   // belt
        // split gold buckle on the belly: two halves with the gap between them
        foreach (int hs in new[] { -1, 1 })
        {
            t.Box(new Vector3(2.8f, 5.5f, 1.2f) * sc, new Vector3(hs * 2.3f * sc, hem + 8.4f * sc, -15.4f * sc), gold);
            t.Box(new Vector3(1.0f, 3.6f, 1.4f) * sc, new Vector3(hs * 2.3f * sc, hem + 8.4f * sc, -15.8f * sc), new Color("FFE48A"));
        }
        t.Ball(11f * sc, new Vector3(0, hem + 16.5f * sc, 0), coat, new Vector3(1.15f, 0.8f, 0.95f), 20);                          // chest and shoulders
        for (int k = 0; k < 4; k++) t.Ball(0.9f * sc, new Vector3(0, hem + (11 + k * 1.6f) * sc, -14.7f * sc + k * 0.15f), boot, null, 8);   // coat buttons
        // head, beard, hat
        float hy = hem + 24f * sc;
        t.Ball(5.4f * sc, new Vector3(0, hy, -1.5f * sc), skin, new Vector3(1f, 1f, 0.95f), 18);
        t.Ball(6.4f * sc, new Vector3(0, hy - 3.2f * sc, -3.2f * sc), fur, new Vector3(1.05f, 1.15f, 0.85f), 18);                  // beard
        t.Ball(1.2f * sc, new Vector3(0, hy + 0.2f * sc, -6.6f * sc), new Color("F58A8A"), null, 10);                              // nose
        foreach (int es in new[] { -1, 1 })
        {
            t.Ball(0.75f * sc, new Vector3(es * 2.1f * sc, hy + 1.6f * sc, -6.2f * sc), boot, null, 8);
            t.Ball(1.6f * sc, new Vector3(es * 2.6f * sc, hy + 3.1f * sc, -5.4f * sc), fur, new Vector3(1.7f, 0.5f, 0.8f), 8);       // brows
            t.Ball(2.0f * sc, new Vector3(es * 3.4f * sc, hy - 0.8f * sc, -5.4f * sc), new Color("FFB0A0"), new Vector3(1f, 0.9f, 0.5f), 8);   // cheeks
        }
        t.Cyl(5.8f * sc, 6.0f * sc, 2.0f * sc, new Vector3(0, hy + 3.9f * sc, -1.5f * sc), fur, 20);                              // hat brim
        t.Cone(5.4f * sc, 9f * sc, new Vector3(0, hy + 8.8f * sc, -2.5f * sc), coat, 18);
        t.Ball(1.8f * sc, new Vector3(0, hy + 13.6f * sc, -9.5f * sc), fur, null, 12);                                              // pompom
        // arms: the left one down the side, the right one is the long sleeve ending over the road edge (the swinging mitten is the element)
        foreach (int side in new[] { -1, 1 })
        {
            float shoulderX = side * 11.5f * sc, shoulderY = hem + 17f * sc;
            t.Ball(3.4f * sc, new Vector3(shoulderX, shoulderY, 0), coat, null, 12);
            t.Cyl(3.0f * sc, 3.4f * sc, 14f * sc, new Vector3(shoulderX + side * 4.5f * sc, shoulderY - 6.5f * sc, -1.5f * sc), coat, 12, new Vector3(0, 0, -side * 18f));
            t.Cyl(3.6f * sc, 3.6f * sc, 1.8f * sc, new Vector3(shoulderX + side * 7.6f * sc, shoulderY - 13f * sc, -2.5f * sc), fur, 12, new Vector3(0, 0, -side * 18f));
            t.Ball(2.9f * sc, new Vector3(shoulderX + side * 8.3f * sc, shoulderY - 15.2f * sc, -2.5f * sc), new Color("F4F6FA"), null, 12);
        }
        // the sack: a big canvas bag lying where the ramp starts, mouth toward the road, presents spilling out
        var rampStart = Model.PositionAt(Model.SAtU(83.6f), 0);
        var sack = new LM(new Vector3(rampStart.X - 20f, rampStart.Y - 5f, rampStart.Z), 0, m.Solid, m.Glow, m.Twink);
        float sy = Terrain.Height(sack.O.X, sack.O.Z);
        sack = new LM(new Vector3(sack.O.X, sy, sack.O.Z), 0, m.Solid, m.Glow, m.Twink);
        sack.Ball(9f, new Vector3(0, 8f, 0), new Color("C9A06B"), new Vector3(1f, 1.15f, 1.25f), 18);
        sack.Cyl(5.2f, 6.5f, 2.6f, new Vector3(4f, 17.2f, 0), new Color("A9824F"), 14, new Vector3(0, 0, -50));
        sack.Cyl(5.6f, 5.6f, 0.9f, new Vector3(2.8f, 15.4f, 0), Mg.Red, 14, new Vector3(0, 0, -50));
        foreach (var (px, py, pz, c) in new[] { (7f, 1.5f, 3f, Mg.Pine), (9.5f, 1.2f, -2f, Mg.Ice), (6f, 1.6f, -6f, Mg.Gold), (11f, 1f, 4f, Mg.Pink) })
            sack.Solid.Add(new BoxMesh { Size = new Vector3(3f, 3f, 3f) }, new Transform3D(Basis.Identity, sack.W(new Vector3(px, py, pz))), c);
        _zones.Add((new Vector3(sack.O.X, sy, sack.O.Z), 12f));
        // glow: a warm light on the buckle so he reads at night
        AddSite(t.W(new Vector3(0, hem + 8.4f * sc, -17f * sc)), new Color("FFD58A"), 40f, 3.0f);
        _ = o;
    }

    // ------------------------------------------------------------------ the Christmas tree

    private void Tree(RallyLandmark l)
    {
        var m = Landmark(l.X, 0, l.Z, l.Heading, l.Id);
        float baseY = Terrain.Height(l.X, l.Z) - 0.3f;
        var t = new LM(new Vector3(l.X, baseY, l.Z), 0, m.Solid, m.Glow, m.Twink);
        float h = l.Height; _zones.Add((new Vector3(l.X, baseY - 10, l.Z), 14f));
        t.Cyl(2.4f, 3.4f, h * 0.18f, new Vector3(0, h * 0.09f, 0), new Color("6B4A33"), 12);
        int tiers = 9;
        var rng = new Random(Seed + 5);
        for (int k = 0; k < tiers; k++)
        {
            float f = k / (float)tiers;
            float r = 13.5f * (1f - f * 0.88f) + 1.2f, th = h * 0.2f;
            float y = h * (0.12f + f * 0.78f);
            var g = k % 2 == 0 ? new Color("1F7A4A") : new Color("25905A");
            t.Cone(r, th, new Vector3(0, y + th / 2, 0), g, 24);
            t.Cyl(0.02f, r * 0.62f, th * 0.45f, new Vector3(0, y + th * 0.78f, 0), new Color("F4FAFF"), 20);                         // snow on the tier
            // baubles round the rim and fairy lights on the points
            int n = (int)(8 + r * 1.6f);
            for (int b = 0; b < n; b++)
            {
                float a = b * Mathf.Tau / n + k * 0.5f;
                float rr = r * 0.93f;
                var p = new Vector3(MathF.Cos(a) * rr, y + th * 0.08f + (b % 2) * 0.2f, MathF.Sin(a) * rr);
                var c = Fairy[(b + k * 2) % Fairy.Length];
                if (b % 3 == 0) t.Lamp(0.42f + (float)rng.NextDouble() * 0.14f, p, c);
                else t.Ball(0.62f, p, new[] { Mg.Red, Mg.Gold, Mg.Ice, Mg.Grape, Mg.Pink }[(b + k) % 5], null, 8);
            }
        }
        // a spiral of light beads climbing the whole tree
        int beads = 220;
        for (int b = 0; b < beads; b++)
        {
            float f = b / (float)beads;
            float a = f * Mathf.Tau * 7.5f;
            float r = 13.2f * (1f - f * 0.9f) * 0.96f + 0.8f;
            t.Lamp(0.26f, new Vector3(MathF.Cos(a) * r, h * (0.14f + f * 0.82f), MathF.Sin(a) * r), Fairy[b % Fairy.Length]);
        }
        // the star
        var star = new MgMesh().Star(3.4f, 1.5f, 1.3f, Vector3.Zero, Mg.Gold, 5);
        t.Glow.Add(star.Build(), new Transform3D(Basis.Identity, t.W(new Vector3(0, h * 0.98f + 2.2f, 0))), Mg.Gold);
        t.Ball(2.2f, new Vector3(0, h * 0.98f + 2.2f, 0), new Color("FFF1B0"), null, 10, t.Glow);
        AddSite(t.W(new Vector3(0, h * 0.5f, 0)), new Color("FFD9A0"), 70f, 3.5f);
        // presents round the trunk
        var present = RallyProps.Get("deco_present_pile");
        for (int k = 0; k < 7; k++)
        {
            float a = k * Mathf.Tau / 7 + 0.3f;
            Put("deco_present_pile", t.W(new Vector3(MathF.Cos(a) * 8.5f, 0, MathF.Sin(a) * 8.5f)), a + 1.2f, 2.2f);
        }
        _ = present;
    }

    // ------------------------------------------------------------------ the glass toy factory

    private void Factory(RallyLandmark l)
    {
        // the footprint: the road samples of the three decks (sections works and tree), grown by 9 m
        float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue, y1 = 0, y0 = float.MaxValue;
        var d = Model.Data;
        for (int i = 0; i < Model.Count; i++)
        {
            float u = Model.U[i];
            if (u < 7f || u > 51f) continue;
            x0 = Math.Min(x0, Model.X[i]); x1 = Math.Max(x1, Model.X[i]); z0 = Math.Min(z0, Model.Z[i]); z1 = Math.Max(z1, Model.Z[i]);
            y1 = Math.Max(y1, Model.Y[i]); y0 = Math.Min(y0, Model.Y[i]);
        }
        if (x0 > x1) return;
        float m = 16f;
        x0 -= m; x1 += m; z0 -= m; z1 += m;
        float cx = (x0 + x1) / 2, cz = (z0 + z1) / 2, hx = (x1 - x0) / 2, hz = (z1 - z0) / 2;
        float groundY = Terrain.Height(cx, cz);
        float roofY = y1 + 12f;
        var b = Landmark(cx, groundY, cz, 0, l.Id);
        _zones.Add((new Vector3(cx, groundY - 5, cz), MathF.Sqrt(hx * hx + hz * hz) * 0.95f));
        var steel = new Color("DDE6F0"); var steelD = new Color("8C9AB0"); var red = new Color("D8283C");
        float frameH = roofY - groundY;
        // pillars at the corners and every ~30 m along the sides, with candy-cane stripes
        int nx = Math.Max(2, (int)MathF.Round(hx * 2 / 30f)), nz = Math.Max(2, (int)MathF.Round(hz * 2 / 30f));
        var cols = new List<Vector2>();
        for (int i = 0; i <= nx; i++) { float x = -hx + 2 * hx * i / nx; cols.Add(new Vector2(x, -hz)); cols.Add(new Vector2(x, hz)); }
        for (int j = 1; j < nz; j++) { float z = -hz + 2 * hz * j / nz; cols.Add(new Vector2(-hx, z)); cols.Add(new Vector2(hx, z)); }
        foreach (var c in cols)
        {
            int bands = (int)(frameH / 3f);
            for (int k = 0; k < bands; k++) b.Cyl(1.3f, 1.3f, frameH / bands, new Vector3(c.X, frameH / bands * (k + 0.5f), c.Y), k % 2 == 0 ? red : Mg.Snow, 10);
            b.Ball(1.6f, new Vector3(c.X, frameH + 0.5f, c.Y), Mg.Gold, null, 8);
        }
        // roof beams and the glass roof
        for (int i = 0; i <= nx; i++) b.Box(new Vector3(1.4f, 1.6f, hz * 2 + 4), new Vector3(-hx + 2 * hx * i / nx, frameH + 1f, 0), steelD);
        for (int j = 0; j <= nz; j++) b.Box(new Vector3(hx * 2 + 4, 1.4f, 1.4f), new Vector3(0, frameH + 1.9f, -hz + 2 * hz * j / nz), steelD);
        var glass = new Color("BFE3F7");
        b.Box(new Vector3(hx * 2 + 3, 0.25f, hz * 2 + 3), new Vector3(0, frameH + 0.4f, 0), glass with { A = 0.35f });
        // floor plates between the decks (the road itself is the floor): thin rims at 12 / 24 / 36 so it reads as three storeys from far
        foreach (float fy in new[] { 11f, 23f, 35f })
        {
            if (fy > y1 + 2) continue;
            float yy = fy - groundY - 0.4f;
            b.Box(new Vector3(hx * 2 + 4, 0.7f, 1.3f), new Vector3(0, yy, -hz), new Color("F1E3C8"));
            b.Box(new Vector3(hx * 2 + 4, 0.7f, 1.3f), new Vector3(0, yy, hz), new Color("F1E3C8"));
            b.Box(new Vector3(1.3f, 0.7f, hz * 2 + 4), new Vector3(-hx, yy, 0), new Color("F1E3C8"));
            b.Box(new Vector3(1.3f, 0.7f, hz * 2 + 4), new Vector3(hx, yy, 0), new Color("F1E3C8"));
            for (int k = 0; k < 20; k++)
            {
                float f = (k + 0.5f) / 20f;
                b.Lamp(0.35f, new Vector3(-hx + 2 * hx * f, yy + 0.7f, -hz + 0.9f), Fairy[k % Fairy.Length]);
                b.Lamp(0.35f, new Vector3(-hx + 2 * hx * f, yy + 0.7f, hz - 0.9f), Fairy[(k + 2) % Fairy.Length]);
            }
        }
        // hanging ribbon reels and a big banner on the outside of the long wall
        var rng = new Random(Seed + 9);
        for (int k = 0; k < 18; k++)
        {
            float rx = -hx * 0.9f + (float)rng.NextDouble() * hx * 1.8f, rz = -hz * 0.9f + (float)rng.NextDouble() * hz * 1.8f;
            float len = 5f + (float)rng.NextDouble() * 6f;
            var w = new Vector3(cx + rx, 0, cz + rz);
            if (Blocked(w.X, w.Z, roofY - len, len, 2f, false, 0) && false) continue;
            var col = Mg.Party[k % 6];
            b.Cyl(1.3f, 1.3f, 1.6f, new Vector3(rx, frameH - 1.2f, rz), col, 10, new Vector3(0, 0, 90));
            b.Box(new Vector3(0.35f, len, 1.2f), new Vector3(rx, frameH - 1.2f - len / 2, rz), col);
        }
        AddSite(b.W(new Vector3(0, frameH - 3, 0)), new Color("FFE2B0"), 90f, 3f);
    }

    // ------------------------------------------------------------------ rocket sleigh

    private void Sleigh(RallyLandmark l)
    {
        float baseY = Terrain.Height(l.X, l.Z);
        var m = Landmark(l.X, Math.Max(baseY, l.Y - 3f), l.Z, l.Heading, l.Id);
        _zones.Add((new Vector3(l.X, baseY - 5, l.Z), 13f));
        var red = new Color("D8283C"); var gold = new Color("FFC93C"); var steel = new Color("C4CCD8"); var dark = new Color("2A2140");
        // two runners with curled tips, a bench, a tall back, boosters beside the body, glowing exhausts pointing back
        foreach (int s in new[] { -1, 1 })
        {
            m.Box(new Vector3(0.7f, 0.7f, 20f), new Vector3(s * 4.2f, 0.7f, 0), steel);
            m.Ball(1.4f, new Vector3(s * 4.2f, 1.8f, -10f), steel, new Vector3(0.5f, 1f, 1f), 10);
            m.Box(new Vector3(0.6f, 2.4f, 0.6f), new Vector3(s * 4.2f, 2f, -4f), steel); m.Box(new Vector3(0.6f, 2.4f, 0.6f), new Vector3(s * 4.2f, 2f, 5f), steel);
            m.Cyl(1.5f, 1.5f, 12f, new Vector3(s * 6.4f, 3.6f, 3f), new Color("E8EDF5"), 14, new Vector3(90, 0, 0));      // booster
            m.Cone(1.5f, 3.8f, new Vector3(s * 6.4f, 3.6f, -4.9f), red, 14);
            m.Solid.Add(new CylinderMesh { TopRadius = 0.02f, BottomRadius = 1.5f, Height = 3.8f, RadialSegments = 14, Rings = 1 }, new Transform3D(m.B * Basis.FromEuler(new Vector3(Mathf.Pi / 2, 0, 0)), m.W(new Vector3(s * 6.4f, 3.6f, -6.8f))), red);
            // exhaust plume: glowing cones fading backwards
            for (int k = 0; k < 4; k++)
                m.Glow.Add(new CylinderMesh { TopRadius = 0.2f + k * 0.0f, BottomRadius = 1.3f - k * 0.28f, Height = 3.2f, RadialSegments = 10, Rings = 1 },
                    new Transform3D(m.B * Basis.FromEuler(new Vector3(Mathf.Pi / 2, 0, 0)), m.W(new Vector3(s * 6.4f, 3.6f, 9.4f + k * 2.4f))), k < 2 ? new Color("FFE9A0") : new Color("FF8A2B"));
            m.Lamp(0.5f, new Vector3(s * 6.4f, 5.4f, -1f), Fairy[(s + 3) % 6]);
        }
        m.Box(new Vector3(8.4f, 2.4f, 14f), new Vector3(0, 2.6f, 1f), red);
        m.Box(new Vector3(8.8f, 0.6f, 14.4f), new Vector3(0, 3.9f, 1f), gold);
        m.Box(new Vector3(7.2f, 3.6f, 1.6f), new Vector3(0, 5.6f, 7.8f), red);
        m.Ball(1.2f, new Vector3(0, 7.7f, 7.8f), gold, null, 10);
        m.Box(new Vector3(6f, 1.1f, 3f), new Vector3(0, 4.5f, 3.5f), new Color("8E5A3C"));
        for (int k = 0; k < 4; k++) m.Solid.Add(new BoxMesh { Size = new Vector3(2f, 2f, 2f) }, new Transform3D(m.B * Basis.FromEuler(new Vector3(0, k * 0.4f, 0)), m.W(new Vector3(-1.8f + k * 1.4f, 5.6f + (k % 2) * 0.3f, -2.4f - k * 0.3f))), Mg.Party[k + 1]);
        AddSite(m.W(new Vector3(0, 5f, 11f)), new Color("FFB05C"), 35f, 2.8f);
    }

    // ------------------------------------------------------------------ lodge and bakery

    private void Lodge(RallyLandmark l)
    {
        float baseY = Terrain.Height(l.X, l.Z);
        var m = Landmark(l.X, Math.Max(baseY, l.Y - 2f), l.Z, l.Heading, l.Id);
        _zones.Add((new Vector3(l.X, baseY - 5, l.Z), 12f));
        var wood = new Color("9A5B34"); var woodD = new Color("6E3F24"); var snow = Mg.Snow; var warm = new Color("FFC878");
        float w = 17f, d = 12f, wh = 7f;
        m.Box(new Vector3(w, wh, d), new Vector3(0, wh / 2, 0), wood);
        for (int k = 0; k < 6; k++) m.Box(new Vector3(w + 0.3f, 0.35f, d + 0.3f), new Vector3(0, 0.6f + k * 1.15f, 0), woodD);        // logs
        // steep roof: two slabs with snow and a ridge beam
        foreach (int s in new[] { -1, 1 })
        {
            m.Box(new Vector3(w + 2.2f, 0.6f, d * 0.62f + 1.4f), new Vector3(0, wh + 3.4f, s * d * 0.25f), new Color("5B3A2A"), new Vector3(s * 52f, 0, 0));
            m.Box(new Vector3(w + 2.4f, 0.5f, d * 0.62f + 1.5f), new Vector3(0, wh + 3.75f, s * d * 0.25f), snow, new Vector3(s * 52f, 0, 0));
        }
        m.Cyl(0.35f, 0.35f, w + 2.4f, new Vector3(0, wh + 6.1f, 0), woodD, 8, new Vector3(0, 0, 90));
        m.Box(new Vector3(2f, 4.2f, 2f), new Vector3(-w * 0.25f, wh + 4.4f, 2.5f), new Color("8A4032"));
        m.Box(new Vector3(2.4f, 0.5f, 2.4f), new Vector3(-w * 0.25f, wh + 6.6f, 2.5f), snow);
        // front: door, windows, porch
        m.Box(new Vector3(2.4f, 3.8f, 0.4f), new Vector3(0, 1.9f, -d / 2 - 0.05f), new Color("5B3A2A"));
        foreach (float wx in new[] { -5.2f, 5.2f, -2.6f, 2.6f })
        {
            float wy = Math.Abs(wx) > 3f ? 3.4f : 5.4f;
            m.Window(new Vector3(1.8f, 2f, 0.3f), new Vector3(wx, wy, -d / 2 - 0.12f), warm);
            m.Box(new Vector3(2.3f, 0.25f, 0.5f), new Vector3(wx, wy - 1.2f, -d / 2 - 0.2f), woodD);
        }
        m.Box(new Vector3(w * 0.7f, 0.4f, 3f), new Vector3(0, 3.9f, -d / 2 - 1.6f), woodD);
        foreach (float px in new[] { -w * 0.3f, w * 0.3f }) m.Cyl(0.22f, 0.22f, 3.8f, new Vector3(px, 1.9f, -d / 2 - 2.9f), wood, 6);
        // a silver bell on each gable and a string of lights along the eaves
        foreach (float bx in new[] { -w / 2 - 0.3f, w / 2 + 0.3f })
        {
            m.Cyl(0.05f, 1.0f, 1.8f, new Vector3(bx, wh + 6.2f, 0), new Color("DDE3EC"), 12);
            m.Ball(0.3f, new Vector3(bx, wh + 5.2f, 0), new Color("C9CFD9"), null, 8);
        }
        for (int k = 0; k < 16; k++) m.Lamp(0.22f, new Vector3(-w / 2 + (k + 0.5f) * w / 16, wh + 0.2f - 0.3f * MathF.Sin(k * 0.7f), -d / 2 - 0.4f), Fairy[k % 6]);
        AddSite(m.W(new Vector3(0, 4f, -d / 2 - 3f)), warm, 28f, 2.2f);
    }

    private void Bakery(RallyLandmark l)
    {
        float baseY = Terrain.Height(l.X, l.Z);
        var m = Landmark(l.X, Math.Max(baseY, l.Y - 0.5f), l.Z, l.Heading, l.Id);
        _zones.Add((new Vector3(l.X, baseY - 5, l.Z), 14f));
        var gb = new Color("B8743F"); var gbD = new Color("8E5530"); var ice = new Color("FFF7EA"); var warm = new Color("FFC878");
        float w = 21f, d = 15f, wh = 8f;
        m.Box(new Vector3(w, wh, d), new Vector3(0, wh / 2, 0), gb);
        // icing trim, window frames
        m.Box(new Vector3(w + 0.6f, 0.7f, d + 0.6f), new Vector3(0, wh, 0), ice);
        for (int k = 0; k < 10; k++)
        {
            float x = -w / 2 + (k + 0.5f) * w / 10;
            m.Ball(0.55f, new Vector3(x, wh - 0.5f, -d / 2 - 0.3f), ice, new Vector3(1f, 1.6f, 0.8f), 8);
        }
        // the roof: stepped gumdrop roof - a pyramid of boxes plus coloured gumdrops
        for (int k = 0; k < 4; k++) m.Box(new Vector3(w * (0.96f - k * 0.2f), 1.3f, d * (0.96f - k * 0.2f)), new Vector3(0, wh + 1f + k * 1.25f, 0), k % 2 == 0 ? new Color("E55B7C") : new Color("FFE9F0"));
        for (int k = 0; k < 22; k++)
        {
            float a = k * Mathf.Tau / 22f;
            m.Ball(0.75f, new Vector3(MathF.Cos(a) * (w * 0.46f), wh + 1.5f, MathF.Sin(a) * (d * 0.46f)), Mg.Party[k % 6], new Vector3(1, 0.8f, 1), 8);
        }
        m.Cone(2.0f, 3.4f, new Vector3(0, wh + 7.4f, 0), Mg.Berry, 12); m.Ball(0.6f, new Vector3(0, wh + 9.3f, 0), Mg.Gold, null, 8);
        // clockwork ovens: two chimneys with glowing mouths, a big arched door, glowing windows, candy-cane posts
        foreach (float cx in new[] { -w * 0.3f, w * 0.3f })
        {
            m.Box(new Vector3(2.2f, 5f, 2.2f), new Vector3(cx, wh + 3.5f, d * 0.2f), new Color("8A4032"));
            m.Box(new Vector3(2.6f, 0.5f, 2.6f), new Vector3(cx, wh + 6.1f, d * 0.2f), ice);
            m.Window(new Vector3(1.2f, 0.4f, 1.2f), new Vector3(cx, wh + 6.2f, d * 0.2f), new Color("FF9A3C"));
        }
        m.Box(new Vector3(4.2f, 5.2f, 0.4f), new Vector3(0, 2.6f, -d / 2 - 0.05f), new Color("5B3A2A"));
        m.Cyl(2.1f, 2.1f, 0.4f, new Vector3(0, 5.2f, -d / 2 - 0.05f), new Color("5B3A2A"), 14, new Vector3(90, 0, 0));
        foreach (float wx in new[] { -7f, -3.8f, 3.8f, 7f })
        {
            m.Window(new Vector3(2f, 2.6f, 0.3f), new Vector3(wx, 4.2f, -d / 2 - 0.12f), warm);
            m.Box(new Vector3(2.5f, 0.3f, 0.5f), new Vector3(wx, 2.8f, -d / 2 - 0.25f), ice);
        }
        foreach (float px in new[] { -w / 2 + 0.6f, w / 2 - 0.6f })
            for (int k = 0; k < 8; k++) m.Cyl(0.35f, 0.35f, 1.05f, new Vector3(px, 0.55f + k * 1.0f, -d / 2 - 0.4f), k % 2 == 0 ? Mg.Red : Mg.Snow, 8);
        for (int k = 0; k < 14; k++) m.Lamp(0.2f, new Vector3(-w / 2 + (k + 0.5f) * w / 14, wh + 0.9f, -d / 2 - 0.5f), Fairy[k % 6]);
        AddSite(m.W(new Vector3(0, 4f, -d / 2 - 3f)), warm, 30f, 2.4f);
    }
}
