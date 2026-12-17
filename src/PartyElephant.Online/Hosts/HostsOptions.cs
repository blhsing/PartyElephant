using System.Net;
using PartyElephant.Core.Broadcast;

namespace PartyElephant.Online.Hosts;

/// <summary>
/// Where the online hosts get their voice and words. Read from the service's configuration and the ProgramData
/// <c>secrets.json</c> (<c>Tts:Key</c>, <c>Writer:*</c>; never DPAPI, never shown or logged):
/// <list type="bullet">
/// <item><c>Tts:Url</c> (default <see cref="DefaultTtsUrl"/>), <c>Tts:Key</c> (the "Qwen3-TTS speech service key (PartyElephant)" for <c>/v1/audio/speech</c>);</item>
/// <item><c>Hosts:CacheDir</c> (default <c>{data}\speech</c>), <c>Hosts:CacheMaxMb</c>, <c>Hosts:VoicesPath</c>, <c>Hosts:EvergreenPath</c>
/// (default <c>{app}\data\voices.json</c>, <c>evergreen.json</c> and <c>refs\</c>: copies of <c>game/data</c> and <c>tools/broadcast-service/refs</c>, shipped by this project), <c>Hosts:Voice:PlayByPlay</c>,
/// <c>Hosts:Voice:Colour</c> (default: the catalogue's), <c>Hosts:CallDeadline</c>, <c>Hosts:LineDeadline</c> (seconds);</item>
/// <item><c>Writer:Provider</c> (<c>openai</c> or <c>anthropic</c>), <c>Writer:Address</c>, <c>Writer:Model</c>, <c>Writer:Reasoning</c>,
/// <c>Writer:Key</c>, <c>Writer:Proxy</c> (default <see cref="DefaultProxy"/>; empty = direct).</item>
/// </list>
/// </summary>
public sealed record HostsOptions
{
    public const string DefaultTtsUrl = "http://172.16.6.62:8190";
    public const string DefaultProxy = "http://192.9.200.22:9090";
    /// <summary>The host's named HttpClient for the speech service (on Azure the intranet bridge's; <c>Tts:Key</c> is then not set
    /// there: the bridge's aiservices end adds it).</summary>
    public const string TtsHttpClientName = "tts";

    public string TtsUrl { get; init; } = DefaultTtsUrl;
    public string? TtsKey { get; init; }
    /// <summary>The speech key is added by the intranet bridge's aiservices end (Azure: <c>Bridge:Enabled</c> or <c>Bridge:Key</c>), so no
    /// <see cref="TtsKey"/> here is expected; the admin health then reports the key as held by the bridge, not missing.</summary>
    public bool TtsKeyOnBridge { get; init; }
    public string CacheDir { get; init; } = "speech";
    public long CacheMaxBytes { get; init; } = 2L << 30;
    public string VoicesPath { get; init; } = "";
    public string EvergreenPath { get; init; } = "";
    /// <summary>The hosts' reference clips and <c>manifest.json</c> (the clone route needs them with every request).</summary>
    public string RefsDir { get; init; } = "";
    public string? PlayByPlayVoice { get; init; }
    public string? ColourVoice { get; init; }

    /// <summary>A named play-by-play call not cached yet waits this long for its live clip (then the nameless variant, or nothing).</summary>
    public double CallDeadline { get; init; } = 2.5;

    /// <summary>Any other line not cached yet (banter, the ranking and podium lines) waits this long.</summary>
    public double LineDeadline { get; init; } = 6;

    public string WriterProvider { get; init; } = SlotIds.OpenAi;
    public string? WriterAddress { get; init; }
    public string? WriterModel { get; init; }
    public string WriterReasoning { get; init; } = "low";
    public string? WriterKey { get; init; }
    public string? WriterProxy { get; init; } = DefaultProxy;

    /// <summary>The writer can be switched on: a model and a key are configured.</summary>
    public bool WriterConfigured => !string.IsNullOrWhiteSpace(WriterModel) && !string.IsNullOrWhiteSpace(WriterKey);

