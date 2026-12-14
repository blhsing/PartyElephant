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
}
