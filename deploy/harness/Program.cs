// Party Elephant transport harness.
//   selftest --cloud <baseUrl> [--room CODE]   laptop + relay phone + WebRTC phone, prints PASS/FAIL, exit code 0 = all pass
//   laptop   --cloud <baseUrl> --room CODE     laptop with an echo sink until Ctrl+C (for browser tests of connection.js)
// baseUrl e.g. https://test-officialwebsite.azurewebsites.net/PartyElephant or http://localhost:5233/PartyElephant
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PartyElephant.Server.Contracts;
using PartyElephant.Server.Transport;
using SIPSorcery.Net;

if (args.Length > 0 && args[0] == "candidates") return await CandidateTests.RunAsync();
var mode = args.Length > 0 ? args[0] : "selftest";
string Arg(string name, string? def = null) { var i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : def ?? throw new ArgumentException(name + " required"); }
var cloud = Arg("--cloud", "https://test-officialwebsite.azurewebsites.net/PartyElephant").TrimEnd('/');
var room = Arg("--room", "T" + Random.Shared.Next(10000, 99999));
var verbose = args.Contains("--verbose");

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { Args = [] });
builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole(o => { o.SingleLine = true; o.TimestampFormat = "HH:mm:ss.fff "; });
builder.Logging.SetMinimumLevel(verbose ? LogLevel.Trace : LogLevel.Information);
builder.Logging.AddFilter("Microsoft", LogLevel.Warning);
builder.Configuration["Transport:CloudUrl"] = cloud;
builder.Configuration["Transport:Room"] = room;
builder.Configuration["Transport:RoomSecret"] = "harness-secret-" + Environment.MachineName;
if (args.Contains("--sip")) builder.Configuration["Transport:LibraryLogging"] = "true";
builder.Services.AddPhoneTransports(builder.Configuration);
builder.Services.AddSingleton<EchoSink>();
builder.Services.AddSingleton<IPhoneLinkSink>(sp => sp.GetRequiredService<EchoSink>());
using var host = builder.Build();
var link = host.Services.GetRequiredService<CloudHostLink>();
var online = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
link.StatusChanged += s => { if (s.State == CloudLinkState.Online) online.TrySetResult(); };
await host.StartAsync();
Console.WriteLine($"laptop: cloud {cloud}, room {room}");
if (await Task.WhenAny(online.Task, Task.Delay(30000)) != online.Task) { Console.WriteLine("FAIL laptop did not get online: " + link.Status); return 2; }
Console.WriteLine("PASS laptop online");

if (mode == "laptop")
{
    Console.WriteLine($"phone page: {link.PhoneUrl()}  (test page: {cloud}/js/net/test.html?room={room})");
    var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; done.TrySetResult(); };
    await done.Task;
    await host.StopAsync();
    return 0;
}

var failures = 0;
void Check(bool ok, string what) { Console.WriteLine((ok ? "PASS " : "FAIL ") + what); if (!ok) failures++; }
var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
var wsBase = cloud.Replace("https://", "wss://").Replace("http://", "ws://");

// ---- HTTP endpoints
try
{
    var health = await http.GetStringAsync(cloud + "/api/health");
    Check(health.Contains("\"ok\":true"), "GET /api/health → " + health);
    var live = await http.GetStringAsync(cloud + "/api/room/" + room);
    Check(live.Contains("\"live\":true"), "GET /api/room/{room} live → " + live);
    var dead = await http.GetStringAsync(cloud + "/api/room/ZZZZZZ");
    Check(dead.Contains("\"live\":false"), "GET /api/room/ZZZZZZ not live");
}
catch (Exception ex) { Check(false, "HTTP endpoints: " + ex.Message); }

// ---- a second host with another secret is refused
{
    using var ws2 = new ClientWebSocket();
    ws2.Options.CollectHttpResponseDetails = true;
    ws2.Options.SetRequestHeader("X-PE-Room-Secret", "someone-else");
    try { await ws2.ConnectAsync(new Uri($"{wsBase}/api/host?room={room}"), CancellationToken.None); Check(false, "second host refused (was accepted)"); }
    catch (WebSocketException) { Check((int)ws2.HttpStatusCode == 409, $"second host with another secret refused ({(int)ws2.HttpStatusCode})"); }
}