    /// <param name="get">The configuration lookup (e.g. <c>k =&gt; configuration[k]</c>, with secrets.json among the sources).</param>
    /// <param name="dataDir">The service's ProgramData folder.</param>
    /// <param name="appDir">The folder of the service binary (voices.json and evergreen.json under <c>data\</c>).</param>
    public static HostsOptions From(Func<string, string?> get, string dataDir, string? appDir = null)
    {
        appDir ??= AppContext.BaseDirectory;
        string? S(string k) => get(k) is { } v && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;
        double D(string k, double d) => double.TryParse(S(k), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v) && v > 0 ? v : d;
        string provider = S("Writer:Provider")?.ToLowerInvariant() is SlotIds.Anthropic ? SlotIds.Anthropic : SlotIds.OpenAi;
        var defaults = new EndpointConfig();
        return new HostsOptions
        {
            TtsUrl = S("Tts:Url") ?? DefaultTtsUrl,
            TtsKey = S("Tts:Key"),
            TtsKeyOnBridge = string.Equals(S("Bridge:Enabled"), "true", StringComparison.OrdinalIgnoreCase) || S("Bridge:Key") is not null,
            CacheDir = S("Hosts:CacheDir") ?? Path.Combine(dataDir, "speech"),
            CacheMaxBytes = (long)(D("Hosts:CacheMaxMb", 2048) * 1024 * 1024),
            VoicesPath = S("Hosts:VoicesPath") ?? Path.Combine(appDir, "data", "voices.json"),
            EvergreenPath = S("Hosts:EvergreenPath") ?? Path.Combine(appDir, "data", "evergreen.json"),
            RefsDir = S("Hosts:RefsDir") ?? Path.Combine(appDir, "data", "refs"),
            PlayByPlayVoice = S("Hosts:Voice:PlayByPlay"),
            ColourVoice = S("Hosts:Voice:Colour"),
            CallDeadline = D("Hosts:CallDeadline", 2.5),
            LineDeadline = D("Hosts:LineDeadline", 6),
            WriterProvider = provider,
            WriterAddress = S("Writer:Address") ?? defaults.Slot(provider).Address,
            WriterModel = S("Writer:Model") ?? defaults.Slot(provider).Model,
            WriterReasoning = Reasoning.Clean(S("Writer:Reasoning"), defaults.Slot(provider).Reasoning),
            WriterKey = S("Writer:Key"),
            WriterProxy = get("Writer:Proxy") is { } p ? (string.IsNullOrWhiteSpace(p) ? null : p.Trim()) : DefaultProxy,
        };
    }

    /// <summary>The writer's HTTP client: through the outbound proxy unless none is set.</summary>
    public HttpClient WriterHttp()
    {
        var handler = new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) };
        if (!string.IsNullOrWhiteSpace(WriterProxy)) { handler.Proxy = new WebProxy(WriterProxy); handler.UseProxy = true; }
        else handler.UseProxy = false;
        return new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
    }

    /// <summary>The writer's model (null when not configured). The key goes straight into the request header, never anywhere else.</summary>
    public ITextModel? WriterModelFor(HttpClient http)
    {
        if (!WriterConfigured || EndpointAddress.Normalize(WriterAddress) is not { } uri) return null;
        return WriterProvider == SlotIds.Anthropic
            ? new AnthropicMessagesModel(http, uri, WriterModel!, WriterReasoning, WriterKey, TextModels.DefaultTimeout)
            : new OpenAiResponsesModel(http, uri, WriterModel!, WriterReasoning, WriterKey, TextModels.DefaultTimeout);
    }

    /// <summary>No key in the text form (records print every property otherwise).</summary>
    public override string ToString() =>
        $"HostsOptions {{ TtsUrl = {TtsUrl}, TtsKey = {(TtsKey is null ? "none" : "set")}, CacheDir = {CacheDir}, Writer = {WriterProvider}/{WriterModel}, WriterKey = {(WriterKey is null ? "none" : "set")}, Proxy = {WriterProxy ?? "none"} }}";
}
