using System.Globalization;
using System.Text;
using System.Text.Json;

namespace PartyElephant.Core.Broadcast;

/// <summary>What one research step gave: the facts that passed the plain checks, or why there are none. Never holds a provider's error text.</summary>
public sealed record ResearchStep(
    IReadOnlyList<ResearchFact> Facts,
    ResearchFailure Failure,
    ModelFailure Model,
    int Dropped,
    IReadOnlyList<string> Reasons,
    long Millis,
    int Searches,
    double CostUsd,
    IReadOnlyList<string> ResultUrls)
{
    public bool Ok => Failure == ResearchFailure.None;
    public static ResearchStep Fail(ResearchFailure f, ModelFailure m = ModelFailure.None, long ms = 0) => new([], f, m, 0, [], ms, 0, 0, []);
}

/// <summary>
/// The prompts of the research (layer C). The request carries only the date, the city and the topics: <see cref="ResearchGuard"/>
/// builds every query and the variable text is checked with <see cref="ResearchGuard.IsSafe"/> before it goes out, so a player's
/// name or the group's name can never reach a search engine. The prompts themselves are fixed text.
/// </summary>
public static class ResearchPrompts
{
    public static string[] Topics(string lang) => lang == "en"
        ? ["Christmas events", "holiday lights and markets", "weather outlook", "winter or seasonal trivia", "festive fun facts"]
        : ["聖誕活動", "聖誕市集與燈飾", "天氣預報", "冬季小常識", "節慶趣聞"];

    public static string DateText(DateTimeOffset now, string lang) =>
        lang == "en" ? now.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture) : $"{now.Year}年{now.Month}月{now.Day}日";

    /// <summary>The user message of the research request: date, city and one query per topic. Nothing else.</summary>
    public static string ResearchUser(PartySetup setup, DateTimeOffset now, string lang)
    {
        var sb = new StringBuilder();
        string city = setup.City ?? "";
        sb.Append(lang == "en"
            ? $"Today is {DateText(now, lang)}, the place is {city}. Search and build today's fact card. Search topics:"
            : $"今天是{DateText(now, lang)}，地點是{city}。請搜尋並整理今日資料卡。搜尋主題：");
        foreach (var topic in Topics(lang)) sb.Append("\n- ").Append(ResearchGuard.Query(setup with { Group = null, GroupSpelling = null }, topic, now, lang));
        return sb.ToString();
    }

    public const string SystemZh =
        "你是派對遊戲「叮噹派對」電視轉播的資料研究員，任務是為兩位主持人準備一份輕鬆的「今日資料卡」，用台灣繁體中文。\n" +
        "必須使用網路搜尋取得最新資料，不要憑記憶回答。內容必須輕鬆、正面、適合全家人在派對上聽：聖誕節與冬季氣氛、當地的節慶活動、季節與天氣小常識、有趣的小趣聞。\n" +
        "嚴格排除：死亡、災難、事故、犯罪、詐騙、政治與選舉、疾病與疫情、戰爭、爭議、悲傷或令人不安的消息。若搜尋結果有這類內容，直接略過。只寫有明確來源、而且現在仍然有效的事；已經結束的活動不要寫。\n" +
        "輸出只有一個 JSON 物件，不要其他文字：\n" +
        "{\"facts\":[{\"text\":\"一句不超過四十字的事實，不要網址、不要英文字母，數字用中文字，不要寫幾月幾號，也不要寫今天、明天、昨天（改說「這個月」「到年底」「這幾天」）；天氣只寫大致的趨勢\",\"topic\":\"christmas|season|local|weather|trivia 其中之一\",\"source_title\":\"來源標題\",\"source_url\":\"來源網址（必須是搜尋結果裡的真實網址）\",\"date\":\"來源給的日期或活動期間，格式 2026/12/3 或 2026/12/3~2027/1/1，沒有就寫 unknown\"}]}\n" +
        "facts 需要六到十則，每則都要有真實來源，來源盡量涵蓋不同網站。";

    public const string SystemEn =
        "You are the researcher of the TV broadcast of the party game \"Party Elephant\". Prepare a light \"fact card of the day\" for two hosts, in English.\n" +
        "You must use web search for current information, never answer from memory. Keep it light, positive and family friendly: Christmas and winter mood, local festive events, seasonal and weather trivia, fun little facts.\n" +
        "Strictly exclude: death, disasters, accidents, crime, scams, politics and elections, illness and epidemics, war, controversy, anything sad or unsettling. Skip such search results. Only write things with a clear source that are still valid now; do not write about events that have ended.\n" +
        "Answer with one JSON object and nothing else:\n" +
        "{\"facts\":[{\"text\":\"one sentence of at most 25 words, no URL, no exact calendar date (say \\\"this month\\\", \\\"until New Year\\\", \\\"these days\\\"), no today, tomorrow or yesterday, and for weather only the general outlook\",\"topic\":\"one of christmas|season|local|weather|trivia\",\"source_title\":\"title of the source\",\"source_url\":\"a real URL from the search results\",\"date\":\"the date or event period the source gives, like 2026/12/3 or 2026/12/3~2027/1/1, or unknown\"}]}\n" +
        "Give six to ten facts, each with a real source, from as many different sites as possible.";

    public static string System(string lang) => lang == "en" ? SystemEn : SystemZh;
}

