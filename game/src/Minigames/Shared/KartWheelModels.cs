using System;
using System.Collections.Generic;
using Godot;

namespace PartyElephant.Game.Minigames.Shared;

/// <summary>One wheel of a car model. <see cref="Tyre"/> (tyre, rim and hub with their own materials) and <see cref="Outline"/> are in the wheel's own space:
/// origin on the hub, the axle along X, in the kart's orientation (forward is -Z). Put them under a node at <see cref="Hub"/>; spin the mesh about X
/// (a roll of <c>-distance/Radius</c> turns it forward) and yaw the parent about Y for the front wheels.</summary>
public sealed class KartWheelPart
{
    public string Name = "";
    public bool Front, Left;
    public Vector3 Hub;
    public float Radius = 0.3f, Width = 0.2f;
    /// <summary>How far the tyre reaches from its hub along the axle (<see cref="KartFit.SideReach"/>).</summary>
    public float Side = 0.1f;
    public Mesh Tyre = null!;
    public Mesh? Outline;
}

/// <summary>
/// A car for the TV in two levels of detail. Near: <see cref="Body"/> WITHOUT wheels plus the four <see cref="Wheels"/>, each a mesh with one surface per
/// texture set of the shared CC0 library (albedo, normal and ORM maps as exported from Blender; the SLOT_BODY paint takes the player's slot colour and
/// pattern over its paint map) and one flat surface for the untextured parts (chrome, lamps, lenses: per-vertex PBR values). Far: <see cref="Far"/>, the
/// <c>_lod</c> model with the wheels baked in, flattened to one vertex-colour surface (each textured part takes the mean colour of its texture): one draw.
/// The materials sit on the mesh surfaces (leave <c>MaterialOverride</c> null unless <see cref="NeedsOverride"/>); every kart shader shares the instance
/// uniforms <c>color, color2, pattern, flash, ghost, dull, glow</c>.
/// </summary>
public sealed class KartWheelModel
{
    public Mesh Body = null!;
    public Mesh Far = null!;
    public Mesh? Outline;
    public KartWheelPart[] Wheels = [];
    /// <summary>The flattened primitive / legacy model when the glb did not load (then <see cref="NeedsOverride"/> is true and Body = Far = its body).</summary>
    public RallyKartModel Baked = null!;
    /// <summary>True for the primitive fallback: its mesh has no surface materials, set the kart paint as MaterialOverride.</summary>
    public bool NeedsOverride;
    public bool Textured;
    public bool HasWheels => Wheels.Length == 4;
    public Vector3 Seat = new(0, 0.6f, 0.1f), Exhaust = new(0, 0.4f, 1.2f);
    public float HalfWidth = 0.8f, HalfLength = 1.25f;
    /// <summary>Mean wheel radius (0.3 when there are no wheels).</summary>
    public float Radius { get; internal set; } = 0.3f;
    /// <summary>Surfaces of the near body / far body (draw calls per kart, for the perf log).</summary>
    public int NearSurfaces, FarSurfaces, NearVertices, FarVertices;
}

/// <summary>
/// Loads <c>res://assets/minigames/rally/car_*.glb</c> (Blender, docs/RALLY_PROPS.md, <c>assets-src/rally/props_manifest.json</c>) the way Rally draws its cars:
/// image-textured materials merged per texture set (<c>textures/lib</c>, the material's own albedo colour in the vertex colour, its roughness / metallic factors in
/// UV2), SLOT_BODY marked for the slot tint, untextured materials flattened into per-vertex PBR values, the four wheels (nodes Wheel_FL/FR/RL/RR, origin on
/// the hub) split off so they spin and steer, the avatar seat at <c>DriverSeat</c> (else <c>Seat</c>), and the far level of detail from <c>car_*_lod.glb</c>.
/// A glb front is +Z, a kart's is -Z: when the Exhaust socket is on the -Z side the model turns half round. Same car order as <c>RallyCars.All</c>.
/// Shaders: <see cref="FlatShader"/> (vertex colours, UV = roughness / metallic, UV2 = emission / clear coat) and <see cref="TexShader"/> (texture sets).
/// </summary>
public static class KartWheelModels
{
    private static readonly string[] Files = ["car_dasher", "car_gingersnap", "car_snowplow", "car_comet_sled", "car_windup", "car_big_stocking"];
    private static readonly KartWheelModel?[] Cache = new KartWheelModel?[6];
    private const string Dir = "res://assets/minigames/rally/";
    public static string FlatShader = "pop_kart", TexShader = "pop_kart_tex";
    private static ShaderMaterial? _flat;
    private static readonly Dictionary<string, ShaderMaterial> TexMats = new();
    private static readonly Dictionary<string, Color> AvgCache = new();

