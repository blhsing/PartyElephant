using System;
using Godot;
using PartyElephant.Core.Minigames;
using PartyElephant.Game.Minigames.Shared;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Light and air of the arena: an outdoor winter landscape late in the afternoon. A low sun (the key light, also the sky shader's sun),
/// a cool fill from the opposite sky, the procedural sky (pop_winter_sky: gradient, warm horizon band, drifting clouds, a pale moon) as
/// background, ambient and reflections, fog that takes the sky's colour toward the horizon, and the far landscape (PopBackdrop).
/// The Shake is a blizzard whirlwind out of the hills: a snow vortex over the arena, gusting snowfall, a whitened sky and thicker air.
/// </summary>
public sealed partial class PopArenaScene
{
    private ShaderMaterial _skyMat = null!;
    private float _ceilH;
    private float _gustAmt;

    /// <summary>Directions toward the sun (the key light) and the moon, shared by the sky shader and the far landscape.</summary>
    public static readonly Vector3 SunDir = new Vector3(-0.83f, 0.27f, -0.49f).Normalized();
    public static readonly Vector3 MoonDir = new Vector3(0.52f, 0.40f, -0.75f).Normalized();
    private static readonly Color FogCol = new("C9D3E6");

    /// <summary>The cameras' height limit above (x, z): a flat cap (the arena is open sky now; the cap keeps shots close to the action).</summary>
    public float CeilingAt(float x, float z) => _ceilH;

    private void BuildEnvironment()
    {
        float R = Radius;
        _ceilH = MathF.Max(34f, R * 0.55f) - 0.6f;

        // ---- light: a low late-afternoon sun as the key (long warm shadows on the snow), a cool sky fill so shadows read blue
        Sun = new DirectionalLight3D
        {
            Name = "Sun", LightColor = new Color("FFD2A0"), LightEnergy = 1.6f, ShadowEnabled = true,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits, DirectionalShadowMaxDistance = MathF.Min(150f, R * 1.9f),
            DirectionalShadowSplit1 = 0.28f, ShadowBias = 0.04f, ShadowNormalBias = 1.2f, ShadowBlur = 1.6f, LightAngularDistance = 0.8f,
            LightCullMask = 0xFFFFF,
        };
        Root.AddChild(Sun);
        Sun.LookAtFromPosition(Vector3.Zero, -SunDir, Vector3.Up);
        var fill = new DirectionalLight3D { Name = "Fill", LightColor = new Color("94B2EE"), LightEnergy = 0.34f, ShadowEnabled = false, SkyMode = DirectionalLight3D.SkyModeEnum.LightOnly };
        Root.AddChild(fill);
        fill.LookAtFromPosition(Vector3.Zero, -new Vector3(0.6f, 0.55f, 0.55f).Normalized(), Vector3.Up);

        // ---- environment: the winter sky as background, ambient and reflections; ACES, glow, SSAO, fog toward the horizon
        _skyMat = new ShaderMaterial { Shader = Mg.Shader("pop_winter_sky") };
        _skyMat.SetShaderParameter("moon_dir", MoonDir);
        Env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = _skyMat, ProcessMode = Sky.ProcessModeEnum.Incremental, RadianceSize = Sky.RadianceSizeEnum.Size256 },
            AmbientLightSource = Godot.Environment.AmbientSource.Sky,
            AmbientLightColor = new Color("8FA4D6"),
            AmbientLightSkyContribution = 0.75f,
            AmbientLightEnergy = 0.7f,
            ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
            TonemapMode = Godot.Environment.ToneMapper.Aces,
            TonemapExposure = 1.0f,
            TonemapWhite = 6f,
            GlowEnabled = true, GlowIntensity = 0.7f, GlowStrength = 0.9f, GlowBloom = 0.06f, GlowHdrThreshold = 1.1f,
            SsaoEnabled = true, SsaoRadius = 2.2f, SsaoIntensity = 1.6f, SsaoPower = 1.6f, SsaoDetail = 0.5f,
            FogEnabled = true, FogLightColor = FogCol, FogDensity = 0.0011f, FogSkyAffect = 0.0f, FogAerialPerspective = 0.55f,
            FogSunScatter = 0.12f,
            AdjustmentEnabled = true, AdjustmentContrast = 1.05f, AdjustmentSaturation = 1.08f,
        };

        BuildBackdrop();
        BuildWhirlwind();

        // a few real lights: the tree, the gingerbread house window
        void Omni(string name, Vector3 p, Color c, float e, float range)
        {
            Root.AddChild(new OmniLight3D { Name = name, Position = p, LightColor = c, LightEnergy = e, OmniRange = range, OmniAttenuation = 1.4f, ShadowEnabled = false, LightSpecular = 0.4f });
        }
        Omni("TreeGlow", new Vector3(0, 11, 0), new Color("FFC77A"), 2.0f, 34);
        if (Radius > 50) Omni("HouseGlow", new Vector3(0, 8f, -41f), new Color("FF9A3A"), 2.2f, 24);
        _updaters.Add(UpdateWeather);
    }

    /// <summary>The blizzard whirlwind (the Shake): a translucent vortex of blown snow standing over the arena, turning.</summary>
    private MeshInstance3D _whirl = null!;
    private ShaderMaterial _whirlMat = null!;

    private void BuildWhirlwind()
    {
        float R = Radius;
        // an open funnel: wide at the top, narrowing toward the ground, three nested walls for depth
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const int Seg = 64, Rows = 10;
        for (int wall = 0; wall < 3; wall++)
        {
            float k = 0.62f + 0.19f * wall, top = 26f + wall * 6f;
            for (int j = 0; j < Rows; j++)
                for (int i = 0; i < Seg; i++)
                {
                    Vector3 P(int ii, int jj)
                    {
                        float v = (float)jj / Rows, a = MathF.Tau * ii / Seg, r = R * k * (0.55f + 0.45f * v * v);
                        return new Vector3(MathF.Sin(a) * r, v * top, -MathF.Cos(a) * r);
                    }
                    Vector2 U(int ii, int jj) => new((float)ii / Seg * 3f + wall * 0.37f, (float)jj / Rows);
                    var p00 = P(i, j); var p10 = P(i + 1, j); var p01 = P(i, j + 1); var p11 = P(i + 1, j + 1);
                    void V(Vector3 p, Vector2 uv) { st.SetUV(uv); st.SetColor(new Color(1, 1, 1, wall / 2f)); st.AddVertex(p); }
                    V(p00, U(i, j)); V(p10, U(i + 1, j)); V(p11, U(i + 1, j + 1));
                    V(p00, U(i, j)); V(p11, U(i + 1, j + 1)); V(p01, U(i, j + 1));
                }
        }
        _whirlMat = new ShaderMaterial { Shader = Mg.Shader("pop_whirl"), RenderPriority = 2 };
        _whirl = new MeshInstance3D { Name = "Whirlwind", Mesh = st.Commit(), MaterialOverride = _whirlMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false, Layers = PopLayers.World };
        _geo.AddChild(_whirl);
    }

    private void UpdateWeather(PopFrame f, double age, double dt)
    {
        float target = f.Sk > 0.01f ? 1f : 0f;
        _gustAmt = Mathf.MoveToward(_gustAmt, target, (float)dt * (target > 0 ? 0.9f : 0.5f));
        _shakeAmt = Mathf.MoveToward(_shakeAmt, target, (float)dt * 2f);
        float g = Mg.Smooth(_gustAmt), t = (float)age;
        _whirl.Visible = g > 0.01f;
        if (_whirl.Visible)
        {
            _whirlMat.SetShaderParameter("amount", g);
            _whirl.Rotation = new Vector3(0, -t * 0.55f, 0);
        }
        _skyMat.SetShaderParameter("gust", g * 0.8f);
        Env.FogDensity = 0.0011f + g * 0.0042f;
        Env.FogLightColor = FogCol.Lerp(new Color("DCE3EE"), g);
        Sun.LightEnergy = 1.6f - 0.6f * g;
        // the snowfall: a light breeze, swirling round the arena in the gust
        float sw = t * 0.9f;
        var swirl = new Vector3(MathF.Cos(sw), 0f, MathF.Sin(sw)) * 7f;
        Snow.SetWind(new Vector3(0.55f, 0f, 0.2f).Lerp(swirl + new Vector3(0, 0.6f, 0), g));
    }
}
