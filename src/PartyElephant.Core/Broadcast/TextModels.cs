using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;

namespace PartyElephant.Core.Broadcast;

public enum ModelFailure { None, NotConfigured, Unauthorized, NotFound, RateLimited, Timeout, Network, Server, BadReply }

/// <summary>
/// Result of one model call. <see cref="Detail"/> is at most a status code or a short fixed word: a provider's error text
/// (which can quote part of a key) is never copied here, so nothing in it can reach a log or a screen.
/// </summary>
public sealed record ModelReply(string? Text, ModelFailure Failure, string? Detail, long Millis, int? InputTokens = null, int? OutputTokens = null,
    IReadOnlyList<string>? ResultUrls = null, int Searches = 0)
{
    public bool Ok => Failure == ModelFailure.None && !string.IsNullOrWhiteSpace(Text);
    public static ModelReply Fail(ModelFailure f, string? detail = null, long ms = 0) => new(null, f, detail, ms);
}

/// <summary>A hosted language model that answers one prompt with text (banter now, research later).</summary>
public interface ITextModel
{
    string SlotId { get; }
    Task<ModelReply> CompleteAsync(string system, string user, int maxOutputTokens, CancellationToken ct);
}

/// <summary>A text model that can also search the web by itself (the provider's built-in search tool): the research of layer C.</summary>
public interface ISearchModel : ITextModel
{
    /// <summary>One request with the built-in web search allowed up to <paramref name="maxSearches"/> times; <see cref="ModelReply.ResultUrls"/> lists the pages the search returned.</summary>
    Task<ModelReply> SearchAsync(string system, string user, int maxOutputTokens, int maxSearches, string? city, CancellationToken ct);
}

