using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using Tmc.InternetTunnel;
using Yarp.ReverseProxy.Forwarder;

namespace PartyElephant.Cloud.Tunnel;

/// <summary>Settings (section <c>Tunnel</c>; the key comes from appsettings.Local.json, written by deploy\deploy-azure.ps1).</summary>
public sealed class TunnelFrontOptions
{
    /// <summary>The tunnel key the online service presents in X-Tunnel-Key. Without it no tunnel can connect (everything
    /// forwarded answers 503 offline).</summary>
    public string? Key { get; set; }
    /// <summary>How long a forwarded request waits for a tunnel connection before it answers 503 offline (a restarting
    /// service reconnects within a few seconds).</summary>
    public double WaitSeconds { get; set; } = 3;
    /// <summary>Event log file; default %HOME%\LogFiles\partyelephant-tunnel.log on Azure, tunnel.log beside the app elsewhere.</summary>
    public string? EventLog { get; set; }
    /// <summary>A session of the tunnel's HTTP transport with no request for this long expires (its connection closes).</summary>
    public double HttpIdleSeconds { get; set; } = 60;
    /// <summary>Forward <c>/online</c>, <c>/api/online</c> and <c>/admin</c> to the service on aiservices (<c>Online:Mode=tunnel</c>).
    /// False when this app hosts the game itself (<c>Online:Mode=local</c>): the tunnel's own endpoints (<c>/_tunnel/*</c>,
    /// with the hostLag monitor) stay, nothing is forwarded.</summary>
    public bool ForwardOnline { get; set; } = true;
}

/// <summary>
/// The internet front of Party Elephant Online (docs/ONLINE_SERVICE_PLAN.md, docs/ONLINE_CONTRACT.md "Cloud routing"), built
/// into this app: the online service on aiservices keeps a few WebSockets open to <c>{path base}/_tunnel/connect</c>
/// (authenticated with Tunnel:Key); each one carries an HTTP/2 connection to the service's Kestrel. <c>/online/*</c>,
/// <c>/api/online/*</c> and <c>/admin/*</c> (HTTP and WebSocket) are forwarded over them with the full path, path base included;
/// everything else (the phone page, the laptop rooms' relay) stays local. Adapted from AIServicesPortal
/// src/InternetTunnel/InternetTunnel.Front.
/// </summary>
public sealed class TunnelFront
{
    /// <summary>Keepalive of every WebSocket here (tunnel connections, browser sockets, and their upstream halves): well
    /// inside httpPlatformHandler's requestTimeout (web.config) and the App Service front end's idle limit.</summary>
    public static readonly TimeSpan KeepAlive = TimeSpan.FromSeconds(20);

    private static readonly PathString[] Forwarded = ["/online", "/api/online", "/admin"];

    private readonly byte[]? _keyDigest;
    private readonly bool _forwardOnline;
    private volatile string? _lastRefusal;

    private static byte[]? HexDigest(ReadOnlySpan<char> hex)
    {
        if (hex.Length != 64) return null;
        try { return Convert.FromHexString(hex); } catch (FormatException) { return null; }
    }
    private readonly TimeSpan _wait;
    private readonly TunnelEventLog _log;
    private readonly OriginConnections _origins;
    private readonly HttpTunnelSessions _http;
    private readonly HttpMessageInvoker _invoker;
    private readonly IHttpForwarder _forwarder;
    private readonly ForwarderRequestConfig _requestConfig = new()
    {
        Version = HttpVersion.Version20,
        VersionPolicy = HttpVersionPolicy.RequestVersionExact,
        // no byte either way for this long ends a forwarded request (sockets are relayed separately, with keepalives)
        ActivityTimeout = TimeSpan.FromMinutes(4),
    };
    private readonly TunnelTransformer _transformer = new();

