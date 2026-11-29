using System;
using Godot;

namespace PartyElephant.Game.Ui;

/// <summary>Player slot marker (docs/DESIGN.md §6): slot colour + one of six shapes + the slot number.</summary>
public partial class SlotMarker : Control
{
    private int _slot;
    public bool ShowNumber { get; set; } = true;

    public SlotMarker(int slot, float size = 44)
    {
        _slot = slot;
        CustomMinimumSize = new Vector2(size, size);
        MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
    }

    public SlotMarker() : this(0) { }

    public int Slot { get => _slot; set { _slot = value; QueueRedraw(); } }

    public override void _Draw() => Draw(this, new Rect2(Vector2.Zero, Size), _slot, ShowNumber);

    public static void Draw(CanvasItem ci, Rect2 rect, int slot, bool number = true)
    {
        float r = Math.Min(rect.Size.X, rect.Size.Y) / 2f;
        var c = rect.GetCenter();
        var col = Pal.Slot(slot);
        float ink = Math.Max(2.5f, r * 0.16f);
        int shape = Pal.Shape(slot);
        var pts = ShapePoints(shape, c, r - ink * 0.6f);
        // white sticker edge, ink outline, fill
        Outline(ci, pts, Pal.Snow, ink * 2.6f);
        Outline(ci, pts, Pal.Ink, ink * 1.5f);
        ci.DrawColoredPolygon(pts, col);
        if (Pal.Tone(slot) == 1)
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.Tau / 6 + 0.5f;
                ci.DrawCircle(c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r * 0.52f, r * 0.07f, new Color(1, 1, 1, 0.75f), true, -1, true);
            }
        if (!number) return;
        string text = (slot + 1).ToString();
        int fs = (int)(r * (text.Length > 1 ? 0.92f : 1.08f));
        var off = shape == 1 ? new Vector2(0, r * 0.16f) : shape == 5 ? new Vector2(0, -r * 0.06f) : Vector2.Zero;
        var tc = Pal.TextOn(slot);
        Kit.DrawTextCentered(ci, Fonts.Black, c + off, text, fs, tc, tc == Pal.Snow ? Math.Max(3, fs / 5) : 0, Pal.Ink);
    }

    private static void Outline(CanvasItem ci, Vector2[] pts, Color col, float width)
    {
        var closed = new Vector2[pts.Length + 1];
        pts.CopyTo(closed, 0);
        closed[^1] = pts[0];
        ci.DrawPolyline(closed, col, width, true);
        foreach (var p in pts) ci.DrawCircle(p, width / 2, col, true, -1, true);
    }

    public static Vector2[] ShapePoints(int shape, Vector2 c, float r)
    {
        switch (shape)
        {
            case 1: // triangle
                return [c + new Vector2(0, -r * 1.02f), c + new Vector2(r * 1.02f, r * 0.82f), c + new Vector2(-r * 1.02f, r * 0.82f)];
            case 2: // square
            {
                float k = r * 0.84f;
                return [c + new Vector2(-k, -k), c + new Vector2(k, -k), c + new Vector2(k, k), c + new Vector2(-k, k)];
            }
            case 3: // diamond
                return [c + new Vector2(0, -r * 1.05f), c + new Vector2(r * 0.98f, 0), c + new Vector2(0, r * 1.05f), c + new Vector2(-r * 0.98f, 0)];
            case 4: // star
            {
                var p = new Vector2[10];
                for (int i = 0; i < 10; i++)
                {
                    float a = -Mathf.Pi / 2 + i * Mathf.Pi / 5, rr = i % 2 == 0 ? r * 1.12f : r * 0.62f;
                    p[i] = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * rr + new Vector2(0, r * 0.06f);
                }
                return p;
            }
            case 5: // heart
            {
                var p = new Vector2[28];
                for (int i = 0; i < p.Length; i++)
                {
                    float t = i * Mathf.Tau / p.Length;
                    float x = 16 * Mathf.Pow(Mathf.Sin(t), 3);
                    float y = -(13 * Mathf.Cos(t) - 5 * Mathf.Cos(2 * t) - 2 * Mathf.Cos(3 * t) - Mathf.Cos(4 * t));
                    p[i] = c + new Vector2(x, y + 2) / 16f * r * 0.98f;
                }
                return p;
            }
            default: // circle
            {
                var p = new Vector2[32];
                for (int i = 0; i < p.Length; i++)
                {
                    float a = i * Mathf.Tau / p.Length;
                    p[i] = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r * 0.94f;
                }
                return p;
            }
        }
    }
}