/// <summary>Shared HTTP plumbing for the two hosted APIs: one POST, a time-out, status mapped to <see cref="ModelFailure"/>.</summary>
public abstract class HttpTextModel(HttpClient http, Uri baseUri, string model, string reasoning, string? key, TimeSpan timeout) : ISearchModel
{
    protected string Model { get; } = model;
    protected string Reasoning { get; } = reasoning;
    static readonly JsonSerializerOptions RequestJson = new(CoreJson.Options) { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    public abstract string SlotId { get; }
    protected abstract string Path { get; }
    /// <summary>The request body; <paramref name="search"/> (null for a plain call) adds the provider's web search tool.</summary>
    protected abstract object Body(string system, string user, int maxOutputTokens, SearchSpec? search);
    /// <summary>The pages a search returned and how many searches ran (zero for a plain call).</summary>
    protected virtual (IReadOnlyList<string> urls, int searches) SearchInfo(JsonElement root) => ([], 0);
    /// <summary>
    /// The Anthropic search tool version. The plain 2025-03-05 tool is the default: through the real gateway on 2026-12-13 the newer
    /// 2026-02-09 tool answered 200 with every search an "invalid_tool_input" error (the model tried to call it from code). The research
    /// switches to the other version when one is refused or returns no pages.
    /// </summary>
    public string SearchTool { get; set; } = SearchToolPlain;
    public const string SearchToolPlain = "web_search_20250305", SearchToolNewer = "web_search_20260209";
    protected sealed record SearchSpec(int MaxUses, string? City);
    protected abstract void AddHeaders(HttpRequestMessage req, string? key);
    protected abstract (string? text, int? inTok, int? outTok) Parse(JsonElement root);
    /// <summary>
    /// The final reply object of a streamed (server-sent events) answer, as JSON, or null when the stream has none. The base class
    /// has no streaming; <see cref="OpenAiResponsesModel"/> streams because the corporate gateway only accepts streamed Responses calls.
    /// </summary>
    protected virtual string? FinalOfStream(string sse) => null;

    /// <summary>True when the reply text is a server-sent event stream rather than one JSON object.</summary>
    internal static bool LooksLikeStream(string body)
    {
        var t = body.AsSpan().TrimStart();
        return t.StartsWith("event:") || t.StartsWith("data:");
    }

    public Task<ModelReply> CompleteAsync(string system, string user, int maxOutputTokens, CancellationToken ct) => SendAsync(system, user, maxOutputTokens, null, ct);

    public Task<ModelReply> SearchAsync(string system, string user, int maxOutputTokens, int maxSearches, string? city, CancellationToken ct) =>
        SendAsync(system, user, maxOutputTokens, new SearchSpec(Math.Max(1, maxSearches), string.IsNullOrWhiteSpace(city) ? null : city.Trim()), ct);

    private async Task<ModelReply> SendAsync(string system, string user, int maxOutputTokens, SearchSpec? search, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, new Uri(baseUri, Path))
            {
                Content = new StringContent(JsonSerializer.Serialize(Body(system, user, maxOutputTokens, search), RequestJson), Encoding.UTF8, "application/json"),
            };
            AddHeaders(req, key);
            using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseContentRead, cts.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return ModelReply.Fail(FailureOf(resp.StatusCode), ((int)resp.StatusCode).ToString(), sw.ElapsedMilliseconds);
            string json = await resp.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
            if (LooksLikeStream(json))
            {
                if (FinalOfStream(json) is not { } final) return ModelReply.Fail(ModelFailure.BadReply, "stream", sw.ElapsedMilliseconds);
                json = final;
            }
            using var doc = JsonDocument.Parse(json);
            var (text, i, o) = Parse(doc.RootElement);
            (IReadOnlyList<string> urls, int searches) si = search is null ? ([], 0) : SearchInfo(doc.RootElement);
            return string.IsNullOrWhiteSpace(text)
                ? ModelReply.Fail(ModelFailure.BadReply, "empty", sw.ElapsedMilliseconds)
                : new ModelReply(text.Trim(), ModelFailure.None, null, sw.ElapsedMilliseconds, i, o, search is null ? null : si.urls, si.searches);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return ModelReply.Fail(ModelFailure.Timeout, null, sw.ElapsedMilliseconds); }
        catch (OperationCanceledException) { return ModelReply.Fail(ModelFailure.Network, "cancelled", sw.ElapsedMilliseconds); }
        catch (HttpRequestException) { return ModelReply.Fail(ModelFailure.Network, null, sw.ElapsedMilliseconds); }
        catch (JsonException) { return ModelReply.Fail(ModelFailure.BadReply, "json", sw.ElapsedMilliseconds); }
    }

    private static ModelFailure FailureOf(HttpStatusCode c) => c switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => ModelFailure.Unauthorized,
        HttpStatusCode.NotFound => ModelFailure.NotFound,
        HttpStatusCode.TooManyRequests => ModelFailure.RateLimited,
        _ => ModelFailure.Server,
    };

    protected static int? IntOf(JsonElement el, params string[] path)
    {
        foreach (var p in path)
        {
            if (el.ValueKind != JsonValueKind.Object || !el.TryGetProperty(p, out el)) return null;
        }
        return el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out int v) ? v : null;
    }
}