    public TunnelFront(TunnelFrontOptions options, IHttpForwarder forwarder, IWebHostEnvironment env, ILoggerFactory lf)
    {
        _keyDigest = string.IsNullOrEmpty(options.Key) ? null : SHA256.HashData(Encoding.UTF8.GetBytes(options.Key));
        _wait = TimeSpan.FromSeconds(Math.Clamp(options.WaitSeconds, 0, 60));
        _forwardOnline = options.ForwardOnline;
        var logPath = options.EventLog
            ?? (Environment.GetEnvironmentVariable("WEBSITE_SITE_NAME") is { Length: > 0 } && Environment.GetEnvironmentVariable("HOME") is { Length: > 0 } home
                ? Path.Combine(home, "LogFiles", "partyelephant-tunnel.log")
                : Path.Combine(env.ContentRootPath, "tunnel.log"));
        _log = new TunnelEventLog(logPath, lf.CreateLogger("PartyElephant.Cloud.Tunnel"));
        _origins = new OriginConnections(_log);
        _http = new HttpTunnelSessions(TimeSpan.FromSeconds(Math.Clamp(options.HttpIdleSeconds, 5, 600)), _log, AddHttpSession);
        _forwarder = forwarder;
        // HTTP/2 to the origin; each new connection is one of its tunnel WebSockets. PING frames find dead ones.
        _invoker = new HttpMessageInvoker(new SocketsHttpHandler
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
            ConnectCallback = async (_, ct) => await _origins.TakeAsync(_wait, ct) ?? throw new HttpRequestException("No tunnel connection is open."),
        });
        _log.Write(_keyDigest is null ? "front started without Tunnel:Key: the online service cannot connect" : "front started");
        _ = HostLagMonitor.Instance;    // starts measuring at once
    }

    public int Connections => _origins.Count;

    /// <summary>True for the paths that belong to the online service (relative to the path base).</summary>
    public static bool IsForwarded(PathString path)
    {
        foreach (var p in Forwarded)
            if (path.StartsWithSegments(p, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>Middleware: the tunnel's own endpoints and the forwarded paths; everything else goes on.</summary>
    public async Task InvokeAsync(HttpContext context, Func<Task> next)
    {
        var path = context.Request.Path;
        if (path.Equals(TunnelProtocol.ConnectPath, StringComparison.OrdinalIgnoreCase)) { await AcceptOriginAsync(context); return; }
        if (path.StartsWithSegments(HttpTunnelProtocol.BasePath, StringComparison.OrdinalIgnoreCase, out var rest)) { await HttpTransportAsync(context, rest); return; }
        if (path.Equals(TunnelProtocol.StatusPath, StringComparison.OrdinalIgnoreCase))
        {
            context.Response.Headers.CacheControl = "no-store";
            var links = _origins.Open.Select(s => new { transport = s.Transport, since = s.Since, from = s.From }).ToList();
            await context.Response.WriteAsJsonAsync(new
            {
                mode = _forwardOnline ? "tunnel" : "local",
                connected = links.Count > 0,
                connections = links.Count,
                links,
                httpSessions = _http.Count,
                lastRefusal = _lastRefusal,
                // debug: the HTTP sessions' counters, and how long the whole instance froze lately
                sessions = _http.Debug(),
                hostLag = HostLagMonitor.Instance.Snapshot(),
            });
            return;
        }
        if (!_forwardOnline || !IsForwarded(path)) { await next(); return; }

        if (!await _origins.WaitOpenAsync(_wait, context.RequestAborted)) { await OfflineAsync(context); return; }
        if (context.WebSockets.IsWebSocketRequest) { await RelaySocketAsync(context); return; }
        var error = await _forwarder.SendAsync(context, "http://tunnel", _invoker, _requestConfig, _transformer);
        if (error != ForwarderError.None)
        {
            var failure = context.Features.Get<IForwarderErrorFeature>()?.Exception;
            _log.Write($"{context.Request.Method} {context.Request.Path}: {error} {failure?.GetType().Name}: {failure?.Message}");
            if (!context.Response.HasStarted && error is ForwarderError.Request or ForwarderError.RequestTimedOut)
            {
                context.Response.Clear();
                await OfflineAsync(context);
            }
        }
    }

    // ---------------------------------------------------------------- the origin's tunnel connections

    private async Task AcceptOriginAsync(HttpContext context)
    {
        var presented = context.Request.Headers[TunnelProtocol.KeyHeader].ToString();
        // the key's SHA-256 as a WebSocket subprotocol ("pe-tunnel.<hex>"): a TLS-inspecting proxy (Skyhigh on aiservices) passes the
        // upgrade's subprotocol on but not every custom header
        string? subProtocol = context.WebSockets.WebSocketRequestedProtocols.FirstOrDefault(p => p.StartsWith(TunnelProtocol.SubProtocolPrefix, StringComparison.Ordinal));
        bool keyOk = _keyDigest is not null && (
            presented.Length > 0 && CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(presented)), _keyDigest)
            || subProtocol is not null && HexDigest(subProtocol.AsSpan(TunnelProtocol.SubProtocolPrefix.Length)) is { } d && CryptographicOperations.FixedTimeEquals(d, _keyDigest));
        if (!keyOk || !context.WebSockets.IsWebSocketRequest)
        {
            // why, for /_tunnel/status (never the key): which of key header, subprotocol and upgrade arrived
            _lastRefusal = $"{DateTimeOffset.UtcNow:O} ws={context.WebSockets.IsWebSocketRequest} header={(presented.Length > 0 ? "present" : "absent")} subprotocol={(subProtocol is null ? "absent" : "present")} keyOk={keyOk} proto={context.Request.Protocol}";
            context.Response.StatusCode = 401;
            return;
        }
        context.Response.Headers[TunnelProtocol.FrontHeader] = "1";
        using var socket = await context.WebSockets.AcceptWebSocketAsync(new WebSocketAcceptContext { KeepAliveInterval = KeepAlive, SubProtocol = subProtocol });
        var stream = new TrackedStream(socket) { From = ClientAddress(context) };
        _origins.Add(stream);
        _log.Write($"origin connected from {ClientAddress(context)} ({_origins.Count} open)");
        // The request stays open as long as the origin's connection lives.
        try { await stream.Done.Task.WaitAsync(context.RequestAborted); }
        catch (OperationCanceledException) { }
        finally
        {
            _origins.Remove(stream);
            _log.Write($"origin connection closed ({_origins.Count} open)");
        }
    }

    // ---------------------------------------------------------------- the HTTP transport (proxies without WebSockets)

    /// <summary><c>/_tunnel/http/...</c>: the tunnel key on every request (constant-time compare), then the session endpoints.</summary>
    private async Task HttpTransportAsync(HttpContext context, PathString rest)
    {
        var presented = context.Request.Headers[TunnelProtocol.KeyHeader].ToString();
        var keyOk = _keyDigest is not null && presented.Length > 0
            && CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(presented)), _keyDigest);
        if (!keyOk)
        {
            _lastRefusal = $"{DateTimeOffset.UtcNow:O} transport=http header={(presented.Length > 0 ? "present" : "absent")} keyOk=False proto={context.Request.Protocol}";
            context.Response.StatusCode = 401;
            return;
        }
        await _http.HandleAsync(context, (rest.Value ?? "").Trim('/'));
    }

    /// <summary>A new HTTP session becomes one of the origin's connections, exactly like an accepted tunnel WebSocket.</summary>
    private void AddHttpSession(HttpTunnelSession session)
    {
        var stream = new TrackedStream(session, () => !session.IsEnded, "http", session.From);
        _origins.Add(stream);
        _ = Task.WhenAny(stream.Done.Task, session.Ended).ContinueWith(_ =>
        {
            stream.Done.TrySetResult();
            _origins.Remove(stream);
            _log.Write($"origin connection closed (http, {_origins.Count} open)");
        }, TaskScheduler.Default);
    }

    // ---------------------------------------------------------------- browser WebSockets

    /// <summary>A browser WebSocket: the same socket is opened to the origin as an HTTP/2 WebSocket (RFC 8441) over the
    /// tunnel, then messages are relayed both ways until either side closes. When the tunnel is (or goes) down the browser's
    /// socket is accepted and closed with <see cref="CloseCodes.Offline"/>, and when the origin refuses it with a 4xx, with
    /// 4000 + that status: a browser cannot read the HTTP status of a refused WebSocket.</summary>
    private async Task RelaySocketAsync(HttpContext context)
    {
        var request = context.Request;
        using var upstream = new ClientWebSocket();
        upstream.Options.HttpVersion = HttpVersion.Version20;
        upstream.Options.HttpVersionPolicy = HttpVersionPolicy.RequestVersionExact;
        upstream.Options.KeepAliveInterval = KeepAlive;
        upstream.Options.CollectHttpResponseDetails = true;   // the origin's status when it refuses
        foreach (var (name, values) in request.Headers)
        {
            if (name.StartsWith("Sec-WebSocket-", StringComparison.OrdinalIgnoreCase) || name.StartsWith("X-Tunnel-", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Connection", StringComparison.OrdinalIgnoreCase) || name.Equals("Upgrade", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Host", StringComparison.OrdinalIgnoreCase) || name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var v in values) if (v is not null) try { upstream.Options.SetRequestHeader(name, v); } catch (ArgumentException) { }
        }
        upstream.Options.SetRequestHeader(TunnelProtocol.ClientHeader, ClientAddress(context));
        upstream.Options.SetRequestHeader(TunnelProtocol.HostHeader, request.Host.Value);
        foreach (var p in context.WebSockets.WebSocketRequestedProtocols) upstream.Options.AddSubProtocol(p);
        try
        {
            using var connect = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
            connect.CancelAfter(_wait + TimeSpan.FromSeconds(10));
            await upstream.ConnectAsync(new Uri("ws://tunnel" + request.PathBase + request.Path + request.QueryString), _invoker, connect.Token);
        }
        catch (Exception ex) when (!context.RequestAborted.IsCancellationRequested)
        {
            var status = upstream.HttpStatusCode is HttpStatusCode code and not 0 ? (int)code : 502;
            _log.Write($"WebSocket {request.Path}: the origin refused ({status}): {ex.Message}");
            // the origin's own refusal (401, 403, 404 ...) as 4000 + status, like the relay's close codes; anything else is "offline"
            await CloseSocketAsync(context, status is >= 400 and < 500 ? 4000 + status : CloseCodes.Offline, status is >= 400 and < 500 ? "refused" : "offline");
            return;
        }
        using var browser = await context.WebSockets.AcceptWebSocketAsync(new WebSocketAcceptContext { SubProtocol = upstream.SubProtocol, KeepAliveInterval = KeepAlive });
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
        var a = PumpAsync(browser, upstream, false, stop.Token);
        var b = PumpAsync(upstream, browser, true, stop.Token);
        await Task.WhenAny(a, b);
        stop.CancelAfter(TimeSpan.FromSeconds(5));
        try { await Task.WhenAll(a, b); } catch (Exception) { }
    }

    private static async Task PumpAsync(WebSocket from, WebSocket to, bool toBrowser, CancellationToken ct)
    {
        var buffer = new byte[64 * 1024];
        try
        {
            while (true)
            {
                var r = await from.ReceiveAsync(buffer, ct);
                if (r.MessageType == WebSocketMessageType.Close)
                {
                    if (to.State is WebSocketState.Open or WebSocketState.CloseReceived)
                    {
                        var status = from.CloseStatus is { } s and not WebSocketCloseStatus.Empty ? s : WebSocketCloseStatus.NormalClosure;
                        await to.CloseOutputAsync(status, from.CloseStatusDescription, ct);
                    }
                    return;
                }
                await to.SendAsync(buffer.AsMemory(0, r.Count), r.MessageType, r.EndOfMessage, ct);
            }
        }
        catch (Exception ex) when (toBrowser && ex is not OperationCanceledException && to.State == WebSocketState.Open)
        {
            // The tunnel (or the service) went away under an open socket: tell the browser clearly, so it reconnects.
            try
            {
                using var t = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await to.CloseOutputAsync((WebSocketCloseStatus)CloseCodes.Offline, "offline", t.Token);
            }
            catch (Exception) { to.Abort(); }
        }
        catch (Exception) { to.Abort(); }
    }

    // ---------------------------------------------------------------- offline answers

    private static async Task OfflineAsync(HttpContext context)
    {
        if (context.WebSockets.IsWebSocketRequest) { await CloseSocketAsync(context, CloseCodes.Offline, "offline"); return; }
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers.RetryAfter = "10";
        await context.Response.WriteAsJsonAsync(new { error = "offline" });
    }

    /// <summary>Accepts the browser's socket only to close it with a code it can read.</summary>
    private static async Task CloseSocketAsync(HttpContext context, int code, string reason)
    {
        using var ws = await context.WebSockets.AcceptWebSocketAsync();
        using var t = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
        t.CancelAfter(TimeSpan.FromSeconds(5));
        try { await ws.CloseAsync((WebSocketCloseStatus)code, reason, t.Token); }
        catch (Exception) { ws.Abort(); }
    }

    // App Service puts the browser's address in X-Client-IP (and first in X-Forwarded-For, with a port).
    internal static string ClientAddress(HttpContext context)
    {
        var header = context.Request.Headers["X-Client-IP"].ToString();
        if (header.Length == 0) header = context.Request.Headers["X-Forwarded-For"].ToString().Split(',')[0].Trim();
        if (header.Length > 0)
        {
            if (IPAddress.TryParse(header, out var ip)) return ip.ToString();
            if (IPEndPoint.TryParse(header, out var ep)) return ep.Address.ToString();
        }
        return context.Connection.RemoteIpAddress?.ToString() ?? "";
    }

    /// <summary>Forwards with the full path (path base included: the service runs under /PartyElephant too), drops any
    /// X-Tunnel-* header a browser sent, and adds the browser's address and host for the origin.</summary>
    private sealed class TunnelTransformer : HttpTransformer
    {
        public override async ValueTask TransformRequestAsync(HttpContext context, HttpRequestMessage proxyRequest, string destinationPrefix, CancellationToken ct)
        {
            await base.TransformRequestAsync(context, proxyRequest, destinationPrefix, ct);
            proxyRequest.RequestUri = RequestUtilities.MakeDestinationAddress(destinationPrefix, context.Request.PathBase.Add(context.Request.Path), context.Request.QueryString);
            foreach (var name in proxyRequest.Headers.Select(h => h.Key).Where(n => n.StartsWith("X-Tunnel-", StringComparison.OrdinalIgnoreCase)).ToList())
                proxyRequest.Headers.Remove(name);
            proxyRequest.Headers.Remove("X-Forwarded-Prefix");   // the path is forwarded whole
            proxyRequest.Headers.TryAddWithoutValidation(TunnelProtocol.ClientHeader, ClientAddress(context));
            proxyRequest.Headers.TryAddWithoutValidation(TunnelProtocol.HostHeader, context.Request.Host.Value);
            proxyRequest.Headers.Host = null;
        }

        public override ValueTask<bool> TransformResponseAsync(HttpContext context, HttpResponseMessage? proxyResponse, CancellationToken ct)
        {
            // The origin sets its own security headers; the ones this app adds to every response would be doubled.
            if (proxyResponse is not null)
            {
                context.Response.Headers.Remove("X-Content-Type-Options");
                context.Response.Headers.Remove("Referrer-Policy");
            }
            return base.TransformResponseAsync(context, proxyResponse, ct);
        }
    }
}

public static class TunnelFrontExtensions
{
    public static WebApplicationBuilder AddTunnelFront(this WebApplicationBuilder builder, bool forwardOnline = true)
    {
        var options = builder.Configuration.GetSection("Tunnel").Get<TunnelFrontOptions>() ?? new TunnelFrontOptions();
        options.ForwardOnline = forwardOnline;
        builder.Services.AddSingleton(options);
        builder.Services.AddHttpForwarder();
        builder.Services.AddSingleton<TunnelFront>();
        return builder;
    }

    /// <summary>After UsePathBase and UseWebSockets, before the static files and the local endpoints.</summary>
    public static IApplicationBuilder UseTunnelFront(this IApplicationBuilder app)
    {
        var front = app.ApplicationServices.GetRequiredService<TunnelFront>();
        return app.Use((context, next) => front.InvokeAsync(context, () => next(context)));
    }
}
