using System.Globalization;
using System.Text;

namespace PartyElephant.Core;

/// <summary>
/// The player tags inside every player badge (slot marker) on the TV and the phones: short tags that tell players apart. A name's
/// candidates, best first:
/// <list type="number">
/// <item><b>Single-glyph tags</b>: its Chinese characters, other wide characters (<see cref="NameRules.IsWide"/>: kana, Hangul, full-width
/// symbols) and emoji, each a whole grapheme cluster (ZWJ sequences 👨‍🍳, skin tones, variation selectors, keycaps, flags 🇹🇼), the last in
/// the name first (小明 → 明 then 小: the given name tells people apart, a surname or 小 does not; 小明🐘 → 🐘, 明, 小; Ben🐘 → 🐘). A name with
/// any of these offers nothing else.</item>
/// <item><b>Two characters from its words</b>: a word is a run of letters (any script) or digits; the name is decomposed first (NFKD, so
/// full-width and accented letters count as their plain letter: José → JO, Zoë → ZO then ZE), combining marks are dropped, ß æ ø ł đ œ þ fold
/// to SS AE O L D OE TH (Øyvind → OY), and words also break where a capital follows a lowercase letter (MotorMo → MM, McQueen → MQ; a run of
/// capitals stays one word: ABC → AB, DJ Kat → DK) and between letters and digits (Bot 12 → B1, R2D2 → R2, Agent47 → A4). Pairs: the
/// initials of the first two words, then the first character with each later one, then the other pairs in order; upper-cased (Иван → ИВ).
/// A name of one letter or digit offers that one.</item>
/// <item><b>Printable symbols and punctuation</b>, only when there is nothing from 1 and 2, the same pairs ("!?" → !?, "..." → .., "?" → ?);
/// only symbols the TV fonts draw (<see cref="DrawableSymbol"/>).</item>
/// <item>The <b>seat number</b> when the name has nothing printable (control, format, whitespace, unassigned, private use, lone marks), or when
/// every candidate is taken; the next free number on a clash.</item>
/// </list>
/// Every tag in a field is unique (emoji compared without skin tones and variation selectors: 👍🏻 and 👍🏿 are the same tag, each player
/// shows their own); names with the fewest candidates choose first. web/play/js/maptags.js is the phone's port: change both, and keep the
/// golden cases in web/test/maptags-vectors.json passing on both sides (MapTagsTests, web/test/maptags-test.mjs).
/// </summary>
public static class MapTags
{
    public static bool IsCjk(char c) => c is >= '\u3400' and <= '\u9FFF' or >= '\uF900' and <= '\uFAFF';

    /// <summary>Tags for <paramref name="names"/> (index = the same driver); <paramref name="seats"/> gives each driver's 1-based fallback number.</summary>
    public static string[] Build(IReadOnlyList<string> names, IReadOnlyList<int>? seats = null)
    {
        var tags = new string[names.Count];
        var used = new HashSet<string>(StringComparer.Ordinal);
        // names with fewer options choose first so a short name is not starved by a long one
        var cands = names.Select(n => Candidates(n ?? "").ToList()).ToArray();
        foreach (int i in Enumerable.Range(0, names.Count).OrderBy(i => cands[i].Count).ThenBy(i => i))
        {
            string? t = cands[i].FirstOrDefault(c => !used.Contains(Key(c)));
            if (t is null)
            {
                int n = seats is not null && i < seats.Count ? seats[i] : i + 1;
                t = n.ToString();
                while (used.Contains(t)) t = (++n).ToString();
            }
            used.Add(Key(t));
            tags[i] = t;
        }
        return tags;
    }

    /// <summary>
    /// The one tag source of a game: every registered player of the session view (<paramref name="players"/>, any order), each on the
    /// seat the TV and the phones use (PlayerView.Slot, else the position in join order), built over the whole field in seat order with
    /// seat + 1 as the fallback number. Seat (0-based) → tag. The phone's port (web/play/js/maptags.js tagsForPlayers) must give the same.
    /// </summary>
    public static Dictionary<int, string> ForPlayers(IEnumerable<PlayerView> players) =>
        ForSeats(players.OrderBy(p => p.JoinSeq).Select((p, i) => (p.Slot >= 0 ? p.Slot : i, p.Name)));

    /// <summary>Seat (0-based) and name of every driver → tag per seat (built in seat order, seat + 1 as the fallback number).</summary>
    public static Dictionary<int, string> ForSeats(IEnumerable<(int Seat, string Name)> field)
    {
        var f = field.GroupBy(x => x.Seat).Select(g => g.First()).OrderBy(x => x.Seat).ToArray();
        var t = Build(f.Select(x => x.Name ?? "").ToArray(), f.Select(x => x.Seat + 1).ToArray());
        var d = new Dictionary<int, string>();
        for (int i = 0; i < f.Length; i++) d[f[i].Seat] = t[i];
        return d;
    }