// ---- phone for a room without a host
{
    var p = await PhoneSocket.ConnectAsync($"{wsBase}/api/play?room=ZZZZZZ");
    var first = await p.NextAsync(TimeSpan.FromSeconds(10));
    await p.WaitClosedAsync(TimeSpan.FromSeconds(10));
    Check(first?.GetProperty("t").GetString() == "bye" && (int?)p.Ws.CloseStatus == 4404, $"phone without host gets bye/4404 ({first}, {(int?)p.Ws.CloseStatus})");
}

var sink = host.Services.GetRequiredService<EchoSink>();

// ---- relay phone
try
{
    var p = await PhoneSocket.ConnectAsync($"{wsBase}/api/play?room={room}");
    var ready = await p.NextAsync(TimeSpan.FromSeconds(10));
    Check(ready?.GetProperty("t").GetString() == "ready", "relay phone: ready " + ready);
    await p.SendAsync(new { t = "link", on = true });
    await p.SendAsync(new { t = "msg", m = new { t = "hello", playerKey = "relay-phone" } });
    var welcome = await p.NextMsgAsync(TimeSpan.FromSeconds(10));
    Check(welcome?.GetProperty("t").GetString() == "welcome" && welcome.Value.GetProperty("via").GetString() == "relay", "relay phone: welcome via relay");
    var rtts = new List<double>();
    for (int i = 0; i < 20; i++)
    {
        var sw = Stopwatch.StartNew();
        await p.SendAsync(new { t = "msg", m = new { t = "echo", n = i } });
        var e = await p.NextMsgAsync(TimeSpan.FromSeconds(5));
        if (e?.GetProperty("n").GetInt32() == i) rtts.Add(sw.Elapsed.TotalMilliseconds);
    }
    Check(rtts.Count == 20, $"relay phone: 20 echoes in order, RTT median {Median(rtts):F0} ms");
    var big = new string('x', 60_000);
    await p.SendAsync(new { t = "msg", m = new { t = "echo", n = 99, big } });
    var be = await p.NextMsgAsync(TimeSpan.FromSeconds(10));
    Check(be?.GetProperty("big").GetString()?.Length == 60_000, "relay phone: 60 KB message round trip");
    // The same player on a second connection: the server replaces the first (bye{replaced} + Close). The first
    // socket must get an in-band _bye and stay open (it may be carrying the phone's direct-path signaling).
    var p2 = await PhoneSocket.ConnectAsync($"{wsBase}/api/play?room={room}");
    await p2.NextAsync(TimeSpan.FromSeconds(10));
    await p2.SendAsync(new { t = "link", on = true });
    await p2.SendAsync(new { t = "msg", m = new { t = "hello", playerKey = "relay-phone" } });
    var w2 = await p2.NextMsgAsync(TimeSpan.FromSeconds(10));
    var r1 = await p.NextMsgAsync(TimeSpan.FromSeconds(5));
    var r2 = await p.NextMsgAsync(TimeSpan.FromSeconds(5));
    await Task.Delay(500);
    Check(w2?.GetProperty("t").GetString() == "welcome" && r1?.GetProperty("t").GetString() == "bye" && r2?.GetProperty("t").GetString() == "_bye"
          && p.Ws.State == WebSocketState.Open, $"relay phone replaced: old path gets bye + _bye, socket stays open ({r1?.GetProperty("t")}, {r2?.GetProperty("t")}, {p.Ws.State})");
    await p2.Ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
    await p.Ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
    await Task.Delay(1500);
    Check(sink.Disconnected.Any(c => c.StartsWith("relay:")), "relay phone: server saw the disconnect");
}
catch (Exception ex) { Check(false, "relay phone: " + ex); }

