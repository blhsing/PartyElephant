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
/// </summary>
public sealed class TunnelOptions
{
    public string FrontUrl { get; set; } = "";
    public string Key { get; set; } = "";
    public string? Proxy { get; set; }
    public int Connections { get; set; } = 2;
    public string[] StripHeaders { get; set; } = [];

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
/// Keeps <see cref="TunnelOptions.Connections"/> WebSockets open to the internet front and hands each to Kestrel as a
/// connection; when one ends (front restart, network drop) another is opened, with a growing pause while the front is
/// unreachable.
/// </summary>
public sealed class TunnelListener : IConnectionListener
{
    private readonly TunnelOptions _options;
    private readonly ILogger _log;
    private readonly Channel<ConnectionContext> _accepted = Channel.CreateUnbounded<ConnectionContext>();
    private readonly CancellationTokenSource _stop = new();
    private readonly List<Task> _loops = [];
    private static int _live;
    /// <summary>Tunnel connections open right now, and the last failure (the online admin health line).</summary>
    public static int Live => Volatile.Read(ref _live);
    public static string? LastError { get; private set; }

    public TunnelListener(TunnelEndPoint endpoint, TunnelOptions options, ILogger log)
    {
        EndPoint = endpoint;
        _options = options;
        _log = log;
        for (var i = 0; i < Math.Max(1, options.Connections); i++) _loops.Add(Task.Run(() => KeepConnectedAsync(_stop.Token)));
        log.LogInformation("Internet tunnel to {Front} ({Count} connections)", endpoint.Front, Math.Max(1, options.Connections));
    }

    public EndPoint EndPoint { get; }

    private Uri ConnectUri()
    {
        var b = new UriBuilder(_options.FrontUrl.TrimEnd('/') + TunnelExtensions.ConnectPath);
        b.Scheme = b.Scheme == "https" ? "wss" : "ws";
        return b.Uri;
    }

    private async Task KeepConnectedAsync(CancellationToken stop)
    {
        var backoff = TimeSpan.FromSeconds(1);
        while (!stop.IsCancellationRequested)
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
                backoff = TimeSpan.FromSeconds(1);
                var connection = new TunnelConnection(new WebSocketStream(socket), EndPoint);
                await _accepted.Writer.WriteAsync(connection, stop);
                Interlocked.Increment(ref _live); LastError = null;
                try { await connection.Closed; } finally { Interlocked.Decrement(ref _live); }   // Kestrel serves it until either side ends it
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { socket.Dispose(); return; }
            catch (Exception ex)
            {
                socket.Dispose();
                LastError = ex.Message;
                _log.LogWarning("Internet tunnel connection failed ({Message}); retrying in {Delay}", ex.Message, backoff);
                try { await Task.Delay(backoff, stop); } catch (OperationCanceledException) { return; }
                backoff = TimeSpan.FromSeconds(Math.Min(30, backoff.TotalSeconds * 2));
            }
        }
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
    }
}

/// <summary>One tunnel WebSocket as a Kestrel connection.</summary>
internal sealed class TunnelConnection : ConnectionContext, IConnectionLifetimeFeature, IConnectionEndPointFeature, IConnectionIdFeature,
    IConnectionItemsFeature, IConnectionTransportFeature
{
    private readonly WebSocketStream _stream;
    private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenSource _closing = new();
    private static long _next;

    public TunnelConnection(WebSocketStream stream, EndPoint local)
    {
        _stream = stream;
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
    public override IDuplexPipe Transport { get; set; }
    public override string ConnectionId { get; set; }
    public override IFeatureCollection Features { get; } = new FeatureCollection();
    public override IDictionary<object, object?> Items { get; set; } = new Dictionary<object, object?>();
    public override CancellationToken ConnectionClosed { get => _closing.Token; set { } }
    public override EndPoint? LocalEndPoint { get; set; }
    public override EndPoint? RemoteEndPoint { get; set; }

    public override void Abort(ConnectionAbortedException abortReason)
    {
        _stream.Socket.Abort();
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
