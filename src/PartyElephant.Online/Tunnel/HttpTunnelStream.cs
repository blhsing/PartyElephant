using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;

namespace Tmc.InternetTunnel;

/// <summary>
/// One tunnel connection over the HTTP transport (<see cref="HttpTunnelProtocol"/>), as a byte stream for Kestrel: writes go
/// up in pipelined POSTs (up to <see cref="TunnelOptions.HttpUploads"/> at once), and <see cref="TunnelOptions.HttpDownloads"/>
/// GETs always wait at the front for the bytes coming down. Ends (reads return 0) when the front ends the session, or when no
/// request has succeeded for <see cref="DeadAfter"/>.
/// </summary>
public sealed class HttpTunnelStream : Stream
{
    public static readonly TimeSpan DeadAfter = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan UploadTimeout = TimeSpan.FromSeconds(20);

    private readonly HttpClient _http;
    private readonly string _session;       // {front}/_tunnel/http/{id}/
    private readonly string _key;
    private readonly string? _cookie;
    private readonly int _wait;
    private readonly bool _base64;
    private readonly bool _downPost;     // the front takes POST .../down with header parameters (HttpTunnelProtocol.DownPost)
    private readonly TunnelSendBuffer _up = new();
    private readonly TunnelReceiveBuffer _down = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _slots;
    private readonly Task[] _loops;
    private long _lastOk = Environment.TickCount64;
    private long _polls;
    private int _rewindDown;
    private int _inflight;
    private int _ended;
    private static double _rttMs;

    public string Id { get; }
    /// <summary>Why the session ended (null while it lives).</summary>
    public string? EndReason { get; private set; }
    /// <summary>Smoothed round trip of the upload POSTs, over every HTTP session of this process (the admin health line).</summary>
    public static double UploadRttMs => Volatile.Read(ref _rttMs);

    private HttpTunnelStream(HttpClient http, string frontUrl, string id, string key, string? cookie, TunnelOptions options, bool downPost)
    {
        _http = http;
        Id = id;
        _session = frontUrl.TrimEnd('/') + HttpTunnelProtocol.BasePath + "/" + id + "/";
        _key = key;
        _cookie = cookie;
        _wait = Math.Clamp(options.HttpPollSeconds, 1, 25);
        _base64 = options.HttpBase64;
        _downPost = downPost;
        _slots = new SemaphoreSlim(Math.Clamp(options.HttpUploads, 1, 16));
        _loops = [Task.Run(UpLoopAsync), .. Enumerable.Range(0, Math.Clamp(options.HttpDownloads, 1, 8)).Select(_ => Task.Run(DownLoopAsync))];
    }

    /// <summary>The HTTP client for these sessions: through <see cref="TunnelOptions.Proxy"/>, connections kept alive.</summary>
    public static HttpClient CreateClient(TunnelOptions options) => new(new SocketsHttpHandler
    {
        Proxy = string.IsNullOrEmpty(options.Proxy) ? null : new WebProxy(options.Proxy),
        UseCookies = false,
        AllowAutoRedirect = false,
        AutomaticDecompression = DecompressionMethods.None,
        ConnectTimeout = TimeSpan.FromSeconds(15),
        PooledConnectionIdleTimeout = TimeSpan.FromSeconds(60),
        PooledConnectionLifetime = TimeSpan.FromMinutes(10),
        MaxConnectionsPerServer = int.MaxValue,
        // counted for the health line: every new connection is a CONNECT and a TLS handshake through the proxy
        ConnectCallback = async (context, ct) =>
        {
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try { await socket.ConnectAsync(context.DnsEndPoint, ct); }
            catch { socket.Dispose(); throw; }
            HttpTunnelStats.Connected();
            return new NetworkStream(socket, ownsSocket: true);
        },
    }) { Timeout = Timeout.InfiniteTimeSpan };

