using System.Globalization;
using System.Text;

namespace PartyElephant.Core;

/// <summary>
/// Player-name rules (PLAN §3): unique ignoring case, surrounding spaces and full-/half-width; length limited by
/// display width (<see cref="Width"/> ≤ <see cref="Budget"/>): up to 4 Chinese/full-width characters, or about
/// 10 typical English letters (~8 in all caps).
/// </summary>
public static class NameRules
{
    /// <summary>Hard safety cap on text elements (the width budget is the real limit).</summary>
    public const int MaxLength = 32;

    /// <summary>Width budget in units (one typical lowercase letter ≈ 0.95).</summary>
    public const double Budget = 10.0;

    /// <summary>Chinese / full-width / emoji text element.</summary>
    public const double WideUnits = 2.5;
    public const double SpaceUnits = 0.5;
    public const double NarrowUnits = 0.5;   // i j l I . , ' ` ! | : ;
    public const double SemiUnits = 0.7;     // f t r 1 - ( ) [ ] /
    public const double NormalUnits = 0.95;  // other lowercase letters, digits, most symbols
    public const double CapitalUnits = 1.15; // other capitals
    public const double BroadUnits = 1.4;    // m w M W

    // Tiers derived from the Latin UI font's advance widths (game/assets/fonts/Fredoka-Variable.ttf, normalized to the
    // mean lowercase advance): i .42 j .48 l .54 I .41 . .41 ' .35; f .72 t .71 r .78 1 .78 - .86; most lowercase
    // 0.9–1.2; capitals 1.1–1.45; m 1.65 w 1.53 M 1.64 W 1.92; CJK (jf open huninn) 1.98; space .51.
    private const string Narrow = "ijlI.,'`!|:;";
    private const string Semi = "ftr1-()[]/";
    private const string Broad = "mwMW";

    /// <summary>Display form: NFC, trimmed, inner whitespace runs collapsed to one space, control chars removed.</summary>
    public static string Clean(string? name)
    {
        if (string.IsNullOrEmpty(name)) return "";
        var sb = new StringBuilder(name.Length);
        bool space = false;
        foreach (var ch in name.Normalize(NormalizationForm.FormC))
        {
            var cat = char.GetUnicodeCategory(ch);
            if (cat is UnicodeCategory.Control or UnicodeCategory.Format) continue;
            if (char.IsWhiteSpace(ch)) { space = true; continue; }
            if (space && sb.Length > 0) sb.Append(' ');
            space = false;
            sb.Append(ch);
        }
        var s = sb.ToString();
        var e = StringInfo.GetTextElementEnumerator(s);
        int count = 0, cut = s.Length;
        while (e.MoveNext()) { if (++count > MaxLength) { cut = e.ElementIndex; break; } }
        return s[..cut].TrimEnd();
    }

    /// <summary>Deterministic display width of the cleaned name, in units (see the constants).</summary>
    public static double Width(string? name)
    {
        var s = Clean(name);
        double w = 0;
        var e = StringInfo.GetTextElementEnumerator(s);
        while (e.MoveNext()) w += ElementWidth((string)e.Current);
        return Math.Round(w, 2);
    }

    public static bool FitsBudget(string? name) => Width(name) <= Budget + 1e-9;

    private static double ElementWidth(string element)
    {
        foreach (var r in element.EnumerateRunes()) if (IsWide(r.Value)) return WideUnits;
        var first = element.EnumerateRunes().First();
        if (Rune.IsWhiteSpace(first)) return SpaceUnits;
        // Accented Latin letters count as their base letter.
        char c = first.IsBmp ? first.ToString().Normalize(NormalizationForm.FormD)[0] : '\0';
        if (Narrow.Contains(c)) return NarrowUnits;
        if (Semi.Contains(c)) return SemiUnits;
        if (Broad.Contains(c)) return BroadUnits;
        if (Rune.IsUpper(first)) return CapitalUnits;
        return NormalUnits;
    }

    /// <summary>East-Asian Wide / Fullwidth characters and emoji.</summary>
    private static bool IsWide(int cp) =>
        cp is >= 0x1100 and <= 0x115F            // Hangul Jamo
        or >= 0x2600 and <= 0x27BF                // misc symbols, dingbats (emoji)
        or >= 0x2E80 and <= 0x303E                // CJK radicals, punctuation
        or >= 0x3041 and <= 0x33FF                // kana, bopomofo, CJK compatibility
        or >= 0x3400 and <= 0x4DBF                // CJK ext A
        or >= 0x4E00 and <= 0x9FFF                // CJK unified
        or >= 0xA000 and <= 0xA4CF                // Yi
        or >= 0xAC00 and <= 0xD7A3                // Hangul syllables
        or >= 0xF900 and <= 0xFAFF                // CJK compatibility ideographs
        or >= 0xFE30 and <= 0xFE4F                // CJK compatibility forms
        or >= 0xFF00 and <= 0xFF60                // fullwidth forms
        or >= 0xFFE0 and <= 0xFFE6
        or >= 0x1F000 and <= 0x1FAFF              // emoji, pictographs
        or >= 0x20000 and <= 0x3FFFD;             // CJK ext B+

    /// <summary>Comparison key: NFKC (folds full-width to half-width), trimmed, case-folded.</summary>
    public static string Key(string? name) =>
        Clean(name).Normalize(NormalizationForm.FormKC).Trim().ToUpperInvariant().ToLowerInvariant();

    public static bool IsValid(string? name) => Clean(name).Length > 0;

    public static bool Same(string? a, string? b) => Key(a) == Key(b);
}
