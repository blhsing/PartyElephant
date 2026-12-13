using System;
using System.Collections.Generic;
using Godot;

namespace PartyElephant.Game.Minigames.Shared;

/// <summary>
/// How a scene's model name maps onto the art helpers' textured Blender props (<c>res://assets/minigames/rally/*.glb</c>, docs/RALLY_PROPS.md).
/// <paramref name="Stems"/>: one or more variants (scatters cycle through them). Size: <paramref name="Height"/> scales uniformly to that height;
/// <paramref name="Fit"/> (x, y, z) scales each axis to that box and centres the footprint (non-uniform: use for boxy things only).
/// <paramref name="Yaw"/> turns the glb (art faces +Z, scene models face -Z, so the default is half a turn). <paramref name="Hang"/>: the top of the
/// model sits on the origin (icicles). <paramref name="Lod"/>: a cheap far model drawn beyond the near range (same placement). <paramref name="Without"/>:
/// named nodes left out (animated parts the scene adds separately).
/// </summary>
public sealed record GlbAlias(string[] Stems, float Height = 0f, Vector3 Fit = default, float Yaw = MathF.PI, bool Hang = false, string? Lod = null, string[]? Without = null, float Fold = GlbProp.DefaultFold);

/// <summary>
/// Name to model registry for scenes whose art comes from the art helpers: <c>Create("firTree")</c> returns the textured Blender glb mapped to
/// that name in <see cref="Aliases"/> (flattened by <see cref="GlbProp"/>: one vertex-coded PBR surface plus one surface per photo-textured
/// material, automatic LODs), else <c>res://assets/minigames/pop/models/{name}.glb</c> when that file exists, else the registered procedural
/// fallback (a tasteful coloured, shaped stand-in), and for a name with none of these a shaped placeholder in a colour taken from the name.
/// Scene conventions: Y up, origin on the ground at the centre, front toward -Z, sizes in metres as in docs/POP_PROPS.md.
/// </summary>
public static class ModelRegistry
{
    public const string Dir = "res://assets/minigames/pop/models/";
    private static readonly Dictionary<string, Func<Node3D>> Fallbacks = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, PackedScene?> Scenes = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> Reported = new();
    public static int FromGlb, FromFallback;

