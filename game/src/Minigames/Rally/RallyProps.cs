using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>One prop of the rally scene ready for instancing: the full model (<see cref="Near"/>), a cheap stand-in for far away (<see cref="Far"/>).</summary>
public sealed class RallyProp
{
    public string Name = "";
    public Mesh Near = null!;
    public Mesh? Far;
    /// <summary>The far mesh is a real low-vertex model of the art set (not a stand-in box or cone).</summary>
    public bool HasLod;
    public Aabb Bounds;
    /// <summary>True when the model comes from a glb file; false = a coloured primitive stands in (the file is not there yet).</summary>
    public bool FromGlb;
    public Vector3 Size => Bounds.Size;
    public float Height => Bounds.Size.Y;
    public float Radius => Math.Max(Bounds.Size.X, Bounds.Size.Z) * 0.5f;
}

/// <summary>
/// The registry that maps a prop name to a model: <c>res://assets/minigames/rally/{name}.glb</c> when that file imports (flattened by
/// <see cref="RallyGlb"/> into one surface, so a prop is one draw call), otherwise a coloured primitive from <see cref="Fallbacks"/> (or a plain
/// box of the nominal size). New art therefore drops in later by adding the glb with the right name, no code change. The names the scene asks
/// for are listed in docs/RALLY.md ("Prop registry"); <see cref="Report"/> says which are real and which are stand-ins.
/// </summary>
public static class RallyProps
{
    private static readonly Dictionary<string, RallyProp> Cache = new();
    private static ShaderMaterial? _prop, _glass, _world, _worldGloss;

    public static ShaderMaterial PropMat => _prop ??= Mg.Mat("rally_prop");
    public static ShaderMaterial GlassMat => _glass ??= Mg.Mat("rally_prop_alpha");
    public static ShaderMaterial WorldMat => _world ??= RallySurfaces.Apply(Mg.Mat("rally_world", ("grain", 0.05f)));
    public static ShaderMaterial FarMat => _worldGloss ??= RallySurfaces.Apply(Mg.Mat("rally_world", ("grain", 0.03f)));

    /// <summary>Nominal size (w, h, d) of props whose art is still to come: the stand-in box and the placement code use it.</summary>
    private static readonly Dictionary<string, Vector3> Nominal = new()
    {
        ["landmark_santa"] = new(30, 43, 26), ["landmark_factory"] = new(90, 36, 90), ["landmark_tree"] = new(24, 49, 24),
        ["landmark_sleigh"] = new(14, 6, 22), ["landmark_lodge"] = new(17, 14, 12), ["landmark_bakery"] = new(21, 14, 15),
        ["elem_launch_pad"] = new(9, 0.4f, 10), ["elem_conveyor"] = new(9, 0.3f, 20), ["elem_disc"] = new(16, 0.4f, 16),
        ["elem_platform"] = new(9, 0.6f, 10), ["elem_drawbridge"] = new(12, 0.8f, 14), ["elem_trapdoor"] = new(9, 0.4f, 8),
        ["elem_blade_arm"] = new(0.7f, 0.7f, 4.1f), ["elem_swing_arm"] = new(1.7f, 1.7f, 6.8f), ["elem_cannon"] = new(2.6f, 1.8f, 3),
        ["elem_icicle"] = new(1.4f, 3.2f, 1.4f), ["elem_gift_hazard"] = new(2.2f, 2.2f, 2.2f), ["sign_fork"] = new(4, 5, 0.5f),
        ["portal_tunnel"] = new(14, 8, 4), ["lip_ramp"] = new(12, 2, 3), ["crowd_person"] = new(0.7f, 1.7f, 0.5f),
        ["deco_bush"] = new(1.6f, 1.2f, 1.6f), ["deco_lantern"] = new(0.5f, 1.8f, 0.5f), ["deco_spruce_bough"] = new(2.4f, 1.6f, 2.4f),
        ["deco_pylon"] = new(1.2f, 6, 1.2f),
    };

