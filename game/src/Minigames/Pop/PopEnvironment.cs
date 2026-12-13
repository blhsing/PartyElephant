using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Core.Minigames;
using PartyElephant.Game.Minigames.Shared;

namespace PartyElephant.Game.Minigames;

public sealed partial class PopArenaScene
{
    private ShaderMaterial _glassMat = null!;
    private Node3D _hand = null!;
    private float _domeH, _domeR;
    private float _handAmt;

    /// <summary>Height of the glass ceiling above (x, z) (for icicles and press rods).</summary>
    public float CeilingAt(float x, float z)
    {
        float r = MathF.Sqrt(x * x + z * z) / _domeR;
        return _domeH * MathF.Sqrt(MathF.Max(0.02f, 1f - r * r)) - 0.6f;
    }

    private void BuildEnvironment()
    {
        float R = Radius;
        _domeR = R + 2.6f;
        _domeH = MathF.Max(34f, R * 0.55f);

        // ---- light: a warm lamp as the key (long shadows on the snow), a cool fill so shadows read blue
        Sun = new DirectionalLight3D
        {
            Name = "Lamp", LightColor = new Color("FFD9A6"), LightEnergy = 1.55f, ShadowEnabled = true, RotationDegrees = new Vector3(-38, -52, 0),
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits, DirectionalShadowMaxDistance = MathF.Min(150f, R * 1.9f),
            DirectionalShadowSplit1 = 0.28f, ShadowBias = 0.04f, ShadowNormalBias = 1.2f, ShadowBlur = 1.6f, LightAngularDistance = 0.8f,
            LightCullMask = 0xFFFFF,
        };
        Root.AddChild(Sun);
        var fill = new DirectionalLight3D { Name = "Fill", LightColor = new Color("8FB0FF"), LightEnergy = 0.38f, ShadowEnabled = false, RotationDegrees = new Vector3(-24, 128, 0) };
        Root.AddChild(fill);

        // ---- environment: the living room as sky (reflections in ice and glass), cool ambient, ACES, glow, SSAO, a breath of fog
        var skyMat = new ShaderMaterial { Shader = Mg.Shader("pop_room_sky") };
        Env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = skyMat, ProcessMode = Sky.ProcessModeEnum.Incremental, RadianceSize = Sky.RadianceSizeEnum.Size256 },
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color("7E96D6"),
            AmbientLightEnergy = 0.62f,
            ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
            TonemapMode = Godot.Environment.ToneMapper.Aces,
            TonemapExposure = 1.05f,
            TonemapWhite = 6f,
            GlowEnabled = true, GlowIntensity = 0.7f, GlowStrength = 0.9f, GlowBloom = 0.06f, GlowHdrThreshold = 1.1f,
            SsaoEnabled = true, SsaoRadius = 2.2f, SsaoIntensity = 1.6f, SsaoPower = 1.6f, SsaoDetail = 0.5f,
            FogEnabled = true, FogLightColor = new Color("8FA6D8"), FogDensity = 0.0016f, FogSkyAffect = 0.15f, FogAerialPerspective = 0.1f,
            AdjustmentEnabled = true, AdjustmentContrast = 1.06f, AdjustmentSaturation = 1.12f,
        };

        BuildDome();
        BuildMantel();
        BuildHand();

        // a few real lights: the tree, the gingerbread house window
        void Omni(string name, Vector3 p, Color c, float e, float range)
        {
            Root.AddChild(new OmniLight3D { Name = name, Position = p, LightColor = c, LightEnergy = e, OmniRange = range, OmniAttenuation = 1.4f, ShadowEnabled = false, LightSpecular = 0.4f });
        }
        Omni("TreeGlow", new Vector3(0, 11, 0), new Color("FFC77A"), 2.0f, 34);
        if (Radius > 50) Omni("HouseGlow", new Vector3(0, 8f, -41f), new Color("FF9A3A"), 2.2f, 24);
    }

    private void BuildDome()
    {
        float R = Radius;
        _glassMat = new ShaderMaterial { Shader = Mg.Shader("pop_glass"), RenderPriority = 3 };
        var hemi = new SphereMesh { Radius = 1f, Height = 1f, IsHemisphere = true, RadialSegments = 64, Rings = 24 };
        var dome = AddMi(_geo, "GlassDome", hemi, _glassMat, shadow: false);
        dome.Scale = new Vector3(_domeR, _domeH, _domeR);
        _glassMat.SetShaderParameter("frost_height", 4.5f + R * 0.04f);

        // the collar the glass sits in: glossy dark mahogany with a brass bead
        var m = new MgMesh();
        Vector2[] prof = [new(R - 0.05f, 0f), new(R - 0.05f, 0.4f), new(R + 0.3f, 0.75f), new(R + 1.2f, 0.85f), new(R + 2.4f, 0.5f), new(R + 3.4f, 0.02f)];
        m.Lathe(prof, Vector3.Zero, new Color("5A2E1E"), 96, flip: false);
        AddMi(_geo, "DomeCollar", m.Build(), PbrLib.Mat("polishedWalnutWood", true, true, Colors.White));
        var brass = new MgMesh();
        brass.Torus(0.12f, 0.34f, new Vector3(0, 0.82f, 0), new Color("E3B04B"), null, 96, 8);
        var bm = brass.Build();
        var inst = AddMi(_geo, "BrassBead", bm, PbrLib.Mat("paintedBrassPole", true, true, Colors.White), shadow: false);
        inst.Scale = new Vector3(R + 1.0f, 1f, R + 1.0f);
        inst.Scale = new Vector3(1, 1, 1);
        var bead = new MgMesh();
        bead.Torus(0.11f, R + 1.0f, new Vector3(0, 0.88f, 0), new Color("E3B04B"), null, 96, 8);
        inst.Mesh = bead.Build();
    }

    private void BuildMantel()
    {
        float R = Radius;
        // the polished walnut mantelpiece the globe stands on
        float half = R + 22f;
        var slab = new MgMesh();
        slab.Box(new Vector3(half * 2, 3f, half * 2), new Vector3(0, -1.55f, 0), Colors.White);
        var mantel = AddMi(_geo, "Mantelpiece", slab.Build(), PbrLib.Mat("polishedWalnutWood", true, true, Colors.White), shadow: false);
        _ = mantel;
        // lace runner: a cream doily under the globe with a scalloped edge
        var lace = new MgMesh();
        var cream = new Color("F3E9D8");
        int seg = 120;
        float rr = R + 8.5f;
        Vector3 P(int i, float r, float y) { float a = MathF.Tau * i / seg; return new Vector3(MathF.Sin(a) * r, y, -MathF.Cos(a) * r); }
        for (int i = 0; i < seg; i++)
        {
            int j = i + 1;
            float s0 = rr + 1.1f * MathF.Abs(MathF.Sin(i * MathF.Tau / seg * 18f)), s1 = rr + 1.1f * MathF.Abs(MathF.Sin(j * MathF.Tau / seg * 18f));
            lace.Quad(P(i, R + 3.2f, 0.01f), P(j, R + 3.2f, 0.01f), P(j, s1, 0.01f), P(i, s0, 0.01f), cream, false, Vector3.Up);
        }
        AddMi(_geo, "LaceRunner", lace.Build(), new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.95f, CullMode = BaseMaterial3D.CullModeEnum.Disabled }, shadow: false);
        // two candles and a stocking on the mantel for the "real object" feel (beyond the glass)
        var deco = new MgMesh();
        foreach (float sx in new[] { -1f, 1f })
        {
            var p = new Vector3(sx * (R + 14f), 0, -(R + 10f));
            deco.Cyl(0.7f, 0.7f, 5f, p + new Vector3(0, 2.5f, 0), new Color("F4EBDD"), 14);
        }
        AddMi(_geo, "Candles", deco.Build(), new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.6f }, shadow: false);
        var flame = new MgMesh();
        foreach (float sx in new[] { -1f, 1f }) flame.Sphere(0.5f, new Vector3(sx * (R + 14f), 5.5f, -(R + 10f)), new Color("FFD27A"), new Vector3(0.7f, 1.5f, 0.7f), 10);
        AddMi(_geo, "Flames", flame.Build(), new StandardMaterial3D { VertexColorUseAsAlbedo = true, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, EmissionEnabled = true, Emission = new Color("FFB347"), EmissionEnergyMultiplier = 3f }, shadow: false);
    }

    private void BuildHand()
    {
        // the giant hand that shakes the globe: appears beyond the dome during the Shake
        _hand = new Node3D { Name = "GiantHand", Visible = false };
        var skin = new MgMesh();
        var col = new Color("E9B79A");
        skin.Sphere(1f, new Vector3(0, 0, 0), col, new Vector3(9f, 4.5f, 10f), 20);       // palm
        for (int i = 0; i < 4; i++)
        {
            float x = -6f + i * 4f;
            float len = 12f - MathF.Abs(i - 1.5f) * 1.2f;
            skin.Capsule(1.6f, len, new Vector3(x, 1.5f, 11f + len * 0.35f), col, new Vector3(80, 0, 0));
        }
        skin.Capsule(1.7f, 9f, new Vector3(-10f, 0.5f, 4f), col, new Vector3(75, 0, 40));   // thumb
        skin.Sphere(1f, new Vector3(0, 0.5f, -8f), new Color("F2F2F0"), new Vector3(8f, 4f, 3f), 14);   // cuff
        var mat = PbrLib.Mat("softSkin", false, true, Colors.White);
        AddMi(_hand, "HandMesh", skin.Build(), mat, shadow: false);
        _hand.Scale = Vector3.One * (_domeR / 55f + 0.45f);
        _geo.AddChild(_hand);
        _updaters.Add(UpdateShake);
    }

    private void UpdateShake(PopFrame f, double age, double dt)
    {
        float target = f.Sk > 0.01f ? 1f : 0f;
        _handAmt = Mathf.MoveToward(_handAmt, target, (float)dt * 1.6f);
        _shakeAmt = Mathf.MoveToward(_shakeAmt, target, (float)dt * 2f);
        float a = _shakeAmt;
        if (a > 0.01f)
        {
            float t = (float)age;
            _geo.Position = new Vector3(MathF.Sin(t * 47f) * 0.18f, MathF.Sin(t * 53f + 1f) * 0.10f, MathF.Cos(t * 41f) * 0.18f) * a;
            _geo.RotationDegrees = new Vector3(MathF.Sin(t * 37f) * 0.7f, 0, MathF.Cos(t * 43f) * 0.7f) * a;
        }
        else { _geo.Position = Vector3.Zero; _geo.RotationDegrees = Vector3.Zero; }
        _hand.Visible = _handAmt > 0.02f;
        float e = Mg.Smooth(_handAmt);
        float d = (_domeR + 12f) + (1f - e) * 60f;
        _hand.Position = new Vector3(d * 0.2f, _domeH * 0.35f + MathF.Sin((float)age * 30f) * 0.5f * e, d);
        _hand.RotationDegrees = new Vector3(0, 180f + 12f, 0);
        _glassMat.SetShaderParameter("flash", MathF.Max(0, MathF.Sin((float)age * 14f)) * a * 0.8f);
        Snow.SetWind(new Vector3(0.55f + 4.5f * a, 0f, 0.2f + 1.5f * a));
    }
}
