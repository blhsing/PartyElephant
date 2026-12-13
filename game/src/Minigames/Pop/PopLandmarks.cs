using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Core.Minigames;
using PartyElephant.Game.Minigames.Shared;

namespace PartyElephant.Game.Minigames;

/// <summary>Landmarks (tree, carousel, house, mound shell, bridge, falls, workshop, tunnels), solids (walls, rocks, gate) and the scenery scattered at the rim.</summary>
public sealed partial class PopArenaScene
{
    private Node3D _carouselSpin = null!;
    private readonly Dictionary<int, Node3D> _solidNode = new();
    private readonly Dictionary<int, double> _solidGoneAt = new();
    private StandardMaterial3D _fairyMat = null!;
    private Node3D _house = null!;
    private void FreeModelCache() { foreach (var t in _modelCache.Values) t.Free(); _modelCache.Clear(); }
    private readonly Dictionary<string, Node3D> _modelCache = new();

    // ---- helpers ----

    private static void SetLayers(Node n)
    {
        if (n is VisualInstance3D v) v.Layers = PopLayers.World;
        foreach (var c in n.GetChildren()) SetLayers(c);
    }

    private int CountMeshes(Node n)
    {
        int c = n is MeshInstance3D or MultiMeshInstance3D ? 1 : 0;
        foreach (var ch in n.GetChildren()) c += CountMeshes(ch);
        return c;
    }

    /// <summary>A registered model (glb or procedural stand-in) placed in the scene.</summary>
    private Node3D Prop(string model, Vector3 pos, float yaw = 0f, Vector3? scale = null, Node? parent = null)
    {
        if (!_modelCache.TryGetValue(model, out var tpl)) _modelCache[model] = tpl = ModelRegistry.Create(model);
        var n = (Node3D)tpl.Duplicate();
        n.Position = pos;
        n.Basis = new Basis(Vector3.Up, yaw).Scaled(scale ?? Vector3.One);
        SetLayers(n);
        (parent ?? _geo).AddChild(n);
        DrawStats += CountMeshes(n);
        return n;
    }

    /// <summary>Scatters a model with one MultiMesh per material (same transforms). Instance colours vary the tint slightly.</summary>
    private void Scatter(string model, IReadOnlyList<Transform3D> xf, string name, IReadOnlyList<Color>? tint = null, bool shadow = true, float fadeR = 0f, float fadeH = 0f,
        SolidShape solid = SolidShape.Box)
    {
        if (xf.Count == 0) return;
        if (ScatterGlb(model, xf, name, tint, shadow, fadeR, fadeH, solid: solid)) return;
        var src = ModelRegistry.Create(model);
        if (TrainRadius > 0f)
        {
            // nothing stands in the train's way (the whole prop's bounds count)
            var mb = LocalAabbOf(src);
            var keep = new List<Transform3D>(); var keepT = new List<Color>();
            for (int i = 0; i < xf.Count; i++) if (!InTrainBand(xf[i] * mb)) { keep.Add(xf[i]); keepT.Add(tint is null ? Colors.White : tint[i % tint.Count]); }
            if (keep.Count < xf.Count) { xf = keep; tint = keepT; }
            if (xf.Count == 0) { src.Free(); return; }
        }
        int k = 0;
        var fmms = new List<MultiMeshInstance3D>(); var flocal = new List<Transform3D>();
        foreach (var mi in Descend(src).OfType<MeshInstance3D>())
        {
            var local = mi.Transform;
            var parent = mi.GetParent() as Node3D;
            while (parent is not null && parent != src) { local = parent.Transform * local; parent = parent.GetParent() as Node3D; }
            var mm = AddMulti(_geo, $"{name}_{k++}", mi.Mesh, mi.MaterialOverride, xf.Count, shadow);
            fmms.Add(mm); flocal.Add(local);
            for (int i = 0; i < xf.Count; i++)
            {
                mm.Multimesh.SetInstanceTransform(i, xf[i] * local);
                mm.Multimesh.SetInstanceColor(i, tint is null ? Colors.White : tint[i % tint.Count]);
            }
        }
        if (fadeR > 0f) _fade.AddInstances(fmms, flocal, xf, fadeR, fadeH);
        Aabb? sb = null;
        for (int i = 0; i < fmms.Count; i++) { var b = flocal[i] * fmms[i].Multimesh.Mesh.GetAabb(); sb = sb is null ? b : sb.Value.Merge(b); }
        if (sb is { } bb) AddInstanceSolids(xf, bb, solid);
        src.Free();
    }

    private static IEnumerable<Node> Descend(Node n)
    {
        yield return n;
        foreach (var c in n.GetChildren()) foreach (var d in Descend(c)) yield return d;
    }

    private static Transform3D Place(Vector3 p, float yaw, float scale) => new(new Basis(Vector3.Up, yaw).Scaled(new Vector3(scale, scale, scale)), p);