    private static readonly Dictionary<string, Func<MgMesh>> Fallbacks = new()
    {
        ["deco_fir_large"] = () => new MgMesh().Pine(Vector3.Zero, 8f, 3f, Mg.DeepPine),
        ["deco_fir_medium"] = () => new MgMesh().Pine(Vector3.Zero, 4.5f, 1.9f, Mg.Pine),
        ["deco_fir_small"] = () => new MgMesh().Pine(Vector3.Zero, 2.5f, 1.2f, Mg.Pine),
        ["prop_candy_cane_tree"] = () => new MgMesh().CandyCane(Vector3.Zero, 8f, 0.4f),
        ["prop_snowman"] = () =>
        {
            var m = new MgMesh();
            m.Sphere(0.85f, new Vector3(0, 0.8f, 0), Mg.Snow, null, 12).Sphere(0.6f, new Vector3(0, 1.9f, 0), Mg.Snow, null, 12).Sphere(0.42f, new Vector3(0, 2.75f, 0), Mg.Snow, null, 12);
            m.Cyl(0.0f, 0.1f, 0.5f, new Vector3(0, 2.75f, -0.45f), Mg.Tangerine, 8, new Vector3(-90, 0, 0)).Cyl(0.3f, 0.34f, 0.4f, new Vector3(0, 3.3f, 0), Mg.Red, 10);
            return m;
        },
        ["prop_present"] = () => new MgMesh().Gift(Vector3.Zero, new Vector3(2.4f, 2.4f, 2.4f), Mg.Red, Mg.Gold),
        ["deco_present_pile"] = () => new MgMesh().Gift(new Vector3(-0.5f, 0, 0), new Vector3(1.4f, 1.1f, 1.4f), Mg.Pine, Mg.Gold).Gift(new Vector3(0.7f, 0, 0.2f), new Vector3(1f, 1.4f, 1f), Mg.Red, Mg.Snow).Gift(new Vector3(0, 1.1f, 0), new Vector3(0.9f, 0.7f, 0.9f), Mg.Ice, Mg.Snow, 30),
        ["deco_lamp_post"] = () => new MgMesh().Cyl(0.09f, 0.14f, 4.2f, new Vector3(0, 2.1f, 0), new Color("2A2140"), 8).Sphere(0.3f, new Vector3(0, 4.3f, 0), Mg.Gold, null, 10),
        // a soft drift to stand props in: three overlapping pillows of fresh powder, unit radius
        ["fx_snow_mound"] = () => new MgMesh().Sphere(1f, new Vector3(0, 0.02f, 0), new Color("F1F6FF"), new Vector3(1f, 0.26f, 1f), 14)
            .Sphere(0.62f, new Vector3(0.55f, 0.0f, 0.35f), new Color("E9F0FC"), new Vector3(1f, 0.3f, 0.9f), 12).Sphere(0.55f, new Vector3(-0.5f, 0.0f, -0.45f), new Color("F5F9FF"), new Vector3(1f, 0.3f, 1f), 12),
        ["deco_snow_rock"] = () => new MgMesh().Sphere(1f, new Vector3(0, 0.5f, 0), new Color("C9D3E6"), new Vector3(1.2f, 0.65f, 0.9f), 10),
        ["deco_snowbank_long"] = () => new MgMesh().Sphere(1f, new Vector3(0, 0.2f, 0), Mg.Snow, new Vector3(3f, 0.5f, 1.1f), 12),
        ["deco_snowbank_corner"] = () => new MgMesh().Sphere(1f, new Vector3(0, 0.2f, 0), Mg.Snow, new Vector3(3.3f, 0.5f, 3.3f), 12),
        ["deco_cottage_lit"] = Cottage, ["prop_cottage"] = Cottage,
        ["deco_wreath_big"] = () => new MgMesh().Torus(0.2f, 1.3f, new Vector3(0, 1.8f, 0), Mg.DeepPine, new Vector3(90, 0, 0), 20, 8),
        ["deco_garland_lights"] = () => new MgMesh().Box(new Vector3(8f, 0.15f, 0.15f), new Vector3(0, 2.8f, 0), Mg.DeepPine),
        ["deco_banner_pole"] = () => new MgMesh().Cyl(0.08f, 0.1f, 7f, new Vector3(0, 3.5f, 0), Mg.Cream, 8).Box(new Vector3(1.4f, 3f, 0.05f), new Vector3(0.8f, 5.3f, 0), Mg.Red),
        ["deco_candle_cluster"] = () => new MgMesh().Cyl(0.18f, 0.18f, 1f, new Vector3(0, 0.5f, 0), Mg.Cream, 8).Sphere(0.12f, new Vector3(0, 1.1f, 0), Mg.Gold, null, 6),
        ["deco_ice_sculpture"] = () => new MgMesh().Cyl(0.05f, 0.9f, 2.2f, new Vector3(0, 1.1f, 0), new Color("BDE6FF"), 6),
        ["deco_frozen_pond"] = () => new MgMesh().Cyl(3.2f, 3.4f, 0.12f, new Vector3(0, 0.06f, 0), new Color("A6D8F5"), 20),
        ["crowd_person"] = Person,
        ["deco_bush"] = () => new MgMesh().Sphere(0.8f, new Vector3(0, 0.5f, 0), Mg.DeepPine, new Vector3(1, 0.7f, 1), 8).Sphere(0.5f, new Vector3(0.4f, 0.8f, 0.1f), Mg.Frost, new Vector3(1, 0.5f, 1), 8),
        ["deco_lantern"] = () => new MgMesh().Cyl(0.04f, 0.05f, 1.6f, new Vector3(0, 0.8f, 0), Mg.WoodDark, 6).Box(new Vector3(0.34f, 0.44f, 0.34f), new Vector3(0, 1.8f, 0), Mg.Gold),
        ["deco_spruce_bough"] = () => new MgMesh().Cyl(0.02f, 1.1f, 0.9f, new Vector3(0, 0.45f, 0), Mg.DeepPine, 10).Cyl(0.02f, 0.7f, 0.6f, new Vector3(0, 0.85f, 0), Mg.Frost, 10),
    };

