using System;
using System.Threading;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Pixel-true subject visibility: every few frames a tiny offscreen ID pass renders the subject's proxy (an unshaded magenta card on its own layer)
/// with the main camera's view together with the whole scene (depth-tested, so every prop, wall, balloon or kart in front hides it). The visible
/// fraction is the ratio of magenta pixels to the pixels the card covers by itself, which is worked out from the card's projected corners (no
/// second render). Everything else is black (own environment).
/// The pixels come back with an asynchronous GPU download (<see cref="RenderingDevice.TextureGetDataAsync"/>) a few frames later: a
/// synchronous read (<c>GetTexture().GetImage()</c>) waits for the GPU to drain every queued frame, which on an integrated GPU cost a
/// stall of tens of milliseconds every probe.
/// </summary>
public sealed partial class PopVisProbe : Node
{
    public const uint ProbeLayer = 1u << 8;
    private const int W = 128, H = 72;
    private readonly SubViewport _all;
    private readonly Camera3D _camAll;
    private readonly MeshInstance3D _proxy;
    private readonly Vector2 _cardSize = new(2.4f, 1.7f);
    /// <summary>0 idle; 1 rendered this frame, download next frame; 2 download in flight.</summary>
    private int _stage;
    private int _framesWaiting;
    private int _soloPixels;
    private int _resultMagenta = -1;   // set from the render thread's callback, -1 while none
    public float Fraction { get; private set; } = 1f;
    /// <summary>The subject covered at least a few pixels last probe (false: it was out of frame).</summary>
    public bool InFrame { get; private set; } = true;

