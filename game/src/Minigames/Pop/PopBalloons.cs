using System;
using System.Collections.Generic;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>Meshes of the balloon family: the party balloon (teardrop with a tied knot, origin at the knot, 1.0 wide, about 1.3 tall), shred pieces and
/// the unit string segment. Built once in code (latex look comes from shaders/pop_balloon.gdshader).</summary>
public static class PopBalloonMeshes
{
    private static ArrayMesh? _balloon, _shard;
    private static Mesh? _string;

    /// <summary>Lathe of a profile (radius, height) around Y with smooth normals; the first point should be on the axis.</summary>
    public static ArrayMesh Lathe(IReadOnlyList<Vector2> prof, int segs, bool closeTop = true)
    {
        var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var idx = new List<int>();
        int m = prof.Count;
        for (int i = 0; i < m; i++)
        {
            var a = prof[Math.Max(0, i - 1)]; var b = prof[Math.Min(m - 1, i + 1)];
            var tan = (b - a).Normalized();
            var nrm2 = new Vector2(tan.Y, -tan.X);                 // outward for a profile that runs bottom to top
            for (int s = 0; s <= segs; s++)
            {
                float ang = Mathf.Tau * s / segs, c = Mathf.Cos(ang), sn = Mathf.Sin(ang);
                v.Add(new Vector3(prof[i].X * c, prof[i].Y, prof[i].X * sn));
                n.Add(new Vector3(nrm2.X * c, nrm2.Y, nrm2.X * sn).Normalized());
                uv.Add(new Vector2((float)s / segs, (float)i / (m - 1)));
            }
        }
        for (int i = 0; i < m - 1; i++)
            for (int s = 0; s < segs; s++)
            {
                int a = i * (segs + 1) + s, b = a + 1, c = a + segs + 1, d = c + 1;
                idx.Add(a); idx.Add(b); idx.Add(c); idx.Add(b); idx.Add(d); idx.Add(c);
            }
        var arr = new Godot.Collections.Array();
        arr.Resize((int)Mesh.ArrayType.Max);
        arr[(int)Mesh.ArrayType.Vertex] = v.ToArray(); arr[(int)Mesh.ArrayType.Normal] = n.ToArray();
        arr[(int)Mesh.ArrayType.TexUV] = uv.ToArray(); arr[(int)Mesh.ArrayType.Index] = idx.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arr);
        return mesh;
    }

    public static ArrayMesh Balloon
    {
        get
        {
            if (_balloon is not null) return _balloon;
            var p = new List<Vector2>
            {
                new(0.0f, -0.02f), new(0.05f, 0.0f), new(0.075f, 0.035f), new(0.05f, 0.075f),      // the tied knot
                new(0.03f, 0.11f), new(0.05f, 0.17f),                                                // neck
            };
            // body: a slightly pear shaped ellipsoid from the neck to the top
            const int steps = 14;
            for (int i = 1; i <= steps; i++)
            {
                float t = (float)i / steps;                       // 0 neck .. 1 top
                float phi = -Mathf.Pi / 2 + t * Mathf.Pi;         // -90 .. +90 degrees
                float cy = 0.78f, ry = 0.62f;
                float y = cy + Mathf.Sin(phi) * ry;
                float rx = 0.5f * Mathf.Cos(phi) * (1f - 0.1f * Mathf.Sin(phi));
                if (i == steps) rx = 0.0f;
                p.Add(new Vector2(Math.Max(rx, 0f), y));
            }
            // drop the neck/body overlap: the profile must be increasing in y
            var clean = new List<Vector2>();
            foreach (var q in p) if (clean.Count == 0 || q.Y > clean[^1].Y + 0.002f) clean.Add(q);
            return _balloon = Lathe(clean, 14);
        }
    }

    /// <summary>One curved piece of torn rubber (double sided, 0.3 x 0.2, bent along its length).</summary>
    public static ArrayMesh Shard
    {
        get
        {
            if (_shard is not null) return _shard;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var idx = new List<int>();
            const int cols = 4;
            for (int i = 0; i <= cols; i++)
            {
                float t = (float)i / cols * 2 - 1;                    // -1..1 along the piece
                float w = 0.1f * (1f - 0.55f * t * t) + 0.015f;
                float bend = t * t * 0.07f;
                v.Add(new Vector3(t * 0.15f, bend, -w)); v.Add(new Vector3(t * 0.15f, bend, w));
                var nn = new Vector3(-t * 0.5f, 1, 0).Normalized();
                n.Add(nn); n.Add(nn);
            }
            for (int i = 0; i < cols; i++) { int a = i * 2; idx.AddRange([a, a + 1, a + 2, a + 1, a + 3, a + 2]); }
            var arr = new Godot.Collections.Array();
            arr.Resize((int)Mesh.ArrayType.Max);
            arr[(int)Mesh.ArrayType.Vertex] = v.ToArray(); arr[(int)Mesh.ArrayType.Normal] = n.ToArray(); arr[(int)Mesh.ArrayType.Index] = idx.ToArray();
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arr);
            return _shard = mesh;
        }
    }

    /// <summary>A unit string segment: a thin box one metre long along Y (scale Y to the length).</summary>
    public static Mesh String => _string ??= new BoxMesh { Size = new Vector3(0.014f, 1f, 0.014f) };
}

