// Party Elephant: test of the intranet bridge (docs/INTRANET_BRIDGE.md).
//
//   dotnet run --project deploy/bridge-harness            prints PASS/FAIL lines; exit code 0 = all pass
//
// Everything runs in this process on 127.0.0.1:
//   fake DirectoryLookup     /directory/v1/verify (needs Bearer <dir key>), /directory/v1/health
//   fake Qwen3-TTS           /v1/audio/speech (needs Bearer <tts key>; counts requests in flight)
//   fake game TV feed        /PartyElephant/online/ws?role=tv&lang= (hello, session, standings, full views, then frames/views/say)
//   "Azure"                  services.AddIntranetBridge + app.UseIntranetBridge (src/PartyElephant.Cloud/Bridge), Bridge:Key only:
//                            it never has the Directory or TTS keys
//   bridge agent             OnlineApp.Build with Online:Mode=bridge (src/PartyElephant.Online/Bridge), Internet:Transport=auto
//                            through BufferingProxy (strips WebSocket upgrades, answers only once complete, like Skyhigh)
// Checks: the link falls back to HTTP and comes up; the named clients reach the services with the keys added on the agent only;
// the allow-list (other paths and methods refused, on Azure, over the link and on the agent's local address); body limits; TTS
// concurrency; a directory outage; the agent stopped (calls fail fast, health "down") and restarted (reconnect); the link dropped
// at Azure (reconnect); the TV relay (one upstream per language for any number of TVs, late joiners get the state, languages
// kept apart, the page forced to ?tv=1, its HTTP calls, the TVs told to reconnect and fed again after a link drop).
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PartyElephant.Cloud.Bridge;
using PartyElephant.Online.Hosting;

const string DirKey = "dir-key-for-the-bridge-harness";
const string TtsKey = "tts-key-for-the-bridge-harness";
var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
var failures = 0;
void Check(bool ok, string what) { Console.WriteLine((ok ? "PASS " : "FAIL ") + what); if (!ok) failures++; }
var dataDir = Path.Combine(Path.GetTempPath(), "pe-bridge-harness-" + Guid.NewGuid().ToString("N")[..8]);
Directory.CreateDirectory(dataDir);
var http = new HttpClient(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(30) };

var fakes = new Fakes();
var directory = await StartAppAsync(0, fakes.MapDirectory);
var directoryPort = new Uri(directory.Urls.First()).Port;
var tts = await StartAppAsync(0, fakes.MapTts);
var tvSource = await StartAppAsync(0, fakes.MapTvSource);
var azure = await StartAzureAsync();
var azureUrl = azure.Urls.First();
var bridge = azure.Services.GetRequiredService<IntranetBridge>();
var pump = azure.Services.GetServices<IHostedService>().OfType<TvPump>().Single();
var factory = azure.Services.GetRequiredService<IHttpClientFactory>();
var probe = azure.Services.GetServices<IOnlineHealthProbe>().Single(p => p.Name == "bridge");
await using var proxy = new BufferingProxy(loseEvery: 0);
var agentPort = FreePort();
var agentUrl = $"http://127.0.0.1:{agentPort}/PartyElephant";
WebApplication? agent = null;
var tvs = new List<TvClient>();

