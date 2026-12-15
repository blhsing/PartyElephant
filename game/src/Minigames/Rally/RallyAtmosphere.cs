using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PartyElephant.Core;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Light and air of the rally world: the sun (or the moon, night variant), the sky dome colours, ambient light and reflections from a
/// procedural sky, exponential fog toward the horizon colour, a modest bloom on the HDR parts (fairy lights, lamps, windows, boost pads),
/// falling snow around the camera and a small pool of real omni lights that hop to the warm light sites nearest the camera
/// (lamp posts, cottage windows, tunnel lamps), so a few dozen sources look like hundreds without a per-light cost.
/// Three times of day (setting <c>rallyTimeOfDay</c>): day and night are fixed looks; the sunset run blends four looks (<see cref="Look"/>:
/// afternoon = the day look, golden hour, blue hour, night = the night look) by the race's light (<see cref="SetDusk"/>, from
/// <c>RallyFrame.Dk</c>), and fades the night lights in (the light pool, prop and glow-strip emission, the kart headlights) during the final lap.
/// </summary>
public sealed class RallyAtmosphere
{
    public const int PoolSize = 8;
    public bool Night { get; }
    /// <summary>The sunset run: the look follows <see cref="SetDusk"/>.</summary>
    public bool Sunset { get; }
    public DirectionalLight3D Sun { get; }
    public Godot.Environment Env { get; }
    private readonly List<OmniLight3D> _pool = new();
    private readonly RallyTrackScene _scene;
    private double _poolAt = -1;
    private Vector3 _poolCam = new(1e9f, 0, 0);
    private readonly ProceduralSkyMaterial _skyProc;
    private ShaderMaterial? _dome;
    private readonly List<StandardMaterial3D> _flakeMats = new();

    public static bool Shadows = !Args.Has("rally-no-shadow");
    public static bool Snowfall = !Args.Has("rally-no-snow");

    public Color Horizon { get; private set; }
    /// <summary>The blend shown now, 0 afternoon .. 1 night (sunset run; 0 for day, 1 for night).</summary>
    public float Dusk { get; private set; }
    /// <summary>Share of the night lights on, 0..1 (the night variant: 1).</summary>
    public float Lamps { get; private set; }

    /// <summary>Every parameter the time of day changes.</summary>
    public readonly record struct Look(
        Color Horizon, Color SkyTop, Color SkyHorizon, Color GroundBottom, Color GroundHorizon, float SkyEnergy, float Ambient, float Exposure,
        Color Fog, float FogDensity, float Glow, float GlowThreshold, Color SunColor, float SunEnergy, Vector3 ToLight,
        Color DomeTop, Color DomeMid, Color DomeBottom, float Stars, float Aurora, float SunGlow, Color SunGlowColor,
        Color Snow, Color Shade, Color Flake)
    {
        public static Look Lerp(in Look a, in Look b, float t) => new(
            a.Horizon.Lerp(b.Horizon, t), a.SkyTop.Lerp(b.SkyTop, t), a.SkyHorizon.Lerp(b.SkyHorizon, t), a.GroundBottom.Lerp(b.GroundBottom, t),
            a.GroundHorizon.Lerp(b.GroundHorizon, t), Mathf.Lerp(a.SkyEnergy, b.SkyEnergy, t), Mathf.Lerp(a.Ambient, b.Ambient, t), Mathf.Lerp(a.Exposure, b.Exposure, t),
            a.Fog.Lerp(b.Fog, t), Mathf.Lerp(a.FogDensity, b.FogDensity, t), Mathf.Lerp(a.Glow, b.Glow, t), Mathf.Lerp(a.GlowThreshold, b.GlowThreshold, t),
            a.SunColor.Lerp(b.SunColor, t), Mathf.Lerp(a.SunEnergy, b.SunEnergy, t), a.ToLight.Lerp(b.ToLight, t).Normalized(),
            a.DomeTop.Lerp(b.DomeTop, t), a.DomeMid.Lerp(b.DomeMid, t), a.DomeBottom.Lerp(b.DomeBottom, t), Mathf.Lerp(a.Stars, b.Stars, t), Mathf.Lerp(a.Aurora, b.Aurora, t),
            Mathf.Lerp(a.SunGlow, b.SunGlow, t), a.SunGlowColor.Lerp(b.SunGlowColor, t), a.Snow.Lerp(b.Snow, t), a.Shade.Lerp(b.Shade, t), a.Flake.Lerp(b.Flake, t));
    }

    // a low afternoon sun (about 26 degrees) so the drifts and banks cast long soft shadows and read as relief; the moon is a little higher
    private static readonly Vector3 SunAfternoon = new(-0.72f, 0.44f, 0.52f), SunGolden = new(-0.76f, 0.15f, 0.55f), SunSet = new(-0.74f, 0.035f, 0.6f), Moon = new(0.45f, 0.55f, 0.55f);

