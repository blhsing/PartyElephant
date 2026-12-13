using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Game.Minigames.Shared;

namespace PartyElephant.Game.Minigames;

/// <summary>A prop under construction: one <see cref="MgMesh"/> per material key, built into one MeshInstance3D per material (vertex colours tint the textures).</summary>
public sealed class PropParts
{
    private readonly Dictionary<string, MgMesh> _m = new();
    public bool World;
    public PropParts(bool world = false) { World = world; }
    public MgMesh For(string hint) { if (!_m.TryGetValue(hint, out var m)) _m[hint] = m = new MgMesh(); return m; }

    private static readonly Dictionary<string, Material> SpecialCache = new();

    public static Material MaterialFor(string key, bool world)
    {
        if (!key.StartsWith('@')) return PbrLib.Mat(key, world, true, PbrLib.Describe(key).Tex is not { } tid || tid.StartsWith("lib:") ? Colors.White : new Color(0.55f, 0.55f, 0.55f));
        if (SpecialCache.TryGetValue(key, out var c)) return c;
        StandardMaterial3D m = key switch
        {
            "@glow" => new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.3f, EmissionEnabled = true, Emission = new Color("FFC56A"), EmissionEnergyMultiplier = 3.0f },
            "@glowCool" => new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.3f, EmissionEnabled = true, Emission = new Color("BFE3FF"), EmissionEnergyMultiplier = 2.2f },
            "@bauble" => new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.08f, Metallic = 0.85f, MetallicSpecular = 0.7f },
            "@lacquer" => new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.22f, ClearcoatEnabled = true, Clearcoat = 0.8f, ClearcoatRoughness = 0.08f },
            "@paper" => new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.42f, ClearcoatEnabled = true, Clearcoat = 0.25f },
            "@satin" => new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.3f, RimEnabled = true, Rim = 0.3f, RimTint = 0.4f },
            "@gold" => new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.22f, Metallic = 1f, MetallicSpecular = 0.7f },
            _ => new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.95f },
        };
        return SpecialCache[key] = m;
    }

    public Node3D Build(string name, bool shadow = true)
    {
        var root = new Node3D { Name = name };
        foreach (var (key, m) in _m)
        {
            if (m.VertexCount == 0) continue;
            root.AddChild(new MeshInstance3D
            {
                Name = key.TrimStart('@'), Mesh = m.Build(), MaterialOverride = MaterialFor(key, World),
                CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off, Layers = PopLayers.World,
            });
        }
        return root;
    }
}

public static class PopMeshExt
{
    /// <summary>A ring (torus) of radius <paramref name="r"/> with tube radius <paramref name="tube"/>.</summary>
    public static MgMesh Ring(this MgMesh m, float tube, float r, Vector3 pos, Color col, Vector3? rotDeg = null, int rings = 28, int segs = 8) =>
        m.Torus(MathF.Max(0.005f, r - tube), r + tube, pos, col, rotDeg, rings, segs);
}

/// <summary>Procedural stand-ins for every model name of the arena. A glb of the same name under assets/minigames/pop/models replaces them.</summary>
public static class PopArenaModels
{
    private static bool _done;
    private static Color C(string h) => new(h);
    private static readonly Color NeedleA = C("1F5A36"), NeedleB = C("2B7040"), NeedleC = C("17472B"), SnowW = C("F2F7FF"), Bark = C("6B4A34"), Red = C("C4202E"), Gold = C("E6B045"), Cream = C("FAF6F0");

    public static void RegisterAll()
    {
        if (_done) return;
        _done = true;
        ModelRegistry.Register("firTree", () => Fir(5, 8f, 2.4f, 12));
        ModelRegistry.Register("pine", () => Fir(4, 5.5f, 1.5f, 10));
        ModelRegistry.Register("christmasTree", ChristmasTree);
        ModelRegistry.Register("boulder", Boulder);
        ModelRegistry.Register("snowman", Snowman);
        ModelRegistry.Register("giftStack", () => GiftStack(5, 1));
        ModelRegistry.Register("lantern", Lantern);
        ModelRegistry.Register("candyCane", CandyCaneModel);
        ModelRegistry.Register("itemBox", ItemBox);
        ModelRegistry.Register("icicle", IcicleModel);
        ModelRegistry.Register("drum", DrumModel);
        ModelRegistry.Register("tinCannon", CannonModel);
        ModelRegistry.Register("nutcracker", NutcrackerModel);
        ModelRegistry.Register("candyBlade", BladeModel);
        ModelRegistry.Register("trainLoco", Loco);
        ModelRegistry.Register("trainWagon", Wagon);
        ModelRegistry.Register("trainTunnel", TunnelPortal);
        ModelRegistry.Register("gingerbreadHouse", GingerbreadHouse);
        ModelRegistry.Register("giftMound", GiftMound);
        ModelRegistry.Register("logBridge", LogBridge);
        ModelRegistry.Register("frozenWaterfall", Waterfall);
        ModelRegistry.Register("sleighLift", Sleigh);
        ModelRegistry.Register("elfWorkshop", Workshop);
        ModelRegistry.Register("carousel", Carousel);
        ModelRegistry.Register("carouselHorse", () => CarouselHorse(Colors.White));
        ModelRegistry.Register("press", PressModel);
    }

    // ------------------------------------------------------------------ shared shape helpers

    /// <summary>A cone of fir needles with a jagged hem, apex up, base at c.Y.</summary>
    public static void Tier(MgMesh m, Vector3 c, float r, float h, int segs, Color baseCol, Color tipCol, float jag = 0.18f, float droop = 0.12f)
    {
        var apex = c + new Vector3(0, h, 0);
        for (int i = 0; i < segs; i++)
        {
            float a0 = MathF.Tau * i / segs, a1 = MathF.Tau * (i + 1) / segs, am = (a0 + a1) / 2;
            float r0 = r * (i % 2 == 0 ? 1f : 1f - jag), r1 = r * ((i + 1) % 2 == 0 ? 1f : 1f - jag);
            float y0 = c.Y - (i % 2 == 0 ? droop * h : 0f), y1 = c.Y - ((i + 1) % 2 == 0 ? droop * h : 0f);
            var p0 = new Vector3(c.X + MathF.Cos(a0) * r0, y0, c.Z + MathF.Sin(a0) * r0);
            var p1 = new Vector3(c.X + MathF.Cos(a1) * r1, y1, c.Z + MathF.Sin(a1) * r1);
            var outward = new Vector3(MathF.Cos(am), 0.4f, MathF.Sin(am));
            m.Tri(apex, p0, p1, tipCol.Lerp(baseCol, 0.35f), false, outward);
            m.Tri(new Vector3(c.X, c.Y - droop * h * 0.4f, c.Z), p1, p0, baseCol.Darkened(0.35f), false, Vector3.Down);
        }
    }