try
{
    // ---- before the agent: calls fail fast and clearly
    {
        var sw = Stopwatch.StartNew();
        var error = await Try(() => Verify("before"));
        Check(error is HttpRequestException && sw.ElapsedMilliseconds < 5000, $"no link yet: a directory call fails fast ({error?.GetType().Name}: {error?.Message}, {sw.ElapsedMilliseconds} ms)");
        var h = await probe.CheckAsync(CancellationToken.None);
        Check(h.State == "down", $"no link yet: health line 'bridge' is {h.State} ({h.Detail})");
    }

    agent = await StartAgentAsync();
    Check(await WaitAsync(() => bridge.Links >= 2, 30), $"the agent's link is up ({bridge.Links} connections)");
    {
        var status = JsonDocument.Parse(await http.GetStringAsync(azureUrl + "/PartyElephant/_bridge/_tunnel/status")).RootElement;
        var transports = status.GetProperty("links").EnumerateArray().Select(l => l.GetProperty("transport").GetString()).ToList();
        Check(transports.Count >= 2 && transports.All(t => t == "http"), $"through the inspecting proxy the link uses the HTTP transport ({string.Join(",", transports)})");
        Check(status.GetProperty("lastRefusal").GetString()?.Contains("ws=False") == true, "the stripped WebSocket upgrade was refused first (auto fell back): " + status.GetProperty("lastRefusal"));
        Check(proxy.Requests > 0, $"the agent went through the proxy ({proxy.Requests} requests)");
        var agentHealth = await http.GetStringAsync(agentUrl + "/api/health");
        Check(agentHealth.Contains("\"mode\":\"bridge\"") && !agentHealth.Contains(DirKey) && !agentHealth.Contains(key), "agent /api/health answers in bridge mode, without keys");
    }

    // ---- the services through the named clients; keys only on the agent
    {
        var (status, body) = await Verify("902216", extraAuth: true);
        Check(status == 200 && body.Contains("\"employeeId\":\"902216\""), $"directory verify through the bridge ({status}) {body}");
        Check(fakes.DirectoryAuth.LastOrDefault() == "Bearer " + DirKey, "DirectoryLookup got the agent's key (Azure's Authorization dropped)");
        Check(!fakes.SawApiKey, "X-Api-Key from Azure did not reach DirectoryLookup");
        var health = await factory.CreateClient("directory").GetAsync("http://directory.invalid:18700/directory/v1/health");
        Check(health.StatusCode == HttpStatusCode.OK && fakes.HealthAuth.LastOrDefault() == "(none)", $"directory health through the bridge ({(int)health.StatusCode}), without credentials");

        var sw = Stopwatch.StartNew();
        var (ttsStatus, audio) = await Speak(300_000, 0);
        Check(ttsStatus == 200 && audio.Length == 300_000 && audio.AsSpan().SequenceEqual(Fakes.Audio(300_000)), $"TTS through the bridge: 300 KB of audio intact ({ttsStatus}, {sw.ElapsedMilliseconds} ms)");
        Check(fakes.TtsAuth.LastOrDefault() == "Bearer " + TtsKey, "TTS got the agent's key");
        var bigRequest = await factory.CreateClient("tts").PostAsync("http://172.16.6.62:8190/v1/audio/speech",
            new StringContent(JsonSerializer.Serialize(new { bytes = 10, delayMs = 0, pad = new string('x', 3_000_000) }), Encoding.UTF8, "application/json"));
        Check(bigRequest.StatusCode == HttpStatusCode.OK, $"TTS request of 3 MB (reference clip size) passes ({(int)bigRequest.StatusCode})");
    }

    // ---- the allow-list
    {
        var hitsBefore = fakes.Unexpected + fakes.DirectoryCalls;
        var other = await factory.CreateClient("directory").PostAsync("http://directory.invalid/directory/v1/users", new StringContent("{}"));
        Check(other.StatusCode == HttpStatusCode.NotFound, $"directory client: another path is refused on Azure ({(int)other.StatusCode})");
        var getTts = await factory.CreateClient("tts").GetAsync("http://172.16.6.62:8190/v1/audio/speech");
        Check(getTts.StatusCode == HttpStatusCode.NotFound, $"tts client: GET is refused ({(int)getTts.StatusCode})");
        var crossed = await factory.CreateClient("tts").PostAsync("http://x/directory/v1/verify", new StringContent("{}"));
        Check(crossed.StatusCode == HttpStatusCode.NotFound, $"tts client cannot reach the directory route ({(int)crossed.StatusCode})");
        foreach (var (method, path) in new[] { ("GET", "/bridge/anything"), ("GET", "/bridge/directory/verify"), ("POST", "/bridge/../admin"), ("GET", "/api/health"), ("GET", "/PartyElephant/api/online/config") })
        {
            using var r = await bridge.SendAsync(new HttpRequestMessage(new HttpMethod(method), "http://bridge" + path), CancellationToken.None);
            Check(r.StatusCode == HttpStatusCode.NotFound, $"over the link: {method} {path} refused ({(int)r.StatusCode})");
        }
        {
            using var noKey = new HttpRequestMessage(HttpMethod.Get, "http://bridge/bridge/ping") { Version = HttpVersion.Version20, VersionPolicy = HttpVersionPolicy.RequestVersionExact };
            using var r = await bridge.Invoker.SendAsync(noKey, CancellationToken.None);
            Check(r.StatusCode == HttpStatusCode.Unauthorized, $"over the link without the key: 401 ({(int)r.StatusCode})");
        }
        foreach (var path in new[] { "/bridge/directory/verify", "/PartyElephant/bridge/directory/verify", "/PartyElephant/bridge/tts/speech" })
        {
            var local = await http.PostAsync($"http://127.0.0.1:{agentPort}{path}", new StringContent("{\"account\":\"x\",\"password\":\"y\"}", Encoding.UTF8, "application/json"));
            Check(local.StatusCode == HttpStatusCode.NotFound, $"agent's local address: POST {path} is not the bridge ({(int)local.StatusCode})");
        }
        Check(fakes.Unexpected + fakes.DirectoryCalls == hitsBefore, "none of the refused requests reached an intranet service");
        var big = await factory.CreateClient("directory").PostAsync("http://d/directory/v1/verify", new StringContent(new string('x', 20_000)));
        Check(big.StatusCode == HttpStatusCode.RequestEntityTooLarge, $"directory request over 16 KB refused ({(int)big.StatusCode})");
    }

    // ---- TTS is never flooded: at most Bridge:TtsConcurrency (2) at once
    {
        fakes.TtsMaxInFlight = 0;
        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Speak(1000, 300)));
        Check(results.All(r => r.Status == 200) && fakes.TtsMaxInFlight <= 2, $"6 TTS calls at once: all answered, at most {fakes.TtsMaxInFlight} at the service at a time");
    }

    // ---- the TV relay
    {
        var page = await http.GetAsync(agentUrl + "/");
        Check(page.StatusCode == HttpStatusCode.Redirect && page.Headers.Location?.ToString() == "/PartyElephant/?tv=1", $"the page is forced to the TV view ({(int)page.StatusCode} {page.Headers.Location})");
        var page2 = await http.GetAsync(agentUrl + "/?tv=0&room=ABCD");
        Check(page2.Headers.Location?.ToString() == "/PartyElephant/?tv=1", $"?tv=0&room= cannot get the controller ({page2.Headers.Location})");
        var tvPage = await http.GetAsync(agentUrl + "/?tv=1");
        Check(tvPage.StatusCode == HttpStatusCode.OK && (await tvPage.Content.ReadAsStringAsync()).Contains("id=\"boot\""), $"GET /?tv=1 is the phone page ({(int)tvPage.StatusCode})");
        var me = await http.GetAsync(agentUrl + "/api/online/auth/me");
        Check(me.StatusCode == HttpStatusCode.Unauthorized, $"no sign-in on the intranet TV: auth/me {(int)me.StatusCode}");
        foreach (var path in new[] { "/api/online/me/prefs", "/admin/", "/api/online/auth/signin" })
        {
            var r = await http.GetAsync(agentUrl + path);
            Check(r.StatusCode == HttpStatusCode.NotFound, $"TV only: GET {path} → {(int)r.StatusCode}");
        }
        var phone = new ClientWebSocket();
        var phoneError = await Try(() => phone.ConnectAsync(new Uri($"ws://127.0.0.1:{agentPort}/PartyElephant/online/ws"), CancellationToken.None));
        Check(phoneError is WebSocketException, "a phone socket (no role=tv) is refused");

        var sw = Stopwatch.StartNew();
        var en1 = await TvClient.OpenAsync(agentPort, "en");
        var en2 = await TvClient.OpenAsync(agentPort, "en");
        var zh = await TvClient.OpenAsync(agentPort, "zh-TW");
        tvs.AddRange([en1, en2, zh]);
        Check(await en1.WaitAsync(m => m.Contains("\"kind\":\"frame\""), 15), $"first TV fed from Azure ({sw.ElapsedMilliseconds} ms to the first frame)");
        var first = en2.Messages.Take(4).Select(Kind).ToList();
        Check(await en2.WaitAsync(m => m.Contains("\"kind\":\"frame\""), 10) && en2.Messages.Take(4).Select(Kind).SequenceEqual(["hello", "session", "standings", "views:full"]),
            "second TV starts with hello, session, standings, full views: " + string.Join(",", en2.Messages.Take(4).Select(Kind)));
        Check(await zh.WaitAsync(m => m.Contains("\"kind\":\"frame\""), 10), "a zh-TW TV is fed");
        await Task.Delay(1500);
        var late = await TvClient.OpenAsync(agentPort, "en");
        tvs.Add(late);
        await late.WaitAsync(m => m.Contains("\"kind\":\"frame\""), 10);
        Check(late.Messages.Take(4).Select(Kind).SequenceEqual(["hello", "session", "standings", "views:full"]),
            "a TV joining mid-stream gets the cached state first: " + string.Join(",", late.Messages.Take(4).Select(Kind)));
        Check(fakes.TvLive("en") == 1 && fakes.TvLive("zh-TW") == 1 && pump.Sources == 2,
            $"one upstream per language: en {fakes.TvLive("en")} (3 TVs), zh-TW {fakes.TvLive("zh-TW")} (1 TV); pump sources {pump.Sources}");
        await Task.Delay(1500);
        var says = en1.Messages.Where(m => m.StartsWith("{\"t\":\"say\"")).ToList();
        Check(says.Count > 0 && says.All(m => m.Contains("\"lang\":\"en\"")) && zh.Messages.Where(m => m.StartsWith("{\"t\":\"say\"")).All(m => m.Contains("\"lang\":\"zh-TW\"")),
            $"host lines stay per language ({says.Count} en lines on an en TV)");
        long sent = fakes.TvBytes("en");
        Check(sent > 0 && en1.Bytes > sent / 2 && en2.Bytes > sent / 2, $"bandwidth: the game sent {sent / 1024} KB on the en feed once; each en TV received {en1.Bytes / 1024} / {en2.Bytes / 1024} KB");

        var state = await http.GetAsync(agentUrl + "/api/online/tv/state");
        Check(state.StatusCode == HttpStatusCode.OK && (await state.Content.ReadAsStringAsync()).Contains("\"kind\":\"session\""), $"api/online/tv/state from the cache ({(int)state.StatusCode})");
        var config = await http.GetStringAsync(agentUrl + "/api/online/config");
        Check(config.Contains("\"tvOnly\":true") && config.Contains("rally"), "api/online/config: " + config);
        var clip = await http.GetAsync(agentUrl + "/api/online/speech/hello.ogg");
        var clipBytes = await clip.Content.ReadAsByteArrayAsync();
        Check(clip.StatusCode == HttpStatusCode.OK && clipBytes.AsSpan().SequenceEqual(Fakes.Audio(5000)), $"speech clip fetched from Azure through the proxy ({(int)clip.StatusCode}, {clipBytes.Length} bytes)");
        var proxied = proxy.Requests;
        await http.GetByteArrayAsync(agentUrl + "/api/online/speech/hello.ogg");
        Check(proxy.Requests - proxied < 3, "the clip is cached (no second fetch through the proxy)");
        var missingClip = await http.GetAsync(agentUrl + "/api/online/speech/nothere.ogg");
        Check(missingClip.StatusCode == HttpStatusCode.NotFound, $"an unknown clip is 404 ({(int)missingClip.StatusCode})");

        // ---- the link drops at Azure: the TVs are told to reconnect, and are fed again
        foreach (var t in tvs) t.Messages.Clear();
        sw.Restart();
        await bridge.DropLinksAsync();
        Check(await en1.WaitClosedAsync(15), $"link dropped: the TV is told to reconnect ({en1.CloseStatus} {en1.CloseDescription}, {sw.ElapsedMilliseconds} ms)");
        Check((int?)en1.CloseStatus == 1012, $"close code 1012 (the page shows 'reconnecting', {(int?)en1.CloseStatus})");
        // as the page does: reopen at once, then with a growing pause while refused
        TvClient? back = null;
        for (var attempt = 0; back is null && sw.Elapsed < TimeSpan.FromSeconds(40); attempt++)
        {
            try { back = await TvClient.OpenAsync(agentPort, "en"); }
            catch (WebSocketException) { await Task.Delay(Math.Min(10000, 600 * (1 << Math.Min(4, attempt)))); }
        }
        if (back is null) throw new InvalidOperationException($"the TV could not reconnect within 40 s; link {bridge.Links}, pump sources {pump.Sources}");
        tvs.Add(back);
        Console.WriteLine($"  TV reopened {sw.ElapsedMilliseconds} ms after the drop (link {bridge.Links}, pump sources {pump.Sources})");
        Check(await back.WaitAsync(m => m.Contains("\"kind\":\"frame\""), 30) && back.Messages.Take(1).Select(Kind).SequenceEqual(["hello"]),
            $"the reconnected TV is fed again ({sw.ElapsedMilliseconds} ms after the drop)");
        Check(await WaitAsync(() => fakes.TvLive("en") == 1, 10), $"still one en upstream after the reconnect ({fakes.TvLive("en")})");

        foreach (var t in tvs) await t.DisposeAsync();
        tvs.Clear();
        Check(await WaitAsync(() => fakes.TvLive("en") == 0 && fakes.TvLive("zh-TW") == 0 && pump.Sources == 0, 30),
            $"no TVs left: the upstreams close after the linger ({fakes.TvLive("en")}, {fakes.TvLive("zh-TW")})");
    }

    // ---- the link drops: calls work again after the reconnect
    {
        await bridge.DropLinksAsync();
        var sw = Stopwatch.StartNew();
        var ok = false;
        while (!ok && sw.Elapsed < TimeSpan.FromSeconds(40))
        {
            try { ok = (await Verify("902216")).Status == 200; } catch (HttpRequestException) { }
            if (!ok) await Task.Delay(250);
        }
        Check(ok, $"after a link drop at Azure the agent reconnects; calls work again within {sw.ElapsedMilliseconds} ms");
    }

    // ---- DirectoryLookup down; TTS unaffected
    {
        await directory.StopAsync();
        await directory.DisposeAsync();
        var sw = Stopwatch.StartNew();
        var (status, body) = await Verify("902216");
        Check(status == 502 && body.Contains("unreachable") && sw.ElapsedMilliseconds < 8000, $"DirectoryLookup down: 502 unreachable in {sw.ElapsedMilliseconds} ms ({status} {body})");
        Check((await Speak(100, 0)).Status == 200, "TTS still answers while DirectoryLookup is down");
        var h = await probe.CheckAsync(CancellationToken.None);
        Check(h.State == "ok" && h.Detail?.Contains("directory") == true, $"health line still ok (the link is up) and names the last error: {h.Detail}");
        directory = await StartAppAsync(directoryPort, fakes.MapDirectory);
        Check((await Verify("902216")).Status == 200, "DirectoryLookup back: sign-in works again");
    }

    // ---- the agent stops: calls fail fast; it starts again: the link comes back
    {
        await agent.StopAsync();
        await agent.DisposeAsync();
        agent = null;
        Check(await WaitAsync(() => !bridge.LinkUp, 20), "agent stopped: Azure sees the link go down");
        var sw = Stopwatch.StartNew();
        var error = await Try(() => Verify("902216"));
        Check(error is HttpRequestException && sw.ElapsedMilliseconds < 5000, $"agent down: a sign-in fails fast ({sw.ElapsedMilliseconds} ms: {error?.Message})");
        sw.Restart();
        error = await Try(() => Speak(100, 0));
        Check(error is HttpRequestException && sw.ElapsedMilliseconds < 5000, $"agent down: a TTS call fails fast ({sw.ElapsedMilliseconds} ms), the hosts fall back to captions");
        var h = await probe.CheckAsync(CancellationToken.None);
        Check(h.State == "down", $"health line 'bridge' down: {h.Detail}");
        agent = await StartAgentAsync();
        Check(await WaitAsync(() => bridge.Links >= 2, 30), "agent restarted: the link is back");
        var ok = false;
        for (var i = 0; i < 40 && !ok; i++)
        {
            try { ok = (await Verify("902216")).Status == 200; } catch (HttpRequestException) { await Task.Delay(250); }
        }
        Check(ok, "agent restarted: sign-in works again");
        h = await probe.CheckAsync(CancellationToken.None);
        Check(h.State == "ok" && h.Ms is not null, $"health line 'bridge' ok, round trip {h.Ms} ms: {h.Detail}");
    }
}
catch (Exception ex) { Check(false, "unexpected: " + ex); }
finally
{
    foreach (var t in tvs) await t.DisposeAsync();
    foreach (var app in new[] { agent, azure, directory, tts, tvSource })
        if (app is not null) { try { await app.StopAsync(); await app.DisposeAsync(); } catch (Exception) { } }
    var eventLog = Path.Combine(dataDir, "bridge.log");
    if ((failures > 0 || args.Contains("--log")) && File.Exists(eventLog))
        foreach (var line in File.ReadLines(eventLog).TakeLast(40)) Console.WriteLine("  bridge.log| " + line);
    try { Directory.Delete(dataDir, true); } catch (Exception) { }
}
Console.WriteLine(failures == 0 ? "ALL PASS" : $"{failures} FAILED");
return failures == 0 ? 0 : 1;