/// <summary>Finds the JSON object in a model's answer that may have text before it (a search preamble) or a code fence around it.</summary>
public static class JsonScan
{
    /// <summary>The first balanced <c>{…}</c> in the text that parses and has a property named <paramref name="mustHave"/>.</summary>
    public static JsonDocument? FindObject(string text, string mustHave)
    {
        for (int i = text.IndexOf('{'); i >= 0 && i < text.Length; i = text.IndexOf('{', i + 1))
        {
            int end = MatchingBrace(text, i);
            if (end < 0) continue;
            try
            {
                var doc = JsonDocument.Parse(text[i..(end + 1)]);
                if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty(mustHave, out _)) return doc;
                doc.Dispose();
            }
            catch (JsonException) { }
        }
        return null;
    }

    private static int MatchingBrace(string s, int start)
    {
        int depth = 0; bool str = false;
        for (int i = start; i < s.Length; i++)
        {
            char c = s[i];
            if (str) { if (c == '\\') i++; else if (c == '"') str = false; continue; }
            if (c == '"') str = true;
            else if (c == '{') depth++;
            else if (c == '}' && --depth == 0) return i;
        }
        return -1;
    }
}

/// <summary>Estimated price of a search request (list prices as assumed in the evaluation: tokens at $0.10 / $0.50 per million for Haiku, $10 per 1000 searches).</summary>
public static class ResearchCost
{
    public static double Usd(ModelReply r) => (r.InputTokens ?? 0) * 0.10 / 1e6 + (r.OutputTokens ?? 0) * 0.50 / 1e6 + r.Searches * 0.01;
}

/// <summary>
/// Layer C, first half: one web-search request for the host's city and the season, parsed into candidate facts and run through the
/// plain checks (<see cref="ToneFilter"/>, the source URL must be one of the pages the search really returned, at most 10 kept).
/// What it gives is NOT fit for air yet: <see cref="ResearchVerifier"/> checks each fact against its source first.
/// </summary>
public sealed class ResearchWriter(ISearchModel model, string lang)
{
    public const int MaxFacts = 10, MaxSearches = 5, MaxTokens = 3500;
    private readonly string _lang = lang == "en" ? "en" : "zh-TW";

    public async Task<ResearchStep> ResearchAsync(PartySetup setup, DateTimeOffset now, IReadOnlyCollection<string> playerNames, CancellationToken ct)
    {
        // the city is the only place-bound input; with none, the hosts mention no place and nothing is researched
        if (setup.City is not { } city) return ResearchStep.Fail(ResearchFailure.NoCity);
        string user = ResearchPrompts.ResearchUser(setup, now, _lang);
        // assertion of 4.7 item 5: nothing in the request can name a player or the group
        if (!ResearchGuard.IsSafe(user, playerNames, setup.Group)) return ResearchStep.Fail(ResearchFailure.Unsafe);

        var reply = await SearchCall.RunAsync(model, ResearchPrompts.System(_lang), user, MaxTokens, MaxSearches, city, ct).ConfigureAwait(false);
        if (!reply.Ok) return ResearchStep.Fail(reply.Failure == ModelFailure.BadReply ? ResearchFailure.BadReply : ResearchFailure.Model, reply.Failure, reply.Millis);
        var urls = reply.ResultUrls ?? [];
        var (facts, dropped, reasons) = ParseFacts(reply.Text!, _lang, now, urls);
        double cost = ResearchCost.Usd(reply);
        if (facts.Count == 0) return new ResearchStep([], ResearchFailure.BadReply, ModelFailure.None, dropped, reasons, reply.Millis, reply.Searches, cost, urls);
        return new ResearchStep(facts, ResearchFailure.None, ModelFailure.None, dropped, reasons, reply.Millis, reply.Searches, cost, urls);
    }