    public static Node3D Fir(int tiers, float h, float r, int segs)
    {
        var p = new PropParts();
        var tree = p.For("pineNeedlesFlockedSnow");
        var snow = p.For("powderSnowDrift");
        p.For("pineTrunkBark").Cyl(r * 0.07f, r * 0.12f, h * 0.3f, new Vector3(0, h * 0.15f, 0), Bark, 8);
        for (int t = 0; t < tiers; t++)
        {
            float f = t / (float)tiers;
            float tr = r * (1f - f * 0.82f), th = h * (0.34f - f * 0.1f);
            float ty = h * 0.12f + (h * 0.8f - th) * f;
            Tier(tree, new Vector3(0, ty, 0), tr, th, segs, t % 2 == 0 ? NeedleA : NeedleB, NeedleC);
            Tier(snow, new Vector3(0, ty + th * 0.2f, 0), tr * 0.8f, th * 0.62f, segs, SnowW, SnowW, 0.35f, 0.05f);
        }
        return p.Build("FirTree");
    }

    public static Node3D ChristmasTree()
    {
        var p = new PropParts();
        float H = 24f;
        var needles = p.For("pineNeedlesAndGlassBaubles");
        p.For("pineTrunkBark").Cyl(1.5f, 2.2f, 5f, new Vector3(0, 2.5f, 0), Bark, 14);
        int tiers = 9;
        var rnd = new Random(7);
        var baubles = p.For("@bauble");
        var lights = p.For("@glow");
        Color[] bc = [C("D9232E"), C("2E6BE0"), C("F2B632"), C("E34BB0"), C("23B39A"), C("F2F2F5")];
        for (int t = 0; t < tiers; t++)
        {
            float f = t / (float)tiers;
            float r = 9.2f * MathF.Pow(1f - f, 0.95f) + 1.2f, th = 5.8f - f * 1.4f, y = 3.5f + f * 17f;
            Tier(needles, new Vector3(0, y, 0), r, th, 22, t % 2 == 0 ? NeedleA : NeedleB, NeedleC, 0.2f, 0.16f);
            Tier(p.For("powderSnowDrift"), new Vector3(0, y + th * 0.18f, 0), r * 0.74f, th * 0.55f, 22, SnowW, SnowW, 0.4f, 0.04f);
            int nb = (int)(5 + r * 1.3f);
            for (int b = 0; b < nb; b++)
            {
                float a = (float)rnd.NextDouble() * MathF.Tau, rr = r * (0.55f + 0.42f * (float)rnd.NextDouble());
                float yy = y + th * (1f - rr / r) * 0.9f - 0.4f;
                baubles.Sphere(0.42f + 0.25f * (float)rnd.NextDouble(), new Vector3(MathF.Cos(a) * rr, yy, MathF.Sin(a) * rr), bc[rnd.Next(bc.Length)], null, 10);
            }
            for (int b = 0; b < 16; b++)
            {
                float a = b * MathF.Tau / 16 + t * 0.7f, rr = r * (0.35f + 0.6f * b / 16f);
                lights.Sphere(0.16f, new Vector3(MathF.Cos(a) * rr, y + th * (1f - rr / r) * 0.92f, MathF.Sin(a) * rr), C("FFF1C7"), null, 6);
            }
        }
        p.For("@gold").Ring(0.1f, 2.4f, new Vector3(0, H - 5.5f, 0), Gold, null, 24, 6);
        p.For("@glow").Star(1.9f, 0.8f, 0.7f, new Vector3(0, H + 0.4f, 0), C("FFE08A"));
        return p.Build("ChristmasTree");
    }

    public static Node3D Boulder()
    {
        var root = new Node3D { Name = "Boulder" };
        root.AddChild(new MeshInstance3D { Mesh = PopMeshUtil.Blob(11, 12, 18, 0.34f, 1.6f, 0.35f, null, 0.18f), MaterialOverride = PbrLib.Mat("mossyGraniteSnow", false), Layers = PopLayers.World });
        root.AddChild(new MeshInstance3D { Mesh = PopMeshUtil.Blob(12, 10, 14, 0.2f, 2f, 0.2f), MaterialOverride = PbrLib.Mat("powderSnowDrift", false), Layers = PopLayers.World, Position = new Vector3(0, 0.55f, 0), Scale = new Vector3(0.8f, 0.42f, 0.8f) });
        return root;
    }

    public static Node3D Snowman()
    {
        var p = new PropParts();
        var s = p.For("compactSnowCarrotNose");
        s.Sphere(0.9f, new Vector3(0, 0.8f, 0), SnowW, new Vector3(1, 0.9f, 1), 18);
        s.Sphere(0.68f, new Vector3(0, 2.0f, 0), SnowW, null, 16);
        s.Sphere(0.5f, new Vector3(0, 2.95f, 0), SnowW, null, 14);
        var lac = p.For("@lacquer");
        lac.Cyl(0.46f, 0.46f, 0.55f, new Vector3(0, 3.55f, 0), C("1B1B22"), 14);
        lac.Cyl(0.7f, 0.7f, 0.08f, new Vector3(0, 3.3f, 0), C("1B1B22"), 16);
        lac.Cyl(0.47f, 0.47f, 0.12f, new Vector3(0, 3.4f, 0), Red, 14);
        lac.Cyl(0.0f, 0.1f, 0.6f, new Vector3(0, 2.95f, -0.62f), C("F27A1A"), 8, new Vector3(-90, 0, 0));
        p.For("@satin").Ring(0.14f, 0.55f, new Vector3(0, 2.5f, 0), Red, null, 16, 8);
        lac.Sphere(0.07f, new Vector3(-0.17f, 3.1f, -0.44f), C("101010"), null, 6);
        lac.Sphere(0.07f, new Vector3(0.17f, 3.1f, -0.44f), C("101010"), null, 6);
        foreach (float y in new[] { 1.85f, 2.15f, 1.3f }) lac.Sphere(0.07f, new Vector3(0, y, -0.67f), C("101010"), null, 6);
        p.For("pineTrunkBark").Cyl(0.04f, 0.06f, 1.2f, new Vector3(-1.0f, 2.2f, 0), Bark, 6, new Vector3(0, 0, 60));
        p.For("pineTrunkBark").Cyl(0.04f, 0.06f, 1.2f, new Vector3(1.0f, 2.2f, 0), Bark, 6, new Vector3(0, 0, -60));
        return p.Build("Snowman");
    }

