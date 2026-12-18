namespace PartyElephant.Core.Broadcast;

/// <summary>The three model endpoint slots of plan 4.11. The ids are the strings written to endpoints.json.</summary>
public static class SlotIds
{
    public const string Anthropic = "anthropic", OpenAi = "openai", Gpu = "gpu";
    public static readonly string[] All = [Anthropic, OpenAi, Gpu];
    /// <summary>Slots that can write text (banter, research). The GPU server speaks; it has no text call yet.</summary>
    public static readonly string[] Text = [OpenAi, Anthropic];
    public static bool IsText(string? id) => id is Anthropic or OpenAi;
}

/// <summary>How hard the model thinks. "off" = no reasoning where the API allows it.</summary>
public static class Reasoning
{
    public static readonly string[] All = ["off", "low", "medium", "high"];
    public static string Clean(string? r, string fallback) => r is not null && All.Contains(r.Trim().ToLowerInvariant()) ? r.Trim().ToLowerInvariant() : fallback;
}

/// <summary>
/// One endpoint slot as saved in endpoints.json. <see cref="ProtectedKey"/> is the API key encrypted with DPAPI for the
/// current Windows user (base64); the key itself is never in this record, in a log or in a message.
/// </summary>
public sealed record EndpointSlot
{
    public bool Enabled { get; init; }
    /// <summary>Base address: "https://api.openai.com/v1" (the call path is added), or the GPU server's "http://host:8700".</summary>
    public string? Address { get; init; }
    public string? Model { get; init; }
    public string Reasoning { get; init; } = "low";
    public string? ProtectedKey { get; init; }

    public bool HasKey => !string.IsNullOrEmpty(ProtectedKey);
}

/// <summary>
/// Party Elephant's own endpoint settings (its own file, independent of any other program): three slots, and which
/// text slot writes banter and which does research. Everything is off until the host switches a slot on.
/// </summary>
public sealed record EndpointConfig
{
    public EndpointSlot Anthropic { get; init; } = new() { Address = "https://api.anthropic.com/v1", Model = "claude-haiku-5-5", Reasoning = "off" };
    public EndpointSlot OpenAi { get; init; } = new() { Address = "https://api.openai.com/v1", Model = "gpt-6-luna", Reasoning = "low" };
    public EndpointSlot Gpu { get; init; } = new() { Reasoning = "off" };
    /// <summary>How gift price estimates are looked up (docs/GIFT_PRICE_PLAN.md): the Codex harness on this machine, one of the
    /// text slots above, or the online service (which reaches the model gateway on the intranet through the bridge).</summary>
    public GiftPriceSettings GiftPrice { get; init; } = new();
    /// <summary>Slot that writes banter (plan decision 15: gpt-6-luna at low effort).</summary>
    public string BanterSlot { get; init; } = SlotIds.OpenAi;
    /// <summary>Slot that does research (decision 15: Haiku 5.5 with web search).</summary>
    public string ResearchSlot { get; init; } = SlotIds.Anthropic;

    public EndpointSlot Slot(string id) => id switch
    {
        SlotIds.Anthropic => Anthropic,
        SlotIds.OpenAi => OpenAi,
        SlotIds.Gpu => Gpu,
        _ => throw new ArgumentException("unknown slot " + id),
    };

    public EndpointConfig With(string id, EndpointSlot slot) => id switch
    {
        SlotIds.Anthropic => this with { Anthropic = slot },
        SlotIds.OpenAi => this with { OpenAi = slot },
        SlotIds.Gpu => this with { Gpu = slot },
        _ => throw new ArgumentException("unknown slot " + id),
    };

    /// <summary>The slot that writes banter, or null when it is not a text slot, off, or has no address or model.</summary>
    public string? BanterWriter() => Ready(BanterSlot);

    public string? ResearchWriter() => Ready(ResearchSlot);

