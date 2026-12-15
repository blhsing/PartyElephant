using System;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Jingle Pop's item debris: sprites cut from astra's Blender-rendered atlas <c>pop/fx/pop_debris.png</c> (real textured geometry: robin
/// feathers, gift-paper scraps, fruitcake crumbs and candied fruit, eggnog drops, firecracker paper, jack springs and toy stars, confetti,
/// bauble glass shards, cannon ice and snow chunks, holly leaves, velvet hearts, soot flecks; additive firecracker sparks, gold glints and candy
/// sparkles). Two MultiMeshes (lit and scissored; added glows), one draw each, simulated on the CPU (gravity, drag, spin), pooled
/// (<see cref="Max"/> each). Pop's own: the shared MgParticles atlas stays Rally's. <see cref="Available"/> is false without the atlas.
/// </summary>
public sealed partial class PopDebris : Node3D
{
    /// <summary>Atlas cell ranges (8 x 8, row-major from the top left; astra's layout).</summary>
    public enum Kind { Feather, Paper, Crumb, Fruit, Eggnog, CrackerPaper, Spring, ToyStar, Confetti, Glass, IceChunk, SnowChunk, Holly, Heart, Soot, Spark, Glint, Candy }

    private static readonly (int Lo, int Hi, bool Glow)[] Cells =
    [
        (0, 3, false), (4, 7, false), (8, 11, false), (12, 15, false), (16, 19, false), (20, 23, false), (24, 25, false), (26, 27, false),
        (28, 31, false), (32, 35, false), (36, 39, false), (40, 43, false), (44, 45, false), (46, 47, false), (48, 51, false),
        (52, 55, true), (56, 59, true), (60, 63, true),
    ];

    private struct P { public Vector3 Pos, Vel; public float Life, Max, Size, Ang, Spin, Grav, Drag; public int Cell; public Color Col; }

    public const int Max = 700;
    private const string AtlasPath = PopFxArt.Dir + "pop_debris.png";
    private readonly P[] _lit = new P[Max], _glow = new P[Max];
    private int _nLit, _nGlow;
    private readonly MultiMeshInstance3D _mmLit, _mmGlow;
    private readonly RandomNumberGenerator _rng = new() { Seed = 4242 };

    public static bool Available => ResourceLoader.Exists(AtlasPath);

    public PopDebris(uint layers)
    {
        Name = "PopDebris";
        TopLevel = true;
        var atlas = GD.Load<Texture2D>(AtlasPath);
        MultiMeshInstance3D Make(string shader)
        {
            var mat = new ShaderMaterial { Shader = GD.Load<Shader>(Mg.ShaderDir + shader) };
            mat.SetShaderParameter("atlas", atlas);
            var quad = new QuadMesh { Size = Vector2.One, Material = mat };
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true, Mesh = quad, InstanceCount = Max, VisibleInstanceCount = 0 };
            var mi = new MultiMeshInstance3D { Multimesh = mm, Layers = layers, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                CustomAabb = new Aabb(new Vector3(-3000, -600, -3000), new Vector3(6000, 1800, 6000)) };
            AddChild(mi);
            return mi;
        }
        _mmLit = Make("pop_debris.gdshader");
        _mmGlow = Make("pop_debris_glow.gdshader");
    }

    public float Rand(float a, float b) => _rng.RandfRange(a, b);
    public Vector3 RandDir() => new Vector3(_rng.RandfRange(-1, 1), _rng.RandfRange(-1, 1), _rng.RandfRange(-1, 1)).Normalized();

    /// <summary>One piece: <paramref name="size"/> m across, <paramref name="life"/> s, gravity and drag as for falling paper (low gravity, high drag)
    /// or heavy crumbs (full gravity). <paramref name="tint"/> multiplies the sprite (white: as rendered).</summary>
    public void Emit(Kind kind, Vector3 pos, Vector3 vel, float size, float life, float gravity = 9f, float drag = 0.6f, Color? tint = null)
    {
        var (lo, hi, glow) = Cells[(int)kind];
        var arr = glow ? _glow : _lit;
        ref int n = ref (glow ? ref _nGlow : ref _nLit);
        if (n >= Max) return;
        arr[n++] = new P
        {
            Pos = pos, Vel = vel, Life = 0, Max = life * _rng.RandfRange(0.8f, 1.2f), Size = size * _rng.RandfRange(0.75f, 1.25f),
            Ang = _rng.RandfRange(0, Mathf.Tau), Spin = _rng.RandfRange(-9f, 9f) * (glow ? 0.3f : 1f), Grav = gravity, Drag = drag,
            Cell = _rng.RandiRange(lo, hi), Col = tint ?? Colors.White,
        };
    }

    /// <summary>A burst of <paramref name="count"/> pieces of <paramref name="kind"/> thrown out of <paramref name="at"/> at <paramref name="speed"/>
    /// m/s (upward bias <paramref name="up"/>).</summary>
    public void Burst(Kind kind, Vector3 at, int count, float speed, float size, float life, float up = 2f, float gravity = 9f, float drag = 0.6f, Vector3? carry = null, Color? tint = null)
    {
        for (int i = 0; i < count; i++)
        {
            var d = RandDir();
            Emit(kind, at + d * 0.2f, d * speed * Rand(0.5f, 1f) + Vector3.Up * up * Rand(0.6f, 1.2f) + (carry ?? Vector3.Zero), size, life, gravity, drag, tint);
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)Math.Clamp(delta, 0.0, 0.05);
        Step(_lit, ref _nLit, _mmLit.Multimesh, dt);
        Step(_glow, ref _nGlow, _mmGlow.Multimesh, dt);
    }

    private static void Step(P[] a, ref int n, MultiMesh mm, float dt)
    {
        int w = 0;
        for (int i = 0; i < n; i++)
        {
            var p = a[i];
            p.Life += dt;
            if (p.Life >= p.Max) continue;
            p.Vel += Vector3.Down * p.Grav * dt;
            p.Vel *= Mathf.Max(0f, 1f - p.Drag * dt);
            p.Pos += p.Vel * dt;
            p.Ang += p.Spin * dt;
            a[w++] = p;
        }
        n = w;
        for (int i = 0; i < n; i++)
        {
            var p = a[i];
            float k = p.Life / p.Max;
            float alpha = k < 0.75f ? 1f : 1f - (k - 0.75f) / 0.25f;
            float s = p.Size * (k < 0.08f ? k / 0.08f : 1f) * (0.45f + 0.55f * alpha);   // lit pieces are scissored: they shrink away rather than fade
            mm.SetInstanceTransform(i, new Transform3D(Basis.FromScale(Vector3.One * Mathf.Max(0.001f, s)), p.Pos));
            mm.SetInstanceColor(i, p.Col);
            mm.SetInstanceCustomData(i, new Color(p.Cell, p.Ang, alpha, 0));
        }
        mm.VisibleInstanceCount = n;
    }
}