    public static Node3D GiftStack(int count, int seed)
    {
        var p = new PropParts();
        var rnd = new Random(seed * 17 + 3);
        Color[] papers = [C("C8283C"), C("1F8F54"), C("2E5FBF"), C("E9B42B"), C("9A3DB5"), C("F1ECE4")];
        float y = 0;
        for (int i = 0; i < count; i++)
        {
            float w = 1.6f - i * 0.2f + (float)rnd.NextDouble() * 0.5f, h = 0.9f + (float)rnd.NextDouble() * 0.6f;
            int pi = rnd.Next(papers.Length);
            Gift(p, new Vector3((float)rnd.NextDouble() * 0.6f - 0.3f, y, (float)rnd.NextDouble() * 0.6f - 0.3f), new Vector3(w, h, w * (0.8f + 0.3f * (float)rnd.NextDouble())), papers[pi], papers[(pi + 2 + rnd.Next(3)) % papers.Length], (float)rnd.NextDouble() * 50f - 25f);
            y += h * 0.95f;
        }
        return p.Build("GiftStack");
    }

    /// <summary>A wrapped present: satin ribbon cross, bow, glossy paper.</summary>
    public static void Gift(PropParts p, Vector3 pos, Vector3 size, Color paper, Color ribbon, float yawDeg)
    {
        var rot = new Vector3(0, yawDeg, 0);
        var basis = Basis.FromEuler(new Vector3(0, Mathf.DegToRad(yawDeg), 0));
        var c = pos + new Vector3(0, size.Y / 2, 0);
        p.For("@paper").Box(size, c, paper, rot);
        var rb = p.For("@satin");
        rb.Box(new Vector3(size.X * 1.015f, size.Y * 1.015f, size.Z * 0.16f), c, ribbon, rot);
        rb.Box(new Vector3(size.X * 0.16f, size.Y * 1.015f, size.Z * 1.015f), c, ribbon, rot);
        float bs = MathF.Min(size.X, size.Z) * 0.2f;
        var top = pos + new Vector3(0, size.Y, 0);
        rb.Sphere(bs, top + basis * new Vector3(-bs * 0.9f, bs * 0.45f, 0), ribbon, new Vector3(1.1f, 0.7f, 0.7f), 10);
        rb.Sphere(bs, top + basis * new Vector3(bs * 0.9f, bs * 0.45f, 0), ribbon, new Vector3(1.1f, 0.7f, 0.7f), 10);
        rb.Sphere(bs * 0.45f, top + basis * new Vector3(0, bs * 0.4f, 0), ribbon.Darkened(0.15f), null, 8);
    }

    public static Node3D Lantern()
    {
        var p = new PropParts();
        p.For("@glow").Sphere(0.32f, Vector3.Zero, C("FFB45A"), new Vector3(1, 1.25f, 1), 12);
        p.For("@gold").Cyl(0.1f, 0.18f, 0.1f, new Vector3(0, 0.42f, 0), Gold, 8);
        p.For("@gold").Cyl(0.18f, 0.1f, 0.1f, new Vector3(0, -0.42f, 0), Gold, 8);
        return p.Build("Lantern", false);
    }

    public static Node3D CandyCaneModel()
    {
        var p = new PropParts();
        var m = p.For("@lacquer");
        float h = 2.4f, r = 0.16f;
        int n = 10;
        for (int k = 0; k < n; k++) m.Cyl(r, r, h / n * 1.02f, new Vector3(0, h / n * (k + 0.5f), 0), k % 2 == 0 ? Red : Cream, 10);
        float hr = r * 3.4f;
        for (int k = 0; k < 9; k++)
        {
            float a = MathF.PI * (k + 0.5f) / 9f;
            m.Sphere(r * 1.05f, new Vector3(hr - MathF.Cos(a) * hr, h + MathF.Sin(a) * hr, 0), k % 2 == 0 ? Cream : Red, null, 8);
        }
        return p.Build("CandyCane");
    }

    // ------------------------------------------------------------------ item box
    public static Node3D ItemBox()
    {
        var p = new PropParts();
        p.For("@paper").Box(new Vector3(1.5f, 1.5f, 1.5f), new Vector3(0, 0.75f, 0), C("D9283D"));
        var gold = p.For("@gold");
        gold.Box(new Vector3(1.56f, 0.12f, 1.56f), new Vector3(0, 0.1f, 0), Gold);
        gold.Box(new Vector3(1.56f, 0.12f, 1.56f), new Vector3(0, 1.4f, 0), Gold);
        foreach (float sx in new[] { -1f, 1f }) foreach (float sz in new[] { -1f, 1f }) gold.Box(new Vector3(0.12f, 1.5f, 0.12f), new Vector3(sx * 0.72f, 0.75f, sz * 0.72f), Gold);
        var rb = p.For("@satin");
        rb.Box(new Vector3(1.53f, 1.53f, 0.22f), new Vector3(0, 0.75f, 0), C("FFF3D6"));
        rb.Box(new Vector3(0.22f, 1.53f, 1.53f), new Vector3(0, 0.75f, 0), C("FFF3D6"));
        rb.Sphere(0.34f, new Vector3(-0.33f, 1.72f, 0), C("FFF3D6"), new Vector3(1.2f, 0.75f, 0.8f), 10);
        rb.Sphere(0.34f, new Vector3(0.33f, 1.72f, 0), C("FFF3D6"), new Vector3(1.2f, 0.75f, 0.8f), 10);
        var q = p.For("@glow");
        foreach (float yaw in new[] { 0f, 90f, 180f, 270f })
        {
            var b = Basis.FromEuler(new Vector3(0, Mathf.DegToRad(yaw), 0));
            var o = b * new Vector3(0, 0, -0.79f);
            for (int k = 0; k < 6; k++)
            {
                float a = -MathF.PI * 0.9f + k * 0.9f;
                q.Sphere(0.075f, o + b * new Vector3(MathF.Cos(a) * 0.22f, 0.98f + MathF.Sin(a) * 0.2f - 0.15f, 0), C("FFE9A0"), null, 5);
            }
            q.Sphere(0.08f, o + b * new Vector3(0, 0.4f, 0), C("FFE9A0"), null, 5);
            q.Sphere(0.09f, o + b * new Vector3(0, 0.22f, 0), C("FFE9A0"), null, 5);
        }
        return p.Build("ItemBox", false);
    }

