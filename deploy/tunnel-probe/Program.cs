// Latency probes for the internet tunnel (src/PartyElephant.Cloud/Tunnel, src/PartyElephant.Online/Tunnel).
//
//   load  game-like load through a front: --url wss://.../PartyElephant/online/ws?role=tv --sockets 4 --rate 30 --seconds 60
//         Each socket sends the phone's keep-alive {t:'ping',at} --rate times a second; the service answers {t:'pong',at}.
//         Prints round-trip percentiles per 10 s and every stall (a pong later than --stall ms, default 300).
//
//   raw   the HTTP transport's own requests through a proxy, without the tunnel's logic (run on aiservices, through Skyhigh):
//         --front https://.../PartyElephant --proxy http://192.9.200.22:9090 --secrets <secrets.json with Internet:Key>
//         --test rtt|mix|method|shapes|fresh   [--seconds 30] [--parked 2] [--wait 10] [--rate 30] [--split] [--http2]
//         rtt     sequential GET .../down?wait=0 and POST .../up: the request round trip through the proxy
//         mix     --parked long-poll GETs always waiting (wait=--wait) while POSTs go up at --rate a second: are POSTs held
//                 behind parked GETs, does an answer come back late, are connections dropped and opened again? With
//                 --plain (or without --secrets) the stream is GET {front}/api/health (or --plain-url) instead: no key needed,
//                 so it also runs from a PC outside the proxy. Prints the UTC seconds with a request over 300 ms.
//         method  GET vs POST to the same answer
//         shapes  request/answer shapes interleaved: found that Skyhigh adds ~42 ms to every URL it has not seen before
//                 (a unique query string), whatever the method (2026-12-16)
//         fresh   a new connection for every request: the cost of opening one through the proxy
//         --split: GETs and POSTs on separate HttpClients (connection pools). --http2: ask for HTTP/2.
//         The probe's own session gets only repeats of 8 bytes at offset 0 and is closed at the end. The key is never printed.
// Publish for aiservices: dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:PublishTrimmed=true
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

