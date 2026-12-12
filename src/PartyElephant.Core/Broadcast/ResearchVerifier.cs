using System.Text.Json;

namespace PartyElephant.Core.Broadcast;

/// <summary>What the verification pass gave: the facts it confirmed (a fact without an explicit "keep" is dropped), and how it went.</summary>
public sealed record ResearchVerification(
    IReadOnlyList<ResearchFact> Kept,
    ResearchFailure Failure,
    ModelFailure Model,
    int Dropped,
    long Millis,
    int Searches,
    double CostUsd)
{
    public bool Ok => Failure == ResearchFailure.None;
}

/// <summary>
/// The verification pass of plan 4.2 ("a verification pass is needed before anything is read on air"): a second request that checks
/// every candidate fact against its source with the built-in search and drops what is stale, doubtful, not what the source says,
/// or not light. The evaluation's judge flagged 4 to 7 of every 9 or 10 facts as stale or doubtful, so nothing skips this pass:
/// when it cannot run, no live fact is published at all. A fact the checker does not mention counts as not confirmed.
/// </summary>
public sealed class ResearchVerifier(ISearchModel model, string lang)
{
    public const int MaxSearches = 4, MaxTokens = 2500;
    private readonly string _lang = lang == "en" ? "en" : "zh-TW";

    public const string SystemZh =
        "你是派對遊戲電視轉播的事實查核員。你會拿到一份「今日資料卡」的候選事實（編號、內容、來源網址、來源日期），今天的日期和地點也會告訴你。\n" +
        "請用網路搜尋逐則查核：1. 內容是否真的是那個來源寫的；2. 現在是否仍然有效（活動沒有結束、日期與今天相符、不是舊聞、不是去年的資料）；3. 是否有確切的依據，不是傳聞或推測；4. 是否輕鬆、適合全家人聽（沒有死亡、災難、犯罪、政治、疾病、戰爭、爭議）。\n" +
        "只有四項都確定才可以保留；有任何疑慮、查不到、日期對不上，就不要保留。寧可少，不要錯。\n" +
        "輸出只有一個 JSON 物件，不要其他文字：{\"verdicts\":[{\"i\":編號,\"keep\":true或false,\"why\":\"十個字內的理由\"}]}，每一則都要有一筆。";

    public const string SystemEn =
        "You are the fact-checker of a party game's TV broadcast. You get candidate facts of a \"fact card of the day\" (number, text, source URL, source date), plus today's date and the place.\n" +
        "Check every fact with web search: 1. does the source really say it; 2. is it still valid now (the event has not ended, the date fits today, not old news, not last year's data); 3. is it firmly grounded, not rumour or guesswork; 4. is it light and family friendly (no death, disaster, crime, politics, illness, war, controversy).\n" +
        "Keep a fact only when all four are certain; with any doubt, nothing found or a date that does not fit, do not keep it. Fewer is better than wrong.\n" +
        "Answer with one JSON object and nothing else: {\"verdicts\":[{\"i\":number,\"keep\":true or false,\"why\":\"at most five words\"}]}, one entry for each fact.";

