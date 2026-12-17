using System.Net;
using System.Net.Sockets;
using System.Text;
using Tmc.InternetTunnel;

// Shared with deploy/bridge-harness (linked there).

/// <summary>
/// A forward proxy that behaves like Skyhigh's TLS inspection on aiservices, as far as the tunnel can tell: it takes plain
/// (absolute-form) requests and CONNECT tunnels, and re-issues every request inside them itself, so a WebSocket upgrade
/// arrives at the front as a plain HTTP/1.1 GET (Upgrade and Connection dropped). Each answer is read whole before a byte
/// of it goes back (an inspecting proxy scans complete bodies). With <c>loseEvery</c> &gt; 0 every n-th request to the
/// tunnel's HTTP endpoints is still sent to the front but its answer is replaced by a 502, and requests are delayed by
/// 0-15 ms at random so pipelined ones overtake each other.
/// </summary>
sealed class BufferingProxy : IAsyncDisposable
{
    private static readonly HashSet<string> HopByHop = new(StringComparer.OrdinalIgnoreCase)
    {
        "Connection", "Keep-Alive", "Proxy-Connection", "Proxy-Authorization", "Upgrade", "TE", "Trailer", "Transfer-Encoding", "Host", "Content-Length",
    };
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly HttpClient _out = new(new SocketsHttpHandler { UseProxy = false, UseCookies = false, AllowAutoRedirect = false, AutomaticDecompression = DecompressionMethods.None })
    { Timeout = TimeSpan.FromSeconds(60) };
    private readonly CancellationTokenSource _stop = new();
    private readonly int _loseEvery;
    private readonly Task _accept;
    private int _tunnelRequests, _requests, _lost, _lookups;
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);

    public BufferingProxy(int loseEvery)
    {
        _loseEvery = loseEvery;
        _listener.Start();
        Url = "http://127.0.0.1:" + ((IPEndPoint)_listener.LocalEndpoint).Port;
        _accept = Task.Run(AcceptAsync);
    }

    public string Url { get; }
    public int Requests => Volatile.Read(ref _requests);
    public int Lost => Volatile.Read(ref _lost);
    /// <summary>Tunnel requests (not open/close), and how many of them had a URL the proxy had not seen.</summary>
    public int TunnelRequests => Volatile.Read(ref _tunnelRequests);
    public int Lookups => Volatile.Read(ref _lookups);

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(_stop.Token); } catch (Exception) { return; }
            _ = Task.Run(() => ServeAsync(client));
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using var _ = client;
        client.NoDelay = true;
        var stream = new BufferedStream(client.GetStream());
        string? tunnelTarget = null;    // host:port of a CONNECT: the requests inside are in origin form
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var head = await ReadHeadAsync(stream);
                if (head is null) return;
                var lines = head.Split("\r\n");
                var parts = lines[0].Split(' ');
                if (parts.Length < 3) return;
                var headers = lines.Skip(1).Where(l => l.Contains(':')).Select(l => (Name: l[..l.IndexOf(':')].Trim(), Value: l[(l.IndexOf(':') + 1)..].Trim())).ToList();
                if (parts[0] == "CONNECT")
                {
                    tunnelTarget = parts[1];
                    await WriteAsync(stream, "HTTP/1.1 200 Connection established\r\n\r\n");
                    continue;
                }
                Interlocked.Increment(ref _requests);
                var target = tunnelTarget is null ? parts[1] : "http://" + tunnelTarget + parts[1];
                var length = headers.Where(h => h.Name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase)).Select(h => int.Parse(h.Value)).FirstOrDefault();
                if (headers.Any(h => h.Name.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase)))
                {
                    await WriteAsync(stream, "HTTP/1.1 501 Not Implemented\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                    return;
                }
                var body = new byte[length];
                await stream.ReadExactlyAsync(body);

                var tunnelRequest = target.Contains(HttpTunnelProtocol.BasePath + "/") && !target.EndsWith("/open") && !target.EndsWith("/close");
                var n = tunnelRequest ? Interlocked.Increment(ref _tunnelRequests) : 0;
                bool firstSeen;
                lock (_seen) firstSeen = _seen.Add(parts[0] + " " + target);
                if (firstSeen)
                {
                    // Skyhigh looks up every URL it has not seen before (about 40 ms on aiservices)
                    if (tunnelRequest) Interlocked.Increment(ref _lookups);
                    await Task.Delay(40);
                }
                var lose = false;
                if (_loseEvery > 0 && tunnelRequest)
                {
                    lose = n % _loseEvery == 0;
                    await Task.Delay(Random.Shared.Next(0, 16));
                }
                using var request = new HttpRequestMessage(new HttpMethod(parts[0]), target);
                if (length > 0 || parts[0] is "POST" or "PUT") request.Content = new ByteArrayContent(body);
                foreach (var (name, value) in headers)
                {
                    if (HopByHop.Contains(name)) continue;
                    if (!request.Headers.TryAddWithoutValidation(name, value)) request.Content?.Headers.TryAddWithoutValidation(name, value);
                }
                byte[] answer;
                string statusLine;
                var answerHeaders = new List<(string, string)>();
                try
                {
                    using var response = await _out.SendAsync(request, HttpCompletionOption.ResponseContentRead, _stop.Token);
                    answer = await response.Content.ReadAsByteArrayAsync();       // the whole answer first
                    statusLine = $"HTTP/1.1 {(int)response.StatusCode} {response.ReasonPhrase}";
                    foreach (var (name, values) in response.Headers.Concat(response.Content.Headers))
                        if (!HopByHop.Contains(name)) foreach (var v in values) answerHeaders.Add((name, v));
                }
                catch (Exception) when (!_stop.IsCancellationRequested)
                {
                    answer = [];
                    statusLine = "HTTP/1.1 502 Bad Gateway";
                }
                if (lose)
                {
                    Interlocked.Increment(ref _lost);
                    answer = [];
                    statusLine = "HTTP/1.1 502 Bad Gateway";
                    answerHeaders.Clear();
                }
                var sb = new StringBuilder(statusLine).Append("\r\n");
                foreach (var (name, value) in answerHeaders) sb.Append(name).Append(": ").Append(value).Append("\r\n");
                sb.Append("Content-Length: ").Append(answer.Length).Append("\r\nConnection: keep-alive\r\n\r\n");
                await WriteAsync(stream, sb.ToString());
                await stream.WriteAsync(answer);
                await stream.FlushAsync();
            }
        }
        catch (Exception) { }
    }

    private static async Task<string?> ReadHeadAsync(Stream stream)
    {
        var bytes = new List<byte>(1024);
        var one = new byte[1];
        while (true)
        {
            if (await stream.ReadAsync(one) == 0) return null;
            bytes.Add(one[0]);
            var n = bytes.Count;
            if (n >= 4 && bytes[n - 4] == '\r' && bytes[n - 3] == '\n' && bytes[n - 2] == '\r' && bytes[n - 1] == '\n')
                return Encoding.ASCII.GetString(bytes.ToArray(), 0, n - 4);
            if (n > 64 * 1024) return null;
        }
    }

    private static async Task WriteAsync(Stream stream, string text)
    {
        await stream.WriteAsync(Encoding.ASCII.GetBytes(text));
        await stream.FlushAsync();
    }

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        _listener.Stop();
        try { await _accept; } catch (Exception) { }
        _out.Dispose();
    }
}