    /// <summary>Pop arena names to Rally/Snow-Globe art (sizes from assets-src/rally/props_manifest.json; heights match the old stand-ins).</summary>
    public static readonly Dictionary<string, GlbAlias> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["firTree"] = new(["wk_fir_large_b", "wk_fir_large_c"], Height: 8.4f, Lod: "wk_fir_large_lod"),
        ["pine"] = new(["wk_fir_medium_c", "wk_fir_medium_b"], Height: 5.4f, Lod: "wk_fir_medium_lod"),
        ["smallFir"] = new(["wk_fir_small_b", "wk_fir_small_c", "deco_fir_small"], Height: 2.6f, Lod: "wk_fir_small_lod"),
        ["christmasTree"] = new(["wk_christmas_tree"], Height: 24.5f, Fold: 0.14f),
        ["snowman"] = new(["prop_snowman"], Height: 3.4f),
        ["giftStack"] = new(["prop_present"], Height: 2.5f),
        ["present"] = new(["prop_present"], Height: 2.4f),
        ["presentPile"] = new(["deco_present_pile"], Height: 2.2f),
        ["giftBoxA"] = new(["wk_gift_box_boost"]),
        ["giftBoxB"] = new(["wk_gift_box_spin"]),
        ["giftBoxC"] = new(["wk_gift_box_sticky"]),
        ["giftWall"] = new(["globe_maze_wall_gift"]),
        ["cardboardWall"] = new(["globe_maze_wall_cardboard"]),
        ["candyCane"] = new(["prop_candy_cane_tree"], Height: 3.4f),
        ["boulder"] = new(["deco_snow_rock"], Fit: new Vector3(2.1f, 1.45f, 2.0f)),
        ["snowRock"] = new(["deco_snow_rock"]),
        ["itemBox"] = new(["wk_gift_box_boost"], Height: 1.6f),
        ["drum"] = new(["globe_drum"], Fit: new Vector3(6.2f, 1.35f, 6.2f)),
        ["cottage"] = new(["deco_cottage_lit"]),
        ["bakery"] = new(["wk_gingerbread_bakery"]),
        ["lampPost"] = new(["deco_lamp_post"]),
        ["candles"] = new(["deco_candle_cluster"]),
        ["wreath"] = new(["deco_wreath_big"]),
        ["garland"] = new(["deco_garland_lights"]),
        ["iceSculpture"] = new(["deco_ice_sculpture"]),
        ["bauble"] = new(["prop_bauble"]),
        ["snowbank"] = new(["deco_snowbank_long"]),
        ["trainLoco"] = new(["prop_locomotive"], Height: 4.6f),
        ["trainTunnel"] = new(["globe_train_tunnel"]),
        ["icicle"] = new(["wk_icicle"], Height: 5.2f, Hang: true),
        ["workshop"] = new(["wk_lake_lodge"], Height: 6.6f, Fold: 0.14f),
    };

    /// <summary>Registers (or replaces) the procedural stand-in of a model name.</summary>
    public static void Register(string name, Func<Node3D> build) => Fallbacks[name] = build;

    /// <summary>The first glb stem a name maps to (null: no alias).</summary>
    public static string? AliasOf(string name) => Aliases.TryGetValue(name, out var a) ? a.Stems[0] : null;

    public static bool HasGlb(string name) => Variants(name) > 0 || Scene(name) is not null;

    /// <summary>How many glb variants of the name load (0: none, the fallback is used).</summary>
    public static int Variants(string name)
    {
        if (!Aliases.TryGetValue(name, out var a)) return 0;
        int n = 0;
        foreach (var s in a.Stems) if (GlbProp.Load(s, null, a.Without, true, a.Fold) is not null) n++;
        return n;
    }

    private static PackedScene? Scene(string name)
    {
        if (Scenes.TryGetValue(name, out var s)) return s;
        string path = Dir + name + ".glb";
        PackedScene? ps = null;
        try { if (ResourceLoader.Exists(path)) ps = ResourceLoader.Load<PackedScene>(path); }
        catch (Exception e) { Log.Warn("pop", $"model {name}: {e.Message}"); }
        return Scenes[name] = ps;
    }

    /// <summary>The placement of an alias's glb inside the scene model (scale, turn, ground or hang offset), from the first variant's bounds.</summary>
    public static Transform3D AliasXf(GlbAlias a, Aabb bb)
    {
        var scale = Vector3.One;
        if (a.Fit != default) scale = new Vector3(a.Fit.X / Math.Max(0.01f, bb.Size.X), a.Fit.Y / Math.Max(0.01f, bb.Size.Y), a.Fit.Z / Math.Max(0.01f, bb.Size.Z));
        else if (a.Height > 0f) { float s = a.Height / Math.Max(0.01f, bb.Size.Y); scale = new Vector3(s, s, s); }
        // footprint centre (Fit only) and ground (or hang) line on the origin
        var c = bb.GetCenter();
        var off = new Vector3(a.Fit != default ? -c.X : 0f, a.Hang ? -(bb.Position.Y + bb.Size.Y) : -bb.Position.Y, a.Fit != default ? -c.Z : 0f);
        var t = new Transform3D(Basis.FromScale(scale), Vector3.Zero) * new Transform3D(Basis.Identity, off);
        return new Transform3D(new Basis(Vector3.Up, a.Yaw), Vector3.Zero) * t;
    }

    /// <summary>A glb variant of an aliased name (null: no such glb). <paramref name="lod"/>: the alias's far model in the same placement.</summary>
    public static Node3D? CreateGlb(string name, int variant = 0, bool lod = false)
    {
        if (!Aliases.TryGetValue(name, out var a)) return null;
        var loaded = new List<GlbMesh>();
        foreach (var s in a.Stems) if (GlbProp.Load(s, null, a.Without, true, a.Fold) is { } g) loaded.Add(g);
        if (loaded.Count == 0) return null;
        var main = loaded[((variant % loaded.Count) + loaded.Count) % loaded.Count];
        var mesh = main;
        if (lod) { if (a.Lod is null || GlbProp.Load(a.Lod, null, null, false) is not { } lg) return null; mesh = lg; }
        var root = new Node3D { Name = name };
        root.AddChild(new MeshInstance3D { Name = "glb", Mesh = mesh.Mesh, Transform = AliasXf(a, main.Bounds) });
        FromGlb++;
        return root;
    }

    /// <summary>A fresh instance of the model (the aliased glb, a pop glb, else the registered fallback, else a coloured placeholder).</summary>
    public static Node3D Create(string name, int variant = 0)
    {
        if (CreateGlb(name, variant) is { } g) return g;
        if (Scene(name) is { } ps)
        {
            FromGlb++;
            return ps.Instantiate<Node3D>();
        }
        FromFallback++;
        if (Fallbacks.TryGetValue(name, out var fb))
        {
            var n = fb();
            n.Name = name;
            return n;
        }
        if (Reported.Add(name)) Log.Warn("pop", $"model '{name}': no glb and no fallback registered, using a placeholder");
        return Placeholder(name);
    }

    /// <summary>A neutral, tasteful stand-in: a rounded tinted block whose colour comes from the name's hash (a muted festive palette).</summary>
    public static Node3D Placeholder(string name)
    {
        string[] pal = ["B0463A", "3E7C5A", "C79A3B", "5878A8", "8C5E8A", "A9623A"];
        uint h = 2166136261; foreach (char c in name) { h ^= c; h *= 16777619; }
        var col = new Color(pal[h % pal.Length]);
        var root = new Node3D { Name = name };
        var mesh = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(2, 2, 2) },
            Position = new Vector3(0, 1, 0),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = col, Roughness = 0.45f, ClearcoatEnabled = true, Clearcoat = 0.5f },
        };
        root.AddChild(mesh);
        return root;
    }
}