/// <summary>
/// All balloons and strings of one render layer in two MultiMeshes (balloons and string segments): 36 karts x 4 balloons are 2 draw calls, no per-balloon nodes.
/// Rigs allocate a block of <see cref="PerRig"/> balloons (and twice as many string segments) and write transforms into it every frame.
/// </summary>
public sealed partial class PopBalloonBatch : Node3D
{
    public const int PerRig = 4;
    private static readonly Dictionary<(ulong, uint), PopBalloonBatch> Batches = new();
    private readonly MultiMeshInstance3D _bal, _str;
    private readonly int _rigs;
    private int _used;

    public int Capacity => _rigs;

    public PopBalloonBatch(int rigs, uint layer)
    {
        Name = "Balloons_" + layer;
        _rigs = rigs;
        var mat = Mg.Mat("pop_balloon");
        _bal = Mg.Multi(PopBalloonMeshes.Balloon, rigs * PerRig, mat, "Balloons");
        _bal.CastShadow = GeometryInstance3D.ShadowCastingSetting.On;
        var smat = NearFade(new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color("EDE6D8"), VertexColorUseAsAlbedo = false });
        _str = Mg.Multi(PopBalloonMeshes.String, rigs * PerRig * 2, smat, "Strings");
        _bal.Layers = layer; _str.Layers = layer;
        AddChild(_bal); AddChild(_str);
    }

    /// <summary>Near-camera dissolve of the balloon family (balloons, strings, shreds): fully gone closer than <see cref="FadeNear"/> m, whole from <see cref="FadeFar"/> m.
    /// The latex shader (pop_balloon) has the same numbers as uniforms <c>fade_near</c> / <c>fade_far</c>; particles use MgParticles <c>near_fade</c>.</summary>
    public const float FadeNear = 0.9f, FadeFar = 2.6f;

    /// <summary>Turns on the dithered near-camera fade of a standard material (strings, whips). Returns it.</summary>
    public static T NearFade<T>(T m) where T : BaseMaterial3D
    {
        m.DistanceFadeMode = BaseMaterial3D.DistanceFadeModeEnum.PixelDither;
        m.DistanceFadeMinDistance = FadeNear;
        m.DistanceFadeMaxDistance = FadeFar;
        return m;
    }

    /// <summary>The batch of a parent and layer (created on first use, with room for 48 karts).</summary>
    public static PopBalloonBatch For(Node3D parent, uint layer)
    {
        var key = (parent.GetInstanceId(), layer);
        if (Batches.TryGetValue(key, out var b) && IsInstanceValid(b)) return b;
        b = new PopBalloonBatch(48, layer);
        parent.AddChild(b);
        Batches[key] = b;
        return b;
    }

    /// <summary>Reserves a block of balloons for one rig; returns its first balloon index, or -1 when full.</summary>
    private readonly Stack<int> _free = new();
    public int Alloc() => _free.Count > 0 ? _free.Pop() : _used < _rigs ? _used++ * PerRig : -1;
    public void Release(int first) { for (int i = 0; i < PerRig; i++) HideBalloon(first + i, 0); _free.Push(first); }

    public void SetBalloon(int index, in Transform3D t, Color c) { _bal.Multimesh.SetInstanceTransform(index, t); _bal.Multimesh.SetInstanceColor(index, c.SrgbToLinear()); }
    public void HideBalloon(int index, int strings) { _bal.Multimesh.SetInstanceTransform(index, Mg.Hidden); _str.Multimesh.SetInstanceTransform(index * 2, Mg.Hidden); _str.Multimesh.SetInstanceTransform(index * 2 + 1, Mg.Hidden); }

    /// <summary>Writes the two segments of balloon <paramref name="index"/>'s string: anchor to a sagging middle to the knot.</summary>
    public void SetString(int index, Vector3 a, Vector3 b, Vector3 sag)
    {
        var mid = (a + b) * 0.5f + sag;
        Seg(index * 2, a, mid); Seg(index * 2 + 1, mid, b);
    }

    private void Seg(int i, Vector3 a, Vector3 b)
    {
        var d = b - a; float len = d.Length();
        if (len < 1e-4f) { _str.Multimesh.SetInstanceTransform(i, Mg.Hidden); return; }
        var y = d / len;
        var x = Mathf.Abs(y.Y) > 0.98f ? Vector3.Right : Vector3.Up.Cross(y).Normalized();
        var z = x.Cross(y).Normalized();
        x = y.Cross(z).Normalized();
        _str.Multimesh.SetInstanceTransform(i, new Transform3D(new Basis(x, y * len, z), (a + b) * 0.5f));
    }
}