    /// <summary>The day variant (and the sunset run's afternoon).</summary>
    public static readonly Look DayLook = new(
        new("D8E6F6"), new("3F78BE"), new("DCE8F5"), new("C6D4EA"), new("DCE8F5"), 1.0f, 0.5f, 0.88f,
        new("D3E3F5"), 0.0005f, 0.7f, 1.15f, new("FFE9CF"), 1.7f, SunAfternoon.Normalized(),
        new("3F7BC6"), new("A7C8EC"), new("D8E6F6"), 0f, 0f, 0f, new("FFD9A0"),
        new(0.93f, 0.96f, 1.0f), new(0.62f, 0.72f, 0.92f), new(1f, 1f, 1f));
    /// <summary>Golden hour: a low warm sun, long shadows, an orange and pink sky, warm fog.</summary>
    public static readonly Look GoldenLook = new(
        new("F2BC93"), new("4F68AE"), new("F6BF92"), new("C9A7A6"), new("F2B790"), 0.95f, 0.46f, 0.92f,
        new("EDB696"), 0.0007f, 0.8f, 1.05f, new("FFB466"), 1.55f, SunGolden.Normalized(),
        new("4C5FA8"), new("E79C86"), new("FFC48C"), 0f, 0f, 1f, new("FFB25A"),
        new(1.0f, 0.89f, 0.80f), new(0.60f, 0.55f, 0.76f), new(1f, 0.9f, 0.8f));
    /// <summary>Blue hour: the sun just under the horizon, an afterglow low in the west, the first stars.</summary>
    public static readonly Look BlueLook = new(
        new("6E5E92"), new("1B2560"), new("9A7393"), new("2E3266"), new("7E6690"), 0.7f, 0.8f, 1.0f,
        new("5C5486"), 0.0011f, 0.95f, 0.95f, new("C49BB8"), 0.6f, SunSet.Normalized(),
        new("121A4E"), new("4A3F84"), new("D9866C"), 0.55f, 0.3f, 0.55f, new("FF8A5A"),
        new(0.80f, 0.78f, 0.90f), new(0.42f, 0.42f, 0.68f), new(0.72f, 0.7f, 0.86f));
    /// <summary>The night variant (and the sunset run's final lap).</summary>
    public static readonly Look NightLook = new(
        new("2C3A6E"), new("0C1236"), new("34417C"), new("1B2350"), new("34417C"), 0.55f, 0.9f, 1.05f,
        new("2B3868"), 0.0013f, 1.0f, 0.9f, new("8FA6FF"), 0.8f, Moon.Normalized(),
        new("070B2A"), new("1B2660"), new("3A4A8C"), 1.3f, 1.1f, 0f, new("FF8A5A"),
        new("B8C6EA"), new("5C6BA8"), new(0.62f, 0.68f, 0.86f));

    /// <summary>The look at blend <paramref name="d"/> (0 afternoon, 0.5 golden hour, 0.78 blue hour, 1 night).</summary>
    public static Look At(float d)
    {
        d = Mathf.Clamp(d, 0f, 1f);
        static float S(float x) => x * x * (3 - 2 * x);
        if (d <= 0.5f) return Look.Lerp(DayLook, GoldenLook, S(d / 0.5f));
        if (d <= 0.78f) return Look.Lerp(GoldenLook, BlueLook, S((d - 0.5f) / 0.28f));
        return Look.Lerp(BlueLook, NightLook, S((d - 0.78f) / 0.22f));
    }

    private Look _look;