// ---------------------------------------------------------------- helpers

async Task<(int Status, string Body)> Verify(string account, bool extraAuth = false)
{
    using var request = new HttpRequestMessage(HttpMethod.Post, "http://172.16.10.192:18700/directory/v1/verify")
    {
        Content = new StringContent(JsonSerializer.Serialize(new { account, password = "secret" }), Encoding.UTF8, "application/json"),
    };
    if (extraAuth)
    {
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer azure-must-not-send-this");
        request.Headers.TryAddWithoutValidation("X-Api-Key", "azure-must-not-send-this");
    }
    using var response = await factory.CreateClient("directory").SendAsync(request);
    return ((int)response.StatusCode, await response.Content.ReadAsStringAsync());
}

async Task<(int Status, byte[] Audio)> Speak(int bytes, int delayMs)
{
    using var response = await factory.CreateClient("tts").PostAsync("http://172.16.6.62:8190/v1/audio/speech",
        new StringContent(JsonSerializer.Serialize(new { bytes, delayMs }), Encoding.UTF8, "application/json"));
    return ((int)response.StatusCode, await response.Content.ReadAsByteArrayAsync());
}

static string Kind(string m)
{
    using var d = JsonDocument.Parse(m);
    var r = d.RootElement;
    var t = r.GetProperty("t").GetString();
    if (t != "tv") return t ?? "";
    var k = r.GetProperty("kind").GetString() ?? "";
    return k == "views" && r.GetProperty("full").GetBoolean() ? "views:full" : k;
}

