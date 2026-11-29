using System;
using Godot;

namespace PartyElephant.Game.Ui;

/// <summary>A round "bauble" badge: coloured disc with ink ring, gloss and an <see cref="Icon"/> glyph or short text.</summary>
public partial class Bubble : Control
{
    private string _glyph;
    private Color _color;
    private string? _text;

    public Bubble(string glyph, Color color, float size = 44, string? text = null)
    {
        _glyph = glyph;
        _color = color;
        _text = text;
        CustomMinimumSize = new Vector2(size, size);
        MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
    }

    public Bubble() : this("info", Pal.Ice) { }

    public void Set(string glyph, Color color, string? text = null)
    {
        if (glyph == _glyph && color == _color && text == _text) return;
        _glyph = glyph; _color = color; _text = text;
        QueueRedraw();
    }

    public string Glyph => _glyph;

    public override void _Draw() => Draw(this, new Rect2(Vector2.Zero, Size), _glyph, _color, _text);

    public static void Draw(CanvasItem ci, Rect2 rect, string glyph, Color color, string? text = null)
    {
        float r = Math.Min(rect.Size.X, rect.Size.Y) / 2;
        var c = rect.GetCenter();
        float ink = Math.Max(2.5f, r * 0.14f);
        ci.DrawCircle(c + new Vector2(0, r * 0.12f), r, new Color(Pal.Ink, 0.3f), true, -1, true);
        ci.DrawCircle(c, r, Pal.Ink, true, -1, true);
        ci.DrawCircle(c, r - ink, color, true, -1, true);
        ci.DrawArc(c, r - ink * 2.1f, Mathf.DegToRad(200), Mathf.DegToRad(285), 16, new Color(1, 1, 1, 0.55f), ink * 0.9f, true);
        bool light = color.Luminance > 0.62f;
        var fg = light ? Pal.Ink : Pal.Snow;
        if (text is not null)
        {
            int fs = (int)(r * (text.Length > 2 ? 0.72f : text.Length > 1 ? 0.95f : 1.15f));
            Kit.DrawTextCentered(ci, Fonts.Black, c, text, fs, fg, light ? 0 : Math.Max(3, fs / 5), Pal.Ink);
        }
        else
        {
            float k = r * 1.05f;
            Icon.Draw(ci, glyph, new Rect2(c - new Vector2(k, k) / 2, new Vector2(k, k)), fg);
        }
    }
}
