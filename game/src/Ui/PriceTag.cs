using System;
using System.Collections.Generic;
using Godot;
using PartyElephant.Core;

namespace PartyElephant.Game.Ui;

/// <summary>
/// The AI price estimate on a gift's polaroid (docs/GIFT_PRICE_PLAN.md §4, astra's design): a perforated cream ticket
/// on the photo's lower-left corner with the total ("約 NT$400–600" / "≈ NT$400–600" / "≥ NT$400") and a gold count
/// chip ("3 件" / "3 items") when several items; while the lookup runs a frost ticket with "估價中…" and a sweeping
/// shimmer; a failure fades it out. Pops in whenever the estimate arrives; swings gently while idle. No sound.
/// </summary>
public partial class PriceTag : Control
{
    private enum Look { None, Pending, Ready }

    private Look _look = Look.None;
    private string _text = "", _chip = "";
    private int _font = 24;
    private double _t;
    private Tween? _tween;
    private float _maxWidth = 230;

    private static readonly Color FrostFill = new(new Color("EAF4FF"), 0.88f);
    public const float Notch = 7, Corner = 8;

    public PriceTag()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
    }

    /// <summary>The text of the ready ticket (tests and screenshots).</summary>
    public string Text => _look == Look.Ready ? _text : "";
    public string Chip => _look == Look.Ready ? _chip : "";
    public bool Pending => _look == Look.Pending;

    /// <summary>Shows the gift's price state; <paramref name="maxWidth"/> keeps it clear of the steal pips and the crop badge.</summary>
    public void Show(PriceStatus status, GiftPrice? price, bool small, float maxWidth)
    {
        _maxWidth = Math.Max(60, maxWidth);
        string lang = I18n.Language;
        var look = price is not null && status == PriceStatus.Ready ? Look.Ready : status == PriceStatus.Pending ? Look.Pending : Look.None;
        string text = look switch
        {
            Look.Ready => GiftPricing.Total(price!, lang),
            Look.Pending => I18n.IsZh ? "估價中…" : "pricing…",
            _ => "",
        };
        string chip = look == Look.Ready ? GiftPricing.CountChip(price!, lang) ?? "" : "";
        if (small && chip.Length > 0 && I18n.IsZh) chip = chip.Replace(" ", "");
        int font = small ? 20 : 24;
        bool changed = look != _look || text != _text || chip != _chip || font != _font;
        var was = _look;
        string oldText = _text;
        if (_fading && look == Look.None) return;
        _fading = false;
        _text = text; _chip = chip; _font = font;
        if (!changed) { Fit(); return; }
        _look = look;
        Fit();
        _tween?.Kill();
        if (look == Look.None)
        {
            if (was == Look.Pending && status == PriceStatus.Failed && Visible && IsInsideTree())
            {
                // failed: 160 ms ease-in fade, scale to 0.96, then gone
                _look = Look.Pending; // keep drawing the pending ticket while it fades
                _fading = true;
                _text = oldText;
                _tween = CreateTween().SetParallel();
                _tween.TweenProperty(this, "modulate:a", 0f, 0.16).SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Quad);
                _tween.TweenProperty(this, "scale", new Vector2(0.96f, 0.96f), 0.16).SetEase(Tween.EaseType.In);
                _tween.Chain().TweenCallback(Callable.From(() => { _look = Look.None; _fading = false; Visible = false; Modulate = Colors.White; Scale = Vector2.One; }));
            }
            else { Visible = false; Modulate = Colors.White; Scale = Vector2.One; }
            return;
        }
        Visible = true;
        Modulate = Colors.White;
        if (look == Look.Ready && IsInsideTree())
        {
            // pop: 0.80 → 1.06 (170 ms) → 1.00 (280 ms)
            PivotOffset = Size / 2;
            Scale = new Vector2(0.8f, 0.8f);
            Modulate = new Color(1, 1, 1, 0);
            _tween = CreateTween();
            _tween.SetParallel();
            _tween.TweenProperty(this, "modulate:a", 1f, 0.17);
            _tween.TweenProperty(this, "scale", new Vector2(1.06f, 1.06f), 0.17).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            _tween.Chain().TweenProperty(this, "scale", Vector2.One, 0.11).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
            _t = 0;
        }
        else Scale = Vector2.One;
        QueueRedraw();
    }

    /// <summary>Width from the text (fitted down to 18 px), height 44-52.</summary>
    private void Fit()
    {
        if (_look == Look.None) return;
        var font = Fonts.Bold;
        float pad = 14, perf = 12;
        int size = _font;
        float tw = font.GetStringSize(_text, HorizontalAlignment.Left, -1, size).X;
        while (tw + pad * 2 + perf > _maxWidth && size > 18) { size--; tw = font.GetStringSize(_text, HorizontalAlignment.Left, -1, size).X; }
        _drawSize = size;
        float w = Math.Min(_maxWidth, Math.Max(tw + pad * 2 + perf, 96));
        var s = new Vector2(Mathf.Round(w), _font >= 24 ? 48 : 44);
        if (Size != s) Size = s;
        PivotOffset = Size / 2;
        QueueRedraw();
    }

    private int _drawSize = 24;
    private bool _fading;

    public override void _Process(double delta)
    {
        if (!Visible) return;
        _t += delta;
        // idle swing between -3° and +1° over 2.8 s; base tilt -2°
        Rotation = Mathf.DegToRad(-1f + 2f * Mathf.Sin((float)(_t * Math.Tau / 2.8)));
        if (_look == Look.Pending) QueueRedraw();
    }

    /// <summary>Rounded ticket with a semicircular notch in the middle of each short side.</summary>
    public static Vector2[] TicketShape(Rect2 r, float corner = Corner, float notch = Notch)
    {
        var pts = new List<Vector2>();
        void Arc(Vector2 c, float rad, float a0, float a1, int n)
        {
            for (int i = 0; i <= n; i++) { float a = a0 + (a1 - a0) * i / n; pts.Add(c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * rad); }
        }
        float x0 = r.Position.X, y0 = r.Position.Y, x1 = r.End.X, y1 = r.End.Y, my = (y0 + y1) / 2;
        const float P = Mathf.Pi;
        Arc(new Vector2(x0 + corner, y0 + corner), corner, P, P * 1.5f, 5);         // top-left
        Arc(new Vector2(x1 - corner, y0 + corner), corner, P * 1.5f, P * 2f, 5);    // top-right
        Arc(new Vector2(x1, my), notch, -P / 2, -P * 1.5f, 8);                      // right notch (inward)
        Arc(new Vector2(x1 - corner, y1 - corner), corner, 0, P / 2, 5);            // bottom-right
        Arc(new Vector2(x0 + corner, y1 - corner), corner, P / 2, P, 5);            // bottom-left
        Arc(new Vector2(x0, my), notch, P / 2, -P / 2, 8);                          // left notch (inward)
        return pts.ToArray();
    }

    public override void _Draw()
    {
        if (_look == Look.None) return;
        var r = new Rect2(Vector2.Zero, Size);
        var shape = TicketShape(r);
        var closed = new Vector2[shape.Length + 1];
        shape.CopyTo(closed, 0);
        closed[^1] = shape[0];
        bool ready = _look == Look.Ready;

        // shadow 0 5 10 plum 35 %, white sticker edge 2 px, plum outline 3 px
        var shadow = Array.ConvertAll(shape, p => p + new Vector2(0, 5));
        DrawColoredPolygon(shadow, new Color(Pal.Ink, ready ? 0.3f : 0.18f));
        DrawPolyline(closed, Pal.Snow, ready ? 7 : 6, true);
        DrawColoredPolygon(shape, ready ? Pal.Cream : FrostFill);
        DrawPolyline(closed, ready ? Pal.Ink : new Color(Pal.Ink, 0.45f), ready ? 3 : 2, true);

        // dotted perforation 8 px from the right edge
        float px = Size.X - 8 - 4;
        for (float y = 6; y < Size.Y - 6; y += 5) DrawRect(new Rect2(px, y, 1.5f, 2.5f), new Color(Pal.Ink, ready ? 0.45f : 0.3f));

        if (!ready)
        {
            // shimmer: a soft white band (28 % of the width) sweeping left to right every 1.2 s
            float bw = Size.X * 0.28f, phase = (float)(_t % 1.2 / 1.2);
            float cx = -bw + (Size.X + bw * 2) * phase;
            float l = Math.Max(4, cx - bw / 2), m = Math.Clamp(cx, 4, Size.X - 4), rr = Math.Min(Size.X - 4, cx + bw / 2);
            float t0 = 4, t1 = Size.Y - 4;
            var clear = new Color(1, 1, 1, 0); var hi = new Color(1, 1, 1, 0.75f);
            if (m > l) DrawPolygon([new(l, t0), new(m, t0), new(m, t1), new(l, t1)], [clear, hi, hi, clear]);
            if (rr > m) DrawPolygon([new(m, t0), new(rr, t0), new(rr, t1), new(m, t1)], [hi, clear, clear, hi]);
        }

        var font = Fonts.Bold;
        var textCentre = new Vector2((Size.X - 10) / 2, Size.Y / 2);
        Kit.DrawTextCentered(this, font, textCentre, _text, _drawSize, ready ? Pal.Ink : Pal.InkSoft);

        if (ready && _chip.Length > 0)
        {
            // gold count chip on the upper-right corner, tilted +3°
            int cs = _font >= 24 ? 22 : 18;
            var cw = Math.Max(34, Fonts.Black.GetStringSize(_chip, HorizontalAlignment.Left, -1, cs).X + 14);
            var cr = new Rect2(Size.X - cw + 8, -21, cw, 28); // sits on the top edge, clear of the total's text
            DrawSetTransform(cr.GetCenter(), Mathf.DegToRad(3), Vector2.One);
            var local = new Rect2(-cr.Size / 2, cr.Size);
            var sb = new StyleBoxFlat { BgColor = Pal.Gold, BorderColor = Pal.Ink, CornerDetail = 6, AntiAliasing = true };
            sb.SetBorderWidthAll(3);
            sb.SetCornerRadiusAll(14);
            DrawStyleBox(sb, local);
            Kit.DrawTextCentered(this, Fonts.Black, Vector2.Zero, _chip, cs, Pal.Ink);
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }
    }
}