    // ------------------------------------------------------------------ elements
    public static Node3D IcicleModel()
    {
        var p = new PropParts();
        var m = p.For("clearGlassIcicle");
        int segs = 8; float L = 6f, r = 0.8f;
        var tip = new Vector3(0, -L, 0);
        for (int i = 0; i < segs; i++)
        {
            float a0 = MathF.Tau * i / segs, a1 = MathF.Tau * (i + 1) / segs;
            float rr = r * (0.8f + 0.35f * ((i * 7) % 3) / 2f);
            var p0 = new Vector3(MathF.Cos(a0) * rr, 0, MathF.Sin(a0) * rr);
            var p1 = new Vector3(MathF.Cos(a1) * rr, 0, MathF.Sin(a1) * rr);
            m.Tri(p0, tip, p1, Colors.White, false, (p0 + p1) * 0.5f);
            m.Tri(Vector3.Zero, p1, p0, Colors.White, false, Vector3.Up);
        }
        return p.Build("Icicle", false);
    }

    public static Node3D DrumModel()
    {
        var p = new PropParts();
        var shell = p.For("@lacquer");
        shell.Cyl(3.0f, 3.0f, 1.2f, new Vector3(0, 0.6f, 0), C("C42235"), 32);
        shell.Cyl(3.1f, 3.1f, 0.14f, new Vector3(0, 0.07f, 0), C("EFD58A"), 32);
        shell.Cyl(3.1f, 3.1f, 0.14f, new Vector3(0, 1.13f, 0), C("EFD58A"), 32);
        var gold = p.For("@gold");
        for (int i = 0; i < 16; i++)
        {
            float a = MathF.Tau * i / 16;
            gold.Sphere(0.1f, new Vector3(MathF.Cos(a) * 3.12f, 0.6f, MathF.Sin(a) * 3.12f), Gold, null, 6);
        }
        p.For("paintedToyDrumSkin").Cyl(2.95f, 2.95f, 0.1f, new Vector3(0, 1.28f, 0), C("F6EFDD"), 32);
        var rope = p.For("@satin");
        for (int i = 0; i < 24; i++)
        {
            float a0 = MathF.Tau * i / 24, a1 = MathF.Tau * (i + 1) / 24;
            bool up = i % 2 == 0;
            var s = new Vector3(MathF.Cos(a0) * 3.05f, up ? 0.2f : 1.0f, MathF.Sin(a0) * 3.05f);
            var e = new Vector3(MathF.Cos(a1) * 3.05f, up ? 1.0f : 0.2f, MathF.Sin(a1) * 3.05f);
            rope.Box(new Vector3(0.05f, 0.05f, (e - s).Length()), (s + e) / 2, C("F1E4C3"), new Vector3(0, -Mathf.RadToDeg(MathF.Atan2(e.X - s.X, -(e.Z - s.Z))) + 180f, 0));
        }
        return p.Build("Drum");
    }

    public static Node3D CannonModel()
    {
        var root = new Node3D { Name = "TinCannon" };
        var barrel = new Node3D { Name = "Barrel", Position = new Vector3(0, 1.25f, 0) };
        var bp = new PropParts();
        bp.For("paintedTinCannon").Cyl(0.55f, 0.7f, 2.4f, Vector3.Zero, C("2D7A45"), 18, new Vector3(90, 0, 0));
        bp.For("@gold").Ring(0.06f, 0.72f, new Vector3(0, 0, 1.2f), Gold, new Vector3(90, 0, 0), 18, 6);
        bp.For("@gold").Ring(0.06f, 0.6f, new Vector3(0, 0, -0.5f), Gold, new Vector3(90, 0, 0), 18, 6);
        bp.For("@lacquer").Cyl(0.4f, 0.4f, 0.1f, new Vector3(0, 0, 1.25f), C("05080A"), 14, new Vector3(90, 0, 0));
        barrel.AddChild(bp.Build("BarrelMesh"));
        root.AddChild(barrel);
        var w = new PropParts();
        foreach (float sx in new[] { -1f, 1f })
        {
            w.For("woodenTrapdoorHatch").Cyl(0.85f, 0.85f, 0.25f, new Vector3(sx * 0.95f, 0.85f, 0.1f), C("B33A2E"), 18, new Vector3(0, 0, 90));
            w.For("@gold").Cyl(0.3f, 0.3f, 0.3f, new Vector3(sx * 0.95f, 0.85f, 0.1f), Gold, 10, new Vector3(0, 0, 90));
        }
        w.For("paintedTinCannon").Box(new Vector3(1.5f, 0.35f, 1.6f), new Vector3(0, 0.95f, 0.1f), C("2D7A45"));
        root.AddChild(w.Build("Carriage"));
        return root;
    }

    public static Node3D NutcrackerModel()
    {
        var root = new Node3D { Name = "Nutcracker" };
        var p = new PropParts();
        var coat = p.For("paintedWoodNutcracker");
        coat.Box(new Vector3(1.1f, 1.5f, 0.8f), new Vector3(0, 1.45f, 0), C("B0202F"));
        coat.Cyl(0.5f, 0.55f, 0.9f, new Vector3(0, 0.45f, 0), C("1D2A66"), 14);
        p.For("@lacquer").Box(new Vector3(0.5f, 0.45f, 0.5f), new Vector3(-0.28f, 0.2f, 0), C("141418"));
        p.For("@lacquer").Box(new Vector3(0.5f, 0.45f, 0.5f), new Vector3(0.28f, 0.2f, 0), C("141418"));
        p.For("@gold").Box(new Vector3(1.15f, 0.12f, 0.85f), new Vector3(0, 0.95f, 0), Gold);
        for (int i = 0; i < 4; i++) p.For("@gold").Sphere(0.07f, new Vector3(-0.2f + (i % 2) * 0.4f, 1.6f + (i / 2) * 0.4f, -0.42f), Gold, null, 6);
        p.For("@paper").Sphere(0.5f, new Vector3(0, 2.5f, 0), C("EBC3A3"), null, 14);
        p.For("@satin").Sphere(0.42f, new Vector3(0, 2.2f, -0.2f), C("F5F5F2"), new Vector3(1, 0.8f, 0.9f), 10);
        p.For("@lacquer").Cyl(0.42f, 0.5f, 0.9f, new Vector3(0, 3.1f, 0), C("A5202E"), 14);
        p.For("@gold").Cyl(0.5f, 0.5f, 0.08f, new Vector3(0, 2.7f, 0), Gold, 14);
        root.AddChild(p.Build("Soldier"));
        return root;
    }

