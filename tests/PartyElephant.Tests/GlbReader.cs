using System.Numerics;
using System.Text.Json;

namespace PartyElephant.Tests;

/// <summary>A minimal glTF binary reader for the art checks: every mesh node's triangles in the file's root space (glTF: Y up, metres),
/// plus the empties (sockets). No Godot: the tests read the same files the TV imports.</summary>
public sealed class GlbReader
{
    public sealed class Part
    {
        public string Name = "";
        /// <summary>The nearest ancestor (or itself) whose name starts with one of the split prefixes (Wheel_), else "".</summary>
        public string Group = "";
        public Vector3[] Points = [];
        public int[] Tris = [];
    }

    public readonly List<Part> Parts = new();
    public readonly Dictionary<string, Vector3> Empties = new();
    /// <summary>Every node's origin in root space (a wheel's hub).</summary>
    public readonly Dictionary<string, Vector3> Origins = new();

    public static string RepoFile(params string[] rel)
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            string p = Path.Combine([d.FullName, .. rel]);
            if (File.Exists(p)) return p;
        }
        throw new FileNotFoundException(string.Join("/", rel));
    }

    public static GlbReader Load(string path, params string[] groups)
    {
        var bytes = File.ReadAllBytes(path);
        int jsonLen = BitConverter.ToInt32(bytes, 12);
        using var doc = JsonDocument.Parse(bytes.AsMemory(20, jsonLen));
        var j = doc.RootElement;
        int binStart = 20 + jsonLen + 8;
        var g = new GlbReader();
        var nodes = j.GetProperty("nodes");
        var scene = j.GetProperty("scenes")[j.TryGetProperty("scene", out var sc) ? sc.GetInt32() : 0];
        foreach (var r in scene.GetProperty("nodes").EnumerateArray()) g.Walk(j, bytes, binStart, nodes, r.GetInt32(), Matrix4x4.Identity, "", groups);
        return g;
    }

    private void Walk(JsonElement j, byte[] bytes, int bin, JsonElement nodes, int ni, Matrix4x4 parent, string group, string[] groups)
    {
        var n = nodes[ni];
        string name = n.TryGetProperty("name", out var nm) ? nm.GetString() ?? "" : "";
        if (group == "" && groups.Any(p => name.StartsWith(p, StringComparison.Ordinal))) group = name;
        var m = Local(n) * parent;
        Origins[name] = m.Translation;
        if (n.TryGetProperty("mesh", out var mi))
        {
            var mesh = j.GetProperty("meshes")[mi.GetInt32()];
            foreach (var prim in mesh.GetProperty("primitives").EnumerateArray())
            {
                var pts = ReadVec3(j, bytes, bin, prim.GetProperty("attributes").GetProperty("POSITION").GetInt32());
                for (int i = 0; i < pts.Length; i++) pts[i] = Vector3.Transform(pts[i], m);
                int[] tris = prim.TryGetProperty("indices", out var ix) ? ReadIndices(j, bytes, bin, ix.GetInt32()) : Enumerable.Range(0, pts.Length).ToArray();
                Parts.Add(new Part { Name = name, Group = group, Points = pts, Tris = tris });
            }
        }
        else Empties[name] = m.Translation;
        if (n.TryGetProperty("children", out var ch))
            foreach (var c in ch.EnumerateArray()) Walk(j, bytes, bin, nodes, c.GetInt32(), m, group, groups);
    }

    private static Matrix4x4 Local(JsonElement n)
    {
        if (n.TryGetProperty("matrix", out var mx))
        {
            var v = mx.EnumerateArray().Select(e => e.GetSingle()).ToArray();
            return new Matrix4x4(v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7], v[8], v[9], v[10], v[11], v[12], v[13], v[14], v[15]);
        }
        var t = n.TryGetProperty("translation", out var tt) ? Vec(tt) : Vector3.Zero;
        var s = n.TryGetProperty("scale", out var ss) ? Vec(ss) : Vector3.One;
        var q = Quaternion.Identity;
        if (n.TryGetProperty("rotation", out var rr)) { var a = rr.EnumerateArray().Select(e => e.GetSingle()).ToArray(); q = new Quaternion(a[0], a[1], a[2], a[3]); }
        return Matrix4x4.CreateScale(s) * Matrix4x4.CreateFromQuaternion(q) * Matrix4x4.CreateTranslation(t);
    }

    private static Vector3 Vec(JsonElement e) { var a = e.EnumerateArray().Select(x => x.GetSingle()).ToArray(); return new Vector3(a[0], a[1], a[2]); }

    private static (int Offset, int Stride, int Count, int Type) View(JsonElement j, int acc)
    {
        var a = j.GetProperty("accessors")[acc];
        var bv = j.GetProperty("bufferViews")[a.GetProperty("bufferView").GetInt32()];
        int off = (bv.TryGetProperty("byteOffset", out var bo) ? bo.GetInt32() : 0) + (a.TryGetProperty("byteOffset", out var ao) ? ao.GetInt32() : 0);
        int stride = bv.TryGetProperty("byteStride", out var bs) ? bs.GetInt32() : 0;
        return (off, stride, a.GetProperty("count").GetInt32(), a.GetProperty("componentType").GetInt32());
    }

    private static Vector3[] ReadVec3(JsonElement j, byte[] b, int bin, int acc)
    {
        var (off, stride, count, _) = View(j, acc);
        if (stride == 0) stride = 12;
        var r = new Vector3[count];
        for (int i = 0; i < count; i++)
        {
            int o = bin + off + i * stride;
            r[i] = new Vector3(BitConverter.ToSingle(b, o), BitConverter.ToSingle(b, o + 4), BitConverter.ToSingle(b, o + 8));
        }
        return r;
    }

    private static int[] ReadIndices(JsonElement j, byte[] b, int bin, int acc)
    {
        var (off, _, count, type) = View(j, acc);
        var r = new int[count];
        for (int i = 0; i < count; i++)
        {
            int o = bin + off;
            r[i] = type switch { 5125 => (int)BitConverter.ToUInt32(b, o + i * 4), 5123 => BitConverter.ToUInt16(b, o + i * 2), _ => b[o + i] };
        }
        return r;
    }

    /// <summary>The highest surface of these parts straight above or below (<paramref name="x"/>, <paramref name="z"/>) under <paramref name="below"/>, or NaN.</summary>
    public float TopAt(float x, float z, Func<Part, bool>? which = null, Matrix4x4? place = null, float below = float.PositiveInfinity)
    {
        float best = float.NaN;
        foreach (var p in Parts)
        {
            if (which is not null && !which(p)) continue;
            for (int t = 0; t + 2 < p.Tris.Length; t += 3)
            {
                var a = p.Points[p.Tris[t]]; var b = p.Points[p.Tris[t + 1]]; var c = p.Points[p.Tris[t + 2]];
                if (place is { } pl) { a = Vector3.Transform(a, pl); b = Vector3.Transform(b, pl); c = Vector3.Transform(c, pl); }
                if (x < MathF.Min(a.X, MathF.Min(b.X, c.X)) || x > MathF.Max(a.X, MathF.Max(b.X, c.X)) || z < MathF.Min(a.Z, MathF.Min(b.Z, c.Z)) || z > MathF.Max(a.Z, MathF.Max(b.Z, c.Z))) continue;
                float d = (b.X - a.X) * (c.Z - a.Z) - (c.X - a.X) * (b.Z - a.Z);
                if (MathF.Abs(d) < 1e-9f) continue;
                float u = ((x - a.X) * (c.Z - a.Z) - (c.X - a.X) * (z - a.Z)) / d, v = ((b.X - a.X) * (z - a.Z) - (x - a.X) * (b.Z - a.Z)) / d;
                if (u < -1e-5f || v < -1e-5f || u + v > 1 + 1e-5f) continue;
                float y = a.Y + u * (b.Y - a.Y) + v * (c.Y - a.Y);
                if (y < below && (float.IsNaN(best) || y > best)) best = y;
            }
        }
        return best;
    }
}
