using System.Buffers;
using System.IO.Pipelines;

// Shared by both ends of the tunnel's HTTP transport: compiled into the online service (the client, HttpTunnelStream.cs)
// and linked into PartyElephant.Cloud (the front, Tunnel/HttpTunnelSessions.cs).
namespace Tmc.InternetTunnel;

/// <summary>
/// The tunnel's HTTP transport, for networks whose proxy cannot carry a WebSocket (aiservices: Skyhigh's TLS inspection turns
/// the upgrade into a plain HTTP/1.1 request). The byte stream of one tunnel connection (the HTTP/2 connection between the
/// front's SocketsHttpHandler and the service's Kestrel) travels in ordinary, finite HTTPS requests, in the manner of
/// DeskFerry's acknowledged POST/GET streams:
/// <list type="bullet">
/// <item><c>POST {front}/_tunnel/http/open</c> creates a session; the answer's body (and <c>X-Tunnel-Session</c>) is its id.</item>
/// <item><c>POST .../{id}/up</c> carries client→front bytes: the body is the bytes, <c>X-Tunnel-Offset</c> the stream offset of
/// the first. Several travel at once; the front puts them back in order and drops what it already has.</item>
/// <item><c>GET .../{id}/down?ack=&amp;wait=</c> (or <c>POST .../{id}/down</c> with the parameters in headers, <see cref="DownPost"/>) is a short long-poll: it answers as soon as front→client bytes are queued
/// (at most <see cref="MaxDownBytes"/>), else after <c>wait</c> seconds with none. A couple wait at the front at all times.</item>
/// <item><c>POST .../{id}/close</c> ends the session.</item>
/// </list>
/// Sequence numbers are byte offsets in each direction. Every answer carries <c>X-Tunnel-Ack</c> (what the front received in
/// order); every request carries the client's receive offset (<c>ack=</c> on GETs, <c>X-Tunnel-Ack</c> on POSTs). A sender keeps
/// bytes until they are acknowledged and sends them again after a failed request (or 5 s without progress), so a lost,
/// repeated or reordered request never corrupts the stream. Every request carries the tunnel key.
/// </summary>
public static class HttpTunnelProtocol
{
    public const string BasePath = "/_tunnel/http";
    public const string OpenSegment = "open";
    public const string SessionHeader = "X-Tunnel-Session";
    public const string OffsetHeader = "X-Tunnel-Offset";
    public const string AckHeader = "X-Tunnel-Ack";
    /// <summary>"base64" on a POST whose body is base64 text; <c>enc=b64</c> asks the same of a GET's answer (for proxies that
    /// scan or block binary bodies).</summary>
    public const string EncodingHeader = "X-Tunnel-Encoding";
    /// <summary>On the answer to <c>open</c>: what this front supports beyond the first version (comma-separated).</summary>
    public const string FeaturesHeader = "X-Tunnel-Features";
    /// <summary>Feature: <c>POST .../down</c> (empty body) with its parameters in headers (<see cref="AckHeader"/>,
    /// <see cref="WaitHeader"/>, <see cref="RewindHeader"/>, <see cref="EncodingHeader"/> "base64") instead of the GET's query
    /// string: a URL without a query comes back about 45 ms sooner through Skyhigh (measured on aiservices, 2026-12-16), and a
    /// POST is never cached.</summary>
    public const string DownPost = "down-post";
    public const string WaitHeader = "X-Tunnel-Wait";
    public const string RewindHeader = "X-Tunnel-Rewind";
    /// <summary>Largest upload body (before base64).</summary>
    public const int MaxUpBytes = 128 * 1024;
    /// <summary>Largest download body (before base64).</summary>
    public const int MaxDownBytes = 256 * 1024;
    /// <summary>Unacknowledged bytes a sender keeps before its writer waits.</summary>
    public const int MaxBuffered = 4 * 1024 * 1024;
    /// <summary>Sent bytes unacknowledged this long are sent again (their request probably hangs at a proxy).</summary>
    public static readonly TimeSpan ResendAfter = TimeSpan.FromSeconds(5);
}

