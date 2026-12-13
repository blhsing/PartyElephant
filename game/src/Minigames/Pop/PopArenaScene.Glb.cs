using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Core.Minigames;
using PartyElephant.Game.Minigames.Shared;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Textured Blender props (<see cref="ModelRegistry.Aliases"/>, loaded by <see cref="GlbProp"/>) scattered as MultiMeshes: instances are split
/// over the glb variants and binned into sectors of the arena (so a MultiMesh has a tight AABB: frustum culling, automatic mesh LOD and the
/// visibility range work per sector), the far model (fir LODs) takes over beyond the near range, small props cast no shadow, and every sector is
/// registered with the occluder fade. One draw per surface per visible sector, whatever the prop count.
/// </summary>
public sealed partial class PopArenaScene
{
    public int GlbInstances { get; private set; }

    /// <summary>Sector of a point for binning: 2/4/5 angular slices in 3 rings (centre, pond, outer ring), cell ~35-70 m.</summary>
    private static int Sector(Vector3 p)
    {
        float r = MathF.Sqrt(p.X * p.X + p.Z * p.Z);
        int ring = r < 22f ? 0 : r < 55f ? 1 : 2;
        int slices = ring == 0 ? 2 : ring == 1 ? 4 : 5;
        float a = MathF.Atan2(p.X, -p.Z); if (a < 0) a += MathF.Tau;
        return ring * 100 + (int)(a / MathF.Tau * slices) % slices;
    }

