using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq;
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
    private readonly List<int> _i = new();

    public int VertexCount => _v.Count;

    /// <summary>Appends surface 0 of <paramref name="mesh"/> transformed by <paramref name="t"/> in colour <paramref name="col"/> (sRGB).</summary>
    public MgMesh Add(Mesh mesh, Transform3D t, Color col)
    {
        var arr = mesh.SurfaceGetArrays(0);
        var verts = arr[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var norms = arr[(int)Mesh.ArrayType.Normal].AsVector3Array();
        var uvs = arr[(int)Mesh.ArrayType.TexUV].VariantType == Variant.Type.PackedVector2Array ? arr[(int)Mesh.ArrayType.TexUV].AsVector2Array() : null;
        var idx = arr[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.PackedInt32Array ? arr[(int)Mesh.ArrayType.Index].AsInt32Array() : null;
        int start = _v.Count;
        var nb = t.Basis.Inverse().Transposed();
        var lc = col.SrgbToLinear();
        for (int k = 0; k < verts.Length; k++)
        {
            _v.Add(t * verts[k]);
            _n.Add((nb * norms[k]).Normalized());
            _c.Add(lc);
            _uv.Add(uvs is not null && k < uvs.Length ? uvs[k] : Vector2.Zero);
        }
        if (idx is not null) foreach (int k in idx) _i.Add(start + k);
        else for (int k = 0; k < verts.Length; k++) _i.Add(start + k);
        return this;
    }

    public MgMesh Add(Mesh mesh, Vector3 pos, Color col) => Add(mesh, new Transform3D(Basis.Identity, pos), col);

    private sealed record Prim(Vector3[] V, Vector3[] N, Vector2[] Uv, int[] I);
    private static readonly Dictionary<string, Prim> PrimCache = new();

    /// <summary>Like <see cref="Add(Mesh, Transform3D, Color)"/> for a unit primitive that is generated once per key and then only transformed (props with hundreds of boxes build in milliseconds).</summary>
    private MgMesh AddUnit(string key, Func<Mesh> make, Transform3D t, Color col)
    {
        if (!PrimCache.TryGetValue(key, out var p))
        {
            var mesh = make();
            var arr = mesh.SurfaceGetArrays(0);
            var uvs = arr[(int)Mesh.ArrayType.TexUV].VariantType == Variant.Type.PackedVector2Array ? arr[(int)Mesh.ArrayType.TexUV].AsVector2Array() : null;
            var verts = arr[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var idx = arr[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.PackedInt32Array ? arr[(int)Mesh.ArrayType.Index].AsInt32Array() : Enumerable.Range(0, verts.Length).ToArray();
            p = new Prim(verts, arr[(int)Mesh.ArrayType.Normal].AsVector3Array(), uvs ?? new Vector2[verts.Length], idx);
            PrimCache[key] = p;
        }
        int start = _v.Count;
        var nb = t.Basis.Inverse().Transposed();
        var lc = col.SrgbToLinear();
        for (int k = 0; k < p.V.Length; k++)
        {
            _v.Add(t * p.V[k]);
            _n.Add((nb * p.N[k]).Normalized());
            _c.Add(lc);
            _uv.Add(p.Uv[k]);
        }
        foreach (int k in p.I) _i.Add(start + k);
        return this;
    }

    public MgMesh Box(Vector3 size, Vector3 pos, Color col, Vector3? rotDeg = null)
    {
        var x = Xf(pos, rotDeg);
        return AddUnit("box", () => new BoxMesh { Size = Vector3.One }, new Transform3D(x.Basis * Basis.FromScale(size), x.Origin), col);
    }

    public MgMesh Cyl(float rTop, float rBottom, float height, Vector3 pos, Color col, int segs = 20, Vector3? rotDeg = null, bool caps = true)
    {
        var x = Xf(pos, rotDeg);
        float big = MathF.Max(rTop, rBottom);
        if (big < 1e-5f) return this;
        // unit cylinder (height 1, the larger radius 1, the other as a quantised ratio), scaled: same surface, generated once
        float kt = MathF.Round(rTop / big * 50f) / 50f, kb = MathF.Round(rBottom / big * 50f) / 50f;
        return AddUnit($"cyl{segs}|{kt}|{kb}|{caps}", () => new CylinderMesh { TopRadius = kt, BottomRadius = kb, Height = 1f, RadialSegments = segs, Rings = 1, CapTop = caps, CapBottom = caps },
            new Transform3D(x.Basis * Basis.FromScale(new Vector3(big, height, big)), x.Origin), col);
    }

    public MgMesh Sphere(float r, Vector3 pos, Color col, Vector3? scale = null, int segs = 16) =>
        AddUnit($"sph{segs}", () => new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = segs, Rings = Math.Max(4, segs / 2) },
            new Transform3D(Basis.FromScale((scale ?? Vector3.One) * r), pos), col);

    public MgMesh Torus(float inner, float outer, Vector3 pos, Color col, Vector3? rotDeg = null, int rings = 28, int segs = 10)
    {
        float ki = MathF.Round(inner / MathF.Max(outer, 1e-5f) * 200f) / 200f;
        var x = Xf(pos, rotDeg);
        return AddUnit($"tor{rings}|{segs}|{ki}", () => new TorusMesh { InnerRadius = ki, OuterRadius = 1f, Rings = rings, RingSegments = segs },
            new Transform3D(x.Basis * Basis.FromScale(Vector3.One * outer), x.Origin), col);
    }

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
                _uv.Add(new Vector2(s / (float)segs, r / (float)(rows - 1)));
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
        for (int k = 0; k < 3; k++) { _n.Add(n); _c.Add(lc); _uv.Add(Vector2.Zero); }
        _i.Add(s); _i.Add(s + 2); _i.Add(s + 1);
        if (doubleSided)
        {
            s = _v.Count;
            _v.Add(a); _v.Add(b); _v.Add(c);
            for (int k = 0; k < 3; k++) { _n.Add(-n); _c.Add(lc); _uv.Add(Vector2.Zero); }
            _i.Add(s); _i.Add(s + 1); _i.Add(s + 2);
        }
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
