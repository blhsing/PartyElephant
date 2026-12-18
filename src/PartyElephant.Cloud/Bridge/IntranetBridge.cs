using System.Diagnostics;
using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using PartyElephant.Cloud.Tunnel;
using PartyElephant.Online.Bridge;
using PartyElephant.Online.Hosting;

namespace PartyElephant.Cloud.Bridge;

/// <summary>
/// Settings (section <c>Bridge</c>). The bridge is on when <c>Bridge:Key</c> is set, or <c>Bridge:Enabled=true</c> with the
/// tunnel's <c>Tunnel:Key</c> (the same "PartyElephant prod internet tunnel key" the agent on aiservices presents as Internet:Key).
/// </summary>
public sealed class IntranetBridgeOptions
{
    public bool Enabled { get; set; }
    public string? Key { get; set; }
    /// <summary>A call waits this long for the link before it fails ("Intranet bridge is not connected").</summary>
    public double WaitSeconds { get; set; } = 3;
    /// <summary>An HTTP-transport session of the link with no request for this long expires.</summary>
    public double HttpIdleSeconds { get; set; } = 60;
    /// <summary>Event log; default %HOME%\LogFiles\partyelephant-bridge.log on Azure, bridge.log beside the app elsewhere.</summary>
    public string? EventLog { get; set; }
    /// <summary>Stream the game's TV feed to the agent's intranet TV relay (<see cref="TvPump"/>).</summary>
    public bool TvRelay { get; set; } = true;
    /// <summary>The game's TV socket the pump subscribes to (without query). Default: this app's own address
    /// (ws://127.0.0.1:{port}{path base}/online/ws).</summary>
    public string? TvSourceUrl { get; set; }
}

/// <summary>
/// The Azure end of the intranet bridge (<see cref="BridgeProtocol"/>; docs/INTRANET_BRIDGE.md). The agent on aiservices keeps link
/// connections open to <c>{path base}/_bridge/_tunnel/connect</c> (WebSocket) or <c>{path base}/_bridge/_tunnel/http/...</c> (the HTTP
/// transport, which is what passes Skyhigh), authenticated with the key; each one carries an HTTP/2 connection whose server is the
/// agent. <see cref="SendAsync"/> sends a request over them (the named clients "directory" and "tts" use it through
/// <see cref="BridgeHttpHandler"/>); with no link open a call fails within <see cref="IntranetBridgeOptions.WaitSeconds"/>.
/// The same pattern as the tunnel front (Tunnel/TunnelFront.cs), with the roles of the request reversed.
/// </summary>
public sealed class IntranetBridge : IDisposable
{
    public static readonly TimeSpan KeepAlive = TimeSpan.FromSeconds(20);
    private readonly byte[] _keyDigest;
    private readonly string _key;
    private readonly TimeSpan _wait;
    private readonly TunnelEventLog _log;
    private readonly OriginConnections _links;
    private readonly HttpTunnelSessions _http;
    private volatile string? _lastRefusal, _lastError;
    private long _lastRttTicks = -1, _calls, _failures;
    private DateTimeOffset? _lastOk;

