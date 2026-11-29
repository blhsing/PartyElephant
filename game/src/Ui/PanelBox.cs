using Godot;

namespace PartyElephant.Game.Ui;

public enum Pattern { None = 0, Dots = 1, Stripes = 2, Diamonds = 3, Sparkles = 4, Snow = 5 }

/// <summary>
/// The "gift-box panel" of docs/DESIGN.md §4: rounded box with plum ink border, white inner ring, wrapping-paper
/// pattern and a soft plum shadow, drawn by <c>panel.gdshader</c> (crisp at any resolution). A container: children
/// are laid out inside <see cref="Pad"/>. Decorations (title ribbon tab, bow, corner ornaments) hang off
/// <see cref="Deco"/> and do not take part in the layout.
/// </summary>
public partial class PanelBox : PanelContainer
{
    private static Texture2D? _white;
    private readonly ShaderMaterial _mat = new();
    private readonly StyleBoxEmpty _box = new();
    private Control? _deco;
    private float _margin = 30;

    public PanelBox()
    {
        _mat.Shader = Kit.Shader("panel");
        Material = _mat;
        AddThemeStyleboxOverride("panel", _box);
        MouseFilter = MouseFilterEnum.Ignore;
        Pad = 28;
        Fill(Pal.Cream);
        Set("margin", _margin);
    }

    public void Set(string uniform, Variant value) => _mat.SetShaderParameter(uniform, value);

    /// <summary>Inner padding on all sides.</summary>
    public int Pad
    {
        set => SetPad(value, value, value, value);
    }

    public PanelBox SetPad(int left, int top, int right, int bottom)
    {
        _box.ContentMarginLeft = left; _box.ContentMarginTop = top; _box.ContentMarginRight = right; _box.ContentMarginBottom = bottom;
        return this;
    }

    public PanelBox Fill(Color top, Color? bottom = null)
    {
        Set("fill_top", top);
        Set("fill_bottom", bottom ?? top);
        return this;
    }

    public PanelBox Radius(float r) { Set("radius", r); return this; }
    public PanelBox Border(float w, Color? c = null) { Set("border", w); if (c is { } cc) Set("border_color", cc); return this; }
    public PanelBox Ring(float w, Color? c = null) { Set("ring", w); if (c is { } cc) Set("ring_color", cc); return this; }
    public PanelBox Shadow(float blur, float offset = 8, float alpha = 0.35f)
    {
        Set("shadow_blur", blur); Set("shadow_offset", new Vector2(0, offset)); Set("shadow_color", new Color(Pal.Ink, alpha));
        return this;
    }
    public PanelBox Pat(Pattern p, Color? color = null, float scale = 48)
    {
        Set("pattern", (int)p); Set("pattern_color", color ?? new Color(1, 1, 1, 0.1f)); Set("pattern_scale", scale);
        return this;
    }
    public PanelBox Sticker(float px) { Set("sticker", px); return this; }
    public PanelBox Gloss(float a) { Set("gloss", a); return this; }
    public PanelBox Candy(float underside, Color color) { Set("underside", underside); Set("underside_color", color); return this; }
    public PanelBox With(Control child) { AddChild(child); return this; }

    /// <summary>Free-positioned layer over the panel for ornaments (anchors relative to the panel rect).</summary>
    public Control Deco
    {
        get
        {
            if (_deco is null)
            {
                _deco = new Control { MouseFilter = MouseFilterEnum.Ignore, Name = "Deco" };
                AddChild(_deco);
            }
            return _deco;
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationSortChildren && _deco is not null)
        {
            // decorations cover the whole panel, ignoring the padding, and stay on top
            FitChildInRect(_deco, new Rect2(Vector2.Zero, Size));
            if (_deco.GetIndex() != GetChildCount() - 1) MoveChild(_deco, -1);
        }
        else if (what == NotificationResized) { Set("size", Size); QueueRedraw(); }
    }

    public override void _Draw()
    {
        Set("size", Size);
        _white ??= MakeWhite();
        var m = new Vector2(_margin, _margin);
        DrawTextureRect(_white, new Rect2(-m, Size + m * 2), false);
    }

    private static Texture2D MakeWhite()
    {
        var img = Image.CreateEmpty(4, 4, false, Image.Format.Rgba8);
        img.Fill(Colors.White);
        return ImageTexture.CreateFromImage(img);
    }

    // ---------------------------------------------------------------- presets