    /// <summary>What uniqueness compares: the tag without skin-tone modifiers (U+1F3FB..1F3FF) and variation selectors (FE0E, FE0F).</summary>
    public static string Key(string tag)
    {
        var sb = new StringBuilder(tag.Length);
        foreach (var r in tag.EnumerateRunes())
            if (r.Value is not (>= 0x1F3FB and <= 0x1F3FF or 0xFE0E or 0xFE0F)) sb.Append(r.ToString());
        return sb.ToString();
    }

    /// <summary>A grapheme cluster that is one glyph: it holds a wide character or emoji (<see cref="NameRules.IsWide"/>, after NFKC so
    /// full-width letters and digits stay letters), an emoji presentation selector (©️) or a keycap (1️⃣).</summary>
    public static bool IsGlyph(string cluster)
    {
        foreach (var r in cluster.EnumerateRunes()) if (r.Value is 0xFE0F or 0x20E3) return true;
        foreach (var r in Norm(cluster, NormalizationForm.FormKC).EnumerateRunes()) if (NameRules.IsWide(r.Value)) return true;
        return false;
    }

    /// <summary>A tag drawn as an emoji (in its own colours, no outline) rather than as text (a Chinese character, kana, letters).</summary>
    public static bool IsEmoji(string tag)
    {
        foreach (var r in tag.EnumerateRunes())
            if (r.Value is 0xFE0F or 0x20E3 or 0x200D or >= 0x2600 and <= 0x27BF or >= 0x1F000 and <= 0x1FAFF) return true;
        return false;
    }

    /// <summary>A punctuation mark or symbol the TV fonts draw (<see cref="SymbolTable"/>); any other symbol is skipped as a candidate.</summary>
    public static bool DrawableSymbol(int cp)
    {
        int lo = 0, hi = Symbols.Length - 1;
        while (lo <= hi)
        {
            int m = (lo + hi) / 2;
            if (cp < Symbols[m].Lo) hi = m - 1; else if (cp > Symbols[m].Hi) lo = m + 1; else return true;
        }
        return false;
    }

    /// <summary>The code points (hex ranges) of the symbols both TV fonts carry: Fredoka and jf-openhuninn have exactly the same ones
    /// (the game's --tag-glyph-check prints this list). maptags.js SYMBOL_TABLE is the same string: change both.</summary>
    public const string SymbolTable =
        "21-2f 3a-40 5b-60 7b-7e a1-a9 ab-ac ae-b4 b6-b9 bb-bf d7 f7 2d8-2dd 5be 5f3-5f4 e3f 2010 2012-2015 " +
        "2018-201a 201c-201e 2020-2022 2025-2027 2030 2032-2033 2035 2039-203c 2044 2047-2049 2070 2074-207a " +
        "2080-2089 20a1 20a3-20a4 20a6-20a7 20a9-20ad 20b1-20b2 20b4-20b5 20b9-20ba 20bc-20bd 20bf 2103 2109 " +
        "2116 2121-2122 212e 2153-2154 215b-215e 2160-216b 2170-2179 2190-2199 21d2 21d4 2200 2202-2203 " +
        "2205-2208 220b 220f 2211-2212 2215 2219-221a 221d-2220 2223 2225 2227-222c 222e 2234-2235 223d 2248 " +
        "2252 2260-2261 2264-2267 226a-226b 2282-2283 2286-2287 2295 2299 22a5 22bf 22ee-22ef 2303 2312 " +
        "2460-2487 249c-24ea 2500-2503 250c 250f-2510 2513-2514 2517-2518 251b-251d 2520 2523-2525 2528 " +
        "252b-252c 252f-2530 2533-2534 2537-2538 253b-253c 253f 2542 254b 2550-2551 2554 2557 255a 255d-255e " +
        "2560-2561 2563 2566 2569-256a 256c-2574 2581-258f 2594-2595 25a0-25a1 25b2-25b3 25bc-25bd 25c6-25c7 " +
        "25ca-25cc 25ce-25cf 25e2-25e5 25ef";

    private static readonly (int Lo, int Hi)[] Symbols = SymbolTable.Split(' ').Select(r =>
    {
        var p = r.Split('-');
        int lo = Convert.ToInt32(p[0], 16);
        return (lo, p.Length > 1 ? Convert.ToInt32(p[1], 16) : lo);
    }).ToArray();

