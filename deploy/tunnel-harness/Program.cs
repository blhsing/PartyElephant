// Party Elephant Online: test of the internet front built into PartyElephant.Cloud (src/PartyElephant.Cloud/Tunnel).
//
//   dotnet run --project deploy/tunnel-harness                                  starts the built Cloud itself (Debug build of src/PartyElephant.Cloud)
//   dotnet run --project deploy/tunnel-harness -- --front <base> --key <key>    against a Cloud already running with Tunnel:Key = <key>
//   ... --runs websocket,http,http-get,proxy,lossy                              which tunnel runs (default all five, see below)
//   ... --idle 90                                                               also keeps a socket idle that long through the tunnel
// <base> e.g. http://127.0.0.1:5233/PartyElephant. Prints PASS/FAIL; exit code 0 = all pass.
//
// A fake online service plays the origin: it opens the tunnel with the real client (src/PartyElephant.Online/Tunnel, compiled
// in) and serves /PartyElephant/api/online/echo, /PartyElephant/admin/ and the WebSocket /PartyElephant/online/ws (echo). The
// same checks run once per tunnel run:
//   websocket  Internet:Transport=websocket, direct
//   http       Internet:Transport=http (POST sessions: uploads, and downloads with header parameters), direct
//   http-get   the same with Internet:HttpDownPost=false: downloads as GETs with a query string (as against an older front)
//   proxy      Internet:Transport=auto through a local proxy that behaves like Skyhigh's TLS inspection on aiservices: it
//              strips the WebSocket upgrade, delivers every answer only once complete and holds every URL it has not seen
//              before for 40 ms (Skyhigh looks each one up). The client must fall back to HTTP and keep its URLs constant.
//   lossy      Internet:Transport=http through that proxy, which also loses the answer of every 5th tunnel request (after the
//              front handled it) and delays each a little (so pipelined requests overtake each other): repeats, losses and
//              reordering must not corrupt the stream.
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Tmc.InternetTunnel;