/// <summary>
/// The sending half of one direction: bytes written wait here until the peer acknowledges them. <see cref="Claim"/> hands out
/// the next unsent range (for one request); <see cref="Rewind"/> makes everything unacknowledged unsent again after a failure.
/// </summary>
public sealed class TunnelSendBuffer(int capacity = HttpTunnelProtocol.MaxBuffered)
{
    private readonly object _gate = new();
    private byte[] _buf = new byte[16 * 1024];
    private int _start, _count;            // unacknowledged bytes: _buf[_start .. _start+_count) = offsets [_acked .. _acked+_count)
    private long _acked, _dispatched;
    private long _progress = Environment.TickCount64;
    private bool _completed, _failed;
    private TaskCompletionSource _changed = NewSignal();

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes at the next change (bytes written, acknowledged, rewound, completed). Take it before checking state.</summary>
    public Task Changed { get { lock (_gate) return _changed.Task; } }
    public long Acked { get { lock (_gate) return _acked; } }
    public long Dispatched { get { lock (_gate) return _dispatched; } }
    public long Written { get { lock (_gate) return _acked + _count; } }
    public bool HasUnsent { get { lock (_gate) return _dispatched < _acked + _count; } }
    /// <summary>The writer is done (no more bytes will come).</summary>
    public bool Completed { get { lock (_gate) return _completed || _failed; } }
    public bool Failed { get { lock (_gate) return _failed; } }

    /// <summary>How long sent bytes have waited for an acknowledgement without progress (zero when none are outstanding).</summary>
    public TimeSpan Stalled
    {
        get { lock (_gate) return _dispatched > _acked ? TimeSpan.FromMilliseconds(Environment.TickCount64 - _progress) : TimeSpan.Zero; }
    }

    private void Pulse()
    {
        var old = _changed;
        _changed = NewSignal();
        old.TrySetResult();
    }

    public async ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        while (data.Length > 0)
        {
            Task wait;
            lock (_gate)
            {
                if (_failed || _completed) throw new IOException("The tunnel connection closed.");
                var room = capacity - _count;
                if (room > 0)
                {
                    var n = Math.Min(room, data.Length);
                    Append(data.Span[..n]);
                    data = data[n..];
                    Pulse();
                    continue;
                }
                wait = _changed.Task;
            }
            await wait.WaitAsync(ct);
        }
    }

    private void Append(ReadOnlySpan<byte> data)
    {
        if (_start + _count + data.Length > _buf.Length)
        {
            if (_count + data.Length <= _buf.Length) Buffer.BlockCopy(_buf, _start, _buf, 0, _count);
            else
            {
                var bigger = new byte[Math.Max(_buf.Length * 2, _count + data.Length)];
                Buffer.BlockCopy(_buf, _start, bigger, 0, _count);
                _buf = bigger;
            }
            _start = 0;
        }
        data.CopyTo(_buf.AsSpan(_start + _count));
        _count += data.Length;
    }

    /// <summary>The next unsent range, at most <paramref name="max"/> bytes, now counted as sent; null when all is sent.</summary>
    public (long Offset, byte[] Data)? Claim(int max)
    {
        lock (_gate)
        {
            var end = _acked + _count;
            if (_dispatched >= end) return null;
            if (_dispatched == _acked) _progress = Environment.TickCount64;    // the first outstanding bytes: their clock starts
            var n = (int)Math.Min(max, end - _dispatched);
            var data = _buf.AsSpan(_start + (int)(_dispatched - _acked), n).ToArray();
            var offset = _dispatched;
            _dispatched += n;
            return (offset, data);
        }
    }

    /// <summary>The peer has every byte before <paramref name="upTo"/>. Ignores stale and impossible values.</summary>
    public void Ack(long upTo)
    {
        lock (_gate)
        {
            if (upTo <= _acked || upTo > _acked + _count) return;
            var n = (int)(upTo - _acked);
            _start += n;
            _count -= n;
            _acked = upTo;
            if (_count == 0) _start = 0;
            if (_dispatched < _acked) _dispatched = _acked;
            _progress = Environment.TickCount64;
            Pulse();
        }
    }

    /// <summary>Everything unacknowledged counts as unsent again (a request failed, or its answer is overdue).</summary>
    public void Rewind()
    {
        lock (_gate)
        {
            if (_dispatched <= _acked) return;
            _dispatched = _acked;
            _progress = Environment.TickCount64;
            Pulse();
        }
    }

    /// <summary>No more bytes will be written; what is queued is still delivered.</summary>
    public void Complete() { lock (_gate) { _completed = true; Pulse(); } }

    /// <summary>The connection is gone: writers fail at once.</summary>
    public void Fail() { lock (_gate) { _failed = true; Pulse(); } }
}

