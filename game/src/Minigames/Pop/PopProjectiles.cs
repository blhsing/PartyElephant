using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Core.Minigames;
using PartyElephant.Game.Minigames.Shared;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Everything in play that the TV frame lists in <c>pj</c>: snowballs (with a puff trail), robins (flapping), present bombs (burning fuse), eggnog slicks,
/// rolling fruitcakes, firecracker strings (sparks, final flash), cannon balls, frost patches, ice rinks and jack-in-the-boxes. Meshes are pooled per type,
/// built from code with lit materials (PbrLib textures where there are any), matched to the frame list by type, owner and nearest position
/// (the frame carries no ids). Spawn hook for sound and camera cuts.
/// </summary>
public sealed partial class PopProjectileLayer : Node3D
{
    private sealed class Slot
    {
        public Node3D Node = null!;
        public int Ty, Owner;
        public Vector3 Pos, Dir = new(0, 0, -1);
        public float Roll, Phase;
        public bool Active, Used;
        public double TrailAt;
        /// <summary>A spill's bottle as drawn (eased toward its sim pose, JinglePop.Loose.cs): collider centre, art yaw, roll; BodyHas once set.</summary>
        public Vector3 BodyPos; public float BodyYaw, BodyRoll; public bool BodyHas;
        public Node3D[] Parts = [];
    }

    private readonly Dictionary<int, List<Slot>> _pools = new();
    private readonly uint _layer;
    private readonly MgParticles _fx;
    private readonly Node3D _root = new() { Name = "Projectiles" };
    private static readonly Dictionary<string, Material> Mats = new();
    private static readonly RandomNumberGenerator Rng = new() { Seed = 99 };

    /// <summary>(position, type) when a new projectile appears.</summary>
    public Action<Vector3, int>? Spawned;
    public int Active { get; private set; }

    private readonly Dictionary<(int Ty, int Owner), (Vector3 Pos, double Age)> _gone = new();
    private double _age;

    /// <summary>Where an item of <paramref name="ty"/> thrown by <paramref name="owner"/> is (or vanished less than half a second ago): a bang is drawn at the bomb, not at its owner.</summary>
    public bool Where(int ty, int owner, out Vector3 pos)
    {
        pos = default;
        if (_pools.TryGetValue(ty, out var list)) foreach (var s in list) if (s.Active && s.Owner == owner) { pos = s.Pos; return true; }
        if (_gone.TryGetValue((ty, owner), out var g) && _age - g.Age < 0.5) { pos = g.Pos; return true; }
        return false;
    }

    public PopProjectileLayer(uint layer)
    {
        _layer = layer;
        Name = "PopProjectiles";
        AddChild(_root);
        _fx = new MgParticles(900) { Layers = layer };
        KartSeeThrough.Register(_fx);
        PopFx.NearFade(_fx);
        AddChild(_fx);
    }

    // ------------------------------------------------------------------ materials and parts

    private static Material M(string key, Func<Material> make)
    {
        if (!Mats.TryGetValue(key, out var m) || !GodotObject.IsInstanceValid(m)) Mats[key] = m = make();
        return m;
    }

    /// <summary>Near-camera dissolve of every projectile material (dithered, so no sorting): gone closer than 0.8 m, whole from 2.5 m.</summary>
    public const float FadeNear = 0.8f, FadeFar = 2.5f;
    private static T NearFade<T>(T m) where T : BaseMaterial3D
    {
        m.DistanceFadeMode = BaseMaterial3D.DistanceFadeModeEnum.PixelDither;
        m.DistanceFadeMinDistance = FadeNear; m.DistanceFadeMaxDistance = FadeFar;
        return m;
    }

    private static ShaderMaterial? _snowMat;
    /// <summary>Packed snow with relief (shaders/pop_snowball): thrown snowballs and the orbiting ones of <see cref="PopKartRig"/>.</summary>
    public static ShaderMaterial SnowballMaterial
    {
        get
        {
            if (_snowMat is not null && GodotObject.IsInstanceValid(_snowMat)) return _snowMat;
            _snowMat = Mg.Mat("pop_snowball", ("fade_near", FadeNear), ("fade_far", FadeFar));
            if (PbrLib.Tex("snow006", "color") is { } t) { _snowMat.SetShaderParameter("snow_tex", t); _snowMat.SetShaderParameter("has_tex", true); }
            return _snowMat;
        }
    }