    private bool NearHard(float x, float z, float pad)
    {
        foreach (var f in Model.Floors)
            if ((f.Y > 1f || f.Support is "ice" or "rock" or "stack") && PopGeom.Contains(f, x, z, pad)) return true;
        foreach (var e in Model.Elements) { float dx = x - e.X, dz = z - e.Z; if (dx * dx + dz * dz < (pad + 6f) * (pad + 6f)) return true; }
        foreach (var l in Model.Data.Landmarks) { if (l.Kind is "elfWorkshop") { float dx = x - l.X, dz = z - l.Z; if (dx * dx + dz * dz < 18f * 18f) return true; } }
        return false;
    }

    // ---- landmarks ----

    private void BuildLandmarks()
    {
        float R = Radius;
        var ldata = Model.Data.Landmarks;
        foreach (var l in ldata)
            _landmarks.Add((l.Id, new Vector3(l.X, l.Y + (l.Kind is "giantHand" ? 0 : 0), l.Z)));

        // the tree and the carousel
        var treeN = Prop("christmasTree", new Vector3(0, 0.38f, 0));
        _fade.AddNode(treeN, new Vector3(0, 12f, 0), 9.5f);
        _occ.Add(OccluderVolume.Cylinder(0, 0, 4.2f, 0f, 24f));
        // the tree's skirt of branches tapers up to the star: cameras keep out of the whole cone, not only the trunk
        var tb = AabbOf(treeN);
        if (tb.Size.Y > 2f) AddConeSolids(0f, 0f, MathF.Min(tb.Size.X, tb.Size.Z) * 0.5f, tb.Position.Y, tb.End.Y);
        BuildCarousel();

        // gingerbread house on the hill crest
        var house = ldata.FirstOrDefault(l => l.Kind == "gingerbreadHouse");
        if (house is not null && Model.Floors.Any(f => f.Id == "hillSummit"))
        {
            _house = Prop("gingerbreadHouse", new Vector3(house.X, house.Y, house.Z));
            // the art's gingerbread bakery shopfront (wafer facade, sugar-glass windows, candy-cane pilasters) as the house's front toward the arena:
            // the summit path runs round the house at the front, so the shop door opens onto the path and the facade reaches the iced roof
            if (GlbProp.Load("wk_gingerbread_bakery", null, ["BiscuitAndSugarGlass", "GumdropsAndButtercream"]) is { } shop)
            {
                const float Back = 5.75f;
                float y0 = HeightAt(house.X, house.Z + 6.9f) - 0.15f - house.Y, top = 4.45f;
                float S = Math.Clamp((top - y0) / shop.Bounds.Size.Y, 0.2f, 0.4f);
                float z0 = Back - shop.Bounds.Position.Z * S;
                var front = new MeshInstance3D { Name = "Shopfront", Mesh = shop.Mesh, Layers = PopLayers.World,
                    Transform = new Transform3D(Basis.FromScale(new Vector3(S, S, S)), new Vector3(0, top - shop.Bounds.End.Y * S, z0)) };
                _house.AddChild(front); DrawStats++;
                var sb = front.Transform * shop.Bounds;
                _occ.Add(OccluderVolume.Box(house.X + sb.GetCenter().X, house.Z + sb.GetCenter().Z, 0f, sb.Size.X * 0.5f - 0.2f, sb.Size.Z * 0.5f, house.Y, house.Y + sb.End.Y - 0.2f));
            }
            _fade.AddNode(_house, new Vector3(house.X, house.Y + 3f, house.Z), 8f);
            _occ.Add(OccluderVolume.Cylinder(house.X, house.Z, 6.3f, 0f, house.Y + 0.4f));
            BuildChimneyAndFlag(house);
            BuildRoofIcing();
        }

        // train tunnels (stone portal arches over the track, no mounds)
        if (Model.Elements.Any(e => e.Code == PopEl.Train))
            foreach (var l in ldata.Where(l => l.Kind == "trainTunnel"))
            {
                if (GlbNode("trainTunnel", new Vector3(l.X, HeightAt(l.X, l.Z) - 0.05f, l.Z), 0f, new Vector3(TunnelScale, TunnelScale, TunnelScale)) is { } gt)
                {
                    // the Snow Globe tunnel portal (8 x 6 x 4 m art, opening along Z) at train scale: jambs and lintel are camera solids
                    _fade.AddNode(gt, new Vector3(l.X, 4.5f, l.Z), 7.5f);
                    float s = TunnelScale;
                    for (int sd = -1; sd <= 1; sd += 2) _occ.Add(OccluderVolume.Box(l.X + sd * 3.05f * s, l.Z, 0f, 0.95f * s, 2.0f * s, 0f, 6.0f * s));
                    _occ.Add(OccluderVolume.Box(l.X, l.Z, 0f, 4.0f * s, 2.0f * s, 4.4f * s, 6.0f * s));
                    continue;
                }
                var tn = Prop("trainTunnel", new Vector3(l.X, HeightAt(l.X, l.Z) - 0.05f, l.Z), 0f, new Vector3(1.15f, 1.15f, 1.15f));
                _fade.AddNode(tn, new Vector3(l.X, 6f, l.Z), 8f);
                for (int sd = -1; sd <= 1; sd += 2) _occ.Add(OccluderVolume.Box(l.X + sd * 5.75f, l.Z, 0f, 1.5f, 1.8f, 0f, 8.4f));
                _occ.Add(OccluderVolume.Box(l.X, l.Z, 0f, 7.2f, 1.8f, 8.4f, 12.2f));
            }

        var work = ldata.FirstOrDefault(l => l.Kind == "elfWorkshop");
        if (work is not null && R >= 80f) {
            if (GlbNode("workshop", new Vector3(work.X - 0.4f, HeightAt(work.X, work.Z) - 0.1f, work.Z + 1f), MathF.PI / 2f) is { } gw)
            {
                // the toy factory, scaled to the crag foot, front (forecourt) toward the arena; walls and towers are camera solids
                var b = AabbOf(gw);
                _fade.AddNode(gw, b.GetCenter(), Math.Max(b.Size.X, b.Size.Z) * 0.5f);
                AddBoxSolids(b, 0.6f);
            }
            else
            {
                var wn = Prop("elfWorkshop", new Vector3(work.X - 1.0f, 0, work.Z));
                _fade.AddNode(wn, new Vector3(work.X - 1f, 5f, work.Z), 9f);
                _occ.Add(OccluderVolume.Box(work.X - 1f, work.Z, 0f, 3.3f, 7.3f, 0f, 10.8f));
            }
        }

        foreach (var f in Model.Floors)
        {
            switch (f.Support)
            {
                case "bridge":
                {
                    bool swap = f.Hx > f.Hz;
                    float along = MathF.Max(f.Hx, f.Hz), across = MathF.Min(f.Hx, f.Hz);
                    Prop("logBridge", new Vector3(f.X, f.Y, f.Z), -f.Heading + (swap ? MathF.PI / 2 : 0f), new Vector3(across / 3.05f, 1f, along / 14.3f));
                    break;
                }
                case "stack":
                {
                    if (!BuildGlbMound(f)) Prop("giftMound", new Vector3(f.X, 0, f.Z));
                    _occ.Add(OccluderVolume.Box(f.X, f.Z, -f.Heading, f.Hx, f.Hz, 0f, f.Y - 0.1f));
                    // the presents banked around the block are solid too (a camera must not sit inside a parcel)
                    _occ.Add(OccluderVolume.Box(f.X, f.Z, -f.Heading, f.Hx + 2.6f, f.Hz + 2.6f, 0f, MathF.Max(1.5f, f.Y - 1.9f)));
                    break;
                }
            }
            if (f.Id == "fallsShelf")
            {
                float sx = MathF.Sign(f.X);
                float faceX = f.X - sx * f.Hx;
                var fall = Prop("frozenWaterfall", new Vector3(faceX + sx * 2.6f, 0, f.Z), sx > 0 ? MathF.PI / 2 : -MathF.PI / 2, new Vector3(0.55f, 1f, 1f));
                AddBoxSolids(AabbOf(fall), 0.4f);
            }
        }
        // the sleigh and its cable are animated (BuildElements)

        BuildSolids();
    }