/// <summary>
/// The receiving half of one direction: ranges arrive in any order, any number of times; the bytes come out of
/// <see cref="ReadAsync"/> exactly once, in order. <see cref="Received"/> is the acknowledgement to send back.
/// </summary>
public sealed class TunnelReceiveBuffer
{
    private const int AheadLimit = 8 * 1024 * 1024;
    private readonly Pipe _pipe = new(new PipeOptions(pauseWriterThreshold: 1024 * 1024, resumeWriterThreshold: 512 * 1024, useSynchronizationContext: false));
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly SortedDictionary<long, byte[]> _ahead = new();
    private readonly CancellationTokenSource _abort = new();
    private int _aheadBytes;
    private long _received;
    private bool _completed;

    /// <summary>Every byte before this offset has arrived.</summary>
    public long Received => Interlocked.Read(ref _received);
    public bool IsCompleted => Volatile.Read(ref _completed);

    /// <summary>Takes one range. False when it cannot be held (too far ahead of a missing range): the sender must send again.</summary>
    public async ValueTask<bool> AcceptAsync(long offset, ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        if (data.Length == 0 || offset < 0) return true;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _abort.Token);
        try { await _lock.WaitAsync(linked.Token); }
        catch (OperationCanceledException) when (_abort.IsCancellationRequested) { return true; }
        try
        {
            if (_completed) return true;
            var received = _received;
            if (offset + data.Length <= received) return true;                      // a repeat
            if (offset > received)
            {
                if (_ahead.TryGetValue(offset, out var held) && held.Length >= data.Length) return true;
                if (_aheadBytes + data.Length - (held?.Length ?? 0) > AheadLimit) return false;
                _aheadBytes += data.Length - (held?.Length ?? 0);
                _ahead[offset] = data.ToArray();
                return true;
            }
            Deliver(data.Span[(int)(received - offset)..]);
            while (_ahead.Count > 0)
            {
                var (at, bytes) = _ahead.First();
                if (at > _received) break;
                _ahead.Remove(at);
                _aheadBytes -= bytes.Length;
                if (at + bytes.Length > _received) Deliver(bytes.AsSpan((int)(_received - at)));
            }
            // the bytes are the reader's now (and acknowledged); waiting here is only backpressure
            try { await _pipe.Writer.FlushAsync(linked.Token); }
            catch (OperationCanceledException) when (_abort.IsCancellationRequested) { }
            return true;
        }
        finally { _lock.Release(); }
    }

    private void Deliver(ReadOnlySpan<byte> bytes)
    {
        _pipe.Writer.Write(bytes);
        Interlocked.Exchange(ref _received, _received + bytes.Length);
    }

    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct)
    {
        while (true)
        {
            ReadResult r;
            try { r = await _pipe.Reader.ReadAsync(ct); }
            catch (InvalidOperationException) { return 0; }     // the reader was completed (disposed)
            var data = r.Buffer;
            if (data.Length > 0)
            {
                // a zero-byte read (SocketsHttpHandler waits for data that way) returns once bytes are there, leaving them unread
                if (buffer.Length == 0) { _pipe.Reader.AdvanceTo(data.Start); return 0; }
                var n = (int)Math.Min(data.Length, buffer.Length);
                data.Slice(0, n).CopyTo(buffer.Span);
                _pipe.Reader.AdvanceTo(data.GetPosition(n));
                return n;
            }
            _pipe.Reader.AdvanceTo(data.Start, data.End);
            if (r.IsCompleted || r.IsCanceled) return 0;
        }
    }

    /// <summary>No more bytes: the reader gets what is queued, then the end of the stream.</summary>
    public void Complete()
    {
        if (Volatile.Read(ref _completed)) return;
        _abort.Cancel();          // a writer waiting on backpressure lets go of the lock
        _lock.Wait();
        try
        {
            if (_completed) return;
            Volatile.Write(ref _completed, true);
            _pipe.Writer.Complete();
        }
        finally { _lock.Release(); }
    }

    /// <summary>The reader is done (the stream was disposed).</summary>
    public void CompleteReader()
    {
        Complete();
        try { _pipe.Reader.Complete(); } catch (InvalidOperationException) { }
    }
}
