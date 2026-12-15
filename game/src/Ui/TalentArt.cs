using System;
using Godot;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game.Ui;

/// <summary>
/// The six kart talents (KartTalents: 0 Sugar Rush, 1 Group Hug, 2 Ice Rink, 3 Tow Hook, 4 Soot Cloud, 5 Switcheroo) as TV graphics, drawn in
/// code on a 64-unit grid like <see cref="Icon"/>: a lightning bolt, a heart, a snowflake, a hook on its rope, a cloud and two swapping arrows,
/// each on a sticker disc in the talent's colour; where the Blender render of the talent's piece exists (<see cref="Icons3D"/>, talent set:
/// the same tl_* models as the kart effects) it replaces the glyph on the disc. Used by the kart pick screen and the kart HUDs (with the recharge ring).
/// Names: <c>mgScenes.pop.talent.N</c> (shared by both kart games); one-line descriptions per game: <c>pick.desc.{rally|pop}.N</c>.
/// </summary>
public static class TalentArt
{
    public const int Count = 6;
    private static readonly Color[] Fills = [Pal.Tangerine, Pal.Pink, Pal.Ice, Pal.Caramel, new("6E6880"), Pal.Grape];

    public static Color ColorOf(int talent) => Fills[Math.Clamp(talent, 0, Count - 1)];
    public static int IndexOf(string? id) => KartTalents.IndexOf(id);
    public static string Name(int talent) => I18n.T("mgScenes.pop.talent." + Math.Clamp(talent, 0, Count - 1));
    /// <summary>The game-specific one-liner (rally or pop; other kart games use Pop's).</summary>
    public static string Description(string game, int talent) => I18n.T($"pick.desc.{(game == "rally" ? "rally" : "pop")}.{Math.Clamp(talent, 0, Count - 1)}");

    /// <summary>The talent's sticker: an ink-rimmed disc in its colour with the white glyph (dimmed while it recharges when <paramref name="dim"/>).</summary>
    public static void Disc(CanvasItem ci, int talent, Vector2 c, float r, float alpha = 1f, bool dim = false)
    {
        var fill = ColorOf(talent);
        if (dim) fill = fill.Lerp(new Color("8C86A0"), 0.6f);
        // the Blender render of the talent's piece (Icons3D talent set) on the disc: ink rim, the colour at 0.9 r, the picture at 1.82 r
        if (Icons3D.Get("talent", KartTalents.Ids[Math.Clamp(talent, 0, Count - 1)]) is { } tex)
        {
            float rim = Math.Max(2f, r * 0.095f);
            ci.DrawCircle(c + new Vector2(0, r * 0.12f), r, new Color(Pal.Ink, 0.3f * alpha), true, -1, true);
            ci.DrawCircle(c, r, new Color(Pal.Ink, alpha), true, -1, true);
            ci.DrawCircle(c, Math.Min(r * 0.9f, r - rim), new Color(fill, alpha), true, -1, true);
            float s = r * 1.82f;
            // recharging: the piece greyed (about 65 % towards grey) and at 65 %
            var mod = dim ? new Color(0.62f, 0.6f, 0.66f, 0.65f * alpha) : new Color(1, 1, 1, alpha);
            ci.DrawTextureRect(tex, new Rect2(c - new Vector2(s, s) / 2, new Vector2(s, s)), false, mod);
            return;
        }
        float ink = Math.Max(2.5f, r * 0.13f);
        ci.DrawCircle(c + new Vector2(0, r * 0.12f), r, new Color(Pal.Ink, 0.3f * alpha), true, -1, true);
        ci.DrawCircle(c, r, new Color(Pal.Ink, alpha), true, -1, true);
        ci.DrawCircle(c, r - ink, new Color(fill, alpha), true, -1, true);
        ci.DrawArc(c, r - ink * 2.1f, Mathf.DegToRad(200), Mathf.DegToRad(285), 16, new Color(1, 1, 1, 0.5f * alpha), ink * 0.9f, true);
        Glyph(ci, talent, c, r * 0.62f, new Color(Pal.Snow, alpha), new Color(Pal.Ink, 0.55f * alpha));
    }

    /// <summary>A recharge ring round a disc: the ready share (0..1) as a gold arc from the top, clockwise, on a dark track.</summary>
    public static void Ring(CanvasItem ci, Vector2 c, float r, float ready, float width, float alpha = 1f)
    {
        ci.DrawArc(c, r, 0, Mathf.Tau, 48, new Color(Pal.Ink, 0.75f * alpha), width + 3, true);
        ready = Mathf.Clamp(ready, 0, 1);
        if (ready > 0.001f) ci.DrawArc(c, r, -Mathf.Pi / 2, -Mathf.Pi / 2 + Mathf.Tau * ready, 48, new Color(ready >= 0.999f ? Pal.Gold : Pal.Ice, alpha), width, true);
    }

