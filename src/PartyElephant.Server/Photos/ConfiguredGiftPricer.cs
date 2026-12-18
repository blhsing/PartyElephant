using System.Text;
using System.Text.Json;
using PartyElephant.Core;
using PartyElephant.Core.Broadcast;

namespace PartyElephant.Server.Photos;

/// <summary>
/// Gift price lookups by the host menu's model settings (endpoints.json, re-read for every lookup so a change in the
/// dialog applies at once): the Codex harness on this machine, a text endpoint slot direct from here, or the online
/// service's host API (which calls the model gateway configured on that service, reached through Azure and the
/// intranet bridge; this laptop sends only its host key). Nothing about a particular installation is in the code:
/// addresses, keys and the provider choice all come from the settings files.
/// </summary>
public sealed class ConfiguredGiftPricer(
    EndpointStore store, IGiftPricer codex, Func<string> onlineBaseUrl, Func<string?> hostKey, ILogger log, HttpClient? http = null) : IGiftPricer
{
    public const string ProblemNotConfigured = "price.notConfigured";
    public const string ProblemNoHostKey = "price.noHostKey";

    private static readonly HttpClient Shared = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5), ConnectTimeout = TimeSpan.FromSeconds(6) })
    { Timeout = Timeout.InfiniteTimeSpan };
    private HttpClient Http => http ?? Shared;

    /// <summary>The current gift price settings (the file is re-read: the TV dialog may have just saved).</summary>
    public GiftPriceSettings Settings { get { store.Reload(); return store.Config.GiftPrice; } }

    public string? Check()
    {
        store.Reload();
        var cfg = store.Config;
        return cfg.GiftPrice.Provider switch
        {
            GiftPriceProviders.Codex => codex.Check(),
            GiftPriceProviders.Online => string.IsNullOrEmpty(hostKey()) ? ProblemNoHostKey : null,
            var slot => cfg.Slot(slot).Enabled && EndpointAddress.Normalize(cfg.Slot(slot).Address) is not null ? null : ProblemNotConfigured,
        };
    }

    public async Task<PriceLookup> PriceAsync(string imagePath, string model, string effort, TimeSpan timeout, CancellationToken ct)
    {
        store.Reload();
        var cfg = store.Config;
        var s = cfg.GiftPrice;
        if (s.Provider == GiftPriceProviders.Codex) return await codex.PriceAsync(imagePath, s.Model, s.Effort, timeout, ct);
        byte[] image;
        try { image = await File.ReadAllBytesAsync(imagePath, ct); }
        catch (Exception ex) { return PriceLookup.Fail("exec", ex.Message); }
        string base64 = Convert.ToBase64String(image);
        return s.Provider == GiftPriceProviders.Online
            ? await OnlineAsync(s, base64, timeout, ct)
            : await SlotAsync(cfg, s, base64, timeout, ct);
    }

    /// <summary>The online service's host API (Azure front by default): {model, effort, image} -> {ok, items}.</summary>
    private async Task<PriceLookup> OnlineAsync(GiftPriceSettings s, string base64, TimeSpan timeout, CancellationToken ct)
    {
        if (hostKey() is not { Length: > 0 } key) return PriceLookup.Fail("auth", ProblemNoHostKey);
        var body = JsonSerializer.Serialize(new { model = s.Model, effort = s.Effort, image = base64 }, CoreJson.Options);
        using var req = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(onlineBaseUrl()), "api/online/host/gift-price"))
        { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        req.Headers.Add("X-PE-Host-Key", key);
        req.Headers.Add("X-PE", "1");
        var (status, text, kind) = await SendAsync(req, timeout, ct);
        if (kind is not null) return PriceLookup.Fail(kind, status?.ToString() ?? kind);
        try
        {
            using var doc = JsonDocument.Parse(text!);
            var r = doc.RootElement;
            if (r.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True
                && GiftPriceModel.ParseItems(r.GetRawText()) is { } items)
                return new PriceLookup(true, items, Log: text);
            string error = r.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() ?? "exec" : "exec";
            return new PriceLookup(false, [], error is "auth" or "capacity" or "timeout" or "schema" ? error : "exec", error, text);
        }
        catch (JsonException ex) { return PriceLookup.Fail("schema", ex.Message); }
    }

    /// <summary>A text endpoint slot direct from this laptop (its address and key; the gift price model and effort).</summary>
    private async Task<PriceLookup> SlotAsync(EndpointConfig cfg, GiftPriceSettings s, string base64, TimeSpan timeout, CancellationToken ct)
    {
        var slot = cfg.Slot(s.Provider);
        if (!slot.Enabled || EndpointAddress.Normalize(slot.Address) is not { } uri)
            return PriceLookup.Fail("exec", ProblemNotConfigured);
        bool openAi = s.Provider == SlotIds.OpenAi;
        object body = openAi
            ? GiftPriceModel.ResponsesBody(s.Model, s.Effort, "data:image/jpeg;base64," + base64)
            : GiftPriceModel.MessagesBody(s.Model, s.Effort, base64);
        using var req = new HttpRequestMessage(HttpMethod.Post, new Uri(uri, openAi ? "responses" : "messages"))
        { Content = new StringContent(JsonSerializer.Serialize(body, CoreJson.Options), Encoding.UTF8, "application/json") };
        if (store.GetKey(s.Provider) is { Length: > 0 } key)
        {
            if (openAi) req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + key);
            else req.Headers.TryAddWithoutValidation("x-api-key", key);
        }
        if (!openAi) req.Headers.TryAddWithoutValidation("anthropic-version", "2023-06-01");
        var (status, text, kind) = await SendAsync(req, timeout, ct);
        if (kind is not null) return PriceLookup.Fail(kind, status?.ToString() ?? kind);
        string? answer;
        var trimmed = text!.AsSpan().TrimStart();
        if (trimmed.StartsWith("event:") || trimmed.StartsWith("data:")) answer = GiftPriceModel.ResponsesStreamText(text);
        else
        {
            try
            {
                using var doc = JsonDocument.Parse(text);
                answer = openAi ? GiftPriceModel.ResponsesText(doc.RootElement) : GiftPriceModel.MessagesText(doc.RootElement);
            }
            catch (JsonException ex) { return PriceLookup.Fail("schema", ex.Message); }
        }
        return GiftPriceModel.ParseItems(answer) is { } items
            ? new PriceLookup(true, items, Log: answer)
            : PriceLookup.Fail("schema", "no items in the model answer");
    }

    /// <summary>One POST with the lookup timeout; kind null = an HTTP answer came back (any status).</summary>
    private async Task<(int? Status, string? Text, string? Kind)> SendAsync(HttpRequestMessage req, TimeSpan timeout, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try
        {
            using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseContentRead, cts.Token);
            string text = await resp.Content.ReadAsStringAsync(cts.Token);
            if (resp.IsSuccessStatusCode) return ((int)resp.StatusCode, text, null);
            log.LogWarning("gift price lookup answered {Status}", (int)resp.StatusCode);
            string kind = (int)resp.StatusCode switch { 401 or 403 => "auth", 429 or 503 => "capacity", _ => "exec" };
            return ((int)resp.StatusCode, text, kind);
        }
        catch (OperationCanceledException) { return (null, null, ct.IsCancellationRequested ? "cancelled" : "timeout"); }
        catch (HttpRequestException ex) { log.LogWarning("gift price lookup unreachable: {Message}", ex.Message); return (null, null, "exec"); }
    }
}
