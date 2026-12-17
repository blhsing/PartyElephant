using System.IO.Pipelines;
using System.Net;
using System.Net.WebSockets;
using System.Threading.Channels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Connections.Features;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Tmc.InternetTunnel;

/// <summary>
/// Settings (section <c>Internet</c>): <c>FrontUrl</c> (the internet front, e.g.
/// https://test-officialwebsite.azurewebsites.net/MusicGenerator/), <c>Key</c> (the tunnel key), <c>Proxy</c> (outbound
/// proxy, e.g. http://172.16.10.192:18080), <c>Connections</c> (tunnel connections this process keeps open, default 2)
/// and <c>StripHeaders</c> (request headers that only the intranet front end may set, such as a signed user header).
/// <c>Transport</c>: <c>websocket</c> (each connection a WebSocket), <c>http</c> (each connection a session of plain HTTPS
/// POSTs and long-poll GETs, <see cref="HttpTunnelProtocol"/>, for proxies that cannot carry a WebSocket) or <c>auto</c> (the
/// default: WebSocket first, HTTP for 10 minutes after a WebSocket fails). The HTTP transport's own settings:
/// <c>HttpPollSeconds</c> (longest wait of a download GET, default 10), <c>HttpUploads</c> (POSTs in flight per connection,
/// default 4), <c>HttpDownloads</c> (GETs waiting per connection, default 2), <c>HttpBase64</c> (bodies as base64 text, for
/// proxies that block binary bodies), <c>HttpDownPost</c> (default true: downloads as POST without a query string when the
/// front offers it; Skyhigh looks up every URL it has not seen, about 45 ms).
/// </summary>
public sealed class TunnelOptions
{
    public string FrontUrl { get; set; } = "";
    public string Key { get; set; } = "";
    public string? Proxy { get; set; }
    public int Connections { get; set; } = 2;
    public string[] StripHeaders { get; set; } = [];
    public string Transport { get; set; } = "auto";
    public int HttpPollSeconds { get; set; } = 10;
    public int HttpUploads { get; set; } = 4;
    public int HttpDownloads { get; set; } = 2;
    public bool HttpBase64 { get; set; }
    /// <summary>Downloads as POST with header parameters when the front offers it (<see cref="HttpTunnelProtocol.DownPost"/>);
    /// false keeps the GET with a query string.</summary>
    public bool HttpDownPost { get; set; } = true;

    public bool Enabled => FrontUrl.Length > 0 && Key.Length > 0;
}

/// <summary>The listening "address" of the tunnel: connections that the process opened to the internet front.</summary>
public sealed class TunnelEndPoint(Uri front) : EndPoint
{
    public Uri Front { get; } = front;
    public override string ToString() => "tunnel:" + Front;
}

/// <summary>Present on every connection that came through the tunnel, i.e. every request from the internet.</summary>
public sealed class TunnelConnectionFeature;

public static class TunnelExtensions
{
    public const string KeyHeader = "X-Tunnel-Key";
    /// <summary>On the front's 101 answer: a pod only uses connections that carry it, so whatever else might answer at
    /// that address (an old copy of the application, during a move) can never hold the pod's connections.</summary>
    public const string FrontHeader = "X-Tunnel-Front";
    public const string ConnectPath = "/_tunnel/connect";
    /// <summary>Set by the internet front: the browser's address and the host it asked for. Trusted on tunnel connections only.</summary>
    public const string ClientHeader = "X-Tunnel-Client";
    public const string HostHeader = "X-Tunnel-Host";
    private const string ItemKey = "tunnel.internet";

    /// <summary>
    /// Serves requests from the internet front over the tunnel: Kestrel gets a second kind of listener, whose connections
    /// are HTTP/2 inside WebSockets this process keeps open to the front (a no-op without Internet:FrontUrl and Internet:Key).
    /// Kestrel stops binding the configured URLs once an endpoint is added in code, so they are bound here too.
    /// </summary>
    public static WebApplicationBuilder AddInternetTunnel(this WebApplicationBuilder builder)
    {
        var options = builder.Configuration.GetSection("Internet").Get<TunnelOptions>() ?? new TunnelOptions();
        builder.Services.AddSingleton(options);
        if (!options.Enabled) return builder;
        builder.Services.AddSingleton<IConnectionListenerFactory, TunnelListenerFactory>();
        var urls = builder.WebHost.GetSetting(WebHostDefaults.ServerUrlsKey) ?? builder.Configuration["urls"] ?? "http://localhost:5000";
        builder.WebHost.ConfigureKestrel(k =>
        {
            foreach (var url in urls.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var uri = new Uri(url.Replace("://+", "://0.0.0.0").Replace("://*", "://0.0.0.0"));
                if (uri.Host is "0.0.0.0") k.ListenAnyIP(uri.Port);
                else if (uri.Host is "localhost") k.ListenLocalhost(uri.Port);
                else k.Listen(IPAddress.Parse(uri.Host), uri.Port);
            }
            k.Listen(new TunnelEndPoint(new Uri(options.FrontUrl)), o => o.Protocols = HttpProtocols.Http2);
            // A tunnel can die silently (the front's process killed, a proxy dropping the connection without telling
            // either side). HTTP/2 PINGs find that out: no answer within the timeout closes the connection, and the
            // listener opens a new one. Only HTTP/2 connections (the tunnel) are affected.
            k.Limits.Http2.KeepAlivePingDelay = TimeSpan.FromSeconds(30);
            k.Limits.Http2.KeepAlivePingTimeout = TimeSpan.FromSeconds(30);
        });
        return builder;
    }

