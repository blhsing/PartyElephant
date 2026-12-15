using System;
using Godot;

namespace PartyElephant.Game.Minigames;

public enum SprayKind { Powder, Dust, Glitter, Clump }

/// <summary>
/// Kart spray: four GPU particle systems (powder snow, road dust, ice glitter, mud clumps) that are fed by <c>EmitParticle</c> per driven wheel, so
/// the simulation, fading, gravity and drag run on the GPU and a whole field of karts costs a handful of draw calls. The particles are soft lit
/// billboards (shader rally_spray: puffy normal, ragged edge, soft depth intersection, faded near the camera so they never hide a kart or fill the
/// frame). A per-frame budget per system caps the CPU side; the pool size caps the GPU side. Plus a pooled strip of fading ruts in the snow.
/// </summary>
public sealed partial class RallySprayFx : Node3D
{
    private readonly GpuParticles3D[] _sys = new GpuParticles3D[4];
    private readonly int[] _budget = new int[4];
    private static readonly int[] Frame = [70, 28, 28, 28];
    public int EmittedThisFrame, Emitted;
    private MultiMeshInstance3D _ruts = null!;
    private ShaderMaterial _rutMat = null!;
    private int _rutNext;
    private const int RutPool = 3200;
    public int RutsLive, RutsLaid;
    /// <summary>Rut strips asked for and the longest of them (m; diagnostics for --rally-skid-check: a stale point would show as a long one).</summary>
    public float RutLongest;
    private MultiMeshInstance3D _skids = null!;
    private ShaderMaterial _skidMat = null!;
    private int _skidNext;
    private const int SkidPool = 9000;
    public int SkidsLive, SkidsLaid;

    public RallySprayFx()
    {
        Name = "KartSpray";
        var noise = new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth, Frequency = 0.045f, Seed = 11 };
        var tex = ImageTexture.CreateFromImage(noise.GetImage(64, 64, false, false, true));
        _sys[(int)SprayKind.Powder] = Make("Powder", 1500, 1.4f, 1.0f, 0.55f, 0.95f, 1.5f, new Vector3(0, -4.5f, 0), 1.7f, tex, 0.55f, 0f, 0.42f, 0.35f);
        _sys[(int)SprayKind.Dust] = Make("Dust", 600, 1.1f, 1.0f, 0.5f, 0.9f, 2.0f, new Vector3(0, -0.4f, 0), 1.6f, tex, 0.6f, 0f, 0.3f, 0.5f);
        _sys[(int)SprayKind.Glitter] = Make("Glitter", 600, 0.6f, 1.0f, 0.05f, 0.1f, 0.5f, new Vector3(0, -9f, 0), 0.3f, tex, 0.0f, 2.2f, 1.0f, 0.1f);
        _sys[(int)SprayKind.Clump] = Make("Clump", 500, 0.85f, 1.0f, 0.1f, 0.2f, 0.6f, new Vector3(0, -17f, 0), 0.15f, tex, 0.15f, 0f, 1.0f, 0.2f);
        foreach (var s in _sys) AddChild(s);

        _rutMat = Mg.Mat("rally_rut");
        _ruts = Mg.Multi(new PlaneMesh { Size = Vector2.One }, RutPool, _rutMat, "Ruts", custom: true);
        for (int i = 0; i < RutPool; i++) _ruts.Multimesh.SetInstanceCustomData(i, new Color(0, 0.01f, 0, 0));
        AddChild(_ruts);

