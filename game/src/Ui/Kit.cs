using System;
using System.Collections.Generic;
using Godot;

namespace PartyElephant.Game.Ui;

/// <summary>Fonts of docs/DESIGN.md §3: Fredoka for Latin and digits, jf open 粉圓 for Chinese (fallback).</summary>
public static class Fonts
{
    private static Font? _body, _bold, _black;

    private static Font Make(int weight, float cjkEmbolden, int spacing = 0)
    {
        var fredoka = ResourceLoader.Load<FontFile>("res://assets/fonts/Fredoka-Variable.ttf");
        var huninn = ResourceLoader.Load<FontFile>("res://assets/fonts/jf-openhuninn-2.1.ttf");
        Font cjk = huninn;
        if (huninn is not null && cjkEmbolden > 0) cjk = new FontVariation { BaseFont = huninn, VariationEmbolden = cjkEmbolden };
        if (fredoka is null) return cjk ?? ThemeDB.FallbackFont;
        long tag = TextServerManager.GetPrimaryInterface().NameToTag("wght");
        var fv = new FontVariation { BaseFont = fredoka, VariationOpentype = new Godot.Collections.Dictionary { [tag] = weight }, SpacingGlyph = spacing };
        if (cjk is not null) fv.Fallbacks = new Godot.Collections.Array<Font> { cjk };
        return fv;
    }

    /// <summary>Body text (Fredoka 500 + 粉圓).</summary>
    public static Font Body => _body ??= Make(500, 0);
    /// <summary>Emphasis (Fredoka 650 + 粉圓 emboldened).</summary>
    public static Font Bold => _bold ??= Make(650, 0.6f);
    /// <summary>Display / numbers (Fredoka 700 + 粉圓 heavily emboldened).</summary>
    public static Font Black => _black ??= Make(700, 1.0f);
    /// <summary>Decorative titles (ToyTitle): Fredoka 700, but Chinese only lightly emboldened — the title's thick
    /// outlines already add weight, and dense characters (暫, 讀, 體…) close up when emboldened further.</summary>
    public static Font Title => _title ??= Make(700, 0.2f);
    private static Font? _title;
    /// <summary>Fredoka 700 with extra letter spacing (codes, timers).</summary>
    public static Font Spaced(int extra) => Make(700, 1.0f, extra);
}

/// <summary>Small factory helpers used by every screen.</summary>
public static class Kit
{
    private static readonly Dictionary<string, Texture2D?> Tex = new();
    private static readonly Dictionary<string, Shader?> Shaders = new();

    public static string T(string key) => I18n.T(key);
    public static string T(string key, params (string name, object? value)[] args) => I18n.T(key, args);

    public static Texture2D? Texture(string path)
    {
        if (Tex.TryGetValue(path, out var t)) return t;
        t = ResourceLoader.Exists(path) ? ResourceLoader.Load<Texture2D>(path) : null;
        if (t is null) Log.Warn("ui", "missing texture " + path);
        Tex[path] = t;
        return t;
    }

    /// <summary>Blender-rendered decoration sprite (game/assets/ui/props/&lt;name&gt;.png, 512 px, sticker edge).</summary>
    public static Texture2D? Prop(string name) => Texture($"res://assets/ui/props/{name}.png");
    public static Texture2D? Portrait(string avatarId) => Texture($"res://assets/characters/portraits/{AvatarId(avatarId)}.webp");

    /// <summary>A real avatar id for any id (unknown ones map to a stable real avatar): the shared rule of the avatar component.</summary>
    public static string AvatarId(string id) => PartyElephant.Game.Characters.AvatarFaces.Resolve(id);

    public static Texture2D? Logo => Texture("res://assets/branding/logo.png");
    public static Texture2D? Mascot => Texture("res://assets/branding/logo_mark.png");

    public static readonly string[] GiftProps = ["gift_red", "gift_green", "gift_blue", "gift_grape", "gift_pink", "gift_gold", "gift_cream", "gift_teal"];
    public static readonly string[] BaubleProps = ["bauble_red", "bauble_gold", "bauble_blue", "bauble_green", "bauble_pink", "bauble_grape"];

    public static Shader? Shader(string name)
    {
        if (Shaders.TryGetValue(name, out var s)) return s;
        string path = $"res://assets/ui/shaders/{name}.gdshader";
        s = ResourceLoader.Exists(path) ? ResourceLoader.Load<Shader>(path) : null;
        if (s is null) Log.Warn("ui", "missing shader " + path);
        Shaders[name] = s;
        return s;
    }