    /// <summary>
    /// Marks requests that came through the tunnel (<see cref="IsInternet"/>): their scheme is https, their host the one
    /// the browser asked for, and headers that only the intranet front end may set are removed. The tunnel headers are
    /// removed from every other request. Put it first in the pipeline.
    /// </summary>
    public static IApplicationBuilder UseInternetTunnelOrigin(this IApplicationBuilder app)
    {
        var options = app.ApplicationServices.GetService<TunnelOptions>() ?? new TunnelOptions();
        return app.Use(async (context, next) =>
        {
            var headers = context.Request.Headers;
            if (context.Features.Get<TunnelConnectionFeature>() is not null)
            {
                context.Items[ItemKey] = headers[ClientHeader].ToString();
                context.Request.Scheme = "https";
                if (headers[HostHeader].ToString() is { Length: > 0 } host) context.Request.Host = new HostString(host);
                foreach (var name in options.StripHeaders) headers.Remove(name);
            }
            headers.Remove(ClientHeader);
            headers.Remove(HostHeader);
            await next();
        });
    }

    /// <summary>True when the request came from the internet through the tunnel.</summary>
    public static bool IsInternet(this HttpContext context) => context.Items.ContainsKey(ItemKey);

    /// <summary>The browser's address for a tunneled request (as the internet front saw it), else null.</summary>
    public static string? InternetClient(this HttpContext context) =>
        context.Items.TryGetValue(ItemKey, out var v) && v is string s && s.Length > 0 ? s : null;
}

/// <summary>Kestrel transport for <see cref="TunnelEndPoint"/>; every other endpoint stays with the socket transport.</summary>
public sealed class TunnelListenerFactory(TunnelOptions options, ILogger<TunnelListenerFactory> log) : IConnectionListenerFactory, IConnectionListenerFactorySelector
{
    public bool CanBind(EndPoint endpoint) => endpoint is TunnelEndPoint;

    public ValueTask<IConnectionListener> BindAsync(EndPoint endpoint, CancellationToken cancellationToken = default) =>
        ValueTask.FromResult<IConnectionListener>(new TunnelListener((TunnelEndPoint)endpoint, options, log));
}

/// <summary>
/// Keeps <see cref="TunnelOptions.Connections"/> connections open to the internet front (WebSockets, or sessions of the HTTP
/// transport: <see cref="TunnelOptions.Transport"/>) and hands each to Kestrel as a connection; when one ends (front restart,
/// network drop) another is opened, with a growing pause while the front is unreachable.
/// </summary>
public sealed class TunnelListener : IConnectionListener
{
    private static readonly TimeSpan HttpFallbackFor = TimeSpan.FromMinutes(10);
    private readonly TunnelOptions _options;
    private readonly ILogger _log;
    private readonly Channel<ConnectionContext> _accepted = Channel.CreateUnbounded<ConnectionContext>();
    private readonly CancellationTokenSource _stop = new();
    private readonly List<Task> _loops = [];
    private readonly string _transport;
    private readonly Lazy<HttpClient> _http;
    private long _httpUntil;     // auto: Environment.TickCount64 until which new connections use HTTP (a WebSocket failed)
    private static int _live, _liveHttp;
    /// <summary>Tunnel connections open right now (and how many of them use the HTTP transport), and the last failure (the
    /// online admin health line).</summary>
    public static int Live => Volatile.Read(ref _live);
    public static int LiveHttp => Volatile.Read(ref _liveHttp);
    public static string? LastError { get; private set; }

    /// <summary>The transports of the open connections, for the health line: "websocket", "http (POST 85 ms)", "2 websocket, 1 http".</summary>
    public static string Transports
    {
        get
        {
            int http = LiveHttp, ws = Math.Max(0, Live - http);
            var rtt = HttpTunnelStream.UploadRttMs;
            var httpText = rtt > 0 ? $"http, POST {rtt:F0} ms" : "http";
            return http == 0 ? "websocket" : ws == 0 ? httpText : $"{ws} websocket, {http} {httpText}";
        }
    }