string? Arg(string name) { var i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
int IntArg(string name, int def) => int.TryParse(Arg(name), out var v) ? v : def;
var clock = Stopwatch.StartNew();
double Now() => clock.Elapsed.TotalMilliseconds;
static double P(List<double> sorted, double q) => sorted.Count == 0 ? double.NaN : sorted[Math.Min(sorted.Count - 1, (int)(q * sorted.Count))];
static string Stats(List<double> values)
{
    var s = values.OrderBy(x => x).ToList();
    return s.Count == 0 ? "n=0" : $"n={s.Count} min {s[0]:F0} p50 {P(s, 0.5):F0} p90 {P(s, 0.9):F0} p99 {P(s, 0.99):F0} max {s[^1]:F0} ms";
}

var mode = args.FirstOrDefault() ?? "";
if (mode == "load") return await LoadAsync();
if (mode == "raw") return await RawAsync();
Console.WriteLine("usage: load ... | raw ... (see Program.cs)");
return 2;

// ---------------------------------------------------------------- load

async Task<int> LoadAsync()
{
    var url = Arg("--url") ?? throw new ArgumentException("--url");
    int sockets = IntArg("--sockets", 4), rate = IntArg("--rate", 30), seconds = IntArg("--seconds", 60), stallMs = IntArg("--stall", 300);
    var samples = new List<(double Sent, double Rtt)>();
    var lost = 0;
    long bytesIn = 0;
    using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(seconds + 15));
    var t0 = Now();
    await Task.WhenAll(Enumerable.Range(0, sockets).Select(async n =>
    {
        using var ws = new ClientWebSocket();
        ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
        await ws.ConnectAsync(new Uri(url), stop.Token);
        var pending = new HashSet<double>();
        var receiver = Task.Run(async () =>
        {
            var buf = new byte[256 * 1024];
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    using var ms = new MemoryStream();
                    ValueWebSocketReceiveResult r;
                    do { r = await ws.ReceiveAsync(buf.AsMemory(), stop.Token); ms.Write(buf, 0, r.Count); } while (!r.EndOfMessage);
                    if (r.MessageType == WebSocketMessageType.Close) { Console.WriteLine($"socket {n} closed {ws.CloseStatus} {ws.CloseStatusDescription}"); return; }
                    Interlocked.Add(ref bytesIn, ms.Length);
                    var now = Now();
                    try
                    {
                        using var doc = JsonDocument.Parse(ms.ToArray());
                        if (doc.RootElement.TryGetProperty("t", out var t) && t.GetString() == "pong" && doc.RootElement.TryGetProperty("at", out var at))
                        {
                            var sent = at.GetDouble();
                            lock (samples) { samples.Add((sent, now - sent)); pending.Remove(sent); }
                        }
                    }
                    catch (JsonException) { }
                }
            }
            catch (Exception) when (stop.IsCancellationRequested) { }
        });
        var start = Now();
        for (var i = 0; i < rate * seconds; i++)
        {
            var due = start + i * 1000.0 / rate;
            var wait = due - Now();
            if (wait > 0) await Task.Delay(TimeSpan.FromMilliseconds(wait));
            var at = Math.Round(Now(), 3) + n * 0.0001;
            lock (samples) pending.Add(at);
            await ws.SendAsync(Encoding.UTF8.GetBytes($"{{\"t\":\"ping\",\"at\":{at.ToString(System.Globalization.CultureInfo.InvariantCulture)}}}"), WebSocketMessageType.Text, true, stop.Token);
        }
        var until = Now() + 10_000;
        while (Now() < until) { lock (samples) if (pending.Count == 0) break; await Task.Delay(100); }
        lock (samples) Interlocked.Add(ref lost, pending.Count);
        try { await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None); } catch (Exception) { }
        stop.CancelAfter(TimeSpan.FromSeconds(2));
        try { await receiver; } catch (Exception) { }
    }));
    var all = samples.OrderBy(s => s.Sent).ToList();
    Console.WriteLine($"load: {sockets} sockets x {rate}/s for {seconds} s at {url.Split('?')[0]}; {all.Count} pongs, {lost} lost, {bytesIn / 1024} KB in");
    for (var w = 0; w * 10_000 < seconds * 1000; w++)
    {
        var win = all.Where(s => s.Sent - t0 >= w * 10_000 && s.Sent - t0 < (w + 1) * 10_000).Select(s => s.Rtt).ToList();
        Console.WriteLine($"  {w * 10,4}-{w * 10 + 10,4} s  {Stats(win)}");
    }
    // stall episodes: pongs over the threshold, grouped when sent within 1 s of each other
    var episodes = new List<(double Start, double End, double Max, int Count)>();
    foreach (var s in all.Where(s => s.Rtt > stallMs))
    {
        if (episodes.Count > 0 && s.Sent - episodes[^1].End < 1000) { var e = episodes[^1]; episodes[^1] = (e.Start, s.Sent, Math.Max(e.Max, s.Rtt), e.Count + 1); }
        else episodes.Add((s.Sent, s.Sent, s.Rtt, 1));
    }
    Console.WriteLine($"stalls over {stallMs} ms: {episodes.Count} episodes");
    double? prev = null;
    foreach (var e in episodes)
    {
        Console.WriteLine($"  at {(e.Start - t0) / 1000,7:F1} s  worst {e.Max,6:F0} ms  {e.Count,4} pongs{(prev is { } p ? $"  ({(e.Start - p) / 1000:F1} s after the last)" : "")}");
        prev = e.Start;
    }
    Console.WriteLine($"TOTAL {Stats(all.Select(s => s.Rtt).ToList())}; over {stallMs} ms: {all.Count(s => s.Rtt > stallMs)}; lost {lost}");
    return 0;
}

// ---------------------------------------------------------------- raw

