using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Light and air of the rally world: the sun (or the moon, night variant), the sky dome colours, ambient light and reflections from a
/// procedural sky, exponential fog toward the horizon colour, a modest bloom on the HDR parts (fairy lights, lamps, windows, boost pads),
/// falling snow around the camera and a small pool of real omni lights that hop to the warm light sites nearest the camera
/// (lamp posts, cottage windows, tunnel lamps), so a few dozen sources look like hundreds without a per-light cost.
/// </summary>
public sealed class RallyAtmosphere
{
    public const int PoolSize = 8;
    public bool Night { get; }
    public DirectionalLight3D Sun { get; }
    public Godot.Environment Env { get; }
    private readonly List<OmniLight3D> _pool = new();
    private readonly RallyTrackScene _scene;
    private double _poolAt = -1;
    private Vector3 _poolCam = new(1e9f, 0, 0);

    public static bool Shadows = !Args.Has("rally-no-shadow");
    public static bool Snowfall = !Args.Has("rally-no-snow");

    public Color Horizon { get; }

    public RallyAtmosphere(RallyTrackScene scene, bool night)
    {
        _scene = scene; Night = night;
        Horizon = night ? new Color("2C3A6E") : new Color("D8E6F6");
        var sky = new ProceduralSkyMaterial
        {
            SkyTopColor = night ? new Color("0C1236") : new Color("3F78BE"),
            SkyHorizonColor = night ? new Color("34417C") : new Color("DCE8F5"),
            GroundBottomColor = night ? new Color("1B2350") : new Color("C6D4EA"),
            GroundHorizonColor = night ? new Color("34417C") : new Color("DCE8F5"),
            SkyEnergyMultiplier = night ? 0.55f : 1.0f,
        };
        Env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = Horizon,
            Sky = new Sky { SkyMaterial = sky },
            AmbientLightSource = Godot.Environment.AmbientSource.Sky,
            AmbientLightEnergy = night ? 0.9f : 0.5f,
            ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
            TonemapMode = Godot.Environment.ToneMapper.Filmic,
            TonemapExposure = night ? 1.05f : 0.88f,
            TonemapWhite = 6f,
            FogEnabled = true,
            FogLightColor = night ? new Color("2B3868") : new Color("D3E3F5"),
            FogDensity = night ? 0.0013f : 0.0005f,
            FogSkyAffect = 0f,
            FogAerialPerspective = 0.1f,
            GlowEnabled = true,
            GlowIntensity = night ? 1.0f : 0.7f,
            GlowStrength = 1.0f,
            GlowBloom = 0.06f,
            GlowHdrThreshold = night ? 0.9f : 1.15f,
            GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Screen,
            AdjustmentEnabled = true,
            AdjustmentSaturation = 1.12f,
            AdjustmentContrast = 1.05f,
        };
        Env.SetGlowLevel(2, 0.8f); Env.SetGlowLevel(3, 1f); Env.SetGlowLevel(4, 0.6f);
        Sun = new DirectionalLight3D
        {
            Name = "Sun",
            LightColor = night ? new Color("8FA6FF") : new Color("FFE9CF"),
            LightEnergy = night ? 0.8f : 1.7f,
            ShadowEnabled = Shadows,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits,
            DirectionalShadowMaxDistance = 150f,
            DirectionalShadowSplit1 = 0.28f,
            ShadowBias = 0.06f,
            ShadowNormalBias = 1.6f,
            ShadowBlur = 1.4f,
        };
        // a low sun (about 26 degrees) so the drifts and banks cast long soft shadows and read as relief; the moon is a little higher
        var toLight = night ? new Vector3(0.45f, 0.55f, 0.55f) : new Vector3(-0.72f, 0.44f, 0.52f);
        Sun.LookAtFromPosition(Vector3.Zero, -toLight.Normalized(), Vector3.Up);
    }

    /// <summary>Colours of the sky dome (shader mg_sky) for the day or night variant.</summary>
    public ShaderMaterial SkyMaterial()
    {
        var m = Mg.Mat("mg_sky", ("horizon", -0.08f));
        if (Night)
        {
            m.SetShaderParameter("top", new Color("070B2A")); m.SetShaderParameter("mid", new Color("1B2660")); m.SetShaderParameter("bottom", new Color("3A4A8C"));
            m.SetShaderParameter("stars", 1.3f); m.SetShaderParameter("aurora", 1.1f);
        }
        else
        {
            m.SetShaderParameter("top", new Color("3F7BC6")); m.SetShaderParameter("mid", new Color("A7C8EC")); m.SetShaderParameter("bottom", Horizon);
            m.SetShaderParameter("stars", 0.0f); m.SetShaderParameter("aurora", 0.0f);
        }
        return m;
    }

    /// <summary>Adds the sun and the light pool to <paramref name="world"/> and makes <paramref name="cam"/> use the environment.</summary>
    public void Attach(Node3D world)
    {
        world.AddChild(Sun);
        for (int i = 0; i < PoolSize; i++)
        {
            var l = new OmniLight3D { Name = "Warm" + i, OmniRange = 16f, OmniAttenuation = 1.4f, LightEnergy = 0f, ShadowEnabled = false, Visible = false, LightColor = new Color("FFC27A") };
            world.AddChild(l);
            _pool.Add(l);
        }
        if (Snowfall)
        {
            // three layers that follow the camera: fine dust, sparse fluffy clumps, and a few huge soft bokeh flakes right in front of the lens
            AddSnowLayer(world, "SnowDust", Night ? 2200 : 1500, new Vector3(70, 24, 70), 0.07f, 0.15f, 3.0f, 5.0f, 0.55f, 0.95f, 10f, false);
            AddSnowLayer(world, "SnowFluff", Night ? 320 : 220, new Vector3(60, 22, 60), 0.28f, 0.55f, 1.4f, 2.6f, 0.9f, 0.7f, 14f, false);
            AddSnowLayer(world, "SnowBokeh", 26, new Vector3(9, 6, 9), 0.9f, 1.8f, 1.2f, 2.2f, 1.2f, 0.22f, 8f, true);
        }
    }

    private readonly List<(GpuParticles3D P, Vector3 Off)> _snowLayers = new();
    private static Texture2D? _flake;

    private static Texture2D FlakeTexture()
    {
        if (_flake is not null) return _flake;
        var g = new Gradient();
        g.SetColor(0, new Color(1, 1, 1, 1)); g.SetColor(1, new Color(1, 1, 1, 0));
        g.AddPoint(0.35f, new Color(1, 1, 1, 0.75f));
        return _flake = new GradientTexture2D { Gradient = g, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1f, 0.5f), Width = 64, Height = 64 };
    }

    private void AddSnowLayer(Node3D world, string name, int amount, Vector3 box, float sMin, float sMax, float vMin, float vMax, float turb, float alpha, float life, bool near)
    {
        var proc = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = box,
            Direction = new Vector3(0.25f, -1f, 0.1f), Spread = 14f,
            InitialVelocityMin = vMin, InitialVelocityMax = vMax,
            Gravity = new Vector3(0.5f, -0.3f, 0.25f),
            ScaleMin = sMin / 0.1f, ScaleMax = sMax / 0.1f,
            TurbulenceEnabled = true, TurbulenceNoiseStrength = turb, TurbulenceNoiseScale = 2.2f, TurbulenceNoiseSpeedRandom = 1.5f, TurbulenceInfluenceMin = 0.03f, TurbulenceInfluenceMax = 0.12f,
            AngleMin = 0, AngleMax = 360, AngularVelocityMin = -40, AngularVelocityMax = 40,
        };
        var mat = new StandardMaterial3D
        {
            AlbedoTexture = FlakeTexture(), BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles, BillboardKeepScale = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = new Color(1f, 1f, 1f, alpha), DisableFog = false,
            ShadingMode = Night ? BaseMaterial3D.ShadingModeEnum.PerPixel : BaseMaterial3D.ShadingModeEnum.Unshaded,
            DistanceFadeMode = BaseMaterial3D.DistanceFadeModeEnum.PixelAlpha, DistanceFadeMinDistance = near ? 0.8f : 0.3f, DistanceFadeMaxDistance = near ? 3.5f : 1.2f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        if (Night) { mat.EmissionEnabled = true; mat.Emission = new Color("8FA6E0"); mat.EmissionEnergyMultiplier = 0.5f; mat.Roughness = 1f; }
        var p = new GpuParticles3D
        {
            Name = name, Amount = amount, Lifetime = life, Preprocess = life, ProcessMaterial = proc, DrawPass1 = new QuadMesh { Size = new Vector2(0.1f, 0.1f), Material = mat },
            LocalCoords = false, VisibilityAabb = new Aabb(-box - new Vector3(20, 40, 20), (box + new Vector3(20, 40, 20)) * 2), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        world.AddChild(p);
        _snowLayers.Add((p, near ? new Vector3(0, 1, 0) : new Vector3(0, 14, 0)));
    }

    public void Apply(Camera3D cam) => cam.Environment = Env;

    /// <summary>Per frame: snow follows the camera, the light pool hops to the nearest sites.</summary>
    public void Update(Vector3 cam, double now)
    {
        foreach (var (sp, off) in _snowLayers) sp.GlobalPosition = cam + off;
        // a high camera looks across a lot of air: thin the fog so aerial views keep their colour
        float baseD = Night ? 0.0013f : 0.0005f;
        Env.FogDensity = baseD * Mathf.Clamp(1f - (cam.Y - 40f) / 160f, 0.3f, 1f);
        if (now - _poolAt < 0.2 && (cam - _poolCam).LengthSquared() < 9f) return;
        _poolAt = now; _poolCam = cam;
        var sites = _scene.Sites;
        // the PoolSize nearest sites within 70 m
        var best = new List<(float D, int I)>();
        for (int i = 0; i < sites.Count; i++)
        {
            float d = (sites[i].Pos - cam).LengthSquared();
            if (d > 70f * 70f) continue;
            best.Add((d, i));
        }
        best.Sort((a, b) => a.D.CompareTo(b.D));
        for (int k = 0; k < _pool.Count; k++)
        {
            var l = _pool[k];
            if (k < best.Count)
            {
                var s = sites[best[k].I];
                l.GlobalPosition = s.Pos; l.LightColor = s.Color; l.OmniRange = s.Range; l.LightEnergy = s.Energy * (Night ? 1.3f : 0.8f); l.Visible = true;
            }
            else { l.Visible = false; l.LightEnergy = 0; }
        }
    }
}
