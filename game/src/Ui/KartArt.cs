using System;
using Godot;

namespace PartyElephant.Game.Ui;

/// <summary>
/// A side-view kart drawn in code in one of the 36 kart paints (KartPaints: the slot palette of docs/DESIGN.md §6): the body in the paint colour,
/// light tones dotted and deep tones striped like the slot patterns (and like the 3D karts' <c>pattern</c> parameter), ink outline, glass, two
/// wheels. Faces right. Used by the kart pick screen.
/// </summary>
public static class KartArt
{
    // body outline on a 100 x 52 grid (the wheels hang below to y 50)
    private static readonly float[] BodyXy = [6, 31, 11, 21, 36, 18, 47, 7, 69, 7, 77, 18, 91, 21, 97, 30, 94, 39, 6, 39];
    private static readonly float[] GlassXy = [51, 10, 66, 10, 72, 18, 46, 18];

    /// <summary>Draws the kart into <paramref name="rect"/> (kept at its 100:52 aspect, centred). <paramref name="bounce"/> lifts the body a little.</summary>
    public static void Draw(CanvasItem ci, Rect2 rect, int paint, float alpha = 1f, float bounce = 0f)
    {
        float s = Math.Min(rect.Size.X / 100f, rect.Size.Y / 52f);
        var o = rect.Position + (rect.Size - new Vector2(100, 52) * s) / 2;
        Vector2 P(float x, float y) => o + new Vector2(x, y) * s;
        Vector2[] Pts(float[] xy, float dy = 0)
        {
            var p = new Vector2[xy.Length / 2];
            for (int i = 0; i < p.Length; i++) p[i] = P(xy[i * 2], xy[i * 2 + 1] + dy);
            return p;
        }
        var col = Pal.Slot(paint);
        int tone = Pal.Tone(paint);
        var ink = new Color(Pal.Ink, alpha);
        float lift = -bounce * 2.5f;

        // shadow
        var sh = new Vector2[16];
        for (int i = 0; i < sh.Length; i++) { float a = i * Mathf.Tau / sh.Length; sh[i] = P(51 + Mathf.Cos(a) * 46, 49 + Mathf.Sin(a) * 4); }
        ci.DrawColoredPolygon(sh, new Color(Pal.Ink, 0.25f * alpha));

        // wheels
        foreach (float wx in new[] { 24f, 78f })
        {
            ci.DrawCircle(P(wx, 40), 10.5f * s, ink, true, -1, true);
            ci.DrawCircle(P(wx, 40), 4.2f * s, new Color(Pal.Silver, alpha), true, -1, true);
        }

        // body
        var body = Pts(BodyXy, lift);
        var closed = new Vector2[body.Length + 1];
        body.CopyTo(closed, 0); closed[^1] = body[0];
        ci.DrawPolyline(closed, ink, 6f * s, true);
        ci.DrawColoredPolygon(body, new Color(col, alpha));
        if (tone == 2)
        {
            // deep tones: two racing stripes in the lighter second colour
            var c2 = new Color(col.Lightened(0.35f), alpha);
            ci.DrawColoredPolygon([P(9, 27 + lift), P(95, 27 + lift), P(96, 31 + lift), P(8, 31 + lift)], c2);
            ci.DrawColoredPolygon([P(30, 19 + lift), P(38, 19 + lift), P(30, 39 + lift), P(22, 39 + lift)], c2);
            ci.DrawColoredPolygon([P(42, 18 + lift), P(48, 18 + lift), P(40, 39 + lift), P(34, 39 + lift)], c2);
        }
        else if (tone == 1)
        {
            // light tones: white polka dots
            var dot = new Color(1, 1, 1, 0.85f * alpha);
            foreach (var (x, y) in new[] { (15f, 28f), (27f, 24f), (39f, 30f), (55f, 24f), (66f, 31f), (84f, 27f), (26f, 34f), (76f, 34f), (49f, 34f), (88f, 34f) })
                ci.DrawCircle(P(x, y + lift), 2.6f * s, dot, true, -1, true);
        }
        // glass and a gloss line
        ci.DrawColoredPolygon(Pts(GlassXy, lift), new Color(new Color("CFEFFF"), alpha));
        ci.DrawPolyline([P(52, 12 + lift), P(60, 12 + lift)], new Color(1, 1, 1, 0.8f * alpha), 2.2f * s, true);
        ci.DrawPolyline([P(14, 22 + lift), P(34, 20 + lift)], new Color(1, 1, 1, 0.55f * alpha), 2.6f * s, true);
        // headlight
        ci.DrawCircle(P(92, 27 + lift), 2.8f * s, new Color(Pal.Gold, alpha), true, -1, true);
    }
}