async Task<int> RawAsync()
{
    var front = (Arg("--front") ?? throw new ArgumentException("--front")).TrimEnd('/');
    var proxy = Arg("--proxy");
    var secrets = Arg("--secrets");
    var plain = args.Contains("--plain") || secrets is null;
    var key = secrets is null ? "" : JsonDocument.Parse(File.ReadAllText(secrets)).RootElement.GetProperty("Internet").GetProperty("Key").GetString()!;
    var test = Arg("--test") ?? "rtt";
    int seconds = IntArg("--seconds", 30), parked = IntArg("--parked", 2), wait = IntArg("--wait", 10), rate = IntArg("--rate", 30);
    var split = args.Contains("--split");
    var http2 = args.Contains("--http2");
    var events = new List<string>();
    var connects = 0;
    void Event(string s) { lock (events) events.Add($"{DateTime.UtcNow:HH:mm:ss.fff} {Now() / 1000,8:F3} {s}"); }

    HttpClient NewClient(string name) => new(new SocketsHttpHandler
    {
        Proxy = proxy is null ? null : new WebProxy(proxy),
        UseProxy = proxy is not null,
        UseCookies = false,
        AllowAutoRedirect = false,
        AutomaticDecompression = DecompressionMethods.None,
        PooledConnectionIdleTimeout = TimeSpan.FromSeconds(60),
        MaxConnectionsPerServer = int.MaxValue,
        ConnectCallback = async (ctx, ct) =>
        {
            var t = Now();
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try { await socket.ConnectAsync(ctx.DnsEndPoint, ct); }
            catch { socket.Dispose(); throw; }
            var n = Interlocked.Increment(ref connects);
            Event($"{name}: connection #{n} to {ctx.DnsEndPoint.Host}:{ctx.DnsEndPoint.Port} ({Now() - t:F0} ms TCP)");
            return new NetworkStream(socket, ownsSocket: true);
        },
    }) { Timeout = TimeSpan.FromSeconds(60) };

    var getClient = NewClient("get");
    var postClient = split ? NewClient("post") : getClient;
    HttpRequestMessage Req(HttpMethod m, string url)
    {
        var r = new HttpRequestMessage(m, url);
        if (http2) { r.Version = HttpVersion.Version20; r.VersionPolicy = HttpVersionPolicy.RequestVersionOrLower; }
        if (key.Length > 0) r.Headers.TryAddWithoutValidation("X-Tunnel-Key", key);
        r.Headers.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoCache = true, NoStore = true };
        return r;
    }
    var id = "none";
    if (secrets is not null)
    {
        var t = Now();
        using var open = Req(HttpMethod.Post, front + "/_tunnel/http/open");
        open.Content = new ByteArrayContent([]);
        using var res = await getClient.SendAsync(open);
        id = (await res.Content.ReadAsStringAsync()).Trim();
        Console.WriteLine($"open: HTTP/{res.Version} {(int)res.StatusCode} in {Now() - t:F0} ms (front header {res.Headers.Contains("X-Tunnel-Front")}); session {id[..Math.Min(8, id.Length)]}");
        if (!res.IsSuccessStatusCode) return 1;
    }
    var session = $"{front}/_tunnel/http/{id}/";
    var probeBytes = "probe..."u8.ToArray();
    async Task<(double Ms, int Status)> PostAsync(HttpClient c)
    {
        var t = Now();
        if (plain)
        {
            using var h = Req(HttpMethod.Get, $"{Arg("--plain-url") ?? front + "/api/health"}?n={Random.Shared.Next()}");
            using var hr = await c.SendAsync(h);
            await hr.Content.ReadAsByteArrayAsync();
            return (Now() - t, (int)hr.StatusCode);
        }
        using var r = Req(HttpMethod.Post, session + "up");
        r.Headers.TryAddWithoutValidation("X-Tunnel-Offset", "0");
        r.Content = new ByteArrayContent(probeBytes);
        r.Content.Headers.ContentType = new("application/octet-stream");
        using var res = await c.SendAsync(r);
        await res.Content.ReadAsByteArrayAsync();
        return (Now() - t, (int)res.StatusCode);
    }
    async Task<(double Ms, int Status)> GetAsync(HttpClient c, int w)
    {
        var t = Now();
        using var r = Req(HttpMethod.Get, $"{session}down?ack=0&wait={w}&n={Random.Shared.Next()}");
        using var res = await c.SendAsync(r);
        await res.Content.ReadAsByteArrayAsync();
        return (Now() - t, (int)res.StatusCode);
    }

    try
    {
        switch (test)
        {
            case "rtt":
            {
                var gets = new List<double>(); var posts = new List<double>();
                for (var i = 0; i < seconds; i++) { gets.Add((await GetAsync(getClient, 0)).Ms); posts.Add((await PostAsync(postClient)).Ms); }
                Console.WriteLine($"rtt GET wait=0: {Stats(gets)}");
                Console.WriteLine($"rtt POST      : {Stats(posts)}");
                break;
            }
            case "method":
            {
                // the same front answer (empty) by GET and by POST, alternately, on warm connections: what does the method cost?
                var gets = new List<double>(); var posts = new List<double>(); var getsNoQuery = new List<double>();
                for (var i = 0; i < seconds; i++)
                {
                    gets.Add((await GetAsync(getClient, 0)).Ms);
                    var t = Now();
                    using (var r = Req(HttpMethod.Get, $"{session}down"))
                    using (var res = await getClient.SendAsync(r)) await res.Content.ReadAsByteArrayAsync();
                    getsNoQuery.Add(Now() - t);
                    t = Now();
                    using (var r = Req(HttpMethod.Post, $"{session}down?ack=0&wait=0&n={Random.Shared.Next()}"))
                    {
                        r.Content = new ByteArrayContent([]);
                        using var res = await getClient.SendAsync(r);
                        await res.Content.ReadAsByteArrayAsync();
                    }
                    posts.Add(Now() - t);
                }
                Console.WriteLine($"GET  down?query : {Stats(gets)}");
                Console.WriteLine($"GET  down       : {Stats(getsNoQuery)}");
                Console.WriteLine($"POST down?query : {Stats(posts)} (the front answers 404: only the method differs on the way)");
                break;
            }
            case "shapes":
            {
                // which request/answer shapes come back fast through the proxy (interleaved, warm connections)
                var shapes = new (string Name, Func<HttpRequestMessage> Make)[]
                {
                    ("POST up 8 B -> 200 empty", () => { var r = Req(HttpMethod.Post, session + "up"); r.Headers.TryAddWithoutValidation("X-Tunnel-Offset", "0"); r.Content = new ByteArrayContent(probeBytes); r.Content.Headers.ContentType = new("application/octet-stream"); return r; }),
                    ("GET up -> 404", () => Req(HttpMethod.Get, session + "up")),
                    ("GET up?a=1 (constant) -> 404", () => Req(HttpMethod.Get, session + "up?a=1")),
                    ("GET up?n=random -> 404", () => Req(HttpMethod.Get, $"{session}up?n={Random.Shared.Next()}")),
                    ("POST up?a=1 0 B -> 200", () => { var r = Req(HttpMethod.Post, session + "up?a=1"); r.Headers.TryAddWithoutValidation("X-Tunnel-Offset", "0"); r.Content = new ByteArrayContent([]); return r; }),
                    ("GET down2 -> 404", () => Req(HttpMethod.Get, session + "down2")),
                    ("GET status (no query) -> 200 json", () => Req(HttpMethod.Get, $"{front}/_tunnel/status")),
                    ("POST up 0 B -> 200 empty", () => { var r = Req(HttpMethod.Post, session + "up"); r.Headers.TryAddWithoutValidation("X-Tunnel-Offset", "0"); r.Content = new ByteArrayContent([]); return r; }),
                    ("GET down wait=0 -> 200 octet 0 B", () => Req(HttpMethod.Get, $"{session}down?ack=0&wait=0&n={Random.Shared.Next()}")),
                    ("GET up -> 404", () => Req(HttpMethod.Get, session + "up")),
                    ("POST down 8 B -> 404 (old front) / 200", () => { var r = Req(HttpMethod.Post, $"{session}down?ack=0&wait=0&n={Random.Shared.Next()}"); r.Content = new ByteArrayContent(probeBytes); r.Content.Headers.ContentType = new("application/octet-stream"); return r; }),
                    ("GET status -> 200 json", () => Req(HttpMethod.Get, $"{front}/_tunnel/status?n={Random.Shared.Next()}")),
                };
                var times = shapes.Select(_ => new List<double>()).ToArray();
                for (var i = 0; i < seconds; i++)
                    for (var k = 0; k < shapes.Length; k++)
                    {
                        var t = Now();
                        using var r = shapes[k].Make();
                        using var res = await getClient.SendAsync(r);
                        await res.Content.ReadAsByteArrayAsync();
                        times[k].Add(Now() - t);
                        if (i == 0) Console.WriteLine($"  {shapes[k].Name}: status {(int)res.StatusCode}, content-type {res.Content.Headers.ContentType}");
                    }
                for (var k = 0; k < shapes.Length; k++) Console.WriteLine($"{shapes[k].Name,-40} {Stats(times[k])}");
                break;
            }
            case "fresh":
            {
                var list = new List<double>();
                for (var i = 0; i < Math.Min(seconds, 10); i++)
                {
                    using var c = NewClient("fresh");
                    var t = Now();
                    using var r = Req(HttpMethod.Get, $"{session}down?ack=0&wait=0");
                    using var res = await c.SendAsync(r);
                    list.Add(Now() - t);
                    var again = await GetAsync(c, 0);
                    Console.WriteLine($"  fresh {list[^1]:F0} ms, then reused {again.Ms:F0} ms");
                }
                Console.WriteLine($"fresh connection + request: {Stats(list)}");
                break;
            }
            case "mix":
            {
                using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
                var getLate = new List<double>();
                var getCount = 0;
                var parkedLoops = Enumerable.Range(0, parked).Select(async k =>
                {
                    await Task.Delay(k * 300);
                    while (!stop.IsCancellationRequested)
                    {
                        try
                        {
                            var g = await GetAsync(getClient, wait);
                            Interlocked.Increment(ref getCount);
                            var late = g.Ms - wait * 1000;
                            lock (getLate) getLate.Add(late);
                            if (late > 1000 || g.Status != 200) Event($"GET {k}: {g.Status} after {g.Ms:F0} ms (wait {wait} s)");
                        }
                        catch (Exception ex) { Event($"GET {k}: {ex.GetType().Name} {ex.Message}"); await Task.Delay(500); }
                    }
                }).ToList();
                var posts = new List<(double At, double Ms)>();
                var inflight = new List<Task>();
                var start = Now();
                for (var i = 0; !stop.IsCancellationRequested; i++)
                {
                    var due = start + i * 1000.0 / rate;
                    var d = due - Now();
                    if (d > 0) await Task.Delay(TimeSpan.FromMilliseconds(d));
                    var at = Now();
                    inflight.Add(Task.Run(async () =>
                    {
                        try
                        {
                            var p = await PostAsync(postClient);
                            lock (posts) posts.Add((at, p.Ms));
                            if (p.Ms > 300 || p.Status != 200) Event($"POST: {p.Status} after {p.Ms:F0} ms");
                        }
                        catch (Exception ex) { Event($"POST: {ex.GetType().Name} {ex.Message}"); }
                    }));
                }
                await Task.WhenAll(inflight);
                await Task.WhenAll(parkedLoops);
                var list = posts.OrderBy(p => p.At).ToList();
                for (var w = 0; w * 10_000 < seconds * 1000; w++)
                    Console.WriteLine($"  {w * 10,4}-{w * 10 + 10,4} s POST {Stats(list.Where(p => p.At - start >= w * 10_000 && p.At - start < (w + 1) * 10_000).Select(p => p.Ms).ToList())}");
                Console.WriteLine($"mix parked={parked} wait={wait} rate={rate} split={split}: POST {Stats(list.Select(p => p.Ms).ToList())}; over 300 ms: {list.Count(p => p.Ms > 300)}");
                var t0Utc = DateTime.UtcNow.AddMilliseconds(start - Now());
                Console.WriteLine("  seconds (UTC, by start) with a request over 300 ms: " + string.Join(" ", list.Where(p => p.Ms > 300).GroupBy(p => (int)((p.At - start) / 1000)).Select(g => $"{t0Utc.AddSeconds(g.Key):HH:mm:ss}={g.Max(p => p.Ms):F0}")));
                Console.WriteLine($"  parked GETs answered {getCount}; lateness beyond the wait {Stats(getLate)}");
                break;
            }
            default: Console.WriteLine("unknown --test " + test); return 2;
        }
    }
    finally
    {
        if (secrets is not null) try { using var close = Req(HttpMethod.Post, session + "close"); close.Content = new ByteArrayContent([]); using var _ = await getClient.SendAsync(close); } catch (Exception) { }
        Console.WriteLine($"connections opened: {connects}");
        lock (events) foreach (var e in events) Console.WriteLine("  " + e);
    }
    return 0;
}