    private static MgMesh Cottage()
    {
        var m = new MgMesh();
        m.Box(new Vector3(6, 3.4f, 4.6f), new Vector3(0, 1.7f, 0), new Color("B5703B"));
        m.Box(new Vector3(6.5f, 0.35f, 5.1f), new Vector3(0, 3.5f, 0), Mg.Snow);
        for (int k = 0; k < 3; k++) m.Box(new Vector3(6.2f - k * 1.9f, 0.9f, 4.9f - k * 1.5f), new Vector3(0, 3.9f + k * 0.8f, 0), k % 2 == 0 ? Mg.Berry : Mg.Snow);
        m.Box(new Vector3(1.0f, 1.8f, 0.2f), new Vector3(0, 0.9f, -2.35f), Mg.WoodDark);
        m.Box(new Vector3(1.1f, 1.0f, 0.12f), new Vector3(-1.9f, 1.9f, -2.33f), Mg.Gold).Box(new Vector3(1.1f, 1.0f, 0.12f), new Vector3(1.9f, 1.9f, -2.33f), Mg.Gold);
        return m;
    }

    /// <summary>A festive spectator in a puffy parka: boots, legs, coat (takes the instance tint), scarf, head, bobble hat and cheering arms with mittens.</summary>
    private static MgMesh Person()
    {
        var m = new MgMesh();
        var dark = new Color("3A3A46"); var skin = new Color("F2C6A0");
        m.Cyl(0.09f, 0.09f, 0.5f, new Vector3(-0.1f, 0.25f, 0), dark, 6).Cyl(0.09f, 0.09f, 0.5f, new Vector3(0.1f, 0.25f, 0), dark, 6);
        m.Box(new Vector3(0.14f, 0.1f, 0.24f), new Vector3(-0.1f, 0.05f, 0.04f), new Color("5B3A2A")).Box(new Vector3(0.14f, 0.1f, 0.24f), new Vector3(0.1f, 0.05f, 0.04f), new Color("5B3A2A"));
        m.Cyl(0.23f, 0.29f, 0.6f, new Vector3(0, 0.82f, 0), Mg.Cream, 9);          // puffy parka (tinted by the instance colour)
        m.Sphere(0.27f, new Vector3(0, 0.62f, 0), Mg.Cream, new Vector3(1f, 0.8f, 0.95f), 8);   // padded hips and shoulders
        m.Sphere(0.24f, new Vector3(0, 1.08f, 0), Mg.Cream, new Vector3(1.05f, 0.6f, 0.9f), 8);
        m.Cyl(0.2f, 0.2f, 0.07f, new Vector3(0, 1.17f, 0), new Color("F4F8FF"), 8);   // fur collar / scarf
        m.Sphere(0.18f, new Vector3(0, 1.35f, 0), skin, null, 9);
        m.Sphere(0.1f, new Vector3(0.0f, 1.33f, 0.16f), new Color("E8907A"), null, 6);               // cheeks and nose
        m.Sphere(0.205f, new Vector3(0, 1.44f, 0), new Color("D8362F"), new Vector3(1f, 0.8f, 1f), 9);   // bobble hat
        m.Sphere(0.06f, new Vector3(0, 1.6f, 0), Colors.White, null, 5);
        m.Cyl(0.065f, 0.065f, 0.5f, new Vector3(-0.38f, 1.2f, 0), Mg.Cream, 5, new Vector3(0, 0, 35)).Cyl(0.065f, 0.065f, 0.5f, new Vector3(0.38f, 1.2f, 0), Mg.Cream, 5, new Vector3(0, 0, -35));
        m.Sphere(0.07f, new Vector3(-0.5f, 1.45f, 0), new Color("2B6CC4"), null, 5).Sphere(0.07f, new Vector3(0.5f, 1.45f, 0), new Color("2B6CC4"), null, 5);
        return m;
    }

