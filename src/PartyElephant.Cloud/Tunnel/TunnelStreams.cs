using System.Net.WebSockets;
using System.Threading.Channels;

namespace PartyElephant.Cloud.Tunnel;

// Adapted from AIServicesPortal src/InternetTunnel (InternetTunnel.Front/Program.cs and InternetTunnel.Client/WebSocketStream.cs):
// the same wire behaviour, so the online service's Tmc.InternetTunnel.Client connects here as it does to the other fronts.

/// <summary>Names shared with Tmc.InternetTunnel.Client (TunnelExtensions there).</summary>
public static class TunnelProtocol
{
    public const string KeyHeader = "X-Tunnel-Key";
    /// <summary>The key's SHA-256 (hex) as a WebSocket subprotocol, for proxies that drop the key header on upgrades.</summary>
    public const string SubProtocolPrefix = "pe-tunnel.";
    /// <summary>On the 101 answer to a tunnel connection: the client only keeps connections that carry it.</summary>
    public const string FrontHeader = "X-Tunnel-Front";
    public const string ConnectPath = "/_tunnel/connect";
    public const string StatusPath = "/_tunnel/status";
    /// <summary>Set by the front only: the browser's address and the host it asked for. Trusted by the origin on tunnel connections only.</summary>
    public const string ClientHeader = "X-Tunnel-Client";
    public const string HostHeader = "X-Tunnel-Host";
}

/// <summary>A byte stream over a WebSocket (binary messages), so an HTTP/2 connection can run inside it. One reader and one
/// writer at a time.</summary>
public sealed class WebSocketStream(WebSocket socket) : Stream
{
    private readonly SemaphoreSlim _send = new(1, 1);
    private int _disposed;

    public WebSocket Socket => socket;

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
    {
        while (true)
        {
            if (socket.State is not (WebSocketState.Open or WebSocketState.CloseSent)) return 0;
            ValueWebSocketReceiveResult r;
            try { r = await socket.ReceiveAsync(buffer, ct); }
            catch (WebSocketException) { return 0; }
            if (r.MessageType == WebSocketMessageType.Close)
            {
                try { if (socket.State == WebSocketState.CloseReceived) await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None); }
                catch (Exception) { }
                return 0;
            }
            if (r.Count > 0 || buffer.Length == 0) return r.Count;
        }
    }

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
    {
        await _send.WaitAsync(ct);
        try { await socket.SendAsync(buffer, WebSocketMessageType.Binary, true, ct); }
        catch (WebSocketException e) { throw new IOException("The tunnel connection closed.", e); }
        finally { _send.Release(); }
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) => ReadAsync(buffer.AsMemory(offset, count), ct).AsTask();
    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken ct) => WriteAsync(buffer.AsMemory(offset, count), ct).AsTask();
    public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();
    public override void Write(byte[] buffer, int offset, int count) => WriteAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();
    public override Task FlushAsync(CancellationToken ct) => Task.CompletedTask;
    public override void Flush() { }
    public override bool CanRead => true;
    public override bool CanWrite => true;
    public override bool CanSeek => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();

    public override async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1) return;
        try
        {
            if (socket.State == WebSocketState.Open)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, timeout.Token);
            }
        }
        catch (Exception) { }
        socket.Dispose();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) DisposeAsync().AsTask().GetAwaiter().GetResult();
    }
}

/// <summary>One of the origin's tunnel connections (a WebSocket, or a session of the HTTP transport) as a stream, with a
/// signal when it ends.</summary>
public sealed class TrackedStream : Stream
{
    private readonly Stream _inner;
    private readonly Func<bool> _alive;

    public TrackedStream(WebSocket socket) : this(new WebSocketStream(socket), () => socket.State == WebSocketState.Open, "websocket", "") { }

    public TrackedStream(Stream inner, Func<bool> alive, string transport, string from)
    {
        _inner = inner;
        _alive = alive;
        Transport = transport;
        From = from;
    }

