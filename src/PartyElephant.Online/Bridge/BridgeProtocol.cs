using System.Text.RegularExpressions;

namespace PartyElephant.Online.Bridge;

/// <summary>
/// The intranet bridge (docs/AZURE_GAME_SERVER_PLAN.md, work items 3 and 5; docs/INTRANET_BRIDGE.md): the online game runs on Azure
/// (PartyElephant.Cloud), but DirectoryLookup (TMC sign-in) and Qwen3-TTS (host voices) are only reachable on the intranet. The
/// bridge agent on aiservices (this app with <c>Online:Mode=bridge</c>) opens the link OUTWARD, as the internet tunnel always has
/// (aiservices can only connect out, through Skyhigh, which strips WebSocket upgrades: the HTTP transport of
/// <see cref="Tmc.InternetTunnel.HttpTunnelProtocol"/>), to <c>{Azure}/PartyElephant/_bridge/_tunnel/...</c>. Over each link
/// connection the Azure side is the HTTP/2 CLIENT and the agent's Kestrel the server, exactly as the tunnel carries the game today,
/// so Azure sends requests to the agent. The agent serves only the routes below; it adds the Directory and TTS keys itself, so those
/// keys never leave aiservices.
/// Shared by both ends (the Cloud app references this project).
/// </summary>
public static class BridgeProtocol
{
    /// <summary>The link's endpoints at the Azure front, under its path base: <c>{base}/_bridge/_tunnel/connect</c> and
    /// <c>{base}/_bridge/_tunnel/http/...</c> (the tunnel's own paths behind this prefix, so the unchanged tunnel client connects).</summary>
    public const string LinkPrefix = "/_bridge";
    /// <summary>On every request over the link: the link key (the agent's <c>Internet:Key</c>, Azure's <c>Bridge:Key</c>).</summary>
    public const string KeyHeader = "X-Bridge-Key";

    /// <summary>POST: DirectoryLookup <c>/directory/v1/verify</c> (the agent adds <c>Authorization: Bearer {Directory:Key}</c>).</summary>
    public const string DirectoryVerify = "/bridge/directory/verify";
    /// <summary>GET: DirectoryLookup <c>/directory/v1/health</c> (no credentials).</summary>
    public const string DirectoryHealth = "/bridge/directory/health";
    /// <summary>POST: the model gateway's Responses API (gift price lookups; the agent adds <c>Authorization: Bearer {Gateway:Key}</c>
    /// when one is configured on it, and calls the <c>Gateway:Url</c> configured there).</summary>
    public const string GatewayResponses = "/bridge/gateway/responses";
    /// <summary>POST: Qwen3-TTS <c>/v1/audio/speech</c> (the agent adds <c>Authorization: Bearer {Tts:Key}</c>).</summary>
    public const string TtsSpeech = "/bridge/tts/speech";
    /// <summary>GET: Qwen3-TTS <c>/health</c> (no credentials; the admin health line's live check).</summary>
    public const string TtsHealth = "/bridge/tts/health";
    /// <summary>GET: the agent's state (the Azure health line's round trip).</summary>
    public const string Ping = "/bridge/ping";
    /// <summary>WebSocket (HTTP/2): the TV relay's wishes, agent → Azure: <c>{"langs":["zh-TW","en"]}</c> on change and every 15 s.</summary>
    public const string TvControl = "/bridge/tv/control";
    /// <summary>WebSocket (HTTP/2) <c>?lang=</c>: one TV feed, Azure → agent, the game's <c>/online/ws?role=tv</c> messages as they are.</summary>
    public const string TvFeed = "/bridge/tv/feed";

    /// <summary>Body limits (request, answer) per route.</summary>
    public const int MaxDirectoryRequest = 16 * 1024, MaxDirectoryAnswer = 256 * 1024;
    public const int MaxTtsRequest = 16 * 1024 * 1024, MaxTtsAnswer = 32 * 1024 * 1024;
    /// <summary>Gift price: a <=1024 px JPEG as a data URI in, a small JSON answer (streamed) out.</summary>
    public const int MaxGatewayRequest = 8 * 1024 * 1024, MaxGatewayAnswer = 4 * 1024 * 1024;
    /// <summary>Largest TV message relayed (a full view of every player).</summary>
    public const int MaxTvMessage = 4 * 1024 * 1024;

    /// <summary>
    /// The bridge route for a request of the Azure side's named <see cref="System.Net.Http.HttpClient"/>: <c>"directory"</c> and
    /// <c>"tts"</c> call the services' usual absolute URLs; the host is ignored and only the allow-listed method and path map to a
    /// route. Null: not allowed (answered 404 on Azure without using the link).
    /// </summary>
    public static string? MapRoute(string client, string method, string? path)
    {
        path = (path ?? "").TrimEnd('/');
        bool post = string.Equals(method, "POST", StringComparison.OrdinalIgnoreCase), get = string.Equals(method, "GET", StringComparison.OrdinalIgnoreCase);
        return client switch
        {
            "directory" when post && path.EndsWith("/directory/v1/verify", StringComparison.OrdinalIgnoreCase) => DirectoryVerify,
            "directory" when get && path.EndsWith("/directory/v1/health", StringComparison.OrdinalIgnoreCase) => DirectoryHealth,
            "tts" when post && path.EndsWith("/v1/audio/speech", StringComparison.OrdinalIgnoreCase) => TtsSpeech,
            "tts" when get && path.EndsWith("/health", StringComparison.OrdinalIgnoreCase) => TtsHealth,
            "gateway" when post && path.EndsWith("/responses", StringComparison.OrdinalIgnoreCase) => GatewayResponses,
            _ => null,
        };
    }

    private static readonly Regex LangPattern = new("^[A-Za-z]{2,3}(-[A-Za-z0-9]{2,8})?$", RegexOptions.CultureInvariant);

    /// <summary>A TV feed's language as the page asks for it (<c>zh-TW</c>, <c>en</c>); anything else is "" (the game's default).</summary>
    public static string NormalizeLang(string? lang) => lang is { Length: > 0 and <= 12 } && LangPattern.IsMatch(lang) ? lang : "";
}