    /// <summary>The glyph alone, centred on <paramref name="c"/>, about 2 <paramref name="r"/> across, with a soft drop line in <paramref name="shade"/>.</summary>
    public static void Glyph(CanvasItem ci, int talent, Vector2 c, float r, Color col, Color? shade = null)
    {
        if (shade is { } sh) Draw(ci, talent, c + new Vector2(0, r * 0.07f), r, sh);
        Draw(ci, talent, c, r, col);
    }

    private static void Draw(CanvasItem ci, int talent, Vector2 centre, float r, Color col)
    {
        float s = r / 32f;
        var o = centre - new Vector2(32, 32) * s;
        Vector2 P(float x, float y) => o + new Vector2(x, y) * s;
        void Line(float width, params float[] xy)
        {
            var pts = new Vector2[xy.Length / 2];
            for (int i = 0; i < pts.Length; i++) pts[i] = P(xy[i * 2], xy[i * 2 + 1]);
            ci.DrawPolyline(pts, col, width * s, true);
            foreach (var p in pts) ci.DrawCircle(p, width * s / 2, col, true, -1, true);
        }
        void Poly(params float[] xy)
        {
            var pts = new Vector2[xy.Length / 2];
            for (int i = 0; i < pts.Length; i++) pts[i] = P(xy[i * 2], xy[i * 2 + 1]);
            ci.DrawColoredPolygon(pts, col);
            var closed = new Vector2[pts.Length + 1];
            pts.CopyTo(closed, 0); closed[^1] = pts[0];
            ci.DrawPolyline(closed, col, 2f * s, true);
        }
        void Dot(float x, float y, float rr) => ci.DrawCircle(P(x, y), rr * s, col, true, -1, true);
        switch (Math.Clamp(talent, 0, Count - 1))
        {
            case KartTalents.SugarRush:      // a lightning bolt
                Poly(38, 2, 12, 36, 29, 36, 22, 62, 52, 24, 35, 24, 44, 2);
                break;
            case KartTalents.GroupHug:       // a heart
                Dot(21, 24, 13); Dot(43, 24, 13); Poly(9.5f, 30, 54.5f, 30, 32, 56);
                break;
            case KartTalents.IceRink:        // a snowflake
                for (int i = 0; i < 3; i++)
                {
                    float a = i * Mathf.Pi / 3 + Mathf.Pi / 2;
                    float cx = Mathf.Cos(a), sy = Mathf.Sin(a);
                    Line(6, 32 - 26 * cx, 32 - 26 * sy, 32 + 26 * cx, 32 + 26 * sy);
                    foreach (float e in new[] { -1f, 1f })
                    {
                        var u = new Vector2(cx, sy) * e;
                        var b = new Vector2(32, 32) + u * 15;
                        var d1 = u.Rotated(0.85f) * 10; var d2 = u.Rotated(-0.85f) * 10;
                        Line(4.5f, b.X + d1.X, b.Y + d1.Y, b.X, b.Y, b.X + d2.X, b.Y + d2.Y);
                    }
                }
                break;
            case KartTalents.TowHook:        // a hook on a rope
                ci.DrawArc(P(38, 9), 5.5f * s, 0, Mathf.Tau, 20, col, 4.5f * s, true);
                Line(6.5f, 38, 15, 38, 38);
                ci.DrawArc(P(27, 38), 11 * s, 0, Mathf.Pi, 20, col, 6.5f * s, true);
                Line(6.5f, 16, 38, 16, 31);
                Poly(10, 33, 16, 22, 22, 33);
                break;
            case KartTalents.SootCloud:      // a cloud with three puffs of soot under it
                Dot(21, 32, 12); Dot(35, 25, 15); Dot(47, 34, 10);
                ci.DrawRect(new Rect2(P(14, 33), new Vector2(36, 11) * s), col);
                Dot(14, 38, 6); Dot(50, 38, 6);
                Dot(20, 54, 4); Dot(32, 57, 4.5f); Dot(44, 54, 4);
                break;
            case KartTalents.Switcheroo:     // two arrows swapping
                Line(6.5f, 10, 21, 46, 21); Poly(42, 10, 57, 21, 42, 32);
                Line(6.5f, 54, 43, 18, 43); Poly(22, 32, 7, 43, 22, 54);
                break;
        }
    }
}