    /// <summary>Opens a session at the front. Throws when the front (or something posing as it) refuses.</summary>
    public static async Task<HttpTunnelStream> OpenAsync(HttpClient http, TunnelOptions options, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, options.FrontUrl.TrimEnd('/') + HttpTunnelProtocol.BasePath + "/" + HttpTunnelProtocol.OpenSegment)
        {
            Content = new ByteArrayContent([]),
        };
        Prepare(request, options.Key, null);
        using var response = await http.SendAsync(request, ct);
        if (!response.Headers.Contains(TunnelExtensions.FrontHeader))
            throw new InvalidOperationException($"the answer did not come from the internet front ({(int)response.StatusCode})");
        if (!response.IsSuccessStatusCode) throw new HttpRequestException($"the front refused the HTTP session ({(int)response.StatusCode})");
        var id = (await response.Content.ReadAsStringAsync(ct)).Trim();
        if (id.Length is 0 or > 64 || !id.All(char.IsAsciiLetterOrDigit)) throw new InvalidOperationException("the front's session id is malformed");
        // the App Service affinity cookie (ARRAffinity), should the front ever run on more than one instance
        string? cookie = response.Headers.TryGetValues("Set-Cookie", out var cookies)
            ? string.Join("; ", cookies.Select(c => c.Split(';')[0].Trim()).Where(c => c.Contains('=')))
            : null;
        var downPost = response.Headers.TryGetValues(HttpTunnelProtocol.FeaturesHeader, out var features)
            && features.SelectMany(f => f.Split(',', StringSplitOptions.TrimEntries)).Contains(HttpTunnelProtocol.DownPost);
        return new HttpTunnelStream(http, options.FrontUrl, id, options.Key, string.IsNullOrEmpty(cookie) ? null : cookie, options, downPost && options.HttpDownPost);
    }

    private static void Prepare(HttpRequestMessage request, string key, string? cookie)
    {
        request.Headers.TryAddWithoutValidation(TunnelExtensions.KeyHeader, key);
        request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true, NoStore = true };
        if (cookie is not null) request.Headers.TryAddWithoutValidation("Cookie", cookie);
    }

    private static long? HeaderLong(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values) && long.TryParse(values.FirstOrDefault(), out var v) ? v : null;

    private bool Stopping => _stop.IsCancellationRequested;

    private void Ok() => Interlocked.Exchange(ref _lastOk, Environment.TickCount64);

    /// <summary>A request failed: the session is dead once nothing has succeeded for <see cref="DeadAfter"/>.</summary>
    private void Failed(string why)
    {
        HttpTunnelStats.Failure();
        if (Environment.TickCount64 - Interlocked.Read(ref _lastOk) > DeadAfter.TotalMilliseconds) End("no answer from the front for " + DeadAfter.TotalSeconds + " s (" + why + ")");
    }

    /// <summary>The front's answer about the session itself: 404 (unknown, e.g. expired or the front restarted) or 410 (ended).</summary>
    private bool SessionGone(HttpResponseMessage response)
    {
        if (response.StatusCode is not (HttpStatusCode.NotFound or HttpStatusCode.Gone)) return false;
        End(response.StatusCode == HttpStatusCode.Gone ? "the front ended the session" : "the front does not know the session");
        return true;
    }

    private void End(string reason)
    {
        if (Interlocked.Exchange(ref _ended, 1) == 1) return;
        EndReason = reason;
        _up.Fail();
        _stop.Cancel();
        _down.Complete();
        _endedSignal.TrySetResult();
    }

    private readonly TaskCompletionSource _endedSignal = new(TaskCreationOptions.RunContinuationsAsynchronously);
    /// <summary>Completes when the session is over (<see cref="EndReason"/>). Kestrel can take a while to notice on its own while
    /// long-lived streams (WebSockets) are open on the connection, so the listener aborts the connection then.</summary>
    public Task Ended => _endedSignal.Task;

    // ---------------------------------------------------------------- client → front

    private async Task UpLoopAsync()
    {
        var failures = 0;
        while (!Stopping)
        {
            try
            {
                await _slots.WaitAsync(_stop.Token);
                (long Offset, byte[] Data)? chunk;
                while (true)
                {
                    var changed = _up.Changed;
                    if (_up.Stalled >= HttpTunnelProtocol.ResendAfter) { _up.Rewind(); HttpTunnelStats.Rewound(); }     // an upload hangs somewhere: send its bytes again
                    chunk = _up.Claim(HttpTunnelProtocol.MaxUpBytes);
                    if (chunk is not null || _up.Failed) break;
                    try { await changed.WaitAsync(TimeSpan.FromSeconds(1), _stop.Token); } catch (TimeoutException) { }
                }
                if (chunk is not { } c) { _slots.Release(); return; }
                Interlocked.Increment(ref _inflight);
                _ = PostAsync(c.Offset, c.Data);
            }
            catch (OperationCanceledException) { return; }
        }

        async Task PostAsync(long offset, byte[] data)
        {
            try
            {
                if (await PostOnceAsync(offset, data)) { Volatile.Write(ref failures, 0); return; }
                _up.Rewind();
                var n = Interlocked.Increment(ref failures);
                try { await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(2000, 100 * n)), _stop.Token); } catch (OperationCanceledException) { }
            }
            finally
            {
                // nothing in flight yet something unacknowledged: an answer said it was not taken in order; send it again
                if (Interlocked.Decrement(ref _inflight) == 0 && _up.Dispatched > _up.Acked) _up.Rewind();
                _slots.Release();
            }
        }
    }

    private async Task<bool> PostOnceAsync(long offset, byte[] data)
    {
        var started = Stopwatch.GetTimestamp();
        using var request = new HttpRequestMessage(HttpMethod.Post, _session + "up");
        Prepare(request, _key, _cookie);
        request.Headers.TryAddWithoutValidation(HttpTunnelProtocol.OffsetHeader, offset.ToString());
        request.Headers.TryAddWithoutValidation(HttpTunnelProtocol.AckHeader, _down.Received.ToString());
        if (_base64)
        {
            request.Content = new StringContent(Convert.ToBase64String(data));
            request.Headers.TryAddWithoutValidation(HttpTunnelProtocol.EncodingHeader, "base64");
        }
        else
        {
            request.Content = new ByteArrayContent(data);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        }
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        timeout.CancelAfter(UploadTimeout);
        try
        {
            using var response = await _http.SendAsync(request, timeout.Token);
            if (!response.Headers.Contains(TunnelExtensions.FrontHeader)) { Failed($"upload answered {(int)response.StatusCode} by a proxy"); return false; }
            if (SessionGone(response)) return true;
            if (HeaderLong(response, HttpTunnelProtocol.AckHeader) is { } ack) _up.Ack(ack);
            if (!response.IsSuccessStatusCode) { Failed($"upload answered {(int)response.StatusCode}"); return false; }
            Ok();
            var ms = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            var rtt = Volatile.Read(ref _rttMs);
            Volatile.Write(ref _rttMs, rtt == 0 ? ms : rtt * 0.9 + ms * 0.1);
            HttpTunnelStats.Upload(ms);
            return true;
        }
        catch (Exception ex) when (!Stopping)
        {
            Failed("upload: " + ex.Message);
            return false;
        }
        catch (Exception) { return true; }
    }

    // ---------------------------------------------------------------- front → client

    /// <summary>A download as <c>POST .../down</c> with its parameters in headers: no query string (<see cref="HttpTunnelProtocol.DownPost"/>).</summary>
    private HttpRequestMessage DownPostRequest(bool rewind)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, _session + "down") { Content = new ByteArrayContent([]) };
        request.Headers.TryAddWithoutValidation(HttpTunnelProtocol.AckHeader, _down.Received.ToString());
        request.Headers.TryAddWithoutValidation(HttpTunnelProtocol.WaitHeader, _wait.ToString());
        if (rewind) request.Headers.TryAddWithoutValidation(HttpTunnelProtocol.RewindHeader, "1");
        if (_base64) request.Headers.TryAddWithoutValidation(HttpTunnelProtocol.EncodingHeader, "base64");
        return request;
    }

    private async Task DownLoopAsync()
    {
        var failures = 0;
        while (!Stopping)
        {
            var rewind = Interlocked.Exchange(ref _rewindDown, 0) == 1;
            using var request = _downPost ? DownPostRequest(rewind) : new HttpRequestMessage(HttpMethod.Get,
                $"{_session}down?ack={_down.Received}&wait={_wait}&n={Interlocked.Increment(ref _polls)}{(rewind ? "&rewind=1" : "")}{(_base64 ? "&enc=b64" : "")}");
            Prepare(request, _key, _cookie);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(_wait + 15));
            var ok = false;
            try
            {
                using var response = await _http.SendAsync(request, timeout.Token);
                if (!response.Headers.Contains(TunnelExtensions.FrontHeader)) Failed($"download answered {(int)response.StatusCode} by a proxy");
                else if (SessionGone(response)) return;
                else if (!response.IsSuccessStatusCode) Failed($"download answered {(int)response.StatusCode}");
                else
                {
                    if (HeaderLong(response, HttpTunnelProtocol.AckHeader) is { } ack) _up.Ack(ack);
                    var body = await response.Content.ReadAsByteArrayAsync(timeout.Token);
                    if (body.Length > 0 && response.Headers.Contains(HttpTunnelProtocol.EncodingHeader)) body = Convert.FromBase64String(System.Text.Encoding.ASCII.GetString(body));
                    if (body.Length > 0)
                    {
                        if (HeaderLong(response, HttpTunnelProtocol.OffsetHeader) is not { } offset) throw new InvalidDataException("a download without its offset");
                        if (!await _down.AcceptAsync(offset, body, _stop.Token)) Interlocked.Exchange(ref _rewindDown, 1);
                    }
                    HttpTunnelStats.Download(body.Length > 0, _downPost);
                    Ok();
                    ok = true;
                }
            }
            catch (Exception ex) when (!Stopping) { Failed("download: " + ex.Message); }
            catch (Exception) { return; }
            if (ok) { failures = 0; continue; }
            // the answer is lost (or was not the front's): the front sends everything unacknowledged again
            Interlocked.Exchange(ref _rewindDown, 1);
            failures++;
            try { await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(2000, 100 * failures)), _stop.Token); } catch (OperationCanceledException) { return; }
        }
    }

    // ---------------------------------------------------------------- Stream

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) => _down.ReadAsync(buffer, ct);
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default) => _up.WriteAsync(buffer, ct);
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

    /// <summary>Ends the session at once (Kestrel aborted the connection).</summary>
    public void Abort()
    {
        End("aborted");
        _ = CloseAtFrontAsync();
    }

    private int _closed;

    /// <summary>Tells the front the session is over, so its end of the connection closes now rather than when the session expires.</summary>
    private async Task CloseAtFrontAsync()
    {
        if (Interlocked.Exchange(ref _closed, 1) == 1) return;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, _session + "close") { Content = new ByteArrayContent([]) };
            Prepare(request, _key, _cookie);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var _ = await _http.SendAsync(request, timeout.Token);
        }
        catch (Exception) { }
    }

    public override async ValueTask DisposeAsync()
    {
        // what Kestrel wrote last (a GOAWAY) goes out first, briefly
        if (Volatile.Read(ref _ended) == 0)
        {
            var until = Environment.TickCount64 + 1000;
            while (_up.Acked < _up.Written && Environment.TickCount64 < until && !Stopping) await Task.Delay(20);
        }
        End("closed");
        _down.CompleteReader();
        await CloseAtFrontAsync();
        try { await Task.WhenAll(_loops).WaitAsync(TimeSpan.FromSeconds(2)); } catch (Exception) { }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) DisposeAsync().AsTask().GetAwaiter().GetResult();
    }
}