    /// <summary>The candidate facts of an answer, each checked; the reasons list says why the others were dropped (counts per reason).</summary>
    public static (List<ResearchFact> facts, int dropped, List<string> reasons) ParseFacts(string text, string lang, DateTimeOffset now, IReadOnlyList<string> resultUrls)
    {
        var facts = new List<ResearchFact>(); var reasons = new List<string>(); int dropped = 0;
        using var doc = JsonScan.FindObject(text, "facts");
        if (doc is null || doc.RootElement.GetProperty("facts").ValueKind != JsonValueKind.Array) return (facts, 0, ["no JSON"]);
        var seenUrls = new HashSet<string>(resultUrls.Select(UrlKey), StringComparer.Ordinal);
        foreach (var el in doc.RootElement.GetProperty("facts").EnumerateArray())
        {
            string? Str(params string[] names) { foreach (var n in names) if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String) return v.GetString(); return null; }
            var f = new ResearchFact((Str("text", "fact") ?? "").Trim(), Str("source_url", "sourceUrl", "url")?.Trim(), ResearchTopics.Clean(Str("topic")), now, Str("date", "source_date") is { } d && !d.Contains("unknown", StringComparison.OrdinalIgnoreCase) && d != "未知" ? d.Trim() : null);
            string? why = ToneFilter.Reject(f, lang, now);
            // the source must be a page the search itself returned: a made-up address is unverifiable
            // a provider without built-in search (muse via the gateway strips the tool) returns no result pages:
            // then a plausible https source the model itself cites is accepted, and the verifier judges it
            if (why is null && seenUrls.Count > 0 && !seenUrls.Contains(UrlKey(f.SourceUrl!))) why = "source not in the search results";
            if (why is null && seenUrls.Count == 0 && !PlausibleSource(f.SourceUrl)) why = "no source";
            if (why is null && facts.Any(g => Similarity.Same(g.Text, f.Text, lang == "en"))) why = "duplicate";
            if (why is null && facts.Count >= MaxFacts) why = "over the limit";
            if (why is not null) { dropped++; reasons.Add(why); continue; }
            facts.Add(f);
        }
        return (facts, dropped, reasons);
    }

    public static bool PlausibleSource(string? url) =>
        url is not null && Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u)
        && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp) && u.Host.Contains('.');

    /// <summary>An address without scheme case, "www.", fragment and trailing slash, for comparing a fact's source with the search results.</summary>
    public static string UrlKey(string url)
    {
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u)) return url.Trim();
        string host = u.Host.ToLowerInvariant();
        if (host.StartsWith("www.")) host = host[4..];
        return host + u.AbsolutePath.TrimEnd('/') + u.Query;
    }
}

/// <summary>One search request that switches the Anthropic search tool version once when the first is refused (400) or gives back no pages at all.</summary>
public static class SearchCall
{
    public static async Task<ModelReply> RunAsync(ISearchModel model, string system, string user, int maxTokens, int maxSearches, string? city, CancellationToken ct)
    {
        var reply = await model.SearchAsync(system, user, maxTokens, maxSearches, city, ct).ConfigureAwait(false);
        // a streamed reply that failed mid-way (gateway cold VM: response.failed, ~2 s) is worth one retry
        if (reply.Failure == ModelFailure.BadReply)
        {
            await Task.Delay(3000, ct).ConfigureAwait(false);
            var again = await model.SearchAsync(system, user, maxTokens, maxSearches, city, ct).ConfigureAwait(false);
            if (again.Ok || reply.Detail == "stream") reply = again;
        }
        bool refused = reply is { Failure: ModelFailure.Server, Detail: "400" };
        bool noPages = reply.Ok && (reply.ResultUrls?.Count ?? 0) == 0;
        if ((refused || noPages) && model is HttpTextModel h && model.SlotId == SlotIds.Anthropic)
        {
            string was = h.SearchTool;
            h.SearchTool = was == HttpTextModel.SearchToolPlain ? HttpTextModel.SearchToolNewer : HttpTextModel.SearchToolPlain;
            var second = await model.SearchAsync(system, user, maxTokens, maxSearches, city, ct).ConfigureAwait(false);
            // keep the better of the two: the second only when it worked and found pages
            if (second.Ok && (second.ResultUrls?.Count ?? 0) > 0) return second;
            h.SearchTool = was;
            return refused ? second : reply;
        }
        return reply;
    }
}