    /// <summary>The nutcracker's swinging arm along local -Z (world metres, not the soldier's scale): a sleeve as thick as the arm's capsule in the
    /// sim (<paramref name="radius"/>, JinglePop.ArmRadius) from the pivot to <paramref name="length"/>, the glove as the round end, the drumstick on top.</summary>
    public static Node3D NutcrackerArm(float length, float radius)
    {
        var ap = new PropParts();
        float d = radius * 2f;
        ap.For("paintedWoodNutcracker").Box(new Vector3(d, d, length), new Vector3(0, 0, -length * 0.5f), C("B0202F"));
        ap.For("@gold").Box(new Vector3(d * 1.04f, d * 0.2f, 0.3f), new Vector3(0, 0, -length * 0.82f), Gold);
        ap.For("@satin").Sphere(radius, new Vector3(0, 0, -length), C("F5F5F2"), null, 12);
        ap.For("@lacquer").Cyl(0.09f, 0.09f, 1.4f, new Vector3(0, radius + 0.55f, -length), C("E8D2A2"), 8);
        ap.For("@lacquer").Sphere(0.2f, new Vector3(0, radius + 1.3f, -length), Red, null, 8);
        return ap.Build("Arm");
    }

    public static Node3D BladeModel()
    {
        var root = new Node3D { Name = "CandyBlade" };
        var post = new PropParts();
        var m = post.For("@lacquer");
        for (int k = 0; k < 8; k++) m.Cyl(0.32f, 0.38f, 0.28f, new Vector3(0, 0.14f + k * 0.28f, 0), k % 2 == 0 ? Red : Cream, 12);
        m.Sphere(0.85f, new Vector3(0, 2.4f, 0), C("F4A6C2"), new Vector3(1, 0.4f, 1), 16);
        root.AddChild(post.Build("Post"));
        return root;
    }

    /// <summary>One arm of a candy-cane blade, along local -Z, striped.</summary>
    public static Node3D BladeArm(float length, float thick)
    {
        var p = new PropParts();
        var m = p.For("@lacquer");
        int segs = Math.Max(4, (int)(length / 0.7f));
        float sl = length / segs;
        for (int k = 0; k < segs; k++) m.Cyl(thick * 0.5f, thick * 0.5f, sl * 1.01f, new Vector3(0, 0, -(k + 0.5f) * sl), k % 2 == 0 ? Red : Cream, 10, new Vector3(90, 0, 0));
        m.Sphere(thick * 0.55f, new Vector3(0, 0, -length), Red, null, 10);
        return p.Build("Arm");
    }

    /// <summary>All arms of a blade merged into one mesh, along local -Z at even angles (the node is rotated as a whole).</summary>
    public static Node3D BladeArms(int arms, float length, float thick)
    {
        var p = new PropParts();
        var m = p.For("@lacquer");
        int segs = Math.Max(4, (int)(length / 0.7f));
        float sl = length / segs;
        for (int a = 0; a < arms; a++)
        {
            float yaw = -a * MathF.Tau / arms;
            var basis = new Basis(Vector3.Up, yaw);
            for (int k = 0; k < segs; k++)
                m.Cyl(thick * 0.5f, thick * 0.5f, sl * 1.01f, basis * new Vector3(0, 0, -(k + 0.5f) * sl), k % 2 == 0 ? Red : Cream, 10, new Vector3(90, Mathf.RadToDeg(yaw), 0));
            m.Sphere(thick * 0.55f, basis * new Vector3(0, 0, -length), Red, null, 10);
        }
        return p.Build("Arms");
    }

    public static Node3D PressModel()
    {
        var p = new PropParts();
        p.For("brushedSteelPress").Box(new Vector3(5.6f, 1.6f, 5.6f), new Vector3(0, 0.8f, 0), C("9AA3AD"));
        var haz = p.For("@paper");
        for (int i = 0; i < 8; i++) haz.Box(new Vector3(0.7f, 0.22f, 5.62f), new Vector3(-2.45f + i * 0.7f, 1.0f, 0), i % 2 == 0 ? C("F2C21B") : C("1A1A1A"));
        p.For("@glow").Sphere(0.3f, new Vector3(2.4f, 1.75f, 2.4f), C("FF3B2A"), null, 8);
        return p.Build("PressHead");
    }

    public static Node3D Loco()
    {
        var p = new PropParts();
        var tin = p.For("paintedTinTrain");
        tin.Cyl(1.25f, 1.25f, 4.2f, new Vector3(0, 1.9f, -0.7f), C("1F2428"), 18, new Vector3(90, 0, 0));
        tin.Box(new Vector3(2.5f, 2.4f, 2.4f), new Vector3(0, 2.1f, 2.3f), C("C0232B"));
        tin.Box(new Vector3(2.7f, 0.2f, 2.6f), new Vector3(0, 3.4f, 2.3f), C("8E1A21"));
        tin.Box(new Vector3(2.4f, 0.5f, 6.6f), new Vector3(0, 0.75f, 0.3f), C("C0232B"));
        tin.Cyl(0.45f, 0.55f, 1.2f, new Vector3(0, 3.7f, -2.2f), C("1F2428"), 14);
        p.For("@gold").Ring(0.06f, 0.5f, new Vector3(0, 4.3f, -2.2f), Gold, null, 16, 6);
        p.For("@gold").Cyl(0.3f, 0.3f, 0.6f, new Vector3(0, 3.5f, -0.5f), Gold, 10);
        p.For("@glow").Sphere(0.4f, new Vector3(0, 2.0f, -2.95f), C("FFF0B8"), null, 10);
        foreach (float sx in new[] { -1f, 1f })
            foreach (float z in new[] { -2.0f, 0f, 2.2f })
            {
                p.For("@lacquer").Cyl(0.65f, 0.65f, 0.3f, new Vector3(sx * 1.3f, 0.65f, z), C("B8242B"), 16, new Vector3(0, 0, 90));
                p.For("@gold").Cyl(0.18f, 0.18f, 0.34f, new Vector3(sx * 1.3f, 0.65f, z), Gold, 8, new Vector3(0, 0, 90));
            }
        return p.Build("TrainLoco");
    }