    /// <summary>The driveable roof of the house: cream royal icing with candy stripes and a ring of gumdrops, laid 3 cm over the terrain summit.</summary>
    private void BuildRoofIcing()
    {
        var f = Model.Floors.First(x => x.Id == "hillSummit");
        var p = new PropParts();
        var cream = new Color("F6EFE4");
        p.For("@paper").Cyl(f.R + 0.05f, f.R + 0.05f, 0.05f, new Vector3(0, 0.025f, 0), cream, 40);
        var cand = p.For("@lacquer");
        for (int k = 0; k < 8; k++)
        {
            float a = MathF.Tau * k / 8f;
            cand.Box(new Vector3(0.45f, 0.07f, f.R * 0.62f), new Vector3(MathF.Sin(a) * f.R * 0.36f, 0.05f, -MathF.Cos(a) * f.R * 0.36f), k % 2 == 0 ? new Color("D9283D") : new Color("2E9B58"), new Vector3(0, -Mathf.RadToDeg(a), 0));
        }
        Color[] gd = [new("D9283D"), new("F2B632"), new("2E9B58"), new("9B4DC4"), new("E96FA8")];
        for (int k = 0; k < 20; k++)
        {
            float a = MathF.Tau * (k + 0.5f) / 20f;
            cand.Sphere(0.28f, new Vector3(MathF.Sin(a) * (f.R - 0.7f), 0.1f, -MathF.Cos(a) * (f.R - 0.7f)), gd[k % gd.Length], new Vector3(1f, 0.55f, 1f), 8);
        }
        var n = p.Build("RoofIcing");
        n.Position = new Vector3(f.X, f.Y + 0.02f, f.Z);
        SetLayers(n); _geo.AddChild(n); DrawStats += CountMeshes(n);
    }