        _skidMat = Mg.Mat("rally_skid");
        _skids = Mg.Multi(new PlaneMesh { Size = Vector2.One }, SkidPool, _skidMat, "Skids", custom: true);
        for (int i = 0; i < SkidPool; i++) _skids.Multimesh.SetInstanceCustomData(i, new Color(0, 0.01f, 0, 0));
        AddChild(_skids);
    }

    private static GpuParticles3D Make(string name, int amount, float life, float size, float smin, float smax, float grow, Vector3 gravity, float damping, Texture2D noise, float edge, float glow, float maxAlpha, float soft)
    {
        var scaleCurve = new Curve();
        scaleCurve.AddPoint(new Vector2(0, 1f / Math.Max(grow, 1f) * 0.8f));
        scaleCurve.AddPoint(new Vector2(1, 1f));
        var fade = new Gradient { Offsets = [0f, 0.08f, 0.55f, 1f], Colors = [new Color(1, 1, 1, 0), new Color(1, 1, 1, 1), new Color(1, 1, 1, 0.55f), new Color(1, 1, 1, 0)] };
        var pm = new ParticleProcessMaterial
        {
            Gravity = gravity, DampingMin = damping, DampingMax = damping,
            ScaleMin = smin, ScaleMax = smax,
            ScaleCurve = new CurveTexture { Curve = scaleCurve },
            ColorRamp = new GradientTexture1D { Gradient = fade },
            AngleMin = 0, AngleMax = 360, AngularVelocityMin = -50, AngularVelocityMax = 50,
            InitialVelocityMin = 0, InitialVelocityMax = 0,
            LifetimeRandomness = 0.35f,
        };
        var mat = Mg.Mat("rally_spray", ("noise_tex", noise), ("edge_noise", edge), ("glow", glow), ("max_alpha", maxAlpha), ("soft_dist", 0.35f + soft));
        KartSeeThrough.Register(mat);
        var p = new GpuParticles3D
        {
            Name = name, Amount = amount, Lifetime = life, ProcessMaterial = pm, Emitting = false, LocalCoords = false,
            DrawPass1 = new QuadMesh { Size = new Vector2(size, size), Material = mat },
            VisibilityAabb = new Aabb(new Vector3(-3000, -500, -3000), new Vector3(6000, 1500, 6000)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, FixedFps = 0, Interpolate = false,
            DrawOrder = GpuParticles3D.DrawOrderEnum.ViewDepth,
            Explosiveness = 0, OneShot = false, Randomness = 0,
        };
        return p;
    }

    public void BeginFrame()
    {
        for (int i = 0; i < 4; i++) _budget[i] = Frame[i];
        EmittedThisFrame = 0;
    }

    public bool Has(SprayKind k) => _budget[(int)k] > 0;

    public void Emit(SprayKind kind, Vector3 pos, Vector3 vel, Color col)
    {
        int i = (int)kind;
        if (_budget[i] <= 0) return;
        _budget[i]--; EmittedThisFrame++; Emitted++;
        var s = _sys[i];
        if (!s.Emitting) s.Emitting = true;
        s.EmitParticle(new Transform3D(Basis.Identity, pos), vel, col, new Color(0, 0, 0, 0), (uint)(GpuParticles3D.EmitFlags.Position | GpuParticles3D.EmitFlags.Velocity | GpuParticles3D.EmitFlags.Color));
    }

    /// <summary>One strip of rut: from <paramref name="a"/> to <paramref name="b"/> on the ground, fading over <paramref name="life"/> seconds.</summary>
    public void Rut(Vector3 a, Vector3 b, float width, double now, float life, float depth, Color tint)
    {
        var d = b - a; float len = d.Length();
        RutsLaid++; RutLongest = Math.Max(RutLongest, len);                     // (asked for: the diagnostic sees a caller that would stretch one)
        if (len < 0.05f || len > 6f) return;                                 // (the caller never lays a strip across a gap)
        d /= len;
        var bz = d;
        var bx = Vector3.Up.Cross(bz); if (bx.LengthSquared() < 1e-4f) return; bx = bx.Normalized();
        var by = bz.Cross(bx);
        var basis = new Basis(bx * width, by, bz * (len * 1.1f));
        int i = _rutNext; _rutNext = (_rutNext + 1) % RutPool;
        var mm = _ruts.Multimesh;
        mm.SetInstanceTransform(i, new Transform3D(basis, (a + b) * 0.5f));
        mm.SetInstanceColor(i, tint);
        mm.SetInstanceCustomData(i, new Color((float)now, life, depth, 0));
        if (RutsLive < RutPool) RutsLive++;
    }

    /// <summary>
    /// One ribbon strip of a skid mark from <paramref name="a"/> to <paramref name="b"/> (consecutive strips overlap a little so the mark is continuous). The strip lies on the
    /// ground: <paramref name="roadRight"/> is the cross direction of the road surface (tilted with the bank), the length axis follows the slope. Opacity <paramref name="intensity"/>
    /// 0..1; <paramref name="scuff"/> = a faint pale mark on ice instead of black rubber. A ring buffer: the oldest strip is overwritten when the pool is full.
    /// </summary>
    public void Skid(Vector3 a, Vector3 b, Vector3 roadRight, float width, double now, float life, float intensity, bool scuff)
    {
        var d = b - a; float len = d.Length();
        if (len < 0.05f) return;
        var bz = d / len;
        var bx = roadRight - bz * roadRight.Dot(bz);
        if (bx.LengthSquared() < 1e-4f) return;
        bx = bx.Normalized();
        var by = bz.Cross(bx);
        var basis = new Basis(bx * width, by, bz * (len * 1.18f));
        int i = _skidNext; _skidNext = (_skidNext + 1) % SkidPool;
        var mm = _skids.Multimesh;
        mm.SetInstanceTransform(i, new Transform3D(basis, (a + b) * 0.5f));
        mm.SetInstanceColor(i, new Color(len * 1.18f, 0, 0, 1));
        mm.SetInstanceCustomData(i, new Color((float)now, life, Math.Clamp(intensity, 0f, 1f), scuff ? 1f : 0f));
        SkidsLaid++;
        if (SkidsLive < SkidPool) SkidsLive++;
    }

    public void SetTime(double now) { _rutMat.SetShaderParameter("now", (float)now); _skidMat.SetShaderParameter("now", (float)now); }
}