    public static Node3D Wagon()
    {
        var p = new PropParts();
        var tin = p.For("paintedTinTrain");
        tin.Box(new Vector3(3.2f, 0.5f, 6.8f), new Vector3(0, 0.75f, 0), C("1F6A3C"));
        tin.Box(new Vector3(3.2f, 1.5f, 0.25f), new Vector3(0, 1.75f, -3.3f), C("1F6A3C"));
        tin.Box(new Vector3(3.2f, 1.5f, 0.25f), new Vector3(0, 1.75f, 3.3f), C("1F6A3C"));
        tin.Box(new Vector3(0.25f, 1.5f, 6.8f), new Vector3(-1.5f, 1.75f, 0), C("2A8A50"));
        tin.Box(new Vector3(0.25f, 1.5f, 6.8f), new Vector3(1.5f, 1.75f, 0), C("2A8A50"));
        p.For("@gold").Box(new Vector3(3.3f, 0.14f, 6.9f), new Vector3(0, 2.55f, 0), Gold);
        foreach (float sx in new[] { -1f, 1f })
            foreach (float z in new[] { -2.3f, 2.3f })
                p.For("@lacquer").Cyl(0.6f, 0.6f, 0.3f, new Vector3(sx * 1.45f, 0.6f, z), C("B8242B"), 14, new Vector3(0, 0, 90));
        Gift(p, new Vector3(-0.5f, 1.0f, -1.2f), new Vector3(1.2f, 1.0f, 1.2f), C("D9283D"), C("FFF3D6"), 10);
        Gift(p, new Vector3(0.6f, 1.0f, 1.2f), new Vector3(1.0f, 0.8f, 1.0f), C("2E5FBF"), C("F2B632"), -15);
        return p.Build("TrainWagon");
    }

    /// <summary>A stone portal arch facing along Z (open towards +-Z), no mound.</summary>
    public static Node3D TunnelPortal()
    {
        var p = new PropParts();
        var rock = p.For("mossyGraniteSnow");
        for (int side = -1; side <= 1; side += 2) rock.Box(new Vector3(2.4f, 7f, 3f), new Vector3(side * 5.0f, 3.5f, 0), C("9AA09A"));
        for (int i = 0; i <= 8; i++)
        {
            float a = MathF.PI * i / 8f;
            rock.Box(new Vector3(2.3f, 2.0f, 3f), new Vector3(MathF.Cos(a) * 5.0f, 7f + MathF.Sin(a) * 2.6f, 0), C("A8AEA6"), new Vector3(0, 0, Mathf.RadToDeg(a) - 90f));
        }
        p.For("powderSnowDrift").Box(new Vector3(13f, 0.8f, 3.4f), new Vector3(0, 10.2f, 0), SnowW);
        var ic = p.For("clearGlassIcicle");
        for (int i = 0; i < 9; i++)
        {
            float x = -4.0f + i * 1.0f, y = 6.8f + 2.5f * MathF.Sin(MathF.PI * (x + 5f) / 10f);
            ic.Cyl(0.0f, 0.13f, 0.9f + 0.7f * PopNoise.Hash(i, 1.1f), new Vector3(x, y - 0.5f, -1.4f), C("DDF1FF"), 5);
        }
        return p.Build("TrainTunnel");
    }

    // ------------------------------------------------------------------ landmarks
    /// <summary>Octagon-ish gingerbread walls ringing the summit, from the plateau (0) up to 4.5, centred on the summit disc.</summary>
    public static Node3D GingerbreadHouse()
    {
        var p = new PropParts();
        float topY = 4.5f;
        var walls = p.For("gingerbreadBakedBoard");
        var ic = p.For("royalIcing");
        var gl = p.For("@glow");
        int seg = 12; float rw = 6.35f;
        for (int i = 0; i < seg; i++)
        {
            float a0 = MathF.Tau * i / seg, a1 = MathF.Tau * (i + 1) / seg;
            var b0 = new Vector3(MathF.Sin(a0) * rw, 0, -MathF.Cos(a0) * rw); var b1 = new Vector3(MathF.Sin(a1) * rw, 0, -MathF.Cos(a1) * rw);
            var t0 = b0 + new Vector3(0, topY - 0.3f, 0); var t1 = b1 + new Vector3(0, topY - 0.3f, 0);
            var mid = (b0 + b1) * 0.5f; var dir = mid.Normalized(); var o = dir * 0.04f;
            walls.Quad(b0, b1, t1, t0, C("F2E6DA"), false, dir);   // the baked-biscuit scan carries the colour
            for (int k = 0; k < 4; k++)
            {
                float f0 = k / 4f, f1 = (k + 1) / 4f;
                var u0 = b0.Lerp(b1, f0) + o; var u1 = b0.Lerp(b1, f1) + o;
                float yA = topY - 0.9f + (k % 2 == 0 ? 0.0f : 0.5f), yB = topY - 0.9f + (k % 2 == 0 ? 0.5f : 0.0f);
                ic.Quad(u0 + new Vector3(0, yA, 0), u1 + new Vector3(0, yB, 0), u1 + new Vector3(0, yB - 0.28f, 0), u0 + new Vector3(0, yA - 0.28f, 0), C("F6F0E6"), false, dir);
            }
            if (i % 3 == 1)
            {
                var c = mid + o * 1.5f + new Vector3(0, 2.2f, 0);
                var right = new Vector3(-dir.Z, 0, dir.X);
                ic.Quad(c - right * 0.95f + new Vector3(0, -1.0f, 0), c + right * 0.95f + new Vector3(0, -1.0f, 0), c + right * 0.95f + new Vector3(0, 1.0f, 0), c - right * 0.95f + new Vector3(0, 1.0f, 0), C("F6F0E6"), false, dir);
                gl.Quad(c - right * 0.7f + dir * 0.03f + new Vector3(0, -0.75f, 0), c + right * 0.7f + dir * 0.03f + new Vector3(0, -0.75f, 0), c + right * 0.7f + dir * 0.03f + new Vector3(0, 0.75f, 0), c - right * 0.7f + dir * 0.03f + new Vector3(0, 0.75f, 0), C("FFC060"), false, dir);
            }
        }
        ic.Cyl(7.2f, 7.5f, 0.45f, new Vector3(0, topY - 0.25f, 0), C("F8F3EA"), 36);
        var drops = p.For("@lacquer");
        Color[] gd = [C("D9283D"), C("2E9B58"), C("F2B632"), C("9B4DC4"), C("E96FA8")];
        for (int i = 0; i < 36; i++)
        {
            float a = MathF.Tau * i / 36;
            var pos = new Vector3(MathF.Sin(a) * 7.3f, topY - 0.15f, -MathF.Cos(a) * 7.3f);
            if (i % 2 == 0) drops.Sphere(0.3f, pos + new Vector3(0, 0.1f, 0), gd[i / 2 % gd.Length], new Vector3(1, 0.85f, 1), 8);
            else ic.Sphere(0.42f, pos + new Vector3(0, -0.4f - 0.3f * PopNoise.Hash(i, 2.3f), 0), C("F8F3EA"), new Vector3(0.6f, 1.2f + PopNoise.Hash(i, 1.7f), 0.6f), 8);
        }
        walls.Box(new Vector3(2.2f, 2.8f, 0.2f), new Vector3(0, 1.4f, rw + 0.05f), C("6B3A1B"));
        for (int k = 0; k < 8; k++) { float a = MathF.PI * k / 7f; drops.Sphere(0.18f, new Vector3(-1.3f * MathF.Cos(a), 2.8f + 0.8f * MathF.Sin(a), rw + 0.15f), k % 2 == 0 ? Red : Cream, null, 6); }
        return p.Build("GingerbreadHouse");
    }

