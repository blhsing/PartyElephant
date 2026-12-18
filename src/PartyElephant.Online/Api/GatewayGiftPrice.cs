using System.Text;
using System.Text.Json;
using PartyElephant.Core;
using PartyElephant.Core.Broadcast;

namespace PartyElephant.Online.Api;

/// <summary>
/// Gift price lookups for the party laptop (POST /api/online/host/gift-price): the photo goes to the model gateway's
/// Responses API and the items come back. The gateway is this installation's configuration, never code:
/// <c>Gateway:Url</c> (and optional <c>Gateway:Key</c>) in secrets.json. On Azure there is no Gateway:Url here: the named
/// client "gateway" is the intranet bridge's, and the bridge agent on aiservices calls the Gateway:Url configured on it
/// (the same way ImageEditor's pods reach Azure through the gateway proxy, reversed: the agent reaches out to Azure and
/// Azure sends the lookup back over the link). Without either, the route answers notConfigured.
/// </summary>
public sealed class GatewayGiftPrice(IHttpClientFactory httpFactory, IConfiguration config, ILogger<GatewayGiftPrice> log)
{
    public const string HttpClientName = "gateway";

    /// <summary>Configured here (direct) or reachable over the intranet bridge.</summary>
    public bool Configured => GatewayUrl is not null
        || !string.IsNullOrEmpty(config["Bridge:Key"])
        || string.Equals(config["Bridge:Enabled"], "true", StringComparison.OrdinalIgnoreCase);

    private string? GatewayUrl => config["Gateway:Url"] is { Length: > 0 } u ? u.Trim().TrimEnd('/') + "/" : null;

    public sealed record Result(bool Ok, IReadOnlyList<PriceCandidate> Items, string? Error, int Status);

    public async Task<Result> PriceAsync(string model, string effort, string imageBase64, CancellationToken ct)
    {
        if (!Configured) return new Result(false, [], "notConfigured", 503);
        var body = GiftPriceModel.ResponsesBody(model, effort, "data:image/jpeg;base64," + imageBase64);
        using var req = new HttpRequestMessage(HttpMethod.Post, (GatewayUrl ?? "http://gateway.invalid/v1/") + "responses")
        {
            Content = new StringContent(JsonSerializer.Serialize(body, CoreJson.Options), Encoding.UTF8, "application/json"),
        };
        if (config["Gateway:Key"] is { Length: > 0 } key) req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + key);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(110));
        try
        {
            using var resp = await httpFactory.CreateClient(HttpClientName).SendAsync(req, HttpCompletionOption.ResponseContentRead, timeout.Token);
            string text = await resp.Content.ReadAsStringAsync(timeout.Token);
            if (!resp.IsSuccessStatusCode)
            {
                log.LogWarning("gift price gateway answered {Status}", (int)resp.StatusCode);
                return new Result(false, [], (int)resp.StatusCode is 401 or 403 ? "auth" : (int)resp.StatusCode == 429 ? "capacity" : "gateway", (int)resp.StatusCode);
            }
            var trimmed = text.AsSpan().TrimStart();
            string? answer = trimmed.StartsWith("event:") || trimmed.StartsWith("data:")
                ? GiftPriceModel.ResponsesStreamText(text) : PlainText(text);
            var items = GiftPriceModel.ParseItems(answer);
            return items is null ? new Result(false, [], "schema", 502) : new Result(true, items, null, 200);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new Result(false, [], "timeout", 504); }
        catch (HttpRequestException ex)
        {
            log.LogWarning("gift price gateway unreachable: {Message}", ex.Message);
            return new Result(false, [], "unreachable", 502);
        }
    }

    private static string? PlainText(string json)
    {
        try { using var doc = JsonDocument.Parse(json); return GiftPriceModel.ResponsesText(doc.RootElement); }
        catch (JsonException) { return null; }
    }
}
