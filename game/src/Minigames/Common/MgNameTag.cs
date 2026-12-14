using System;
using Godot;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// A player's gift-tag label (DESIGN §6): cream tag, name in ink, slot marker (shape + number in the slot colour) on
/// the left, slot-colour border; optional life pips. Drawn in 2D on the minigame HUD and positioned every frame
/// from a 3D point with <see cref="Follow"/>, so text stays crisp and never smaller than the design minimum.
/// </summary>
public partial class MgNameTag : Control
{
    public int Slot { get; private set; }
    public string PlayerName { get; private set; } = "";
    /// <summary>Text height in design pixels (the tag is about 1.5× this tall).</summary>
    public float TextSize { get; private set; } = 24;
    /// <summary>-1 = no pips; otherwise lives left of <see cref="MaxPips"/>.</summary>
    public int Pips { get; private set; } = -1;
    public int MaxPips { get; set; } = 3;
    public bool Dimmed { get; private set; }
    /// <summary>Lives shown by the tag's own background instead of pips: the slot-tinted fill covers Pips / MaxPips of
    /// the tag from the left, and each life lost turns another third white (Glide Academy).</summary>
    public bool LifeFill { get; set; }
    public bool Compact { get; private set; }
    /// <summary>Marker + number (+ pips) only: for 20+ players on one shared screen, where names would bury the scene.</summary>
    public bool Mini { get; private set; }

    private Vector2 _size;
    private float _fullW, _badgeW, _k, _kTarget;
    private float _punch;
    private Vector2 _pos;
    private bool _placed;

    /// <summary>Bottom centre of the tag as last placed by <see cref="Follow"/> (parent coordinates).</summary>
    public Vector2 Anchor { get; private set; }
    /// <summary>The tag's rectangle with its name showing, whatever its collapse state: what the overlap test works with.</summary>
    public Rect2 FullRect => new(Anchor - new Vector2(_fullW / 2, _size.Y), new Vector2(_fullW, _size.Y));
    /// <summary>The numbered badge alone (what a collapsed tag shrinks to).</summary>
    public Rect2 BadgeRect => new(Anchor - new Vector2(_badgeW / 2, _size.Y), new Vector2(_badgeW, _size.Y));
    /// <summary>True while the tag is (or is shrinking to) the numbered badge.</summary>
    public bool Collapsed => _kTarget > 0.5f;

    /// <summary>Slot marker (shape + number) left of the name; off = the name alone in its slot-colour border.</summary>
    public bool Marker { get; private set; } = true;

    public static MgNameTag Create(int slot, string name, float textSize = 24, bool compact = false, bool mini = false, bool marker = true)
    {
        var t = new MgNameTag { Slot = slot, PlayerName = mini ? "" : name, TextSize = textSize, Compact = compact, Mini = mini, Marker = marker || mini };
        t.MouseFilter = MouseFilterEnum.Ignore;
        t.ZIndex = 20;               // above comic pops and every other HUD effect (art review: names stay on top)
        t.ClipContents = true;      // the name must not spill out of the frame while it shrinks to the badge
        t.Name = "Tag" + slot;
        t.Measure();
        return t;
    }

    /// <summary>Name font size: the full text size, except on compact tags (crowded scenes), where the widest names
    /// the name budget allows (PLAN §3) shrink to 80 %: never cut off, never much wider than their neighbours.</summary>
    private int _nameSize;

    private static float WidestAt(int size)
    {
        float w = 0;
        foreach (var n in Ui.Kit.WidestNames) w = Mathf.Max(w, Mg.NameFont.GetStringSize(n, HorizontalAlignment.Left, -1, size).X);
        return w;
    }

    /// <summary>Widest the whole tag may be (0 = no limit); a longer name shrinks (down to 70 %) to fit.</summary>
    public float MaxWidth { get; private set; }

    /// <summary>Changes the text size and width limit (HUD tags that follow their cell's size); re-measures only on change.</summary>
    public void Configure(float textSize, float maxWidth)
    {
        textSize = Mathf.Round(textSize);
        if (Mathf.IsEqualApprox(textSize, TextSize) && Mathf.IsEqualApprox(maxWidth, MaxWidth)) return;
        TextSize = textSize;
        MaxWidth = maxWidth;
        Measure();
    }

    /// <summary>Badge diameter: 40 design px or more (the art review's TV-distance minimum), a quarter more than the name; a little
    /// more in a shape where the player's tag would be under 15 px (MgBadge.Radius).</summary>
    private float MarkerSize => Marker ? 2 * MgBadge.Radius(Slot, Mathf.Max(40, TextSize * 1.25f) / 2, 15) : 0;
    private const float Frame = 7;      // 3 px plum outline + 4 px slot-colour border