    /// <summary>Letters that do not decompose under NFKD, folded to plain ones (maptags.js FOLD: change both).</summary>
    private static readonly Dictionary<int, string> Fold = new()
    {
        ['ß'] = "ss", ['ẞ'] = "SS", ['æ'] = "ae", ['Æ'] = "AE", ['ø'] = "o", ['Ø'] = "O", ['ł'] = "l", ['Ł'] = "L",
        ['đ'] = "d", ['Đ'] = "D", ['œ'] = "oe", ['Œ'] = "OE", ['þ'] = "th", ['Þ'] = "TH",
    };

    /// <summary>Normalizes; an ill-formed string (a lone surrogate) is used as it is, like JavaScript normalize().</summary>
    private static string Norm(string s, NormalizationForm form) { try { return s.Normalize(form); } catch (ArgumentException) { return s; } }

    private static bool IsMark(Rune r) => Rune.GetUnicodeCategory(r) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark
        or UnicodeCategory.EnclosingMark;

    /// <summary>The name's characters for words and symbols: decomposed (NFKD), combining marks dropped, the non-decomposing letters folded.</summary>
    public static List<Rune> Plain(string name)
    {
        var o = new List<Rune>();
        foreach (var r in Norm(name, NormalizationForm.FormKD).EnumerateRunes())
        {
            if (IsMark(r)) continue;
            if (Fold.TryGetValue(r.Value, out var f)) o.AddRange(f.EnumerateRunes()); else o.Add(r);
        }
        return o;
    }

    /// <summary>The words of a name (upper-cased): runs of letters or digits, broken by anything else, by a capital after a lowercase
    /// letter (camelCase) and between letters and digits.</summary>
    public static List<string> Words(string name)
    {
        var words = new List<string>();
        var w = new StringBuilder();
        Rune prev = default;
        bool inWord = false;
        foreach (var r in Plain(name))
        {
            if (!Rune.IsLetterOrDigit(r)) { if (inWord) words.Add(w.ToString()); w.Clear(); inWord = false; continue; }
            if (inWord && ((Rune.IsLower(prev) && Rune.IsUpper(r)) || Rune.IsDigit(prev) != Rune.IsDigit(r))) { words.Add(w.ToString()); w.Clear(); }
            w.Append(Rune.ToUpperInvariant(r).ToString());
            prev = r; inWord = true;
        }
        if (inWord) words.Add(w.ToString());
        return words;
    }

    /// <summary>Printable: not a control, format, separator, whitespace, unassigned, private-use or surrogate code point, nor a mark.</summary>
    private static bool Printable(Rune r) => Rune.GetUnicodeCategory(r) is not (UnicodeCategory.Control or UnicodeCategory.Format
        or UnicodeCategory.OtherNotAssigned or UnicodeCategory.PrivateUse or UnicodeCategory.Surrogate or UnicodeCategory.SpaceSeparator
        or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator) && !IsMark(r) && !Rune.IsWhiteSpace(r);

    /// <summary>The pairs of a character list: the first with each later one, then the other pairs in order (one character: itself).</summary>
    private static IEnumerable<string> Pairs(IReadOnlyList<string> all, HashSet<string> seen)
    {
        if (all.Count == 1) { if (seen.Add(all[0])) yield return all[0]; yield break; }
        for (int j = 1; j < all.Count; j++)
            if (seen.Add(all[0] + all[j])) yield return all[0] + all[j];
        for (int a = 1; a < all.Count; a++)
            for (int b = a + 1; b < all.Count; b++)
                if (seen.Add(all[a] + all[b])) yield return all[a] + all[b];
    }

    /// <summary>The tags a name could have, best first (see the class summary).</summary>
    public static IEnumerable<string> Candidates(string name)
    {
        // 1. single glyphs: Chinese, wide characters, emoji clusters; the last first, one per key
        var glyphs = new List<string>();
        var e = StringInfo.GetTextElementEnumerator(name);
        while (e.MoveNext()) { var c = (string)e.Current; if (IsGlyph(c)) glyphs.Add(c); }
        if (glyphs.Count > 0)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            for (int i = glyphs.Count - 1; i >= 0; i--) if (keys.Add(Key(glyphs[i]))) yield return glyphs[i];
            yield break;
        }
        // 2. two characters from the words
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var words = Words(name);
        if (words.Count > 0)
        {
            static string First(string w) => Rune.GetRuneAt(w, 0).ToString();
            if (words.Count > 1 && seen.Add(First(words[0]) + First(words[1]))) yield return First(words[0]) + First(words[1]);
            var all = string.Concat(words).EnumerateRunes().Select(r => r.ToString()).ToList();
            foreach (var p in Pairs(all, seen)) yield return p;
            yield break;
        }
        // 3. printable symbols the TV draws
        var syms = Plain(name).Where(r => Printable(r) && DrawableSymbol(r.Value)).Select(r => r.ToString()).ToList();
        if (syms.Count > 0) foreach (var p in Pairs(syms, seen)) yield return p;
    }
}
