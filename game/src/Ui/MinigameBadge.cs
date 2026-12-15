using System;
using Godot;

namespace PartyElephant.Game.Ui;

/// <summary>
/// Round minigame badge (docs/DESIGN.md §5), drawn in code: Sizzle Cube = steak die on a pan, Glide Academy = paper
/// glider on sky, Trapdoor Twirl = ring floor with a missing wedge, Bumper Bash = two bumper balls and a star; the kart games
/// (Jingle Rally, Jingle Pop) show their Blender-rendered medallion (<see cref="Icons3D"/>, badge set).
/// </summary>
public partial class MinigameBadge : Control
{
    private readonly string _id;

    public MinigameBadge(string id, float size = 120)
    {
        _id = id;
        CustomMinimumSize = new Vector2(size, size);
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;     // the 3D icons (Icons3D) are drawn well below their 512 px
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
    }

    public MinigameBadge() : this("sizzle") { }

    public override void _Draw()
    {
        float r = Math.Min(Size.X, Size.Y) / 2;
        var c = Size / 2;
        // the kart games: the Blender medallion (Icons3D badge set) with the same drop shadow
        if (_id is "rally" or "pop" && Icons3D.Get("badge", _id) is { } medal)
        {
            DrawCircle(c + new Vector2(0, r * 0.06f), r * 0.98f, new Color(new Color("291A40"), 0.25f), true, -1, true);
            DrawTextureRect(medal, new Rect2(c - new Vector2(r, r), new Vector2(2 * r, 2 * r)), false);
            return;
        }
        float u = r / 64f;
        Vector2 P(float x, float y) => c + new Vector2(x, y) * u;
        var bg = Widgets.MinigameColor(_id);
        float ink = Math.Max(3, 5 * u);
        DrawCircle(c + new Vector2(0, 5 * u), r, new Color(Pal.Ink, 0.3f), true, -1, true);
        DrawCircle(c, r, Pal.Snow, true, -1, true);
        DrawCircle(c, r - 4 * u, Pal.Ink, true, -1, true);
        DrawCircle(c, r - 4 * u - ink, bg, true, -1, true);
        DrawCircle(c + new Vector2(0, 10 * u), r - 4 * u - ink - 9 * u, bg.Lighter(0.18f), true, -1, true);
        void Poly(Color col, params float[] xy)
        {
            var pts = new Vector2[xy.Length / 2];
            for (int i = 0; i < pts.Length; i++) pts[i] = P(xy[i * 2], xy[i * 2 + 1]);
            var closed = new Vector2[pts.Length + 1];
            pts.CopyTo(closed, 0);
            closed[^1] = pts[0];
            DrawPolyline(closed, Pal.Ink, ink * 1.6f, true);
            foreach (var p in pts) DrawCircle(p, ink * 0.8f, Pal.Ink, true, -1, true);
            DrawColoredPolygon(pts, col);
        }
        void Ball(float x, float y, float rad, Color col)
        {
            DrawCircle(P(x, y), rad * u + ink * 0.8f, Pal.Ink, true, -1, true);
            DrawCircle(P(x, y), rad * u, col, true, -1, true);
            DrawCircle(P(x - rad * 0.35f, y - rad * 0.38f), rad * 0.2f * u, new Color(1, 1, 1, 0.85f), true, -1, true);
        }
        switch (_id)
        {
            case "sizzle":
                // pan
                DrawLine(P(18, 20), P(46, 34), Pal.Ink, 13 * u, true);
                DrawLine(P(18, 20), P(44, 33), new Color("8E86A0"), 6 * u, true);
                Poly(new Color("5A4F78"), -40, 14, 22, 14, 14, 32, -32, 32);
                Poly(new Color("7A6F99"), -36, 10, 18, 10, 22, 14, -40, 14);
                // steak cube
                Poly(new Color("C96A4A"), -24, -18, 2, -18, 2, 8, -24, 8);
                Poly(new Color("E89373"), -24, -18, -12, -30, 14, -30, 2, -18);
                Poly(new Color("A84F35"), 2, -18, 14, -30, 14, -4, 2, 8);
                DrawLine(P(-19, -10), P(-3, -10), new Color("6E2F1E"), 3 * u, true);
                DrawLine(P(-19, -2), P(-3, -2), new Color("6E2F1E"), 3 * u, true);
                // steam
                DrawArc(P(-34, -30), 7 * u, 1.2f, 4.2f, 10, Pal.Snow, 4 * u, true);
                DrawArc(P(26, -40), 6 * u, -1.6f, 1.4f, 10, Pal.Snow, 4 * u, true);
                break;
            case "glide":
                DrawCircle(P(-26, 24), 12 * u, new Color(1, 1, 1, 0.9f), true, -1, true);
                DrawCircle(P(-12, 28), 9 * u, new Color(1, 1, 1, 0.9f), true, -1, true);
                DrawCircle(P(30, -26), 8 * u, new Color(1, 1, 1, 0.8f), true, -1, true);
                Poly(Pal.Snow, -40, 6, 40, -26, 4, 30, -6, 10);
                Poly(new Color("D9E6F7"), -6, 10, 40, -26, 4, 30);
                Poly(Pal.Red, -40, 6, -6, 10, -14, 0);
                break;
            case "trapdoor":
            {
                for (int i = 0; i < 8; i++)
                {
                    if (i == 1) continue;
                    float a0 = i * Mathf.Tau / 8 + 0.06f, a1 = (i + 1) * Mathf.Tau / 8 - 0.06f;
                    var pts = new float[16];
                    for (int k = 0; k < 4; k++)
                    {
                        float a = Mathf.Lerp(a0, a1, k / 3f);
                        pts[k * 2] = Mathf.Cos(a) * 42; pts[k * 2 + 1] = Mathf.Sin(a) * 30 + 6;
                        pts[14 - k * 2] = Mathf.Cos(a) * 20; pts[15 - k * 2] = Mathf.Sin(a) * 14 + 6;
                    }
                    Poly(i % 2 == 0 ? new Color("F0C891") : new Color("D9A96A"), pts);
                }
                Poly(Pal.Pine, -12, 4, 0, -36, 12, 4);
                Poly(Pal.Pine.Lighter(0.15f), -9, -8, 0, -40, 9, -8);
                Ball(0, -42, 5, Pal.Gold);
                Poly(Pal.Red, 22, -22, 44, -14, 30, -2);
                break;
            }
            case "rally":
                // a kart: body, cabin, two wheels, a checkered flag
                Poly(Pal.Red, -38, 8, 30, 8, 38, 20, -38, 20);
                Poly(Pal.Red.Lighter(0.2f), -22, -8, 12, -8, 24, 8, -30, 8);
                Poly(Pal.Ice, -14, -4, 8, -4, 16, 6, -20, 6);
                Ball(-22, 24, 11, new Color("3A2348"));
                Ball(22, 24, 11, new Color("3A2348"));
                DrawLine(P(30, -34), P(30, -6), Pal.Ink, 4 * u, true);
                Poly(Pal.Snow, 30, -36, 46, -30, 30, -22);
                Poly(Pal.Ink, 38, -33, 46, -30, 38, -27);
                break;
            default:
                Ball(-17, 6, 24, Pal.Red);
                Ball(22, -4, 20, Pal.Ice);
                {
                    var pts = new float[20];
                    for (int i = 0; i < 10; i++)
                    {
                        float a = -Mathf.Pi / 2 + i * Mathf.Pi / 5, rr = i % 2 == 0 ? 17 : 8;
                        pts[i * 2] = 4 + rr * Mathf.Cos(a); pts[i * 2 + 1] = -30 + rr * Mathf.Sin(a);
                    }
                    Poly(Pal.Snow, pts);
                }
                break;
        }
    }
}