/// <summary>OpenAI Responses API (<c>POST {base}/responses</c>), the writer of the evaluation (gpt-6-luna, effort low).</summary>
public sealed class OpenAiResponsesModel(HttpClient http, Uri baseUri, string model, string reasoning, string? key, TimeSpan timeout)
    : HttpTextModel(http, baseUri, model, reasoning, key, timeout)
{
    public override string SlotId => SlotIds.OpenAi;
    protected override string Path => "responses";

    /// <summary>
    /// The request streams (<c>"stream": true</c>: the corporate gateway refuses anything else, and OpenAI itself accepts both). The
    /// stream is read whole, then the <c>response</c> object of its last <c>response.completed</c> (or <c>response.incomplete</c>)
    /// event is parsed exactly like a plain reply.
    /// </summary>
    protected override string? FinalOfStream(string sse)
    {
        string? last = null;
        foreach (var raw in sse.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
            var data = line.AsSpan(5).Trim();
            if (data.Length == 0 || data[0] != '{') continue;
            try
            {
                using var d = JsonDocument.Parse(data.ToString());
                var r = d.RootElement;
                if (r.TryGetProperty("type", out var t) && t.GetString() is "response.completed" or "response.incomplete"
                    && r.TryGetProperty("response", out var resp) && resp.ValueKind == JsonValueKind.Object)
                    last = resp.GetRawText();
            }
            catch (JsonException) { }
        }
        return last;
    }

    protected override object Body(string system, string user, int maxOutputTokens, SearchSpec? search)
    {
        var body = new Dictionary<string, object?>
        {
            ["model"] = Model, ["instructions"] = system, ["store"] = false, ["stream"] = true, ["max_output_tokens"] = maxOutputTokens,
            ["input"] = new object[] { new { role = "user", content = new object[] { new { type = "input_text", text = user } } } },
            ["reasoning"] = new { effort = Reasoning == "off" ? "none" : Reasoning },
        };
        if (search is not null)
        {
            var loc = new Dictionary<string, object?> { ["type"] = "approximate" };
            if (search.City is not null) loc["city"] = search.City;
            body["tools"] = new object[] { new Dictionary<string, object?> { ["type"] = "web_search", ["user_location"] = loc } };
            body["include"] = new[] { "web_search_call.action.sources" };
        }
        return body;
    }

    protected override void AddHeaders(HttpRequestMessage req, string? key)
    {
        if (!string.IsNullOrEmpty(key)) req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + key);
    }

    protected override (string?, int?, int?) Parse(JsonElement root)
    {
        var sb = new StringBuilder();
        if (root.TryGetProperty("output", out var output) && output.ValueKind == JsonValueKind.Array)
            foreach (var item in output.EnumerateArray())
            {
                if (item.TryGetProperty("type", out var t) && t.GetString() != "message") continue;
                if (!item.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array) continue;
                foreach (var part in content.EnumerateArray())
                    if (part.TryGetProperty("type", out var pt) && pt.GetString() == "output_text" && part.TryGetProperty("text", out var tx) && tx.ValueKind == JsonValueKind.String)
                        sb.Append(tx.GetString());
            }
        if (sb.Length == 0 && root.TryGetProperty("output_text", out var ot) && ot.ValueKind == JsonValueKind.String) sb.Append(ot.GetString());
        return (sb.ToString(), IntOf(root, "usage", "input_tokens"), IntOf(root, "usage", "output_tokens"));
    }

    protected override (IReadOnlyList<string>, int) SearchInfo(JsonElement root)
    {
        var urls = new List<string>(); int searches = 0;
        if (root.TryGetProperty("output", out var output) && output.ValueKind == JsonValueKind.Array)
            foreach (var item in output.EnumerateArray())
            {
                string? type = item.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
                if (type == "web_search_call")
                {
                    searches++;
                    if (item.TryGetProperty("action", out var a) && a.ValueKind == JsonValueKind.Object && a.TryGetProperty("sources", out var src) && src.ValueKind == JsonValueKind.Array)
                        foreach (var s in src.EnumerateArray()) if (s.TryGetProperty("url", out var u) && u.ValueKind == JsonValueKind.String) urls.Add(u.GetString()!);
                }
                else if (type == "message" && item.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.Array)
                    foreach (var part in content.EnumerateArray())
                        if (part.TryGetProperty("annotations", out var an) && an.ValueKind == JsonValueKind.Array)
                            foreach (var x in an.EnumerateArray()) if (x.TryGetProperty("url", out var u) && u.ValueKind == JsonValueKind.String) urls.Add(u.GetString()!);
            }
        return (urls.Distinct().ToList(), searches);
    }
}

