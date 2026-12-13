using System;
using System.Collections.Generic;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Builds one single-surface ArrayMesh out of coloured primitives (vertex colours, linear), so a whole prop is one
/// draw call with the shared mg_toon material. All shapes are generated in code (no imported models).
/// </summary>
public sealed class MgMesh
{
    private readonly List<Vector3> _v = new(), _n = new();
    private readonly List<Color> _c = new();
    private readonly List<Vector2> _uv = new();

    /// <summary>Surface layer for the rally world shader: when &gt; 0 every vertex added from now on gets UV.x = this (1-based texture-array layer, 0 = untextured).</summary>
    public int Surf;
    private Vector2 U(Vector2 uv) => Surf > 0 ? new Vector2(9f + Surf, 0) : uv;
    private readonly List<int> _i = new();

    public int VertexCount => _v.Count;

    /// <summary>Appends surface 0 of <paramref name="mesh"/> transformed by <paramref name="t"/> in colour <paramref name="col"/> (sRGB).</summary>
    // primitive meshes are pulled out of the engine once per parameter set; scenes place thousands of them
    private sealed record Prim(Vector3[] V, Vector3[] N, Vector2[]? Uv, int[]? I);
    private static readonly Dictionary<string, Prim> PrimCache = new();

    private static Prim Extract(Mesh mesh)
    {
        var arr = mesh.SurfaceGetArrays(0);
        var uvv = arr[(int)Mesh.ArrayType.TexUV];
        var idv = arr[(int)Mesh.ArrayType.Index];
        return new Prim(arr[(int)Mesh.ArrayType.Vertex].AsVector3Array(), arr[(int)Mesh.ArrayType.Normal].AsVector3Array(),
            uvv.VariantType == Variant.Type.PackedVector2Array ? uvv.AsVector2Array() : null,
            idv.VariantType == Variant.Type.PackedInt32Array ? idv.AsInt32Array() : null);
    }

    public MgMesh Add(Mesh mesh, Transform3D t, Color col) => AddPrim(Extract(mesh), t, col);

    private MgMesh AddKeyed(string key, Func<Mesh> make, Transform3D t, Color col)
    {
        if (!PrimCache.TryGetValue(key, out var p)) PrimCache[key] = p = Extract(make());
        return AddPrim(p, t, col);
    }

    private MgMesh AddPrim(Prim p, Transform3D t, Color col)
    {
        var verts = p.V; var norms = p.N; var uvs = p.Uv; var idx = p.I;
        int start = _v.Count;
        var nb = t.Basis.Inverse().Transposed();
        var lc = col.SrgbToLinear();
        for (int k = 0; k < verts.Length; k++)
        {
            _v.Add(t * verts[k]);
            _n.Add((nb * norms[k]).Normalized());
            _c.Add(lc);
            _uv.Add(U(uvs is not null && k < uvs.Length ? uvs[k] : Vector2.Zero));
        }
        if (idx is not null) foreach (int k in idx) _i.Add(start + k);
        else for (int k = 0; k < verts.Length; k++) _i.Add(start + k);
        return this;
    }

    public MgMesh Add(Mesh mesh, Vector3 pos, Color col) => Add(mesh, new Transform3D(Basis.Identity, pos), col);

    public MgMesh Box(Vector3 size, Vector3 pos, Color col, Vector3? rotDeg = null) =>
        AddKeyed($"b{size.X}|{size.Y}|{size.Z}", () => new BoxMesh { Size = size }, Xf(pos, rotDeg), col);

    public MgMesh Cyl(float rTop, float rBottom, float height, Vector3 pos, Color col, int segs = 20, Vector3? rotDeg = null, bool caps = true) =>
        AddKeyed($"c{rTop}|{rBottom}|{height}|{segs}|{caps}", () => new CylinderMesh { TopRadius = rTop, BottomRadius = rBottom, Height = height, RadialSegments = segs, Rings = 1, CapTop = caps, CapBottom = caps }, Xf(pos, rotDeg), col);

