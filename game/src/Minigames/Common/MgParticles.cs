using System;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Toy-shape particles (DESIGN §8: stars, sparkles, confetti, snow puffs) simulated on the CPU and drawn with one
/// MultiMesh (one draw call, camera-facing in every viewport, so it also works in the split-screen world).
/// </summary>
public partial class MgParticles : MultiMeshInstance3D
{
    public enum Shape { Puff = 0, Star = 1, Sparkle = 2, Confetti = 3, Ring = 4, Dot = 5, Flake = 6, GroundRing = 7, Foam = 8, Drop = 9, Feather = 10, Shard = 11, Heart = 12, Smoke = 13, Splat = 14 }

    private struct P
    {
        public Vector3 Pos, Vel;
        public float Life, Max, Size0, Size1, Rot, RotVel, Gravity, Drag, Alpha;
        public Color Col;
        public int Shape;
    }

    private readonly P[] _p;
    private int _count;
    private readonly float[] _buf;
    private readonly RandomNumberGenerator _rng = new();
    public int Alive => _count;

    /// <summary>Spheres (xyz = centre, w = radius) that confetti and sparkles may not enter: the winner reveal keeps its
    /// 240 x 240 px square clear (art review item 4). Set every frame by the view; <see cref="ClearCount"/> 0 = none.</summary>
    public readonly Vector4[] Clear = new Vector4[4];
    public int ClearCount;

    public MgParticles() : this(1024) { }