    private MultiMeshInstance3D StaticMulti(Node parent, string name, Mesh mesh, IReadOnlyList<Transform3D> xf, IReadOnlyList<Color>? tint, GeometryInstance3D.ShadowCastingSetting shadow)
    {
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh, InstanceCount = xf.Count };
        var mb = mesh.GetAabb();
        Aabb? bb = null;
        for (int i = 0; i < xf.Count; i++)
        {
            mm.SetInstanceTransform(i, xf[i]);
            mm.SetInstanceColor(i, tint is null ? Colors.White : tint[i]);
            var ib = xf[i] * mb;
            bb = bb is null ? ib : bb.Value.Merge(ib);
        }
        var mmi = new MultiMeshInstance3D { Name = name, Multimesh = mm, CastShadow = shadow, Layers = PopLayers.World, CustomAabb = (bb ?? new Aabb()).Grow(0.5f) };
        parent.AddChild(mmi);
        DrawStats++;
        GlbInstances += xf.Count;
        return mmi;
    }

    /// <summary>
    /// Scatters an aliased glb model. <paramref name="shadow"/>: the near models cast shadows (else only the far/LOD ones do, when <paramref name="lodShadow"/>).
    /// <paramref name="nearEnd"/>: distance where the far model (alias Lod) takes over; 0 = no far model, the near one is drawn up to <paramref name="maxDist"/>.
    /// <paramref name="boxShadow"/>: box-shaped art (parcels): the shadows come from one shadow-only box per instance instead of every textured surface.
    /// <paramref name="solid"/>: how each instance taller than 1 m becomes a camera solid.
    /// Returns false when the name has no glb (the caller falls back to the procedural stand-in).
    /// </summary>
    private bool ScatterGlb(string model, IReadOnlyList<Transform3D> xf, string name, IReadOnlyList<Color>? tint, bool shadow, float fadeR, float fadeH,
        float nearEnd = 0f, float maxDist = 0f, bool lodShadow = false, bool boxShadow = false, SolidShape solid = SolidShape.Box)
    {
        int nv = ModelRegistry.Variants(model);
        if (nv == 0) return false;
        if (xf.Count == 0) return true;
        // the far model (one per alias, shared by every variant) swaps in beyond nearEnd; with it the instances are binned by sector so the
        // swap (and frustum culling) work per sector. Small scatters are one MultiMesh per variant.
        var farN = nearEnd > 0f ? ModelRegistry.CreateGlb(model, 0, lod: true) : null;
        bool sectors = farN is not null || xf.Count > 40;
        var bins = new Dictionary<(int V, int S), (List<Transform3D> X, List<Color> C)>();
        // nothing stands in the train's way: an instance whose bounds (a tree's whole canopy) reach into the envelope is left out
        var vbox = new Aabb?[nv];
        Aabb VBox(int v)
        {
            if (vbox[v] is { } bb) return bb;
            var g0 = ModelRegistry.CreateGlb(model, v)!; var m0 = (MeshInstance3D)g0.GetChild(0);
            var b0 = m0.Transform * m0.Mesh.GetAabb(); g0.Free();
            return (vbox[v] = b0).Value;
        }
        int dropped = 0;
        var kept = new List<Transform3D>(xf.Count);
        for (int i = 0; i < xf.Count; i++)
        {
            var o = xf[i].Origin;
            int v = (int)(PopNoise.Hash(o.X * 0.37f, o.Z * 0.53f) * nv) % nv;
            if (TrainRadius > 0f && InTrainBand(xf[i] * VBox(v))) { dropped++; continue; }
            kept.Add(xf[i]);
            var key = (v, sectors ? Sector(o) : 0);
            if (!bins.TryGetValue(key, out var b)) bins[key] = b = (new List<Transform3D>(), new List<Color>());
            b.X.Add(xf[i]); b.C.Add(tint is null ? Colors.White : tint[i % tint.Count]);
        }
        if (dropped > 0) { Log.Info("pop", $"  {name}: {dropped} of {xf.Count} left out of the train's way"); xf = kept; }     // shadows and solids follow
        var holder = new Node3D { Name = name };
        _geo.AddChild(holder);
        var shadowNear = shadow && !(farN is not null && lodShadow) && !boxShadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;
        var nearBySector = new Dictionary<int, List<(MultiMeshInstance3D M, Transform3D L, List<Transform3D> X)>>();
        foreach (var ((v, s), (bx, bc)) in bins)
        {
            var near = ModelRegistry.CreateGlb(model, v)!;
            var mi = (MeshInstance3D)near.GetChild(0);
            var local = mi.Transform;
            var nm = StaticMulti(holder, $"{name}_{v}_{s}", mi.Mesh, bx.Select(t => t * local).ToList(), bc, shadowNear);
            near.Free();
            if (farN is not null) { nm.VisibilityRangeEnd = nearEnd; nm.VisibilityRangeEndMargin = 8f; nm.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self; }
            else if (maxDist > 0f) { nm.VisibilityRangeEnd = maxDist; nm.VisibilityRangeEndMargin = 10f; nm.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self; }
            if (!nearBySector.TryGetValue(s, out var l)) nearBySector[s] = l = new();
            l.Add((nm, local, bx));
        }
        if (farN is not null)
        {
            var fmi = (MeshInstance3D)farN.GetChild(0);
            var flocal = fmi.Transform;
            foreach (var s in nearBySector.Keys)
            {
                var allX = new List<Transform3D>(); var allC = new List<Color>();
                foreach (var ((v, s2), (bx, bc)) in bins) if (s2 == s) { allX.AddRange(bx); allC.AddRange(bc); }
                var fm = StaticMulti(holder, $"{name}_{s}_far", fmi.Mesh, allX.Select(t => t * flocal).ToList(), allC, GeometryInstance3D.ShadowCastingSetting.Off);
                fm.VisibilityRangeBegin = nearEnd; fm.VisibilityRangeBeginMargin = 8f;
                fm.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
                if (fadeR > 0f) _fade.AddInstances([fm], [flocal], allX, fadeR, fadeH);
            }
            // shadows: the cheap far model of every instance, shadow-only, one MultiMesh for the whole scatter
            if (lodShadow) StaticMulti(holder, $"{name}_shadow", fmi.Mesh, xf.Select(t => t * flocal).ToList(), null, GeometryInstance3D.ShadowCastingSetting.ShadowsOnly);
            farN.Free();
        }
        if (shadow && boxShadow)
        {
            var b0 = ModelRegistry.CreateGlb(model, 0)!;
            var bmi = (MeshInstance3D)b0.GetChild(0);
            var bb = bmi.Mesh.GetAabb();
            // inset so the proxy never shadows the parcel faces themselves (self-shadow darkens the wrapping)
            var box = bmi.Transform * new Transform3D(Basis.FromScale(bb.Size * 0.86f), bb.GetCenter() - new Vector3(0, bb.Size.Y * 0.07f, 0));
            b0.Free();
            StaticMulti(holder, $"{name}_shadow", _shadowBox ??= new BoxMesh { Size = Vector3.One }, xf.Select(t => t * box).ToList(), null,
                GeometryInstance3D.ShadowCastingSetting.ShadowsOnly);
        }
        if (fadeR > 0f) foreach (var l in nearBySector.Values) foreach (var (m, loc, bx) in l) _fade.AddInstances([m], [loc], bx, fadeR, fadeH);
        if (solid != SolidShape.None)
        {
            var s0 = ModelRegistry.CreateGlb(model, 0)!;
            var smi = (MeshInstance3D)s0.GetChild(0);
            AddInstanceSolids(xf, smi.Transform * smi.Mesh.GetAabb(), solid);
            s0.Free();
        }
        return true;
    }

    private static BoxMesh? _shadowBox;

    private static bool FreeAnd(Node n) { n.Free(); return true; }

    /// <summary>One aliased glb placed as a node (landmarks): null when the name has no glb.</summary>
    private Node3D? GlbNode(string model, Vector3 pos, float yaw = 0f, Vector3? scale = null, Node? parent = null, bool shadow = true, int variant = 0)
    {
        var n = ModelRegistry.CreateGlb(model, variant);
        if (n is null) return null;
        n.Position = pos;
        n.Basis = new Basis(Vector3.Up, yaw) * Basis.FromScale(scale ?? Vector3.One);
        foreach (var c in n.GetChildren()) if (c is GeometryInstance3D g) { g.Layers = PopLayers.World; g.CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off; }
        (parent ?? _geo).AddChild(n);
        DrawStats += CountMeshes(n);
        return n;
    }

    /// <summary>A named part of a glb (or the glb without some parts) as a mesh node placed in model space (<paramref name="xf"/>) times the part's own placement.</summary>
    private MeshInstance3D? GlbPart(string stem, string? part, string[]? without, Transform3D xf, Node parent, string name, bool shadow = true, float fold = GlbProp.DefaultFold)
    {
        var g = GlbProp.Load(stem, part, without, true, fold);
        if (g is null) return null;
        var mi = new MeshInstance3D { Name = name, Mesh = g.Mesh, Transform = xf * g.PartXf, Layers = PopLayers.World,
            CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off };
        parent.AddChild(mi);
        DrawStats++;
        return mi;
    }

    private const float TunnelScale = 1.55f;

    /// <summary>World AABB of a node tree (meshes only).</summary>
    private static Aabb AabbOf(Node n)
    {
        Aabb? bb = null;
        void Walk(Node x)
        {
            if (x is VisualInstance3D v && x is Node3D n3 && n3.IsInsideTree()) { var b = n3.GlobalTransform * v.GetAabb(); bb = bb is null ? b : bb.Value.Merge(b); }
            foreach (var c in x.GetChildren()) Walk(c);
        }
        Walk(n);
        return bb ?? new Aabb();
    }

    /// <summary>An axis-aligned building as a camera solid (shrunk by <paramref name="inset"/> so eaves and lamps do not count).</summary>
    private void AddBoxSolids(Aabb b, float inset)
    {
        var c = b.GetCenter();
        _occ.Add(OccluderVolume.Box(c.X, c.Z, 0f, MathF.Max(0.3f, b.Size.X / 2f - inset), MathF.Max(0.3f, b.Size.Z / 2f - inset), b.Position.Y, b.Position.Y + b.Size.Y - inset * 0.5f));
    }

    /// <summary>The presents banked against a gift-mound block: the art's wrapped boxes, each stretched to the stand-in's size (one MultiMesh per box design).</summary>
    private bool BuildGlbMound(PopFloor f)
    {
        string[] kinds = ["giftBoxA", "giftBoxB", "giftBoxC", "present"];
        if (ModelRegistry.Variants("present") == 0) return false;
        var bounds = new Dictionary<string, Aabb>();
        foreach (var k in kinds)
        {
            var n = ModelRegistry.CreateGlb(k);
            if (n is null) continue;
            var mi = (MeshInstance3D)n.GetChild(0);
            bounds[k] = mi.Transform * mi.Mesh.GetAabb();
            n.Free();
        }
        var lists = kinds.ToDictionary(k => k, _ => new List<Transform3D>());
        int i = 0;
        foreach (var g in PopArenaModels.GiftMoundLayout())
        {
            string k = g.Size.Y > 2.6f && bounds.ContainsKey("present") ? "present" : kinds[(i * 7 + 3) % 3];
            if (!bounds.TryGetValue(k, out var bb)) k = bounds.Keys.First();
            bb = bounds[k];
            i++;
            // keep the art's proportions (bows and wrapping stay square): the height is exact (boxes stack), the footprint within -25/+30 % of it
            var raw = new Vector3(g.Size.X / bb.Size.X, g.Size.Y / bb.Size.Y, g.Size.Z / bb.Size.Z);
            var scl = new Vector3(Math.Clamp(raw.X, raw.Y * 0.75f, raw.Y * 1.3f), raw.Y, Math.Clamp(raw.Z, raw.Y * 0.75f, raw.Y * 1.3f));
            var basis = new Basis(Vector3.Up, Mathf.DegToRad(g.YawDeg)) * Basis.FromScale(scl);
            lists[k].Add(new Transform3D(basis, new Vector3(f.X + g.Pos.X, g.Pos.Y, f.Z + g.Pos.Z)));
        }
        foreach (var (k, l) in lists) if (l.Count > 0) ScatterGlb(k, l, "MoundGifts_" + k, null, true, 1.6f, 1.2f, boxShadow: true, solid: SolidShape.Box);
        return true;
    }

    /// <summary>The Snow Globe carousel art without its canopy (the Christmas tree stands in the middle): the deck stretched to the data's 9 m radius,
    /// the six brass posts and the gallopers on the data's pole circle. Posts and horses turn with the deck and are camera solids (rewritten per frame).</summary>
    private bool BuildGlbCarousel(PopElementRt? disc)
    {
        if (!GlbProp.Exists("globe_carousel")) return false;
        float R = disc?.Data.R > 0 ? disc.Data.R : 9f;
        var deck = GlbPart("globe_carousel", "Platform", ["Canopy", "Trim_Gallopers", "Trim_Poles"], new Transform3D(Basis.FromScale(new Vector3(R / 8f, 0.42f, R / 8f)), Vector3.Zero), _carouselSpin, "Deck");
        if (deck is null) return false;
        var poles = Model.Solids.Where(s => s.Spin != 0f).ToArray();
        float poleR = poles.Length > 0 ? MathF.Sqrt(poles[0].X * poles[0].X + poles[0].Z * poles[0].Z) : 6.5f;
        float sxz = poleR / 6.6f, sy = 0.72f;
        var up = new Transform3D(Basis.FromScale(new Vector3(sxz, sy, sxz)), new Vector3(0, 0.42f - 0.96f * sy, 0));
        GlbPart("globe_carousel", "Trim_Poles", null, up, _carouselSpin, "Posts");
        GlbPart("globe_carousel", "Trim_Gallopers", null, up, _carouselSpin, "Gallopers");
        float top = 0.42f - 0.96f * sy + 7.52f * sy;
        var brass = new PropParts();
        foreach (var s in poles) brass.For("@gold").Sphere(0.32f, new Vector3(s.X, top + 0.15f, s.Z), new Color("E6B045"), null, 10);
        var bn = brass.Build("Finials", false); SetLayers(bn); _carouselSpin.AddChild(bn); DrawStats += CountMeshes(bn);
        float omega = disc?.Rt.Omega ?? 0.35f;
        _updaters.Add((f, age, dt) => _carouselSpin.Rotation = new Vector3(0, -omega * f.Ck, 0));
        // posts and gallopers: moving camera solids; the deck: a floor the camera stays above
        foreach (var s in poles)
        {
            AddSpinOccluder(s.X, s.Z, 0.45f, 0f, top + 0.4f, omega);
            float a = MathF.Atan2(s.X, -s.Z), hr = poleR * 1.08f;
            AddSpinOccluder(MathF.Sin(a) * hr, -MathF.Cos(a) * hr, 1.15f, 0.3f, 3.9f, omega);
        }
        _occ.Add(OccluderVolume.Cylinder(0, 0, R + 0.1f, -1f, 0.5f));
        _updaters.Add(UpdateSpinOccluders);
        // no fade for the carousel as a whole: posts and horses are camera solids (cameras keep out and look past them)
        return true;
    }

    /// <summary> (carousel poles and horses): occluder slots rewritten every frame.</summary>
    private readonly List<(int Slot, float R0, float A0, float Rad, float Y0, float Y1, float Omega)> _spinOcc = new();

    private void AddSpinOccluder(float x, float z, float rad, float y0, float y1, float omega)
    {
        _spinOcc.Add((_occ.Count, MathF.Sqrt(x * x + z * z), MathF.Atan2(x, -z), rad, y0, y1, omega));
        _occ.Add(OccluderVolume.Cylinder(x, z, rad, y0, y1));
    }

    private void UpdateSpinOccluders(PopFrame f, double age, double dt)
    {
        foreach (var s in _spinOcc)
        {
            // the carousel turns by -omega*t about +Y (see BuildCarousel): a point at angle a (atan2(x, -z)) moves to a - omega*t... in this frame +yaw is clockwise from north
            float a = s.A0 + s.Omega * f.Ck;
            _occ[s.Slot] = OccluderVolume.Cylinder(MathF.Sin(a) * s.R0, -MathF.Cos(a) * s.R0, s.Rad, s.Y0, s.Y1);
        }
    }

    // ---- houses at the rim (the art's cottages and the gingerbread bakery), facing the arena ----

    private List<(Vector3 P, float Yaw, string Model, float Hx, float Hz, float H)>? _houses;

    private List<(Vector3 P, float Yaw, string Model, float Hx, float Hz, float H)> RimHouses()
    {
        if (_houses is not null) return _houses;
        _houses = new();
        float R = Radius;
        if (R < 50f || ModelRegistry.Variants("cottage") == 0) return _houses;
        int n = R > 70f ? 11 : 6;
        for (int k = 0; k < n; k++)
        {
            float a = MathF.Tau * (k + 0.3f + 0.25f * PopNoise.Hash(k, 4.2f)) / n;
            bool bakery = k == 2 && R > 70f && ModelRegistry.Variants("bakery") > 0;
            float depth = bakery ? 7.6f : 5.6f, half = bakery ? 5.4f : 3.5f;
            float r = R - depth * 0.5f - 1.6f;
            float x = MathF.Sin(a) * r, z = -MathF.Cos(a) * r;
            // keep the floors, elements, landmarks and the camera cones free (test the corners too)
            bool bad = NearHard(x, z, half) || NearSpot(x, z) || InFootprint(x, z) || NearTrack(x, z, 3f + MathF.Max(half, depth * 0.5f));
            var side = new Vector3(MathF.Cos(a), 0, MathF.Sin(a));
            for (int c = -1; c <= 1 && !bad; c += 2) { var q = new Vector3(x, 0, z) + side * c * half; bad = NearHard(q.X, q.Z, 1.5f) || InFootprint(q.X, q.Z) || NearSpot(q.X, q.Z); }
            if (bad) continue;
            _houses.Add((new Vector3(x, HeightAt(x, z) - 0.12f, z), MathF.PI - a, bakery ? "bakery" : "cottage", half, depth * 0.5f, bakery ? 7.2f : 5.6f));
        }
        return _houses;
    }

    private bool NearHouse(float x, float z, float pad)
    {
        foreach (var h in RimHouses())
        {
            var d = new Vector3(x - h.P.X, 0, z - h.P.Z);
            var local = new Basis(Vector3.Up, -h.Yaw) * d;
            if (MathF.Abs(local.X) < h.Hx + pad && MathF.Abs(local.Z) < h.Hz + pad) return true;
        }
        return false;
    }

    private void BuildRimHouses()
    {
        var cott = new List<Transform3D>(); var cottTint = new List<Color>();
        foreach (var h in RimHouses())
        {
            if (h.Model == "bakery")
            {
                var b = GlbNode("bakery", h.P, h.Yaw, new Vector3(0.5f, 0.5f, 0.5f));
                if (b is not null) _fade.AddNode(b, h.P + new Vector3(0, 3.5f, 0), 6f);
            }
            else { cott.Add(new Transform3D(new Basis(Vector3.Up, h.Yaw), h.P)); cottTint.Add(Colors.White); }
            _occ.Add(OccluderVolume.Box(h.P.X, h.P.Z, h.Yaw, h.Hx - 0.3f, h.Hz - 0.3f, h.P.Y - 0.5f, h.P.Y + h.H));
        }
        if (cott.Count > 0) ScatterGlb("cottage", cott, "RimCottages", cottTint, true, 4.2f, 2.8f, solid: SolidShape.None);
        Log.Info("pop", $"  rim houses: {RimHouses().Count}");
    }
}