    public IntranetBridge(IntranetBridgeOptions options, IWebHostEnvironment env, ILoggerFactory lf)
    {
        _key = options.Key ?? throw new InvalidOperationException("Bridge key missing");
        _keyDigest = SHA256.HashData(Encoding.UTF8.GetBytes(_key));
        _wait = TimeSpan.FromSeconds(Math.Clamp(options.WaitSeconds, 0.5, 30));
        var logPath = options.EventLog
            ?? (Environment.GetEnvironmentVariable("WEBSITE_SITE_NAME") is { Length: > 0 } && Environment.GetEnvironmentVariable("HOME") is { Length: > 0 } home
                ? Path.Combine(home, "LogFiles", "partyelephant-bridge.log")
                : Path.Combine(env.ContentRootPath, "bridge.log"));
        _log = new TunnelEventLog(logPath, lf.CreateLogger("PartyElephant.Cloud.Bridge"));
        _links = new OriginConnections(_log);
        _http = new HttpTunnelSessions(TimeSpan.FromSeconds(Math.Clamp(options.HttpIdleSeconds, 5, 600)), _log, AddHttpSession);
        Invoker = new HttpMessageInvoker(new SocketsHttpHandler
        {
            UseProxy = false,
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.None,
            UseCookies = false,
            EnableMultipleHttp2Connections = true,
            KeepAlivePingDelay = KeepAlive,
            KeepAlivePingTimeout = KeepAlive,
            KeepAlivePingPolicy = HttpKeepAlivePingPolicy.Always,
            PooledConnectionIdleTimeout = Timeout.InfiniteTimeSpan,
            ConnectTimeout = _wait + TimeSpan.FromSeconds(1),
            ConnectCallback = async (_, ct) => await _links.TakeAsync(_wait, ct) ?? throw new HttpRequestException("No intranet bridge link is free."),
        });
        _log.Write("bridge started");
    }

    /// <summary>HTTP/2 over the link connections (one stream per request; RFC 8441 WebSockets too).</summary>
    public HttpMessageInvoker Invoker { get; }
    public int Links => _links.Count;
    public bool LinkUp => _links.Count > 0;
    public string? LastError => _lastError;
    public double? LastRoundTripMs => Interlocked.Read(ref _lastRttTicks) is >= 0 and var t ? TimeSpan.FromTicks(t).TotalMilliseconds : null;
    public DateTimeOffset? LastOk => _lastOk;
    public TunnelEventLog Log => _log;
    /// <summary>The key the agent checks on every request (it is also the link key the agent presents here).</summary>
    internal string Key => _key;

    public void Dispose()
    {
        _http.Dispose();
        Invoker.Dispose();
    }

    /// <summary>Waits up to the configured wait for a link connection; false when there is none.</summary>
    public Task<bool> WaitLinkAsync(CancellationToken ct) => _links.WaitOpenAsync(_wait, ct);

