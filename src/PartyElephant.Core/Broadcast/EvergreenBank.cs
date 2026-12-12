using System.Text.Json;

namespace PartyElephant.Core.Broadcast;

/// <summary>
/// The evergreen trivia shipped with the game (<c>evergreen.json</c>, about forty short true facts per language): what the research
/// sheet holds when there is no internet, no endpoint, or the research slot is off. Each fact has a tag: <c>christmas</c> (used from
/// mid November to early January), <c>winter</c> (November to February) or <c>any</c>.
/// </summary>
public sealed class EvergreenBank
{
    private readonly Dictionary<string, List<(string Id, string Tag, string Text)>> _bank;
    public static EvergreenBank Empty { get; } = new(new() { ["zh-TW"] = [], ["en"] = [] });

    private EvergreenBank(Dictionary<string, List<(string, string, string)>> bank) => _bank = bank;

    public static EvergreenBank Parse(string json)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var bank = new Dictionary<string, List<(string, string, string)>>();
        foreach (var (key, lang) in new[] { ("zh_TW", "zh-TW"), ("en", "en") })
        {
            var list = new List<(string, string, string)>();
            if (doc.RootElement.TryGetProperty(key, out var arr) && arr.ValueKind == JsonValueKind.Array)
                foreach (var e in arr.EnumerateArray())
                {
                    string? text = e.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
                    if (string.IsNullOrWhiteSpace(text)) continue;
                    string id = e.TryGetProperty("id", out var i) && i.ValueKind == JsonValueKind.String ? i.GetString()! : text;
                    string tag = e.TryGetProperty("tag", out var g) && g.ValueKind == JsonValueKind.String ? g.GetString()! : "any";
                    list.Add((id, tag, text.Trim()));
                }
            bank[lang] = list;
        }
        return new EvergreenBank(bank);
    }

    public static EvergreenBank Load(string path) => Parse(File.ReadAllText(path));

    private static string Norm(string lang) => lang == "en" ? "en" : "zh-TW";

    public int Count(string lang) => _bank.TryGetValue(Norm(lang), out var l) ? l.Count : 0;

    public IEnumerable<(string Id, string Tag, string Text)> All(string lang) => _bank.TryGetValue(Norm(lang), out var l) ? l : [];

    /// <summary>True when a fact with this tag suits the date: christmas from November 15 to January 5, winter from November to February.</summary>
    public static bool TagFits(string tag, DateTimeOffset now) => tag switch
    {
        "christmas" => (now.Month == 11 && now.Day >= 15) || now.Month == 12 || (now.Month == 1 && now.Day <= 5),
        "winter" => now.Month is 11 or 12 or 1 or 2,
        _ => true,
    };

    /// <summary>The facts that suit the date, as sheet facts without a source.</summary>
    public IReadOnlyList<ResearchFact> Eligible(string lang, DateTimeOffset now) =>
        All(lang).Where(f => TagFits(f.Tag, now)).Select(f => new ResearchFact(f.Text, null, ResearchTopics.Evergreen, now)).ToList();
}

/// <summary>
/// Hands out sheet facts to the writer without repeating one until all have been used: the live facts first (the local and
/// Christmas ones before the rest), then the evergreen trivia. The same fact is never given twice in a row, nor again within a party
/// until the whole pool has been through.
/// </summary>
public sealed class ResearchPicker
{
    private readonly HashSet<string> _used = new(StringComparer.Ordinal);

    public int UsedCount => _used.Count;
    public void Reset() => _used.Clear();

    /// <summary>
    /// Up to <paramref name="count"/> facts. Live facts of the sheet come first; when fewer than <paramref name="count"/> are
    /// left, evergreen trivia that suits the date fills in (at most one beside live facts, so the sheet's own news leads).
    /// <paramref name="preferTopics"/> puts those topics first (the greeting prefers Christmas and local news).
    /// </summary>
    public List<ResearchFact> Next(ResearchSheet sheet, EvergreenBank bank, DateTimeOffset now, int count, Random rng, params string[] preferTopics)
    {
        var live = sheet.IsLive ? sheet.Facts.ToList() : new List<ResearchFact>();
        var evergreen = bank.Eligible(sheet.Lang, now).ToList();
        if (live.Concat(evergreen).All(f => _used.Contains(f.Text))) _used.Clear();

        var picked = new List<ResearchFact>();
        void Take(List<ResearchFact> pool, int max)
        {
            var fresh = pool.Where(f => !_used.Contains(f.Text) && picked.All(p => p.Text != f.Text)).OrderBy(f => Array.IndexOf(preferTopics, f.Topic) is var i && i >= 0 ? i : 99).ThenBy(_ => rng.Next()).ToList();
            foreach (var f in fresh.Take(Math.Max(0, Math.Min(max, count - picked.Count)))) picked.Add(f);
        }
        Take(live, count);
        if (picked.Count < count) Take(evergreen, live.Count > 0 && picked.Count > 0 ? 1 : count);
        foreach (var f in picked) _used.Add(f.Text);
        return picked;
    }
}