    /// <summary>Colours of the stand-in boxes for the named art that is still missing (landmarks and element parts).</summary>
    private static Color StandInColor(string name) => name switch
    {
        _ when name.StartsWith("landmark_santa") => Mg.Red,
        _ when name.StartsWith("landmark_tree") => Mg.Pine,
        _ when name.StartsWith("landmark_factory") => new Color("B9D9F0"),
        _ when name.StartsWith("landmark_") => Mg.Wood,
        "elem_launch_pad" => Mg.Gold, "elem_conveyor" => new Color("8E96A8"), "elem_disc" => new Color("A9B2C4"),
        "elem_drawbridge" or "elem_platform" or "elem_trapdoor" => Mg.Caramel,
        _ => Mg.Red,
    };

    /// <summary>The prop called <paramref name="name"/>: a glb of that name when there is one, else a stand-in primitive. Never null.</summary>
    public static RallyProp Get(string name)
    {
        if (Cache.TryGetValue(name, out var p)) return p;
        p = Make(name);
        Cache[name] = p;
        Log.Info("rally", $"prop {name}: {(p.FromGlb ? "glb" : "stand-in primitive")}, {p.Size.X:0.0} x {p.Size.Y:0.0} x {p.Size.Z:0.0} m, {p.Near.GetSurfaceCount()} surf, {(p.Near.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length)} verts");
        return p;
    }

    public static bool HasArt(string name) => Get(name).FromGlb;

    /// <summary>Registers a prop made at run time (a copy of a glb fitted to the track, see <c>SantaBeltDrape</c>) under <paramref name="name"/>.</summary>
    public static void Register(string name, RallyProp p) => Cache[name] = p;

    private static readonly HashSet<string> Semi = new();

    /// <summary>Gives the prop its own copies of its materials whose camera line-of-sight dissolve stops at <paramref name="floor"/> (the big
    /// masonry of the tunnel mouths turns semi-transparent in front of the subject and never disappears). Once per prop; other props sharing the
    /// texture sets keep theirs.</summary>
    public static void SemiTransparent(string name, float floor)
    {
        if (!Semi.Add(name)) return;
        var p = Get(name);
        static Mesh Copy(Mesh mesh, float floor)
        {
            var copy = (Mesh)mesh.Duplicate();
            for (int i = 0; i < copy.GetSurfaceCount(); i++)
                if (copy.SurfaceGetMaterial(i) is ShaderMaterial sm)
                {
                    var d = (ShaderMaterial)sm.Duplicate();
                    d.SetShaderParameter("occlude_floor", floor);
                    copy.SurfaceSetMaterial(i, d);
                }
            return copy;
        }
        p.Near = Copy(p.Near, floor);
        if (p.Far is not null) p.Far = Copy(p.Far, floor);
    }

    /// <summary>Registry names the scene code asks for, mapped to the glb that now carries them (the art set of assets-src/rally/props_manifest.json).</summary>
    private static readonly Dictionary<string, string> Alias = new()
    {
        ["landmark_factory"] = "wk_toy_factory", ["landmark_tree"] = "wk_christmas_tree", ["landmark_sleigh"] = "wk_rocket_sleigh",
        ["landmark_lodge"] = "wk_lake_lodge", ["landmark_bakery"] = "wk_gingerbread_bakery",
        ["elem_launch_pad"] = "wk_launch_pad", ["elem_conveyor"] = "wk_conveyor", ["elem_disc"] = "wk_sorting_disc", ["elem_platform"] = "wk_moving_platform",
        // (drawbridge, trapdoor, blade and swing arms keep their procedural meshes: their art has several moving parts that do not match the sim's per-element geometry)
        ["elem_cannon"] = "wk_snowball_cannon", ["elem_icicle"] = "wk_icicle", ["elem_gift_hazard"] = "wk_gift_box_spin", ["lip_ramp"] = "wk_ramp_lip",
        ["portal_tunnel"] = "wk_portal_hall", ["sign_fork"] = "wk_sign_fork_chute",
        // the older low-poly firs give way to the textured set
        ["deco_fir_large"] = "wk_fir_large_c", ["deco_fir_medium"] = "wk_fir_medium_c", ["deco_fir_small"] = "wk_fir_small_c",
    };

