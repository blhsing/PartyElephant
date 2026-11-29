using System;
using Godot;

namespace PartyElephant.Game.Ui;

/// <summary>
/// Vector icons drawn in code on a 64-unit grid (rounded strokes and fills, crisp at any size): check, cross,
/// hourglass, wifi, wifiOff, lock, star, heart, gift, camera, music, sound, mute, gear, pause, play, save, history,
/// lang, crown, up, down, plus, minus, bot, phone, steal, kick, back, refresh, trash, clock, users, warn, info,
/// snow, door, flag, eye, hand.
/// </summary>
public partial class Icon : Control
{
    private string _glyph;
    private Color _color;

    public Icon(string glyph, float size = 40, Color? color = null)
    {
        _glyph = glyph;
        _color = color ?? Pal.Ink;
        CustomMinimumSize = new Vector2(size, size);
        MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
    }

    public Icon() : this("info") { }

    public string Glyph { get => _glyph; set { _glyph = value; QueueRedraw(); } }
    public Color Color { get => _color; set { _color = value; QueueRedraw(); } }

    public override void _Draw() => Draw(this, _glyph, new Rect2(Vector2.Zero, Size), _color);

    public static void Draw(CanvasItem ci, string glyph, Rect2 rect, Color col)
    {
        float s = Math.Min(rect.Size.X, rect.Size.Y) / 64f;
        var o = rect.Position + (rect.Size - new Vector2(64, 64) * s) / 2;
        Vector2 P(float x, float y) => o + new Vector2(x, y) * s;
        float w = 7 * s;
        void Line(Color c, float width, params float[] xy)
        {
            var pts = new Vector2[xy.Length / 2];
            for (int i = 0; i < pts.Length; i++) pts[i] = P(xy[i * 2], xy[i * 2 + 1]);
            if (pts.Length >= 2) ci.DrawPolyline(pts, c, width, true);
            ci.DrawCircle(pts[0], width / 2, c, true, -1, true);
            ci.DrawCircle(pts[^1], width / 2, c, true, -1, true);
            for (int i = 1; i < pts.Length - 1; i++) ci.DrawCircle(pts[i], width / 2, c, true, -1, true);
        }
        void L(params float[] xy) => Line(col, w, xy);
        void Dot(float x, float y, float r, Color? c = null) => ci.DrawCircle(P(x, y), r * s, c ?? col, true, -1, true);
        void Ring(float x, float y, float r, float width = 7) => ci.DrawArc(P(x, y), r * s, 0, Mathf.Tau, 48, col, width * s, true);
        void Arc(float x, float y, float r, float a0, float a1, float width = 7)
        {
            ci.DrawArc(P(x, y), r * s, Mathf.DegToRad(a0), Mathf.DegToRad(a1), 32, col, width * s, true);
            foreach (var a in new[] { a0, a1 })
                ci.DrawCircle(P(x, y) + new Vector2(Mathf.Cos(Mathf.DegToRad(a)), Mathf.Sin(Mathf.DegToRad(a))) * r * s, width * s / 2, col, true, -1, true);
        }
        void Poly(Color c, params float[] xy)
        {
            var pts = new Vector2[xy.Length / 2];
            for (int i = 0; i < pts.Length; i++) pts[i] = P(xy[i * 2], xy[i * 2 + 1]);
            ci.DrawColoredPolygon(pts, c);
            var closed = new Vector2[pts.Length + 1];
            pts.CopyTo(closed, 0);
            closed[^1] = pts[0];
            ci.DrawPolyline(closed, c, 1.5f * s, true);
        }
        void Box(float x, float y, float bw, float bh, float r, Color? c = null)
        {
            var sb = new StyleBoxFlat { BgColor = c ?? col, AntiAliasing = true };
            sb.SetCornerRadiusAll((int)MathF.Round(r * s));
            ci.DrawStyleBox(sb, new Rect2(P(x, y), new Vector2(bw, bh) * s));
        }
        var hole = col.Luminance > 0.7f ? new Color(Pal.Ink, 0.55f) : col.Lerp(Pal.Snow, 0.82f);

        switch (glyph)
        {
            case "check": Line(col, 9 * s, 12, 34, 26, 48, 52, 16); break;
            case "cross": Line(col, 9 * s, 14, 14, 50, 50); Line(col, 9 * s, 50, 14, 14, 50); break;
            case "plus": Line(col, 9 * s, 32, 12, 32, 52); Line(col, 9 * s, 12, 32, 52, 32); break;
            case "minus": Line(col, 9 * s, 12, 32, 52, 32); break;
            case "up": Poly(col, 32, 8, 56, 36, 42, 36, 42, 56, 22, 56, 22, 36, 8, 36); break;
            case "down": Poly(col, 32, 56, 56, 28, 42, 28, 42, 8, 22, 8, 22, 28, 8, 28); break;
            case "back": L(40, 12, 20, 32, 40, 52); break;
            case "play": Poly(col, 18, 10, 54, 32, 18, 54); break;
            case "pause": Box(14, 10, 13, 44, 5); Box(37, 10, 13, 44, 5); break;
            case "hourglass":
                L(14, 8, 50, 8); L(14, 56, 50, 56);
                Poly(col, 18, 10, 46, 10, 34, 32, 46, 54, 18, 54, 30, 32);
                break;
            case "wifi":
                Arc(32, 48, 34, 222, 318); Arc(32, 48, 22, 222, 318); Arc(32, 48, 10, 222, 318, 6); Dot(32, 49, 5);
                break;
            case "wifiOff":
                Arc(32, 48, 34, 222, 318); Arc(32, 48, 22, 222, 318); Dot(32, 49, 5);
                Line(Pal.Red, 8 * s, 12, 12, 52, 56);
                break;
            case "lock":
                Arc(32, 26, 12, 180, 360); Box(12, 26, 40, 30, 8); Dot(32, 40, 5, hole);
                break;
            case "star":
            {
                var pts = new float[20];
                for (int i = 0; i < 10; i++)
                {
                    float a = -Mathf.Pi / 2 + i * Mathf.Pi / 5, r = i % 2 == 0 ? 27 : 12;
                    pts[i * 2] = 32 + r * Mathf.Cos(a); pts[i * 2 + 1] = 34 + r * Mathf.Sin(a);
                }
                Poly(col, pts);
                break;
            }
            case "heart": Dot(21, 24, 13); Dot(43, 24, 13); Poly(col, 9.5f, 31, 54.5f, 31, 32, 56); break;
            case "gift":
                Box(8, 26, 48, 30, 5); Box(5, 16, 54, 13, 4);
                Box(27, 16, 10, 40, 0, hole);
                Ring(23, 11, 6, 5); Ring(41, 11, 6, 5);
                break;
            case "camera":
                Box(6, 18, 52, 36, 8); Box(22, 10, 20, 12, 4); Dot(32, 36, 12, hole); Dot(32, 36, 6);
                break;
            case "music": L(24, 46, 24, 14, 50, 9, 50, 40); Dot(17, 47, 9); Dot(43, 41, 9); break;
            case "crop": L(18, 6, 18, 46, 58, 46); L(6, 18, 46, 18, 46, 58); break; // two crossing crop brackets
            case "sound":
                Poly(col, 6, 24, 18, 24, 32, 12, 32, 52, 18, 40, 6, 40);
                Arc(34, 32, 12, -45, 45, 6); Arc(34, 32, 22, -45, 45, 6);
                break;
            case "mute":
                Poly(col, 6, 24, 18, 24, 32, 12, 32, 52, 18, 40, 6, 40);
                Line(col, 6 * s, 42, 24, 58, 40); Line(col, 6 * s, 58, 24, 42, 40);
                break;
            case "gear":
                for (int i = 0; i < 8; i++)
                {
                    float a = i * Mathf.Pi / 4;
                    Line(col, 10 * s, 32 + 17 * Mathf.Cos(a), 32 + 17 * Mathf.Sin(a), 32 + 25 * Mathf.Cos(a), 32 + 25 * Mathf.Sin(a));
                }
                Dot(32, 32, 19); Dot(32, 32, 8, hole);
                break;
            case "save":
                Box(8, 8, 48, 48, 8); Box(18, 8, 24, 16, 2, hole); Box(16, 34, 32, 22, 3, hole);
                break;
            case "history": Ring(32, 32, 23); L(32, 18, 32, 33, 42, 40); break;
            case "clock": Ring(32, 34, 21); L(32, 22, 32, 34, 40, 34); L(24, 6, 40, 6); break;
            case "lang": Ring(32, 32, 24, 5); Arc(32, 32, 11, 0, 360, 4); Line(col, 4 * s, 8, 32, 56, 32); Line(col, 4 * s, 32, 8, 32, 56); break;
            case "crown": Poly(col, 6, 50, 10, 18, 22, 34, 32, 12, 42, 34, 54, 18, 58, 50); Dot(10, 16, 5); Dot(32, 10, 5); Dot(54, 16, 5); break;
            case "bot":
                Box(10, 20, 44, 34, 9); L(32, 20, 32, 9); Dot(32, 8, 5);
                Dot(23, 35, 5.5f, hole); Dot(41, 35, 5.5f, hole);
                break;
            case "phone": Box(17, 4, 30, 56, 7); Box(22, 11, 20, 34, 2, hole); Dot(32, 52, 3, hole); break;
            case "steal": case "hand":
                Box(18, 26, 30, 30, 9);
                L(22, 28, 22, 12); L(30, 26, 30, 8); L(38, 26, 38, 10); L(46, 30, 46, 16); L(18, 40, 10, 32);
                break;
            case "kick": case "door":
                L(34, 8, 12, 8, 12, 56, 34, 56); L(28, 32, 54, 32); L(44, 22, 54, 32, 44, 42);
                break;
            case "refresh": Arc(32, 32, 20, 40, 320); Poly(col, 56, 14, 56, 36, 36, 30); break;
            case "trash": Box(14, 20, 36, 38, 6); L(8, 16, 56, 16); L(24, 10, 40, 10);
                Line(hole, 4 * s, 26, 30, 26, 48); Line(hole, 4 * s, 38, 30, 38, 48); break;
            case "users": Dot(22, 20, 10); Box(6, 34, 32, 24, 12); Dot(44, 22, 8); Box(32, 36, 26, 22, 10); break;
            case "warn": Poly(col, 32, 6, 60, 54, 4, 54); Line(hole, 6 * s, 32, 24, 32, 38); Dot(32, 46, 3.5f, hole); break;
            case "info": Dot(32, 32, 26); Line(hole, 7 * s, 32, 30, 32, 46); Dot(32, 19, 4.5f, hole); break;
            case "snow":
                for (int i = 0; i < 3; i++)
                {
                    float a = i * Mathf.Pi / 3;
                    Line(col, 5 * s, 32 - 24 * Mathf.Cos(a), 32 - 24 * Mathf.Sin(a), 32 + 24 * Mathf.Cos(a), 32 + 24 * Mathf.Sin(a));
                }
                break;
            case "flag": L(14, 8, 14, 58); Poly(col, 16, 10, 54, 20, 16, 34); break;
            case "eye": Arc(32, 40, 26, 215, 325, 6); Arc(32, 24, 26, 35, 145, 6); Dot(32, 32, 8); break;
            default: Dot(32, 32, 10); break;
        }
    }
}
