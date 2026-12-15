using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Game.Minigames.Shared;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// The Eggnog Slick's spill (projectile type 4): an irregular puddle of eggnog with lobes, splash fingers and loose droplets, a thin glossy film
/// whose edge rises into a meniscus, drawn by <c>pop_eggnog.gdshader</c> (cream with a warm edge, rippling wet highlights, a damp halo on the snow),
/// plus the knocked-over bottle it poured out of (<c>wk_eggnog_bottle.glb</c>). The outline averages 2.4 m from the centre and its splash
/// fingers reach 2.95 m: the sim spins a kart whose centre comes within 3 m (JinglePopItems TySlick), so the wet area is what a kart must stay off.
/// UV.x of the mesh: 0 at the centre, 1 at the edge of the liquid, up to 1.15 across the damp halo.
/// </summary>
public static class PopEggnog
{
    public const float MeanRadius = 2.4f;
    private static ArrayMesh? _mesh;
    private static ShaderMaterial? _mat;

    /// <summary>Where the bottle's pour lands in the puddle's space: the bottle root sits at the centre, mouth toward -X.</summary>
    public static readonly Vector3 BottleOffset = new(0.8f, 0, -0.35f);
    /// <summary>The bottle is drawn larger than life so it reads from the broadcast camera.</summary>
    public const float BottleScale = 1.4f;

    public static ShaderMaterial Material => _mat ??= Mg.Mat("pop_eggnog");

    // the spill's shape: a smooth union of discs (x, z, radius; puddle space): a main pool, lobes that leave bays between them, and splash fingers
    // (chains of shrinking discs ending in a round blob); pop3d.js draws the same shape on the phone
    private static readonly float[] Blobs =
    [
        0, 0, 1.45f, 1.15f, 0.55f, 1.05f, -0.75f, 1.05f, 1f, -1.25f, -0.55f, 1.1f, 0.55f, -1.2f, 1.05f, 0.35f, 1.45f, 0.75f, 1.6f, -0.45f, 0.8f,
        -1.85f, 0.45f, 0.62f, -0.45f, -1.75f, 0.62f, 1.25f, 1.45f, 0.5f,
    ];
    /// <summary>Splash fingers: angle, then (distance, radius) of each disc along it.</summary>
    public static readonly float[][] Fingers =
    [
        [0.42f, 2.25f, 0.3f, 2.55f, 0.2f, 2.78f, 0.17f], [1.95f, 2.15f, 0.26f, 2.45f, 0.16f, 2.68f, 0.14f], [3.35f, 2.2f, 0.28f, 2.55f, 0.18f, 2.8f, 0.16f],
        [4.25f, 2.2f, 0.24f, 2.5f, 0.15f, 2.7f, 0.12f], [5.45f, 2.15f, 0.3f, 2.5f, 0.2f, 2.77f, 0.15f], [2.75f, 2f, 0.2f, 2.25f, 0.13f], [6.05f, 2.2f, 0.18f, 2.42f, 0.12f],
    ];
    private static float[]? _discs, _edge;
    private const int EdgeSamples = 360;

    private static float Sdf(float x, float z)
    {
        _discs ??= BuildDiscs();
        const float k = 0.3f;
        float d = float.MaxValue;
        for (int i = 0; i < _discs.Length; i += 3)
        {
            float v = MathF.Sqrt((x - _discs[i]) * (x - _discs[i]) + (z - _discs[i + 1]) * (z - _discs[i + 1])) - _discs[i + 2];
            if (d == float.MaxValue) { d = v; continue; }
            float h = MathF.Max(k - MathF.Abs(d - v), 0) / k;
            d = MathF.Min(d, v) - h * h * k * 0.25f;
        }
        return d;
    }

    private static float[] BuildDiscs()
    {
        var l = new List<float>(Blobs);
        foreach (var f in Fingers)
            for (int i = 1; i + 1 < f.Length; i += 2) { l.Add(MathF.Cos(f[0]) * f[i]); l.Add(MathF.Sin(f[0]) * f[i]); l.Add(f[i + 1]); }
        return l.ToArray();
    }