    private static readonly Dictionary<float, ArrayMesh> SnowMeshes = new();
    /// <summary>A hand-packed snowball of radius <paramref name="r"/>: a sphere with a few broad dents and lumps (deterministic noise), smooth normals.</summary>
    public static ArrayMesh SnowballMesh(float r)
    {
        if (SnowMeshes.TryGetValue(r, out var m)) return m;
        const int segs = 22, rings = 14;
        var v = new List<Vector3>(); var idx = new List<int>();
        var rnd = new Random(31);
        var bumps = new (Vector3 Dir, float Amp, float Width)[9];
        for (int i = 0; i < bumps.Length; i++)
        {
            var d = new Vector3((float)rnd.NextDouble() * 2 - 1, (float)rnd.NextDouble() * 2 - 1, (float)rnd.NextDouble() * 2 - 1).Normalized();
            bumps[i] = (d, (i % 3 == 0 ? -1f : 1f) * (0.05f + 0.06f * (float)rnd.NextDouble()), 0.55f + 0.5f * (float)rnd.NextDouble());
        }
        for (int i = 0; i <= rings; i++)
        {
            float th = Mathf.Pi * i / rings;
            for (int s = 0; s <= segs; s++)
            {
                float ph = Mathf.Tau * s / segs;
                var d = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
                float k = 1f;
                foreach (var b in bumps) { float c = d.Dot(b.Dir); if (c > 1f - b.Width) k += b.Amp * Mathf.Pow((c - (1f - b.Width)) / b.Width, 2f); }
                v.Add(d * r * k);
            }
        }
        for (int i = 0; i < rings; i++)
            for (int s = 0; s < segs; s++)
            {
                int a = i * (segs + 1) + s, b = a + 1, c = a + segs + 1, e = c + 1;
                idx.Add(a); idx.Add(c); idx.Add(b); idx.Add(b); idx.Add(c); idx.Add(e);
            }
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        foreach (var p in v) st.AddVertex(p);
        foreach (var i in idx) st.AddIndex(i);
        st.GenerateNormals();
        m = st.Commit();
        return SnowMeshes[r] = m;
    }

    /// <summary>Optional camera position for the near cull (the view may set it each frame; otherwise the layer asks its viewport's current camera).
    /// A solid projectile whose body comes within <see cref="CullMargin"/> m of the camera is hidden outright (the dither fade covers the rest).</summary>
    public Vector3? CameraPos { get; set; }
    public const float CullMargin = 0.6f;

    private static float CullRadius(int ty) => ty switch { 1 => 0.55f, 2 => 0.45f, 3 => 0.7f, 5 => 0.9f, 7 => 0.55f, 10 => 0.8f, _ => -1f };

    private static StandardMaterial3D Std(Color c, float rough = 0.5f, float metal = 0f, bool vertex = false, float emit = 0f)
    {
        var m = NearFade(new StandardMaterial3D { AlbedoColor = c, Roughness = rough, Metallic = metal, VertexColorUseAsAlbedo = vertex });
        if (emit > 0) { m.EmissionEnabled = true; m.Emission = c; m.EmissionEnergyMultiplier = emit; }
        return m;
    }

    private MeshInstance3D Mi(Node3D parent, Mesh mesh, Material mat, Vector3? pos = null, bool shadow = false)
    {
        var mi = new MeshInstance3D { Mesh = mesh, MaterialOverride = mat, CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off, Layers = _layer };
        if (pos is { } p) mi.Position = p;
        parent.AddChild(mi);
        return mi;
    }

    private MeshInstance3D MgPart(Node3D parent, MgMesh m, Material mat)
    {
        var mi = Mi(parent, m.Build(), mat);
        return mi;
    }

    private static Material Vcol(string key, float rough = 0.45f, float metal = 0f, float clearcoat = 0f) => M(key, () =>
    {
        var m = Std(Colors.White, rough, metal, vertex: true);
        if (clearcoat > 0) { m.ClearcoatEnabled = true; m.Clearcoat = clearcoat; m.ClearcoatRoughness = 0.1f; }
        return m;
    });

