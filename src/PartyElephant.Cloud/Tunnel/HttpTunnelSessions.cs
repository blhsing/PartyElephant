using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Tmc.InternetTunnel;

namespace PartyElephant.Cloud.Tunnel;

/// <summary>
/// One session of the tunnel's HTTP transport (<see cref="HttpTunnelProtocol"/>) at the front: the same kind of byte stream a
/// tunnel WebSocket gives (<see cref="WebSocketStream"/>), so the HTTP/2 connection to the origin runs over it unchanged.
/// Reads return what the origin's POSTs carried, in order; writes wait for the origin's GETs.
/// </summary>
public sealed class HttpTunnelSession : Stream
{
    private readonly TaskCompletionSource _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private long _lastSeen = Environment.TickCount64;
    private int _active;

    public HttpTunnelSession(string id, string from)
    {
        Id = id;
        From = from;
    }

    public string Id { get; }
    public string From { get; }
    /// <summary>Front → origin bytes, waiting for the GETs.</summary>
    public TunnelSendBuffer Down { get; } = new();
    /// <summary>Origin → front bytes, from the POSTs.</summary>
    public TunnelReceiveBuffer Up { get; } = new();
    /// <summary>Completes when the session is over (either side closed it, or it expired).</summary>
    public Task Ended => _ended.Task;
    public bool IsEnded => _ended.Task.IsCompleted;
    public long Requests;

    public TimeSpan Idle => Volatile.Read(ref _active) > 0 ? TimeSpan.Zero : TimeSpan.FromMilliseconds(Environment.TickCount64 - Interlocked.Read(ref _lastSeen));

    /// <summary>Marks a request in progress (the session is not idle while one waits).</summary>
    public IDisposable Use()
    {
        Interlocked.Increment(ref _active);
        Interlocked.Increment(ref Requests);
        Interlocked.Exchange(ref _lastSeen, Environment.TickCount64);
        return new Release(this);
    }

    private void Leave()
    {
        Interlocked.Exchange(ref _lastSeen, Environment.TickCount64);
        Interlocked.Decrement(ref _active);
    }

    private sealed class Release(HttpTunnelSession s) : IDisposable
    {
        private int _done;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _done, 1) == 1) return;
            s.Leave();
        }
    }

    /// <summary>The origin closed the session, or it expired: reads end, writes fail.</summary>
    public void Abort()
    {
        Down.Fail();
        Up.Complete();
        _ended.TrySetResult();
    }

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) => Up.ReadAsync(buffer, ct);
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default) => Down.WriteAsync(buffer, ct);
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

    /// <summary>The front closed the connection: what it wrote last (a GOAWAY) still goes down, then the GETs answer 410.</summary>
    public override ValueTask DisposeAsync()
    {
        Down.Complete();
        Up.CompleteReader();
        _ended.TrySetResult();
        return ValueTask.CompletedTask;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) DisposeAsync().AsTask().GetAwaiter().GetResult();
    }
}

/// <summary>
/// The HTTP transport's endpoints at the front (<c>{path base}/_tunnel/http/...</c>, <see cref="HttpTunnelProtocol"/>) and its
/// sessions. Authentication (the tunnel key, on every request) is the caller's; sessions idle longer than
/// <see cref="TunnelFrontOptions.HttpIdleSeconds"/> expire.
/// </summary>
public sealed class HttpTunnelSessions : IDisposable
{
    private const int MaxSessions = 64;
    private readonly ConcurrentDictionary<string, HttpTunnelSession> _sessions = new(StringComparer.Ordinal);
    private readonly TimeSpan _idle;
    private readonly TunnelEventLog _log;
    private readonly Action<HttpTunnelSession> _opened;
    private readonly Timer _sweep;

