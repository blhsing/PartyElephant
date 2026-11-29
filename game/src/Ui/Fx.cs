using System;
using Godot;

namespace PartyElephant.Game.Ui;

/// <summary>Particle effects in the toy style of docs/DESIGN.md §8 (flat confetti, stars, snow puffs).</summary>
public static class Fx
{
    private static Texture2D? _rect, _star, _dot;
    private static Gradient? _party;

    private static Texture2D RectTex()
    {
        if (_rect is not null) return _rect;
        var img = Image.CreateEmpty(14, 9, false, Image.Format.Rgba8);
        img.Fill(Colors.White);
        return _rect = ImageTexture.CreateFromImage(img);
    }

    private static Texture2D DotTex()
    {
        if (_dot is not null) return _dot;
        const int n = 32;
        var img = Image.CreateEmpty(n, n, false, Image.Format.Rgba8);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = new Vector2(x - n / 2f + 0.5f, y - n / 2f + 0.5f).Length() / (n / 2f);
                img.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp((1 - d) * 6f, 0, 1)));
            }
        return _dot = ImageTexture.CreateFromImage(img);
    }

    private static Texture2D StarTex()
    {
        if (_star is not null) return _star;
        const int n = 48;
        var img = Image.CreateEmpty(n, n, false, Image.Format.Rgba8);
        var pts = new Vector2[10];
        for (int i = 0; i < 10; i++)
        {
            float a = -Mathf.Pi / 2 + i * Mathf.Pi / 5, r = i % 2 == 0 ? 23 : 10;
            pts[i] = new Vector2(24 + r * Mathf.Cos(a), 24 + r * Mathf.Sin(a));
        }
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
                img.SetPixel(x, y, Geometry2D.IsPointInPolygon(new Vector2(x + 0.5f, y + 0.5f), pts) ? Colors.White : new Color(1, 1, 1, 0));
        return _star = ImageTexture.CreateFromImage(img);
    }

    private static Gradient Party()
    {
        if (_party is not null) return _party;
        var g = new Gradient { InterpolationMode = Gradient.InterpolationModeEnum.Constant };
        var cols = new[] { Pal.Red, Pal.Gold, Pal.Pine, Pal.Ice, Pal.Pink, Pal.Grape, Pal.Tangerine, Pal.Snow };
        var offsets = new float[cols.Length];
        for (int i = 0; i < cols.Length; i++) offsets[i] = i / (float)cols.Length;
        g.Offsets = offsets;
        g.Colors = cols;
        return _party = g;
    }

    /// <summary>One confetti cannon burst at a point (parent coordinates), aimed along <paramref name="dir"/>.</summary>
    public static CpuParticles2D Burst(Node parent, Vector2 pos, int amount = 90, Vector2? dir = null, float power = 900, bool stars = false)
    {
        var p = new CpuParticles2D
        {
            Position = pos, Amount = amount, OneShot = true, Explosiveness = 0.92f, Lifetime = 2.6, Texture = stars ? StarTex() : RectTex(),
            Direction = dir ?? Vector2.Up, Spread = stars ? 180 : 38, InitialVelocityMin = power * 0.35f, InitialVelocityMax = power,
            Gravity = new Vector2(0, stars ? 500 : 900), DampingMin = 60, DampingMax = 160,
            AngleMin = 0, AngleMax = 360, AngularVelocityMin = -500, AngularVelocityMax = 500,
            ScaleAmountMin = stars ? 0.4f : 0.9f, ScaleAmountMax = stars ? 0.9f : 1.7f, ColorInitialRamp = stars ? null : Party(),
            Color = stars ? Pal.Gold : Colors.White, ZIndex = 5,
        };
        var fade = new Gradient();
        fade.SetColor(0, Colors.White);
        fade.SetColor(1, new Color(1, 1, 1, 0));
        fade.SetOffset(0, 0.75f);
        p.ColorRamp = fade;
        parent.AddChild(p);
        p.Emitting = true;
        p.Finished += p.QueueFree;
        return p;
    }

    /// <summary>Continuous confetti rain across a width (for celebrations); free it to stop.</summary>
    public static CpuParticles2D Rain(Node parent, float width, int amount = 140)
    {
        var p = new CpuParticles2D
        {
            Position = new Vector2(width / 2, -30), Amount = amount, Lifetime = 6, Preprocess = 0, Texture = RectTex(),
            EmissionShape = CpuParticles2D.EmissionShapeEnum.Rectangle, EmissionRectExtents = new Vector2(width / 2, 10),
            Direction = Vector2.Down, Spread = 25, InitialVelocityMin = 120, InitialVelocityMax = 300, Gravity = new Vector2(0, 110),
            AngleMin = 0, AngleMax = 360, AngularVelocityMin = -360, AngularVelocityMax = 360,
            ScaleAmountMin = 0.9f, ScaleAmountMax = 1.9f, ColorInitialRamp = Party(),
        };
        parent.AddChild(p);
        return p;
    }

    /// <summary>White 4-point style burst + a few gold stars (hit / pop).</summary>
    public static void Sparkle(Node parent, Vector2 pos, Color? color = null, int amount = 14)
    {
        var p = new CpuParticles2D
        {
            Position = pos, Amount = amount, OneShot = true, Explosiveness = 1, Lifetime = 0.7, Texture = StarTex(),
            Spread = 180, InitialVelocityMin = 120, InitialVelocityMax = 380, Gravity = new Vector2(0, 300), DampingMin = 200, DampingMax = 300,
            AngleMin = 0, AngleMax = 360, AngularVelocityMin = -300, AngularVelocityMax = 300,
            ScaleAmountMin = 0.25f, ScaleAmountMax = 0.65f, Color = color ?? Pal.Gold, ZIndex = 5,
        };
        var fade = new Gradient();
        fade.SetColor(0, Colors.White);
        fade.SetColor(1, new Color(1, 1, 1, 0));
        p.ColorRamp = fade;
        parent.AddChild(p);
        p.Emitting = true;
        p.Finished += p.QueueFree;
    }

    /// <summary>Swirl of dots (steal = grape, elimination = snow).</summary>
    public static void Puff(Node parent, Vector2 pos, Color color, int amount = 26, float power = 260)
    {
        var p = new CpuParticles2D
        {
            Position = pos, Amount = amount, OneShot = true, Explosiveness = 0.95f, Lifetime = 0.9, Texture = DotTex(),
            Spread = 180, InitialVelocityMin = power * 0.3f, InitialVelocityMax = power, Gravity = Vector2.Zero, DampingMin = 200, DampingMax = 320,
            OrbitVelocityMin = 0.4f, OrbitVelocityMax = 0.9f, ScaleAmountMin = 0.4f, ScaleAmountMax = 1.3f, Color = color, ZIndex = 5,
        };
        var fade = new Gradient();
        fade.SetColor(0, Colors.White);
        fade.SetColor(1, new Color(1, 1, 1, 0));
        p.ColorRamp = fade;
        parent.AddChild(p);
        p.Emitting = true;
        p.Finished += p.QueueFree;
    }

    /// <summary>Tiny screen shake (≤ 6 px, 120 ms) on a control.</summary>
    public static void Shake(Control c, float px = 6)
    {
        if (!GodotObject.IsInstanceValid(c) || !c.IsInsideTree()) return;
        var origin = c.Position;
        var tw = c.CreateTween();
        var rng = new Random();
        for (int i = 0; i < 4; i++)
            tw.TweenProperty(c, "position", origin + new Vector2((float)(rng.NextDouble() - 0.5) * 2 * px, (float)(rng.NextDouble() - 0.5) * 2 * px), 0.03);
        tw.TweenProperty(c, "position", origin, 0.03);
    }
}