    public MgParticles(int capacity)
    {
        _p = new P[capacity];
        _buf = new float[capacity * 20];
        Multimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = new QuadMesh { Size = Vector2.One },
            InstanceCount = capacity,
            VisibleInstanceCount = 0,
        };
        MaterialOverride = Mg.Mat("mg_particles");
        CastShadow = ShadowCastingSetting.Off;
        CustomAabb = new Aabb(new Vector3(-5000, -5000, -5000), new Vector3(10000, 10000, 10000));
        _rng.Seed = 20261225;
        Name = "Particles";
    }

    private const string AtlasPath = "res://assets/minigames/fx/items_atlas.png";
    private static Texture2D? _atlas;
    private static bool _atlasTried;

    /// <summary>The Blender-rendered sprite atlas of the item effects (assets-src/fx/fx_particles.py), or null when it is not there.</summary>
    public static Texture2D? ItemAtlas
    {
        get
        {
            if (!_atlasTried) { _atlasTried = true; if (ResourceLoader.Exists(AtlasPath)) _atlas = GD.Load<Texture2D>(AtlasPath); }
            return _atlas;
        }
    }

    /// <summary>Draws the sprites from the rendered atlas (snow volumes, real stars, paper confetti, feathers...) instead of the flat toy
    /// shapes; false or no atlas: the procedural shapes.</summary>
    public void UseAtlas(bool on = true)
    {
        var tex = on ? ItemAtlas : null;
        if (MaterialOverride is not ShaderMaterial m) return;
        m.SetShaderParameter("use_atlas", tex is not null);
        if (tex is not null) m.SetShaderParameter("atlas", tex);
    }

    public float Rand(float a, float b) => _rng.RandfRange(a, b);

    public void Emit(Shape shape, Vector3 pos, Vector3 vel, Color col, float life, float size0, float size1,
        float gravity = 0, float drag = 0, float rotVel = 0, float alpha = 1)
    {
        if (_count >= _p.Length) return;
        _p[_count++] = new P
        {
            Pos = pos, Vel = vel, Col = col.SrgbToLinear(), Life = 0, Max = life, Size0 = size0, Size1 = size1,
            Gravity = gravity, Drag = drag, Rot = _rng.Randf() * Mathf.Tau, RotVel = rotVel, Shape = (int)shape, Alpha = alpha,
        };
    }

    public Vector3 RandDir()
    {
        float z = _rng.RandfRange(-1, 1), a = _rng.Randf() * Mathf.Tau, r = Mathf.Sqrt(1 - z * z);
        return new Vector3(r * Mathf.Cos(a), z, r * Mathf.Sin(a));
    }

    /// <summary>Hit: white 4-point burst + a few gold stars.</summary>
    public void Hit(Vector3 pos, float scale = 1f, int stars = 4)
    {
        Emit(Shape.Sparkle, pos, Vector3.Zero, Colors.White, 0.22f, 0.3f * scale, 1.5f * scale);
        Emit(Shape.Ring, pos, Vector3.Zero, Colors.White, 0.3f, 0.3f * scale, 1.9f * scale, alpha: 0.8f);
        for (int i = 0; i < stars; i++)
        {
            var d = RandDir(); d.Y = Mathf.Abs(d.Y) * 0.8f + 0.2f;
            Emit(Shape.Star, pos, d * Rand(2.2f, 4.2f) * scale, Mg.Gold, Rand(0.45f, 0.75f), 0.34f * scale, 0.08f * scale, 6f, 1.5f, Rand(-8, 8));
        }
    }

    /// <summary>Elimination / landing: puff of snow.</summary>
    public void Puff(Vector3 pos, float scale = 1f, int n = 7, Color? col = null)
    {
        for (int i = 0; i < n; i++)
        {
            var d = RandDir(); d.Y = Mathf.Abs(d.Y) * 0.6f;
            Emit(Shape.Puff, pos + d * 0.15f * scale, d * Rand(0.8f, 2.2f) * scale, col ?? Mg.Frost, Rand(0.45f, 0.9f), 0.35f * scale, 0.9f * scale, -0.4f, 2.5f, 0, 0.85f);
        }
    }

    /// <summary>Win: confetti cannon in the palette + gold sparkles.</summary>
    public void Confetti(Vector3 pos, int n = 60, float power = 6f, float spread = 0.55f, float size = 1f)
    {
        for (int i = 0; i < n; i++)
        {
            var d = (Vector3.Up + RandDir() * spread).Normalized();
            Emit(Shape.Confetti, pos, d * Rand(0.5f, 1f) * power, Mg.Party[_rng.RandiRange(0, Mg.Party.Length - 2)], Rand(1.4f, 2.6f),
                Rand(0.12f, 0.2f) * size, Rand(0.1f, 0.16f) * size, 5.5f, 1.6f, Rand(-12, 12));
        }
        for (int i = 0; i < n / 5; i++)
            Emit(Shape.Sparkle, pos + RandDir() * 0.6f * size, RandDir() * 1.5f + Vector3.Up * 2, Mg.Gold, Rand(0.6f, 1.2f), 0.4f * size, 0.05f, 1f, 1f, 2f);
    }

    public void Sparks(Vector3 pos, Color col, int n = 6, float speed = 3f, float size = 0.16f, float life = 0.4f)
    {
        for (int i = 0; i < n; i++)
        {
            var d = RandDir(); d.Y = Mathf.Abs(d.Y);
            Emit(Shape.Sparkle, pos, d * Rand(0.5f, 1f) * speed, col, Rand(0.6f, 1f) * life, size, size * 0.2f, 7f, 1f, Rand(-6, 6));
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        int w = 0;
        // drops are stretched along their on-screen velocity: project it on the camera's right/up axes here, so every
        // instance keeps a plain uniform-scale transform (a degenerate basis upset a GPU driver once)
        var cam = GetViewport()?.GetCamera3D();
        Vector3 right = cam?.GlobalBasis.X ?? Vector3.Right, up = cam?.GlobalBasis.Y ?? Vector3.Up;
        for (int i = 0; i < _count; i++)
        {
            ref var p = ref _p[i];
            p.Life += dt;
            if (p.Life >= p.Max) continue;
            p.Vel.Y -= p.Gravity * dt;
            if (p.Drag > 0) p.Vel *= Mathf.Max(0, 1 - p.Drag * dt);
            p.Pos += p.Vel * dt;
            p.Rot += p.RotVel * dt;
            if (ClearCount > 0 && (p.Shape == (int)Shape.Confetti || p.Shape == (int)Shape.Sparkle))
                for (int z = 0; z < ClearCount; z++)
                {
                    var c = new Vector3(Clear[z].X, Clear[z].Y, Clear[z].Z);
                    var d = p.Pos - c;
                    float r = Clear[z].W, l2 = d.LengthSquared();
                    if (l2 >= r * r) continue;
                    var nrm = l2 > 1e-6f ? d / Mathf.Sqrt(l2) : Vector3.Up;
                    p.Pos = c + nrm * r;                                   // slide along the edge of the keep-clear sphere
                    float vn = p.Vel.Dot(nrm);
                    if (vn < 0) p.Vel -= nrm * vn;
                }
            if (!float.IsFinite(p.Pos.X + p.Pos.Y + p.Pos.Z + p.Vel.X + p.Vel.Y + p.Vel.Z)) continue;   // never send NaN/Inf to the GPU
            float t = p.Life / p.Max;
            float size = Mathf.Lerp(p.Size0, p.Size1, 1 - (1 - t) * (1 - t));
            float a = p.Alpha * Mathf.Min(1f, (1 - t) * 3.5f);
            float rot = p.Rot, stretch = 0;
            if (p.Shape == (int)Shape.Drop)
            {
                float sx = p.Vel.Dot(right), sy = p.Vel.Dot(up);
                stretch = Mathf.Sqrt(sx * sx + sy * sy);
                rot = stretch > 1e-3f ? Mathf.Atan2(sy, sx) : Mathf.Pi / 2;   // angle of the on-screen direction of flight
            }
            int o = w * 20;
            _buf[o] = size; _buf[o + 1] = 0; _buf[o + 2] = 0; _buf[o + 3] = p.Pos.X;
            _buf[o + 4] = 0; _buf[o + 5] = size; _buf[o + 6] = 0; _buf[o + 7] = p.Pos.Y;
            _buf[o + 8] = 0; _buf[o + 9] = 0; _buf[o + 10] = size; _buf[o + 11] = p.Pos.Z;
            _buf[o + 12] = p.Col.R; _buf[o + 13] = p.Col.G; _buf[o + 14] = p.Col.B; _buf[o + 15] = p.Col.A;
            _buf[o + 16] = p.Shape; _buf[o + 17] = rot; _buf[o + 18] = a; _buf[o + 19] = p.Shape == (int)Shape.Drop ? stretch : t;
            if (w != i) _p[w] = p;
            w++;
        }
        _count = w;
        var mm = Multimesh;
        if (w > 0) mm.Buffer = _buf;
        mm.VisibleInstanceCount = w;
    }
}
