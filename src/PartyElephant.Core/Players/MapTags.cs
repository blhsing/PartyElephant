namespace PartyElephant.Core;

/// <summary>
/// Short tags that tell drivers apart on a small map: one Chinese character from a Chinese name, last character first (小明 → 明: the given name tells people apart, a surname or 小 does not), or two capital letters
/// from a Latin name (initials when there are two words, else the first letter and a later one). Every tag in a field is unique: a name whose
/// first choices are taken falls back to its other characters / letter pairs, and a name with nothing usable gets its seat number.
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

    /// <summary>The tags a name could have, best first.</summary>
    public static IEnumerable<string> Candidates(string name)
    {
        var cjk = name.Where(IsCjk).ToArray();
        if (cjk.Length > 0)
        {
            foreach (char c in cjk.Reverse().Distinct()) yield return c.ToString();   // the last characters (the given name) tell people apart best
            yield break;
        }
        var words = System.Text.RegularExpressions.Regex.Split(name.Normalize(System.Text.NormalizationForm.FormKC), "[^A-Za-z]+")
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