    private void BuildChimneyAndFlag(PopLandmark house)
    {
        // on the ridge rock behind the house (not on the driveable roof)
        var p = new PropParts();
        float cx = house.X + 7.5f, cz = house.Z - 8.2f, gy = HeightAt(cx, cz);
        p.For("weatheredPlankSnowBrick").Box(new Vector3(1.9f, 4.2f, 1.9f), new Vector3(0, 2.1f, 0), new Color("A8483A"));
        var gd = p.For("@lacquer");
        Color[] cols = [new("D9283D"), new("2E9B58"), new("F2B632"), new("9B4DC4")];
        for (int i = 0; i < 6; i++) gd.Sphere(0.38f, new Vector3((i % 3 - 1) * 0.55f, 4.3f + (i / 3) * 0.2f, (i / 3 - 0.5f) * 0.8f), cols[i % 4], null, 8);
        p.For("powderSnowDrift").Box(new Vector3(2.2f, 0.4f, 2.2f), new Vector3(0, 4.35f, 0), new Color("F4F8FF"));
        // candy-cane flagpole
        var m = p.For("@lacquer");
        for (int k = 0; k < 14; k++) m.Cyl(0.13f, 0.13f, 0.52f, new Vector3(-3.0f, 0.26f + k * 0.5f, 0), k % 2 == 0 ? new Color("C4202E") : new Color("FAF6F0"), 8);
        p.For("@satin").Box(new Vector3(0.05f, 1.0f, 1.8f), new Vector3(-3.0f, 6.4f, -0.95f), new Color("D9283D"));
        var n = p.Build("ChimneyFlag");
        n.Position = new Vector3(cx, gy - 0.1f, cz);
        SetLayers(n);
        _geo.AddChild(n);
        DrawStats += CountMeshes(n);
        // smoke: soft puffs rising and fading
        var puffMat = new StandardMaterial3D { AlbedoColor = new Color(0.92f, 0.9f, 0.9f, 0.5f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true };
        var mm = AddMulti(_geo, "ChimneySmoke", new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 10, Rings = 5 }, puffMat, 8, false);
        Vector3 top = new(cx, gy + 4.8f, cz);
        _updaters.Add((f, age, dt) =>
        {
            for (int i = 0; i < 8; i++)
            {
                float t = ((float)f.Ck * 0.22f + i / 8f) % 1f;
                var pos = top + new Vector3(MathF.Sin(t * 5f + i) * 0.6f * t + t * 2.2f, t * 9f, MathF.Cos(t * 4f + i) * 0.4f * t);
                float s = 0.8f + t * 3.4f;
                mm.Multimesh.SetInstanceTransform(i, new Transform3D(Basis.FromScale(new Vector3(s, s, s)), pos));
                mm.Multimesh.SetInstanceColor(i, new Color(1, 1, 1, (1f - t) * 0.55f));
            }
        });
    }

    private void BuildCarousel()
    {
        var disc = Model.Elements.FirstOrDefault(e => e.Code == PopEl.Disc);
        _carouselSpin = new Node3D { Name = "Carousel", Position = new Vector3(0, 0, 0) };
        _geo.AddChild(_carouselSpin);
        if (BuildGlbCarousel(disc)) return;
        var deck = ModelRegistry.Create("carousel");
        SetLayers(deck);
        _carouselSpin.AddChild(deck);
        DrawStats += CountMeshes(deck);
        var poles = Model.Solids.Where(s => s.Spin != 0f).ToArray();
        var brass = new PropParts();
        var gold = new Color("E6B045");
        Color[] coats = [new("F2EEE6"), new("C0523A"), new("3F6FB5"), new("2E8A58"), new("D9A62E"), new("8A4DB5")];
        var hpos = new List<(Vector3 P, float Yaw, Color Coat)>();
        for (int i = 0; i < poles.Length; i++)
        {
            var s = poles[i];
            float h = s.Y1 - s.Y0;
            brass.For("@gold").Cyl(s.R * 0.45f, s.R * 0.45f, h, new Vector3(s.X, s.Y0 + h / 2f, s.Z), gold, 12);
            brass.For("@gold").Sphere(s.R * 0.9f, new Vector3(s.X, s.Y1, s.Z), gold, null, 10);
            brass.For("@bauble").Sphere(0.34f, new Vector3(s.X * 0.82f, s.Y1 - 0.45f, s.Z * 0.82f), coats[(i + 1) % coats.Length].Darkened(0.1f), null, 10);
            hpos.Add((new Vector3(s.X, 1.9f, s.Z), MathF.Atan2(s.Z, -s.X), coats[i % coats.Length]));
        }
        brass.For("@gold").Ring(0.12f, 6.5f, new Vector3(0, 4.05f, 0), gold, null, 48, 8);
        var bn = brass.Build("Poles");
        SetLayers(bn);
        _carouselSpin.AddChild(bn);
        DrawStats += CountMeshes(bn);
        var horseSet = MakeInst("carouselHorse", hpos.Count, "Horses", true, _carouselSpin, "lacquer");
        float omega = disc?.Rt.Omega ?? 0.35f;
        _updaters.Add((f, age, dt) =>
        {
            _carouselSpin.Rotation = new Vector3(0, -omega * f.Ck, 0);
            for (int i = 0; i < hpos.Count; i++)
            {
                var h = hpos[i];
                horseSet.Set(i, new Transform3D(new Basis(Vector3.Up, h.Yaw).Scaled(new Vector3(1.7f, 1.7f, 1.7f)), new Vector3(h.P.X, h.P.Y + 0.38f * MathF.Sin(f.Ck * 1.7f + i * 1.1f), h.P.Z)), h.Coat);
            }
        });
    }