    private void Measure()
    {
        _nameSize = (int)TextSize;      // (a text-size change re-fits from the full size)
        if (Compact && PlayerName.Length > 0)
            _nameSize = Ui.Kit.FitSize(PlayerName, (int)TextSize, WidestAt((int)Mathf.Round(TextSize * 0.8f)) + 1, Mg.NameFont);
        if (MaxWidth > 0 && PlayerName.Length > 0)
            _nameSize = Ui.Kit.FitSize(PlayerName, _nameSize, MaxWidth - (Marker ? MarkerSize + 10 + TextSize * 0.55f : TextSize * 1.1f), Mg.NameFont, 0.7f);
        var ts = Mg.NameFont.GetStringSize(PlayerName, HorizontalAlignment.Left, -1, _nameSize);
        float h = Marker ? MarkerSize + 8 : TextSize * 1.5f;
        _badgeW = h + 4;      // collapsed: the badge alone (with lives it is a dial, see _Draw)
        _fullW = Mini ? _badgeW : Marker ? MarkerSize + 10 + ts.X + TextSize * 0.55f : ts.X + TextSize * 1.1f;
        if (Pips >= 0 && !LifeFill) _fullW += MaxPips * TextSize * 0.62f + 4;
        _size = new Vector2(Mathf.Lerp(_fullW, _badgeW, _k), h);
        Size = _size;
        PivotOffset = new Vector2(_size.X / 2, _size.Y);
        QueueRedraw();
    }

    /// <summary>Collapses the tag to its numbered badge (true) or shows the whole tag (false); animated.</summary>
    public void SetCollapsed(bool c)
    {
        if (!Marker || Mini) return;
        _kTarget = c ? 1 : 0;
    }

    /// <summary>Badge + name (true) or the name alone (false), switched live when the host changes the label setting;
    /// a name-only tag is always whole (never collapsed).</summary>
    public void SetMarker(bool marker)
    {
        marker |= Mini;
        if (marker == Marker) return;
        Marker = marker;
        if (!marker) { _k = 0; _kTarget = 0; }
        Measure();
    }

    public void SetPips(int n)
    {
        if (n == Pips) return;
        bool lost = Pips >= 0 && n < Pips;
        Pips = n;
        if (lost) { _punch = 1; _flash = 1; }
        Measure();
    }

    public void SetDimmed(bool d)
    {
        if (d == Dimmed) return;
        Dimmed = d;
        QueueRedraw();
    }

    public void Punch() => _punch = 1;

    /// <summary>Lives shown by the badge's dial (0..1 of the shape, eased towards Pips / MaxPips over about 0.3 s) and the
    /// flash of a life just lost.</summary>
    private float _dial = -1, _flash;
    private float DialTarget => Mathf.Clamp(Pips / (float)Mathf.Max(1, MaxPips), 0, 1);
    /// <summary>The badge doubles as the life meter (a dial) while the tag is folded to it: badge + name mode, with lives.</summary>
    private bool DialShown => Marker && Pips >= 0 && _k > 0.5f;

    /// <summary>Puts the tag's bottom centre above the projected 3D point; hides it behind the camera.</summary>
    public void Follow(Camera3D cam, Vector3 world, float lift = 0, double dt = 0.016, float smooth = 0)
    {
        // in the practice window the arena is filmed by a mirror camera (MgView): project through that one
        if (cam.HasMeta("practice_mirror") && cam.GetMeta("practice_mirror").AsGodotObject() is Camera3D mirror && IsInstanceValid(mirror))
            cam = mirror;
        if (cam.IsPositionBehind(world)) { Visible = false; return; }
        Vector2 vp = cam.GetViewport().GetVisibleRect().Size;
        Vector2 p = cam.UnprojectPosition(world);
        if (GetParent() is Control parent && vp.X > 0) p *= parent.Size / vp;
        p.Y -= lift;
        if (!_placed || smooth <= 0) { _pos = p; _placed = true; }
        else _pos = _pos.Lerp(p, Mg.Damp(smooth, dt));
        Anchor = _pos;
        Place();
        if (!Visible) Visible = true;
    }

    private void Place() => Position = new Vector2(Mathf.Round(Anchor.X - _size.X / 2), Mathf.Round(Anchor.Y - _size.Y));