static async Task<Exception?> Try(Func<Task> f)
{
    try { await f(); return null; } catch (Exception ex) { return ex; }
}

static async Task<bool> WaitAsync(Func<bool> condition, int seconds)
{
    var until = DateTime.UtcNow.AddSeconds(seconds);
    while (DateTime.UtcNow < until) { if (condition()) return true; await Task.Delay(100); }
    return condition();
}

static int FreePort()
{
    var l = new TcpListener(IPAddress.Loopback, 0);
    l.Start();
    var port = ((IPEndPoint)l.LocalEndpoint).Port;
    l.Stop();
    return port;
}

static async Task<WebApplication> StartAppAsync(int port, Action<WebApplication> map)
{
    var b = WebApplication.CreateBuilder();
    b.Logging.ClearProviders();
    b.WebHost.UseUrls($"http://127.0.0.1:{port}");
    var app = b.Build();
    app.UseWebSockets();
    map(app);
    await app.StartAsync();
    return app;
}

async Task<WebApplication> StartAzureAsync()
{
    var b = WebApplication.CreateBuilder();
    b.Logging.ClearProviders();
    b.WebHost.UseUrls("http://127.0.0.1:0");
    b.Configuration["Bridge:Key"] = key;
    b.Configuration["Bridge:WaitSeconds"] = "2";
    b.Configuration["Bridge:HttpIdleSeconds"] = "10";
    b.Configuration["Bridge:EventLog"] = Path.Combine(dataDir, "bridge.log");
    b.Configuration["Bridge:TvSourceUrl"] = tvSource.Urls.First().Replace("http://", "ws://") + "/PartyElephant/online/ws";
    b.Services.AddIntranetBridge(b.Configuration);
    b.Services.AddIntranetBridge(b.Configuration);    // idempotent
    var app = b.Build();
    app.UsePathBase("/PartyElephant");
    app.UseWebSockets();
    app.UseIntranetBridge();
    app.MapGet("/api/online/speech/{file}", (string file) => file == "hello.ogg" ? Results.Bytes(Fakes.Audio(5000), "audio/ogg") : Results.NotFound());
    await app.StartAsync();
    return app;
}