    /// <summary>Wrapped presents banked against the 12x12 terrain block (centre 0,0; top at 4.5) with a gap at +Z for the ramp.</summary>
    public static Node3D GiftMound()
    {
        var p = new PropParts();
        foreach (var g in GiftMoundLayout()) Gift(p, g.Pos, g.Size, g.Paper, g.Ribbon, g.YawDeg);
        return p.Build("GiftMound");
    }

    /// <summary>The presents banked against the mound (local to its centre): position of the bottom centre, size, paper and ribbon colours, yaw.</summary>
    public static List<(Vector3 Pos, Vector3 Size, Color Paper, Color Ribbon, float YawDeg)> GiftMoundLayout()
    {
        var list = new List<(Vector3, Vector3, Color, Color, float)>();
        var rnd = new Random(5);
        Color[] papers = [C("C8283C"), C("1F8F54"), C("2E5FBF"), C("E9B42B"), C("8E3DB5"), C("F1ECE4"), C("D8531E")];
        Color[] ribs = [C("F8E7B0"), C("F2F2F2"), C("E9B42B"), C("D9283D")];
        float half = 6f, top = 4.5f;
        for (int side = 0; side < 4; side++)
            for (int layer = 0; layer < 3; layer++)
            {
                float run = half * 2 + 3f;
                for (float t = -run / 2 + 1.2f; t < run / 2; t += 2.4f + (float)rnd.NextDouble() * 0.5f)
                {
                    float w = 2.2f + (float)rnd.NextDouble() * 1.2f, depth = 2.4f + (float)rnd.NextDouble();
                    float off = half + 0.2f + layer * 1.6f + depth * 0.45f;
                    float topAt = top - 0.2f - layer * 1.5f;
                    float hh = MathF.Min(2.2f + layer * 0.4f + (float)rnd.NextDouble(), topAt + 0.8f);
                    var b = Basis.FromEuler(new Vector3(0, Mathf.DegToRad(side * 90f), 0));
                    var pos = b * new Vector3(t, 0, off);
                    if (side == 0 && MathF.Abs(pos.X) < 5.5f) continue;    // ramp side (+Z)
                    var paper = papers[rnd.Next(papers.Length)];
                    list.Add((new Vector3(pos.X, topAt - hh, pos.Z), new Vector3(w, hh, depth), paper, ribs[rnd.Next(ribs.Length)], side * 90f + ((float)rnd.NextDouble() - 0.5f) * 14f));
                }
            }
        return list;
    }

    public static Node3D LogBridge()
    {
        var p = new PropParts();
        var logs = p.For("weatheredLogPlanks");
        float L = 28f;
        for (int i = 0; i < 7; i++)
        {
            float r = 0.46f + 0.05f * PopNoise.Hash(i, 3f);
            logs.Cyl(r, r, L + 0.6f, new Vector3(-2.55f + i * 0.85f, 4.5f - r * 0.95f, 0), C("FFFFFF"), 12, new Vector3(90, 0, 0));
        }
        for (int k = -6; k <= 6; k++) p.For("@satin").Box(new Vector3(6.1f, 0.12f, 0.22f), new Vector3(0, 4.12f, k * 2.1f), C("B89A62"));
        for (int k = 0; k < 14; k++) p.For("powderSnowDrift").Sphere(1f, new Vector3(k % 2 == 0 ? -2.8f : 2.8f, 4.42f, -12.5f + k * 1.9f), SnowW, new Vector3(0.45f, 0.18f, 1.1f), 8);
        return p.Build("LogBridge");
    }

    public static Node3D Waterfall()
    {
        var p = new PropParts();
        var ice = p.For("frozenWaterfallIce");
        var rnd = new Random(11);
        for (int i = 0; i < 17; i++)
        {
            float x = -8.4f + i * 1.05f;
            float len = 3.4f + (float)rnd.NextDouble() * 1.4f + (i % 3 == 0 ? 0.9f : 0f);
            float r = 0.62f + 0.25f * (float)rnd.NextDouble();
            ice.Cyl(r * 0.55f, r, len, new Vector3(x, 4.5f - len / 2f, -4.3f), C("FFFFFF"), 8);
            ice.Sphere(r * 0.6f, new Vector3(x, 4.5f - len, -4.3f), C("EAF6FF"), new Vector3(1, 1.2f, 1), 8);
        }
        ice.Box(new Vector3(17.5f, 0.9f, 1.6f), new Vector3(0, 4.45f, -4.3f), C("C9E5F7"));
        var rock = p.For("mossyGraniteBoulder");
        rock.Box(new Vector3(2.2f, 4.4f, 2f), new Vector3(-5.1f, 2.2f, -3.2f), C("9AA09A"));
        rock.Box(new Vector3(2.2f, 4.4f, 2f), new Vector3(5.1f, 2.2f, -3.2f), C("9AA09A"));
        p.For("@lacquer").Box(new Vector3(8.4f, 3.6f, 0.2f), new Vector3(0, 1.8f, -2.6f), C("07090C"));
        p.For("@glowCool").Sphere(0.35f, new Vector3(-1.5f, 0.9f, -2.3f), C("9BD3FF"), null, 8);
        p.For("@glowCool").Sphere(0.25f, new Vector3(1.8f, 1.5f, -2.3f), C("9BD3FF"), null, 8);
        return p.Build("FrozenWaterfall");
    }

