using System.Collections.Generic;
using Godot;
using PartyElephant.Core;

namespace PartyElephant.Game.Ui;

/// <summary>
/// The one source of the player tags on the TV (MapTags: a Chinese character from the name, last character first, or two letters): built
/// over every registered player of the latest session view, in seat order, with seat + 1 as the fallback number
/// (<see cref="MapTags.ForPlayers"/>; the phones run the same rule in web/play/js/maptags.js). The tag stands inside the slot marker
/// (shape + colour) wherever a player's badge is drawn, so one badge means one player on every screen and every device.
/// </summary>
public static class PlayerTags
{
    private static SessionView? _src;
    private static Dictionary<int, string> _bySeat = new();
    private static string _key = "";

    /// <summary>A view to use instead of the live one (tools and tests that draw without a server).</summary>
    public static SessionView? Override { get; set; }

    private static void Refresh()
    {
        var s = Override ?? (GameClient.Instance is { } c ? c.Session : null);
        if (ReferenceEquals(s, _src)) return;
        _src = s;
        if (s is null) { _bySeat = new(); _key = ""; return; }
        var sb = new System.Text.StringBuilder();
        foreach (var p in s.Players) sb.Append(p.Id).Append(':').Append(p.Slot).Append(':').Append(p.JoinSeq).Append(':').Append(p.Name).Append('\u0001');
        string key = sb.ToString();
        if (key == _key) return;
        _key = key;
        _bySeat = MapTags.ForPlayers(s.Players);
    }

    /// <summary>The tag of a 0-based seat (slot); null when the seat is not in the session.</summary>
    public static string? OfSeat(int seat)
    {
        Refresh();
        return _bySeat.TryGetValue(seat, out var t) ? t : null;
    }

    /// <summary>What a badge shows: the seat's tag, or the seat number when there is no session (tools, galleries).</summary>
    public static string Label(int seat) => OfSeat(seat) ?? (seat + 1).ToString();
}

/// <summary>
/// The tag text inside a slot marker, laid out per shape (0 circle, 1 triangle, 2 square, 3 diamond, 4 star, 5 heart) so two letters or a
/// Chinese character stay legible in the small shapes: a font size and a centre offset per shape and kind of text (in units of the marker
/// radius), shrunk a little when the text is wide, and an outline (ink round white text, the slot colour round ink text) so letters that
/// reach the shape's ink rim still read. Shared by the lobby markers (<see cref="SlotMarker"/>) and the minigame badges (MgBadge).
/// web/play/js/widgets.js slotMarker uses the same table.
/// </summary>
public static class BadgeText
{
    //                                        circle triangle square diamond star  heart
    private static readonly float[] Cjk    = [1.20f, 0.95f, 1.16f, 1.00f, 1.00f, 1.05f];
    private static readonly float[] Two    = [0.95f, 0.74f, 0.95f, 0.84f, 0.82f, 0.86f];
    private static readonly float[] One    = [1.12f, 0.86f, 1.10f, 0.96f, 0.92f, 0.98f];
    private static readonly float[] Dy     = [0f, 0.22f, 0f, 0f, 0.07f, -0.08f];
    private static readonly float[] MaxW   = [1.66f, 1.16f, 1.60f, 1.30f, 1.40f, 1.44f];

    private static float Factor(int shape, string text)
    {
        shape = Mathf.Clamp(shape, 0, 5);
        if (IsGlyph(text)) return MapTags.IsEmoji(text) ? Cjk[shape] * 1.1f : Cjk[shape];   // emoji ink sits inside a smaller box
        return new System.Globalization.StringInfo(text).LengthInTextElements > 1 ? Two[shape] : One[shape];
    }

    private static bool IsGlyph(string text) => text.Length > 0 && new System.Globalization.StringInfo(text).LengthInTextElements == 1 && MapTags.IsGlyph(text);

    /// <summary>The smallest marker radius that gives <paramref name="text"/> at least <paramref name="minSize"/> px in this shape.</summary>
    public static float MinRadius(int shape, string text, float minSize) => minSize / Factor(shape, text);