/// <summary>Anthropic Messages API (<c>POST {base}/messages</c>); reasoning "off" turns thinking off, anything else sets the effort.</summary>
public sealed class AnthropicMessagesModel(HttpClient http, Uri baseUri, string model, string reasoning, string? key, TimeSpan timeout)
    : HttpTextModel(http, baseUri, model, reasoning, key, timeout)
{
    public override string SlotId => SlotIds.Anthropic;
    protected override string Path => "messages";

    protected override object Body(string system, string user, int maxOutputTokens, SearchSpec? search)
    {
        var body = new Dictionary<string, object?>
        {
            ["model"] = Model, ["max_tokens"] = maxOutputTokens, ["system"] = system,
            ["messages"] = new object[] { new { role = "user", content = user } },
        };
        if (search is not null)
        {
            var loc = new Dictionary<string, object?> { ["type"] = "approximate" };
            if (search.City is not null) loc["city"] = search.City;
            body["tools"] = new object[] { new Dictionary<string, object?> { ["type"] = SearchTool, ["name"] = "web_search", ["max_uses"] = search.MaxUses, ["user_location"] = loc } };
        }
        if (Reasoning == "off") body["thinking"] = new { type = "disabled" };
        else body["output_config"] = new { effort = Reasoning };
        return body;
    }

    protected override void AddHeaders(HttpRequestMessage req, string? key)
    {
        req.Headers.TryAddWithoutValidation("anthropic-version", "2023-06-01");
        if (!string.IsNullOrEmpty(key)) req.Headers.TryAddWithoutValidation("x-api-key", key);
    }

    protected override (string?, int?, int?) Parse(JsonElement root)
    {
        var sb = new StringBuilder();
        if (root.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.Array)
            foreach (var part in content.EnumerateArray())
                if (part.TryGetProperty("type", out var pt) && pt.GetString() == "text" && part.TryGetProperty("text", out var tx) && tx.ValueKind == JsonValueKind.String)
                    sb.Append(tx.GetString());
        return (sb.ToString(), IntOf(root, "usage", "input_tokens"), IntOf(root, "usage", "output_tokens"));
    }

    protected override (IReadOnlyList<string>, int) SearchInfo(JsonElement root)
    {
        var urls = new List<string>(); int searches = 0;
        if (root.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.Array)
            foreach (var b in content.EnumerateArray())
            {
                string? type = b.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
                if (type == "server_tool_use") searches++;
                else if (type == "web_search_tool_result" && b.TryGetProperty("content", out var c) && c.ValueKind == JsonValueKind.Array)
                    foreach (var r in c.EnumerateArray()) if (r.TryGetProperty("url", out var u) && u.ValueKind == JsonValueKind.String) urls.Add(u.GetString()!);
            }
        return (urls.Distinct().ToList(), searches);
    }
}

public static class TextModels
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(25);

    /// <summary>Longer time-out of a search request (the evaluation measured 12 to 14 s for Haiku, 45 to 56 s for luna).</summary>
    public static readonly TimeSpan SearchTimeout = TimeSpan.FromSeconds(90);

    /// <summary>
    /// The model of the research slot with its built-in web search, or null when the slot is off or incomplete. Thinking is forced off
    /// for Anthropic (Haiku at low effort with the newer search tool failed in the evaluation) and low for OpenAI (none looped for 842 s).
    /// </summary>
    public static ISearchModel? CreateSearch(EndpointStore store, string slotId, HttpClient http, TimeSpan? timeout = null)
    {
        if (!SlotIds.IsText(slotId)) return null;
        var s = store.Config.Slot(slotId);
        if (!s.Enabled || string.IsNullOrWhiteSpace(s.Model)) return null;
        var uri = EndpointAddress.Normalize(s.Address);
        if (uri is null) return null;
        string? key = store.GetKey(slotId);
        return slotId == SlotIds.OpenAi
            ? new OpenAiResponsesModel(http, uri, s.Model!, "low", key, timeout ?? SearchTimeout)
            : new AnthropicMessagesModel(http, uri, s.Model!, "off", key, timeout ?? SearchTimeout);
    }

    /// <summary>The model object of a text slot, or null when the slot is off, has no valid address or no model name.</summary>
    public static ITextModel? Create(EndpointStore store, string slotId, HttpClient http, TimeSpan? timeout = null)
    {
        if (!SlotIds.IsText(slotId)) return null;
        var s = store.Config.Slot(slotId);
        if (!s.Enabled || string.IsNullOrWhiteSpace(s.Model)) return null;
        var uri = EndpointAddress.Normalize(s.Address);
        if (uri is null) return null;
        string? key = store.GetKey(slotId);
        return slotId == SlotIds.OpenAi
            ? new OpenAiResponsesModel(http, uri, s.Model!, s.Reasoning, key, timeout ?? DefaultTimeout)
            : new AnthropicMessagesModel(http, uri, s.Model!, s.Reasoning, key, timeout ?? DefaultTimeout);
    }
}