async Task<WebApplication> StartAgentAsync()
{
    var app = PartyElephant.Online.OnlineApp.Build([], b =>
    {
        b.Logging.ClearProviders();
        var c = b.Configuration;
        c["Online:Mode"] = "bridge";
        c["Online:Url"] = $"http://127.0.0.1:{agentPort}";
        c["Online:DataDir"] = dataDir;
        c["Online:DirectoryUrl"] = $"http://127.0.0.1:{directoryPort}/";
        c["Directory:Key"] = DirKey;
        c["Tts:Url"] = tts.Urls.First();
        c["Tts:Key"] = TtsKey;
        c["Internet:FrontUrl"] = azureUrl + "/PartyElephant/";
        c["Internet:Key"] = key;
        c["Internet:Transport"] = "auto";
        c["Internet:Proxy"] = proxy.Url;
        c["Internet:Connections"] = "2";
        c["Internet:HttpPollSeconds"] = "5";
        c["Bridge:TtsConcurrency"] = "2";
        c["Bridge:TvLingerSeconds"] = "3";
        b.Services.Configure<HostOptions>(o => o.ShutdownTimeout = TimeSpan.FromSeconds(3));
    });
    await app.StartAsync();
    return app;
}

/// <summary>The fake intranet services and the fake game TV feed, with what they saw.</summary>
sealed class Fakes
{
    public readonly ConcurrentQueue<string> DirectoryAuth = new(), HealthAuth = new(), TtsAuth = new();
    public volatile bool SawApiKey;
    public int Unexpected, DirectoryCalls, TtsInFlight, TtsMaxInFlight;
    private readonly ConcurrentDictionary<string, int> _tvLive = new();
    private readonly ConcurrentDictionary<string, long> _tvBytes = new();
    public int TvLive(string lang) => _tvLive.GetValueOrDefault(lang);
    public long TvBytes(string lang) => _tvBytes.GetValueOrDefault(lang);