// ---- WebRTC phone (SIPSorcery as the offering browser)
try
{
    var p = await PhoneSocket.ConnectAsync($"{wsBase}/api/play?room={room}");
    var ready = await p.NextAsync(TimeSpan.FromSeconds(10));
    // --phone-bind IP: the "phone" uses only that local address (e.g. the upstream Wi-Fi address, as a provider
    // phone on its own hotspot would). --hide-host: like Chrome/Safari, the phone never reveals its host addresses
    // (they become unresolvable *.local names), so the laptop must learn it peer-reflexively from its checks.
    var phoneBind = Array.IndexOf(args, "--phone-bind") is var bi and >= 0 ? System.Net.IPAddress.Parse(args[bi + 1]) : null;
    var hideHost = args.Contains("--hide-host");
    string Mdns(string cand) => System.Text.RegularExpressions.Regex.Replace(cand, @"^((?:a=)?(?:candidate:)?\S+ \d+ \S+ \d+ )(\S+)( \d+ typ host)", m => m.Groups[1].Value + Guid.NewGuid() + ".local" + m.Groups[3].Value);
    var pc = new RTCPeerConnection(new RTCConfiguration
    {
        iceServers = args.Contains("--nostun") ? [] : [new RTCIceServer { urls = "stun:stun.l.google.com:19302" }],
        X_ICEIncludeAllInterfaceAddresses = phoneBind is null,
        X_BindAddress = phoneBind,
    });
    var pcId = "h" + Random.Shared.Next(100000, 999999);
    var msgDc = await pc.createDataChannel("msg", new RTCDataChannelInit { ordered = true });
    var inDc = await pc.createDataChannel("in", new RTCDataChannelInit { ordered = false, maxRetransmits = 0 });
    var inbox = new BlockingCollection<JsonElement>();
    var inAcks = 0;
    msgDc.onmessage += (_, proto, data) => { if (verbose) Console.WriteLine($"phone: msg channel got {data.Length} B ({proto})"); try { inbox.Add(JsonDocument.Parse(data).RootElement.Clone()); } catch (Exception ex) { Console.WriteLine("phone: bad message " + ex.Message); } };
    inDc.onmessage += (_, _, data) => { if (JsonDocument.Parse(data).RootElement.GetProperty("t").GetString() == "inAck") Interlocked.Increment(ref inAcks); };
    var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    msgDc.onopen += () => opened.TrySetResult();
    pc.ondatachannel += dc => Console.WriteLine($"phone: ondatachannel {dc.label} {dc.id}");
    var candidatesSent = 0;
    pc.onicecandidate += c =>
    {
        if (c is null) return;
        Interlocked.Increment(ref candidatesSent);
        var cs = hideHost && c.type == RTCIceCandidateType.host ? Mdns(c.candidate) : c.candidate;
        _ = p.SendAsync(new { t = "sig", s = new { type = "cand", pc = pcId, candidate = cs, sdpMid = c.sdpMid, sdpMLineIndex = c.sdpMLineIndex } });
    };
    var offer = pc.createOffer(null);
    await pc.setLocalDescription(offer);
    var offerSdp = hideHost
        ? string.Join("\r\n", offer.sdp.Split('\n').Select(l => l.TrimEnd('\r')).Select(l => l.StartsWith("a=candidate:") && l.Contains(" typ host") ? Mdns(l) : l))
        : offer.sdp;
    if (verbose) Console.WriteLine("phone offer candidates:\n" + string.Join("\n", offerSdp.Split('\n').Where(l => l.StartsWith("a=candidate"))));
    await p.SendAsync(new { t = "sig", s = new { type = "offer", pc = pcId, sdp = offerSdp } });
    var answered = false; var remoteCands = 0;
    var sw0 = Stopwatch.StartNew();
    _ = Task.Run(async () =>
    {
        while (true)
        {
            var e = await p.NextAsync(TimeSpan.FromSeconds(30));
            if (e is null) break;
            if (e.Value.GetProperty("t").GetString() != "sig") continue;
            var s = e.Value.GetProperty("s");
            switch (s.GetProperty("type").GetString())
            {
                case "answer":
                    var r = pc.setRemoteDescription(new RTCSessionDescriptionInit { type = RTCSdpType.answer, sdp = s.GetProperty("sdp").GetString() });
                    answered = r == SetDescriptionResultEnum.OK;
                    if (verbose) Console.WriteLine("answer sdp candidates:\n" + string.Join("\n", s.GetProperty("sdp").GetString()!.Split('\n').Where(l => l.StartsWith("a=candidate"))));
                    break;
                case "cand":
                    remoteCands++;
                    if (verbose) Console.WriteLine("remote cand: " + s.GetProperty("candidate").GetString());
                    pc.addIceCandidate(new RTCIceCandidateInit { candidate = s.GetProperty("candidate").GetString(), sdpMid = s.GetProperty("sdpMid").GetString(), sdpMLineIndex = (ushort)s.GetProperty("sdpMLineIndex").GetInt32() });
                    break;
                case "unavailable":
                    Console.WriteLine("laptop said unavailable: " + s);
                    break;
            }
        }
    });
    var ok = await Task.WhenAny(opened.Task, Task.Delay(20000)) == opened.Task;
    // (SIPSorcery as a browser stand-in; real browsers send at once.)
    Action<RTCDataChannel, string> PSend = (d, s) => d.send(s);
    Check(answered, "webrtc phone: answer accepted");
    Check(ok, $"webrtc phone: data channel open in {sw0.ElapsedMilliseconds} ms (local cands sent {candidatesSent}, remote cands {remoteCands})");
    if (ok)
    {
        { var ne = pc.GetRtpChannel().NominatedEntry; Console.WriteLine($"phone nominated: local {ne?.LocalCandidate?.ToShortString()} remote {ne?.RemoteCandidate?.ToShortString()} dest {ne?.RemoteCandidate?.DestinationEndPoint}; phone rtp socket {pc.GetRtpChannel().RTPLocalEndPoint}"); }
        PSend(msgDc, JsonSerializer.Serialize(new { t = "hello", playerKey = "rtc-phone" }));
        var w = inbox.TryTake(out var welcome, 5000) ? welcome : default;
        Check(w.ValueKind == JsonValueKind.Object && w.GetProperty("t").GetString() == "welcome" && w.GetProperty("via").GetString() == "webrtc", "webrtc phone: welcome via webrtc " + (w.ValueKind == JsonValueKind.Object ? w.GetProperty("info").GetString() : ""));
        var rtts = new List<double>();
        var ups = new List<double>();
        var downs = new List<double>();
        for (int i = 0; i < 20; i++)
        {
            var ts = Stopwatch.GetTimestamp();
            PSend(msgDc, JsonSerializer.Serialize(new { t = "echo", n = i, ts }));
            if (inbox.TryTake(out var e, 5000) && e.GetProperty("n").GetInt32() == i)
            {
                var now = Stopwatch.GetTimestamp();
                var rx = e.GetProperty("rx").GetInt64();
                rtts.Add(Stopwatch.GetElapsedTime(ts, now).TotalMilliseconds);
                ups.Add(Stopwatch.GetElapsedTime(ts, rx).TotalMilliseconds);
                downs.Add(Stopwatch.GetElapsedTime(rx, now).TotalMilliseconds);
            }
            await Task.Delay(Random.Shared.Next(5, 40)); // like real traffic, not in lockstep with any timer
        }
        Check(rtts.Count == 20, $"webrtc phone: 20 echoes in order, RTT median {Median(rtts):F1} ms (phone→laptop {Median(ups):F1}, laptop→phone {Median(downs):F1})");
        var big = new string('y', 60_000);
        PSend(msgDc, JsonSerializer.Serialize(new { t = "echo", n = 99, big }));
        Check(inbox.TryTake(out var be, 10000) && be.GetProperty("big").GetString()?.Length == 60_000, "webrtc phone: 60 KB message round trip");
        for (int i = 0; i < 100; i++) { PSend(inDc, JsonSerializer.Serialize(new { t = "in", sx = 0.5, sy = -0.2, b = 1, seq = i })); await Task.Delay(16); }
        await Task.Delay(1000);
        Check(inAcks >= 90, $"webrtc phone: {inAcks}/100 input packets acknowledged on the unreliable channel");
        Check(sink.Connected.Values.Any(i => i.Kind == "webrtc" && i.RemoteIp is not null), "webrtc phone: server got PhoneLinkInfo(webrtc, ip " + sink.Connected.Values.LastOrDefault(i => i.Kind == "webrtc")?.RemoteIp + ")");
        // The signaling socket going away must not affect the open channel.
        await p.Ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
        await Task.Delay(1500);
        PSend(msgDc, JsonSerializer.Serialize(new { t = "echo", n = 7 }));
        Check(inbox.TryTake(out var after, 5000) && after.GetProperty("n").GetInt32() == 7, "webrtc phone: channel keeps working after its signaling socket closed");
        pc.close();
        await Task.Delay(3000);
        Check(sink.Disconnected.Any(c => c.StartsWith("webrtc:")), "webrtc phone: server saw the disconnect");
    }
}
catch (Exception ex) { Check(false, "webrtc phone: " + ex); }