    public TunnelListener(TunnelEndPoint endpoint, TunnelOptions options, ILogger log)
    {
        EndPoint = endpoint;
        _options = options;
        _log = log;
        _transport = (options.Transport ?? "").Trim().ToLowerInvariant() switch
        {
            "http" => "http",
            "websocket" or "ws" => "websocket",
            _ => "auto",
        };
        _http = new Lazy<HttpClient>(() => HttpTunnelStream.CreateClient(options));
        for (var i = 0; i < Math.Max(1, options.Connections); i++) _loops.Add(Task.Run(() => KeepConnectedAsync(_stop.Token)));
        log.LogInformation("Internet tunnel to {Front} ({Count} connections, transport {Transport})", endpoint.Front, Math.Max(1, options.Connections), _transport);
    }

    public EndPoint EndPoint { get; }

    private Uri ConnectUri()
    {
        var b = new UriBuilder(_options.FrontUrl.TrimEnd('/') + TunnelExtensions.ConnectPath);
        b.Scheme = b.Scheme == "https" ? "wss" : "ws";
        return b.Uri;
    }

    private bool UseHttp => _transport == "http" || _transport == "auto" && Environment.TickCount64 < Interlocked.Read(ref _httpUntil);

    private async Task KeepConnectedAsync(CancellationToken stop)
    {
        var backoff = TimeSpan.FromSeconds(1);
        while (!stop.IsCancellationRequested)
        {
            var http = UseHttp;
            TunnelConnection? connection = null;
            try
            {
                connection = http ? await ConnectHttpAsync(stop) : await ConnectWebSocketAsync(stop);
                backoff = TimeSpan.FromSeconds(1);
                await _accepted.Writer.WriteAsync(connection, stop);
                Interlocked.Increment(ref _live);
                if (http) Interlocked.Increment(ref _liveHttp);
                LastError = null;
                _log.LogInformation("Internet tunnel connection {Id} open ({Transport})", connection.ConnectionId, connection.TransportName);
                try
                {
                    // Kestrel serves it until either side ends it. When the HTTP transport's session ends (the front forgot it,
                    // or no answer for 45 s), Kestrel may keep the connection a long while for its open WebSocket streams; it is
                    // aborted after a second so a new connection takes its place at once.
                    if (connection.TransportEnded is { } ended && await Task.WhenAny(connection.Closed, ended) == ended
                        && await Task.WhenAny(connection.Closed, Task.Delay(1000, stop)) != connection.Closed)
                        connection.Abort(new ConnectionAbortedException("the tunnel transport ended"));
                    await connection.Closed;
                }
                finally
                {
                    Interlocked.Decrement(ref _live);
                    if (http) Interlocked.Decrement(ref _liveHttp);
                }
                if (connection.EndReason is { } why) _log.LogInformation("Internet tunnel connection {Id} ended: {Reason}", connection.ConnectionId, why);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { connection?.Abort(new ConnectionAbortedException()); return; }
            catch (Exception ex) when (!http && _transport == "auto")
            {
                // A proxy that cannot carry a WebSocket (Skyhigh's TLS inspection): use the HTTP transport from now on, for a while.
                Interlocked.Exchange(ref _httpUntil, Environment.TickCount64 + (long)HttpFallbackFor.TotalMilliseconds);
                LastError = "WebSocket: " + ex.Message;
                _log.LogWarning("Internet tunnel WebSocket failed ({Message}); using the HTTP transport for {Minutes} minutes", ex.Message, HttpFallbackFor.TotalMinutes);
            }
            catch (Exception ex)
            {
                LastError = (http ? "HTTP: " : "") + ex.Message;
                _log.LogWarning("Internet tunnel connection failed ({Transport}: {Message}); retrying in {Delay}", http ? "http" : "websocket", ex.Message, backoff);
                try { await Task.Delay(backoff, stop); } catch (OperationCanceledException) { return; }
                backoff = TimeSpan.FromSeconds(Math.Min(30, backoff.TotalSeconds * 2));
            }
        }
    }

    private async Task<TunnelConnection> ConnectWebSocketAsync(CancellationToken stop)
    {
        var socket = new ClientWebSocket();
        socket.Options.SetRequestHeader(TunnelExtensions.KeyHeader, _options.Key);
        // also the key's SHA-256 as a subprotocol: Skyhigh's TLS inspection (aiservices) drops the key header on the upgrade
        socket.Options.AddSubProtocol("pe-tunnel." + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(_options.Key))).ToLowerInvariant());
        socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
        socket.Options.CollectHttpResponseDetails = true;
        if (!string.IsNullOrEmpty(_options.Proxy)) socket.Options.Proxy = new WebProxy(_options.Proxy);
        try
        {
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(30));
                await socket.ConnectAsync(ConnectUri(), timeout.Token);
            }
            if (socket.HttpResponseHeaders?.ContainsKey(TunnelExtensions.FrontHeader) != true)
                throw new InvalidOperationException("the answer did not come from the internet front");
            return new TunnelConnection(new WebSocketStream(socket), socket.Abort, "websocket", EndPoint);
        }
        catch (Exception)
        {
            socket.Dispose();
            throw;
        }
    }

    private async Task<TunnelConnection> ConnectHttpAsync(CancellationToken stop)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        var stream = await HttpTunnelStream.OpenAsync(_http.Value, _options, timeout.Token);
        return new TunnelConnection(stream, stream.Abort, "http", EndPoint, () => stream.EndReason) { TransportEnded = stream.Ended };
    }

    public async ValueTask<ConnectionContext?> AcceptAsync(CancellationToken cancellationToken = default)
    {
        try { return await _accepted.Reader.ReadAsync(cancellationToken); }
        catch (ChannelClosedException) { return null; }
        catch (OperationCanceledException) { return null; }
    }

    public ValueTask UnbindAsync(CancellationToken cancellationToken = default)
    {
        _stop.Cancel();
        _accepted.Writer.TryComplete();
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        _accepted.Writer.TryComplete();
        try { await Task.WhenAll(_loops).WaitAsync(TimeSpan.FromSeconds(5)); } catch (Exception) { }
        if (_http.IsValueCreated) _http.Value.Dispose();
    }
}