/// <summary>The Test button of a slot (plan 4.11): a tiny real call for a hosted slot, <c>GET /health</c> for the GPU server.</summary>
public static class EndpointTester
{
    public sealed record Result(bool Ok, ModelFailure Failure, long Millis, string? Detail);

    public static async Task<Result> TestAsync(EndpointStore store, string slotId, HttpClient http, CancellationToken ct, TimeSpan? timeout = null)
    {
        var s = store.Config.Slot(slotId);
        if (slotId == SlotIds.Gpu) return await TestGpuAsync(s, store.GetKey(slotId), http, ct, timeout ?? TimeSpan.FromSeconds(4)).ConfigureAwait(false);
        // a test works even when the slot is switched off: the host tries it before switching it on
        var uri = EndpointAddress.Normalize(s.Address);
        if (uri is null || string.IsNullOrWhiteSpace(s.Model)) return new Result(false, ModelFailure.NotConfigured, 0, null);
        string? key = store.GetKey(slotId);
        ITextModel m = slotId == SlotIds.OpenAi
            ? new OpenAiResponsesModel(http, uri, s.Model!, s.Reasoning, key, timeout ?? TimeSpan.FromSeconds(20))
            : new AnthropicMessagesModel(http, uri, s.Model!, s.Reasoning, key, timeout ?? TimeSpan.FromSeconds(20));
        var r = await m.CompleteAsync("You are a connection test. Answer with the single word ok.", "ping", 64, ct).ConfigureAwait(false);
        return new Result(r.Ok, r.Failure, r.Millis, r.Detail);
    }

    private static async Task<Result> TestGpuAsync(EndpointSlot s, string? key, HttpClient http, CancellationToken ct, TimeSpan timeout)
    {
        var uri = EndpointAddress.Normalize(s.Address, allowLanHttp: true);
        if (uri is null) return new Result(false, ModelFailure.NotConfigured, 0, null);
        var sw = Stopwatch.StartNew();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, new Uri(uri, "health"));
            if (!string.IsNullOrEmpty(key)) req.Headers.TryAddWithoutValidation("X-PE-Key", key);
            using var resp = await http.SendAsync(req, cts.Token).ConfigureAwait(false);
            return resp.IsSuccessStatusCode
                ? new Result(true, ModelFailure.None, sw.ElapsedMilliseconds, null)
                : new Result(false, resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden ? ModelFailure.Unauthorized : ModelFailure.Server, sw.ElapsedMilliseconds, ((int)resp.StatusCode).ToString());
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new Result(false, ModelFailure.Timeout, sw.ElapsedMilliseconds, null); }
        catch (OperationCanceledException) { return new Result(false, ModelFailure.Network, sw.ElapsedMilliseconds, "cancelled"); }
        catch (HttpRequestException) { return new Result(false, ModelFailure.Network, sw.ElapsedMilliseconds, null); }
    }
}
