using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.Options;
using Tmc.InternetTunnel;

namespace PartyElephant.Online.Bridge;

/// <summary>
/// Settings of the bridge agent (section <c>Bridge</c>; the keys are the usual <c>Directory:Key</c>, <c>Tts:Key</c> and
/// <c>Internet:Key</c> from secrets.json). See <see cref="BridgeProtocol"/>.
/// </summary>
public sealed class BridgeAgentOptions
{
    public const string Section = "Bridge";
    /// <summary>The link's address at Azure. Default: <c>Internet:FrontUrl</c> + <c>_bridge</c>
    /// (https://test-officialwebsite.azurewebsites.net/PartyElephant/_bridge).</summary>
    public string? FrontUrl { get; set; }
    /// <summary>The public Azure site, for the TV view's speech clips (GET through <c>Internet:Proxy</c>). Default: <c>Internet:FrontUrl</c>.</summary>
    public string? PublicUrl { get; set; }
    /// <summary>TTS requests in flight to aiml03 at once (a shared production service: the rest wait).</summary>
    public int TtsConcurrency { get; set; } = 2;
    public double DirectoryTimeoutSeconds { get; set; } = 20;
    /// <summary>Model gateway calls in flight at once (gift price lookups).</summary>
    public int GatewayConcurrency { get; set; } = 2;
    public double GatewayTimeoutSeconds { get; set; } = 120;
    /// <summary>A TTS request (waiting for its turn included) ends after this long.</summary>
    public double TtsTimeoutSeconds { get; set; } = 180;
    /// <summary>Serve the intranet TV broadcast view (http://aiservices/PartyElephant/) fed from Azure.</summary>
    public bool TvRelay { get; set; } = true;
    public int TvMaxClients { get; set; } = 300;
    /// <summary>A language's feed is kept this long after its last TV left (or last tried to connect).</summary>
    public double TvLingerSeconds { get; set; } = 30;
}

/// <summary>
/// The bridge agent: <see cref="OnlineApp.Build"/> runs this instead of the game when <c>Online:Mode=bridge</c> (no game loop, no
/// sign-in, no player API, no admin). It keeps the link to Azure open (the tunnel client, <see cref="TunnelListener"/>, pointed at
/// <see cref="BridgeOptionsResolved.LinkUrl"/>) and serves:
/// <list type="bullet">
/// <item>over the link only: the allow-listed routes of <see cref="BridgeProtocol"/> (anything else 404; each request carries the link key);</item>
/// <item>on the local address (Online:Url, behind IIS at http://aiservices/PartyElephant/): the TV broadcast view (<see cref="TvRelay"/>)
///   and <c>/api/health</c>.</item>
/// </list>
/// The intranet services are called DIRECT (no proxy: aiservices' machine-wide proxy 403s intranet addresses).
/// </summary>
public static class BridgeAgent
{
    public static bool IsBridgeMode(IConfiguration config) =>
        string.Equals(config[$"{OnlineOptions.Section}:Mode"], "bridge", StringComparison.OrdinalIgnoreCase);

