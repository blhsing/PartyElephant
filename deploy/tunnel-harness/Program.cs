// Party Elephant Online: test of the internet front built into PartyElephant.Cloud (src/PartyElephant.Cloud/Tunnel).
//
//   dotnet run --project deploy/tunnel-harness                                  starts the built Cloud itself (Debug build of src/PartyElephant.Cloud)
//   dotnet run --project deploy/tunnel-harness -- --front <base> --key <key>    against a Cloud already running with Tunnel:Key = <key>
//   ... --idle 90                                                               also keeps a socket idle that long through the tunnel
// <base> e.g. http://127.0.0.1:5233/PartyElephant. Prints PASS/FAIL; exit code 0 = all pass.
//
// A fake online service plays the origin: it opens the tunnel with the real client (Client/, Tmc.InternetTunnel.Client) and
// serves /PartyElephant/api/online/echo, /PartyElephant/admin/ and the WebSocket /PartyElephant/online/ws (echo).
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
var front = Arg("--front")?.TrimEnd('/');
var key = Arg("--key");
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

    // ---- tunnel up
    var origin = await StartOriginAsync(front, key);
    Check(await WaitStatus(true, 2), "status: connected with 2 tunnel connections");

    var echoReq = new HttpRequestMessage(HttpMethod.Get, front + "/api/online/echo?a=1&b=%C3%A9");
    echoReq.Headers.TryAddWithoutValidation("X-Tunnel-Client", "6.6.6.6");   // a browser must not be able to set it
    echoReq.Headers.TryAddWithoutValidation("X-Client-IP", "203.0.113.7:51234");
    var echoRes = await http.SendAsync(echoReq);
    var echo = JsonDocument.Parse(await echoRes.Content.ReadAsStringAsync()).RootElement;
    Check(echoRes.StatusCode == HttpStatusCode.OK, $"GET /api/online/echo → {(int)echoRes.StatusCode}");
    Check(echo.GetProperty("path").GetString() == "/PartyElephant/api/online/echo" && echo.GetProperty("query").GetString() == "?a=1&b=%C3%A9",
        $"origin got the full path and query ({echo.GetProperty("path")}{echo.GetProperty("query")})");
    Check(echo.GetProperty("internet").GetBoolean() && echo.GetProperty("scheme").GetString() == "https",
        $"origin sees a tunnel request (internet {echo.GetProperty("internet")}, scheme {echo.GetProperty("scheme")})");
    Check(echo.GetProperty("client").GetString() == "203.0.113.7", $"origin got the browser's address, not the spoofed header ({echo.GetProperty("client")})");
    Check(echo.GetProperty("host").GetString() == new Uri(front).Authority, $"origin got the browser's host ({echo.GetProperty("host")})");
    Check(echoRes.Headers.TryGetValues("X-Origin", out var xo) && xo.Single() == "fake-online", "response headers come from the origin");
    Check(!echoRes.Headers.TryGetValues("X-Content-Type-Options", out var nos) || nos.Count() == 1, "no doubled security headers");

    var body = RandomNumberGenerator.GetBytes(300_000);
    var post = await http.PostAsync(front + "/api/online/echo", new ByteArrayContent(body));
    var postJson = JsonDocument.Parse(await post.Content.ReadAsStringAsync()).RootElement;
    Check(post.StatusCode == HttpStatusCode.OK && postJson.GetProperty("sha").GetString() == Convert.ToHexString(SHA256.HashData(body)),
        $"POST 300 KB through the tunnel ({(int)post.StatusCode}, {postJson.GetProperty("length")} bytes)");

    var admin = await http.GetAsync(front + "/admin/");
    Check(admin.StatusCode == HttpStatusCode.OK && (await admin.Content.ReadAsStringAsync()).Contains("fake admin")
          && admin.Headers.TryGetValues("Set-Cookie", out var sc) && sc.Single().StartsWith("pe_auth="), "GET /admin/ is forwarded, with its Set-Cookie");
    var adminNoSlash = await http.GetAsync(front + "/admin");
    Check(adminNoSlash.StatusCode == HttpStatusCode.OK, $"GET /admin is forwarded ({(int)adminNoSlash.StatusCode})");
    var missing = await http.GetAsync(front + "/api/online/nothing-here");
    Check(missing.StatusCode == HttpStatusCode.NotFound, $"the origin's 404 passes through ({(int)missing.StatusCode})");

    var sw = Stopwatch.StartNew();
    var many = await Task.WhenAll(Enumerable.Range(0, 50).Select(i => http.GetStringAsync(front + "/api/online/echo?n=" + i)));
    Check(many.Select((s, i) => s.Contains($"?n={i}\"")).All(x => x), $"50 parallel requests ({sw.ElapsedMilliseconds} ms)");

    // ---- WebSocket echo
    {
        var ws = new ClientWebSocket();
        ws.Options.AddSubProtocol("pe.v1");
        ws.Options.SetRequestHeader("X-Tunnel-Client", "6.6.6.6");
        await ws.ConnectAsync(new Uri(wsFront + "/online/ws?seat=3"), CancellationToken.None);
        Check(ws.State == WebSocketState.Open && ws.SubProtocol == "pe.v1", $"WebSocket /online/ws open (sub-protocol {ws.SubProtocol})");
        var hello = await ReceiveText(ws);
        Check(hello == "hello /PartyElephant/online/ws?seat=3 internet=True client=127.0.0.1", "origin side of the socket: " + hello);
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
        Check(inOrder, $"100 text echoes in order, RTT median {rtts[50]:F1} ms");
        var big = RandomNumberGenerator.GetBytes(200_000);
        await ws.SendAsync(big, WebSocketMessageType.Binary, true, CancellationToken.None);
        var (bigBack, bigType) = await Receive(ws);
        Check(bigType == WebSocketMessageType.Binary && bigBack.AsSpan().SequenceEqual(big), $"200 KB binary echo ({bigBack.Length} bytes)");
        if (idleSeconds > 0)
        {
            Console.WriteLine($"  keeping the socket idle for {idleSeconds} s ...");
            await Task.Delay(TimeSpan.FromSeconds(idleSeconds));
            await ws.SendAsync("after idle"u8.ToArray(), WebSocketMessageType.Text, true, CancellationToken.None);
            Check(await ReceiveText(ws) == "after idle", $"the socket still works after {idleSeconds} s idle");
        }
        await ws.SendAsync("close:4321"u8.ToArray(), WebSocketMessageType.Text, true, CancellationToken.None);
        var (_, t) = await Receive(ws);
        Check(t == WebSocketMessageType.Close && (int?)ws.CloseStatus == 4321 && ws.CloseStatusDescription == "kicked",
            $"the origin's close code reaches the browser ({(int?)ws.CloseStatus} {ws.CloseStatusDescription})");
    }
    {
        var ws = new ClientWebSocket();
        await ws.ConnectAsync(new Uri(wsFront + "/online/ws"), CancellationToken.None);
        await ReceiveText(ws);
        await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None);
        await Task.Delay(500);
        Check(origin.LastClose == "1000 bye", $"the browser's close reaches the origin ({origin.LastClose})");
    }
    {
        var ws = new ClientWebSocket();
        await ws.ConnectAsync(new Uri(wsFront + "/online/nows"), CancellationToken.None);
        var (_, t) = await Receive(ws);
        Check(t == WebSocketMessageType.Close && (int?)ws.CloseStatus == 4404 && ws.CloseStatusDescription == "refused",
            $"WebSocket refused by the origin (404) closes with {(int?)ws.CloseStatus} {ws.CloseStatusDescription}");
    }

    // ---- the service goes away under an open socket, then comes back
    {
        var ws = new ClientWebSocket();
        await ws.ConnectAsync(new Uri(wsFront + "/online/ws"), CancellationToken.None);
        await ReceiveText(ws);
        var stopping = origin.App.StopAsync();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        WebSocketMessageType? kind = null;
        try { kind = (await Receive(ws, cts.Token)).Type; } catch (Exception) { }
        Check(kind == WebSocketMessageType.Close && (int?)ws.CloseStatus is 4502 or 1001,
            $"an open socket is closed clearly when the service stops ({(int?)ws.CloseStatus} {ws.CloseStatusDescription})");
        await stopping;
        await origin.App.DisposeAsync();
    }
    Check(await WaitStatus(false, 0), "status: not connected after the service stopped");
    await CheckOffline("after the service stopped");

    origin = await StartOriginAsync(front, key);
    Check(await WaitStatus(true, 2), "status: connected again after the service restarted");
    var again = await http.GetAsync(front + "/api/online/echo?again=1");
    Check(again.StatusCode == HttpStatusCode.OK, $"requests work again ({(int)again.StatusCode})");
    {
        var ws = new ClientWebSocket();
        await ws.ConnectAsync(new Uri(wsFront + "/online/ws"), CancellationToken.None);
        await ReceiveText(ws);
        await ws.SendAsync("x"u8.ToArray(), WebSocketMessageType.Text, true, CancellationToken.None);
        Check(await ReceiveText(ws) == "x", "WebSocket works again");
        await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
    }
    Check((await http.GetStringAsync(front + "/api/health")).Contains("\"ok\":true"), "local: /api/health still answers");
    await origin.App.StopAsync();
}
catch (Exception ex) { Check(false, "unexpected: " + ex); }
finally
{
    if (cloud is not null) { try { cloud.Kill(true); } catch (Exception) { } }
}
Console.WriteLine(failures == 0 ? "ALL PASS" : $"{failures} FAILED");
return failures == 0 ? 0 : 1;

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

async Task<bool> WaitStatus(bool connected, int atLeast)
{
    for (var i = 0; i < 60; i++)
    {
        var s = JsonDocument.Parse(await http.GetStringAsync(front + "/_tunnel/status")).RootElement;
        if (s.GetProperty("connected").GetBoolean() == connected && (!connected || s.GetProperty("connections").GetInt32() >= atLeast)) return true;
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

static async Task<FakeOrigin> StartOriginAsync(string front, string key)
{
    var builder = WebApplication.CreateBuilder();
    builder.Logging.ClearProviders();
    builder.WebHost.UseUrls("http://127.0.0.1:0");
    builder.Configuration["Internet:FrontUrl"] = front + "/";
    builder.Configuration["Internet:Key"] = key;
    builder.Configuration["Internet:Connections"] = "2";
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