    public MgMesh Sphere(float r, Vector3 pos, Color col, Vector3? scale = null, int segs = 16) =>
        AddKeyed($"s{r}|{segs}", () => new SphereMesh { Radius = r, Height = r * 2, RadialSegments = segs, Rings = Math.Max(4, segs / 2) },
            new Transform3D(Basis.FromScale(scale ?? Vector3.One), pos), col);

    public MgMesh Torus(float inner, float outer, Vector3 pos, Color col, Vector3? rotDeg = null, int rings = 28, int segs = 10) =>
        Add(new TorusMesh { InnerRadius = inner, OuterRadius = outer, Rings = rings, RingSegments = segs }, Xf(pos, rotDeg), col);

    public MgMesh Capsule(float r, float height, Vector3 pos, Color col, Vector3? rotDeg = null) =>
        Add(new CapsuleMesh { Radius = r, Height = height, RadialSegments = 12, Rings = 4 }, Xf(pos, rotDeg), col);

    /// <summary>Surface of revolution about Y from a profile of (radius, y) points (bottom → top), smooth normals.</summary>
    public MgMesh Lathe(Vector2[] profile, Vector3 pos, Color col, int segs = 28, Color[]? colors = null, bool flip = false)
    {
        int start = _v.Count;
        int rows = profile.Length;
        for (int r = 0; r < rows; r++)
        {
            Vector2 prev = profile[Math.Max(0, r - 1)], next = profile[Math.Min(rows - 1, r + 1)];
            Vector2 tan = (next - prev).Normalized();
            Vector2 n2 = new(tan.Y, -tan.X);   // outward for a profile going up, downward for one going outward
            if (flip) n2 = -n2;
            var lc = (colors is not null ? colors[r] : col).SrgbToLinear();
            for (int s = 0; s <= segs; s++)
            {
                float a = Mathf.Tau * s / segs;
                float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                _v.Add(pos + new Vector3(profile[r].X * ca, profile[r].Y, profile[r].X * sa));
                _n.Add(new Vector3(n2.X * ca, n2.Y, n2.X * sa).Normalized());
                _c.Add(lc);
                _uv.Add(U(new Vector2(s / (float)segs, r / (float)(rows - 1))));
            }
        }
        for (int r = 0; r < rows - 1; r++)
            for (int s = 0; s < segs; s++)
            {
                int a = start + r * (segs + 1) + s, b = a + 1, c = a + segs + 1, d = c + 1;
                if (flip) { _i.Add(a); _i.Add(c); _i.Add(b); _i.Add(b); _i.Add(c); _i.Add(d); }
                else { _i.Add(a); _i.Add(b); _i.Add(c); _i.Add(b); _i.Add(d); _i.Add(c); }
            }
        return this;
    }

    /// <summary>Raw triangle (flat normal, counter-clockwise seen from the front... Godot front = clockwise, handled here).</summary>
    public MgMesh Tri(Vector3 a, Vector3 b, Vector3 c, Color col, bool doubleSided = false, Vector3? facing = null)
    {
        if (facing is { } fc && (b - a).Cross(c - a).Dot(fc) < 0) (b, c) = (c, b);
        var n = (b - a).Cross(c - a).Normalized();
        var lc = col.SrgbToLinear();
        int s = _v.Count;
        _v.Add(a); _v.Add(b); _v.Add(c);
        for (int k = 0; k < 3; k++) { _n.Add(n); _c.Add(lc); _uv.Add(U(Vector2.Zero)); }
        _i.Add(s); _i.Add(s + 2); _i.Add(s + 1);
        if (doubleSided)
        {
            s = _v.Count;
            _v.Add(a); _v.Add(b); _v.Add(c);
            for (int k = 0; k < 3; k++) { _n.Add(-n); _c.Add(lc); _uv.Add(U(Vector2.Zero)); }
            _i.Add(s); _i.Add(s + 1); _i.Add(s + 2);
        }
        return this;
    }

