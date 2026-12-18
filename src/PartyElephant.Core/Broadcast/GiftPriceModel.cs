using System.Text.Json;

namespace PartyElephant.Core.Broadcast;

/// <summary>
/// The gift price model call shared by every provider (docs/GIFT_PRICE_PLAN.md): the prompt and JSON schema of
/// tools/gift-price (kept in step with prompt.md / schema.json there), the OpenAI Responses and Anthropic Messages
/// request bodies with the photo, and reading the items out of the model's JSON answer. The Codex harness path
/// (price.mjs) uses the same prompt and schema from its own files.
/// </summary>
public static class GiftPriceModel
{
    public const string Prompt = """
        The photo shows what came out of one wrapped gift at an office gift exchange in Taiwan. List every distinct product in it and estimate the usual retail price range of each one when new in Taiwan (PChome 24h, momo, Shopee TW, brand stores), in TWD. Rules:
        - One entry per product that is sold on its own.
        - A set or gift box sold as one product (a hand-cream trio in its box, a tea gift box, a LEGO set) is one entry priced as the set.
        - A multipack of identical products is one entry with `quantity` and the price per unit.
        - Accessories that come in the product's box (cable, case, manual, spare parts) are part of that product, not entries.
        - Ignore wrapping paper, ribbons, gift bags, cards, receipts, boxes the gift was packed in, people, hands and the background.
        - A gift card or voucher is priced at its face value if readable.
        - Names: short zh-TW (Taiwan wording) and English, with the brand only if it is visible.
        - If nothing is recognisable (still wrapped, blurry), return an empty `items` list.
        - `lowTwd` and `highTwd` are whole NT$ per unit; `confidence` (0 to 1) is how sure you are of the product and its price.
        Answer only with the JSON object. Do not run any commands or read any files; everything you need is in the photo.
        """;

    /// <summary>The structured-output schema (tools/gift-price/schema.json).</summary>
    public const string SchemaJson = """
        {"type":"object","additionalProperties":false,"required":["items"],"properties":{"items":{"type":"array","maxItems":12,"items":{"type":"object","additionalProperties":false,"required":["nameZh","nameEn","quantity","lowTwd","highTwd","confidence"],"properties":{"nameZh":{"type":"string","maxLength":16},"nameEn":{"type":"string","maxLength":32},"quantity":{"type":"integer","minimum":1,"maximum":20},"lowTwd":{"type":"integer"},"highTwd":{"type":"integer"},"confidence":{"type":"number","minimum":0,"maximum":1}}}}}}
        """;

    /// <summary>OpenAI Responses body: streamed (the corporate gateway refuses anything else), strict JSON schema output.</summary>
    public static object ResponsesBody(string model, string effort, string imageDataUri) => new Dictionary<string, object?>
    {
        ["model"] = model, ["instructions"] = Prompt, ["store"] = false, ["stream"] = true, ["max_output_tokens"] = 4000,
        ["reasoning"] = new { effort },
        ["input"] = new object[]
        {
            new
            {
                role = "user",
                content = new object[]
                {
                    new { type = "input_text", text = "Price the gift in this photo." },
                    new { type = "input_image", image_url = imageDataUri, detail = "high" },
                },
            },
        },
        ["text"] = new
        {
            format = new Dictionary<string, object?>
            {
                ["type"] = "json_schema", ["name"] = "gift_price", ["strict"] = true,
                ["schema"] = JsonDocument.Parse(SchemaJson).RootElement.Clone(),
            },
        },
    };

    /// <summary>Anthropic Messages body: the photo as base64, JSON-only answer (no structured output on that API).</summary>
    public static object MessagesBody(string model, string effort, string imageBase64)
    {
        var body = new Dictionary<string, object?>
        {
            ["model"] = model, ["max_tokens"] = 4000, ["system"] = Prompt,
            ["messages"] = new object[]
            {
                new
                {
                    role = "user",
                    content = new object[]
                    {
                        new { type = "image", source = new { type = "base64", media_type = "image/jpeg", data = imageBase64 } },
                        new { type = "text", text = "Price the gift in this photo. Answer only with the JSON object." },
                    },
                },
            },
        };
        if (effort == "minimal") body["thinking"] = new { type = "disabled" };
        else body["output_config"] = new { effort };
        return body;
    }

    /// <summary>The items of a model answer (the JSON object, possibly fenced); null when it does not parse.</summary>
    public static List<PriceCandidate>? ParseItems(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        int start = text.IndexOf('{'), end = text.LastIndexOf('}');
        if (start < 0 || end <= start) return null;
        try
        {
            using var doc = JsonDocument.Parse(text[start..(end + 1)]);
            if (!doc.RootElement.TryGetProperty("items", out var arr) || arr.ValueKind != JsonValueKind.Array) return null;
            var items = new List<PriceCandidate>();
            foreach (var it in arr.EnumerateArray())
                items.Add(new PriceCandidate(NameZh(it), Str(it, "nameEn"), Int(it, "quantity") ?? 1,
                    Int(it, "lowTwd") ?? 0, Int(it, "highTwd") ?? 0,
                    it.TryGetProperty("confidence", out var c) && c.ValueKind == JsonValueKind.Number ? c.GetDouble() : 0));
            return items;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>The answer text of a Responses reply object (streamed or plain), or null.</summary>
    public static string? ResponsesText(JsonElement root)
    {
        var sb = new System.Text.StringBuilder();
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
        return sb.Length > 0 ? sb.ToString() : null;
    }

    /// <summary>The answer text of a streamed Responses reply (the last response.completed event), or null.</summary>
    public static string? ResponsesStreamText(string sse)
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
                    && r.TryGetProperty("response", out var resp) && resp.ValueKind == JsonValueKind.Object
                    && ResponsesText(resp) is { } text)
                    last = text;
            }
            catch (JsonException) { }
        }
        return last;
    }

    /// <summary>The answer text of an Anthropic Messages reply, or null.</summary>
    public static string? MessagesText(JsonElement root)
    {
        var sb = new System.Text.StringBuilder();
        if (root.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.Array)
            foreach (var part in content.EnumerateArray())
                if (part.TryGetProperty("type", out var pt) && pt.GetString() == "text" && part.TryGetProperty("text", out var tx) && tx.ValueKind == JsonValueKind.String)
                    sb.Append(tx.GetString());
        return sb.Length > 0 ? sb.ToString() : null;
    }

    // Some models (the Muse path does not enforce the schema) answer nameZhTw instead of nameZh.
    private static string? NameZh(JsonElement e) => Str(e, "nameZh") ?? Str(e, "nameZhTw") ?? Str(e, "nameZhTW") ?? Str(e, "name_zh");
    private static string? Str(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static int? Int(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : null;
}
