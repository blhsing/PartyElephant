using System.Text.Json;

namespace PartyElephant.Core.Broadcast;

/// <summary>
/// The sample line a host hears when picking a voice (plan 4.9): random, short, catchy and on theme, never the same
/// line twice in a row. Loaded from <c>sample_lines.json</c> (keys <c>zh_TW</c> and <c>en</c>).
/// </summary>
public sealed class SampleLines
{
    private readonly Dictionary<string, List<(string Id, string Text)>> _bank;
    private readonly Dictionary<string, string?> _last = new();

    private SampleLines(Dictionary<string, List<(string, string)>> bank) => _bank = bank;

    public static SampleLines Parse(string json)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var bank = new Dictionary<string, List<(string, string)>>();
        foreach (var (key, lang) in new[] { ("zh_TW", "zh-TW"), ("en", "en") })
        {
            var list = new List<(string, string)>();
            if (doc.RootElement.TryGetProperty(key, out var arr))
                foreach (var e in arr.EnumerateArray())
                    list.Add((e.GetProperty("id").GetString()!, e.GetProperty("text").GetString()!));
            bank[lang] = list;
        }
        return new SampleLines(bank);
    }

    public static SampleLines Load(string path) => Parse(File.ReadAllText(path));

    public int Count(string lang) => _bank.TryGetValue(Norm(lang), out var l) ? l.Count : 0;

    public IEnumerable<string> All(string lang) => _bank.TryGetValue(Norm(lang), out var l) ? l.Select(x => x.Text) : [];

    /// <summary>A random line for the language, different from the previous one returned for it. Null when the bank is empty.</summary>
    public string? Next(string lang, Random rng)
    {
        lang = Norm(lang);
        if (!_bank.TryGetValue(lang, out var list) || list.Count == 0) return null;
        _last.TryGetValue(lang, out var last);
        var pool = list.Count > 1 ? list.Where(x => x.Id != last).ToList() : list;
        var pick = pool[rng.Next(pool.Count)];
        _last[lang] = pick.Id;
        return pick.Text;
    }

    private static string Norm(string lang) => lang == "en" ? "en" : "zh-TW";
}