    /// <summary>The user message of the pass: only the candidate facts (and the place and date). Facts naming a player or the group are never sent.</summary>
    public static string UserMessage(IReadOnlyList<ResearchFact> candidates, PartySetup setup, DateTimeOffset now, string lang, out List<int> sent,
        IReadOnlyCollection<string> playerNames)
    {
        sent = [];
        var items = new List<object>();
        for (int i = 0; i < candidates.Count; i++)
        {
            var f = candidates[i];
            if (!ResearchGuard.IsSafe(f.Text + " " + f.SourceUrl, playerNames, setup.Group)) continue;
            sent.Add(i);
            items.Add(new { i, text = f.Text, source_url = f.SourceUrl, date = f.SourceDate ?? "unknown" });
        }
        string head = lang == "en"
            ? $"Today is {ResearchPrompts.DateText(now, lang)}, the place is {setup.City}. Candidate facts:\n"
            : $"今天是{ResearchPrompts.DateText(now, lang)}，地點是{setup.City}。候選事實：\n";
        return head + JsonSerializer.Serialize(items, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    public async Task<ResearchVerification> VerifyAsync(IReadOnlyList<ResearchFact> candidates, PartySetup setup, DateTimeOffset now, IReadOnlyCollection<string> playerNames, CancellationToken ct)
    {
        if (candidates.Count == 0) return new ResearchVerification([], ResearchFailure.TooFew, ModelFailure.None, 0, 0, 0, 0);
        string user = UserMessage(candidates, setup, now, _lang, out var sent, playerNames);
        if (sent.Count == 0) return new ResearchVerification([], ResearchFailure.Unsafe, ModelFailure.None, candidates.Count, 0, 0, 0);
        var reply = await model.SearchAsync(_lang == "en" ? SystemEn : SystemZh, user, MaxTokens, MaxSearches, setup.City, ct).ConfigureAwait(false);
        if (reply is { Failure: ModelFailure.Server, Detail: "400" } && model is HttpTextModel { SearchTool: "web_search_20260209" } h)
        {
            h.SearchTool = "web_search_20250305";
            reply = await model.SearchAsync(_lang == "en" ? SystemEn : SystemZh, user, MaxTokens, MaxSearches, setup.City, ct).ConfigureAwait(false);
        }
        if (!reply.Ok) return new ResearchVerification([], reply.Failure == ModelFailure.BadReply ? ResearchFailure.NotVerified : ResearchFailure.Model, reply.Failure, candidates.Count, reply.Millis, reply.Searches, ResearchCost.Usd(reply));
        var keep = Verdicts(reply.Text!);
        double cost = ResearchCost.Usd(reply);
        if (keep is null) return new ResearchVerification([], ResearchFailure.NotVerified, ModelFailure.None, candidates.Count, reply.Millis, reply.Searches, cost);
        var kept = sent.Where(i => keep.Contains(i)).Select(i => candidates[i]).ToList();
        return new ResearchVerification(kept, ResearchFailure.None, ModelFailure.None, candidates.Count - kept.Count, reply.Millis, reply.Searches, cost);
    }

    /// <summary>The numbers the checker explicitly kept; null when the answer has no verdicts at all.</summary>
    public static HashSet<int>? Verdicts(string text)
    {
        using var doc = JsonScan.FindObject(text, "verdicts");
        if (doc is null || doc.RootElement.GetProperty("verdicts").ValueKind != JsonValueKind.Array) return null;
        var keep = new HashSet<int>();
        foreach (var v in doc.RootElement.GetProperty("verdicts").EnumerateArray())
        {
            if (v.ValueKind != JsonValueKind.Object || !v.TryGetProperty("i", out var i) || i.ValueKind != JsonValueKind.Number || !i.TryGetInt32(out int n)) continue;
            if (v.TryGetProperty("keep", out var k) && k.ValueKind == JsonValueKind.True) keep.Add(n);
        }
        return keep;
    }
}

/// <summary>The outcome of one whole research run (search, then verification).</summary>
public sealed record ResearchRun(
    ResearchSheet? Sheet,
    ResearchFailure Failure,
    ModelFailure Model,
    int Candidates,
    int Verified,
    long Millis,
    double CostUsd,
    int Searches)
{
    public bool Ok => Sheet is not null;
}

/// <summary>Search then verification, then a sheet of the facts both passes accepted (at least <see cref="MinVerified"/> of them).</summary>
public static class ResearchPipeline
{
    public const int MinVerified = 3;
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(8);

    public static async Task<ResearchRun> RunAsync(ISearchModel model, string lang, PartySetup setup, DateTimeOffset now, IReadOnlyCollection<string> playerNames, CancellationToken ct)
    {
        lang = lang == "en" ? "en" : "zh-TW";
        var step = await new ResearchWriter(model, lang).ResearchAsync(setup, now, playerNames, ct).ConfigureAwait(false);
        if (!step.Ok) return new ResearchRun(null, step.Failure, step.Model, 0, 0, step.Millis, step.CostUsd, step.Searches);
        if (step.Facts.Count < MinVerified) return new ResearchRun(null, ResearchFailure.TooFew, ModelFailure.None, step.Facts.Count, 0, step.Millis, step.CostUsd, step.Searches);

        var v = await new ResearchVerifier(model, lang).VerifyAsync(step.Facts, setup, now, playerNames, ct).ConfigureAwait(false);
        long ms = step.Millis + v.Millis;
        double cost = step.CostUsd + v.CostUsd;
        int searches = step.Searches + v.Searches;
        if (!v.Ok) return new ResearchRun(null, v.Failure, v.Model, step.Facts.Count, 0, ms, cost, searches);
        if (v.Kept.Count < MinVerified) return new ResearchRun(null, ResearchFailure.TooFew, ModelFailure.None, step.Facts.Count, v.Kept.Count, ms, cost, searches);

        // the facts go to the writer in the lobby language: digits spelled out for the voice
        var facts = v.Kept.Select(f => lang == "en" ? f : f with { Text = ChineseDigits.Spell(f.Text) }).ToList();
        var sheet = new ResearchSheet(lang, setup.City, SheetOrigin.Live, facts, now, now + Lifetime);
        return new ResearchRun(sheet, ResearchFailure.None, ModelFailure.None, step.Facts.Count, facts.Count, ms, cost, searches);
    }
}