    /// <summary>
    /// Sends one request to the agent over the link (its URI's path is the bridge route; the host is ignored). Throws
    /// <see cref="HttpRequestException"/> (status 503) quickly when no link is open, so callers fall back (sign-in "directory
    /// unavailable", the hosts to captions).
    /// </summary>
    public async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Interlocked.Increment(ref _calls);
        if (!await _links.WaitOpenAsync(_wait, ct))
        {
            Interlocked.Increment(ref _failures);
            _lastError = $"{DateTimeOffset.UtcNow:O} link down";
            throw new HttpRequestException("Intranet bridge is not connected.", null, HttpStatusCode.ServiceUnavailable);
        }
        request.Version = HttpVersion.Version20;
        request.VersionPolicy = HttpVersionPolicy.RequestVersionExact;
        request.Headers.Remove(BridgeProtocol.KeyHeader);
        request.Headers.TryAddWithoutValidation(BridgeProtocol.KeyHeader, _key);
        var sw = Stopwatch.StartNew();
        try
        {
            var response = await Invoker.SendAsync(request, ct);
            Interlocked.Exchange(ref _lastRttTicks, sw.Elapsed.Ticks);
            if ((int)response.StatusCode >= 500 || response.StatusCode == HttpStatusCode.Unauthorized)
            {
                var why = response.Headers.TryGetValues("X-Bridge-Error", out var e) ? string.Join(",", e) : "";
                _lastError = $"{DateTimeOffset.UtcNow:O} {request.RequestUri?.AbsolutePath}: {(int)response.StatusCode} {why}".TrimEnd();
            }
            else _lastOk = DateTimeOffset.UtcNow;
            return response;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Interlocked.Increment(ref _failures);
            _lastError = $"{DateTimeOffset.UtcNow:O} {request.RequestUri?.AbsolutePath}: {ex.GetType().Name}: {ex.Message}";
            _log.Write($"bridge call {request.RequestUri?.AbsolutePath} failed after {sw.ElapsedMilliseconds} ms: {ex.Message}");
            if (ex is HttpRequestException) throw;
            throw new HttpRequestException("Intranet bridge: " + ex.Message, ex, HttpStatusCode.ServiceUnavailable);
        }
    }

    /// <summary>A WebSocket to the agent over the link (HTTP/2, RFC 8441), with the key.</summary>
    public async Task<ClientWebSocket> ConnectWebSocketAsync(string pathAndQuery, CancellationToken ct)
    {
        if (!await _links.WaitOpenAsync(_wait, ct)) throw new WebSocketException("Intranet bridge is not connected.");
        var ws = new ClientWebSocket();
        ws.Options.HttpVersion = HttpVersion.Version20;
        ws.Options.HttpVersionPolicy = HttpVersionPolicy.RequestVersionExact;
        ws.Options.KeepAliveInterval = KeepAlive;
        ws.Options.SetRequestHeader(BridgeProtocol.KeyHeader, _key);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(_wait + TimeSpan.FromSeconds(15));
            await ws.ConnectAsync(new Uri("ws://bridge" + pathAndQuery), Invoker, timeout.Token);
            return ws;
        }
        catch (Exception)
        {
            ws.Dispose();
            throw;
        }
    }

    /// <summary>The admin health line: the link, a round trip to the agent, the last error.</summary>
    public async Task<HealthCheck> CheckAsync(CancellationToken ct)
    {
        if (!LinkUp) return HealthCheck.Down("link down" + (_lastRefusal is { } r ? "; last refused: " + r : "") + (_lastError is { } e ? "; last error: " + e : ""));
        var sw = Stopwatch.StartNew();
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            using var request = new HttpRequestMessage(HttpMethod.Get, "http://bridge" + BridgeProtocol.Ping);
            using var response = await SendAsync(request, timeout.Token);
            var ms = sw.ElapsedMilliseconds;
            var body = await response.Content.ReadAsStringAsync(timeout.Token);
            if (!response.IsSuccessStatusCode) return HealthCheck.Degraded($"agent answered {(int)response.StatusCode}", ms);
            return HealthCheck.Ok(ms, $"{Links} link connection(s); agent {Trim(body, 300)}" + (_lastError is { } e ? "; last error: " + e : ""));
        }
        catch (Exception ex)
        {
            return HealthCheck.Degraded($"{Links} link connection(s) but no answer: {ex.Message}", sw.ElapsedMilliseconds);
        }
    }

    private static string Trim(string s, int max) => s.Length <= max ? s : s[..max] + "...";

    // ---------------------------------------------------------------- the link's endpoints

    /// <summary>Middleware: <c>/_bridge/_tunnel/connect</c>, <c>/_bridge/_tunnel/http/...</c> and <c>/_bridge/_tunnel/status</c>
    /// (relative to the path base); everything else goes on.</summary>
    public async Task InvokeAsync(HttpContext context, Func<Task> next)
    {
        if (!context.Request.Path.StartsWithSegments(BridgeProtocol.LinkPrefix, StringComparison.OrdinalIgnoreCase, out var rest)) { await next(); return; }
        if (rest.Equals(TunnelProtocol.ConnectPath, StringComparison.OrdinalIgnoreCase)) { await AcceptLinkAsync(context); return; }
        if (rest.StartsWithSegments(Tmc.InternetTunnel.HttpTunnelProtocol.BasePath, StringComparison.OrdinalIgnoreCase, out var httpRest))
        {
            var presented = context.Request.Headers[TunnelProtocol.KeyHeader].ToString();
            if (!KeyMatches(presented))
            {
                _lastRefusal = $"{DateTimeOffset.UtcNow:O} transport=http header={(presented.Length > 0 ? "present" : "absent")}";
                context.Response.StatusCode = 401;
                return;
            }
            await _http.HandleAsync(context, (httpRest.Value ?? "").Trim('/'));
            return;
        }
        if (rest.Equals(TunnelProtocol.StatusPath, StringComparison.OrdinalIgnoreCase))
        {
            context.Response.Headers.CacheControl = "no-store";
            await context.Response.WriteAsJsonAsync(new
            {
                connected = LinkUp,
                connections = Links,
                links = _links.Open.Select(s => new { transport = s.Transport, since = s.Since, from = s.From }).ToList(),
                httpSessions = _http.Count,
                lastRefusal = _lastRefusal,
                lastError = _lastError,
                lastRoundTripMs = LastRoundTripMs,
                calls = Interlocked.Read(ref _calls),
                failures = Interlocked.Read(ref _failures),
            });
            return;
        }
        context.Response.StatusCode = 404;
    }

    private bool KeyMatches(string presented) =>
        presented.Length > 0 && CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(presented)), _keyDigest);

    private async Task AcceptLinkAsync(HttpContext context)
    {
        var presented = context.Request.Headers[TunnelProtocol.KeyHeader].ToString();
        string? subProtocol = context.WebSockets.WebSocketRequestedProtocols.FirstOrDefault(p => p.StartsWith(TunnelProtocol.SubProtocolPrefix, StringComparison.Ordinal));
        bool keyOk = KeyMatches(presented)
            || subProtocol is { Length: > 0 } && subProtocol.Length == TunnelProtocol.SubProtocolPrefix.Length + 64
               && TryHex(subProtocol.AsSpan(TunnelProtocol.SubProtocolPrefix.Length)) is { } d && CryptographicOperations.FixedTimeEquals(d, _keyDigest);
        if (!keyOk || !context.WebSockets.IsWebSocketRequest)
        {
            _lastRefusal = $"{DateTimeOffset.UtcNow:O} ws={context.WebSockets.IsWebSocketRequest} header={(presented.Length > 0 ? "present" : "absent")} subprotocol={(subProtocol is null ? "absent" : "present")} keyOk={keyOk}";
            context.Response.StatusCode = 401;
            return;
        }
        context.Response.Headers[TunnelProtocol.FrontHeader] = "1";
        using var socket = await context.WebSockets.AcceptWebSocketAsync(new WebSocketAcceptContext { KeepAliveInterval = KeepAlive, SubProtocol = subProtocol });
        var stream = new TrackedStream(socket) { From = TunnelFront.ClientAddress(context) };
        _links.Add(stream);
        _log.Write($"agent link connected from {stream.From} ({_links.Count} open)");
        try { await stream.Done.Task.WaitAsync(context.RequestAborted); }
        catch (OperationCanceledException) { }
        finally
        {
            _links.Remove(stream);
            _log.Write($"agent link closed ({_links.Count} open)");
        }
    }

    private static byte[]? TryHex(ReadOnlySpan<char> hex)
    {
        try { return Convert.FromHexString(hex); } catch (FormatException) { return null; }
    }

    private void AddHttpSession(HttpTunnelSession session)
    {
        var stream = new TrackedStream(session, () => !session.IsEnded, "http", session.From);
        _links.Add(stream);
        _log.Write($"agent link connected from {session.From} (http, {_links.Count} open)");
        _ = Task.WhenAny(stream.Done.Task, session.Ended).ContinueWith(_ =>
        {
            stream.Done.TrySetResult();
            _links.Remove(stream);
            _log.Write($"agent link closed (http, {_links.Count} open)");
        }, TaskScheduler.Default);
    }

    /// <summary>Drops every link connection at once, as a restart of this app would (tests: a link outage; the agent reconnects).</summary>
    public async Task DropLinksAsync()
    {
        _http.AbortAll();
        foreach (var s in _links.Open.ToList())
        {
            _links.Remove(s);
            try { await s.DisposeAsync(); } catch (Exception) { }
        }
    }
}