    public static byte[] Audio(int n) { var a = new byte[n]; for (var i = 0; i < n; i++) a[i] = (byte)(i * 7 % 251); return a; }

    public void MapDirectory(WebApplication app)
    {
        app.MapPost("/directory/v1/verify", async (HttpContext ctx) =>
        {
            Interlocked.Increment(ref DirectoryCalls);
            var auth = ctx.Request.Headers.Authorization.ToString();
            DirectoryAuth.Enqueue(auth);
            if (ctx.Request.Headers.ContainsKey("X-Api-Key")) SawApiKey = true;
            if (auth != "Bearer dir-key-for-the-bridge-harness") return Results.StatusCode(401);
            var input = await JsonDocument.ParseAsync(ctx.Request.Body);
            var account = input.RootElement.GetProperty("account").GetString();
            return Results.Json(new { valid = true, throttled = false, user = new { employeeId = account, displayName = "Test User" } });
        });
        app.MapGet("/directory/v1/health", (HttpContext ctx) =>
        {
            HealthAuth.Enqueue(ctx.Request.Headers.Authorization.ToString() is { Length: > 0 } a ? a : "(none)");
            return Results.Json(new { ok = true });
        });
        app.MapFallback(() => { Interlocked.Increment(ref Unexpected); return Results.NotFound(); });
    }