    public static WebApplication Build(WebApplicationBuilder builder)
    {
        var config = builder.Configuration;
        var services = builder.Services;
        var internetFront = config["Internet:FrontUrl"] ?? "";
        var bridge = config.GetSection(BridgeAgentOptions.Section).Get<BridgeAgentOptions>() ?? new BridgeAgentOptions();
        var linkUrl = !string.IsNullOrWhiteSpace(bridge.FrontUrl) ? bridge.FrontUrl.Trim()
            : internetFront.Length > 0 ? internetFront.TrimEnd('/') + BridgeProtocol.LinkPrefix : "";
        // the tunnel client connects to {link}/_tunnel/connect and {link}/_tunnel/http/...: the bridge's endpoints at Azure
        config["Internet:FrontUrl"] = linkUrl;
        var resolved = new BridgeOptionsResolved(bridge, linkUrl,
            PublicUrl: (bridge.PublicUrl ?? internetFront) is { Length: > 0 } pu ? pu.TrimEnd('/') + "/" : null,
            Proxy: config["Internet:Proxy"] is { Length: > 0 } px ? px : null);

        services.Configure<OnlineOptions>(config.GetSection(OnlineOptions.Section));
        services.AddSingleton(resolved);
        services.AddSingleton<BridgeProxy>();
        services.AddSingleton<TvRelay>();
        services.AddResponseCompression(o =>
        {
            o.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(["model/gltf-binary"]);
            o.Providers.Add<BrotliCompressionProvider>();
            o.Providers.Add<GzipCompressionProvider>();
        });
        var url = config[$"{OnlineOptions.Section}:Url"] ?? new OnlineOptions().Url;
        builder.WebHost.UseUrls(url);
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.Limits.Http2.MaxStreamsPerConnection = 200;
            k.Limits.MaxRequestBodySize = BridgeProtocol.MaxTtsRequest + 64 * 1024;
        });
        builder.AddInternetTunnel();     // the link (a no-op without a link address and Internet:Key: /api/health says so)

        var app = builder.Build();
        var options = app.Services.GetRequiredService<IOptions<OnlineOptions>>().Value;
        var proxy = app.Services.GetRequiredService<BridgeProxy>();
        var relay = app.Services.GetRequiredService<TvRelay>();
        app.Logger.LogInformation("Bridge agent: link {Link}; TV relay {Relay}", linkUrl.Length > 0 ? linkUrl : "(not configured)", bridge.TvRelay ? "on" : "off");

        app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(20) });
        // Requests that came over the link (from Azure) are the bridge's, and nothing else is served to them.
        app.Use(async (ctx, next) =>
        {
            if (ctx.Features.Get<TunnelConnectionFeature>() is not null) { await proxy.HandleLinkAsync(ctx); return; }
            await next();
        });
        if (!string.IsNullOrEmpty(options.PathBase)) app.UsePathBase(options.PathBase);
        app.MapGet("/api/health", () => Results.Ok(new { ok = true, mode = "bridge", link = proxy.LinkSummary() }));
        app.MapGet("/api/online/health", () => Results.Ok(new { ok = true, mode = "bridge" }));
        if (bridge.TvRelay)
        {
            app.UseResponseCompression();
            relay.Map(app, options);
        }
        return app;
    }
}

/// <summary>The agent's settings with the defaults applied.</summary>
public sealed record BridgeOptionsResolved(BridgeAgentOptions Options, string LinkUrl, string? PublicUrl, string? Proxy);

/// <summary>
/// The allow-listed proxy behind the link: each route of <see cref="BridgeProtocol"/> goes to one fixed intranet address, with only
/// Content-Type and Accept passed on (any Authorization from Azure is dropped) and the key added here; bodies are limited both ways,
/// every call has a timeout, and TTS calls queue for <see cref="BridgeAgentOptions.TtsConcurrency"/> slots.
/// </summary>
public sealed class BridgeProxy
{
    private readonly HttpClient _http;
    private readonly byte[]? _linkKey;
    private readonly string? _directoryBase, _directoryKey, _ttsBase, _ttsKey, _gatewayBase, _gatewayKey;
    private readonly SemaphoreSlim _ttsGate, _gatewayGate;
    private readonly BridgeAgentOptions _options;
    private readonly TvRelay _relay;
    private readonly ILogger _log;
    private readonly bool _configured;
    private long _requests, _refused, _failures;
    private volatile string? _lastError;

    public BridgeProxy(IConfiguration config, IOptions<OnlineOptions> online, BridgeOptionsResolved resolved, TvRelay relay, ILogger<BridgeProxy> log)
    {
        _options = resolved.Options;
        _relay = relay;
        _log = log;
        var linkKey = config["Internet:Key"];
        _linkKey = string.IsNullOrEmpty(linkKey) ? null : SHA256.HashData(Encoding.UTF8.GetBytes(linkKey));
        _configured = _linkKey is not null && resolved.LinkUrl.Length > 0;
        var dir = online.Value.DirectoryUrl;
        _directoryBase = string.IsNullOrWhiteSpace(dir) ? null : dir.TrimEnd('/') + "/";
        _directoryKey = config["Directory:Key"] is { Length: > 0 } dk ? dk : null;
        var tts = config["Tts:Url"] is { Length: > 0 } tu ? tu : PartyElephant.Online.Hosts.HostsOptions.DefaultTtsUrl;
        _ttsBase = tts.TrimEnd('/') + "/";
        _ttsKey = config["Tts:Key"] is { Length: > 0 } tk ? tk : null;
        // the model gateway (gift prices): Gateway:Url / Gateway:Key from this installation's secrets.json; unset = route off
        var gateway = config["Gateway:Url"] is { Length: > 0 } gu ? gu.Trim() : null;
        _gatewayBase = gateway is null ? null : gateway.TrimEnd('/') + "/";
        _gatewayKey = config["Gateway:Key"] is { Length: > 0 } gk ? gk : null;
        _ttsGate = new SemaphoreSlim(Math.Clamp(_options.TtsConcurrency, 1, 8));
        _gatewayGate = new SemaphoreSlim(Math.Clamp(_options.GatewayConcurrency, 1, 8));
        // DIRECT: aiservices' machine-wide proxy (environment variables) refuses intranet addresses
        _http = new HttpClient(new SocketsHttpHandler
        {
            UseProxy = false,
            UseCookies = false,
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.None,
            ConnectTimeout = TimeSpan.FromSeconds(5),
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        }) { Timeout = Timeout.InfiniteTimeSpan };
    }

