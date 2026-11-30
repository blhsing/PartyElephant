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
    private float _punch;
    private Vector2 _pos;
    private bool _placed;

    /// <summary>Slot marker (shape + number) left of the name; off = the name alone in its slot-colour border.</summary>
    public bool Marker { get; private set; } = true;

    public static MgNameTag Create(int slot, string name, float textSize = 24, bool compact = false, bool mini = false, bool marker = true)
    {
        var t = new MgNameTag { Slot = slot, PlayerName = mini ? "" : name, TextSize = textSize, Compact = compact, Mini = mini, Marker = marker || mini };
        t.MouseFilter = MouseFilterEnum.Ignore;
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
        foreach (var n in Ui.Kit.WidestNames) w = Mathf.Max(w, Mg.Font.GetStringSize(n, HorizontalAlignment.Left, -1, size).X);
        return w;
    }

    private float MarkerSize => Marker ? TextSize * 1.25f : 0;

    private void Measure()
    {
        _nameSize = (int)TextSize;
        if (Compact && PlayerName.Length > 0)
            _nameSize = Ui.Kit.FitSize(PlayerName, (int)TextSize, WidestAt((int)Mathf.Round(TextSize * 0.8f)) + 1, Mg.Font);
        var ts = Mg.Font.GetStringSize(PlayerName, HorizontalAlignment.Left, -1, _nameSize);
        float h = TextSize * 1.5f;
        float w = Mini ? MarkerSize + 8 : Marker ? MarkerSize + 6 + ts.X + TextSize * 0.55f : ts.X + TextSize * 1.1f;
        if (Mini && Pips >= 0 && !LifeFill) w += 2;
        if (Pips >= 0 && !LifeFill) w += MaxPips * TextSize * 0.62f + 4;
        _size = new Vector2(w, h);
        Size = _size;
        PivotOffset = new Vector2(_size.X / 2, _size.Y);
        QueueRedraw();
    }

    public void SetPips(int n)
    {
        if (n == Pips) return;
        bool lost = Pips >= 0 && n < Pips;
        Pips = n;
        if (lost) _punch = 1;
        Measure();
    }

    public void SetDimmed(bool d)
    {
        if (d == Dimmed) return;
        Dimmed = d;
        QueueRedraw();
    }

    public void Punch() => _punch = 1;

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
        Position = new Vector2(Mathf.Round(_pos.X - _size.X / 2), Mathf.Round(_pos.Y - _size.Y));
        if (!Visible) Visible = true;
    }

    public override void _Process(double delta)
    {
        if (_punch > 0)
        {
            _punch = Mathf.Max(0, _punch - (float)delta * 4f);
            float s = 1 + 0.35f * Mathf.Sin(_punch * Mathf.Pi);
            Scale = new Vector2(s, s);
        }
    }

    public override void _Draw()
    {
        var font = Mg.Font;
        Color slot = Mg.SlotColor(Slot);
        Color bg = Dimmed ? new Color("C9C6D2") : Mg.Cream;
        Color ink = Dimmed ? new Color("7A6F86") : Mg.Ink;
        if (Dimmed) slot = slot.Lerp(new Color("9A94A6"), 0.7f);
        float h = _size.Y, r = h * 0.42f;
        var rect = new Rect2(Vector2.Zero, _size);
        DrawStyle(rect.Grow(2.5f), new Color(Mg.Ink, 0.9f), r + 2.5f);
        DrawStyle(rect, slot, r);
        var inner = rect.Grow(-2.5f);
        if (LifeFill && Pips >= 0)
        {
            // lives: tinted fill for what is left, white for what is lost (from the right)
            DrawStyle(inner, Colors.White, r - 2.5f);
            float k = Mathf.Clamp(Pips / (float)Mathf.Max(1, MaxPips), 0, 1);
            if (k > 0) DrawFill(new Rect2(inner.Position, new Vector2(inner.Size.X * k, inner.Size.Y)), Dimmed ? bg : slot.Lerp(Colors.White, 0.55f), r - 2.5f, k >= 0.999f);
        }
        else DrawStyle(inner, bg, r - 2.5f);
        float ms = MarkerSize;
        // marker (left out on name-only tags)
        if (Marker) {
        var mc = new Vector2(ms / 2 + 4, h / 2);
        DrawMarker(this, Mg.SlotMarker(Slot), mc, ms * 0.46f, slot, ink, Mg.SlotTone(Slot));
        string num = (Slot + 1).ToString();
        int ns = (int)(TextSize * (num.Length > 1 ? 0.62f : 0.72f));
        var nsz = font.GetStringSize(num, HorizontalAlignment.Left, -1, ns);
        Color numCol = Dimmed ? Colors.White : Mg.SlotTextWhite(Slot) ? Colors.White : Mg.Ink;
        DrawString(font, mc + new Vector2(-nsz.X / 2, font.GetAscent(ns) - font.GetHeight(ns) / 2 + 0.5f), num, HorizontalAlignment.Left, -1, ns, numCol);
        }
        // name
        float x = Marker ? ms + 8 : TextSize * 0.55f;
        float baseY = h / 2 + font.GetAscent(_nameSize) - font.GetHeight(_nameSize) / 2;
        DrawString(font, new Vector2(x, baseY), PlayerName, HorizontalAlignment.Left, -1, _nameSize, ink);
        if (Pips >= 0 && !LifeFill)
        {
            float px = _size.X - TextSize * 0.4f - MaxPips * TextSize * 0.62f + TextSize * 0.3f;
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