    /// <summary>The far models: crossed impostor cards of the firs, light versions of the spectators.</summary>
    private static readonly Dictionary<string, string> LodStem = new()
    {
        ["deco_fir_large"] = "wk_fir_large_lod", ["wk_fir_large_b"] = "wk_fir_large_lod", ["wk_fir_large_c"] = "wk_fir_large_lod", ["wk_fir_large_lit"] = "wk_fir_large_lod",
        ["deco_fir_medium"] = "wk_fir_medium_lod", ["wk_fir_medium_b"] = "wk_fir_medium_lod", ["wk_fir_medium_c"] = "wk_fir_medium_lod", ["wk_fir_medium_lit"] = "wk_fir_medium_lod",
        ["deco_fir_small"] = "wk_fir_small_lod", ["wk_fir_small_b"] = "wk_fir_small_lod", ["wk_fir_small_c"] = "wk_fir_small_lod",
        // the spectators: each variant has its own light model (same colours) for the far rows
        ["crowd_person"] = "crowd_person_lod", ["crowd_person_b"] = "crowd_person_b_lod", ["crowd_person_c"] = "crowd_person_c_lod",
        ["crowd_person_d"] = "crowd_person_d_lod", ["crowd_person_e"] = "crowd_person_e_lod", ["crowd_person_f"] = "crowd_person_f_lod",
    };

    /// <summary>The spectator models of the art set (a chibi in a parka, knit hat, scarf and mittens; six colourways and hats).</summary>
    public static readonly string[] CrowdVariants = ["crowd_person", "crowd_person_b", "crowd_person_c", "crowd_person_d", "crowd_person_e", "crowd_person_f"];

    public static string StemOf(string name) => Alias.TryGetValue(name, out var st) ? st : name;

    private static RallyProp Make(string name)
    {
        var p = new RallyProp { Name = name };
        string stem = StemOf(name);
        FlatModel? flat = null;
        try { flat = RallyGlb.Load(stem); } catch (Exception e) { Log.Warn("rally", $"prop {name}: {e.Message}"); }
        if (flat is not null)
        {
            p.FromGlb = true;
            p.Near = flat.Body;
            flat.ApplyMaterials(PropMat, GlassMat);
            p.Bounds = flat.Bounds;
            // far models: the textured _lod glb of the firs (never a plain stand-in box or cone)
            if (LodStem.TryGetValue(name, out var lod) && RallyGlb.Load(lod) is { } lf) { p.Far = FarFromLod(lf); p.HasLod = true; }
            return p;
        }
        MgMesh m;
        if (Fallbacks.TryGetValue(name, out var fb)) m = fb();
        else
        {
            var size = Nominal.TryGetValue(name, out var sz) ? sz : new Vector3(2, 2, 2);
            m = new MgMesh().Box(size, new Vector3(0, size.Y / 2, 0), StandInColor(name));
        }
        var mesh = m.Build();
        mesh.SurfaceSetMaterial(0, WorldMat);
        p.Near = mesh;
        p.Bounds = mesh.GetAabb();
        return p;
    }

    private static ArrayMesh FarFromLod(FlatModel lf)
    {
        lf.ApplyMaterials(PropMat, GlassMat);
        return lf.Body;
    }
    private static ShaderMaterial? _farProp;
    private static ShaderMaterial FarMatProp => _farProp ??= Mg.Mat("rally_prop", ("snow_dust", 0.0f));

    private static float _lampLevel = -1f;
    /// <summary>Emission of every prop lamp, window and bulb (<c>emission_boost</c> of the shared prop materials): 1 = as modelled (day and night variants),
    /// lower while a sunset run's lights are still off. The materials are shared by every race: each scene sets it.</summary>
    public static void SetLampLevel(float k)
    {
        if (Math.Abs(k - _lampLevel) < 0.004f) return;
        _lampLevel = k;
        foreach (var m in new[] { PropMat, GlassMat, FarMatProp }) m.SetShaderParameter("emission_boost", k);
        RallyTexMats.SetEmissionBoost(k);
    }

    // ------------------------------------------------------------------ models with animated parts