    /// <summary>Raw triangle with a colour per corner (sRGB) and a shared normal <paramref name="nrm"/>; wound to face <paramref name="nrm"/>.</summary>
    public MgMesh TriC(Vector3 a, Vector3 b, Vector3 c, Color ca, Color cb, Color cc, Vector3 nrm)
    {
        var fn = (b - a).Cross(c - a);
        if (fn.LengthSquared() < 1e-10f) return this;
        if (fn.Dot(nrm) < 0) { (b, c) = (c, b); (cb, cc) = (cc, cb); }
        int s = _v.Count;
        _v.Add(a); _v.Add(b); _v.Add(c);
        _c.Add(ca.SrgbToLinear()); _c.Add(cb.SrgbToLinear()); _c.Add(cc.SrgbToLinear());
        for (int k = 0; k < 3; k++) { _n.Add(nrm); _uv.Add(U(Vector2.Zero)); }
        _i.Add(s); _i.Add(s + 2); _i.Add(s + 1);
        return this;
    }

    public MgMesh Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col, bool doubleSided = false, Vector3? facing = null) =>
        Tri(a, b, c, col, doubleSided, facing).Tri(a, c, d, col, doubleSided, facing);

    /// <summary>Extruded n-point star in the XY plane (thickness along Z).</summary>
    public MgMesh Star(float outer, float inner, float thick, Vector3 pos, Color col, int points = 5, Vector3? rotDeg = null)
    {
        var t = Xf(pos, rotDeg);
        int n = points * 2;
        var ring = new Vector3[n];
        for (int k = 0; k < n; k++)
        {
            float a = Mathf.Tau * k / n + Mathf.Pi / 2;
            float r = k % 2 == 0 ? outer : inner;
            ring[k] = new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0);
        }
        Vector3 f = new(0, 0, thick / 2), bk = new(0, 0, -thick / 2);
        for (int k = 0; k < n; k++)
        {
            Vector3 p0 = ring[k], p1 = ring[(k + 1) % n];
            Tri(t * (f * 2.2f), t * (p0 + f * 0.4f), t * (p1 + f * 0.4f), col, false, t.Basis * Vector3.Back);
            Tri(t * (bk * 2.2f), t * (p1 + bk * 0.4f), t * (p0 + bk * 0.4f), col, false, t.Basis * Vector3.Forward);
            Quad(t * (p0 + f * 0.4f), t * (p0 + bk * 0.4f), t * (p1 + bk * 0.4f), t * (p1 + f * 0.4f), col, false, t.Basis * ((p0 + p1) * 0.5f));
        }
        return this;
    }

    /// <summary>Annular wedge (ring segment) in the XZ plane with thickness, top at y = 0.</summary>
    public MgMesh Wedge(float r0, float r1, float a0, float a1, float thick, Color col, int steps = 6)
    {
        for (int s = 0; s < steps; s++)
        {
            float u0 = Mathf.Lerp(a0, a1, s / (float)steps), u1 = Mathf.Lerp(a0, a1, (s + 1) / (float)steps);
            Vector3 P(float r, float a, float y) => new(Mathf.Cos(a) * r, y, -Mathf.Sin(a) * r);
            Quad(P(r0, u0, 0), P(r0, u1, 0), P(r1, u1, 0), P(r1, u0, 0), col, false, Vector3.Up);                       // top
            Quad(P(r0, u1, -thick), P(r0, u0, -thick), P(r1, u0, -thick), P(r1, u1, -thick), col, false, Vector3.Down);   // bottom
            Quad(P(r1, u0, 0), P(r1, u1, 0), P(r1, u1, -thick), P(r1, u0, -thick), col, false, P(1, (u0 + u1) / 2, 0));             // outer
            Quad(P(r0, u1, 0), P(r0, u0, 0), P(r0, u0, -thick), P(r0, u1, -thick), col, false, -P(1, (u0 + u1) / 2, 0));             // inner
        }
        {
            Vector3 P(float r, float a, float y) => new(Mathf.Cos(a) * r, y, -Mathf.Sin(a) * r);
            Quad(P(r0, a0, 0), P(r1, a0, 0), P(r1, a0, -thick), P(r0, a0, -thick), col, false, P(1, a0 - Mathf.Pi / 2, 0));
            Quad(P(r1, a1, 0), P(r0, a1, 0), P(r0, a1, -thick), P(r1, a1, -thick), col, false, P(1, a1 + Mathf.Pi / 2, 0));
        }
        return this;
    }

    public ArrayMesh Build()
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = _v.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = _n.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = _c.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = _uv.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = _i.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    public MeshInstance3D Instance(Material mat, string name = "Prop") => new()
    {
        Name = name,
        Mesh = Build(),
        MaterialOverride = mat,
        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
    };

    private static Transform3D Xf(Vector3 pos, Vector3? rotDeg)
    {
        var b = Basis.Identity;
        if (rotDeg is { } r) b = Basis.FromEuler(new Vector3(Mathf.DegToRad(r.X), Mathf.DegToRad(r.Y), Mathf.DegToRad(r.Z)));
        return new Transform3D(b, pos);
    }

    // ---- ready-made props ----

    /// <summary>A chunky toy pine tree (stacked cones with snow caps, trunk), base at y = 0, about <paramref name="h"/> tall.</summary>
    public MgMesh Pine(Vector3 pos, float h, float r, Color? green = null, bool snow = true)
    {
        var g = green ?? Mg.Pine;
        Cyl(r * 0.16f, r * 0.2f, h * 0.2f, pos + new Vector3(0, h * 0.1f, 0), Mg.WoodDark, 8);
        for (int k = 0; k < 3; k++)
        {
            float y = h * (0.18f + k * 0.24f), rr = r * (1f - k * 0.26f), hh = h * 0.42f;
            Cyl(0.02f, rr, hh, pos + new Vector3(0, y + hh / 2, 0), k % 2 == 0 ? g : g.Lightened(0.08f), 12);
            if (snow) Cyl(0.02f, rr * 0.5f, hh * 0.5f, pos + new Vector3(0, y + hh * 0.76f, 0), Mg.Frost, 12);
        }
        return this;
    }

    /// <summary>A candy cane (red/white striped hook), base at y = 0.</summary>
    public MgMesh CandyCane(Vector3 pos, float h, float r, float yawDeg = 0)
    {
        int n = 7;
        var rot = new Vector3(0, yawDeg, 0);
        var basis = Basis.FromEuler(new Vector3(0, Mathf.DegToRad(yawDeg), 0));
        for (int k = 0; k < n; k++)
            Cyl(r, r, h / n * 1.02f, pos + new Vector3(0, h / n * (k + 0.5f), 0), k % 2 == 0 ? Mg.Red : Mg.Snow, 10);
        float hr = r * 2.6f;
        for (int k = 0; k < 6; k++)
        {
            float a = Mathf.Pi * (k + 0.5f) / 6f;
            Vector3 local = new(hr - Mathf.Cos(a) * hr, h + Mathf.Sin(a) * hr, 0);
            Sphere(r * 1.05f, pos + basis * local, k % 2 == 0 ? Mg.Snow : Mg.Red, null, 10);
        }
        _ = rot;
        return this;
    }

    /// <summary>A wrapped gift box with ribbon, base at y = 0.</summary>
    public MgMesh Gift(Vector3 pos, Vector3 size, Color box, Color ribbon, float yawDeg = 0)
    {
        var rot = new Vector3(0, yawDeg, 0);
        var c = pos + new Vector3(0, size.Y / 2, 0);
        Box(size, c, box, rot);
        Box(new Vector3(size.X * 1.02f, size.Y * 1.02f, size.Z * 0.2f), c, ribbon, rot);
        Box(new Vector3(size.X * 0.2f, size.Y * 1.02f, size.Z * 1.02f), c, ribbon, rot);
        Sphere(size.X * 0.16f, pos + new Vector3(-size.X * 0.12f, size.Y * 1.08f, 0), ribbon, new Vector3(1, 0.7f, 0.6f), 8);
        Sphere(size.X * 0.16f, pos + new Vector3(size.X * 0.12f, size.Y * 1.08f, 0), ribbon, new Vector3(1, 0.7f, 0.6f), 8);
        return this;
    }
}