    public TaskCompletionSource Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public bool Open => _alive() && !Done.Task.IsCompleted;
    /// <summary>"websocket" or "http" (for /_tunnel/status).</summary>
    public string Transport { get; }
    public string From { get; set; }
    public DateTimeOffset Since { get; } = DateTimeOffset.UtcNow;

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
    {
        var n = await _inner.ReadAsync(buffer, ct);
        if (n == 0 && buffer.Length > 0) Done.TrySetResult();
        return n;
    }
    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
    {
        try { await _inner.WriteAsync(buffer, ct); }
        catch (IOException) { Done.TrySetResult(); throw; }
    }
    public override Task<int> ReadAsync(byte[] b, int o, int c, CancellationToken ct) => ReadAsync(b.AsMemory(o, c), ct).AsTask();
    public override Task WriteAsync(byte[] b, int o, int c, CancellationToken ct) => WriteAsync(b.AsMemory(o, c), ct).AsTask();
    public override int Read(byte[] b, int o, int c) => ReadAsync(b, o, c, CancellationToken.None).GetAwaiter().GetResult();
    public override void Write(byte[] b, int o, int c) => WriteAsync(b, o, c, CancellationToken.None).GetAwaiter().GetResult();
    public override Task FlushAsync(CancellationToken ct) => Task.CompletedTask;
    public override void Flush() { }
    public override bool CanRead => true;
    public override bool CanWrite => true;
    public override bool CanSeek => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override async ValueTask DisposeAsync()
    {
        Done.TrySetResult();
        await _inner.DisposeAsync();
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) DisposeAsync().AsTask().GetAwaiter().GetResult();
    }
}

/// <summary>The origin's open tunnel connections; the ones HTTP/2 has not taken yet wait in a queue.</summary>
public sealed class OriginConnections(TunnelEventLog log)
{
    private readonly Channel<TrackedStream> _ready = Channel.CreateUnbounded<TrackedStream>();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<TrackedStream, byte> _open = new();
    public int Count => _open.Count;

    /// <summary>The open connections, oldest first (for /_tunnel/status).</summary>
    public IEnumerable<TrackedStream> Open => _open.Keys.OrderBy(s => s.Since);

    public void Add(TrackedStream s)
    {
        _open.TryAdd(s, 0);
        _ready.Writer.TryWrite(s);
    }

    public void Remove(TrackedStream s) => _open.TryRemove(s, out _);

    /// <summary>Waits up to <paramref name="wait"/> until at least one tunnel connection is open.</summary>
    public async Task<bool> WaitOpenAsync(TimeSpan wait, CancellationToken ct)
    {
        var until = DateTime.UtcNow + wait;
        while (Count == 0)
        {
            if (DateTime.UtcNow >= until) return false;
            await Task.Delay(100, ct);
        }
        return true;
    }

    public async Task<Stream?> TakeAsync(TimeSpan wait, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(wait);
        try
        {
            while (true)
            {
                var s = await _ready.Reader.ReadAsync(timeout.Token);
                if (s.Open) return s;
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            log.Write("no tunnel connection was free in time");
            return null;
        }
    }
}

/// <summary>Tunnel events in a file of their own (stdout through httpPlatformHandler is only flushed when the process
/// ends); kept under 5 MB by moving the full file to .old.</summary>
public sealed class TunnelEventLog(string path, ILogger logger)
{
    private readonly object _gate = new();

    public void Write(string line)
    {
        logger.LogInformation("{Line}", line);
        try
        {
            lock (_gate)
            {
                var info = new FileInfo(path);
                if (info.Exists && info.Length > 5 * 1024 * 1024) File.Move(path, path + ".old", true);
                File.AppendAllText(path, $"{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss.fff}Z {line}{Environment.NewLine}");
            }
        }
        catch (Exception) { }
    }
}