    public HttpTunnelSessions(TimeSpan idle, TunnelEventLog log, Action<HttpTunnelSession> opened)
    {
        _idle = idle;
        _log = log;
        _opened = opened;
        _sweep = new Timer(_ => Sweep(), null, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2));
    }

    public int Count => _sessions.Count;

    public void Dispose() => _sweep.Dispose();

    private void Sweep()
    {
        foreach (var (id, s) in _sessions)
        {
            if (s.IsEnded && s.Idle > TimeSpan.FromSeconds(5) || s.Idle > _idle)
            {
                if (!_sessions.TryRemove(id, out _)) continue;
                if (!s.IsEnded) _log.Write($"http session {Short(id)} expired after {_idle.TotalSeconds:F0} s without a request");
                s.Abort();
            }
        }
    }

    private static string Short(string id) => id[..8];

    /// <summary>Serves <c>/_tunnel/http/{rest}</c> for an authenticated request.</summary>
    public async Task HandleAsync(HttpContext context, string rest)
    {
        var response = context.Response;
        response.Headers[TunnelProtocol.FrontHeader] = "1";
        response.Headers.CacheControl = "no-store, no-transform";
        var method = context.Request.Method;
        if (rest == HttpTunnelProtocol.OpenSegment)
        {
            if (!HttpMethods.IsPost(method)) { response.StatusCode = 405; return; }
            await OpenAsync(context);
            return;
        }
        var slash = rest.IndexOf('/');
        if (slash <= 0) { response.StatusCode = 404; return; }
        var (id, verb) = (rest[..slash], rest[(slash + 1)..]);
        if (!_sessions.TryGetValue(id, out var session)) { response.StatusCode = 404; return; }
        using var use = session.Use();
        switch (verb)
        {
            case "up" when HttpMethods.IsPost(method): await UpAsync(context, session); break;
            case "down" when HttpMethods.IsGet(method): await DownAsync(context, session); break;
            case "close" when HttpMethods.IsPost(method):
                if (_sessions.TryRemove(id, out _)) _log.Write($"http session {Short(id)} closed by the origin");
                session.Abort();
                response.ContentLength = 0;
                break;
            default: response.StatusCode = 404; break;
        }
    }

    private async Task OpenAsync(HttpContext context)
    {
        if (_sessions.Count >= MaxSessions) { context.Response.StatusCode = 503; return; }
        var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        var session = new HttpTunnelSession(id, TunnelFront.ClientAddress(context));
        _sessions[id] = session;
        _opened(session);
        _log.Write($"http session {Short(id)} opened from {session.From} ({_sessions.Count} sessions)");
        context.Response.Headers[HttpTunnelProtocol.SessionHeader] = id;
        context.Response.ContentType = "text/plain";
        await context.Response.WriteAsync(id);
    }

    private static long? Long(string? value) => long.TryParse(value, out var v) && v >= 0 ? v : null;

    private static async Task UpAsync(HttpContext context, HttpTunnelSession session)
    {
        var request = context.Request;
        var response = context.Response;
        if (Long(request.Headers[HttpTunnelProtocol.AckHeader]) is { } ack) session.Down.Ack(ack);
        if (Long(request.Headers[HttpTunnelProtocol.OffsetHeader]) is not { } offset) { response.StatusCode = 400; return; }
        var base64 = request.Headers[HttpTunnelProtocol.EncodingHeader] == "base64";
        var limit = base64 ? HttpTunnelProtocol.MaxUpBytes / 3 * 4 + 8 : HttpTunnelProtocol.MaxUpBytes;
        if (request.ContentLength > limit) { response.StatusCode = 413; return; }
        using var body = new MemoryStream();
        var buffer = new byte[16 * 1024];
        int n;
        while ((n = await request.Body.ReadAsync(buffer, context.RequestAborted)) > 0)
        {
            body.Write(buffer, 0, n);
            if (body.Length > limit) { response.StatusCode = 413; return; }
        }
        byte[] data;
        try { data = base64 ? Convert.FromBase64String(Encoding.ASCII.GetString(body.GetBuffer(), 0, (int)body.Length)) : body.ToArray(); }
        catch (FormatException) { response.StatusCode = 400; return; }
        if (!session.IsEnded && !await session.Up.AcceptAsync(offset, data, context.RequestAborted))
        {
            response.StatusCode = 503;      // too far ahead of a missing range: the origin sends it again
            return;
        }
        response.Headers[HttpTunnelProtocol.AckHeader] = session.Up.Received.ToString();
        response.ContentLength = 0;
    }

    private static async Task DownAsync(HttpContext context, HttpTunnelSession session)
    {
        var query = context.Request.Query;
        var down = session.Down;
        if (Long(query["ack"]) is { } ack) down.Ack(ack);
        if (query["rewind"] == "1") down.Rewind();      // an answer was lost on the way: send everything unacknowledged again
        var wait = TimeSpan.FromSeconds(Math.Clamp(Long(query["wait"]) ?? 10, 0, 25));
        var base64 = query["enc"] == "b64";
        var deadline = Environment.TickCount64 + (long)wait.TotalMilliseconds;
        var ct = context.RequestAborted;
        var woken = false;
        while (true)
        {
            var changed = down.Changed;
            // let the writes of one burst (HTTP/2 HEADERS and DATA frames) land in the same answer
            if (woken) { await Task.Yield(); woken = false; }
            if (down.Stalled >= HttpTunnelProtocol.ResendAfter) down.Rewind();     // an answer hangs somewhere: send it again
            if (down.Claim(HttpTunnelProtocol.MaxDownBytes) is { } chunk)
            {
                await AnswerAsync(context, session, chunk.Offset, chunk.Data, base64);
                return;
            }
            if (down.Completed || session.IsEnded)
            {
                context.Response.StatusCode = 410;
                return;
            }
            var left = deadline - Environment.TickCount64;
            if (left <= 0 || ct.IsCancellationRequested)
            {
                if (!ct.IsCancellationRequested) await AnswerAsync(context, session, down.Dispatched, [], base64);
                return;
            }
            try
            {
                await changed.WaitAsync(TimeSpan.FromMilliseconds(Math.Min(left, 1000)), ct);
                woken = true;
            }
            catch (TimeoutException) { }
            catch (OperationCanceledException) { return; }
        }
    }

    private static async Task AnswerAsync(HttpContext context, HttpTunnelSession session, long offset, byte[] data, bool base64)
    {
        var response = context.Response;
        response.Headers[HttpTunnelProtocol.OffsetHeader] = offset.ToString();
        response.Headers[HttpTunnelProtocol.AckHeader] = session.Up.Received.ToString();
        byte[] body = data;
        if (base64 && data.Length > 0)
        {
            body = Encoding.ASCII.GetBytes(Convert.ToBase64String(data));
            response.Headers[HttpTunnelProtocol.EncodingHeader] = "base64";
            response.ContentType = "text/plain";
        }
        else response.ContentType = "application/octet-stream";
        response.ContentLength = body.Length;
        try { await response.Body.WriteAsync(body, context.RequestAborted); }
        catch (Exception) { }     // lost on the way: the origin asks for it again (rewind) or the front resends it after a while
    }
}
