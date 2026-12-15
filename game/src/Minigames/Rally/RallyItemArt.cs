using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Game.Minigames.Shared;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Meshes and materials of the Jingle Rally items on the TV, built from code with lit PBR materials (CC0 texture sets of PbrLib where a real surface
/// helps: granite for the curling stone, packed snow for the snowballs). Every piece is a little larger than life so it reads from the broadcast
/// cameras. Shared by the projectile layer (<see cref="RallyItemsLayer"/>) and the kart effects (<see cref="RallyKartFx"/>). Cached per process.
/// </summary>
public static class RallyItemArt
{
    private static readonly Dictionary<string, Resource> Cache = new();

    private static T Get<T>(string key, Func<T> make) where T : Resource
    {
        if (Cache.TryGetValue(key, out var r) && GodotObject.IsInstanceValid(r)) return (T)r;
        var v = make();
        Cache[key] = v;
        return v;
    }

    // ------------------------------------------------------------------ the Blender item models (assets-src/rally/it_*.py, tl_*.py)

    /// <summary>A posed item model: <see cref="Root"/> (turned so the model's front is -Z, as the item code expects) and each moving part with its
    /// rest pivot. Parts are posed relative to their rest pose.</summary>
    public sealed class Rig
    {
        public Node3D Root = null!;
        public readonly Dictionary<string, (MeshInstance3D Node, Transform3D Pivot)> Parts = new();
        public Aabb Bounds;

        public bool Has(string part) => Parts.ContainsKey(part);

        /// <summary>Rotates a part about its pivot (part-local axes) and moves it by <paramref name="offset"/> (model space).</summary>
        public void Pose(string part, Basis b, Vector3 offset = default)
        {
            if (Parts.TryGetValue(part, out var p)) p.Node.Transform = new Transform3D(p.Pivot.Basis * b, p.Pivot.Origin + offset);
        }

        public void Scale(string part, Vector3 s)
        {
            if (Parts.TryGetValue(part, out var p)) p.Node.Transform = new Transform3D(p.Pivot.Basis.Scaled(s), p.Pivot.Origin);
        }

        public Node3D? Node(string part) => Parts.TryGetValue(part, out var p) ? p.Node : null;
    }

    /// <summary>The item model <paramref name="glb"/> (res://assets/minigames/rally/{glb}.glb) under <paramref name="parent"/>, or null when the
    /// file is not there (the caller draws its code-built stand-in). Its glTF front (+Z) is turned to -Z.</summary>
    public static Rig? Model(Node3D parent, string glb, uint layer, bool shadow, params string[] parts)
    {
        if (!RallyGlb.Exists(glb)) return null;
        var pm = RallyProps.GetParts(glb, parts);
        if (pm is null) return null;
        var rig = new Rig { Root = new Node3D { Name = glb, Rotation = new Vector3(0, Mathf.Pi, 0) }, Bounds = pm.Bounds };
        parent.AddChild(rig.Root);
        var cast = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;
        if (pm.Static is not null) rig.Root.AddChild(new MeshInstance3D { Name = "Body", Mesh = pm.Static, Layers = layer, CastShadow = cast });
        foreach (var (pn, (mesh, pivot, _)) in pm.Parts)
        {
            var n = new MeshInstance3D { Name = pn, Mesh = mesh, Transform = pivot, Layers = layer, CastShadow = cast };
            rig.Root.AddChild(n);
            rig.Parts[pn] = (n, pivot);
        }
        return rig;
    }

    /// <summary>Near-camera dissolve (dithered): gone closer than 0.8 m, whole from 2.5 m (as Pop's projectiles).</summary>
    public static T NearFade<T>(T m) where T : BaseMaterial3D
    {
        m.DistanceFadeMode = BaseMaterial3D.DistanceFadeModeEnum.PixelDither;
        m.DistanceFadeMinDistance = 0.8f; m.DistanceFadeMaxDistance = 2.5f;
        return m;
    }

    /// <summary>A lit vertex-coloured material.</summary>
    public static StandardMaterial3D Vcol(string key, float rough = 0.5f, float metal = 0f, float clearcoat = 0f, Color? emission = null, float emit = 0f) => Get("v:" + key, () =>
    {
        var m = NearFade(new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = rough, Metallic = metal });
        if (clearcoat > 0) { m.ClearcoatEnabled = true; m.Clearcoat = clearcoat; m.ClearcoatRoughness = 0.08f; }
        if (emission is { } e && emit > 0) { m.EmissionEnabled = true; m.Emission = e; m.EmissionEnergyMultiplier = emit; }
        return m;
    });

    /// <summary>An unlit additive glow (beams, halos).</summary>
    public static StandardMaterial3D Glow(string key, Color c, float alpha = 0.8f) => Get("g:" + key, () => new StandardMaterial3D
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, BlendMode = BaseMaterial3D.BlendModeEnum.Add, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        AlbedoColor = new Color(c, alpha), DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
    });

    /// <summary>The fresnel aura shell of Jingle Pop (shaders/pop_aura): a soft additive bubble in a colour.</summary>
    public static ShaderMaterial Aura(string key, Color c, float strength, float power = 2.4f) => Get("a:" + key, () =>
        Mg.Mat("pop_aura", ("col", c), ("strength", strength), ("power", power)));

    /// <summary>The body overlays (shaders/rally_item_overlay): 0 frost, 1 gold, 2 shooting star.</summary>
    public static ShaderMaterial Overlay(int mode) => Get("o:" + mode, () =>
    {
        var m = Mg.Mat("rally_item_overlay", ("mode", mode));
        var frost = FxTex("frost_glaze"); var frostN = FxTex("frost_glaze_n"); var glitter = FxTex("glitter");
        var gold = LibTex("goldleaf_d_c4f4c2af.jpg");
        if (frost is not null && frostN is not null && gold is not null && glitter is not null)
        {
            m.SetShaderParameter("has_tex", true);
            m.SetShaderParameter("frost_tex", frost); m.SetShaderParameter("frost_n", frostN);
            m.SetShaderParameter("gold_tex", gold); m.SetShaderParameter("glitter_tex", glitter);
        }
        return m;
    });

    /// <summary>A texture of game/assets/minigames/fx (the Blender-rendered effect maps), or null.</summary>
    public static Texture2D? FxTex(string name)
    {
        string p = "res://assets/minigames/fx/" + name + ".png";
        return ResourceLoader.Exists(p) ? GD.Load<Texture2D>(p) : null;
    }

    private static Texture2D? LibTex(string file)
    {
        string p = PbrLib.LibDir + file;
        return ResourceLoader.Exists(p) ? GD.Load<Texture2D>(p) : null;
    }

    // ------------------------------------------------------------------ the curling stone

    /// <summary>Polished granite (rock030, CC0) in object space so the grain travels with the stone, with a glossy coat.</summary>
    public static StandardMaterial3D Granite => Get("granite", () =>
    {
        var m = NearFade(new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.28f, MetallicSpecular = 0.6f, ClearcoatEnabled = true, Clearcoat = 0.6f, ClearcoatRoughness = 0.12f });
        if (PbrLib.Tex("rock030", "color") is { } t)
        {
            m.AlbedoTexture = t; m.Uv1Triplanar = true; m.Uv1WorldTriplanar = false; m.Uv1Scale = new Vector3(1.6f, 1.6f, 1.6f);
            m.TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic;
            if (PbrLib.Tex("rock030", "normal") is { } n) { m.NormalEnabled = true; m.NormalTexture = n; m.NormalScale = 0.35f; }
        }
        return m;
    });

    /// <summary>The stone: a squat lathe (running band at the bottom, a striking band round the waist, a dished top) of about 1.1 m across.</summary>
    public static ArrayMesh CurlingStone => Get("curling", () =>
    {
        var m = new MgMesh();
        var g = new Color("B4B8BF"); var band = new Color("7C8088"); var pale = new Color("E2E5EA");
        Vector2[] prof =
        [
            new(0.0f, 0.0f), new(0.32f, 0.0f), new(0.38f, 0.02f), new(0.48f, 0.07f), new(0.55f, 0.14f), new(0.57f, 0.2f), new(0.56f, 0.27f),
            new(0.52f, 0.34f), new(0.44f, 0.39f), new(0.3f, 0.41f), new(0.18f, 0.4f), new(0.0f, 0.4f),
        ];
        Color[] cols = [band, band, band, g, g, pale, g, g, g, pale, g, g];
        m.Lathe(prof, Vector3.Zero, g, 30, cols);
        return m.Build();
    });

    /// <summary>The red handle: a gooseneck bolted to the top and a grip bar reaching forward (-Z), with a chrome bolt.</summary>
    public static ArrayMesh CurlingHandle => Get("curlingHandle", () =>
    {
        var m = new MgMesh();
        var red = new Color("C8202E");
        m.Cyl(0.09f, 0.11f, 0.08f, new Vector3(0, 0.43f, 0), new Color("B8BEC6"), 14);
        m.Cyl(0.08f, 0.09f, 0.2f, new Vector3(0, 0.52f, 0.02f), red, 12, new Vector3(-20, 0, 0));
        m.Capsule(0.08f, 0.62f, new Vector3(0, 0.6f, -0.14f), red, new Vector3(90, 0, 0));
        m.Sphere(0.1f, new Vector3(0, 0.6f, -0.44f), red.Darkened(0.1f), null, 10);
        return m.Build();
    });

    // ------------------------------------------------------------------ the snow owl

    /// <summary>A snowy owl, about 1.3 m long: a round white body with a few dark bars, a big round head with golden eyes and a dark hooked beak,
    /// feathered tail; the wings are separate (<see cref="OwlWing"/>). Forward is -Z.</summary>
    public static ArrayMesh OwlBody => Get("owlBody", () =>
    {
        var m = new MgMesh();
        var white = new Color("F4F6F8"); var shade = new Color("D9DEE6"); var bar = new Color("4A4A52");
        m.Sphere(0.42f, new Vector3(0, 0, 0.05f), white, new Vector3(1f, 0.88f, 1.45f), 16);
        m.Sphere(0.36f, new Vector3(0, 0.18f, -0.5f), white, new Vector3(1.05f, 1f, 1f), 16);
        m.Sphere(0.3f, new Vector3(0, -0.06f, 0.55f), shade, new Vector3(1.1f, 0.35f, 1.3f), 10);         // tail
        // dark bars on the back and the crown (a snowy owl is speckled)
        var rng = new Random(9);
        for (int i = 0; i < 26; i++)
        {
            float x = ((float)rng.NextDouble() - 0.5f) * 0.6f, z = -0.1f + (float)rng.NextDouble() * 0.6f;
            m.Sphere(0.05f, new Vector3(x, 0.33f - Mathf.Abs(x) * 0.35f, z), bar, new Vector3(1.6f, 0.4f, 0.7f), 6);
        }
        for (int i = 0; i < 8; i++) m.Sphere(0.035f, new Vector3(((float)rng.NextDouble() - 0.5f) * 0.36f, 0.5f, -0.45f - (float)rng.NextDouble() * 0.12f), bar, new Vector3(1.4f, 0.5f, 0.8f), 6);
        // the face: two golden eyes with black pupils, a dark hooked beak
        foreach (float sx in new[] { -1f, 1f })
        {
            m.Sphere(0.1f, new Vector3(sx * 0.14f, 0.24f, -0.8f), new Color("F2C200"), new Vector3(1f, 1f, 0.6f), 12);
            m.Sphere(0.055f, new Vector3(sx * 0.14f, 0.24f, -0.86f), new Color("111015"), new Vector3(1f, 1f, 0.6f), 8);
            m.Sphere(0.02f, new Vector3(sx * 0.12f, 0.27f, -0.9f), Colors.White, null, 6);
        }
        m.Cyl(0.0f, 0.06f, 0.14f, new Vector3(0, 0.12f, -0.84f), new Color("2A2622"), 8, new Vector3(-150, 0, 0));
        // talons tucked under
        foreach (float sx in new[] { -1f, 1f }) m.Sphere(0.08f, new Vector3(sx * 0.13f, -0.33f, -0.05f), new Color("3A332C"), new Vector3(0.8f, 0.6f, 1.2f), 8);
        return m.Build();
    });

    /// <summary>One wing (right, +X; mirror with a negative X scale): a long broad feather fan of 1.5 m with dark-tipped primaries. Pivot at the shoulder.</summary>
    public static ArrayMesh OwlWing => Get("owlWing", () =>
    {
        var m = new MgMesh();
        var white = new Color("F1F3F6"); var tip = new Color("3C3C44"); var mid = new Color("DCE1E8");
        m.Sphere(0.42f, new Vector3(0.45f, 0, 0.05f), white, new Vector3(1.15f, 0.12f, 0.75f), 12);
        m.Sphere(0.36f, new Vector3(0.95f, 0, 0.12f), mid, new Vector3(1.1f, 0.1f, 0.7f), 12);
        for (int i = 0; i < 6; i++)
        {
            float x = 1.05f + i * 0.08f, z = 0.05f + i * 0.07f;
            m.Sphere(0.22f, new Vector3(x + 0.18f, 0, z), white, new Vector3(1.3f, 0.06f, 0.32f), 8);
            m.Sphere(0.08f, new Vector3(x + 0.42f, 0.005f, z + 0.02f), tip, new Vector3(1.4f, 0.08f, 0.45f), 6);
        }
        return m.Build();
    });

    // ------------------------------------------------------------------ the robin (from Jingle Pop, scaled by the layer)

    public static ArrayMesh RobinBody => Get("robinBody", () =>
    {
        var red = new Color("C8452E"); var belly = new Color("F2A25C"); var brown = new Color("6B4A3A");
        var body = new MgMesh();
        body.Sphere(0.32f, new Vector3(0, 0, 0), brown, new Vector3(1f, 0.95f, 1.2f), 14);
        body.Sphere(0.27f, new Vector3(0, -0.05f, -0.06f), belly, new Vector3(0.95f, 0.9f, 1.15f), 12);
        body.Sphere(0.21f, new Vector3(0, 0.2f, -0.3f), red, null, 12);
        body.Cyl(0.0f, 0.06f, 0.18f, new Vector3(0, 0.2f, -0.52f), new Color("F2A31B"), 8, new Vector3(-90, 0, 0));
        foreach (float sx in new[] { -1f, 1f }) body.Sphere(0.04f, new Vector3(sx * 0.11f, 0.27f, -0.42f), new Color("15101C"), null, 6);
        body.Box(new Vector3(0.12f, 0.03f, 0.3f), new Vector3(0, 0.0f, 0.46f), brown, new Vector3(-12, 0, 0));
        return body.Build();
    });

    public static ArrayMesh RobinWing => Get("robinWing", () =>
    {
        var brown = new Color("6B4A3A");
        var wm = new MgMesh();
        wm.Sphere(0.3f, new Vector3(0.3f, 0, 0), brown, new Vector3(1.1f, 0.12f, 0.55f), 10);
        wm.Sphere(0.14f, new Vector3(0.5f, 0, 0.02f), brown.Darkened(0.25f), new Vector3(1.2f, 0.12f, 0.7f), 8);
        return wm.Build();
    });

    // ------------------------------------------------------------------ the candy cane boomerang

    /// <summary>A peppermint candy cane lying flat (in the XZ plane, about 1.7 m): a straight shaft with a hook, spiral red and white stripes,
    /// a glossy sugar coat. It spins about Y like a boomerang.</summary>
    public static ArrayMesh CandyCane => Get("cane", () =>
    {
        var m = new MgMesh();
        const float r = 0.11f;
        int n = 26;
        // path: shaft from (0,0,0.9) to (0,0,-0.35), then a hook of radius 0.32 bending to +X
        var pts = new List<Vector3>();
        for (int i = 0; i <= 14; i++) pts.Add(new Vector3(0, 0, Mathf.Lerp(0.9f, -0.35f, i / 14f)));
        for (int i = 1; i <= 12; i++)
        {
            float a = Mathf.Pi * i / 12f;
            pts.Add(new Vector3(0.32f - Mathf.Cos(a) * 0.32f, 0, -0.35f - Mathf.Sin(a) * 0.32f));
        }
        float len = 0;
        for (int i = 0; i < pts.Count; i++)
        {
            if (i > 0) len += (pts[i] - pts[i - 1]).Length();
            bool red = ((int)(len / 0.13f)) % 2 == 0;
            m.Sphere(r, pts[i], red ? new Color("D3142A") : new Color("FBF6EE"), null, 10);
            if (i > 0)
            {
                var mid = (pts[i] + pts[i - 1]) * 0.5f; var d = pts[i] - pts[i - 1];
                float yaw = Mathf.RadToDeg(Mathf.Atan2(d.X, d.Z));
                m.Cyl(r, r, d.Length() * 1.02f, mid, red ? new Color("D3142A") : new Color("FBF6EE"), 10, new Vector3(90, yaw, 0), false);
            }
        }
        _ = n;
        return m.Build();
    });

    // ------------------------------------------------------------------ the jack-in-the-box (from Jingle Pop)

    public static ArrayMesh JackBox => Get("jackBox", () =>
    {
        var box = new MgMesh();
        box.Box(new Vector3(0.9f, 0.7f, 0.9f), new Vector3(0, 0.35f, 0), new Color("2F6FC0"));
        box.Box(new Vector3(0.96f, 0.08f, 0.96f), new Vector3(0, 0.72f, 0), new Color("F2C14E"));
        box.Box(new Vector3(0.96f, 0.08f, 0.96f), new Vector3(0, 0.04f, 0), new Color("F2C14E"));
        foreach (float s in new[] { -1f, 1f })
        {
            box.Box(new Vector3(0.08f, 0.66f, 0.92f), new Vector3(s * 0.45f, 0.36f, 0), new Color("D0202C"));
            box.Star(0.16f, 0.07f, 0.03f, new Vector3(0, 0.38f, s * 0.46f), new Color("F2C14E"), 5, new Vector3(0, s > 0 ? 0 : 180, 0));
        }
        box.Cyl(0.04f, 0.04f, 0.4f, new Vector3(0.62f, 0.38f, 0), new Color("B8BEC6"), 6, new Vector3(0, 0, 90));
        box.Sphere(0.09f, new Vector3(0.82f, 0.38f, 0), new Color("D0202C"), null, 8);
        return box.Build();
    });

    public static ArrayMesh JackHead => Get("jackHead", () =>
    {
        var hm = new MgMesh();
        for (int i = 0; i < 6; i++) hm.Torus(0.025f, 0.12f, new Vector3(0, 0.06f + i * 0.08f, 0), new Color("C9CED6"), null, 12, 6);     // the spring
        hm.Sphere(0.3f, new Vector3(0, 0.62f, 0), new Color("F4D6B8"), null, 12);
        hm.Sphere(0.07f, new Vector3(0, 0.6f, -0.3f), new Color("D0202C"), null, 8);
        hm.Cyl(0.0f, 0.24f, 0.42f, new Vector3(0, 1.0f, 0), new Color("8A5CF6"), 10);
        hm.Sphere(0.08f, new Vector3(0, 1.22f, 0), new Color("F2C14E"), null, 8);
        hm.Torus(0.05f, 0.3f, new Vector3(0, 0.36f, 0), new Color("F4F0E6"), null, 16, 6);           // the ruff
        foreach (float sx in new[] { -1f, 1f }) hm.Sphere(0.045f, new Vector3(sx * 0.1f, 0.7f, -0.27f), new Color("15101C"), null, 6);
        hm.Box(new Vector3(0.18f, 0.03f, 0.03f), new Vector3(0, 0.5f, -0.28f), new Color("8A1A22"));
        return hm.Build();
    });

    // ------------------------------------------------------------------ the prank present's give-away face

    /// <summary>A sly face for the fake item box, on its front and back: narrow glowing eyes under slanted brows and a toothy grin. Box frame:
    /// 0.9 m cube resting on y = 0 (the item box models are that size).</summary>
    public static ArrayMesh PrankFace => Get("prankFace", () =>
    {
        var m = new MgMesh();
        var eye = new Color("FFE45C"); var dark = new Color("1A1016"); var tooth = new Color("FFFDF4");
        foreach (float s in new[] { -1f, 1f })
        {
            float z = s * 0.485f;
            foreach (float sx in new[] { -1f, 1f })
            {
                m.Sphere(0.085f, new Vector3(sx * 0.2f, 0.6f, z), eye, new Vector3(1.3f, 0.6f, 0.35f), 10);
                m.Sphere(0.04f, new Vector3(sx * 0.18f, 0.6f, z + s * 0.02f), dark, new Vector3(1f, 1f, 0.4f), 6);
                m.Box(new Vector3(0.24f, 0.045f, 0.03f), new Vector3(sx * 0.2f, 0.72f, z), dark, new Vector3(0, 0, sx * 18f));
            }
            m.Box(new Vector3(0.5f, 0.12f, 0.03f), new Vector3(0, 0.33f, z), dark, new Vector3(0, 0, 0));
            for (int t = 0; t < 5; t++) m.Box(new Vector3(0.07f, 0.06f, 0.035f), new Vector3(-0.2f + t * 0.1f, 0.36f, z + s * 0.004f), tooth);
            m.Sphere(0.06f, new Vector3(0.27f, 0.36f, z), dark, new Vector3(1f, 1.2f, 0.4f), 6);
            m.Sphere(0.06f, new Vector3(-0.27f, 0.38f, z), dark, new Vector3(1f, 1.2f, 0.4f), 6);
        }
        return m.Build();
    });

    // ------------------------------------------------------------------ kart effects

    /// <summary>The Bauble Shield's cap: a gold crimped cap and a wire loop, as on a glass tree bauble (sits on top of the bubble).</summary>
    public static ArrayMesh BaubleCap => Get("baubleCap", () =>
    {
        var m = new MgMesh();
        var gold = new Color("E2B23E");
        m.Cyl(0.26f, 0.3f, 0.3f, new Vector3(0, 0.15f, 0), gold, 16);
        for (int i = 0; i < 12; i++)
        {
            float a = i * Mathf.Tau / 12f;
            m.Box(new Vector3(0.05f, 0.3f, 0.04f), new Vector3(Mathf.Sin(a) * 0.29f, 0.15f, Mathf.Cos(a) * 0.29f), gold.Darkened(0.2f), new Vector3(0, Mathf.RadToDeg(a), 0));
        }
        m.Torus(0.025f, 0.15f, new Vector3(0, 0.42f, 0), new Color("D8DDE4"), new Vector3(90, 0, 0), 18, 6);
        return m.Build();
    });

    /// <summary>The Golden Bell: a lathe bell of about 1 m with a lip, a clapper and a red bow on its crown.</summary>
    public static ArrayMesh Bell => Get("bell", () =>
    {
        var m = new MgMesh();
        var gold = new Color("F0C04A");
        Vector2[] prof =
        [
            new(0.0f, 0.04f), new(0.46f, 0.0f), new(0.5f, 0.05f), new(0.44f, 0.12f), new(0.36f, 0.3f), new(0.3f, 0.55f), new(0.28f, 0.72f),
            new(0.22f, 0.84f), new(0.12f, 0.9f), new(0.0f, 0.91f),
        ];
        m.Lathe(prof, Vector3.Zero, gold, 28);
        m.Torus(0.025f, 0.46f, new Vector3(0, 0.08f, 0), gold.Darkened(0.15f), null, 28, 6);
        m.Torus(0.02f, 0.33f, new Vector3(0, 0.42f, 0), gold.Darkened(0.15f), null, 24, 6);
        m.Sphere(0.11f, new Vector3(0, -0.06f, 0), gold.Darkened(0.25f), null, 10);
        var red = new Color("D0202C");
        m.Sphere(0.14f, new Vector3(-0.15f, 0.98f, 0), red, new Vector3(1.2f, 0.75f, 0.55f), 10);
        m.Sphere(0.14f, new Vector3(0.15f, 0.98f, 0), red, new Vector3(1.2f, 0.75f, 0.55f), 10);
        m.Sphere(0.08f, new Vector3(0, 0.96f, 0), red.Darkened(0.2f), null, 8);
        m.Box(new Vector3(0.08f, 0.3f, 0.03f), new Vector3(-0.1f, 0.82f, 0.02f), red, new Vector3(0, 0, -25));
        m.Box(new Vector3(0.08f, 0.3f, 0.03f), new Vector3(0.1f, 0.82f, 0.02f), red, new Vector3(0, 0, 25));
        return m.Build();
    });

    /// <summary>A five-point star (upright, XY plane).</summary>
    public static ArrayMesh Star(float outer, string hex) => Get("star:" + outer + hex, () => new MgMesh().Star(outer, outer * 0.45f, outer * 0.32f, Vector3.Zero, new Color(hex), 5).Build());

    /// <summary>A Christmas pudding splatted on the bonnet: a squashed dark fruity dome with custard running down and a sprig of holly.</summary>
    public static ArrayMesh Pudding => Get("pudding", () =>
    {
        var m = new MgMesh();
        var brown = new Color("4A2716"); var cust = new Color("F6E6B0");
        m.Sphere(0.42f, Vector3.Zero, brown, new Vector3(1.25f, 0.42f, 1.05f), 16);
        var rng = new Random(3);
        for (int i = 0; i < 9; i++)
        {
            float a = (float)rng.NextDouble() * Mathf.Tau, d = 0.35f + (float)rng.NextDouble() * 0.25f;
            m.Sphere(0.11f + (float)rng.NextDouble() * 0.08f, new Vector3(Mathf.Cos(a) * d * 1.2f, -0.06f, Mathf.Sin(a) * d), brown.Lightened(0.08f), new Vector3(1.3f, 0.45f, 1f), 8);
        }
        for (int i = 0; i < 14; i++)
        {
            float a = (float)rng.NextDouble() * Mathf.Tau, d = (float)rng.NextDouble() * 0.38f;
            m.Sphere(0.035f, new Vector3(Mathf.Cos(a) * d, 0.14f - d * 0.2f, Mathf.Sin(a) * d * 0.9f), i % 3 == 0 ? new Color("8C1C2A") : new Color("1E1210"), null, 6);
        }
        m.Sphere(0.4f, new Vector3(0, 0.12f, 0), cust, new Vector3(1.15f, 0.3f, 1.05f), 14);
        for (int i = 0; i < 6; i++)
        {
            float a = i * Mathf.Tau / 6f + 0.3f;
            m.Sphere(0.11f, new Vector3(Mathf.Cos(a) * 0.44f, -0.02f, Mathf.Sin(a) * 0.4f), cust, new Vector3(0.9f, 1.8f, 0.9f), 8);
        }
        foreach (float sx in new[] { -1f, 1f }) m.Sphere(0.1f, new Vector3(sx * 0.09f, 0.2f, 0), new Color("1E7A3C"), new Vector3(1.4f, 0.25f, 0.6f), 8);
        for (int i = 0; i < 3; i++) m.Sphere(0.045f, new Vector3(-0.03f + i * 0.03f, 0.24f, 0.03f * (i - 1)), new Color("D8162C"), null, 8);
        return m.Build();
    });

    /// <summary>A sprig of mistletoe: pairs of pale green leaves and white berries, tied with a red ribbon (hangs from the tow line).</summary>
    public static ArrayMesh Mistletoe => Get("mistletoe", () =>
    {
        var m = new MgMesh();
        var leaf = new Color("6FA05A"); var berry = new Color("F4F6EE");
        for (int i = 0; i < 6; i++)
        {
            float a = i * Mathf.Tau / 6f;
            var d = new Vector3(Mathf.Sin(a), -0.4f, Mathf.Cos(a));
            m.Sphere(0.16f, d * 0.22f, leaf, new Vector3(0.55f, 0.18f, 1.2f), 8);
            m.Sphere(0.05f, d * 0.1f + new Vector3(0, -0.06f, 0), berry, null, 6);
        }
        m.Sphere(0.06f, new Vector3(0, -0.14f, 0), berry, null, 6);
        m.Box(new Vector3(0.22f, 0.08f, 0.06f), new Vector3(0, 0.06f, 0), new Color("D0202C"));
        m.Sphere(0.07f, new Vector3(-0.1f, 0.1f, 0), new Color("D0202C"), new Vector3(1.2f, 0.8f, 0.6f), 8);
        m.Sphere(0.07f, new Vector3(0.1f, 0.1f, 0), new Color("D0202C"), new Vector3(1.2f, 0.8f, 0.6f), 8);
        return m.Build();
    });
}
