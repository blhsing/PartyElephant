using System;
using Godot;

namespace PartyElephant.Game;

/// <summary>
/// Caps the pixel count of the 3D scenes on big screens: the window's 3D renders at most about 1920×1080 worth of pixels and FSR 1 scales it
/// up (with its sharpening) to the window; the 2D layer (HUD, menus, text) always draws at the full resolution. A laptop's integrated GPU
/// at its native 3072×1728 spent 20-30 ms per Pop frame (MSAA, SSAO, glow on 5.3 million pixels) and the game ran at about 30 fps; at the
/// cap it holds 60. The look was signed off on 1600×900 windows, which this still exceeds. <c>--render-cap=0</c> turns the cap off,
/// <c>--render-cap=N</c> sets the pixel budget (e.g. 2073600).
/// </summary>
public static class RenderScale
{
    public const long DefaultBudget = 1920L * 1080L;
    private static Viewport? _root;
    private static float _applied = -1;

    public static void Attach(Viewport root)
    {
        if (_root is not null) return;
        _root = root;
        root.SizeChanged += Apply;
        Apply();
    }

    private static long Budget => Args.Value("render-cap") is { } v && long.TryParse(v, out long b) ? b : DefaultBudget;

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
        float s = ScaleFor(px.X, px.Y, Budget);
        if (MathF.Abs(s - _applied) < 0.005f) return;
        _applied = s;
        _root.Scaling3DMode = s < 1f ? Viewport.Scaling3DModeEnum.Fsr : Viewport.Scaling3DModeEnum.Bilinear;
        _root.Scaling3DScale = s;
        Log.Info("window", $"3D render scale {s:0.00} for {px.X}x{px.Y} ({(s < 1f ? $"{px.X * s:0}x{px.Y * s:0}, FSR 1 upscale" : "native")})");
    }
}
