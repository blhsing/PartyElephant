using System;
using Godot;
using PartyElephant.Game.Ui;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// A player's badge in the minigames: the slot marker (shape + slot colour, <see cref="MgNameTag.DrawMarker"/>) carrying the player's tag
/// (<see cref="PlayerTags"/>: a Chinese character from the name or two letters, unique in the game) instead of the seat number. One badge
/// means one player on every screen: name tags over karts and avatars, HUD towers and lists, the Rally track map, the highlight graphics.
/// </summary>
public static class MgBadge
{
    /// <summary>The tag a seat's badge shows (its number when there is no session).</summary>
    public static string Tag(int seat) => PlayerTags.Label(seat);

    /// <summary>The radius a badge is drawn at: <paramref name="r"/>, grown (up to a quarter) when the tag would be under
    /// <paramref name="minText"/> px in this shape (two letters in a triangle or a star need more room than a digit).</summary>
    public static float Radius(int seat, float r, float minText = 12) =>
        Math.Min(r * 1.25f, Math.Max(r, BadgeText.MinRadius(Mg.SlotMarker(seat), Tag(seat), minText)));

    /// <summary>Draws the badge centred on <paramref name="c"/>. <paramref name="fill"/> replaces the slot colour (a dimmed or greyed
    /// badge); <paramref name="whiteText"/> forces white text (dimmed tags).</summary>
    public static void Draw(CanvasItem ci, Vector2 c, float r, int seat, float alpha = 1, Color? fill = null, bool whiteText = false, float minText = 12, Color? ink = null)
    {
        int shape = Mg.SlotMarker(seat);
        r = Radius(seat, r, minText);
        var col = fill ?? Mg.SlotColor(seat);
        var ik = ink ?? Mg.Ink;
        MgNameTag.DrawMarker(ci, shape, c, r, new Color(col, col.A * alpha), new Color(ik, alpha), Mg.SlotTone(seat));
        BadgeText.Draw(ci, Mg.Font, shape, c, r, Tag(seat), whiteText || Mg.SlotTextWhite(seat), col, ik, alpha);
    }

    /// <summary>The dark, desaturated slot colour of the lost part of a dial badge (<see cref="DrawDial"/>).</summary>
    public static Color LostColor(Color slot)
    {
        float l = slot.Luminance;
        return new Color(l, l, l).Lerp(slot, 0.35f).Darkened(0.45f);
    }

    /// <summary>A badge that doubles as a life meter (a folded name tag in badge + name mode): the slot colour covers
    /// <paramref name="lives"/> (0..1) of the shape as a clock wedge from 12 o'clock, clockwise; the rest is the dark
    /// <see cref="LostColor"/>. The ink outline and the tag (white or ink with its outline) are drawn over both parts.
    /// <paramref name="flash"/> (0..1) lightens the colour for a life just lost.</summary>
    public static void DrawDial(CanvasItem ci, Vector2 c, float r, int seat, float lives, float flash = 0, float minText = 12, Color? ink = null)
    {
        int shape = Mg.SlotMarker(seat);
        r = Radius(seat, r, minText);
        var col = Mg.SlotColor(seat);
        var ik = ink ?? Mg.Ink;
        var lit = flash > 0 ? col.Lerp(Colors.White, 0.6f * Mathf.Clamp(flash, 0, 1)) : col;
        var pts = MgNameTag.MarkerPoints(shape, c, r);
        lives = Mathf.Clamp(lives, 0, 1);
        ci.DrawColoredPolygon(pts, lives >= 0.999f ? lit : LostColor(col));
        if (lives > 0.001f && lives < 0.999f)
        {
            // the wedge (a fan well outside the shape), clipped to the shape
            int n = Math.Max(2, (int)Mathf.Ceil(lives * 36));
            var wedge = new Vector2[n + 2];
            wedge[0] = c;
            float a0 = -Mathf.Pi / 2, R = r * 3;
            for (int i = 0; i <= n; i++)
            {
                float a = a0 + Mathf.Tau * lives * i / n;
                wedge[i + 1] = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * R;
            }
            foreach (var part in Geometry2D.IntersectPolygons(pts, wedge))
                if (part.Length >= 3) ci.DrawColoredPolygon(part, lit);
        }
        var closed = new Vector2[pts.Length + 1];
        Array.Copy(pts, closed, pts.Length);
        closed[^1] = pts[0];
        ci.DrawPolyline(closed, ik, Mathf.Max(1.5f, r * 0.16f), true);
        BadgeText.Draw(ci, Mg.Font, shape, c, r, Tag(seat), Mg.SlotTextWhite(seat), col, ik);
    }
}