/// <summary>
/// The primary handler of the named clients "directory" and "tts": the request goes over the bridge to the route its client name
/// and path allow (<see cref="BridgeProtocol.MapRoute"/>); the host is ignored, the method and body are kept, Authorization and
/// X-Api-Key are dropped (the agent adds the real keys). A path outside the allow-list answers 404 here without using the link.
/// </summary>
public sealed class BridgeHttpHandler(IntranetBridge bridge, string client) : HttpMessageHandler
{
    private static readonly HashSet<string> Dropped = new(StringComparer.OrdinalIgnoreCase)
    {
        "Authorization", "X-Api-Key", "Host", "Connection", "Keep-Alive", "Transfer-Encoding", "Upgrade", "TE", "Proxy-Authorization", "Cookie",
        BridgeProtocol.KeyHeader,
    };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var route = BridgeProtocol.MapRoute(client, request.Method.Method, request.RequestUri?.AbsolutePath);
        if (route is null)
            return new HttpResponseMessage(HttpStatusCode.NotFound)
            {
                RequestMessage = request,
                Content = new StringContent("{\"error\":\"notAllowed\"}", Encoding.UTF8, "application/json"),
            };
        var forward = new HttpRequestMessage(request.Method, "http://bridge" + route) { Content = request.Content };
        foreach (var (name, values) in request.Headers)
            if (!Dropped.Contains(name)) forward.Headers.TryAddWithoutValidation(name, values);
        var response = await bridge.SendAsync(forward, ct);
        response.RequestMessage = request;
        return response;
    }
}