await host.StopAsync();
Console.WriteLine(failures == 0 ? "ALL PASS" : $"{failures} FAILED");
return failures == 0 ? 0 : 1;

static double Median(List<double> v) { if (v.Count == 0) return double.NaN; var s = v.Order().ToList(); return s[s.Count / 2]; }

sealed class EchoSink(IServiceProvider sp, ILogger<EchoSink> log) : IPhoneLinkSink
{
    public readonly ConcurrentDictionary<string, PhoneLinkInfo> Connected = new();
    public readonly ConcurrentBag<string> Disconnected = new();
    private int _ids;
    private readonly Dictionary<string, string> _byKey = new();
    public readonly ConcurrentBag<string> Replaced = new();
    private IPhoneTransport T(string connId) => sp.GetServices<IPhoneTransport>().First(t => t.Owns(connId));

    public void OnConnected(string connId, PhoneLinkInfo info) { Connected[connId] = info; log.LogInformation("connected {ConnId} {Kind} {Ip}", connId, info.Kind, info.RemoteIp); }
    public void OnDisconnected(string connId) { Disconnected.Add(connId); log.LogInformation("disconnected {ConnId}", connId); }

    public void OnMessage(string connId, JsonElement m)
    {
        var t = m.GetProperty("t").GetString(); log.LogDebug("msg {ConnId} {T}", connId, t);
        var kind = Connected.TryGetValue(connId, out var i) ? i.Kind : "?";
        switch (t)
        {
            case "hello":
                // Like the real server (GameHost): the same playerKey on a new connection replaces the old one.
                var pk = m.TryGetProperty("playerKey", out var pkEl) ? pkEl.GetString() ?? "" : "";
                string? old = null;
                lock (_byKey) { _byKey.TryGetValue(pk, out old); _byKey[pk] = connId; }
                if (old is not null && old != connId) { T(old).Send(old, new { t = "bye", reason = "replaced" }); T(old).Close(old, "replaced"); Replaced.Add(old); }
                T(connId).Send(connId, new { t = "welcome", playerId = Interlocked.Increment(ref _ids), via = kind, info = $"{connId} ip {i?.RemoteIp}" });
                break;
            case "echo":
                using (var doc = JsonDocument.Parse(m.GetRawText()))
                {
                    var dict = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(m.GetRawText())!;
                    dict["via"] = JsonSerializer.SerializeToElement(kind);
                    dict["rx"] = JsonSerializer.SerializeToElement(Stopwatch.GetTimestamp());
                    T(connId).Send(connId, dict);
                }
                break;
            case "in":
                T(connId).SendUnreliable(connId, new { t = "inAck", seq = m.TryGetProperty("seq", out var s) ? s.GetInt32() : -1 });
                break;
        }
    }
}