    public static Node3D Sleigh()
    {
        var p = new PropParts();
        var red = p.For("paintedWoodSleigh");
        red.Box(new Vector3(3.6f, 0.5f, 6.4f), new Vector3(0, 1.05f, 0), C("B02030"));
        red.Box(new Vector3(0.3f, 1.4f, 6.2f), new Vector3(-1.75f, 1.7f, 0), C("C42436"));
        red.Box(new Vector3(0.3f, 1.4f, 6.2f), new Vector3(1.75f, 1.7f, 0), C("C42436"));
        red.Box(new Vector3(3.6f, 2.0f, 0.4f), new Vector3(0, 2.0f, 3.1f), C("C42436"), new Vector3(-12, 0, 0));
        var brass = p.For("@gold");
        foreach (float sx in new[] { -1f, 1f })
        {
            brass.Cyl(0.12f, 0.12f, 7.4f, new Vector3(sx * 1.6f, 0.35f, 0.2f), Gold, 8, new Vector3(90, 0, 0));
            brass.Cyl(0.08f, 0.08f, 0.8f, new Vector3(sx * 1.6f, 0.65f, -1.0f), Gold, 6);
            brass.Cyl(0.08f, 0.08f, 0.8f, new Vector3(sx * 1.6f, 0.65f, 2.0f), Gold, 6);
        }
        Gift(p, new Vector3(-0.7f, 1.3f, 1.2f), new Vector3(1.3f, 1.2f, 1.3f), C("2E5FBF"), C("F8E7B0"), 12);
        Gift(p, new Vector3(0.8f, 1.3f, 0.2f), new Vector3(1.1f, 0.9f, 1.1f), C("1F8F54"), C("F2F2F2"), -20);
        p.For("@satin").Sphere(1.3f, new Vector3(0, 2.0f, 1.9f), C("8A5A33"), new Vector3(1, 1.1f, 1.1f), 10);
        return p.Build("Sleigh");
    }

    public static Node3D Workshop()
    {
        var p = new PropParts();
        var wall = p.For("weatheredPlankSnowBrick");
        float w = 14f, d = 6f, h = 8f;
        wall.Box(new Vector3(d, h, w), new Vector3(0, h / 2, 0), C("8A7664"));
        for (int i = 0; i < 12; i++) p.For("pineTrunkBark").Box(new Vector3(0.08f, h, 0.12f), new Vector3(-d / 2 - 0.05f, h / 2, -w / 2 + 0.6f + i * 1.15f), C("5A4A3B"));
        for (int s = -1; s <= 1; s += 2)
            p.For("powderSnowDrift").Box(new Vector3(d * 0.62f, 0.8f, w + 1.6f), new Vector3(s * d * 0.25f, h + 1.6f, 0), SnowW, new Vector3(0, 0, -s * 32f));
        wall.Box(new Vector3(0.6f, 3.2f, w + 0.4f), new Vector3(0, h + 1.0f, 0), C("6A5848"));
        p.For("@glow").Box(new Vector3(0.12f, 4.2f, 4.0f), new Vector3(-d / 2 - 0.1f, 2.1f, 1.5f), C("FFB45A"));
        p.For("woodenTrapdoorHatch").Box(new Vector3(0.3f, 4.6f, 0.4f), new Vector3(-d / 2 - 0.15f, 2.3f, -0.7f), C("7A4A2A"));
        p.For("woodenTrapdoorHatch").Box(new Vector3(0.3f, 4.6f, 0.4f), new Vector3(-d / 2 - 0.15f, 2.3f, 3.7f), C("7A4A2A"));
        p.For("weatheredPlankSnowBrick").Box(new Vector3(1.8f, 6f, 1.8f), new Vector3(1.0f, h + 3f, -4.5f), C("8E3F32"));
        p.For("powderSnowDrift").Box(new Vector3(2.1f, 0.5f, 2.1f), new Vector3(1.0f, h + 6.1f, -4.5f), SnowW);
        p.For("brushedSteelChute").Cyl(0.3f, 0.3f, 6f, new Vector3(-d / 2 - 0.5f, 3.5f, -5.5f), C("B9BEC4"), 10);
        return p.Build("ElfWorkshop");
    }

    public static Node3D Carousel()
    {
        var root = new Node3D { Name = "Carousel" };
        var p = new PropParts();
        var wood = p.For("paintedWoodPlatform");
        float[] radii = [9f, 7.2f, 5.4f, 3.6f];
        Color[] cols = [C("A8262F"), C("E8D9B8"), C("2F7A4A"), C("A8262F")];
        for (int i = 0; i < radii.Length; i++) wood.Cyl(radii[i], radii[i], 0.4f, new Vector3(0, 0.2f + i * 0.004f, 0), cols[i], 48);
        p.For("@gold").Ring(0.14f, 8.9f, new Vector3(0, 0.38f, 0), Gold, null, 64, 8);
        p.For("@gold").Ring(0.1f, 3.5f, new Vector3(0, 0.42f, 0), Gold, null, 40, 8);
        root.AddChild(p.Build("DeckMesh"));
        return root;
    }

    public static Node3D CarouselHorse(Color coat)
    {
        var p = new PropParts();
        var body = p.For("@lacquer");
        body.Capsule(0.38f, 1.5f, Vector3.Zero, coat, new Vector3(90, 0, 0));
        body.Capsule(0.2f, 1.0f, new Vector3(0, 0.55f, -0.7f), coat, new Vector3(-35, 0, 0));
        body.Sphere(0.24f, new Vector3(0, 0.95f, -1.0f), coat, new Vector3(0.8f, 0.9f, 1.4f), 10);
        for (int i = 0; i < 4; i++)
            body.Capsule(0.09f, 0.7f, new Vector3(i % 2 == 0 ? -0.2f : 0.2f, -0.55f, i < 2 ? -0.5f : 0.5f), coat, new Vector3(i < 2 ? 25 : -25, 0, 0));
        p.For("@satin").Box(new Vector3(0.06f, 0.5f, 0.7f), new Vector3(0, 0.65f, -0.15f), C("F5E6C8"), new Vector3(-30, 0, 0));
        p.For("@gold").Box(new Vector3(0.8f, 0.08f, 0.7f), new Vector3(0, 0.38f, 0), Gold);
        return p.Build("Horse", false);
    }
}