/// <summary>Admin health line "bridge": the link to aiservices, a round trip to the agent, the last error.</summary>
public sealed class BridgeHealthProbe(IntranetBridge bridge) : IOnlineHealthProbe
{
    public string Name => "bridge";
    public Task<HealthCheck> CheckAsync(CancellationToken ct) => bridge.CheckAsync(ct);
}

public static class IntranetBridgeExtensions
{
    /// <summary>
    /// The intranet bridge's services: <see cref="IntranetBridge"/>, the named <see cref="HttpClient"/>s "directory" and "tts" (no
    /// BaseAddress: call the services' usual absolute URLs), the "bridge" health probe and the TV pump. Idempotent; registers NOTHING
    /// when the bridge is not configured (no Bridge:Key, and not Bridge:Enabled with a Tunnel:Key), so callers fall back to direct clients.
    /// </summary>
    public static IServiceCollection AddIntranetBridge(this IServiceCollection services, IConfiguration config)
    {
        if (services.Any(d => d.ServiceType == typeof(IntranetBridge))) return services;
        var options = config.GetSection("Bridge").Get<IntranetBridgeOptions>() ?? new IntranetBridgeOptions();
        if (string.IsNullOrEmpty(options.Key)) options.Key = options.Enabled ? config["Tunnel:Key"] : null;
        if (string.IsNullOrEmpty(options.Key)) return services;
        services.AddSingleton(options);
        services.AddSingleton<IntranetBridge>();
        foreach (var name in new[] { "directory", "tts", "gateway" })
            services.AddHttpClient(name)
                .ConfigurePrimaryHttpMessageHandler(sp => new BridgeHttpHandler(sp.GetRequiredService<IntranetBridge>(), name))
                .SetHandlerLifetime(Timeout.InfiniteTimeSpan);
        services.AddSingleton<IOnlineHealthProbe, BridgeHealthProbe>();
        if (options.TvRelay) services.AddHostedService<TvPump>();
        return services;
    }

    /// <summary>The link's endpoints. After UsePathBase and UseWebSockets (next to UseTunnelFront); a no-op without the bridge.</summary>
    public static IApplicationBuilder UseIntranetBridge(this IApplicationBuilder app)
    {
        var bridge = app.ApplicationServices.GetService<IntranetBridge>();
        if (bridge is null) return app;
        return app.Use((context, next) => bridge.InvokeAsync(context, () => next(context)));
    }
}