    /// <summary>Font size and baseline position of the tag in a marker of radius <paramref name="r"/> centred on <paramref name="c"/>.</summary>
    public static (int Size, Vector2 Baseline) Layout(Font font, int shape, Vector2 c, float r, string text)
    {
        float size = Factor(shape, text) * r;
        float w = font.GetStringSize(text, HorizontalAlignment.Left, -1, Mathf.Max(1, (int)size)).X;
        float max = MaxW[Mathf.Clamp(shape, 0, 5)] * r;
        if (w > max) { size = Mathf.Max(size * max / w, size * 0.82f); w = font.GetStringSize(text, HorizontalAlignment.Left, -1, Mathf.Max(1, (int)size)).X; }
        int fs = Mathf.Max(6, (int)Mathf.Round(size));
        var center = c + new Vector2(0, Dy[Mathf.Clamp(shape, 0, 5)] * r);
        return (fs, new Vector2(center.X - w / 2, center.Y + fs * 0.36f));
    }

    /// <summary>Draws the tag centred in the marker: white text gets an ink outline, ink text an outline in the marker's
    /// <paramref name="fill"/> colour (it parts the letters from the shape's ink rim where they reach it).</summary>
    public static void Draw(CanvasItem ci, Font font, int shape, Vector2 c, float r, string text, bool white, Color fill, Color ink, float alpha = 1, Color? whiteCol = null)
    {
        if (text.Length == 0) return;
        GlyphCheck(font);
        var (fs, at) = Layout(font, shape, c, r, text);
        if (MapTags.IsEmoji(text))
        {
            // an emoji in its own colours: no outline, no tint (a monochrome fallback glyph is drawn in the text colour)
            ci.DrawString(font, at, text, HorizontalAlignment.Left, -1, fs, new Color(1, 1, 1, alpha));
            return;
        }
        int outline = Mathf.Max(2, (int)Mathf.Round(fs * (white ? 0.22f : 0.16f)));
        var oc = white ? new Color(ink, 0.9f * alpha) : new Color(fill, alpha);
        ci.DrawStringOutline(font, at, text, HorizontalAlignment.Left, -1, fs, outline, oc);
        ci.DrawString(font, at, text, HorizontalAlignment.Left, -1, fs, new Color(white ? whiteCol ?? Colors.White : ink, alpha));
    }

    private static bool _checked;
    /// <summary>--tag-glyph-check: prints, per badge font, the punctuation and symbols (U+0021 to U+25FF) it carries in the form of
    /// MapTags.SymbolTable, and whether it carries a few sample glyphs. HasChar does not see the system fallback fonts, which draw emoji
    /// and Hangul on Windows.</summary>
    private static void GlyphCheck(Font font)
    {
        if (_checked || !Args.Has("tag-glyph-check")) return;
        _checked = true;
        foreach (var (name, f) in new[] { ("Mg.Font", font), ("Fonts.Black", Fonts.Black) })
        {
            var ranges = new List<string>();
            int start = -1, n = 0;
            for (int cp = 0x21; cp <= 0x2600; cp++)
            {
                bool ok = cp < 0x2600 && !(cp is >= 0x7F and <= 0xA0) && System.Globalization.CharUnicodeInfo.GetUnicodeCategory(cp) is
                    not (System.Globalization.UnicodeCategory.Control or System.Globalization.UnicodeCategory.Format or
                         System.Globalization.UnicodeCategory.OtherNotAssigned or System.Globalization.UnicodeCategory.SpaceSeparator or
                         System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.SpacingCombiningMark or
                         System.Globalization.UnicodeCategory.EnclosingMark)
                    && !System.Text.Rune.IsLetterOrDigit(new System.Text.Rune(cp)) && f.HasChar(cp);
                if (ok) { n++; if (start < 0) start = cp; continue; }
                if (start >= 0) ranges.Add(start == cp - 1 ? $"{start:x}" : $"{start:x}-{cp - 1:x}");
                start = -1;
            }
            Log.Info("tags", $"glyph check {name}: {n} symbols: {string.Join(" ", ranges)}");
            foreach (var e in new[] { "🐘", "👨‍🍳", "🇹🇼", "👍🏽", "明", "ら", "준", "И", "Ω", "★", "☃" })
                Log.Info("tags", $"glyph check {name}: {e} has={f.HasChar(char.ConvertToUtf32(e, 0))}");
        }
    }
}
