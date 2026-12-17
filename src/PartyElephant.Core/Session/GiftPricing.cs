using System.Globalization;

namespace PartyElephant.Core;

/// <summary>Where a gift's AI price estimate is (docs/GIFT_PRICE_PLAN.md).</summary>
public enum PriceStatus
{
    /// <summary>No lookup (pricing off, or not queued).</summary>
    None,
    /// <summary>Queued or running: the TV frame and the phone tile show a "pricing…" shimmer.</summary>
    Pending,
    /// <summary>Done: <see cref="GiftState.Price"/> holds the estimate, or is null when nothing was recognised (no tag).</summary>
    Ready,
    /// <summary>The lookup failed (timeout, error): the shimmer fades and nothing is shown.</summary>
    Failed,
}

/// <summary>One product of a gift, priced per unit in whole NT$ exactly as the model returned it.</summary>
public sealed record PriceItem(string NameZh, string NameEn, int Quantity, int Low, int High);

/// <summary>
/// A gift's price estimate: the kept items, the exact totals (Σ quantity × low .. Σ quantity × high) and the number of
/// items the model listed but that were dropped by the post-check (shown as "≥" and "+N not priced").
/// </summary>
public sealed record GiftPrice(IReadOnlyList<PriceItem> Items, int TotalLow, int TotalHigh, int Unpriced, string? Model = null);

/// <summary>One raw entry of the model's answer (before the post-check).</summary>
public sealed record PriceCandidate(string? NameZh, string? NameEn, int Quantity, int LowTwd, int HighTwd, double Confidence);

/// <summary>The post-check, the totals and the wording of gift price estimates (shared by the server, the TV and the tests;
/// web/play/js/price.js mirrors the formatting).</summary>
public static class GiftPricing
{
    public const double MinConfidence = 0.5;
    public const int MinTwd = 10;
    public const int MaxTwd = 30000;
    public const int MaxItems = 12;

    /// <summary>
    /// Post-check of plan §2.5: drops items with confidence &lt; 0.5, low &lt; NT$10, high &gt; NT$30 000 or high &lt; low
    /// (counted in <see cref="GiftPrice.Unpriced"/>), keeps the figures exactly, sums the totals. Null when no item is
    /// kept (nothing recognised: no tag).
    /// </summary>
    public static GiftPrice? Build(IEnumerable<PriceCandidate>? candidates, string? model = null)
    {
        var kept = new List<PriceItem>();
        int dropped = 0;
        foreach (var c in candidates ?? [])
        {
            if (c is null) continue;
            var zh = Clean(c.NameZh, 16);
            var en = Clean(c.NameEn, 32);
            bool ok = c.Confidence >= MinConfidence && c.LowTwd >= MinTwd && c.HighTwd <= MaxTwd && c.HighTwd >= c.LowTwd
                      && (zh.Length > 0 || en.Length > 0);
            if (!ok || kept.Count >= MaxItems) { dropped++; continue; }
            kept.Add(new PriceItem(zh.Length > 0 ? zh : en, en.Length > 0 ? en : zh, Math.Clamp(c.Quantity, 1, 20), c.LowTwd, c.HighTwd));
        }
        if (kept.Count == 0) return null;
        long lo = kept.Sum(i => (long)i.Quantity * i.Low), hi = kept.Sum(i => (long)i.Quantity * i.High);
        return new GiftPrice(kept, (int)Math.Min(lo, int.MaxValue), (int)Math.Min(hi, int.MaxValue), dropped, model);
    }

    private static string Clean(string? s, int max)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        var t = new string(s.Where(ch => !char.IsControl(ch)).ToArray()).Trim();
        return t.Length > max ? t[..max].Trim() : t;
    }

    /// <summary>Whole NT$ with thousands separators: 1200 → "1,200".</summary>
    public static string Money(int twd) => twd.ToString("#,0", CultureInfo.InvariantCulture);

    /// <summary>"NT$400–600", or "NT$450" when low equals high.</summary>
    public static string Range(int low, int high) =>
        low == high ? "NT$" + Money(low) : $"NT${Money(low)}–{Money(high)}";

    /// <summary>
    /// The total on the tag: "約 NT$400–600" / "≈ NT$400–600"; with unpriced items the low end only, "≥ NT$400".
    /// </summary>
    public static string Total(GiftPrice p, string lang) =>
        p.Unpriced > 0 ? "≥ NT$" + Money(p.TotalLow) : (IsZh(lang) ? "約 " : "≈ ") + Range(p.TotalLow, p.TotalHigh);

    /// <summary>Item count chip: "3 件" / "3 items" (quantities count: 2 tumblers are 2 items); null for one item.</summary>
    public static string? CountChip(GiftPrice p, string lang)
    {
        int n = Count(p);
        return n <= 1 ? null : IsZh(lang) ? $"{n} 件" : $"{n} items";
    }

    /// <summary>Items in the gift: the sum of the quantities of the priced entries.</summary>
    public static int Count(GiftPrice p) => p.Items.Sum(i => i.Quantity);

    /// <summary>One list line: the name in the current language only (docs/DESIGN.md §3: one language at a time),
    /// "×2" for multipacks, the per-unit range.</summary>
    public static (string Name, string Price) Line(PriceItem i, string lang)
    {
        string name = IsZh(lang) ? i.NameZh : i.NameEn;
        if (i.Quantity > 1) name += $" ×{i.Quantity}";
        return (name, Range(i.Low, i.High));
    }

    /// <summary>
    /// The list of the preview / viewer: at most <paramref name="maxLines"/> item lines, then "+N 項 / +N more", then
    /// "+N 項未估價 / +N not priced", then the total line (only when there are several entries or unpriced ones).
    /// </summary>
    public static IReadOnlyList<(string Text, string Price, string Kind)> Lines(GiftPrice p, string lang, int maxLines)
    {
        var lines = new List<(string, string, string)>();
        int shown = p.Items.Count > maxLines ? Math.Max(0, maxLines) : p.Items.Count;
        foreach (var i in p.Items.Take(shown)) { var (n, pr) = Line(i, lang); lines.Add((n, pr, "item")); }
        int more = p.Items.Count - shown;
        if (more > 0) lines.Add((IsZh(lang) ? $"+{more} 項" : $"+{more} more", "", "more"));
        if (p.Unpriced > 0) lines.Add((IsZh(lang) ? $"+{p.Unpriced} 項未估價" : $"+{p.Unpriced} not priced", "", "unpriced"));
        if (p.Items.Count > 1 || p.Unpriced > 0) lines.Add((IsZh(lang) ? "合計" : "Total", Total(p, lang), "total"));
        return lines;
    }

    public static string Note(string lang) => IsZh(lang) ? "AI 估價" : "AI estimate";

    private static bool IsZh(string lang) => !lang.StartsWith("en", StringComparison.OrdinalIgnoreCase);
}