    public static Label Text(string text, int size = 32, Color? color = null, bool bold = false, int outline = 0,
        Color? outlineColor = null, HorizontalAlignment align = HorizontalAlignment.Left)
    {
        var l = new Label { Text = text, HorizontalAlignment = align, VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        Style(l, size, color, bold, outline, outlineColor);
        return l;
    }

    /// <summary>
    /// Widest names the name budget allows (PLAN §3 "Name length": 3 full-width characters or about 8 letters, wide
    /// letters / capitals count more). Name slots are sized for these; any name that still does not fit its slot
    /// shrinks (<see cref="FitSize"/>, <see cref="FitLabel"/>) down to <see cref="NameMinFrac"/> of the slot's size.
    /// </summary>
    public static readonly string[] WidestNames = ["微笑小熊", "Christopher", "WWWWWWo", "Alexandra M", "WOMBATTO", "Ann 安安", "MMMMMMa", "Wolfgang W"];

    /// <summary>Names shrink to at most this fraction of their slot's font size before an ellipsis is used.</summary>
    public const float NameMinFrac = 0.6f;

    /// <summary>Width of the widest allowed name at <paramref name="size"/> (bold name font unless given).</summary>
    public static float NameWidth(int size, Font? font = null)
    {
        font ??= Fonts.Bold;
        float w = 0;
        foreach (var n in WidestNames) w = Math.Max(w, font.GetStringSize(n, HorizontalAlignment.Left, -1, size).X);
        return w + 2;
    }

    /// <summary>Largest font size ≤ <paramref name="size"/> (down to <paramref name="minFrac"/> of it) at which the
    /// text's real rendered width fits <paramref name="avail"/>. For custom-drawn names; labels use <see cref="FitLabel"/>.</summary>
    public static int FitSize(string text, int size, float avail, Font? font = null, float minFrac = NameMinFrac)
    {
        font ??= Fonts.Bold;
        int min = Math.Max(1, (int)MathF.Round(size * minFrac));
        int fs = size;
        if (avail <= 0 || string.IsNullOrEmpty(text)) return fs;
        while (fs > min && font.GetStringSize(text, HorizontalAlignment.Left, -1, fs).X > avail) fs--;
        return fs;
    }

    /// <summary>A player-name label that shrinks to fit (see <see cref="FitLabel"/>); <paramref name="maxWidth"/> &gt; 0 = sized to its text up to that width.</summary>
    public static FitLabel Name(string text, int size, Color? color = null, float maxWidth = 0, HorizontalAlignment align = HorizontalAlignment.Left, Font? font = null)
    {
        var l = new FitLabel { Text = text, HorizontalAlignment = align };
        Style(l, size, color, true);
        if (font is not null) l.AddThemeFontOverride("font", font);
        l.BaseSize = size;
        l.MaxWidth = maxWidth;
        return l;
    }

    public static void Style(Label l, int size, Color? color = null, bool bold = false, int outline = 0, Color? outlineColor = null)
    {
        l.AddThemeFontOverride("font", bold ? Fonts.Bold : Fonts.Body);
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color ?? Pal.Ink);
        l.AddThemeConstantOverride("outline_size", outline);
        l.AddThemeColorOverride("font_outline_color", outlineColor ?? Pal.Ink);
    }

    /// <summary>A label that wraps to its width.</summary>
    public static Label Wrap(string text, int size = 30, Color? color = null, bool bold = false, HorizontalAlignment align = HorizontalAlignment.Left)
    {
        var l = Text(text, size, color, bold, 0, null, align);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        l.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        return l;
    }

    /// <summary>A single-line label that never grows its container: clips with an ellipsis.</summary>
    public static Label Clip(string text, int size = 30, Color? color = null, bool bold = false, HorizontalAlignment align = HorizontalAlignment.Left)
    {
        var l = Text(text, size, color, bold, 0, null, align);
        l.ClipText = true;
        l.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        l.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        return l;
    }

    public static VBoxContainer V(int sep = 16, params Control[] kids)
    {
        var b = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        b.AddThemeConstantOverride("separation", sep);
        foreach (var k in kids) b.AddChild(k);
        return b;
    }

    public static HBoxContainer H(int sep = 16, params Control[] kids)
    {
        var b = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        b.AddThemeConstantOverride("separation", sep);
        foreach (var k in kids) b.AddChild(k);
        return b;
    }

    public static Control Spacer(float w = 0, float h = 0, bool expand = false)
    {
        var c = new Control { CustomMinimumSize = new Vector2(w, h), MouseFilter = Control.MouseFilterEnum.Ignore };
        if (expand) { c.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; c.SizeFlagsVertical = Control.SizeFlags.ExpandFill; }
        return c;
    }