    // ---- solids: gift-box walls, cardboard, gate, rocks ----

    private void BuildSolids()
    {
        Color[] paper = [new("C8283C"), new("1F8F54"), new("C8283C"), new("2E5FBF"), new("1F8F54"), new("E9B42B")];
        Color[] rib = [new("F8E7B0"), new("F2F2F2"), new("E9B42B"), new("F8E7B0")];
        var wallsAll = new PropParts();
        var rocks = new List<Transform3D>();
        // the art's gift-wall module (two wrapped parcels with bows, 4 x 3 x 1 m) and cardboard module (4 x 3 x 0.5 m)
        Aabb? giftWall = null, cardWall = null;
        if (ModelRegistry.CreateGlb("giftWall") is { } gw0) { var m0 = (MeshInstance3D)gw0.GetChild(0); giftWall = m0.Transform * m0.Mesh.GetAabb(); gw0.Free(); }
        Mesh? cardMesh = null; var cardXf = Transform3D.Identity;
        if (ModelRegistry.CreateGlb("cardboardWall") is { } cw0) { var m0 = (MeshInstance3D)cw0.GetChild(0); cardWall = m0.Transform * m0.Mesh.GetAabb(); cardMesh = m0.Mesh; cardXf = m0.Transform; cw0.Free(); }
        var wallXf = new List<Transform3D>(); var wallTint = new List<Color>();
        for (int i = 0; i < Model.Solids.Length; i++)
        {
            var s = Model.Solids[i];
            if (s.Spin != 0f || s.Id == "tree") continue;
            float h = s.Y1 - s.Y0;
            bool rock = s.Material.Contains("oulder") || s.Material.Contains("ranite");
            if (rock)
            {
                float along = MathF.Max(s.Hx, s.Hz), across = MathF.Min(s.Hx, s.Hz);
                bool xl = s.Hx >= s.Hz;
                int n = Math.Max(1, (int)(along / 3.2f));
                for (int k = 0; k < n; k++)
                {
                    float t = n == 1 ? 0f : (k / (float)(n - 1) * 2f - 1f) * (along - 1.4f);
                    var local = xl ? new Vector3(t, 0, 0) : new Vector3(0, 0, t);
                    var wp = new Vector3(s.X, 0, s.Z) + new Basis(Vector3.Up, -s.Heading) * local;
                    float sc = 1.7f + 1.1f * PopNoise.Hash(k + i * 7, 3.3f);
                    float sx = MathF.Max(1.2f, along / n * 1.15f), sz = MathF.Max(1.0f, across * 1.8f + 0.7f);
                    var scl = new Vector3(xl ? sx : sz, MathF.Max(1.1f, h * 0.9f), xl ? sz : sx);
                    var b = new Basis(Vector3.Up, -s.Heading + PopNoise.Hash(k, 1.3f) * 0.5f).Scaled(scl);
                    rocks.Add(new Transform3D(b, new Vector3(wp.X, s.Y0 - 0.2f, wp.Z)));
                    _ = sc;
                }
                continue;
            }
            if (s.Shape != "rect") continue;
            bool plain = !s.Breakable && s.Gate.Length == 0;
            var node = new Node3D { Name = s.Id, Position = new Vector3(s.X, s.Y0 + ReliefAt(s.X, s.Z) * 0f, s.Z), Rotation = new Vector3(0, -s.Heading, 0) };
            var p = new PropParts();
            bool xLong = s.Hx >= s.Hz;
            float len = 2f * MathF.Max(s.Hx, s.Hz), thick = 2f * MathF.Min(s.Hx, s.Hz);
            // every wall is a camera solid (no camera inside or right behind a parcel)
            _occ.Add(OccluderVolume.Box(s.X, s.Z, -s.Heading, s.Hx + (s.Hx < s.Hz ? 0.35f : 0f), s.Hz + (s.Hz < s.Hx ? 0.35f : 0f), s.Y0, s.Y1 + 0.3f));
            if (s.Breakable && cardWall is { } cb)
            {
                // cardboard cells (~4 m) as one multimesh per wall: the wall still breaks as a single node
                int cells = Math.Max(1, (int)MathF.Round(len / 4f));
                float cl = len / cells;
                var cxf = new List<Transform3D>();
                for (int k = 0; k < cells; k++)
                {
                    float t = (k + 0.5f) * cl - len / 2f;
                    var scl = new Vector3(cl / cb.Size.X, h / cb.Size.Y, thick * 1.5f / cb.Size.Z);
                    var cell = new Transform3D(new Basis(Vector3.Up, xLong ? 0f : MathF.PI / 2f) * Basis.FromScale(scl), xLong ? new Vector3(t, 0, 0) : new Vector3(0, 0, t));
                    cxf.Add(cell * cardXf);
                }
                StaticMulti(node, "Cardboard", cardMesh!, cxf, null, GeometryInstance3D.ShadowCastingSetting.On);
                // the module is open on top (it reads as an empty crate from the TV's high cameras): a closed, taped corrugated lid
                float d = thick * 1.5f + 0.12f;
                p.For("cardboardCorrugated").Box(xLong ? new Vector3(len + 0.1f, 0.12f, d) : new Vector3(d, 0.12f, len + 0.1f), new Vector3(0, h + 0.03f, 0), new Color("E2C08E"));
                var lidTape = p.For("@paper");
                lidTape.Box(xLong ? new Vector3(len + 0.14f, 0.13f, 0.32f) : new Vector3(0.32f, 0.13f, len + 0.14f), new Vector3(0, h + 0.035f, 0), new Color("C9A15F"));
                for (int k = 1; k < cells; k++)
                {
                    float t = k * cl - len / 2f;
                    lidTape.Box(xLong ? new Vector3(0.28f, 0.13f, d + 0.04f) : new Vector3(d + 0.04f, 0.13f, 0.28f), xLong ? new Vector3(t, h + 0.035f, 0) : new Vector3(0, h + 0.035f, t), new Color("C9A15F"));
                }
            }
            else if (s.Breakable)
            {
                p.For("cardboardCorrugated").Box(xLong ? new Vector3(len, h, thick * 1.5f) : new Vector3(thick * 1.5f, h, len), new Vector3(0, h / 2, 0), new Color("FFFFFF"));
                var tape = p.For("@paper");
                int cuts = Math.Max(2, (int)(len / 3.5f));
                for (int k = 0; k < cuts; k++)
                {
                    float t = (k + 0.5f) / cuts * len - len / 2f;
                    tape.Box(xLong ? new Vector3(0.45f, h * 1.02f, thick * 1.55f) : new Vector3(thick * 1.55f, h * 1.02f, 0.45f), xLong ? new Vector3(t, h / 2, 0) : new Vector3(0, h / 2, t), new Color("C9A15F"));
                }
            }
            else if (s.Gate.Length > 0)
            {
                // a swing gate: candy-striped boom hinged on a trunk post
                var post = new PropParts();
                post.For("pineTrunkBark").Cyl(0.55f, 0.65f, h + 1.6f, new Vector3(-s.Hx - 0.4f, (h + 1.6f) / 2f, 0), new Color("FFFFFF"), 10);
                post.For("@gold").Sphere(0.4f, new Vector3(-s.Hx - 0.4f, h + 1.7f, 0), new Color("E6B045"), null, 8);
                var pn = post.Build("Post"); node.AddChild(pn);
                var boom = new Node3D { Name = "Boom", Position = new Vector3(-s.Hx, h * 0.55f, 0) };
                var bp = new PropParts();
                int seg = Math.Max(4, (int)(len / 1.0f));
                for (int k = 0; k < seg; k++) bp.For("@lacquer").Box(new Vector3(len / seg * 1.01f, h * 0.45f, thick * 1.2f), new Vector3(len / seg * (k + 0.5f), 0, 0), k % 2 == 0 ? new Color("C4202E") : new Color("FAF6F0"));
                boom.AddChild(bp.Build("BoomMesh"));
                node.AddChild(boom);
                int gi = Array.IndexOf(Model.Gates, s.Gate);
                float open = 1f;
                float baseY = h * 0.55f;
                _updaters.Add((f, age, dt) =>
                {
                    bool shut = gi >= 0 && Array.IndexOf(f.Gs, gi) >= 0;
                    open += ((shut ? 0f : 1f) - open) * Mg.Damp(8f, dt);
                    boom.Position = new Vector3(-s.Hx, baseY - open * (h * 0.55f + 0.6f), 0);
                    boom.Rotation = new Vector3(0, 0, open * 0.18f);
                    boom.Visible = open < 0.995f;
                });
                AddSolidNode(node, i);
                continue;
            }
            else if (giftWall is { } gb)
            {
                // a row of the art's gift-wall modules, stretched to the wall (cell ~4 m), alternately flipped so the bows do not repeat
                int cells = Math.Max(1, (int)MathF.Round(len / 4f));
                float cl = len / cells;
                for (int k = 0; k < cells; k++)
                {
                    float t = (k + 0.5f) * cl - len / 2f;
                    var lp = xLong ? new Vector3(t, 0, 0) : new Vector3(0, 0, t);
                    var wp = new Vector3(s.X, s.Y0 - 0.02f, s.Z) + new Basis(Vector3.Up, -s.Heading) * lp;
                    float yaw = -s.Heading + (xLong ? 0f : MathF.PI / 2f) + ((k + i) % 2 == 0 ? 0f : MathF.PI);
                    var scl = new Vector3(cl / gb.Size.X * 1.01f, h / gb.Size.Y, MathF.Max(1f, thick * 1.4f) / gb.Size.Z);
                    wallXf.Add(new Transform3D(new Basis(Vector3.Up, yaw) * Basis.FromScale(scl), wp));
                    float v = 0.9f + 0.1f * PopNoise.Hash(k, i);
                    wallTint.Add(new Color(v, v, v));
                }
            }
            else
            {
                // stacked presents in a row
                float step = 2.1f;
                int cells = Math.Max(1, (int)MathF.Round(len / step));
                float cl = len / cells;
                int layers = Math.Max(1, (int)MathF.Round(h / 1.4f));
                float lh = h / layers;
                for (int L = 0; L < layers; L++)
                    for (int k = 0; k < cells; k++)
                    {
                        float t = (k + 0.5f) * cl - len / 2f + (L % 2) * cl * 0.18f;
                        int pi = (i * 3 + k + L * 2) % paper.Length;
                        var pos = xLong ? new Vector3(t, L * lh, 0) : new Vector3(0, L * lh, t);
                        var size = xLong ? new Vector3(cl * 0.97f, lh, thick * 1.5f) : new Vector3(thick * 1.5f, lh, cl * 0.97f);
                        var wp = new Vector3(s.X, s.Y0, s.Z) + new Basis(Vector3.Up, -s.Heading) * pos;
                        PopArenaModels.Gift(wallsAll, wp, size, paper[pi], rib[(pi + k) % rib.Length], -Mathf.RadToDeg(s.Heading));
                    }
            }
            if (plain) { node.Free(); continue; }
            var mesh = p.Build("Wall");
            if (mesh.GetChildCount() > 0) node.AddChild(mesh); else mesh.Free();
            AddSolidNode(node, i);
            _solidNode[i] = node;
        }
        var wallNode = wallsAll.Build("Walls"); SetLayers(wallNode); _geo.AddChild(wallNode); DrawStats += CountMeshes(wallNode);
        if (wallXf.Count > 0) ScatterGlb("giftWall", wallXf, "GiftWalls", wallTint, true, 0f, 0f, boxShadow: true, solid: SolidShape.None);
        if (rocks.Count > 0) { Scatter("boulder", rocks, "SolidRocks"); }
        _updaters.Add(UpdateSolids);
    }

