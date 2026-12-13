using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Pixel-true subject visibility: every few frames a tiny offscreen ID pass renders the subject's proxy (an unshaded magenta box on its own layer) with
/// the main camera's view, once together with the whole scene (depth-tested, so every prop, wall, balloon or kart in front hides it) and once alone.
/// The visible fraction is the ratio of magenta pixels. The result arrives two frames after the request. Everything else is black (own environment).
/// </summary>
public sealed partial class PopVisProbe : Node
{
    public const uint ProbeLayer = 1u << 8;
    private const int W = 128, H = 72;
    private readonly SubViewport _all, _solo;
    private readonly Camera3D _camAll, _camSolo;
    private readonly MeshInstance3D _proxy;
    private int _pending;     // frames until the images are ready; 0 none
    public float Fraction { get; private set; } = 1f;
    /// <summary>The subject covered at least a few pixels last probe (false: it was out of frame).</summary>
    public bool InFrame { get; private set; } = true;
    /// <summary>Set for one call to <see cref="Poll"/> when a new result arrived.</summary>
    private bool _fresh;

    public PopVisProbe(Node3D world)
    {
        Name = "PopVisProbe";
        var env = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black, AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = Colors.Black };
        _all = Make(out _camAll, env, 0xFFFFF);
        _solo = Make(out _camSolo, env, ProbeLayer);
        var mat = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1, 0, 1), CullMode = BaseMaterial3D.CullModeEnum.Disabled };
        _proxy = new MeshInstance3D { Name = "VisProxy", Mesh = new QuadMesh { Size = new Vector2(2.4f, 1.7f) }, MaterialOverride = mat, Layers = ProbeLayer, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
        world.AddChild(_proxy);
    }

    private SubViewport Make(out Camera3D cam, Godot.Environment env, uint mask)
    {
        var vp = new SubViewport { Size = new Vector2I(W, H), RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, TransparentBg = false, Msaa3D = Viewport.Msaa.Disabled, ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Disabled, HandleInputLocally = false, AudioListenerEnable3D = false };
        cam = new Camera3D { Environment = env, CullMask = mask, Current = true };
        vp.AddChild(cam);
        AddChild(vp);
        return vp;
    }

    /// <summary>Requests a probe of the subject box (position <paramref name="pos"/> on the ground, <paramref name="yaw"/>) as seen from <paramref name="main"/>. Ignored while one is in flight.</summary>
    public void Request(Camera3D main, Vector3 pos, float yaw)
    {
        if (_pending > 0 || !main.IsInsideTree()) return;
        // a screen-facing card just in front of the kart (so the kart's own body never hides it): what is between the camera and it hides the subject
        var centre = pos + new Vector3(0, 0.95f, 0);
        var toCam = main.GlobalPosition - centre;
        float dist = toCam.Length();
        if (dist < 0.5f) return;
        var at = centre + toCam / dist * Mathf.Min(1.7f, dist * 0.5f);
        _proxy.GlobalTransform = new Transform3D(Basis.Identity, at).LookingAt(main.GlobalPosition, Vector3.Up);
        _proxy.Visible = true;
        foreach (var (cam, vp, extra) in new[] { (_camAll, _all, main.CullMask | ProbeLayer), (_camSolo, _solo, ProbeLayer) })
        {
            cam.GlobalTransform = main.GlobalTransform; cam.Fov = main.Fov; cam.Near = main.Near; cam.Far = main.Far; cam.KeepAspect = main.KeepAspect;
            cam.CullMask = extra;
            vp.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        }
        _pending = 3;
    }

    /// <summary>Call every frame; true once when a fresh result is in <see cref="Fraction"/>.</summary>
    public bool Poll()
    {
        if (_pending <= 0) return false;
        if (--_pending > 0) return false;
        _proxy.Visible = false;
        int a = Count(_all), s = Count(_solo);
        InFrame = s >= 6;
        Fraction = s < 6 ? 1f : Mathf.Clamp(a / (float)s, 0f, 1f);
        return true;
    }

    private static int Count(SubViewport vp)
    {
        var img = vp.GetTexture().GetImage();
        if (img is null) return 0;
        int n = 0;
        for (int y = 0; y < img.GetHeight(); y++)
            for (int x = 0; x < img.GetWidth(); x++)
            {
                var c = img.GetPixel(x, y);
                if (c.R > 0.45f && c.B > 0.45f && c.G < 0.3f) n++;
            }
        return n;
    }
}