    /// <summary>Light cream gift-box panel.</summary>
    public static PanelBox Cream(Pattern p = Pattern.None) =>
        new PanelBox().Fill(Pal.Cream, new Color("FFEFD2")).Radius(34).Pat(p, new Color(Pal.Caramel, 0.10f));

    /// <summary>Deep night panel (text in white on it).</summary>
    public static PanelBox Night(Pattern p = Pattern.Sparkles, float alpha = 0.94f) =>
        new PanelBox().Fill(new Color(Pal.Twilight, alpha), new Color(Pal.Midnight, alpha)).Radius(34).Ring(3, new Color(1, 1, 1, 0.35f))
            .Pat(p, new Color(1, 1, 1, 0.07f), 64);

    /// <summary>Small coloured tag / chip.</summary>
    public static PanelBox Chip(Color c, float radius = 18, float border = 4)
    {
        var p = new PanelBox().Fill(c.Lighter(0.12f), c).Radius(radius).Border(border).Ring(0).Shadow(6, 4, 0.25f);
        p.Pad = 10;
        return p;
    }

    /// <summary>Perforated-ticket look for codes: cream with a dashed inner ring.</summary>
    public static PanelBox Ticket() =>
        new PanelBox().Fill(Pal.Snow, Pal.Cream).Radius(22).Border(5).Ring(2, new Color(Pal.Caramel, 0.55f)).Shadow(10, 6, 0.3f);

    // ---------------------------------------------------------------- decorations

    /// <summary>Title on a ribbon tab that sticks out of the top edge.</summary>
    public Label Title(string text, Color? color = null, int size = 34, float x = 44)
    {
        var col = color ?? Pal.Red;
        var tab = new PanelBox().Fill(col.Lighter(0.15f), col).Radius(18).Border(5).Ring(0).Shadow(6, 5, 0.3f).Gloss(0.18f);
        tab.SetPad(26, 6, 26, 8);
        var label = Kit.Text(text, size, Pal.Snow, true, 8);
        tab.AddChild(label);
        Deco.AddChild(tab);
        tab.Position = new Vector2(x, -30);
        tab.Rotation = Mathf.DegToRad(-2);
        return label;
    }

    /// <summary>A sprite ornament on a corner (0 TL, 1 TR, 2 BL, 3 BR), centred on the corner plus an offset.</summary>
    public TextureRect Corner(string prop, int corner, float size = 110, Vector2? offset = null, float rotDeg = 0)
    {
        var t = new TextureRect
        {
            Texture = Kit.Prop(prop), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Ignore, Size = new Vector2(size, size), PivotOffset = new Vector2(size, size) / 2,
            RotationDegrees = rotDeg,
        };
        float ax = corner is 1 or 3 ? 1 : 0, ay = corner is 2 or 3 ? 1 : 0;
        var o = offset ?? Vector2.Zero;
        t.AnchorLeft = t.AnchorRight = ax;
        t.AnchorTop = t.AnchorBottom = ay;
        t.OffsetLeft = -size / 2 + o.X; t.OffsetRight = size / 2 + o.X;
        t.OffsetTop = -size / 2 + o.Y; t.OffsetBottom = size / 2 + o.Y;
        Deco.AddChild(t);
        return t;
    }

    /// <summary>A ribbon band down the panel (x from the left, or from the right when negative) with a bow on the top edge.</summary>
    public void Ribbon(Color color, float x = 70, float width = 34, string bow = "bow_red")
    {
        var band = new ColorRect { Color = color, MouseFilter = MouseFilterEnum.Ignore };
        var edgeL = new ColorRect { Color = color.Darker(0.2f), MouseFilter = MouseFilterEnum.Ignore };
        var edgeR = new ColorRect { Color = color.Darker(0.2f), MouseFilter = MouseFilterEnum.Ignore };
        float a = x < 0 ? 1 : 0;
        foreach (var (r, l, w) in new[] { (band, x, width), (edgeL, x, 4f), (edgeR, x + width - 4, 4f) })
        {
            r.AnchorLeft = r.AnchorRight = a; r.AnchorTop = 0; r.AnchorBottom = 1;
            r.OffsetLeft = l; r.OffsetRight = l + w; r.OffsetTop = 6; r.OffsetBottom = -6;
            Deco.AddChild(r);
        }
        Corner(bow, x < 0 ? 1 : 0, 120, new Vector2(x + width / 2, 4));
    }
}