    private void AddSolidNode(Node3D n, int i)
    {
        SetLayers(n);
        _geo.AddChild(n);
        DrawStats += CountMeshes(n);
        _solidNode[i] = n;
    }

    private void UpdateSolids(PopFrame f, double age, double dt)
    {
        foreach (int i in f.Sg)
        {
            if (!_solidNode.TryGetValue(i, out var n) || Model.Solids[i].Gate.Length > 0) continue;
            if (!_solidGoneAt.TryGetValue(i, out double t0)) _solidGoneAt[i] = t0 = _clock;
            double t = _clock - t0;
            float tip = Mg.Smooth((float)(t / 0.45));
            var s = Model.Solids[i];
            n.Rotation = new Vector3(s.Hx >= s.Hz ? Mathf.DegToRad(-80f) * tip : 0f, -s.Heading, s.Hx >= s.Hz ? 0f : Mathf.DegToRad(80f) * tip);
            float shrink = 1f - Mg.Smooth((float)((t - 0.5) / 0.6));
            n.Scale = new Vector3(shrink, shrink, shrink);
            n.Visible = shrink > 0.01f;
        }
        if (f.Sg.Length == 0 && _solidGoneAt.Count > 0)
        {
            foreach (int i in _solidGoneAt.Keys.ToArray()) { var n = _solidNode[i]; n.Visible = true; n.Scale = Vector3.One; n.Rotation = new Vector3(0, -Model.Solids[i].Heading, 0); }
            _solidGoneAt.Clear();
        }
    }

