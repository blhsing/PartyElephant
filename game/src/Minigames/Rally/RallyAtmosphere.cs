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
    private GpuParticles3D? _snow;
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
            SkyTopColor = night ? new Color("0C1236") : new Color("4F86C6"),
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
            AmbientLightEnergy = night ? 0.9f : 0.75f,
            ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
            TonemapMode = Godot.Environment.ToneMapper.Filmic,
            TonemapExposure = night ? 1.05f : 0.95f,
            TonemapWhite = 6f,
            FogEnabled = true,
            FogLightColor = night ? new Color("2B3868") : new Color("D3E3F5"),
            FogDensity = night ? 0.0013f : 0.00085f,
            FogSkyAffect = 0f,
            FogAerialPerspective = 0.2f,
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
            LightEnergy = night ? 0.8f : 1.35f,
            ShadowEnabled = Shadows,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits,
            DirectionalShadowMaxDistance = 150f,
            DirectionalShadowSplit1 = 0.28f,
            ShadowBias = 0.06f,
            ShadowNormalBias = 1.6f,
            ShadowBlur = 1.4f,
        };
        var toLight = night ? new Vector3(0.35f, 0.8f, 0.5f) : new Vector3(-0.5f, 0.68f, 0.52f);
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
            var proc = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
                EmissionBoxExtents = new Vector3(70, 24, 70),
                Direction = new Vector3(0.2f, -1f, 0.1f),
                Spread = 12f,
                InitialVelocityMin = 3.2f, InitialVelocityMax = 5.2f,
                Gravity = new Vector3(0.4f, -0.6f, 0.2f),
                ScaleMin = 0.5f, ScaleMax = 1.3f,
                TurbulenceEnabled = true, TurbulenceNoiseStrength = 0.6f, TurbulenceNoiseScale = 3f, TurbulenceInfluenceMin = 0.02f, TurbulenceInfluenceMax = 0.07f,
            };
            var mat = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles, AlbedoColor = new Color(1f, 1f, 1f, 0.9f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha, VertexColorUseAsAlbedo = false, DisableFog = false,
            };
            _snow = new GpuParticles3D
            {
                Name = "Snowfall", Amount = Night ? 2600 : 1800, Lifetime = 9, Preprocess = 9, ProcessMaterial = proc, DrawPass1 = new QuadMesh { Size = new Vector2(0.14f, 0.14f), Material = mat },
                LocalCoords = false, VisibilityAabb = new Aabb(new Vector3(-90, -40, -90), new Vector3(180, 80, 180)), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            world.AddChild(_snow);
        }
    }

    public void Apply(Camera3D cam) => cam.Environment = Env;

    /// <summary>Per frame: snow follows the camera, the light pool hops to the nearest sites.</summary>
    public void Update(Vector3 cam, double now)
    {
        if (_snow is not null) _snow.GlobalPosition = cam + new Vector3(0, 14, 0);
        // a high camera looks across a lot of air: thin the fog so aerial views keep their colour
        float baseD = Night ? 0.0013f : 0.00085f;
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