    /// <summary>The material of the flat (vertex-colour) surfaces, shared by every car.</summary>
    public static ShaderMaterial FlatMaterial
    {
        get
        {
            if (_flat is not null && GodotObject.IsInstanceValid(_flat)) return _flat;
            _flat = Mg.Mat(FlatShader);
            _flat.SetShaderParameter("pbr_from_uv", true);
            return _flat;
        }
    }

    public static KartWheelModel Get(int car)
    {
        car = Math.Clamp(car, 0, Files.Length - 1);
        if (Cache[car] is { } m) return m;
        KartWheelModel? model = null;
        if (RallyKartModels.UseGlb)
        {
            try { model = Load(car); }
            catch (Exception e) { Log.Warn("kart", $"textured car {Files[car]} failed ({e.Message}); primitive kart"); }
        }
        if (model is null)
        {
            var baked = RallyKartModels.Get(car);
            model = new KartWheelModel
            {
                Body = baked.Body, Far = baked.Body, Outline = baked.Outline, Baked = baked, NeedsOverride = !baked.Textured, Seat = baked.Seat, Exhaust = baked.Exhaust,
                HalfWidth = baked.HalfWidth, HalfLength = baked.HalfLength, NearSurfaces = baked.Body.GetSurfaceCount(), FarSurfaces = baked.Body.GetSurfaceCount(),
            };
        }
        return Cache[car] = model;
    }

    // ------------------------------------------------------------------ loading

    private static Node3D? Instantiate(string stem)
    {
        string path = Dir + stem + ".glb";
        if (!ResourceLoader.Exists(path)) return null;
        var scene = ResourceLoader.Load<PackedScene>(path);
        return scene?.Instantiate<Node3D>();
    }

    private static KartWheelModel? Load(int car)
    {
        var root = Instantiate(Files[car]);
        if (root is null) return null;
        var near = new Group(false);
        var wheels = new Dictionary<string, WheelBuild>();
        Sockets so;
        try
        {
            var fix = FrontFix(root);
            so = new Sockets();
            Walk(root, fix, near, wheels, null, ref so);
        }
        finally { root.Free(); }
        if (wheels.Count != 4 || near.Count == 0) return null;

        // far: the _lod model (else the full one) flattened, wheels baked in
        var lodRoot = Instantiate(Files[car] + "_lod") ?? Instantiate(Files[car]);
        var far = new Group(true);
        if (lodRoot is not null)
        {
            try { var s2 = new Sockets(); Walk(lodRoot, FrontFix(lodRoot), far, null, null, ref s2); }
            finally { lodRoot.Free(); }
        }

        var parts = new List<KartWheelPart>();
        foreach (var key in new[] { "FL", "FR", "RL", "RR" })
        {
            if (!wheels.TryGetValue(key, out var w) || w.G.Count == 0) return null;
            var tyre = w.G.Build(out _);
            var aabb = tyre.GetAabb();
            parts.Add(new KartWheelPart
            {
                Name = key, Front = key[0] == 'F', Left = key[1] == 'L', Hub = w.Hub,
                Radius = Math.Max(aabb.Size.Y, aabb.Size.Z) / 2f, Width = aabb.Size.X, Side = KartFit.SideReach(aabb.Position.X, aabb.End.X), Tyre = tyre,
            });
        }
        var body = near.Build(out int nv);
        Mesh farMesh;
        int fv;
        if (far.Count > 0) farMesh = far.Build(out fv);
        else
        {
            // no far model: bake the near wheels into a copy of the near body is not worth it; use the near body (wheels drawn by the rig)
            farMesh = body; fv = nv;
        }
        float r = 0; foreach (var p in parts) r += p.Radius;
        var fa = farMesh.GetAabb();
        var m = new KartWheelModel
        {
            Body = body, Far = farMesh, Wheels = parts.ToArray(), Textured = near.TexCount > 0, Radius = r / 4f,
            Seat = so.Driver ?? so.Seat ?? new Vector3(0, 0.45f, 0.1f), Exhaust = so.Exhaust ?? new Vector3(0, 0.4f, fa.End.Z - 0.1f),
            HalfWidth = fa.Size.X / 2, HalfLength = fa.Size.Z / 2,
            NearSurfaces = body.GetSurfaceCount(), FarSurfaces = farMesh.GetSurfaceCount(), NearVertices = nv, FarVertices = fv,
        };
        m.Baked = new RallyKartModel { Body = farMesh, Seat = m.Seat, Exhaust = m.Exhaust, HalfWidth = m.HalfWidth, HalfLength = m.HalfLength, FromGlb = true };
        int wSurf = 0; foreach (var p in parts) wSurf += p.Tyre.GetSurfaceCount();
        Log.Info("kart", $"car {Files[car]}: near {nv} vertices in {m.NearSurfaces} surfaces + 4 wheels ({wSurf} surfaces), far {fv} vertices in {m.FarSurfaces}, seat {m.Seat}, radius {m.Radius:0.00}");
        return m;
    }