    // ---- dressing ----

    private void BuildDressing()
    {
        float R = Radius;
        var rnd = new Random(77);
        var firs = new List<Transform3D>(); var firTint = new List<Color>();
        var lanterns = new List<Transform3D>();
        var boulders = new List<Transform3D>();
        var stacks = new List<Transform3D>(); var snowmen = new List<Transform3D>();
        float spacing = R > 70 ? 2.9f : 3.1f;
        int n = (int)(MathF.Tau * (R - 1.4f) / spacing);
        for (int i = 0; i < n; i++)
        {
            float a = MathF.Tau * (i + (float)rnd.NextDouble() * 0.6f) / n;
            float r = R - 0.9f - (float)rnd.NextDouble() * 1.3f;
            float x = MathF.Sin(a) * r, z = -MathF.Cos(a) * r;
            if (NearHard(x, z, 4f) || NearSpot(x, z) || NearHouse(x, z, 2.2f)) continue;
            float y = HeightAt(x, z) - 0.1f;
            float sc = 0.8f + 0.75f * (float)rnd.NextDouble();
            int kind = rnd.Next(10);
            // the toy train's loop stays clear: 3 m each side of the bed plus the prop's own reach (a fir's canopy overhangs ~2.4 m x scale)
            if (NearTrack(x, z, 3f + (kind < 6 ? 2.4f : 1.6f) * sc)) continue;
            if (kind < 6)
            {
                var xf = Place(new Vector3(x, y, z), (float)rnd.NextDouble() * MathF.Tau, sc);
                firs.Add(xf);
                float g = 0.85f + 0.3f * (float)rnd.NextDouble();
                firTint.Add(new Color(g, g, g));
                if (rnd.NextDouble() < 0.25f)
                {
                    var inward = new Vector3(-x, 0, -z).Normalized();
                    lanterns.Add(new Transform3D(Basis.Identity, new Vector3(x, y + 3.6f * sc, z) + inward * 1.5f * sc));
                }
            }
            else if (kind < 8) boulders.Add(new Transform3D(new Basis(Vector3.Up, (float)rnd.NextDouble() * 6f).Scaled(new Vector3(1.6f * sc, 1.1f * sc, 1.4f * sc)), new Vector3(x, y, z)));
            else if (kind == 8) stacks.Add(Place(new Vector3(x, y, z), (float)rnd.NextDouble() * 6f, 1.1f));
            else snowmen.Add(Place(new Vector3(x, y, z), MathF.Atan2(-x, -z) + MathF.PI, 1.15f));
        }
        // firs: the art's spruces near, their card LODs beyond 55 m (the LODs also cast the far shadows)
        if (!ScatterGlb("firTree", firs, "RimFirs", firTint, true, 2.6f, 3.5f, nearEnd: 95f, lodShadow: true, solid: SolidShape.Cone)) Scatter("firTree", firs, "RimFirs", firTint, true, 2.6f, 3.5f, SolidShape.Cone);
        Scatter("lantern", lanterns, "Lanterns", null, false, 0.7f, 0f, SolidShape.Pole);
        Scatter("boulder", boulders, "RimBoulders", null, false, 2.2f, 0.8f);
        Scatter("giftStack", stacks, "RimGifts", null, false, 1.9f, 1.8f);
        Scatter("snowman", snowmen, "RimSnowmen", null, false, 1.2f, 1.4f, SolidShape.Cone);
        BuildRimHouses();

        // pines on the brow of the hill (on the ridge rock behind the house)
        var pines = new List<Transform3D>();
        foreach (var f in Model.Floors.Where(f => f.Id == "hillPlateau"))
            for (int k = 0; k < 7; k++)
            {
                float x = f.X + (k - 3) * 3.4f + 0.7f * MathF.Sin(k * 2.3f), z = f.Z - f.Hz - 1.6f - 0.9f * PopNoise.Hash(k, 5.5f);
                if (NearSpot(x, z) || NearTrack(x, z, 3f + 1.5f * 1.4f)) continue;
                pines.Add(Place(new Vector3(x, HeightAt(x, z) - 0.2f, z), k * 1.7f, 0.9f + 0.5f * PopNoise.Hash(k, 8.8f)));
            }
        if (!ScatterGlb("pine", pines, "HillPines", null, true, 2.4f, 3.2f, nearEnd: 90f, lodShadow: true, solid: SolidShape.Cone)) Scatter("pine", pines, "HillPines", null, false, 2.4f, 3.2f, SolidShape.Cone);

        // candy canes at the pond shore (markers, never a barrier line)
        if (Model.Zones.Any(z => z.Id == "pond"))
        {
            var canes = new List<Transform3D>();
            for (int k = 0; k < 11; k++)
            {
                float a = MathF.Tau * (k + 0.6f * PopNoise.Hash(k, 2.2f)) / 11f;
                float r = 31.6f + 1.2f * PopNoise.Hash(k, 3.1f);
                float x = MathF.Sin(a) * r, z = -MathF.Cos(a) * r;
                if (NearHard(x, z, 1f) || InFootprint(x, z) || NearSpot(x, z)) continue;
                canes.Add(Place(new Vector3(x, HeightAt(x, z) - 0.15f, z), a + 1.2f, 1.2f));
            }
            Scatter("candyCane", canes, "PondCanes", null, false, 0.8f, 1.2f, SolidShape.Pole);
        }

        BuildFairyLights();
    }

