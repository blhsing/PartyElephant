using System.Text.Json;
using System.Text.RegularExpressions;

namespace PartyElephant.Core.Broadcast;

/// <summary>One line of an exchange: who says it and what. <paramref name="Delivery"/> null = the director's choice (lively).</summary>
public sealed record BanterLine(HostSeat Seat, string Text, Delivery? Delivery = null, bool Laugh = false);

public sealed record BanterResult(IReadOnlyList<BanterLine> Lines, ModelFailure Failure, int Attempts, IReadOnlyList<string> Rejected)
{
    public bool Ok => Lines.Count > 0;
}

/// <summary>
/// Layer B of the broadcast (plan 4.4): asks a hosted model for a 2 to 4 line exchange as JSON, runs every line through
/// <see cref="LineValidator.CheckBanter"/>, drops what fails and asks again. A time-out or error ends the try at once with
/// the failure, so the caller falls back to template tips without a word. Nothing is requested for a roster-less game.
/// </summary>
public sealed class BanterWriter(ITextModel model, string lang)
{
    public const int MaxAttempts = 3;
    public static readonly TimeSpan DefaultBudget = TimeSpan.FromSeconds(14);
    private readonly string _lang = lang == "en" ? "en" : "zh-TW";

    public string SlotId => model.SlotId;

    public async Task<BanterResult> WriteAsync(FactsInput input, LineValidator validator, IReadOnlyList<string> memory, CancellationToken ct, TimeSpan? budget = null)
    {
        var used = memory.Skip(Math.Max(0, memory.Count - 8)).ToList();
        var sheet = FactsSheet.Build(input with { UsedJokes = used });
        validator.SetFacts(sheet.ValuesText, sheet.Evidence);
        validator.SetMemory(memory);
        validator.SetNameJokes(input.Setup.NameJokes);
        string system = Personas.System(_lang, input.Setup.NameJokes, input.Setup.Group is not null);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(budget ?? DefaultBudget);
        var rejected = new List<string>();
        List<BanterLine> best = [];
        string user = sheet.Json;
        int attempts = 0;
        while (attempts < MaxAttempts && !cts.IsCancellationRequested)
        {
            attempts++;
            var reply = await model.CompleteAsync(system, user, 700, cts.Token).ConfigureAwait(false);
            if (reply is { Failure: ModelFailure.Network, Detail: "cancelled" } && cts.IsCancellationRequested && !ct.IsCancellationRequested)
                return new BanterResult([], ModelFailure.Timeout, attempts, rejected);        // our own time budget ran out
            if (reply.Failure is not (ModelFailure.None or ModelFailure.BadReply)) return new BanterResult([], reply.Failure, attempts, rejected);
            var lines = reply.Ok ? Parse(reply.Text!, _lang) : [];
            var good = new List<BanterLine>();
            foreach (var l in lines)
            {
                var v = validator.CheckBanter(l.Text);
                if (!v.Ok) { rejected.Add(v.Reason ?? "rejected"); continue; }
                // the same joke twice inside one exchange counts too
                if (good.Any(g => Similarity.Same(g.Text, l.Text, _lang == "en"))) { rejected.Add("repeats inside the exchange"); continue; }
                good.Add(l);
            }
            if (good.Count > best.Count) best = good;
            if (good.Count >= 2) return new BanterResult(good, ModelFailure.None, attempts, rejected);
            // ask again, with the reasons for the rejections
            user = sheet.Json + (_lang == "en"
                ? "\nYour last answer was rejected: " + string.Join("; ", rejected.TakeLast(3)) + ". Write a new exchange."
                : "\n上一版不合格：" + string.Join("；", rejected.TakeLast(3)) + "。請重寫一組新的對話。");
        }
        if (best.Count > 0) return new BanterResult(best, ModelFailure.None, attempts, rejected);
        return new BanterResult([], cts.IsCancellationRequested && !ct.IsCancellationRequested ? ModelFailure.Timeout : ModelFailure.BadReply, attempts, rejected);
    }

    private static readonly Regex LabelLine = new(@"^\s*(?<who>主播|球評|play-?by-?play|pbp|colou?r(?: host)?)\s*[:：]\s*(?<text>.+?)\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// The model's answer as lines: the JSON object asked for (also inside a code fence), or, failing that, labelled lines
    /// ("主播：…"). Anything else gives no lines.
    /// </summary>
    public static List<BanterLine> Parse(string text, string lang)
    {
        var result = new List<BanterLine>();
        int a = text.IndexOf('{'), b = text.LastIndexOf('}');
        if (a >= 0 && b > a)
        {
            try
            {
                using var doc = JsonDocument.Parse(text[a..(b + 1)]);
                if (doc.RootElement.TryGetProperty("lines", out var arr) && arr.ValueKind == JsonValueKind.Array)
                    foreach (var el in arr.EnumerateArray())
                    {
                        string? who = el.TryGetProperty("who", out var w) && w.ValueKind == JsonValueKind.String ? w.GetString() : null;
                        string? t = el.TryGetProperty("text", out var tx) && tx.ValueKind == JsonValueKind.String ? tx.GetString() : null;
                        if (string.IsNullOrWhiteSpace(t)) continue;
                        bool laugh = el.TryGetProperty("laugh", out var lf) && lf.ValueKind == JsonValueKind.True;
                        result.Add(new BanterLine(SeatOf(who), t.Trim(), null, laugh));
                    }
                if (result.Count > 0) return result;
            }
            catch (JsonException) { }
        }
        foreach (var raw in text.Split('\n'))
            if (LabelLine.Match(raw) is { Success: true } m)
                result.Add(new BanterLine(SeatOf(m.Groups["who"].Value), m.Groups["text"].Value));
        return result;
    }

    private static HostSeat SeatOf(string? who) =>
        who is not null && (who.Contains("colo", StringComparison.OrdinalIgnoreCase) || who.Contains("球評") || who.Equals("2")) ? HostSeat.Colour : HostSeat.PlayByPlay;
}

/// <summary>Whole numbers in Chinese characters for template lines (the voice reads digits badly): 18 → 十八.</summary>
public static class ChineseNumber
{
    private const string D = "零一二三四五六七八九";

    public static string From(int n)
    {
        if (n < 0) return "負" + From(-n);
        if (n < 10) return D[n].ToString();
        if (n < 20) return "十" + (n % 10 == 0 ? "" : D[n % 10].ToString());
        if (n < 100) return D[n / 10] + "十" + (n % 10 == 0 ? "" : D[n % 10].ToString());
        if (n < 1000) return D[n / 100] + "百" + (n % 100 == 0 ? "" : n % 100 < 10 ? "零" + D[n % 100] : From(n % 100));
        return n.ToString();
    }
}