    public override void _Process(double delta)
    {
        if (_punch > 0)
        {
            _punch = Mathf.Max(0, _punch - (float)delta * 4f);
            float s = 1 + 0.35f * Mathf.Sin(_punch * Mathf.Pi);
            Scale = new Vector2(s, s);
        }
        if (Pips >= 0)
        {
            float want = DialTarget;
            if (_dial < 0) _dial = want;
            if (!Mathf.IsEqualApprox(_dial, want) || _flash > 0)
            {
                _dial = Mathf.MoveToward(_dial, want, (float)delta / 0.3f / Mathf.Max(1, MaxPips));   // one life in 0.3 s
                _flash = Mathf.Max(0, _flash - (float)delta * 3.3f);
                if (DialShown) QueueRedraw();
            }
        }
        if (!Mathf.IsEqualApprox(_k, _kTarget))
        {
            _k = Mathf.MoveToward(_k, _kTarget, (float)delta * 7f);
            _size = new Vector2(Mathf.Lerp(_fullW, _badgeW, Mathf.SmoothStep(0, 1, _k)), _size.Y);
            Size = _size;
            PivotOffset = new Vector2(_size.X / 2, _size.Y);
            if (_placed) Place();
            QueueRedraw();
        }
    }

    /// <summary>The longest start of <paramref name="text"/> (whole grapheme clusters: an emoji is never split) at most
    /// <paramref name="width"/> wide.</summary>
    private static string FitPrefix(Font font, string text, int size, float width)
    {
        if (width <= 0) return "";
        if (font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X <= width) return text;
        var e = System.Globalization.StringInfo.GetTextElementEnumerator(text);
        int end = 0;
        while (e.MoveNext())
        {
            int next = e.ElementIndex + e.GetTextElement().Length;
            if (font.GetStringSize(text[..next], HorizontalAlignment.Left, -1, size).X > width) break;
            end = next;
        }
        return text[..end];
    }

    public override void _Draw()
    {
        var font = Mg.NameFont;
        Color slot = Mg.SlotColor(Slot);
        Color bg = Dimmed ? new Color("C9C6D2") : Mg.Cream;
        Color ink = Dimmed ? new Color("7A6F86") : Mg.Ink;
        if (Dimmed) slot = slot.Lerp(new Color("9A94A6"), 0.7f);
        float h = _size.Y, r = h * 0.5f;
        var rect = new Rect2(Vector2.Zero, _size);
        // plum outline, slot-colour border, opaque cream (art review: 3 px + 4 px)
        DrawStyle(rect, new Color(Mg.Ink, 0.95f), r);
        DrawStyle(rect.Grow(-3), slot, r - 3);
        var inner = rect.Grow(-Frame);
        // (a fill-meter tag folded to its badge has no room for the fill: the badge's dial shows the lives then)
        bool dial = DialShown;
        if (LifeFill && Pips >= 0 && !dial)
        {
            // lives: tinted fill for what is left, white for what is lost (from the right)
            DrawStyle(inner, Colors.White, r - Frame);
            float k = Mathf.Clamp(Pips / (float)Mathf.Max(1, MaxPips), 0, 1);
            if (k > 0) DrawFill(new Rect2(inner.Position, new Vector2(inner.Size.X * k, inner.Size.Y)), Dimmed ? bg : slot.Lerp(Colors.White, 0.55f), r - Frame, k >= 0.999f);
        }
        else DrawStyle(inner, bg, r - Frame);
        float ms = MarkerSize;
        // the player's badge (shape + slot colour + tag), pinned over the left end of the tag (left out on name-only tags)
        // folded with lives (badge + name mode), the badge is the life meter: its colour sweeps clockwise from 12 o'clock over
        // lives / max of the shape, the lost part dark; out (dimmed) keeps the knocked-out look
        if (Marker && dial && !Dimmed)
            MgBadge.DrawDial(this, new Vector2(h / 2, h / 2), ms * 0.5f, Slot, _dial < 0 ? DialTarget : _dial, _flash, 0, ink);
        else if (Marker)
            MgBadge.Draw(this, new Vector2(h / 2, h / 2), ms * 0.5f, Slot, 1, slot, Dimmed, 0, ink);
        // name and lives: while the tag shrinks to its badge (or grows back) the lives stay pinned right as long as they clear
        // the badge, and the name shows as much of itself as the pill has room for, fading on the way (never an empty pill)
        float fade = 1 - Mathf.Clamp(_k, 0, 1);
        float left = Marker ? ms + 10 : TextSize * 0.55f;
        bool pips = Pips >= 0 && !LifeFill && fade > 0.01f && !dial;
        float px = _size.X - TextSize * 0.4f - MaxPips * TextSize * 0.62f + TextSize * 0.3f;
        if (pips && _k > 0.001f && px - TextSize * 0.3f < left - 6) pips = false;
        if (fade > 0.01f && PlayerName.Length > 0)
        {
            float baseY = h / 2 + font.GetAscent(_nameSize) - font.GetHeight(_nameSize) / 2;
            float room = (pips ? px - TextSize * 0.3f - 4 : _size.X - TextSize * 0.4f) - left;
            string shown = _k > 0.001f ? FitPrefix(font, PlayerName, _nameSize, room) : PlayerName;
            if (shown.Length > 0) DrawString(font, new Vector2(left, baseY), shown, HorizontalAlignment.Left, -1, _nameSize, new Color(ink, fade));
        }
        if (pips)
        {
            for (int i = 0; i < MaxPips; i++)
            {
                var c = new Vector2(px + i * TextSize * 0.62f, h / 2);
                DrawMarker(this, 5, c, TextSize * 0.3f, i < Pips ? Mg.Red : new Color("D9D2DD"), i < Pips ? Mg.Ink : new Color("A79DB0"), 0);
            }
        }
    }