sealed class PhoneSocket
{
    public required ClientWebSocket Ws;
    private readonly System.Threading.Channels.Channel<JsonElement> _in = System.Threading.Channels.Channel.CreateUnbounded<JsonElement>();
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly TaskCompletionSource _closed = new();

    public static async Task<PhoneSocket> ConnectAsync(string url)
    {
        var ws = new ClientWebSocket();
        await ws.ConnectAsync(new Uri(url), CancellationToken.None);
        var p = new PhoneSocket { Ws = ws };
        _ = p.ReadLoop();
        return p;
    }

    private async Task ReadLoop()
    {
        var buf = new byte[256 * 1024];
        try
        {
            while (true)
            {
                int n = 0;
                ValueWebSocketReceiveResult r;
                do { r = await Ws.ReceiveAsync(buf.AsMemory(n), CancellationToken.None); n += r.Count; } while (!r.EndOfMessage);
                if (r.MessageType == WebSocketMessageType.Close) break;
                _in.Writer.TryWrite(JsonDocument.Parse(buf.AsMemory(0, n)).RootElement.Clone());
            }
        }
        catch { }
        _in.Writer.TryComplete();
        _closed.TrySetResult();
    }

    public async Task SendAsync(object o)
    {
        var b = JsonSerializer.SerializeToUtf8Bytes(o);
        await _sendLock.WaitAsync();
        try { await Ws.SendAsync(b, WebSocketMessageType.Text, true, CancellationToken.None); } finally { _sendLock.Release(); }
    }

    public async Task<JsonElement?> NextAsync(TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        try { return await _in.Reader.ReadAsync(cts.Token); } catch { return null; }
    }

    /// <summary>Next relayed game message (unwraps {"t":"msg","m":…}).</summary>
    public async Task<JsonElement?> NextMsgAsync(TimeSpan timeout)
    {
        var end = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < end)
        {
            var e = await NextAsync(end - DateTime.UtcNow);
            if (e is null) return null;
            if (e.Value.GetProperty("t").GetString() == "msg") return e.Value.GetProperty("m");
        }
        return null;
    }

    public Task WaitClosedAsync(TimeSpan timeout) => Task.WhenAny(_closed.Task, Task.Delay(timeout));
}