/// <summary>
/// The item receipt under the TV hover preview's caption: up to 4 item rows (name left with ellipsis, exact price
/// right), "+N more", "+N not priced", the total, and the small "AI estimate" note. Height from <see cref="Measure"/>.
/// </summary>
public partial class PriceReceipt : Control
{
    private IReadOnlyList<(string Text, string Price, string Kind)> _lines = [];
    public const float Row = 38, Small = 32, TotalRow = 46, PadX = 18, PadY = 14, NoteRow = 30;
    public const int MaxRows = 4;

    public PriceReceipt() { MouseFilter = MouseFilterEnum.Ignore; Visible = false; }

    public IReadOnlyList<(string Text, string Price, string Kind)> Lines => _lines;

    public void Set(GiftPrice? price)
    {
        _lines = price is null ? [] : GiftPricing.Lines(price, I18n.Language, MaxRows);
        Visible = _lines.Count > 0;
        QueueRedraw();
    }

    /// <summary>Height the receipt needs (0 when hidden).</summary>
    public float Measure()
    {
        if (_lines.Count == 0) return 0;
        float h = PadY * 2 + NoteRow;
        foreach (var l in _lines) h += l.Kind switch { "item" => Row, "total" => TotalRow, _ => Small };
        return h;
    }

    public override void _Draw()
    {
        if (_lines.Count == 0) return;
        var r = new Rect2(Vector2.Zero, Size);
        var shadow = new StyleBoxFlat { BgColor = new Color(Pal.Ink, 0.28f), CornerDetail = 8, AntiAliasing = true };
        shadow.SetCornerRadiusAll(16);
        DrawStyleBox(shadow, new Rect2(r.Position + new Vector2(0, 5), r.Size));
        var edge = new StyleBoxFlat { BgColor = Pal.Snow, CornerDetail = 8, AntiAliasing = true };
        edge.SetCornerRadiusAll(17);
        DrawStyleBox(edge, r.Grow(3));
        var sb = new StyleBoxFlat { BgColor = Pal.Cream, BorderColor = Pal.Ink, CornerDetail = 8, AntiAliasing = true };
        sb.SetBorderWidthAll(4);
        sb.SetCornerRadiusAll(14);
        DrawStyleBox(sb, r);

        var font = Fonts.Bold;
        var sand = new Color("EAD9BD");
        float y = PadY, x0 = PadX, x1 = Size.X - PadX;
        string? prevKind = null;
        foreach (var (text, price, kind) in _lines)
        {
            float h = kind switch { "item" => Row, "total" => TotalRow, _ => Small };
            if (prevKind is not null && (kind == "item" || kind == "total")) Dotted(x0, x1, y, sand);
            int size = kind switch { "item" => 32, "total" => 34, _ => 28 };
            var color = kind switch { "unpriced" => Pal.Berry, "more" => Pal.InkSoft, _ => Pal.Ink };
            float baseY = y + (kind == "total" ? 8 : 0) + (h - (kind == "total" ? 8 : 0)) / 2 + (font.GetAscent(size) - font.GetDescent(size)) / 2;
            if (kind == "total")
            {
                string line = text + " " + price;
                DrawString(font, new Vector2(x0, baseY), line, HorizontalAlignment.Left, x1 - x0, size, color);
            }
            else
            {
                float pw = price.Length > 0 ? Fonts.Black.GetStringSize(price, HorizontalAlignment.Left, -1, size).X : 0;
                float nameMax = price.Length > 0 ? Math.Max(40, Math.Min((x1 - x0) * 0.64f, (x1 - x0) - pw - 16)) : x1 - x0;
                DrawString(font, new Vector2(x0, baseY), Ellipsize(font, text, size, nameMax), HorizontalAlignment.Left, -1, size, color);
                if (price.Length > 0) DrawString(Fonts.Black, new Vector2(x1 - pw, baseY), price, HorizontalAlignment.Left, -1, size, color);
            }
            y += h;
            prevKind = kind;
        }
        // AI note bottom-right with a grape sparkle
        string note = GiftPricing.Note(I18n.Language);
        var ns = Fonts.Body.GetStringSize(note, HorizontalAlignment.Left, -1, 24);
        float ny = y + NoteRow / 2 + 4;
        float nx = x1 - ns.X;
        DrawStar(new Vector2(nx - 12, ny), 6, Pal.Grape);
        DrawString(Fonts.Body, new Vector2(nx, ny + (Fonts.Body.GetAscent(24) - Fonts.Body.GetDescent(24)) / 2), note, HorizontalAlignment.Left, -1, 24, Pal.InkSoft);
    }

    private void Dotted(float x0, float x1, float y, Color c)
    {
        for (float x = x0; x < x1; x += 6) DrawRect(new Rect2(x, y - 0.5f, 2.5f, 1.5f), c);
    }

    private void DrawStar(Vector2 c, float r, Color col)
    {
        var pts = new Vector2[8];
        for (int i = 0; i < 8; i++)
        {
            float a = Mathf.Pi / 4 * i - Mathf.Pi / 2;
            pts[i] = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (i % 2 == 0 ? r : r * 0.35f);
        }
        DrawColoredPolygon(pts, col);
    }

    public static string Ellipsize(Font font, string s, int size, float max)
    {
        if (font.GetStringSize(s, HorizontalAlignment.Left, -1, size).X <= max) return s;
        for (int n = s.Length - 1; n > 0; n--)
        {
            string t = s[..n].TrimEnd() + "…";
            if (font.GetStringSize(t, HorizontalAlignment.Left, -1, size).X <= max) return t;
        }
        return "…";
    }
}