    /// <summary>Radius of the liquid's edge at angle <paramref name="a"/> (puddle space, angle from +X toward +Z): the farthest point of the shape on that ray.
    /// Averages 2.4 m, the fingers reach 2.95 m.</summary>
    public static float EdgeRadius(float a)
    {
        if (_edge is null)
        {
            var e = new float[EdgeSamples];
            for (int i = 0; i < EdgeSamples; i++)
            {
                float an = Mathf.Tau * i / EdgeSamples, c = MathF.Cos(an), sn = MathF.Sin(an), t = 3.4f;
                while (t > 0 && Sdf(c * t, sn * t) > 0) t -= 0.01f;
                float lo = t, hi = t + 0.01f;
                for (int j = 0; j < 10; j++) { float m = (lo + hi) / 2; if (Sdf(c * m, sn * m) > 0) hi = m; else lo = m; }
                e[i] = lo;
            }
            _edge = e;
        }
        float u = Mathf.PosMod(a, Mathf.Tau) / Mathf.Tau * EdgeSamples;
        int i0 = (int)u % EdgeSamples, i1 = (i0 + 1) % EdgeSamples;
        return Mathf.Lerp(_edge[i0], _edge[i1], u - MathF.Floor(u));
    }

    public static ArrayMesh Mesh => _mesh ??= Build();

    private static ShaderMaterial? _artMat;