    /// <summary>For /api/health: the link's state (never a key).</summary>
    public object LinkSummary() => new
    {
        configured = _configured,
        connections = TunnelListener.Live,
        transports = TunnelListener.Live > 0 ? TunnelListener.Transports : null,
        lastLinkError = TunnelListener.LastError,
        requests = Interlocked.Read(ref _requests),
        refused = Interlocked.Read(ref _refused),
        failures = Interlocked.Read(ref _failures),
        lastError = _lastError,
        directory = _directoryKey is not null,
        tts = _ttsKey is not null,
        gateway = _gatewayBase is not null,
        tv = _relay.Summary(),
    };

    private bool KeyOk(HttpContext ctx)
    {
        var presented = ctx.Request.Headers[BridgeProtocol.KeyHeader].ToString();
        return _linkKey is not null && presented.Length > 0
            && CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(presented)), _linkKey);
    }

    /// <summary>Every request that came over the link.</summary>
    public async Task HandleLinkAsync(HttpContext ctx)
    {
        Interlocked.Increment(ref _requests);
        ctx.Response.Headers.CacheControl = "no-store";
        if (!KeyOk(ctx)) { Interlocked.Increment(ref _refused); ctx.Response.StatusCode = 401; return; }
        var path = ctx.Request.Path.Value ?? "";
        var method = ctx.Request.Method;
        switch (path)
        {
            case BridgeProtocol.DirectoryVerify when HttpMethods.IsPost(method):
                await ForwardAsync(ctx, _directoryBase, "directory/v1/verify", _directoryKey, true, BridgeProtocol.MaxDirectoryRequest, BridgeProtocol.MaxDirectoryAnswer,
                    _options.DirectoryTimeoutSeconds, null, "directory");
                return;
            case BridgeProtocol.DirectoryHealth when HttpMethods.IsGet(method):
                await ForwardAsync(ctx, _directoryBase, "directory/v1/health", null, false, 0, BridgeProtocol.MaxDirectoryAnswer, 10, null, "directory");
                return;
            case BridgeProtocol.TtsSpeech when HttpMethods.IsPost(method):
                await ForwardAsync(ctx, _ttsBase, "v1/audio/speech", _ttsKey, true, BridgeProtocol.MaxTtsRequest, BridgeProtocol.MaxTtsAnswer,
                    _options.TtsTimeoutSeconds, _ttsGate, "tts");
                return;
            case BridgeProtocol.TtsHealth when HttpMethods.IsGet(method):
                await ForwardAsync(ctx, _ttsBase, "health", null, false, 0, BridgeProtocol.MaxDirectoryAnswer, 10, null, "tts");
                return;
            case BridgeProtocol.GatewayResponses when HttpMethods.IsPost(method):
                await ForwardAsync(ctx, _gatewayBase, "responses", _gatewayKey, _gatewayKey is not null, BridgeProtocol.MaxGatewayRequest, BridgeProtocol.MaxGatewayAnswer,
                    _options.GatewayTimeoutSeconds, _gatewayGate, "gateway");
                return;
            case BridgeProtocol.Ping when HttpMethods.IsGet(method):
                await ctx.Response.WriteAsJsonAsync(new { ok = true, directory = _directoryKey is not null, tts = _ttsKey is not null, gateway = _gatewayBase is not null, lastError = _lastError, tv = _relay.Summary() });
                return;
            case BridgeProtocol.TvControl when _options.TvRelay && ctx.WebSockets.IsWebSocketRequest:
                await _relay.ControlAsync(ctx);
                return;
            case BridgeProtocol.TvFeed when _options.TvRelay && ctx.WebSockets.IsWebSocketRequest:
                await _relay.FeedAsync(ctx);
                return;
            default:
                Interlocked.Increment(ref _refused);
                ctx.Response.StatusCode = 404;
                return;
        }
    }

    private async Task ForwardAsync(HttpContext ctx, string? baseUrl, string path, string? key, bool needsKey, int maxRequest, int maxAnswer,
        double timeoutSeconds, SemaphoreSlim? gate, string service)
    {
        if (baseUrl is null || needsKey && key is null) { await ErrorAsync(ctx, 503, "notConfigured", $"{service}: not configured on the bridge"); return; }
        var request = ctx.Request;
        if (request.ContentLength > maxRequest) { await ErrorAsync(ctx, 413, "tooLarge", null); return; }
        byte[]? body = null;
        if (maxRequest > 0)
        {
            body = await ReadLimitedAsync(request.Body, maxRequest, ctx.RequestAborted);
            if (body is null) { await ErrorAsync(ctx, 413, "tooLarge", null); return; }
        }
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(timeoutSeconds, 1, 600)));
        var entered = false;
        var sw = Stopwatch.StartNew();
        try
        {
            if (gate is not null) { await gate.WaitAsync(timeout.Token); entered = true; }
            using var forward = new HttpRequestMessage(new HttpMethod(request.Method), baseUrl + path);
            if (body is not null)
            {
                forward.Content = new ByteArrayContent(body);
                if (MediaTypeHeaderValue.TryParse(request.ContentType, out var type)) forward.Content.Headers.ContentType = type;
            }
            if (request.Headers.Accept.ToString() is { Length: > 0 and < 512 } accept) forward.Headers.TryAddWithoutValidation("Accept", accept);
            if (key is not null) forward.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            using var answer = await _http.SendAsync(forward, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (answer.Content.Headers.ContentLength > maxAnswer) { await ErrorAsync(ctx, 502, "answerTooLarge", $"{service}: answer too large"); return; }
            var data = await ReadLimitedAsync(await answer.Content.ReadAsStreamAsync(timeout.Token), maxAnswer, timeout.Token);
            if (data is null) { await ErrorAsync(ctx, 502, "answerTooLarge", $"{service}: answer too large"); return; }
            ctx.Response.StatusCode = (int)answer.StatusCode;
            if (answer.Content.Headers.ContentType is { } ct) ctx.Response.ContentType = ct.ToString();
            ctx.Response.ContentLength = data.Length;
            await ctx.Response.Body.WriteAsync(data, ctx.RequestAborted);
            if ((int)answer.StatusCode >= 500) _lastError = $"{DateTimeOffset.UtcNow:O} {service}: {(int)answer.StatusCode}";
        }
        catch (OperationCanceledException) when (ctx.RequestAborted.IsCancellationRequested) { }
        catch (OperationCanceledException)
        {
            Interlocked.Increment(ref _failures);
            await ErrorAsync(ctx, 504, "timeout", $"{service}: no answer within {timeoutSeconds:F0} s{(entered || gate is null ? "" : " (waiting for a slot)")}");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            Interlocked.Increment(ref _failures);
            _log.LogWarning("bridge: {Service} unreachable after {Ms} ms: {Message}", service, sw.ElapsedMilliseconds, ex.Message);
            await ErrorAsync(ctx, 502, "unreachable", $"{service}: {ex.Message}");
        }
        finally
        {
            if (entered) gate!.Release();
        }
    }

    private async Task ErrorAsync(HttpContext ctx, int status, string error, string? why)
    {
        if (why is not null) _lastError = $"{DateTimeOffset.UtcNow:O} {why}";
        if (ctx.Response.HasStarted) return;
        ctx.Response.StatusCode = status;
        ctx.Response.Headers["X-Bridge-Error"] = error;
        try { await ctx.Response.WriteAsJsonAsync(new { error }); } catch (Exception) { }
    }

    /// <summary>The whole stream, or null when it is longer than <paramref name="max"/>.</summary>
    internal static async Task<byte[]?> ReadLimitedAsync(Stream stream, int max, CancellationToken ct)
    {
        using var ms = new MemoryStream();
        var buffer = new byte[64 * 1024];
        while (true)
        {
            var n = await stream.ReadAsync(buffer, ct);
            if (n == 0) return ms.ToArray();
            if (ms.Length + n > max) return null;
            ms.Write(buffer, 0, n);
        }
    }
}