    /// <summary>A model whose named nodes move: the static rest plus each part as its own mesh and pivot (see <see cref="RallyGlb.Load"/> with parts).</summary>
    public sealed class PartModel
    {
        public string Name = "";
        public Mesh? Static;
        public Aabb Bounds;
        public readonly Dictionary<string, (Mesh Mesh, Transform3D Pivot, Aabb Bounds)> Parts = new();
    }
    private static readonly Dictionary<string, PartModel?> PartCache = new();

    public static PartModel? GetParts(string name, params string[] parts)
    {
        string key = name + "|" + string.Join(",", parts);
        if (PartCache.TryGetValue(key, out var cached)) return cached;
        PartModel? pm = null;
        try
        {
            var flat = RallyGlb.Load(StemOf(name), parts: parts);
            if (flat is not null)
            {
                pm = new PartModel { Name = name, Bounds = flat.Bounds };
                if (flat.Body.GetSurfaceCount() > 0) { flat.ApplyMaterials(PropMat, GlassMat); pm.Static = flat.Body; }
                foreach (var (pn, pf) in flat.Parts) { pf.ApplyMaterials(PropMat, GlassMat); pm.Parts[pn] = (pf.Body, pf.Pivot, pf.Bounds); }
                var all = pm.Static is null ? default : pm.Bounds;
                foreach (var (_, v) in pm.Parts) { var b = v.Pivot * v.Bounds; pm.Bounds = pm.Static is null && all.Size == Vector3.Zero ? b : pm.Bounds.Merge(b); all = pm.Bounds; }
                Log.Info("rally", $"prop {name} with parts [{string.Join(",", pm.Parts.Keys)}]: {flat.Vertices} verts, static {(pm.Static?.GetSurfaceCount() ?? 0)} surf");
            }
        }
        catch (Exception e) { Log.Warn("rally", $"prop {name}: {e.Message}"); }
        PartCache[key] = pm;
        return pm;
    }

    /// <summary>A few dozen triangles that look like the prop from 100 m: trees become two cones, tall things a tapered box, flat things a slab.</summary>
    private static ArrayMesh MakeFar(string name, FlatModel f)
    {
        var b = f.Bounds;
        var avg = f.AverageColor.LinearToSrgb();
        var top = f.TopColor.LinearToSrgb();
        var m = new MgMesh();
        float w = Math.Max(0.3f, b.Size.X), d = Math.Max(0.3f, b.Size.Z), h = Math.Max(0.2f, b.Size.Y);
        var c = new Vector3(b.Position.X + w / 2, b.Position.Y, b.Position.Z + d / 2);
        if (name.Contains("fir") || name.Contains("candy_cane_tree"))
        {
            var g = new Color(0.14f, 0.33f, 0.21f).Lerp(avg, 0.2f);
            m.Cyl(0.03f, Math.Max(w, d) * 0.5f, h * 0.62f, c + new Vector3(0, h * 0.40f, 0), g, 7);
            m.Cyl(0.02f, Math.Max(w, d) * 0.34f, h * 0.45f, c + new Vector3(0, h * 0.78f, 0), g.Lightened(0.08f), 7);
        }
        else if (name.Contains("cottage"))
        {
            m.Box(new Vector3(w * 0.9f, h * 0.5f, d * 0.9f), c + new Vector3(0, h * 0.25f, 0), new Color(0.7f, 0.45f, 0.3f));
            m.Cyl(0.02f, Math.Max(w, d) * 0.62f, h * 0.5f, c + new Vector3(0, h * 0.75f, 0), Mg.Frost, 4, new Vector3(0, 45, 0));
        }
        else if (b.Size.Y < 0.4f * Math.Max(w, d)) m.Box(new Vector3(w, h, d), c + new Vector3(0, h / 2, 0), avg);
        else m.Cyl(Math.Min(w, d) * 0.3f, Math.Min(w, d) * 0.5f, h, c + new Vector3(0, h / 2, 0), avg, 5);
        var mesh = m.Build();
        mesh.SurfaceSetMaterial(0, FarMat);
        return mesh;
    }

    /// <summary>Which props were asked for and whether they have art (for the log and docs).</summary>
    public static string Report()
    {
        var real = Cache.Values.Where(p => p.FromGlb).Select(p => p.Name).OrderBy(x => x);
        var fake = Cache.Values.Where(p => !p.FromGlb).Select(p => p.Name).OrderBy(x => x);
        return $"glb: {string.Join(", ", real)}; stand-in primitives: {string.Join(", ", fake)}";
    }
}