    private string? Ready(string id)
    {
        if (!SlotIds.IsText(id)) return null;
        var s = Slot(id);
        return s.Enabled && EndpointAddress.Normalize(s.Address) is not null && !string.IsNullOrWhiteSpace(s.Model) ? id : null;
    }

    public EndpointConfig Normalized()
    {
        static EndpointSlot Fix(EndpointSlot? s, string fallbackReasoning, bool gpu) => (s ?? new EndpointSlot()) with
        {
            Address = string.IsNullOrWhiteSpace(s?.Address) ? null : s!.Address!.Trim(),
            Model = string.IsNullOrWhiteSpace(s?.Model) ? null : s!.Model!.Trim(),
            Reasoning = Core.Broadcast.Reasoning.Clean(s?.Reasoning, fallbackReasoning),
            ProtectedKey = string.IsNullOrEmpty(s?.ProtectedKey) ? null : s!.ProtectedKey,
        };
        return this with
        {
            Anthropic = Fix(Anthropic, "off", false),
            OpenAi = Fix(OpenAi, "low", false),
            Gpu = Fix(Gpu, "off", true),
            GiftPrice = (GiftPrice ?? new GiftPriceSettings()).Normalized(),
            BanterSlot = SlotIds.IsText(BanterSlot) ? BanterSlot : SlotIds.OpenAi,
            ResearchSlot = SlotIds.IsText(ResearchSlot) ? ResearchSlot : SlotIds.Anthropic,
        };
    }
}

/// <summary>Where a gift price lookup runs: "codex" (the Codex SDK harness on the party laptop, the original path),
/// "openai" / "anthropic" (that endpoint slot's address and key, direct from the laptop), or "online" (the Party Elephant
/// online service's host API, which calls the model gateway configured on that service; the laptop needs only its host key).</summary>
public static class GiftPriceProviders
{
    public const string Codex = "codex", Online = "online";
    public static readonly string[] All = [Codex, SlotIds.OpenAi, SlotIds.Anthropic, Online];
    public static bool IsValid(string? id) => id is Codex or Online || SlotIds.IsText(id);
}

/// <summary>Gift price lookup settings (model settings in the host menu; saved in endpoints.json).</summary>
public sealed record GiftPriceSettings
{
    public string Provider { get; init; } = GiftPriceProviders.Codex;
    public string Model { get; init; } = GameSettings.DefaultGiftPriceModel;
    public string Effort { get; init; } = GameSettings.DefaultGiftPriceEffort;

    public GiftPriceSettings Normalized() => this with
    {
        Provider = GiftPriceProviders.IsValid(Provider?.Trim().ToLowerInvariant()) ? Provider!.Trim().ToLowerInvariant() : GiftPriceProviders.Codex,
        Model = string.IsNullOrWhiteSpace(Model) || Model.Trim().Length > 64 || Model.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_'))
            ? GameSettings.DefaultGiftPriceModel : Model.Trim(),
        Effort = Effort is "minimal" or "low" or "medium" or "high" ? Effort : GameSettings.DefaultGiftPriceEffort,
    };
}

/// <summary>Turns the typed address into a base URI. A key is only ever sent over https, or to this computer.</summary>
public static class EndpointAddress
{
    public static Uri? Normalize(string? text, bool allowLanHttp = false)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        text = text.Trim();
        if (!text.Contains("://", StringComparison.Ordinal)) text = (allowLanHttp ? "http://" : "https://") + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var u) || string.IsNullOrEmpty(u.Host)) return null;
        if (!string.IsNullOrEmpty(u.UserInfo)) return null;                 // no password in the address
        bool ok = u.Scheme == Uri.UriSchemeHttps || (u.Scheme == Uri.UriSchemeHttp && (u.IsLoopback || allowLanHttp));
        if (!ok) return null;
        return new UriBuilder(u) { Path = u.AbsolutePath.TrimEnd('/') + "/", Query = "", Fragment = "" }.Uri;
    }
}