    /// <summary>A fill from the left edge: rounded on the left; also on the right only when it reaches the end.</summary>
    private void DrawFill(Rect2 rect, Color col, float radius, bool full)
    {
        int r = (int)Mathf.Max(1, radius);
        var sb = new StyleBoxFlat { BgColor = col, CornerRadiusTopLeft = r, CornerRadiusBottomLeft = r, CornerRadiusTopRight = full ? r : 0, CornerRadiusBottomRight = full ? r : 0, AntiAliasing = true };
        DrawStyleBox(sb, rect);
    }

    private void DrawStyle(Rect2 rect, Color col, float radius)
    {
        int r = (int)Mathf.Max(1, radius);
        var sb = new StyleBoxFlat { BgColor = col, CornerRadiusTopLeft = r, CornerRadiusTopRight = r, CornerRadiusBottomLeft = r, CornerRadiusBottomRight = r, AntiAliasing = true };
        DrawStyleBox(sb, rect);
    }

    /// <summary>Slot marker shape: 0 circle, 1 triangle, 2 square, 3 diamond, 4 star, 5 heart (filled + ink outline).</summary>
    public static void DrawMarker(CanvasItem ci, int shape, Vector2 c, float r, Color fill, Color ink, int tone)
    {
        Vector2[] pts = MarkerPoints(shape, c, r);
        ci.DrawColoredPolygon(pts, fill);
        var closed = new Vector2[pts.Length + 1];
        Array.Copy(pts, closed, pts.Length);
        closed[^1] = pts[0];
        ci.DrawPolyline(closed, ink, Mathf.Max(1.5f, r * 0.16f), true);
    }

    public static Vector2[] MarkerPoints(int shape, Vector2 c, float r)
    {
        switch (shape)
        {
            case 1:
                return [c + new Vector2(0, -r * 1.08f), c + new Vector2(r * 1.05f, r * 0.82f), c + new Vector2(-r * 1.05f, r * 0.82f)];
            case 2:
                return [c + new Vector2(-r * 0.86f, -r * 0.86f), c + new Vector2(r * 0.86f, -r * 0.86f), c + new Vector2(r * 0.86f, r * 0.86f), c + new Vector2(-r * 0.86f, r * 0.86f)];
            case 3:
                return [c + new Vector2(0, -r * 1.1f), c + new Vector2(r * 1.0f, 0), c + new Vector2(0, r * 1.1f), c + new Vector2(-r * 1.0f, 0)];
            case 4:
            {
                var p = new Vector2[10];
                for (int k = 0; k < 10; k++)
                {
                    float a = -Mathf.Pi / 2 + Mathf.Tau * k / 10;
                    float rr = k % 2 == 0 ? r * 1.15f : r * 0.58f;
                    p[k] = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * rr;
                }
                return p;
            }
            case 5:
            {
                var p = new Vector2[20];
                for (int k = 0; k < 20; k++)
                {
                    float t = Mathf.Tau * k / 20;
                    float x = 16 * Mathf.Pow(Mathf.Sin(t), 3);
                    float y = 13 * Mathf.Cos(t) - 5 * Mathf.Cos(2 * t) - 2 * Mathf.Cos(3 * t) - Mathf.Cos(4 * t);
                    p[k] = c + new Vector2(x, -y - 1.5f) * (r / 15f);
                }
                return p;
            }
            default:
            {
                var p = new Vector2[20];
                for (int k = 0; k < 20; k++)
                {
                    float a = Mathf.Tau * k / 20;
                    p[k] = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                }
                return p;
            }
        }
    }
}