    public void MapTts(WebApplication app)
    {
        app.MapPost("/v1/audio/speech", async (HttpContext ctx) =>
        {
            TtsAuth.Enqueue(ctx.Request.Headers.Authorization.ToString());
            if (ctx.Request.Headers.Authorization.ToString() != "Bearer tts-key-for-the-bridge-harness") return Results.StatusCode(401);
            var n = Interlocked.Increment(ref TtsInFlight);
            int max;
            while (n > (max = Volatile.Read(ref TtsMaxInFlight)) && Interlocked.CompareExchange(ref TtsMaxInFlight, n, max) != max) { }
            try
            {
                var input = await JsonDocument.ParseAsync(ctx.Request.Body);
                var delay = input.RootElement.GetProperty("delayMs").GetInt32();
                if (delay > 0) await Task.Delay(delay);
                return Results.Bytes(Audio(input.RootElement.GetProperty("bytes").GetInt32()), "audio/ogg");
            }
            finally { Interlocked.Decrement(ref TtsInFlight); }
        });
        app.MapFallback(() => { Interlocked.Increment(ref Unexpected); return Results.NotFound(); });
    }

    /// <summary>The game's TV socket as OnlineGameHost.Tv.cs sends it: hello, session, standings, a full views, then frames (20/s),
    /// views (10/s) and a host line per language now and then.</summary>
    public void MapTvSource(WebApplication app)
    {
        app.Map("/PartyElephant/online/ws", async (HttpContext ctx) =>
        {
            if (!ctx.WebSockets.IsWebSocketRequest || ctx.Request.Query["role"] != "tv") { ctx.Response.StatusCode = 400; return; }
            var lang = ctx.Request.Query["lang"].ToString();
            using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
            _tvLive.AddOrUpdate(lang, 1, (_, v) => v + 1);
            async Task Send(string s)
            {
                var b = Encoding.UTF8.GetBytes(s);
                _tvBytes.AddOrUpdate(lang, b.Length, (_, v) => v + b.Length);
                await ws.SendAsync(b, WebSocketMessageType.Text, true, ctx.RequestAborted);
            }
            var closed = Task.Run(async () => { var buf = new byte[256]; try { while ((await ws.ReceiveAsync(buf, ctx.RequestAborted)).MessageType != WebSocketMessageType.Close) { } } catch (Exception) { } });
            try
            {
                await Send("{\"t\":\"tv\",\"kind\":\"hello\",\"online\":true,\"tmcAuth\":true,\"minigames\":[\"rally\",\"pop\"]}");
                await Send("{\"t\":\"tv\",\"kind\":\"session\",\"view\":{\"phase\":\"minigame\",\"lang\":\"" + lang + "\"}}");
                await Send("{\"t\":\"tv\",\"kind\":\"standings\",\"rotation\":1,\"standings\":[]}");
                await Send("{\"t\":\"tv\",\"kind\":\"views\",\"game\":\"rally\",\"k\":0,\"practice\":false,\"full\":true,\"cam\":{\"focus\":null},\"views\":[{\"id\":1,\"t\":\"view\",\"trk\":\"static scene\"}]}");
                for (var n = 1; !closed.IsCompleted; n++)
                {
                    await Send("{\"t\":\"tv\",\"kind\":\"frame\",\"game\":\"rally\",\"k\":" + n + ",\"practice\":false,\"data\":{\"n\":" + n + ",\"pad\":\"" + new string('k', 400) + "\"}}");
                    if (n % 2 == 0) await Send("{\"t\":\"tv\",\"kind\":\"views\",\"game\":\"rally\",\"k\":" + n + ",\"practice\":false,\"full\":false,\"cam\":{\"focus\":1},\"views\":[{\"id\":1,\"t\":\"view\",\"x\":" + n + "}]}");
                    if (n % 10 == 0) await Send("{\"t\":\"say\",\"seat\":\"pbp\",\"clip\":\"c" + n + "\",\"text\":\"line\",\"ms\":1200,\"lang\":\"" + lang + "\"}");
                    await Task.WhenAny(closed, Task.Delay(50));
                }
            }
            catch (Exception) { }
            finally { _tvLive.AddOrUpdate(lang, 0, (_, v) => v - 1); }
        });
    }
}