    public static MarginContainer Margin(Control child, int left, int top, int right, int bottom)
    {
        var m = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        m.AddThemeConstantOverride("margin_left", left);
        m.AddThemeConstantOverride("margin_top", top);
        m.AddThemeConstantOverride("margin_right", right);
        m.AddThemeConstantOverride("margin_bottom", bottom);
        m.AddChild(child);
        return m;
    }

    public static CenterContainer Center(Control child)
    {
        var c = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        c.AddChild(child);
        return c;
    }

    public static ScrollContainer Scroll(Control child, bool horizontal = false)
    {
        var s = new ScrollContainer
        {
            HorizontalScrollMode = horizontal ? ScrollContainer.ScrollMode.Auto : ScrollContainer.ScrollMode.Disabled,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        child.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        s.AddChild(child);
        return s;
    }

    public static T Expand<T>(this T c, bool h = true, bool v = false, float ratio = 1) where T : Control
    {
        if (h) c.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        if (v) c.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        c.SizeFlagsStretchRatio = ratio;
        return c;
    }

    public static T Min<T>(this T c, float w, float h) where T : Control
    {
        c.CustomMinimumSize = new Vector2(w, h);
        return c;
    }

    public static T Shrink<T>(this T c, bool center = true) where T : Control
    {
        c.SizeFlagsHorizontal = center ? Control.SizeFlags.ShrinkCenter : Control.SizeFlags.ShrinkBegin;
        c.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        return c;
    }

    public static T Full<T>(this T c) where T : Control
    {
        c.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        return c;
    }

    /// <summary>Anchors a control to a rectangle given in fractions of the parent plus pixel offsets.</summary>
    public static T Anchor<T>(this T c, float l, float t, float r, float b, float ol = 0, float ot = 0, float or = 0, float ob = 0) where T : Control
    {
        c.AnchorLeft = l; c.AnchorTop = t; c.AnchorRight = r; c.AnchorBottom = b;
        c.OffsetLeft = ol; c.OffsetTop = ot; c.OffsetRight = or; c.OffsetBottom = ob;
        return c;
    }

    public static void Clear(Node n)
    {
        foreach (var c in n.GetChildren()) { n.RemoveChild(c); c.QueueFree(); }
    }

    /// <summary>Bouncy entrance (DESIGN §8): scale 0.6 → 1.08 → 1 around the centre.</summary>
    public static void Pop(Control c, double delay = 0, float from = 0.6f)
    {
        if (!GodotObject.IsInstanceValid(c)) return;
        c.Scale = new Vector2(from, from);
        c.Modulate = new Color(1, 1, 1, 0);
        void Start()
        {
            if (!GodotObject.IsInstanceValid(c) || !c.IsInsideTree()) return;
            c.PivotOffset = c.Size / 2;
            var tw = c.CreateTween();
            tw.SetParallel();
            if (delay > 0) tw.TweenInterval(delay);
            tw.TweenProperty(c, "scale", Vector2.One, 0.32).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out).SetDelay(delay);
            tw.TweenProperty(c, "modulate:a", 1f, 0.12).SetDelay(delay);
        }
        if (c.IsInsideTree()) Callable.From(Start).CallDeferred(); else c.Ready += () => Callable.From(Start).CallDeferred();
    }

    /// <summary>Quick squash-and-stretch punch on something that just changed.</summary>
    public static void Punch(Control c, float amount = 1.18f)
    {
        if (!GodotObject.IsInstanceValid(c) || !c.IsInsideTree()) return;
        c.PivotOffset = c.Size / 2;
        var tw = c.CreateTween();
        tw.TweenProperty(c, "scale", new Vector2(amount, amount * 0.92f), 0.08).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        tw.TweenProperty(c, "scale", Vector2.One, 0.24).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
    }

    public static string Time(double seconds)
    {
        int s = (int)Math.Max(0, Math.Ceiling(seconds));
        return s >= 3600 ? $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}" : $"{s / 60}:{s % 60:00}";
    }

    /// <summary>Draws text centred on a point with an optional outline (for custom-drawn controls).</summary>
    public static void DrawTextCentered(CanvasItem ci, Font font, Vector2 center, string text, int size, Color color, int outline = 0, Color? outlineColor = null)
    {
        var ts = font.GetStringSize(text, HorizontalAlignment.Left, -1, size);
        var pos = new Vector2(center.X - ts.X / 2, center.Y + (font.GetAscent(size) - font.GetDescent(size)) / 2);
        if (outline > 0) ci.DrawStringOutline(font, pos, text, HorizontalAlignment.Left, -1, size, outline, outlineColor ?? Pal.Ink);
        ci.DrawString(font, pos, text, HorizontalAlignment.Left, -1, size, color);
    }
}
