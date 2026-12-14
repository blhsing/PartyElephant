using System;
using Godot;

namespace PartyElephant.Game;

/// <summary>
/// The 3D resolution: the Resolution setting (App.Resolution, default native) decides it. With a size smaller than the window the 3D scenes
/// render at that size and FSR 1 scales them up (with its sharpening) to the window; the 2D layer (HUD, menus, text) always draws at the
/// window's full resolution. A laptop's integrated GPU at its native 3072×1728 spent 20-30 ms per Pop frame (MSAA, SSAO, glow on 5.3 million
/// pixels) and ran at about 30 fps; at 1920×1080 it holds 60. <c>--render-cap=N</c> (test runs) sets a pixel budget instead (e.g. 2073600;
/// 0 = native).
/// </summary>
public static class RenderScale
{
    private static Viewport? _root;
    private static float _applied = -1;
    private static Vector2I? _target;

    /// <summary>The chosen 3D size (null = native); applied at once.</summary>
    public static void SetTarget(Vector2I? size) { _target = size; Apply(); }

    public static void Attach(Viewport root)
    {
        if (_root is not null) return;
        _root = root;
        root.SizeChanged += Apply;
        Apply();
    }

    private static long? Budget => Args.Value("render-cap") is { } v && long.TryParse(v, out long b) ? b : null;

    /// <summary>The 3D scale that fits a window of <paramref name="w"/>×<paramref name="h"/> into <paramref name="target"/> (1 when it already fits).</summary>
    public static float ScaleFor(long w, long h, Vector2I target)
    {
        if (w <= 0 || h <= 0 || (target.X >= w && target.Y >= h)) return 1f;
        return Math.Clamp(MathF.Min(target.X / (float)w, target.Y / (float)h), 0.25f, 1f);
    }

    /// <summary>The 3D scale for a window of <paramref name="w"/>×<paramref name="h"/> pixels: 1 up to the budget, then the square root of the ratio.</summary>
    public static float ScaleFor(long w, long h, long budget)
    {
        if (budget <= 0 || w <= 0 || h <= 0 || w * h <= budget) return 1f;
        return MathF.Max(0.5f, MathF.Sqrt(budget / (float)(w * h)));
    }

    private static void Apply()
    {
        if (_root is null) return;
        var size = _root.GetVisibleRect().Size;
        // the visible rect is in canvas units with stretch mode canvas_items: the window's real pixels decide the 3D resolution
        var px = _root.GetWindow()?.Size ?? new Vector2I((int)size.X, (int)size.Y);
        float s = Budget is { } b ? ScaleFor(px.X, px.Y, b) : _target is { } t ? ScaleFor(px.X, px.Y, t) : 1f;
        if (MathF.Abs(s - _applied) < 0.005f) return;
        _applied = s;
        _root.Scaling3DMode = s < 1f ? Viewport.Scaling3DModeEnum.Fsr : Viewport.Scaling3DModeEnum.Bilinear;
        _root.Scaling3DScale = s;
        Log.Info("window", $"3D render scale {s:0.00} for {px.X}x{px.Y} ({(s < 1f ? $"{px.X * s:0}x{px.Y * s:0}, FSR 1 upscale" : "native")})");
    }
}
