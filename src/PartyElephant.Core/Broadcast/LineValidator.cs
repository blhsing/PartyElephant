using System.Text.RegularExpressions;

namespace PartyElephant.Core.Broadcast;

public sealed record ValidationResult(bool Ok, string? Reason = null)
{
    public static readonly ValidationResult Pass = new(true);
}

/// <summary>
/// Code check of every line before it is spoken (plan 4.8): no unresolved slots, no Latin letters or digits in zh-TW
/// lines (the voice misreads them) except roster names and allowed terms, a length budget, and a blocklist of unkind
/// words and Hokkien-sound spellings. The hosts tease, they never mock.
/// </summary>
public sealed partial class LineValidator
{
    public const int MaxZhPlayByPlay = 32, MaxZhBanter = 70, MaxWordsPlayByPlay = 20, MaxWordsBanter = 40;

    private static readonly string[] BlockZh =
    [
        "凍未條", "白痴", "白癡", "笨蛋", "智障", "廢物", "去死", "醜", "垃圾", "蠢", "肥", "殘障", "他媽", "靠北", "幹你",
    ];

    private static readonly string[] BlockEn =
    [
        "stupid", "idiot", "ugly", "loser", "dumb", "fat", "moron", "trash", "garbage", "shut up", "hate you",
    ];

    private readonly bool _en;
    private string[] _names = [];
    private string[] _terms = [];

    public LineValidator(string lang) => _en = lang == "en";

    /// <summary>Player names (and a group or city name) that may appear exactly as written, Latin letters included.</summary>
    public void SetRoster(IEnumerable<string> names, IEnumerable<string>? allowedTerms = null)
    {
        _names = names.Where(n => !string.IsNullOrWhiteSpace(n)).OrderByDescending(n => n.Length).ToArray();
        _terms = (allowedTerms ?? []).Where(n => !string.IsNullOrWhiteSpace(n)).OrderByDescending(n => n.Length).ToArray();
    }

    public ValidationResult Check(string? text, bool playByPlay)
    {
        if (string.IsNullOrWhiteSpace(text)) return new(false, "empty");
        if (text.Contains('{') || text.Contains('}')) return new(false, "unfilled slot");

        string rest = text;
        foreach (var n in _names) rest = rest.Replace(n, " ", StringComparison.Ordinal);
        foreach (var t in _terms) rest = rest.Replace(t, " ", StringComparison.Ordinal);

        if (_en)
        {
            int words = Regex.Matches(rest, @"[\p{L}\p{N}']+").Count + _names.Count(n => text.Contains(n, StringComparison.Ordinal));
            if (words > (playByPlay ? MaxWordsPlayByPlay : MaxWordsBanter)) return new(false, "too long");
            var low = rest.ToLowerInvariant();
            foreach (var b in BlockEn)
                if (Regex.IsMatch(low, $@"\b{Regex.Escape(b)}\b")) return new(false, $"blocked word '{b}'");
        }
        else
        {
            if (Regex.IsMatch(rest, @"[A-Za-z0-9]")) return new(false, "Latin letters or digits in a Chinese line");
            if (text.Length > (playByPlay ? MaxZhPlayByPlay : MaxZhBanter)) return new(false, "too long");
            foreach (var b in BlockZh)
                if (rest.Contains(b, StringComparison.Ordinal)) return new(false, $"blocked word '{b}'");
        }
        return ValidationResult.Pass;
    }
}