/// <summary>One tunnel connection (a WebSocket, or a session of the HTTP transport) as a Kestrel connection.</summary>
internal sealed class TunnelConnection : ConnectionContext, IConnectionLifetimeFeature, IConnectionEndPointFeature, IConnectionIdFeature,
    IConnectionItemsFeature, IConnectionTransportFeature
{
    private readonly Stream _stream;
    private readonly Action _abort;
    private readonly Func<string?>? _endReason;
    private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenSource _closing = new();
    private static long _next;

    public TunnelConnection(Stream stream, Action abort, string transport, EndPoint local, Func<string?>? endReason = null)
    {
        _stream = stream;
        _abort = abort;
        _endReason = endReason;
        TransportName = transport;
        LocalEndPoint = local;
        ConnectionId = "tunnel-" + Interlocked.Increment(ref _next);
        Transport = new DuplexPipe(PipeReader.Create(stream, new StreamPipeReaderOptions(leaveOpen: true)),
                                   PipeWriter.Create(stream, new StreamPipeWriterOptions(leaveOpen: true)));
        Features.Set<IConnectionLifetimeFeature>(this);
        Features.Set<IConnectionEndPointFeature>(this);
        Features.Set<IConnectionIdFeature>(this);
        Features.Set<IConnectionItemsFeature>(this);
        Features.Set<IConnectionTransportFeature>(this);
        Features.Set(new TunnelConnectionFeature());
    }

    public Task Closed => _closed.Task;
    /// <summary>"websocket" or "http".</summary>
    public string TransportName { get; }
    /// <summary>Why the connection ended, when the transport knows (the HTTP transport).</summary>
    public string? EndReason => _endReason?.Invoke();
    /// <summary>Completes when the transport itself is over (the HTTP transport's session), even if Kestrel has not noticed.</summary>
    public Task? TransportEnded { get; init; }
    public override IDuplexPipe Transport { get; set; }
    public override string ConnectionId { get; set; }
    public override IFeatureCollection Features { get; } = new FeatureCollection();
    public override IDictionary<object, object?> Items { get; set; } = new Dictionary<object, object?>();
    public override CancellationToken ConnectionClosed { get => _closing.Token; set { } }
    public override EndPoint? LocalEndPoint { get; set; }
    public override EndPoint? RemoteEndPoint { get; set; }

    public override void Abort(ConnectionAbortedException abortReason)
    {
        _abort();
        try { _closing.Cancel(); } catch (ObjectDisposedException) { }
        _closed.TrySetResult();
    }

    public override async ValueTask DisposeAsync()
    {
        await Transport.Input.CompleteAsync();
        await Transport.Output.CompleteAsync();
        await _stream.DisposeAsync();
        try { _closing.Cancel(); } catch (ObjectDisposedException) { }
        _closed.TrySetResult();
    }

    private sealed class DuplexPipe(PipeReader input, PipeWriter output) : IDuplexPipe
    {
        public PipeReader Input { get; } = input;
        public PipeWriter Output { get; } = output;
    }
}
