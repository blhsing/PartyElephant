using System;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Kart headlights for the dark (the night variant and a sunset run's final lap), with no real lights: two warm flares on each kart's nose
/// (camera-facing sprites, bright enough to bloom) and a soft pool of light on the road ahead (an additive quad). All karts are two multimeshes,
/// so 36 karts cost two draw calls; <see cref="Level"/> 0 hides both.
/// </summary>
public sealed class RallyHeadlights
{
    private readonly MultiMeshInstance3D _flares, _pools;
    private readonly StandardMaterial3D _flareMat, _poolMat;
    private readonly int _n;
    public float Level { get; private set; } = -1f;

    public RallyHeadlights(Node3D world, int karts)
    {
        _n = karts;
        _flareMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            AlbedoTexture = RallyAtmosphere.Flake, BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled, BillboardKeepScale = true,
            NoDepthTest = false, DisableReceiveShadows = true, CullMode = BaseMaterial3D.CullModeEnum.Disabled, DisableFog = false,
            AlbedoColor = new Color(2.4f, 2.1f, 1.6f, 0f),
        };
        _poolMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            AlbedoTexture = PoolTexture(), DisableReceiveShadows = true, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            AlbedoColor = new Color(1f, 0.86f, 0.62f, 0f),
        };
        _flares = Mg.Multi(new QuadMesh { Size = new Vector2(0.9f, 0.9f) }, karts * 2, _flareMat, "HeadlightFlares");
        _pools = Mg.Multi(new PlaneMesh { Size = new Vector2(4.2f, 9f) }, karts, _poolMat, "HeadlightPools");
        foreach (var m in new[] { _flares, _pools }) { m.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off; m.Visible = false; world.AddChild(m); }
    }

    private static Texture2D PoolTexture()
    {
        // bright near the nose, fading forward and to the sides (UV y = 1 at the kart)
        var g = new Gradient();
        g.SetColor(0, new Color(1, 1, 1, 0.55f)); g.SetColor(1, new Color(1, 1, 1, 0f));
        g.AddPoint(0.45f, new Color(1, 1, 1, 0.22f));
        return new GradientTexture2D { Gradient = g, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 1.0f), FillTo = new Vector2(0.5f, 0.05f), Width = 64, Height = 128 };
    }

    /// <summary>Sets the brightness 0..1 (0 hides both multimeshes: no cost in daylight).</summary>
    public void SetLevel(float level)
    {
        level = Mathf.Clamp(level, 0f, 1f);
        if (Math.Abs(level - Level) < 0.004f) return;
        Level = level;
        bool on = level > 0.005f;
        _flares.Visible = on; _pools.Visible = on;
        _flareMat.AlbedoColor = new Color(2.4f, 2.1f, 1.6f, level);
        _poolMat.AlbedoColor = new Color(1f, 0.86f, 0.62f, 0.75f * level);
    }

    /// <summary>Per frame: kart <paramref name="i"/>'s pose (its root: floor centre, forward -Z), its half width and length; <paramref name="show"/> false hides it.</summary>
    public void Place(int i, in Transform3D pose, float halfWidth, float halfLength, bool show)
    {
        if (i < 0 || i >= _n || Level <= 0.005f) return;
        var fm = _flares.Multimesh; var pm = _pools.Multimesh;
        if (!show)
        {
            fm.SetInstanceTransform(i * 2, Mg.Hidden); fm.SetInstanceTransform(i * 2 + 1, Mg.Hidden); pm.SetInstanceTransform(i, Mg.Hidden);
            return;
        }
        float x = halfWidth * 0.55f, z = -halfLength * 0.98f;
        fm.SetInstanceTransform(i * 2, new Transform3D(Basis.Identity, pose * new Vector3(-x, 0.55f, z)));
        fm.SetInstanceTransform(i * 2 + 1, new Transform3D(Basis.Identity, pose * new Vector3(x, 0.55f, z)));
        // the pool lies on the kart's floor plane, starting at the nose
        pm.SetInstanceTransform(i, new Transform3D(pose.Basis, pose * new Vector3(0, 0.07f, -halfLength - 4.2f)));
    }
}