    public PopVisProbe(Node3D world)
    {
        Name = "PopVisProbe";
        var env = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black, AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = Colors.Black };
        _all = new SubViewport
        {
            Size = new Vector2I(W, H), RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, TransparentBg = false, Msaa3D = (Viewport.Msaa)(int)ProjectSettings.GetSetting("rendering/anti_aliasing/quality/msaa_3d"),   // the main view's pipelines (no compiles at the first probe)
            ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Disabled, HandleInputLocally = false, AudioListenerEnable3D = false,
            PositionalShadowAtlasSize = 0,   // an ID pass needs no omni shadows
        };
        _camAll = new Camera3D { Environment = env, CullMask = 0xFFFFF, Current = true };
        _all.AddChild(_camAll);
        AddChild(_all);
        var mat = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1, 0, 1), CullMode = BaseMaterial3D.CullModeEnum.Disabled };
        _proxy = new MeshInstance3D { Name = "VisProxy", Mesh = new QuadMesh { Size = _cardSize }, MaterialOverride = mat, Layers = ProbeLayer, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
        world.AddChild(_proxy);
    }

    /// <summary>Requests a probe of the subject box (position <paramref name="pos"/> on the ground, <paramref name="yaw"/>) as seen from <paramref name="main"/>. Ignored while one is in flight.</summary>
    public void Request(Camera3D main, Vector3 pos, float yaw)
    {
        if (_stage != 0 || !main.IsInsideTree()) return;
        // a screen-facing card just in front of the kart (so the kart's own body never hides it): what is between the camera and it hides the subject
        var centre = pos + new Vector3(0, 0.95f, 0);
        var toCam = main.GlobalPosition - centre;
        float dist = toCam.Length();
        if (dist < 0.5f) return;
        var at = centre + toCam / dist * Mathf.Min(1.7f, dist * 0.5f);
        var card = new Transform3D(Basis.Identity, at).LookingAt(main.GlobalPosition, Vector3.Up);
        _proxy.GlobalTransform = card;
        _camAll.GlobalTransform = main.GlobalTransform; _camAll.Fov = main.Fov; _camAll.Near = main.Near; _camAll.Far = main.Far; _camAll.KeepAspect = main.KeepAspect;
        _camAll.CullMask = main.CullMask | ProbeLayer;
        _soloPixels = SoloPixels(card);
        if (_soloPixels < 6)
        {
            // out of frame (or too close to tell): nothing to render
            InFrame = false; Fraction = 1f; _fresh = true;
            return;
        }
        _proxy.Visible = true;
        _all.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        _stage = 1;
        _framesWaiting = 0;
    }

    private bool _fresh;

    /// <summary>Call every frame; true once when a fresh result is in <see cref="Fraction"/>.</summary>
    public bool Poll()
    {
        if (_fresh) { _fresh = false; return true; }
        if (_stage == 1)
        {
            // the pass was drawn at the end of the previous frame: queue the download of its pixels
            _proxy.Visible = false;
            _stage = 2;
            _framesWaiting = 0;
            Interlocked.Exchange(ref _resultMagenta, -1);
            if (!Download()) { _stage = 0; return false; }
            return false;
        }
        if (_stage != 2) return false;
        int a = Interlocked.Exchange(ref _resultMagenta, -1);
        if (a < 0)
        {
            if (++_framesWaiting > 30) _stage = 0;   // lost (device reset, viewport freed): try again with the next request
            return false;
        }
        _stage = 0;
        InFrame = true;
        Fraction = Mathf.Clamp(a / (float)_soloPixels, 0f, 1f);
        return true;
    }

    private bool Download()
    {
        var rd = RenderingServer.GetRenderingDevice();
        if (rd is null) return false;
        var texRid = _all.GetTexture().GetRid();
        RenderingServer.CallOnRenderThread(Callable.From(() =>
        {
            var rdTex = RenderingServer.TextureGetRdTexture(texRid, false);
            if (!rdTex.IsValid) return;
            var fmt = rd.TextureGetFormat(rdTex);
            int bpp = fmt.Format switch
            {
                RenderingDevice.DataFormat.R8G8B8A8Unorm or RenderingDevice.DataFormat.R8G8B8A8Srgb => 4,
                RenderingDevice.DataFormat.R16G16B16A16Sfloat => 8,
                _ => 0,
            };
            if (bpp == 0) return;
            int w = (int)fmt.Width, h = (int)fmt.Height;
            rd.TextureGetDataAsync(rdTex, 0, Callable.From((byte[] data) => Interlocked.Exchange(ref _resultMagenta, CountMagenta(data, w, h, bpp))));
        }));
        return true;
    }

    private static int CountMagenta(byte[] data, int w, int h, int bpp)
    {
        int n = 0, len = System.Math.Min(data.Length / bpp, w * h);
        if (bpp == 4)
        {
            for (int i = 0; i < len; i++)
            {
                int o = i * 4;
                if (data[o] > 115 && data[o + 2] > 115 && data[o + 1] < 77) n++;
            }
        }
        else
        {
            for (int i = 0; i < len; i++)
            {
                int o = i * 8;
                float r = (float)System.BitConverter.ToHalf(data, o), g = (float)System.BitConverter.ToHalf(data, o + 2), b = (float)System.BitConverter.ToHalf(data, o + 4);
                if (r > 0.45f && b > 0.45f && g < 0.3f) n++;
            }
        }
        return n;
    }

    /// <summary>Pixels of the W×H pass the card covers on its own: its four corners projected with the probe camera, pixel centres inside the
    /// (convex) quad counted. -1 when a corner is behind the camera.</summary>
    private int SoloPixels(Transform3D card)
    {
        float hx = _cardSize.X / 2, hy = _cardSize.Y / 2;
        Span<Vector2> q = stackalloc Vector2[4];
        var corners = new[] { new Vector3(-hx, -hy, 0), new Vector3(hx, -hy, 0), new Vector3(hx, hy, 0), new Vector3(-hx, hy, 0) };
        for (int i = 0; i < 4; i++)
        {
            var wp = card * corners[i];
            if (_camAll.IsPositionBehind(wp)) return -1;
            q[i] = _camAll.UnprojectPosition(wp);
        }
        float minX = Mathf.Min(Mathf.Min(q[0].X, q[1].X), Mathf.Min(q[2].X, q[3].X)), maxX = Mathf.Max(Mathf.Max(q[0].X, q[1].X), Mathf.Max(q[2].X, q[3].X));
        float minY = Mathf.Min(Mathf.Min(q[0].Y, q[1].Y), Mathf.Min(q[2].Y, q[3].Y)), maxY = Mathf.Max(Mathf.Max(q[0].Y, q[1].Y), Mathf.Max(q[2].Y, q[3].Y));
        int x0 = System.Math.Max(0, (int)MathF.Floor(minX)), x1 = System.Math.Min(W - 1, (int)MathF.Ceiling(maxX));
        int y0 = System.Math.Max(0, (int)MathF.Floor(minY)), y1 = System.Math.Min(H - 1, (int)MathF.Ceiling(maxY));
        // winding of the projected quad decides which side of each edge is inside
        float area = 0;
        for (int i = 0; i < 4; i++) { var a = q[i]; var b = q[(i + 1) % 4]; area += a.X * b.Y - b.X * a.Y; }
        float sgn = area >= 0 ? 1 : -1;
        int n = 0;
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                bool inside = true;
                for (int i = 0; i < 4 && inside; i++)
                {
                    var a = q[i]; var b = q[(i + 1) % 4];
                    if (sgn * ((b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X)) < 0) inside = false;
                }
                if (inside) n++;
            }
        return n;
    }
}