    public RallyAtmosphere(RallyTrackScene scene, RallyTimeOfDay tod)
    {
        _scene = scene; Night = tod == RallyTimeOfDay.Night; Sunset = tod == RallyTimeOfDay.Sunset;
        Dusk = Night ? 1f : 0f;
        Lamps = Night ? 1f : 0f;
        _look = Night ? NightLook : DayLook;
        var l = _look;
        Horizon = l.Horizon;
        _skyProc = new ProceduralSkyMaterial
        {
            SkyTopColor = l.SkyTop, SkyHorizonColor = l.SkyHorizon, GroundBottomColor = l.GroundBottom, GroundHorizonColor = l.GroundHorizon,
            SkyEnergyMultiplier = l.SkyEnergy,
        };
        Env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = Horizon,
            // the sunset run changes the sky now and then: its radiance is rebuilt over a few frames instead of in one
            Sky = new Sky { SkyMaterial = _skyProc, ProcessMode = Sunset ? Sky.ProcessModeEnum.Incremental : Sky.ProcessModeEnum.Automatic },
            AmbientLightSource = Godot.Environment.AmbientSource.Sky,
            AmbientLightEnergy = l.Ambient,
            ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
            TonemapMode = Godot.Environment.ToneMapper.Filmic,
            TonemapExposure = l.Exposure,
            TonemapWhite = 6f,
            FogEnabled = true,
            FogLightColor = l.Fog,
            FogDensity = l.FogDensity,
            FogSkyAffect = 0f,
            FogAerialPerspective = 0.1f,
            GlowEnabled = true,
            GlowIntensity = l.Glow,
            GlowStrength = 1.0f,
            GlowBloom = 0.06f,
            GlowHdrThreshold = l.GlowThreshold,
            GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Screen,
            AdjustmentEnabled = true,
            AdjustmentSaturation = 1.12f,
            AdjustmentContrast = 1.05f,
        };
        Env.SetGlowLevel(2, 0.8f); Env.SetGlowLevel(3, 1f); Env.SetGlowLevel(4, 0.6f);
        Sun = new DirectionalLight3D
        {
            Name = "Sun",
            LightColor = l.SunColor,
            LightEnergy = l.SunEnergy,
            ShadowEnabled = Shadows,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits,
            DirectionalShadowMaxDistance = 150f,
            DirectionalShadowSplit1 = 0.28f,
            ShadowBias = 0.06f,
            ShadowNormalBias = 1.6f,
            ShadowBlur = 1.4f,
            // light only: no sun/moon disc in the reflection sky (the procedural one above; the sky on screen is the mg_sky dome), so glossy ice
            // never mirrors one. --rally-sky-disc puts it back (test switch)
            SkyMode = Args.Has("rally-sky-disc") ? DirectionalLight3D.SkyModeEnum.LightAndSky : DirectionalLight3D.SkyModeEnum.LightOnly,
            // the blob itself was this light's direct GGX highlight on near-mirror ice (A/B: gone at 0): a softer specular plus the roughness floor in
            // rally_world keep a glint without the blow-out. --rally-sun-spec=X overrides (test switch)
            LightSpecular = (float)(Args.Seconds("rally-sun-spec") ?? 0.2),
        };
        Sun.LookAtFromPosition(Vector3.Zero, -l.ToLight, Vector3.Up);
        // the props' lamps and the glow strips: full in the day and night variants, off-ish in the sunset run until the lights come on
        RallyProps.SetLampLevel(Sunset ? LampEmission(0f) : 1f);
        _scene.SetGlowLevel(Sunset ? LampEmission(0f) : 1f);
    }

    /// <summary>Emission of the prop lamps, windows and glow strips at lamp level <paramref name="lamps"/> (they never go fully dark: unlit bulbs still have a colour).</summary>
    private static float LampEmission(float lamps) => Mathf.Lerp(0.18f, 1f, lamps);

    /// <summary>Colours of the sky dome (shader mg_sky) for the day or night variant (the sunset run: the current blend).</summary>
    public ShaderMaterial SkyMaterial()
    {
        var m = Mg.Mat("mg_sky", ("horizon", -0.08f));
        _dome = m;
        ApplyDome(_look);
        return m;
    }

    private void ApplyDome(in Look l)
    {
        if (_dome is not { } m) return;
        m.SetShaderParameter("top", l.DomeTop); m.SetShaderParameter("mid", l.DomeMid); m.SetShaderParameter("bottom", l.DomeBottom);
        m.SetShaderParameter("stars", l.Stars); m.SetShaderParameter("aurora", l.Aurora);
        m.SetShaderParameter("sun_glow", l.SunGlow);
        if (l.SunGlow > 0) { m.SetShaderParameter("sun_dir", l.ToLight); m.SetShaderParameter("sun_col", l.SunGlowColor); }
    }

    private float _skyDusk = -1f;

    /// <summary>Sunset run: shows the light <paramref name="d"/> (0 afternoon .. 1 night). Cheap per call (fog, sun, glow, dome, snow colour, lamps);
    /// the procedural sky (ambient light and reflections, rebuilt by the engine on a change) only follows every 0.02 of the blend.</summary>
    public void SetDusk(float d)
    {
        if (!Sunset) return;
        d = Mathf.Clamp(d, 0f, 1f);
        Dusk = d;
        Lamps = (float)JingleRally.LampLevel(d);
        var l = _look = At(d);
        Horizon = l.Horizon;
        Env.BackgroundColor = l.Horizon;
        Env.AmbientLightEnergy = l.Ambient;
        Env.TonemapExposure = l.Exposure;
        Env.FogLightColor = l.Fog;
        Env.GlowIntensity = l.Glow;
        Env.GlowHdrThreshold = l.GlowThreshold;
        Sun.LightColor = l.SunColor;
        Sun.LightEnergy = l.SunEnergy;
        Sun.LookAtFromPosition(Vector3.Zero, -l.ToLight, Vector3.Up);
        ApplyDome(l);
        _scene.SetSnowColours(l.Snow, l.Shade);
        foreach (var fm in _flakeMats) fm.AlbedoColor = new Color(l.Flake, fm.AlbedoColor.A);
        RallyProps.SetLampLevel(LampEmission(Lamps));
        _scene.SetGlowLevel(LampEmission(Lamps));
        if (Math.Abs(d - _skyDusk) >= 0.02f || (d >= 1f && _skyDusk < 1f))
        {
            _skyDusk = d;
            _skyProc.SkyTopColor = l.SkyTop; _skyProc.SkyHorizonColor = l.SkyHorizon;
            _skyProc.GroundBottomColor = l.GroundBottom; _skyProc.GroundHorizonColor = l.GroundHorizon;
            _skyProc.SkyEnergyMultiplier = l.SkyEnergy;
        }
        _poolAt = -1;      // re-light the pool now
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
            // two layers that follow the camera: fine dust and sparse fluffy clumps (no bokeh blobs in front of the lens: everything fades out within 3 m)
            AddSnowLayer(world, "SnowDust", Night ? 2200 : 1500, new Vector3(70, 24, 70), 0.07f, 0.15f, 3.0f, 5.0f, 0.55f, 0.95f, 10f, false);
            AddSnowLayer(world, "SnowFluff", Night ? 320 : 220, new Vector3(60, 22, 60), 0.28f, 0.55f, 1.4f, 2.6f, 0.9f, 0.7f, 14f, false);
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

    /// <summary>The soft round sprite of the snowflakes (also the kart headlight flares).</summary>
    public static Texture2D Flake => FlakeTexture();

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
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = new Color(_look.Flake, alpha), DisableFog = false,
            ShadingMode = Night ? BaseMaterial3D.ShadingModeEnum.PerPixel : BaseMaterial3D.ShadingModeEnum.Unshaded,
            DistanceFadeMode = BaseMaterial3D.DistanceFadeModeEnum.PixelAlpha, DistanceFadeMinDistance = 1.2f, DistanceFadeMaxDistance = 3.2f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        if (Night) { mat.AlbedoColor = new Color(1f, 1f, 1f, alpha); mat.EmissionEnabled = true; mat.Emission = new Color("8FA6E0"); mat.EmissionEnergyMultiplier = 0.5f; mat.Roughness = 1f; }
        else if (Sunset) _flakeMats.Add(mat);
        var p = new GpuParticles3D
        {
            Name = name, Amount = amount, Lifetime = life, Preprocess = life, ProcessMaterial = proc, DrawPass1 = new QuadMesh { Size = new Vector2(0.1f, 0.1f), Material = mat },
            LocalCoords = false, VisibilityAabb = new Aabb(-box - new Vector3(20, 40, 20), (box + new Vector3(20, 40, 20)) * 2), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        world.AddChild(p);
        _snowLayers.Add((p, near ? new Vector3(0, 1, 0) : new Vector3(0, 14, 0)));
    }

    public void Apply(Camera3D cam) => cam.Environment = Env;

    /// <summary>Energy factor of the warm light pool: the day variant keeps a little warmth at the lamps, the night variant more; the sunset run
    /// has them off until the lamps come on, then fades them up to the night's.</summary>
    private float PoolFactor => Sunset ? 1.3f * Lamps : Night ? 1.3f : 0.8f;

    /// <summary>Per frame: snow follows the camera, the light pool hops to the nearest sites.</summary>
    public void Update(Vector3 cam, double now)
    {
        foreach (var (sp, off) in _snowLayers) sp.GlobalPosition = cam + off;
        // a high camera looks across a lot of air: thin the fog so aerial views keep their colour
        Env.FogDensity = _look.FogDensity * Mathf.Clamp(1f - (cam.Y - 40f) / 160f, 0.3f, 1f);
        if (now - _poolAt < 0.2 && (cam - _poolCam).LengthSquared() < 9f) return;
        _poolAt = now; _poolCam = cam;
        float factor = PoolFactor;
        if (factor < 0.01f)
        {
            foreach (var l in _pool) { l.Visible = false; l.LightEnergy = 0; }
            return;
        }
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
                l.GlobalPosition = s.Pos; l.LightColor = s.Color; l.OmniRange = s.Range; l.LightEnergy = s.Energy * factor; l.Visible = true;
            }
            else { l.Visible = false; l.LightEnergy = 0; }
        }
    }
}