    private void BuildFairyLights()
    {
        var house = Model.Data.Landmarks.FirstOrDefault(l => l.Kind == "gingerbreadHouse");
        if (house is null || !Model.Floors.Any(f => f.Id == "hillSummit")) return;
        _fairyMat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.5f, 1.5f, 1.5f) };
        var cols = new Color[] { new("FFD58A"), new("FF8A7A"), new("8AD8FF"), new("B6FF9A"), new("FFF2C4") };
        var pts = new List<(Vector3, Color)>();
        float baseY = house.Y + 4.0f;
        const int strands = 6, per = 11;
        for (int s = 0; s < strands; s++)
            for (int k = 0; k < per; k++)
            {
                float a0 = MathF.Tau * s / strands, a1 = MathF.Tau * (s + 1) / strands;
                float f = (k + 0.5f) / per, a = a0 + (a1 - a0) * f;
                float sag = 0.55f * MathF.Sin(MathF.PI * f);
                pts.Add((new Vector3(house.X + MathF.Sin(a) * 7.7f, baseY - sag, house.Z - MathF.Cos(a) * 7.7f), cols[(k + s) % cols.Length]));
            }
        var mm = AddMulti(_geo, "FairyLights", new SphereMesh { Radius = 0.17f, Height = 0.34f, RadialSegments = 8, Rings = 4 }, _fairyMat, pts.Count, false);
        for (int i = 0; i < pts.Count; i++)
        {
            mm.Multimesh.SetInstanceTransform(i, new Transform3D(Basis.Identity, pts[i].Item1));
            mm.Multimesh.SetInstanceColor(i, pts[i].Item2);
        }
        _updaters.Add((f, age, dt) => { float g = 1.35f + 0.25f * MathF.Sin(f.Ck * 3.1f); _fairyMat.AlbedoColor = new Color(g, g, g); });
    }
}