    private Slot Build(int ty, int owner)
    {
        var s = new Slot { Ty = ty, Owner = owner, Node = new Node3D { Name = "Proj" + ty, Visible = false } };
        _root.AddChild(s.Node);
        if (BuildArt(s, ty)) { _pools.TryAdd(ty, new List<Slot>()); _pools[ty].Add(s); return s; }
        switch (ty)
        {
            case 1: Mi(s.Node, SnowballMesh(0.52f), SnowballMaterial, null, true); break;
            case 2: BuildRobin(s); break;
            case 3: BuildBomb(s); break;
            case 4:
            {
                // spilled eggnog: an irregular glossy puddle with splash fingers and droplets, and the knocked-over bottle it poured from
                var (puddle, bottle) = PopEggnog.Create(s.Node, _layer);
                s.Parts = bottle is null ? [puddle] : [puddle, bottle];
                break;
            }
            case 5: BuildFruitcake(s); break;
            case 6: BuildCrackers(s); break;
            case 7: Mi(s.Node, new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 18, Rings = 10 }, M("cannonball", () => Std(new Color("23242B"), 0.35f, 0.9f)), null, true); break;
            case 8:
            {
                // frost: a natural lobed patch with a feathered rim (PopIceShapes.Patch), not a disc
                var d = Mi(s.Node, PopIceShapes.Patch(PopIceShapes.RinkSeed + 1.7, new Color(0.82f, 0.93f, 1f, 0.55f), new Color(0.95f, 0.98f, 1f, 0.75f)), M("frost", () =>
                {
                    var m = Std(Colors.White, 0.1f, vertex: true); m.Transparency = BaseMaterial3D.TransparencyEnum.Alpha; m.CullMode = BaseMaterial3D.CullModeEnum.Disabled; m.VertexColorIsSrgb = true;
                    m.EmissionEnabled = true; m.Emission = new Color("9FD6FF"); m.EmissionEnergyMultiplier = 0.4f; return m;
                }));
                d.Scale = new Vector3(1.5f, 1f, 1.5f);
                s.Parts = [d];
                break;
            }
            case 9:
            {
                // an ice rink: clear ice with the natural outline (within 9 % of the sim's 7.5 m) and a feathered frost rim (KartTalentFx.Rink, shared with Jingle Rally)
                var (d, rim) = KartTalentFx.Rink(s.Node, _layer, 7.5f);
                s.Parts = [d, rim];
                break;
            }
            case 10: BuildJack(s); break;
            default: Mi(s.Node, new SphereMesh { Radius = 0.4f, Height = 0.8f }, Std(new Color("B9788C"), 0.4f)); break;
        }
        _pools.TryAdd(ty, new List<Slot>());
        _pools[ty].Add(s);
        return s;
    }

    /// <summary>Radius of the thrown snowball as drawn (the sim's ball; the glb is fitted to it).</summary>
    public const float SnowballRadius = 0.52f;
    /// <summary>Height of the jack-in-the-box's clown above its spring base when fully out (pop_jack_box Head); it sinks this far into the box when hidden.</summary>
    private const float JackHeadTravel = 0.85f;

    /// <summary>The astra-made textured Blender model of a projectile type (PopItemArt; false: the glb is missing, use the procedural stand-in).
    /// Parts are laid out as the stand-ins' (Animate drives both): robin wings in Parts[0..1], the bomb's fuse spark, the cake, the crackers, the
    /// jack's head and lid.</summary>
    private bool BuildArt(Slot s, int ty)
    {
        var n = s.Node;
        switch (ty)
        {
            case 1:
            {
                if (PopItemArt.Whole(n, "pop_snowball", _layer, true) is not { } mi) return false;
                mi.Scale = Vector3.One * (SnowballRadius / Math.Max(0.1f, PopItemArt.Bounds("pop_snowball").Size.Y * 0.5f));
                return true;
            }
            case 2:
            {
                if (!PopItemArt.Has("pop_robin")) return false;
                var holder = new Node3D { Name = "Robin", Scale = Vector3.One * 1.2f };
                n.AddChild(holder);
                PopItemArt.Part(holder, "pop_robin", "Body", _layer, true);
                var wl = PopItemArt.Part(holder, "pop_robin", "Wing_L", _layer);
                var wr = PopItemArt.Part(holder, "pop_robin", "Wing_R", _layer);
                // Animate flaps Parts[0] by -flap and Parts[1] by +flap about the forward axis: the scene's -X wing first
                s.Parts = wl is null || wr is null ? [] : wl.Position.X < wr.Position.X ? [wl, wr] : [wr, wl];
                return true;
            }
            case 3:
            {
                var holder = new Node3D { Name = "Bomb" };
                n.AddChild(holder);
                if (PopItemArt.Whole(holder, "pop_present_bomb", _layer, true) is not { } mi) { holder.QueueFree(); return false; }
                var bb = PopItemArt.Bounds("pop_present_bomb");
                mi.Position = new Vector3(0, -bb.Position.Y, 0);   // its bottom on the ground
                var spark = new Node3D { Name = "Spark", Position = new Vector3(bb.GetCenter().X, bb.Size.Y + 0.02f, bb.GetCenter().Z) };
                holder.AddChild(spark);
                s.Parts = [spark];
                return true;
            }
            case 5:
            {
                var roll = new Node3D { Name = "Roll" };
                n.AddChild(roll);
                if (PopItemArt.Whole(roll, "pop_fruitcake", _layer, true) is null) { roll.QueueFree(); return false; }
                s.Parts = [roll];
                return true;
            }
            case 6:
            {
                if (GlbProp.Load("pop_firecracker") is not { } g) return false;
                var parts = new Node3D[14];
                for (int i = 0; i < parts.Length; i++)
                {
                    parts[i] = new MeshInstance3D { Mesh = g.Mesh, Layers = _layer, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
                    n.AddChild(parts[i]);
                }
                s.Parts = parts;
                return true;
            }
            case 7:
            {
                if (PopItemArt.Whole(n, "pop_cannonball", _layer, true) is not { } mi) return false;
                PopItemArt.Unmirror(mi, 0.6f, 0.32f);   // forged iron, not a black mirror (close-up check)
                return true;
            }
            case 9:
            {
                // the Ice Rink: astra's clear-ice shader on a 16 m quad (its outline mask averages the sim's 7.5 m), Pop's own (the shared
                // KartTalentFx.Rink stays Rally's)
                if (PopFxArt.Rink() is not { } mat) return false;
                var d = Mi(n, new PlaneMesh { Size = new Vector2(16f, 16f) }, mat);
                d.SetMeta("art", true);
                s.Parts = [d];
                return true;
            }
            case 10:
            {
                if (!PopItemArt.Has("pop_jack_box")) return false;
                PopItemArt.Part(n, "pop_jack_box", "Box", _layer, true);
                var lid = PopItemArt.Part(n, "pop_jack_box", "Lid", _layer, true);
                var head = PopItemArt.Part(n, "pop_jack_box", "Head", _layer, true);
                if (lid is null || head is null) return false;
                head.SetMeta("rest", head.Position);
                s.Parts = [head, lid];
                n.SetMeta("art", true);
                return true;
            }
        }
        return false;
    }

    private void BuildRobin(Slot s)
    {
        var red = new Color("C8452E"); var belly = new Color("F2A25C"); var brown = new Color("6B4A3A");
        var body = new MgMesh();
        body.Sphere(0.32f, new Vector3(0, 0, 0), brown, new Vector3(1f, 0.95f, 1.2f), 14);
        body.Sphere(0.27f, new Vector3(0, -0.05f, -0.06f), belly, new Vector3(0.95f, 0.9f, 1.15f), 12);
        body.Sphere(0.21f, new Vector3(0, 0.2f, -0.3f), red, null, 12);
        body.Cyl(0.0f, 0.06f, 0.18f, new Vector3(0, 0.2f, -0.52f), new Color("F2A31B"), 8, new Vector3(-90, 0, 0));
        foreach (float sx in new[] { -1f, 1f }) body.Sphere(0.04f, new Vector3(sx * 0.11f, 0.27f, -0.42f), new Color("15101C"), null, 6);
        body.Box(new Vector3(0.12f, 0.03f, 0.3f), new Vector3(0, 0.0f, 0.46f), brown, new Vector3(-12, 0, 0));
        MgPart(s.Node, body, Vcol("robinBody", 0.7f));
        var wings = new Node3D[2];
        for (int i = 0; i < 2; i++)
        {
            float sx = i == 0 ? -1 : 1;
            var piv = new Node3D { Position = new Vector3(sx * 0.2f, 0.08f, -0.02f) };
            s.Node.AddChild(piv);
            var wm = new MgMesh();
            wm.Sphere(0.3f, new Vector3(sx * 0.3f, 0, 0), brown, new Vector3(1.1f, 0.12f, 0.55f), 10);
            wm.Sphere(0.14f, new Vector3(sx * 0.5f, 0, 0.02f), brown.Darkened(0.25f), new Vector3(1.2f, 0.12f, 0.7f), 8);
            MgPart(piv, wm, Vcol("robinWing", 0.8f));
            wings[i] = piv;
        }
        s.Parts = wings;
    }

    private void BuildBomb(Slot s)
    {
        var m = new MgMesh();
        m.Gift(new Vector3(0, 0f, 0), new Vector3(0.8f, 0.8f, 0.8f), new Color("C8283C"), new Color("F2C14E"));
        MgPart(s.Node, m, Vcol("giftBomb", 0.32f, 0f, 0.5f));
        var fuse = new MgMesh();
        fuse.Cyl(0.03f, 0.03f, 0.35f, new Vector3(0, 1.0f, 0), new Color("3B2A20"), 6);
        MgPart(s.Node, fuse, Vcol("fuse", 0.9f));
        var spark = new Node3D { Position = new Vector3(0, 1.2f, 0) };
        s.Node.AddChild(spark);
        s.Parts = [spark];
    }

    private void BuildFruitcake(Slot s)
    {
        var m = new MgMesh();
        var brown = new Color("4A2A18");
        m.Cyl(0.75f, 0.75f, 0.9f, Vector3.Zero, brown, 18, new Vector3(0, 0, 90));
        m.Cyl(0.77f, 0.77f, 0.12f, new Vector3(0, 0, 0.0f), new Color("F4EEE2"), 18, new Vector3(0, 0, 90));
        var rng = new Random(5);
        string[] fruit = ["B01E2E", "2C8A44", "F0B53A", "E8E0C8", "7A3A8A"];
        for (int i = 0; i < 26; i++)
        {
            float a = (float)rng.NextDouble() * Mathf.Tau, x = ((float)rng.NextDouble() - 0.5f) * 0.9f;
            m.Sphere(0.1f, new Vector3(x, Mathf.Sin(a) * 0.74f, Mathf.Cos(a) * 0.74f), new Color(fruit[i % fruit.Length]), null, 6);
        }
        var mi = MgPart(s.Node, m, Vcol("fruitcake", 0.85f));
        mi.Position = new Vector3(0, 0, 0);
        s.Parts = [mi];
    }

    private static Mesh? _cracker;
    private void BuildCrackers(Slot s)
    {
        _cracker ??= new MgMesh().Cyl(0.09f, 0.09f, 0.55f, Vector3.Zero, new Color("D0202C"), 8, new Vector3(0, 0, 90)).Cyl(0.095f, 0.095f, 0.12f, Vector3.Zero, new Color("F2C14E"), 8, new Vector3(0, 0, 90)).Build();
        var parts = new Node3D[14];
        for (int i = 0; i < parts.Length; i++) parts[i] = Mi(s.Node, _cracker, Vcol("cracker", 0.5f));
        s.Parts = parts;
    }

    private void BuildJack(Slot s)
    {
        var box = new MgMesh();
        box.Box(new Vector3(0.9f, 0.7f, 0.9f), new Vector3(0, 0.35f, 0), new Color("2F6FC0"));
        box.Box(new Vector3(0.96f, 0.08f, 0.96f), new Vector3(0, 0.72f, 0), new Color("F2C14E"));
        box.Cyl(0.04f, 0.04f, 0.4f, new Vector3(0.55f, 0.38f, 0), new Color("B8BEC6"), 6, new Vector3(0, 0, 90));
        box.Sphere(0.09f, new Vector3(0.75f, 0.38f, 0), new Color("D0202C"), null, 8);
        MgPart(s.Node, box, Vcol("jackbox", 0.4f, 0f, 0.4f));
        var head = new Node3D();
        s.Node.AddChild(head);
        var hm = new MgMesh();
        hm.Cyl(0.04f, 0.04f, 0.5f, new Vector3(0, 0.25f, 0), new Color("C9CED6"), 6);          // the spring
        hm.Sphere(0.3f, new Vector3(0, 0.62f, 0), new Color("F4D6B8"), null, 12);
        hm.Sphere(0.06f, new Vector3(0, 0.62f, -0.3f), new Color("D0202C"), null, 6);
        hm.Cyl(0.0f, 0.22f, 0.4f, new Vector3(0, 1.0f, 0), new Color("8A5CF6"), 10);
        hm.Sphere(0.07f, new Vector3(0, 1.22f, 0), new Color("F2C14E"), null, 6);
        foreach (float sx in new[] { -1f, 1f }) hm.Sphere(0.04f, new Vector3(sx * 0.1f, 0.68f, -0.27f), new Color("15101C"), null, 6);
        MgPart(head, hm, Vcol("jackhead", 0.5f));
        s.Parts = [head];
    }

    // ------------------------------------------------------------------ per frame

    public void Update(PopProj[] pj, double age, double dt)
    {
        float fdt = (float)Math.Clamp(dt, 0.0005, 0.05);
        _age = age;
        foreach (var list in _pools.Values) foreach (var s in list) s.Used = false;
        int active = 0;
        foreach (var p in pj)
        {
            var pos = new Vector3(p.X, p.Y, p.Z);
            Slot? best = null; float bd = 10f;
            if (_pools.TryGetValue(p.Ty, out var list))
            {
                foreach (var s in list)
                {
                    if (!s.Active || s.Used || s.Owner != p.O) continue;
                    float d = (s.Pos - pos).Length();
                    if (d < bd) { bd = d; best = s; }
                }
                best ??= null;
                if (best is null) foreach (var s in list) if (!s.Active && !s.Used) { best = s; break; }
            }
            bool isNew = false;
            if (best is null) { best = Build(p.Ty, p.O); isNew = true; }
            else if (!best.Active) isNew = true;
            if (isNew) { best.Owner = p.O; best.Pos = pos; best.Dir = new Vector3(0, 0, -1); best.Phase = Rng.Randf() * 6f; best.Roll = 0; best.BodyHas = false; Spawned?.Invoke(pos, p.Ty); }
            best.Used = true; best.Active = true; active++;
            var delta = pos - best.Pos;
            Animate(best, p, pos, delta, age, fdt);
            best.Pos = pos;
        }
        foreach (var list in _pools.Values)
            foreach (var s in list)
                if (s.Active && !s.Used) { s.Active = false; s.Node.Visible = false; _gone[(s.Ty, s.Owner)] = (s.Pos, age); }
        Active = active;
        // near cull: a snowball (or anything solid) at the lens would fill the frame
        var cam = CameraPos ?? (IsInsideTree() && GetViewport()?.GetCamera3D() is { } c3 ? c3.GlobalPosition : (Vector3?)null);
        if (cam is { } cp)
            foreach (var list in _pools.Values)
                foreach (var s in list)
                {
                    if (!s.Active) continue;
                    float rad = CullRadius(s.Ty);
                    if (rad > 0 && s.Node.GlobalPosition.DistanceTo(cp) < rad + CullMargin) s.Node.Visible = false;
                }
    }

    private void Animate(Slot s, in PopProj p, Vector3 pos, Vector3 delta, double age, float dt)
    {
        var n = s.Node;
        n.Visible = true;
        var flat = new Vector3(delta.X, 0, delta.Z);
        if (flat.LengthSquared() > 1e-5f) s.Dir = s.Dir.Lerp(flat.Normalized(), Mathf.Clamp(dt * 12f, 0, 1)).Normalized();
        float yaw = Mathf.Atan2(s.Dir.X, -s.Dir.Z);
        float fadeEnd = Mathf.Clamp((1f - p.A) / 0.15f, 0f, 1f);
        switch (p.Ty)
        {
            case 1:
                n.Position = pos;
                s.Roll += delta.Length() / 0.52f;
                n.Rotation = new Vector3(s.Roll, 0, 0);
                SnowTrail(s, pos, delta, age);
                break;
            case 7:
                n.Position = pos; n.Rotation = new Vector3(s.Roll += delta.Length() / 0.5f, yaw, 0);
                Trail(s, pos, age, new Color("8C93A0"), 0.05, 0.3f);
                break;
            case 2:
            {
                float flap = Mathf.Sin((float)age * 26f + s.Phase) * 0.9f;
                n.Position = pos + Vector3.Up * (Mathf.Sin((float)age * 13f + s.Phase) * 0.06f);
                n.Rotation = new Vector3(delta.Y * 0.02f, -yaw, 0);
                if (s.Parts.Length == 2) { s.Parts[0].Rotation = new Vector3(0, 0, -flap); s.Parts[1].Rotation = new Vector3(0, 0, flap); }
                n.Basis = new Basis(Vector3.Up, -yaw);
                if (s.TrailAt < age - 0.06) { s.TrailAt = age; _fx.Emit(MgParticles.Shape.Sparkle, pos, Vector3.Zero, new Color("FFD9A0"), 0.3f, 0.2f, 0.03f); }
                break;
            }
            case 3:
            {
                n.Position = pos;
                n.Rotation = new Vector3(0, (float)age * 0.8f + s.Phase, Mathf.Sin((float)age * 6f) * 0.04f);
                float rate = 0.05f + 0.1f * (1f - p.A);
                if (s.TrailAt < age - rate && s.Parts.Length > 0)
                {
                    s.TrailAt = age;
                    var sp = s.Parts[0].GlobalPosition;
                    _fx.Emit(MgParticles.Shape.Sparkle, sp, new Vector3(Rng.RandfRange(-1, 1), Rng.RandfRange(0.5f, 2), Rng.RandfRange(-1, 1)), new Color("FFB030"), 0.35f, 0.3f, 0.04f, 3f, 1f, 4f);
                    _fx.Emit(MgParticles.Shape.Puff, sp, Vector3.Up * 0.5f, new Color("6A625A"), 0.5f, 0.12f, 0.3f, -0.3f, 1f, 0, 0.5f);
                }
                float pulse = 1f + (p.A > 0.7f ? 0.06f * Mathf.Sin((float)age * 40f) : 0f);
                n.Scale = Vector3.One * 1.3f * pulse;      // a bit bigger than a pickup gift so it reads as the bomb from the broadcast distance
                break;
            }
            case 4:
            {
                // the spill runs out to full size in under half a second, then sits still (heading from the owner, as on the phone) and fades away at the end
                n.Position = new Vector3(pos.X, pos.Y + 0.01f, pos.Z);
                n.Rotation = new Vector3(0, -((s.Owner * 2.4f) % Mathf.Tau), 0);   // same heading as the phone (pop3d.js: owner * 2.4)
                float grow = Mathf.Min(1f, 0.25f + p.A * 20f);
                if (s.Parts.Length > 0 && s.Parts[0] is MeshInstance3D pud)
                {
                    pud.Scale = new Vector3(grow, 1f, grow) * (0.85f + 0.15f * fadeEnd);
                    pud.SetInstanceShaderParameter("fade", fadeEnd);
                }
                if (s.Parts.Length > 1)
                {
                    float bs = PopEggnog.BottleScale * Mathf.Max(0.01f, Mathf.Min(1f, fadeEnd * 1.5f));
                    if (p.Bx is { } bx)
                    {
                        // the bottle is a body (JinglePop.Loose.cs): drawn where the sim has it, eased between frames; the spill stays put
                        var want = new Vector3(bx, p.By ?? pos.Y, p.Bz ?? pos.Z);
                        float wy = p.Ba ?? 0f, wr = p.Br ?? 0f, k = s.BodyHas && want.DistanceTo(s.BodyPos) < 3f ? Mathf.Clamp(dt * 18f, 0f, 1f) : 1f;
                        s.BodyPos = s.BodyPos.Lerp(want, k); s.BodyYaw += Mathf.Wrap(wy - s.BodyYaw, -Mathf.Pi, Mathf.Pi) * k; s.BodyRoll += Mathf.Wrap(wr - s.BodyRoll, -Mathf.Pi, Mathf.Pi) * k;
                        s.BodyHas = true;
                        var basis = new Basis(Vector3.Up, s.BodyYaw);
                        float lift = 0.22f * bs;                                       // the bottle rolls about its own axis, 0.22 m up in the art
                        var origin = s.BodyPos - basis.X * (JinglePop.BottleAxisOffset * bs / JinglePop.BottleScale);
                        var rolled = basis * new Basis(Vector3.Right, s.BodyRoll);
                        s.Parts[1].GlobalTransform = new Transform3D(rolled.Scaled(Vector3.One * bs), origin + Vector3.Up * lift - rolled * (Vector3.Up * lift));
                    }
                    else s.Parts[1].Scale = Vector3.One * bs;
                }
                break;
            }
            case 5:
            {
                n.Position = pos;
                n.Basis = new Basis(Vector3.Up, -yaw);
                s.Roll += delta.Length() / 0.75f;
                if (s.Parts.Length > 0) s.Parts[0].Basis = new Basis(Vector3.Right, s.Roll * -1f) * new Basis(Vector3.Forward, 0) * Basis.Identity;
                if (s.Parts.Length > 0) s.Parts[0].Rotation = new Vector3(0, 0, 0);
                // the cake is a cylinder along X: roll about X while it travels along its heading
                n.Basis = new Basis(Vector3.Up, -yaw);
                if (s.Parts.Length > 0) s.Parts[0].Basis = new Basis(Vector3.Right, s.Roll);
                if (s.TrailAt < age - 0.09 && delta.LengthSquared() > 0.001f) { s.TrailAt = age; _fx.Emit(MgParticles.Shape.Puff, pos - Vector3.Up * 0.6f, Vector3.Up * 0.3f, new Color("EAF2FA"), 0.45f, 0.2f, 0.55f, -0.2f, 2f, 0, 0.6f); }
                break;
            }
            case 6:
            {
                var a = pos; var b = new Vector3(p.X2, pos.Y, p.Z2);
                n.Position = Vector3.Zero;
                for (int i = 0; i < s.Parts.Length; i++)
                {
                    float t = (float)i / (s.Parts.Length - 1);
                    var q = a.Lerp(b, t) + Vector3.Up * (0.28f + 0.12f * Mathf.Sin(t * 30f + s.Phase));
                    s.Parts[i].Position = q;
                    var d = (b - a); float ang = Mathf.Atan2(d.X, -d.Z);
                    s.Parts[i].Rotation = new Vector3(0, -ang + Mathf.Pi / 2 * 0f, 0);
                    s.Parts[i].Rotation = new Vector3(0, -ang, (i % 2 == 0 ? 0.35f : -0.35f));
                }
                // the fuse burns from the owner's end and reaches the far end when the string goes off (sim: tick 30 of 50 = A 0.6); then it crackles all along
                float burn = Mathf.Clamp(p.A / 0.6f, 0, 1);
                var sp = a.Lerp(b, burn) + Vector3.Up * 0.4f;
                if (p.A < 0.6f && s.TrailAt < age - 0.03)
                {
                    s.TrailAt = age;
                    for (int k = 0; k < 2; k++) _fx.Emit(MgParticles.Shape.Sparkle, sp, new Vector3(Rng.RandfRange(-2, 2), Rng.RandfRange(1, 4), Rng.RandfRange(-2, 2)), new Color("FFC040"), 0.35f, 0.3f, 0.04f, 7f, 1f, 5f);
                }
                if (p.A >= 0.6f && p.A < 0.82f && s.TrailAt < age - 0.04)
                {
                    s.TrailAt = age;
                    for (int k = 0; k < 3; k++)
                    {
                        var fp = a.Lerp(b, Rng.Randf()) + Vector3.Up * 0.4f;
                        _fx.Emit(MgParticles.Shape.Sparkle, fp, Vector3.Zero, k == 0 ? new Color("FFF4D0") : new Color("FF9A3C"), 0.14f, 0.9f, 1.4f);
                        _fx.Emit(MgParticles.Shape.Sparkle, fp, new Vector3(Rng.RandfRange(-3, 3), Rng.RandfRange(2, 5), Rng.RandfRange(-3, 3)), new Color("FFC040"), 0.3f, 0.25f, 0.04f, 7f, 1f, 5f);
                    }
                }
                break;
            }
            case 8:
                n.Position = new Vector3(pos.X, pos.Y + 0.04f, pos.Z);
                n.Scale = Vector3.One * (0.4f + 0.6f * fadeEnd);
                if (s.TrailAt < age - 0.2) { s.TrailAt = age; _fx.Emit(MgParticles.Shape.Sparkle, pos + new Vector3(Rng.RandfRange(-1.2f, 1.2f), 0.2f, Rng.RandfRange(-1.2f, 1.2f)), Vector3.Up * 0.5f, new Color("CFEBFF"), 0.6f, 0.2f, 0.03f); }
                break;
            case 9:
                n.Position = new Vector3(pos.X, pos.Y + 0.05f, pos.Z);
                n.Rotation = new Vector3(0, -((s.Owner * 2.4f) % Mathf.Tau), 0);   // same heading as the phone (pop3d.js: owner * 2.4)
                if (s.Parts.Length > 0 && s.Parts[0].HasMeta("art"))
                {
                    n.Scale = Vector3.One * Mg.EaseOutBack(Mathf.Min(1f, p.A * 14f));
                    ((MeshInstance3D)s.Parts[0]).SetInstanceShaderParameter("coverage", fadeEnd);
                }
                else n.Scale = Vector3.One * Mg.EaseOutBack(Mathf.Min(1f, p.A * 14f)) * (0.3f + 0.7f * fadeEnd);
                if (s.TrailAt < age - 0.12) { s.TrailAt = age; float r = Rng.RandfRange(0, 7f), a2 = Rng.RandfRange(0, Mathf.Tau); _fx.Emit(MgParticles.Shape.Sparkle, pos + new Vector3(Mathf.Sin(a2) * r, 0.2f, Mathf.Cos(a2) * r), Vector3.Up * 0.3f, Colors.White, 0.5f, 0.22f, 0.03f); }
                break;
            case 10:
            {
                n.Position = pos - Vector3.Up * 0.0f;
                n.Rotation = new Vector3(0, s.Phase, 0);
                n.Scale = Vector3.One * 1.35f;             // readable as a trap from the broadcast distance
                bool armed = p.A > 0.1f;
                if (n.HasMeta("art") && s.Parts.Length == 2)
                {
                    // the textured tin box: the clown peeks out every couple of seconds once armed (lid lifts, head rises on its spring), and is
                    // out all the way when it springs at the end of its life
                    float peek = armed ? Mathf.Pow(Mathf.Max(0f, Mathf.Sin((float)age * 2.2f + s.Phase)), 6f) * 0.55f : 0f;
                    float k = p.A > 0.97f ? 1f : peek;
                    var rest = s.Parts[0].GetMeta("rest").AsVector3();
                    s.Parts[0].Position = rest - Vector3.Up * (1f - k) * JackHeadTravel;
                    s.Parts[0].Visible = k > 0.02f;
                    s.Parts[0].Rotation = new Vector3(0, Mathf.Sin((float)age * 3f) * 0.3f * k, 0);
                    s.Parts[1].Rotation = new Vector3(Mathf.Min(1f, k * 2.5f) * 1.9f, 0, 0);
                    break;
                }
                float pop = armed ? 0.5f + 0.5f * Mathf.Sin((float)age * 4f + s.Phase) : 0f;
                if (s.Parts.Length > 0) { s.Parts[0].Position = new Vector3(0, 0.7f, 0); s.Parts[0].Scale = new Vector3(1, Mathf.Max(0.05f, 0.25f + pop * 0.75f), 1); s.Parts[0].Rotation = new Vector3(0, Mathf.Sin((float)age * 3f) * 0.3f, 0); }
                break;
            }
            default: n.Position = pos; break;
        }
    }

    /// <summary>The thrown snowball's trail: a short, dense streak of snow dust (two puffs between this frame's and the last frame's position every
    /// 25 ms, gone in 0.3 s, so about 4 m behind a 38 m/s ball) that shows the throw's line from the broadcast cameras; about a dozen live puffs a ball.</summary>
    private void SnowTrail(Slot s, Vector3 pos, Vector3 delta, double age)
    {
        if (s.TrailAt > age - 0.025 || delta.LengthSquared() > 25f) return;   // (a jump of > 5 m is a re-match, not a flight)
        s.TrailAt = age;
        for (int i = 0; i < 2; i++)
        {
            var at = pos - delta * (0.25f + 0.5f * i);
            _fx.Emit(MgParticles.Shape.Puff, at, new Vector3(Rng.RandfRange(-0.25f, 0.25f), Rng.RandfRange(0.05f, 0.35f), Rng.RandfRange(-0.25f, 0.25f)),
                new Color("F4F8FF"), 0.3f, 0.36f, 0.62f, -0.2f, 2.5f, 0, 0.75f);
        }
    }

    private void Trail(Slot s, Vector3 pos, double age, Color c, double gap, float size)
    {
        if (s.TrailAt > age - gap) return;
        s.TrailAt = age;
        _fx.Emit(MgParticles.Shape.Puff, pos, new Vector3(Rng.RandfRange(-0.2f, 0.2f), Rng.RandfRange(0.1f, 0.5f), Rng.RandfRange(-0.2f, 0.2f)), c, 0.5f, size * 0.6f, size * 1.2f, -0.2f, 2f, 0, 0.55f);
    }
}