    /// <summary>astra's spill (pop_eggnog_puddle.glb, its custard CC0-derived maps) drawn by pop_eggnog_puddle.gdshader; null without the glb.</summary>
    private static MeshInstance3D? ArtPuddle(uint layers)
    {
        if (GlbProp.Load("pop_eggnog_puddle", lods: false) is not { } g || PopItemArt.TexturedMaterial("pop_eggnog_puddle") is not { } src) return null;
        if (_artMat is null || !GodotObject.IsInstanceValid(_artMat))
        {
            _artMat = new ShaderMaterial { Shader = GD.Load<Shader>(Mg.ShaderDir + "pop_eggnog_puddle.gdshader") };
            _artMat.SetShaderParameter("custard_d", src.AlbedoTexture);
            _artMat.SetShaderParameter("custard_n", src.NormalTexture);
            _artMat.SetShaderParameter("custard_orm", src.RoughnessTexture ?? src.AOTexture ?? src.MetallicTexture);
        }
        var mi = new MeshInstance3D { Name = "EggnogSpill", Mesh = g.Mesh, MaterialOverride = _artMat, Layers = layers, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        mi.Basis = PopItemArt.Turn;
        return mi;
    }

    // rings of the film: (fraction of the edge radius, height m, UV.x); the last two are the damp halo outside the liquid
    private static readonly (float K, float H, float T)[] Rings =
    [
        (0f, 0.014f, 0f), (0.35f, 0.014f, 0.35f), (0.62f, 0.015f, 0.62f), (0.8f, 0.016f, 0.8f), (0.9f, 0.02f, 0.9f), (0.955f, 0.027f, 0.955f),
        (0.985f, 0.024f, 0.985f), (1f, 0.008f, 1f), (1.06f, 0.003f, 1.07f), (1.12f, 0.002f, 1.15f),
    ];

    private static ArrayMesh Build()
    {
        var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var idx = new List<int>();
        const int n = 176;
        int ringBase = verts.Count;
        for (int ri = 0; ri < Rings.Length; ri++)
        {
            var (k, h, t) = Rings[ri];
            for (int j = 0; j < n; j++)
            {
                float a = Mathf.Tau * j / n, r = EdgeRadius(a);
                // the damp halo is a fixed band in metres, not a share of the radius
                float rr = k <= 1f ? r * k : r + (k - 1f) * 2.2f;
                verts.Add(new Vector3(MathF.Cos(a) * rr, h, MathF.Sin(a) * rr));
                uvs.Add(new Vector2(t, 0));
            }
        }
        for (int ri = 0; ri < Rings.Length - 1; ri++)
            for (int j = 0; j < n; j++)
            {
                int a0 = ringBase + ri * n + j, a1 = ringBase + ri * n + (j + 1) % n, b0 = a0 + n, b1 = a1 + n;
                Quad(idx, a0, a1, b1, b0);
            }
        // loose droplets past the finger tips and around the rim
        var rng = new Random(23);
        void Drop(float x, float z, float rad)
        {
            int m = 14, b = verts.Count;
            float[] ks = [0f, 0.55f, 0.85f, 1f, 1.25f], hs = [0.02f, 0.019f, 0.014f, 0.004f, 0.002f], ts = [0.75f, 0.85f, 0.95f, 1f, 1.12f];
            float ph = (float)rng.NextDouble() * 6f, sx = 0.8f + 0.4f * (float)rng.NextDouble();
            for (int ri = 0; ri < ks.Length; ri++)
                for (int j = 0; j < m; j++)
                {
                    float a = Mathf.Tau * j / m, w = rad * (1f + 0.15f * MathF.Sin(3f * a + ph));
                    verts.Add(new Vector3(x + MathF.Cos(a) * w * ks[ri] * sx, hs[ri], z + MathF.Sin(a) * w * ks[ri] / sx));
                    uvs.Add(new Vector2(ts[ri], 0));
                }
            for (int ri = 0; ri < ks.Length - 1; ri++)
                for (int j = 0; j < m; j++)
                {
                    int a0 = b + ri * m + j, a1 = b + ri * m + (j + 1) % m;
                    Quad(idx, a0, a1, a1 + m, a0 + m);
                }
        }
        foreach (var f in Fingers)
        {
            float fa = f[0], tip = EdgeRadius(fa), big = f[2];
            float d1 = tip + 0.12f + 0.12f * (float)rng.NextDouble();
            Drop(MathF.Cos(fa) * d1, MathF.Sin(fa) * d1, 0.06f + 0.05f * (float)rng.NextDouble());
            if (big > 0.25f)
            {
                float d2 = d1 + 0.2f + 0.1f * (float)rng.NextDouble(), a2 = fa + 0.04f * (float)(rng.NextDouble() - 0.5);
                Drop(MathF.Cos(a2) * d2, MathF.Sin(a2) * d2, 0.035f + 0.03f * (float)rng.NextDouble());
            }
        }
        for (int i = 0; i < 9; i++)
        {
            float a = (float)rng.NextDouble() * Mathf.Tau, d = EdgeRadius(a) + 0.12f + 0.3f * (float)rng.NextDouble();
            Drop(MathF.Cos(a) * d, MathF.Sin(a) * d, 0.04f + 0.07f * (float)rng.NextDouble());
        }
        var st = new SurfaceTool();
        st.Begin(Godot.Mesh.PrimitiveType.Triangles);
        for (int i = 0; i < verts.Count; i++) { st.SetUV(uvs[i]); st.AddVertex(verts[i]); }
        foreach (int i in idx) st.AddIndex(i);
        st.GenerateNormals();
        var mesh = st.Commit();
        mesh.CustomAabb = new Aabb(new Vector3(-3.6f, -0.05f, -3.6f), new Vector3(7.2f, 0.2f, 7.2f));
        return mesh;
    }

    // Godot's front faces wind clockwise seen from the front (here: from above)
    private static void Quad(List<int> idx, int a0, int a1, int b1, int b0)
    {
        idx.Add(a0); idx.Add(b0); idx.Add(a1);
        idx.Add(a1); idx.Add(b0); idx.Add(b1);
    }

    /// <summary>The spill (puddle plus the bottle) under <paramref name="parent"/>; returns the puddle and the bottle (null without the glb).</summary>
    public static (MeshInstance3D Puddle, Node3D? Bottle) Create(Node3D parent, uint layers)
    {
        var puddle = ArtPuddle(layers) ?? new MeshInstance3D { Name = "EggnogSpill", Mesh = Mesh, MaterialOverride = Material, Layers = layers, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        parent.AddChild(puddle);
        Node3D? bottle = null;
        if (GlbProp.Load("wk_eggnog_bottle") is { } g)
        {
            var mi = new MeshInstance3D { Name = "EggnogBottle", Mesh = g.Mesh, Layers = layers, Position = BottleOffset, Scale = Vector3.One * BottleScale };
            mi.RotationDegrees = new Vector3(0, -20f, 0);
            parent.AddChild(mi);
            bottle = mi;
        }
        return (puddle, bottle);
    }
}
