namespace PartyElephant.Core;

/// <summary>
/// The player tags inside every player badge (slot marker) on the TV and the phones: short tags that tell players apart.
/// <list type="bullet">
/// <item>A name with Chinese characters (CJK Extension A, Unified and Compatibility Ideographs) gets one of them, last character first
/// (小明 → 明: the given name tells people apart, a surname or 小 does not), then the earlier ones; Chinese wins over any letters in the name.</item>
/// <item>Otherwise two capital letters from its Latin letters: initials when there are two or more words, else the first letter and a later
/// one, then the other pairs in order. Words: the name is decomposed (NFKD, so full-width and accented letters count as their plain letter:
/// José → JO, Zoë → ZO then ZE, Ève → EV), combining marks are dropped, ß æ ø ł đ œ þ fold to SS AE O L D OE TH (Øyvind → OY), a capital
/// after a lowercase letter starts a new word (MotorMo → MM, McQueen → MQ; a run of capitals stays one word: ABC → AB, DJ Kat → DK), and
/// anything that is not A-Z splits words. A one-letter name gets that letter.</item>
/// <item>Every tag in a field is unique: names with the fewest options choose first, a name whose choices are taken falls back to its next
/// one, and a name with nothing usable (or nothing left) gets its seat number (the next free number on a clash).</item>
/// </list>
/// web/play/js/maptags.js is the phone's port: change both, and keep the golden cases in web/test/maptags-vectors.json passing on both
/// sides (MapTagsTests, web/test/maptags-test.mjs).
/// </summary>
public static class MapTags
{
    public static bool IsCjk(char c) => c is >= '㐀' and <= '鿿' or >= '豈' and <= '﫿';

    /// <summary>Tags for <paramref name="names"/> (index = the same driver); <paramref name="seats"/> gives each driver's 1-based fallback number.</summary>
    public static string[] Build(IReadOnlyList<string> names, IReadOnlyList<int>? seats = null)
    {
        var tags = new string[names.Count];
        var used = new HashSet<string>(StringComparer.Ordinal);
        // names with fewer options choose first so a short name is not starved by a long one
        var cands = names.Select(n => Candidates(n ?? "").ToList()).ToArray();
        foreach (int i in Enumerable.Range(0, names.Count).OrderBy(i => cands[i].Count).ThenBy(i => i))
        {
            string? t = cands[i].FirstOrDefault(c => !used.Contains(c));
            if (t is null)
            {
                int n = seats is not null && i < seats.Count ? seats[i] : i + 1;
                t = n.ToString();
                while (used.Contains(t)) t = (++n).ToString();
            }
            used.Add(t);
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

    /// <summary>Letters that do not decompose under NFKD, folded to plain ones (maptags.js FOLD: change both).</summary>
    private static readonly Dictionary<char, string> Fold = new()
    {
        ['ß'] = "ss", ['ẞ'] = "SS", ['æ'] = "ae", ['Æ'] = "AE", ['ø'] = "o", ['Ø'] = "O", ['ł'] = "l", ['Ł'] = "L",
        ['đ'] = "d", ['Đ'] = "D", ['œ'] = "oe", ['Œ'] = "OE", ['þ'] = "th", ['Þ'] = "TH",
    };

    /// <summary>The name ready to split into words: decomposed (NFKD), combining marks dropped, the non-decomposing letters folded, and a
    /// space before a capital that follows a lowercase letter (camelCase). Case is kept (the caller upper-cases after splitting).</summary>
    public static string LatinWords(string name)
    {
        var sb = new System.Text.StringBuilder(name.Length);
        foreach (char c in name.Normalize(System.Text.NormalizationForm.FormKD))
        {
            var cat = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c);
            if (cat is System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.SpacingCombiningMark
                or System.Globalization.UnicodeCategory.EnclosingMark) continue;
            if (Fold.TryGetValue(c, out var f)) sb.Append(f); else sb.Append(c);
        }
        return System.Text.RegularExpressions.Regex.Replace(sb.ToString(), "(?<=[a-z])(?=[A-Z])", " ");
    }

    /// <summary>The tags a name could have, best first.</summary>
    public static IEnumerable<string> Candidates(string name)
    {
        var cjk = name.Where(IsCjk).ToArray();
        if (cjk.Length > 0)
        {
            foreach (char c in cjk.Reverse().Distinct()) yield return c.ToString();   // the last characters (the given name) tell people apart best
            yield break;
        }
        var words = System.Text.RegularExpressions.Regex.Split(LatinWords(name), "[^A-Za-z]+")
            .Where(w => w.Length > 0).Select(w => w.ToUpperInvariant()).ToArray();
        if (words.Length == 0) yield break;
        var seen = new HashSet<string>();
        string Pair(char a, char b) => new([a, b]);
        if (words.Length > 1 && seen.Add(Pair(words[0][0], words[1][0]))) yield return Pair(words[0][0], words[1][0]);
        string all = string.Concat(words);
        if (all.Length == 1) { if (seen.Add(all)) yield return all; yield break; }
        for (int j = 1; j < all.Length; j++)
            if (seen.Add(Pair(all[0], all[j]))) yield return Pair(all[0], all[j]);
        for (int a = 1; a < all.Length; a++)
            for (int b = a + 1; b < all.Length; b++)
                if (seen.Add(Pair(all[a], all[b]))) yield return Pair(all[a], all[b]);
    }
}