/// <summary>A browser TV view of the intranet: its socket to the agent, and everything it received.</summary>
sealed class TvClient : IAsyncDisposable
{
    private readonly ClientWebSocket _ws = new();
    private Task _loop = Task.CompletedTask;
    public readonly List<string> Messages = [];
    public long Bytes;
    public WebSocketCloseStatus? CloseStatus;
    public string? CloseDescription;
    private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static async Task<TvClient> OpenAsync(int port, string lang)
    {
        var c = new TvClient();
        await c._ws.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/PartyElephant/online/ws?role=tv&lang={lang}"), CancellationToken.None);
        c._loop = Task.Run(c.LoopAsync);
        return c;
    }

    private async Task LoopAsync()
    {
        var buffer = new byte[256 * 1024];
        using var ms = new MemoryStream();
        try
        {
            while (true)
            {
                var r = await _ws.ReceiveAsync(buffer, CancellationToken.None);
                if (r.MessageType == WebSocketMessageType.Close) { CloseStatus = _ws.CloseStatus; CloseDescription = _ws.CloseStatusDescription; break; }
                ms.Write(buffer, 0, r.Count);
                if (!r.EndOfMessage) continue;
                Interlocked.Add(ref Bytes, ms.Length);
                lock (Messages) Messages.Add(Encoding.UTF8.GetString(ms.ToArray()));
                ms.SetLength(0);
            }
        }
        catch (Exception) { }
        _closed.TrySetResult();
    }

    public async Task<bool> WaitAsync(Func<string, bool> match, int seconds)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < until)
        {
            lock (Messages) if (Messages.Any(match)) return true;
            await Task.Delay(50);
        }
        return false;
    }

    public async Task<bool> WaitClosedAsync(int seconds) => await Task.WhenAny(_closed.Task, Task.Delay(TimeSpan.FromSeconds(seconds))) == _closed.Task;

    public async ValueTask DisposeAsync()
    {
        try { if (_ws.State == WebSocketState.Open) await _ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None); } catch (Exception) { }
        await Task.WhenAny(_loop, Task.Delay(2000));
        _ws.Abort();
        _ws.Dispose();
    }
}