string? Arg(string name) { var i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
var idleSeconds = int.TryParse(Arg("--idle"), out var idleArg) ? idleArg : 0;
var runs = (Arg("--runs") ?? "websocket,http,http-get,proxy,lossy").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
var front = Arg("--front")?.TrimEnd('/');
var key = Arg("--key");
const int HttpIdleSeconds = 6;
Process? cloud = null;
if (front is null)
{
    key = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
    var repo = AppContext.BaseDirectory;
    while (!File.Exists(Path.Combine(repo, "PartyElephant.sln"))) repo = Path.GetDirectoryName(repo) ?? throw new InvalidOperationException("repo root not found");
    var dll = Arg("--cloud-dll") ?? Path.Combine(repo, "src", "PartyElephant.Cloud", "bin", "Debug", "net10.0", "PartyElephant.Cloud.dll");
    if (!File.Exists(dll)) { Console.WriteLine($"FAIL {dll} missing: dotnet build src/PartyElephant.Cloud first"); return 2; }
    var port = FreePort();
    var psi = new ProcessStartInfo("dotnet", $"\"{dll}\" --urls http://127.0.0.1:{port}")
    {
        WorkingDirectory = Path.GetDirectoryName(dll)!,
        UseShellExecute = false,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
    };
    psi.Environment["Tunnel__Key"] = key;
    psi.Environment["Tunnel__WaitSeconds"] = "2";
    psi.Environment["Tunnel__HttpIdleSeconds"] = HttpIdleSeconds.ToString();
    psi.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
    cloud = Process.Start(psi)!;
    cloud.OutputDataReceived += (_, e) => { if (e.Data is not null && args.Contains("--verbose")) Console.WriteLine("  cloud| " + e.Data); };
    cloud.ErrorDataReceived += (_, e) => { if (e.Data is not null) Console.WriteLine("  cloud! " + e.Data); };
    cloud.BeginOutputReadLine();
    cloud.BeginErrorReadLine();
    front = $"http://127.0.0.1:{port}/PartyElephant";
}
if (string.IsNullOrEmpty(key)) { Console.WriteLine("FAIL --key is required with --front"); return 2; }
var wsFront = front.Replace("https://", "wss://").Replace("http://", "ws://");

var failures = 0;
void Check(bool ok, string what) { Console.WriteLine((ok ? "PASS " : "FAIL ") + what); if (!ok) failures++; }
var http = new HttpClient(new SocketsHttpHandler { UseCookies = false, AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(30) };
var summary = new List<string>();

try
{
    // ---- the Cloud is up, and its own routes are local
    var up = false;
    for (var i = 0; i < 60 && !up; i++)
    {
        try { up = (await http.GetAsync(front + "/api/health")).IsSuccessStatusCode; } catch (HttpRequestException) { }
        if (!up) await Task.Delay(500);
    }
    Check(up, $"Cloud answers at {front}");
    if (!up) return 1;
    var health = await http.GetStringAsync(front + "/api/health");
    Check(health.Contains("\"ok\":true"), "local: /api/health " + health);
    var page = await http.GetStringAsync(front + "/");
    Check(page.Contains("id=\"boot\""), "local: the phone page without room= is the static page");
    var roomPage = await http.GetAsync(front + "/?room=ABCD");
    Check(roomPage.StatusCode == HttpStatusCode.OK && (await roomPage.Content.ReadAsStringAsync()).Contains("id=\"boot\""), "local: the phone page with room= is the static page");
    var room = await http.GetStringAsync(front + "/api/room/ABCD");
    Check(room.Contains("\"live\":false"), "local: /api/room/ABCD " + room);
    var notOnline = await http.GetAsync(front + "/onlinex/whatever");
    Check(notOnline.StatusCode == HttpStatusCode.NotFound, $"local: /onlinex/... is not forwarded ({(int)notOnline.StatusCode})");

    // ---- tunnel down
    await CheckStatus(false, "status before the origin connects");
    await CheckOffline("before the origin connects");
    var wrong = new ClientWebSocket();
    wrong.Options.SetRequestHeader(TunnelExtensions.KeyHeader, "wrong-key");
    wrong.Options.CollectHttpResponseDetails = true;
    try { await wrong.ConnectAsync(new Uri(wsFront + TunnelExtensions.ConnectPath), CancellationToken.None); Check(false, "tunnel with a wrong key refused (was accepted)"); }
    catch (WebSocketException) { Check((int)wrong.HttpStatusCode == 401, $"tunnel with a wrong key refused ({(int)wrong.HttpStatusCode})"); }
    await CheckHttpSessionBasics();

    // ---- tunnel up, once per transport
    foreach (var run in runs)
    {
        switch (run)
        {
            case "websocket": await RunTunnelAsync("websocket", "websocket", null, "websocket"); break;
            case "http": await RunTunnelAsync("http", "http", null, "http"); break;
            case "http-get": await RunTunnelAsync("http with GET downloads", "http", null, "http", downPost: false); break;
            case "proxy":
            {
                await using var proxy = new BufferingProxy(loseEvery: 0);
                await RunTunnelAsync("auto via buffering proxy", "auto", proxy, "http");
                break;
            }
            case "lossy":
            {
                await using var proxy = new BufferingProxy(loseEvery: 5);
                await RunTunnelAsync("http via lossy proxy", "http", proxy, "http");
                Check(proxy.Lost > 0, $"[http via lossy proxy] the proxy lost {proxy.Lost} answers on the way");
                break;
            }
            default: Check(false, "unknown run " + run); break;
        }
    }
    Check((await http.GetStringAsync(front + "/api/health")).Contains("\"ok\":true"), "local: /api/health still answers");
}
catch (Exception ex) { Check(false, "unexpected: " + ex); }
finally
{
    if (cloud is not null) { try { cloud.Kill(true); } catch (Exception) { } }
}
foreach (var line in summary) Console.WriteLine("  " + line);
Console.WriteLine(failures == 0 ? "ALL PASS" : $"{failures} FAILED");
return failures == 0 ? 0 : 1;

// ---------------------------------------------------------------- one tunnel run

async Task RunTunnelAsync(string label, string transport, BufferingProxy? proxy, string expectTransport, bool downPost = true)
{
    Console.WriteLine($"---- {label}");
    var p = $"[{label}] ";
    var origin = await StartOriginAsync(front, key, transport, proxy?.Url, downPost);
    try
    {
        Check(await WaitStatus(true, 2, expectTransport), p + $"status: connected with 2 {expectTransport} connections");
        {
            var status = JsonDocument.Parse(await http.GetStringAsync(front + "/_tunnel/status")).RootElement;
            var sessions = status.GetProperty("sessions").GetArrayLength();
            var lag = status.GetProperty("hostLag").GetProperty("worstMsPerMinute").GetArrayLength();
            Check(lag == 15 && (expectTransport != "http" || sessions >= 2 && status.GetProperty("sessions")[0].GetProperty("downs").GetInt64() > 0),
                p + $"status: debug counters ({sessions} http sessions, host lag per minute)");
        }
        if (proxy is not null)
        {
            Check(proxy.Requests > 0, p + $"the origin went through the proxy ({proxy.Requests} requests)");
            if (transport == "auto")
            {
                var status = await http.GetStringAsync(front + "/_tunnel/status");
                Check(status.Contains("ws=False"), p + "the stripped WebSocket upgrade shows in lastRefusal: " + JsonDocument.Parse(status).RootElement.GetProperty("lastRefusal"));
            }
        }

        var echoReq = new HttpRequestMessage(HttpMethod.Get, front + "/api/online/echo?a=1&b=%C3%A9");
        echoReq.Headers.TryAddWithoutValidation("X-Tunnel-Client", "6.6.6.6");   // a browser must not be able to set it
        echoReq.Headers.TryAddWithoutValidation("X-Client-IP", "203.0.113.7:51234");
        var echoRes = await http.SendAsync(echoReq);
        var echo = JsonDocument.Parse(await echoRes.Content.ReadAsStringAsync()).RootElement;
        Check(echoRes.StatusCode == HttpStatusCode.OK, p + $"GET /api/online/echo → {(int)echoRes.StatusCode}");
        Check(echo.GetProperty("path").GetString() == "/PartyElephant/api/online/echo" && echo.GetProperty("query").GetString() == "?a=1&b=%C3%A9",
            p + $"origin got the full path and query ({echo.GetProperty("path")}{echo.GetProperty("query")})");
        Check(echo.GetProperty("internet").GetBoolean() && echo.GetProperty("scheme").GetString() == "https",
            p + $"origin sees a tunnel request (internet {echo.GetProperty("internet")}, scheme {echo.GetProperty("scheme")})");
        Check(echo.GetProperty("client").GetString() == "203.0.113.7", p + $"origin got the browser's address, not the spoofed header ({echo.GetProperty("client")})");
        Check(echo.GetProperty("host").GetString() == new Uri(front).Authority, p + $"origin got the browser's host ({echo.GetProperty("host")})");
        Check(echoRes.Headers.TryGetValues("X-Origin", out var xo) && xo.Single() == "fake-online", p + "response headers come from the origin");
        Check(!echoRes.Headers.TryGetValues("X-Content-Type-Options", out var nos) || nos.Count() == 1, p + "no doubled security headers");

        var body = RandomNumberGenerator.GetBytes(300_000);
        var post = await http.PostAsync(front + "/api/online/echo", new ByteArrayContent(body));
        var postJson = JsonDocument.Parse(await post.Content.ReadAsStringAsync()).RootElement;
        Check(post.StatusCode == HttpStatusCode.OK && postJson.GetProperty("sha").GetString() == Convert.ToHexString(SHA256.HashData(body)),
            p + $"POST 300 KB through the tunnel ({(int)post.StatusCode}, {postJson.GetProperty("length")} bytes)");
        var big = await http.GetAsync(front + "/api/online/blob?n=2000000");
        var bigBytes = await big.Content.ReadAsByteArrayAsync();
        Check(big.StatusCode == HttpStatusCode.OK && Convert.ToHexString(SHA256.HashData(bigBytes)) == big.Headers.GetValues("X-Sha").Single(),
            p + $"GET 2 MB through the tunnel ({bigBytes.Length} bytes, intact)");

        var admin = await http.GetAsync(front + "/admin/");
        Check(admin.StatusCode == HttpStatusCode.OK && (await admin.Content.ReadAsStringAsync()).Contains("fake admin")
              && admin.Headers.TryGetValues("Set-Cookie", out var sc) && sc.Single().StartsWith("pe_auth="), p + "GET /admin/ is forwarded, with its Set-Cookie");
        var adminNoSlash = await http.GetAsync(front + "/admin");
        Check(adminNoSlash.StatusCode == HttpStatusCode.OK, p + $"GET /admin is forwarded ({(int)adminNoSlash.StatusCode})");
        var missing = await http.GetAsync(front + "/api/online/nothing-here");
        Check(missing.StatusCode == HttpStatusCode.NotFound, p + $"the origin's 404 passes through ({(int)missing.StatusCode})");

        var sw = Stopwatch.StartNew();
        var many = await Task.WhenAll(Enumerable.Range(0, 50).Select(i => http.GetStringAsync(front + "/api/online/echo?n=" + i)));
        Check(many.Select((s, i) => s.Contains($"?n={i}\"")).All(x => x), p + $"50 parallel requests ({sw.ElapsedMilliseconds} ms)");

        // ---- WebSocket echo
        {
            var ws = new ClientWebSocket();
            ws.Options.AddSubProtocol("pe.v1");
            ws.Options.SetRequestHeader("X-Tunnel-Client", "6.6.6.6");
            await ws.ConnectAsync(new Uri(wsFront + "/online/ws?seat=3"), CancellationToken.None);
            Check(ws.State == WebSocketState.Open && ws.SubProtocol == "pe.v1", p + $"WebSocket /online/ws open (sub-protocol {ws.SubProtocol})");
            var hello = await ReceiveText(ws);
            Check(hello == "hello /PartyElephant/online/ws?seat=3 internet=True client=127.0.0.1", p + "origin side of the socket: " + hello);
            var rtts = new List<double>();
            var inOrder = true;
            for (var i = 0; i < 100; i++)
            {
                var t0 = Stopwatch.GetTimestamp();
                await ws.SendAsync(Encoding.UTF8.GetBytes("{\"n\":" + i + "}"), WebSocketMessageType.Text, true, CancellationToken.None);
                var back = await ReceiveText(ws);
                rtts.Add(Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
                inOrder &= back == "{\"n\":" + i + "}";
            }
            rtts.Sort();
            Check(inOrder, p + $"100 text echoes in order, RTT median {rtts[50]:F1} ms");
            var blob = RandomNumberGenerator.GetBytes(200_000);
            await ws.SendAsync(blob, WebSocketMessageType.Binary, true, CancellationToken.None);
            var (blobBack, blobType) = await Receive(ws);
            Check(blobType == WebSocketMessageType.Binary && blobBack.AsSpan().SequenceEqual(blob), p + $"200 KB binary echo ({blobBack.Length} bytes)");
            if (idleSeconds > 0)
            {
                Console.WriteLine($"  keeping the socket idle for {idleSeconds} s ...");
                await Task.Delay(TimeSpan.FromSeconds(idleSeconds));
                await ws.SendAsync("after idle"u8.ToArray(), WebSocketMessageType.Text, true, CancellationToken.None);
                Check(await ReceiveText(ws) == "after idle", p + $"the socket still works after {idleSeconds} s idle");
            }
            await ws.SendAsync("close:4321"u8.ToArray(), WebSocketMessageType.Text, true, CancellationToken.None);
            var (_, t) = await Receive(ws);
            Check(t == WebSocketMessageType.Close && (int?)ws.CloseStatus == 4321 && ws.CloseStatusDescription == "kicked",
                p + $"the origin's close code reaches the browser ({(int?)ws.CloseStatus} {ws.CloseStatusDescription})");
        }
        var (requests0, lookups0) = (proxy?.TunnelRequests ?? 0, proxy?.Lookups ?? 0);
        await GameLoadAsync(p, label);
        if (proxy is not null)
        {
            int requests = proxy.TunnelRequests - requests0, lookups = proxy.Lookups - lookups0;
            Check(requests > 0 && lookups * 20 < requests, p + $"game load: {lookups} of {requests} tunnel requests had a URL the proxy had not seen (Skyhigh looks each one up)");
        }
        {
            var ws = new ClientWebSocket();
            await ws.ConnectAsync(new Uri(wsFront + "/online/ws"), CancellationToken.None);
            await ReceiveText(ws);
            await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None);
            for (var i = 0; i < 20 && origin.LastClose != "1000 bye"; i++) await Task.Delay(100);
            Check(origin.LastClose == "1000 bye", p + $"the browser's close reaches the origin ({origin.LastClose})");
        }
        {
            var ws = new ClientWebSocket();
            await ws.ConnectAsync(new Uri(wsFront + "/online/nows"), CancellationToken.None);
            var (_, t) = await Receive(ws);
            Check(t == WebSocketMessageType.Close && (int?)ws.CloseStatus == 4404 && ws.CloseStatusDescription == "refused",
                p + $"WebSocket refused by the origin (404) closes with {(int?)ws.CloseStatus} {ws.CloseStatusDescription}");
        }

        // ---- the service goes away under an open socket
        {
            var ws = new ClientWebSocket();
            await ws.ConnectAsync(new Uri(wsFront + "/online/ws"), CancellationToken.None);
            await ReceiveText(ws);
            var stopping = origin.App.StopAsync();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            WebSocketMessageType? kind = null;
            try { kind = (await Receive(ws, cts.Token)).Type; } catch (Exception) { }
            Check(kind == WebSocketMessageType.Close && (int?)ws.CloseStatus is 4502 or 1001,
                p + $"an open socket is closed clearly when the service stops ({(int?)ws.CloseStatus} {ws.CloseStatusDescription})");
            await stopping;
        }
        Check(await WaitStatus(false, 0), p + "status: not connected after the service stopped");
        await CheckOffline(p + "after the service stopped");
    }
    finally
    {
        try { await origin.App.StopAsync(); } catch (Exception) { }
        await origin.App.DisposeAsync();
    }
}

// Live game load: 4 players' sockets at once, each sending 30 small messages a second for 3 s; every echo is timed.
async Task GameLoadAsync(string p, string label)
{
    const int players = 4, perSecond = 30, seconds = 3;
    var latencies = new List<double>();
    var ok = true;
    await Task.WhenAll(Enumerable.Range(0, players).Select(async player =>
    {
        var ws = new ClientWebSocket();
        await ws.ConnectAsync(new Uri(wsFront + "/online/ws?player=" + player), CancellationToken.None);
        await ReceiveText(ws);
        var sent = new Dictionary<int, long>();
        var receiver = Task.Run(async () =>
        {
            for (var i = 0; i < perSecond * seconds; i++)
            {
                var text = await ReceiveText(ws);
                var n = int.Parse(text.Split(':')[2]);
                long t0;
                lock (sent) t0 = sent[n];
                lock (latencies) latencies.Add(Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
                if (n != i) ok = false;
            }
        });
        var start = Stopwatch.GetTimestamp();
        for (var i = 0; i < perSecond * seconds; i++)
        {
            var due = start + (long)(i * Stopwatch.Frequency / (double)perSecond);
            var wait = due - Stopwatch.GetTimestamp();
            if (wait > 0) await Task.Delay(TimeSpan.FromSeconds(wait / (double)Stopwatch.Frequency));
            lock (sent) sent[i] = Stopwatch.GetTimestamp();
            await ws.SendAsync(Encoding.UTF8.GetBytes($"m:{player}:{i}:" + new string('x', 60)), WebSocketMessageType.Text, true, CancellationToken.None);
        }
        await receiver;
        await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
    }));
    latencies.Sort();
    double P(double q) => latencies.Count == 0 ? double.NaN : latencies[Math.Min(latencies.Count - 1, (int)(q * latencies.Count))];
    var line = $"{label}: {players} sockets x {perSecond}/s echo latency p50 {P(0.5):F1} ms, p95 {P(0.95):F1} ms, max {latencies.LastOrDefault():F1} ms";
    summary.Add(line);
    Check(ok && latencies.Count == players * perSecond * seconds, p + $"game load: {latencies.Count} echoes in order; {line}");
}

// ---------------------------------------------------------------- the HTTP transport's own endpoints

async Task CheckHttpSessionBasics()
{
    var openUrl = front + HttpTunnelProtocol.BasePath + "/open";
    var refused = await http.SendAsync(new HttpRequestMessage(HttpMethod.Post, openUrl) { Headers = { { TunnelExtensions.KeyHeader, "wrong-key" } } });
    Check(refused.StatusCode == HttpStatusCode.Unauthorized, $"http: a session with a wrong key is refused ({(int)refused.StatusCode})");
    var status = JsonDocument.Parse(await http.GetStringAsync(front + "/_tunnel/status")).RootElement;
    Check(status.GetProperty("lastRefusal").GetString()?.Contains("transport=http") == true, "http: the refusal shows in /_tunnel/status");
    var unknown = await http.SendAsync(new HttpRequestMessage(HttpMethod.Get, front + HttpTunnelProtocol.BasePath + "/0123456789abcdef0123456789abcdef/down?wait=0") { Headers = { { TunnelExtensions.KeyHeader, key } } });
    Check(unknown.StatusCode == HttpStatusCode.NotFound && unknown.Headers.Contains(TunnelExtensions.FrontHeader), $"http: an unknown session answers 404 ({(int)unknown.StatusCode})");
    if (cloud is null) return;   // the idle expiry below needs this harness's Tunnel:HttpIdleSeconds

    var open = await http.SendAsync(new HttpRequestMessage(HttpMethod.Post, openUrl) { Headers = { { TunnelExtensions.KeyHeader, key } } });
    var id = (await open.Content.ReadAsStringAsync()).Trim();
    Check(open.StatusCode == HttpStatusCode.OK && id.Length == 32 && open.Headers.Contains(TunnelExtensions.FrontHeader), $"http: a session opens ({(int)open.StatusCode})");
    Check(await WaitStatus(true, 1, "http"), "http: status lists the session as an http connection");
    var sw = Stopwatch.StartNew();
    var poll = await http.SendAsync(new HttpRequestMessage(HttpMethod.Get, $"{front}{HttpTunnelProtocol.BasePath}/{id}/down?ack=0&wait=1") { Headers = { { TunnelExtensions.KeyHeader, key } } });
    Check(poll.StatusCode == HttpStatusCode.OK && poll.Content.Headers.ContentLength == 0 && sw.ElapsedMilliseconds is >= 900 and < 3000,
        $"http: an empty long-poll answers after its wait ({(int)poll.StatusCode}, {sw.ElapsedMilliseconds} ms)");
    Check(await WaitStatus(false, 0, null, HttpIdleSeconds + 8), $"http: an idle session expires (Tunnel:HttpIdleSeconds {HttpIdleSeconds})");
    var gone = await http.SendAsync(new HttpRequestMessage(HttpMethod.Get, $"{front}{HttpTunnelProtocol.BasePath}/{id}/down?wait=0") { Headers = { { TunnelExtensions.KeyHeader, key } } });
    Check(gone.StatusCode == HttpStatusCode.NotFound, $"http: the expired session is unknown ({(int)gone.StatusCode})");
}

// ---------------------------------------------------------------- helpers

async Task CheckOffline(string when)
{
    var sw = Stopwatch.StartNew();
    foreach (var path in new[] { "/api/online/config", "/admin/", "/online/anything" })
    {
        var r = await http.GetAsync(front + path);
        var text = await r.Content.ReadAsStringAsync();
        Check(r.StatusCode == HttpStatusCode.ServiceUnavailable && r.Content.Headers.ContentType?.MediaType == "application/json" && text == "{\"error\":\"offline\"}",
            $"{when}: GET {path} → {(int)r.StatusCode} {text} ({sw.ElapsedMilliseconds} ms)");
        sw.Restart();
    }
    var ws = new ClientWebSocket();
    await ws.ConnectAsync(new Uri(wsFront + "/online/ws"), CancellationToken.None);
    var (_, t) = await Receive(ws);
    Check(t == WebSocketMessageType.Close && (int?)ws.CloseStatus == 4502 && ws.CloseStatusDescription == "offline",
        $"{when}: WebSocket /online/ws closed with {(int?)ws.CloseStatus} {ws.CloseStatusDescription}");
}

async Task<bool> WaitStatus(bool connected, int atLeast, string? transport = null, int seconds = 15)
{
    var until = DateTime.UtcNow.AddSeconds(seconds);
    while (DateTime.UtcNow < until)
    {
        var s = JsonDocument.Parse(await http.GetStringAsync(front + "/_tunnel/status")).RootElement;
        var links = s.GetProperty("links").EnumerateArray().Select(l => l.GetProperty("transport").GetString()).ToList();
        if (s.GetProperty("connected").GetBoolean() == connected
            && (!connected || s.GetProperty("connections").GetInt32() >= atLeast && (transport is null || links.All(t => t == transport))))
            return true;
        await Task.Delay(250);
    }
    return false;
}

async Task CheckStatus(bool connected, string what)
{
    var s = await http.GetStringAsync(front + "/_tunnel/status");
    Check(JsonDocument.Parse(s).RootElement.GetProperty("connected").GetBoolean() == connected, $"{what}: {s}");
}

static async Task<string> ReceiveText(ClientWebSocket ws) => Encoding.UTF8.GetString((await Receive(ws)).Data);

static async Task<(byte[] Data, WebSocketMessageType Type)> Receive(ClientWebSocket ws, CancellationToken ct = default)
{
    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
    timeout.CancelAfter(TimeSpan.FromSeconds(20));
    var buffer = new byte[64 * 1024];
    using var ms = new MemoryStream();
    while (true)
    {
        var r = await ws.ReceiveAsync(buffer, timeout.Token);
        if (r.MessageType == WebSocketMessageType.Close) return ([], r.MessageType);
        ms.Write(buffer, 0, r.Count);
        if (r.EndOfMessage) return (ms.ToArray(), r.MessageType);
    }
}

static int FreePort()
{
    var l = new TcpListener(IPAddress.Loopback, 0);
    l.Start();
    var port = ((IPEndPoint)l.LocalEndpoint).Port;
    l.Stop();
    return port;
}

static async Task<FakeOrigin> StartOriginAsync(string front, string key, string transport, string? proxy, bool downPost)
{
    var builder = WebApplication.CreateBuilder();
    builder.Logging.ClearProviders();
    builder.WebHost.UseUrls("http://127.0.0.1:0");
    builder.Configuration["Internet:FrontUrl"] = front + "/";
    builder.Configuration["Internet:Key"] = key;
    builder.Configuration["Internet:Connections"] = "2";
    builder.Configuration["Internet:Transport"] = transport;
    builder.Configuration["Internet:HttpPollSeconds"] = "5";
    builder.Configuration["Internet:HttpDownPost"] = downPost ? "true" : "false";
    if (proxy is not null) builder.Configuration["Internet:Proxy"] = proxy;
    builder.Services.Configure<HostOptions>(o => o.ShutdownTimeout = TimeSpan.FromSeconds(2));
    builder.AddInternetTunnel();
    var app = builder.Build();
    var fake = new FakeOrigin(app);
    app.UseInternetTunnelOrigin();
    app.UsePathBase("/PartyElephant");
    app.UseWebSockets();
    app.Use(async (ctx, next) => { ctx.Response.Headers["X-Origin"] = "fake-online"; ctx.Response.Headers["X-Content-Type-Options"] = "nosniff"; await next(); });
    app.MapGet("/api/online/echo", (HttpContext ctx) => Results.Json(new
    {
        path = (ctx.Request.PathBase + ctx.Request.Path).Value,
        query = ctx.Request.QueryString.Value,
        internet = ctx.IsInternet(),
        client = ctx.InternetClient(),
        scheme = ctx.Request.Scheme,
        host = ctx.Request.Host.Value,
    }));
    app.MapPost("/api/online/echo", async (HttpContext ctx) =>
    {
        using var ms = new MemoryStream();
        await ctx.Request.Body.CopyToAsync(ms);
        return Results.Json(new { length = ms.Length, sha = Convert.ToHexString(SHA256.HashData(ms.ToArray())) });
    });
    app.MapGet("/api/online/blob", (HttpContext ctx, int n) =>
    {
        var data = RandomNumberGenerator.GetBytes(n);
        ctx.Response.Headers["X-Sha"] = Convert.ToHexString(SHA256.HashData(data));
        return Results.Bytes(data, "application/octet-stream");
    });
    app.MapGet("/admin/{**rest}", (HttpContext ctx) =>
    {
        ctx.Response.Headers.SetCookie = "pe_auth=abc; path=/PartyElephant; secure; httponly; samesite=lax";
        return Results.Content("<!doctype html><title>fake admin</title>", "text/html");
    });
    app.Map("/online/ws", async (HttpContext ctx) =>
    {
        if (!ctx.WebSockets.IsWebSocketRequest) { ctx.Response.StatusCode = 400; return; }
        var sub = ctx.WebSockets.WebSocketRequestedProtocols.FirstOrDefault();
        using var ws = await ctx.WebSockets.AcceptWebSocketAsync(new WebSocketAcceptContext { SubProtocol = sub, KeepAliveInterval = TimeSpan.FromSeconds(20) });
        await ws.SendAsync(Encoding.UTF8.GetBytes($"hello {ctx.Request.PathBase}{ctx.Request.Path}{ctx.Request.QueryString} internet={ctx.IsInternet()} client={ctx.InternetClient()}"),
            WebSocketMessageType.Text, true, ctx.RequestAborted);
        var buffer = new byte[64 * 1024];
        try
        {
            while (true)
            {
                using var ms = new MemoryStream();
                WebSocketReceiveResult r;
                do { r = await ws.ReceiveAsync(buffer, ctx.RequestAborted); ms.Write(buffer, 0, r.Count); } while (!r.EndOfMessage && r.MessageType != WebSocketMessageType.Close);
                if (r.MessageType == WebSocketMessageType.Close)
                {
                    fake.LastClose = $"{(int?)ws.CloseStatus} {ws.CloseStatusDescription}";
                    await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
                    return;
                }
                var data = ms.ToArray();
                if (r.MessageType == WebSocketMessageType.Text && Encoding.UTF8.GetString(data) is var s && s.StartsWith("close:"))
                {
                    await ws.CloseAsync((WebSocketCloseStatus)int.Parse(s[6..]), "kicked", ctx.RequestAborted);
                    return;
                }
                await ws.SendAsync(data, r.MessageType, true, ctx.RequestAborted);
            }
        }
        catch (Exception) when (ctx.RequestAborted.IsCancellationRequested) { }
        catch (WebSocketException) { }
    });
    await app.StartAsync();
    return fake;
}

sealed class FakeOrigin(WebApplication app)
{
    public WebApplication App { get; } = app;
    public string? LastClose { get; set; }
}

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