    private struct Sockets { public Vector3? Seat, Driver, Exhaust; }

    private static Transform3D FrontFix(Node root)
    {
        Vector3? exhaust = null;
        FindExhaust(root, Transform3D.Identity, ref exhaust);
        // the glb's front is +Z, ours is -Z (same rule as RallyKartModels): the exhaust is at the back
        return exhaust is { Z: < 0 } ? new Transform3D(new Basis(Vector3.Up, Mathf.Pi), Vector3.Zero) : Transform3D.Identity;
    }

    private static void FindExhaust(Node n, Transform3D parent, ref Vector3? exhaust)
    {
        var t = n is Node3D n3 ? parent * n3.Transform : parent;
        if (n.Name == "Exhaust" && n is Node3D) exhaust = t.Origin;
        foreach (var c in n.GetChildren()) FindExhaust(c, t, ref exhaust);
    }

    private sealed class WheelBuild { public Vector3 Hub; public Group G = new(false); }

    private static string? WheelKey(string name)
    {
        if (!name.StartsWith("Wheel_") || name.EndsWith("_Outline") || name.Length != 8) return null;
        string k = name.Substring(6);
        return k is "FL" or "FR" or "RL" or "RR" ? k : null;
    }

    private static void Walk(Node n, Transform3D parent, Group body, Dictionary<string, WheelBuild>? wheels, WheelBuild? inWheel, ref Sockets so)
    {
        var t = n is Node3D n3 ? parent * n3.Transform : parent;
        string nm = n.Name;
        if (n is Node3D && inWheel is null)
        {
            if (nm == "Seat") so.Seat = t.Origin;
            else if (nm == "DriverSeat") so.Driver = t.Origin;
            else if (nm == "Exhaust") so.Exhaust = t.Origin;
        }
        if (wheels is not null && inWheel is null && n is Node3D && WheelKey(nm) is { } key)
        {
            inWheel = new WheelBuild { Hub = t.Origin };
            wheels[key] = inWheel;
        }
        if (n is MeshInstance3D mi && mi.Mesh is { } mesh)
        {
            // wheel space: origin on the hub, kart orientation
            var tt = inWheel is not null ? new Transform3D(Basis.Identity, -inWheel.Hub) * t : t;
            var g = inWheel?.G ?? body;
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                var mat = mi.GetActiveMaterial(s) as BaseMaterial3D ?? mesh.SurfaceGetMaterial(s) as BaseMaterial3D;
                string mname = mat?.ResourceName ?? "";
                if (mname == "OUTLINE" || nm.EndsWith("_Outline")) continue;          // the realistic cars have no ink outline
                g.Add(mesh.SurfaceGetArrays(s), tt, mat, mname == "SLOT_BODY");
            }
        }
        foreach (var c in n.GetChildren()) Walk(c, t, body, wheels, inWheel, ref so);
    }

    // ------------------------------------------------------------------ materials

    private sealed class TexSet { public string Key = ""; public Texture2D? Albedo, Normal, Orm; public Vector2 Scale = Vector2.One, Offset = Vector2.Zero; }

    private static ShaderMaterial TexMaterial(TexSet set)
    {
        if (TexMats.TryGetValue(set.Key, out var m) && GodotObject.IsInstanceValid(m)) return m;
        m = Mg.Mat(TexShader);
        if (set.Albedo is not null) m.SetShaderParameter("albedo_tex", set.Albedo);
        if (set.Normal is not null) { m.SetShaderParameter("normal_tex", set.Normal); m.SetShaderParameter("has_normal", true); }
        if (set.Orm is not null) { m.SetShaderParameter("orm_tex", set.Orm); m.SetShaderParameter("has_orm", true); }
        m.SetShaderParameter("has_albedo", set.Albedo is not null);
        return TexMats[set.Key] = m;
    }

    /// <summary>Mean colour (linear) of a texture, by halving its image down to one pixel; cached per resource path.</summary>
    private static Color TexAverage(Texture2D? t)
    {
        if (t is null) return Colors.White;
        string key = t.ResourcePath;
        if (key.Length > 0 && AvgCache.TryGetValue(key, out var c)) return c;
        c = new Color(0.6f, 0.6f, 0.6f);
        try
        {
            var img = t.GetImage();
            if (img is not null)
            {
                if (img.IsCompressed()) img.Decompress();
                if (img.HasMipmaps()) img.ClearMipmaps();
                if (img.GetFormat() != Image.Format.Rgba8) img.Convert(Image.Format.Rgba8);
                while (img.GetWidth() > 1 || img.GetHeight() > 1) img.ShrinkX2();
                c = img.GetPixel(0, 0).SrgbToLinear();
            }
        }
        catch (Exception) { }
        if (key.Length > 0) AvgCache[key] = c;
        return c;
    }

    /// <summary>Per-vertex PBR values of an untextured material (same rules as RallyGlb): linear albedo, roughness, metallic, emission, clear coat.</summary>
    private static void Describe(BaseMaterial3D? mat, out Color col, out float rough, out float metal, out float emit, out float coat)
    {
        if (mat is null) { col = new Color(0.7f, 0.7f, 0.75f, 1); rough = 0.6f; metal = 0; emit = 0; coat = 0; return; }
        var a = mat.AlbedoColor;
        col = new Color(a.SrgbToLinear(), a.A);
        rough = mat.Roughness; metal = mat.Metallic; emit = 0;
        if (mat.EmissionEnabled)
        {
            var em = mat.Emission;
            float lum = em.R * 0.3f + em.G * 0.59f + em.B * 0.11f;
            if (lum > 0.02f)
            {
                var el = em.SrgbToLinear();
                col = new Color(Math.Max(col.R * 0.25f, el.R), Math.Max(col.G * 0.25f, el.G), Math.Max(col.B * 0.25f, el.B), col.A);
                emit = Math.Clamp(mat.EmissionEnergyMultiplier, 0.6f, 4f);
            }
        }
        coat = mat.ClearcoatEnabled ? Math.Clamp(mat.Clearcoat, 0, 1) : 0;
        bool blend = mat.Transparency != BaseMaterial3D.TransparencyEnum.Disabled && a.A < 0.97f;
        // glass and lenses on a kart stay opaque: dark, glossy, a little metallic (no sorting for 36 karts)
        if (blend) { col = new Color(col.R * 0.5f, col.G * 0.55f, col.B * 0.6f); rough = 0.05f; metal = 0.2f; }
    }

    // ------------------------------------------------------------------ mesh building

    /// <summary>The surfaces of one mesh being built: one flat vertex-colour part and one part per texture set (none when <c>flatOnly</c>).</summary>
    private sealed class Group
    {
        private readonly bool _flatOnly;
        public readonly Part Flat = new(false);
        private readonly Dictionary<string, (TexSet Set, Part P)> _tex = new();
        public Group(bool flatOnly) { _flatOnly = flatOnly; }
        public int Count { get { int n = Flat.Count; foreach (var v in _tex.Values) n += v.P.Count; return n; } }
        public int TexCount => _tex.Count;

        public void Add(Godot.Collections.Array arr, Transform3D t, BaseMaterial3D? mat, bool slot)
        {
            bool texd = mat is not null && (mat.AlbedoTexture is not null || mat.NormalTexture is not null) && mat.Transparency == BaseMaterial3D.TransparencyEnum.Disabled
                        && !(mat.EmissionEnabled && mat.Emission.Luminance > 0.05f);
            if (texd && !_flatOnly)
            {
                var orm = (mat!.RoughnessTexture ?? mat.MetallicTexture ?? mat.AOTexture) as Texture2D;
                var sc = new Vector2(mat.Uv1Scale.X, mat.Uv1Scale.Y); var of = new Vector2(mat.Uv1Offset.X, mat.Uv1Offset.Y);
                string key = $"{mat.AlbedoTexture?.ResourcePath}|{mat.NormalTexture?.ResourcePath}|{orm?.ResourcePath}|{sc.X:0.###},{sc.Y:0.###},{of.X:0.###},{of.Y:0.###}";
                if (!_tex.TryGetValue(key, out var e))
                    _tex[key] = e = (new TexSet { Key = key, Albedo = mat.AlbedoTexture, Normal = mat.NormalTexture, Orm = orm, Scale = sc, Offset = of }, new Part(true));
                var lin = mat.AlbedoColor.SrgbToLinear();
                e.P.Add(arr, t, new Color(lin.R, lin.G, lin.B, slot ? 1f : 0f), e.Set.Scale, e.Set.Offset, new Vector2(mat.Roughness, mat.Metallic));
                return;
            }
            if (texd)
            {
                // far LOD: no maps; the albedo colour times the mean of its texture
                var lin = mat!.AlbedoColor.SrgbToLinear(); var avg = TexAverage(mat.AlbedoTexture);
                var fc = slot ? new Color(1, 1, 1, 1) : new Color(lin.R * avg.R, lin.G * avg.G, lin.B * avg.B, 0f);
                bool roughTex = mat.RoughnessTexture is not null;
                float rr = roughTex ? Math.Clamp(mat.Roughness * 0.7f, 0.2f, 1f) : mat.Roughness;
                Flat.AddConst(arr, t, fc, new Vector2(rr, Math.Clamp(mat.Metallic * 0.6f, 0f, 1f)), new Vector2(0, slot ? 0.7f : 0f));
                return;
            }
            Describe(mat, out var col, out float rough, out float metal, out float emit, out float coat);
            col = slot ? new Color(1, 1, 1, 1) : new Color(col.R, col.G, col.B, 0f);
            Flat.AddConst(arr, t, col, new Vector2(rough, metal), new Vector2(emit, slot ? Math.Max(coat, 0.7f) : coat));
        }

        public ArrayMesh Build(out int vertices)
        {
            var mesh = new ArrayMesh();
            vertices = 0;
            if (Flat.AddTo(mesh)) { mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, FlatMaterial); vertices += Flat.Count; }
            foreach (var (set, p) in _tex.Values)
                if (p.AddTo(mesh)) { mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, TexMaterial(set)); vertices += p.Count; }
            return mesh;
        }
    }

    /// <summary>Geometry of one surface baked into kart (or wheel) space; textured parts keep UVs and tangents.</summary>
    private sealed class Part
    {
        private readonly bool _textured;
        private readonly List<Vector3> _v = new(), _n = new();
        private readonly List<Color> _c = new();
        private readonly List<Vector2> _uv = new(), _uv2 = new();
        private readonly List<float> _tan = new();
        private readonly List<int> _i = new();
        private bool _hasTan = true;
        public int Count => _v.Count;
        public Part(bool textured) { _textured = textured; }

        private int Begin(Godot.Collections.Array arr, Transform3D t, out Vector3[] verts)
        {
            verts = arr[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var norms = arr[(int)Mesh.ArrayType.Normal].VariantType == Variant.Type.PackedVector3Array ? arr[(int)Mesh.ArrayType.Normal].AsVector3Array() : null;
            var idx = arr[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.PackedInt32Array ? arr[(int)Mesh.ArrayType.Index].AsInt32Array() : null;
            int start = _v.Count;
            var nb = t.Basis.Inverse().Transposed();
            for (int k = 0; k < verts.Length; k++)
            {
                _v.Add(t * verts[k]);
                _n.Add(norms is not null && k < norms.Length ? (nb * norms[k]).Normalized() : Vector3.Up);
            }
            if (idx is not null) foreach (int k in idx) _i.Add(start + k);
            else for (int k = 0; k < verts.Length; k++) _i.Add(start + k);
            return start;
        }

        /// <summary>Flat part: constant UV (roughness, metallic) and UV2 (emission, clear coat).</summary>
        public void AddConst(Godot.Collections.Array arr, Transform3D t, Color col, Vector2 uv, Vector2 uv2)
        {
            Begin(arr, t, out var verts);
            for (int k = 0; k < verts.Length; k++) { _c.Add(col); _uv.Add(uv); _uv2.Add(uv2); }
        }

        /// <summary>Textured part: the mesh's UVs through the material's scale / offset, UV2 = (roughness, metallic) factors, tangents rotated along.</summary>
        public void Add(Godot.Collections.Array arr, Transform3D t, Color tint, Vector2 scale, Vector2 offset, Vector2 factors)
        {
            Begin(arr, t, out var verts);
            var uvs = arr[(int)Mesh.ArrayType.TexUV].VariantType == Variant.Type.PackedVector2Array ? arr[(int)Mesh.ArrayType.TexUV].AsVector2Array() : null;
            var tans = arr[(int)Mesh.ArrayType.Tangent].VariantType == Variant.Type.PackedFloat32Array ? arr[(int)Mesh.ArrayType.Tangent].AsFloat32Array() : null;
            bool tanOk = tans is not null && tans.Length == verts.Length * 4;
            if (!tanOk) _hasTan = false;
            for (int k = 0; k < verts.Length; k++)
            {
                var u = uvs is not null && k < uvs.Length ? uvs[k] : Vector2.Zero;
                _uv.Add(new Vector2(u.X * scale.X + offset.X, u.Y * scale.Y + offset.Y));
                _uv2.Add(factors);
                _c.Add(tint);
                if (tanOk)
                {
                    var tt = (t.Basis * new Vector3(tans![k * 4], tans[k * 4 + 1], tans[k * 4 + 2])).Normalized();
                    _tan.Add(tt.X); _tan.Add(tt.Y); _tan.Add(tt.Z); _tan.Add(tans[k * 4 + 3]);
                }
                else { _tan.Add(1); _tan.Add(0); _tan.Add(0); _tan.Add(1); }
            }
        }

        public bool AddTo(ArrayMesh mesh)
        {
            if (_v.Count == 0) return false;
            var a = new Godot.Collections.Array();
            a.Resize((int)Mesh.ArrayType.Max);
            a[(int)Mesh.ArrayType.Vertex] = _v.ToArray();
            a[(int)Mesh.ArrayType.Normal] = _n.ToArray();
            a[(int)Mesh.ArrayType.Color] = _c.ToArray();
            a[(int)Mesh.ArrayType.TexUV] = _uv.ToArray();
            a[(int)Mesh.ArrayType.TexUV2] = _uv2.ToArray();
            if (_textured && _hasTan) a[(int)Mesh.ArrayType.Tangent] = _tan.ToArray();
            a[(int)Mesh.ArrayType.Index] = _i.ToArray();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, a);
            return true;
        }
    }
}
