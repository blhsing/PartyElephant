using System.Globalization;
using System.Text;

namespace PartyElephant.Core;

/// <summary>Player-name rules (PLAN §3): unique ignoring case, surrounding spaces and full-/half-width.</summary>
public static class NameRules
{
    public const int MaxLength = 16;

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

    /// <summary>Comparison key: NFKC (folds full-width to half-width), trimmed, case-folded.</summary>
    public static string Key(string? name) =>
        Clean(name).Normalize(NormalizationForm.FormKC).Trim().ToUpperInvariant().ToLowerInvariant();

    public static bool IsValid(string? name) => Clean(name).Length > 0;

    public static bool Same(string? a, string? b) => Key(a) == Key(b);
}
