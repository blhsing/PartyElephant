// Headless test driver for the phone page (dev only; not part of the page).
//   dotnet run web/play/_tools/drive.cs -- <scenario.txt> [--out web/play/_review] [--display 47800] [--cdp 9333]
// Starts Edge headless (no window), opens phone-sized pages through the DevTools protocol, runs a line-based
// scenario and saves screenshots. Scenario commands (one per line, # = comment):
//   page NAME URL [W H]     open a page (mobile + touch emulation), make it current
//   use NAME                switch the current page
//   eval JS                 run JS (await), print the result
//   waitfor JS              poll until JS is truthy (10 s)
//   wait MS
//   click CSS               click the first match (element.click())
//   type CSS TEXT           set an input's value and fire `input`
//   drag X1 Y1 X2 Y2 MS     touch down at 1, move to 2, hold MS, release
//   hold X1 Y1 X2 Y2        touch down at 1 and move to 2, keep holding (release with `release`)
//   release
//   shot FILE               screenshot of the current page → <out>/FILE.png
//   host JSON               send a host command to ws://127.0.0.1:<display>/display, print the reply
//   close NAME              close a page
using System.Diagnostics;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

string scenario = args.Length > 0 ? args[0] : throw new ArgumentException("scenario file");
string outDir = Arg("--out") ?? Path.Combine("web", "play", "_review");
int displayPort = int.Parse(Arg("--display") ?? "47800");
int cdpPort = int.Parse(Arg("--cdp") ?? "9333");
Directory.CreateDirectory(outDir);
string? Arg(string name) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }

string edge = new[] { @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe", @"C:\Program Files\Microsoft\Edge\Application\msedge.exe" }.First(File.Exists);
string profile = Path.Combine(Path.GetTempPath(), "pe_phone_edge_" + cdpPort);
var psi = new ProcessStartInfo(edge) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
foreach (var a in new[] { "--headless=new", $"--remote-debugging-port={cdpPort}", $"--user-data-dir={profile}", "--no-first-run", "--no-default-browser-check",
    "--disable-extensions", "--hide-scrollbars", "--mute-audio", "--autoplay-policy=no-user-gesture-required", "--use-fake-ui-for-media-stream", "--use-fake-device-for-media-stream", "about:blank" })
    psi.ArgumentList.Add(a);
var proc = Process.Start(psi)!;
proc.ErrorDataReceived += (_, _) => { }; proc.OutputDataReceived += (_, _) => { };
proc.BeginErrorReadLine(); proc.BeginOutputReadLine();
int exit = 0;
try
{
    using var http = new HttpClient();
    string? wsUrl = null;
    for (int i = 0; i < 60 && wsUrl is null; i++)
    {
        try { wsUrl = JsonNode.Parse(await http.GetStringAsync($"http://127.0.0.1:{cdpPort}/json/version"))!["webSocketDebuggerUrl"]!.GetValue<string>(); }
        catch { await Task.Delay(250); }
    }
    if (wsUrl is null) throw new Exception("Edge DevTools endpoint did not come up");
    var cdp = new Cdp();
    await cdp.Connect(wsUrl);
    var pages = new Dictionary<string, (string Target, string Session)>();
    string cur = "";
    ClientWebSocket? display = null;
    int hostId = 0;

    async Task<JsonNode?> Eval(string js, bool quiet = false)
    {
        var r = await cdp.Send("Runtime.evaluate", new JsonObject { ["expression"] = js, ["awaitPromise"] = true, ["returnByValue"] = true, ["userGesture"] = true }, pages[cur].Session);
        if (r?["exceptionDetails"] is { } ex) { Console.WriteLine($"  !! JS exception: {ex["exception"]?["description"] ?? ex["text"]}"); exit = 1; return null; }
        var v = r?["result"]?["value"];
        if (!quiet) Console.WriteLine("  = " + (v?.ToJsonString() ?? "undefined"));
        return v;
    }
    async Task Touch(string type, double x, double y)
    {
        var pts = type == "touchEnd" ? new JsonArray() : new JsonArray(new JsonObject { ["x"] = x, ["y"] = y, ["id"] = 1 });
        await cdp.Send("Input.dispatchTouchEvent", new JsonObject { ["type"] = type, ["touchPoints"] = pts }, pages[cur].Session);
    }

    foreach (var raw in File.ReadAllLines(scenario))
    {
        var line = raw.Trim();
        if (line.Length == 0 || line[0] == '#') continue;
        Console.WriteLine("> " + (line.Length > 150 ? line[..150] + "…" : line));
        var sp = line.IndexOf(' ');
        string cmd = sp < 0 ? line : line[..sp], rest = sp < 0 ? "" : line[(sp + 1)..].Trim();
        switch (cmd)
        {
            case "page":
            {
                var p = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                int w = p.Length > 2 ? int.Parse(p[2]) : 390, hgt = p.Length > 3 ? int.Parse(p[3]) : 844;
                var t = await cdp.Send("Target.createTarget", new JsonObject { ["url"] = "about:blank", ["newWindow"] = true }); // own window: every page stays "visible"
                string target = t!["targetId"]!.GetValue<string>();
                var s = await cdp.Send("Target.attachToTarget", new JsonObject { ["targetId"] = target, ["flatten"] = true });
                string session = s!["sessionId"]!.GetValue<string>();
                pages[p[0]] = (target, session); cur = p[0];
                await cdp.Send("Page.enable", null, session);
                await cdp.Send("Runtime.enable", null, session);
                await cdp.Send("Emulation.setDeviceMetricsOverride", new JsonObject { ["width"] = w, ["height"] = hgt, ["deviceScaleFactor"] = 2, ["mobile"] = true }, session);
                await cdp.Send("Emulation.setTouchEmulationEnabled", new JsonObject { ["enabled"] = true, ["maxTouchPoints"] = 5 }, session);
                await cdp.Send("Emulation.setFocusEmulationEnabled", new JsonObject { ["enabled"] = true }, session);
                cdp.Label(session, p[0]);
                await cdp.Send("Page.navigate", new JsonObject { ["url"] = p[1] }, session);
                await Task.Delay(900);
                break;
            }
            case "use": cur = rest; break;
            case "close":
                if (pages.Remove(rest, out var gone)) await cdp.Send("Target.closeTarget", new JsonObject { ["targetId"] = gone.Target });
                break;
            case "eval": await Eval(rest); break;
            case "waitfor": case "waitlong":
            {
                bool ok = false;
                for (int i = 0; i < (cmd == "waitlong" ? 1200 : 50) && !ok; i++)
                {
                    var v = await Eval($"!!({rest})", true);
                    ok = v is not null && v.GetValueKind() == JsonValueKind.True;
                    if (!ok) await Task.Delay(200);
                }
                if (!ok) { Console.WriteLine("  !! waitfor timed out"); exit = 1; }
                break;
            }
            case "wait": await Task.Delay(int.Parse(rest)); break;
            case "click":
                await Eval($"(()=>{{const e=document.querySelector({JsonValue.Create(rest)!.ToJsonString()});if(!e)return 'NOT FOUND';(e.querySelector('input.hx')||e).click();return 'ok'}})()");
                break;
            case "type":
            {
                var i = rest.IndexOf(' ');
                string sel = rest[..i], text = rest[(i + 1)..];
                await Eval($"(()=>{{const e=document.querySelector({JsonValue.Create(sel)!.ToJsonString()});if(!e)return 'NOT FOUND';e.focus();e.value={JsonValue.Create(text)!.ToJsonString()};e.dispatchEvent(new Event('input',{{bubbles:true}}));return 'ok'}})()");
                break;
            }
            case "drag": case "hold":
            {
                var p = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(double.Parse).ToArray();
                await Touch("touchStart", p[0], p[1]);
                for (int i = 1; i <= 6; i++) { await Touch("touchMove", p[0] + (p[2] - p[0]) * i / 6, p[1] + (p[3] - p[1]) * i / 6); await Task.Delay(16); }
                if (cmd == "drag") { await Task.Delay(p.Length > 4 ? (int)p[4] : 100); await Touch("touchEnd", 0, 0); }
                break;
            }
            case "release": await Touch("touchEnd", 0, 0); break;
            case "shot":
            {
                var r = await cdp.Send("Page.captureScreenshot", new JsonObject { ["format"] = "png" }, pages[cur].Session);
                var file = Path.Combine(outDir, rest + ".png");
                File.WriteAllBytes(file, Convert.FromBase64String(r!["data"]!.GetValue<string>()));
                Console.WriteLine("  saved " + file);
                break;
            }
            case "frame": // print (part of) the next minigame frame the display gets; arg = substring that must appear
            {
                if (display is null || display.State != WebSocketState.Open)
                {
                    display = new ClientWebSocket();
                    await display.ConnectAsync(new Uri($"ws://127.0.0.1:{displayPort}/display"), CancellationToken.None);
                }
                var fbuf = new byte[1 << 20];
                var stop = DateTime.UtcNow.AddSeconds(4);
                string? found = null;
                // drain what queued up while we were not reading, then take a fresh frame
                var fresh = DateTime.UtcNow.AddMilliseconds(250);
                while (DateTime.UtcNow < stop)
                {
                    using var ms = new MemoryStream();
                    WebSocketReceiveResult rr;
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(4));
                    try { do { rr = await display.ReceiveAsync(fbuf, cts.Token); ms.Write(fbuf, 0, rr.Count); } while (!rr.EndOfMessage); }
                    catch (OperationCanceledException) { break; }
                    if (DateTime.UtcNow < fresh) continue;
                    var m = JsonNode.Parse(ms.ToArray());
                    if (m?["t"]?.GetValue<string>() != "frame") continue;
                    found = m["data"]!.ToJsonString();
                    break;
                }
                if (found is null) { Console.WriteLine("  !! no frame"); exit = 1; break; }
                if (rest.Length > 0)
                {
                    // rest = "<playerId> <field>=<value>": check one player's entry in the frame's per-player list
                    var a = rest.Split(' ', 2);
                    var node = JsonNode.Parse(found)!;
                    var list = (node["pl"] ?? node["b"] ?? node["g"] ?? node["pn"])!.AsArray();
                    var me = list.First(x => x!["id"]!.GetValue<int>() == int.Parse(a[0]))!;
                    var kv = a[1].Split('=');
                    string actual = me[kv[0]]!.ToJsonString();
                    bool ok = actual == kv[1];
                    Console.WriteLine($"  player {a[0]}: {me.ToJsonString()}  → {kv[0]}={actual} {(ok ? "OK" : "!! EXPECTED " + kv[1])}");
                    if (!ok) exit = 1;
                }
                else Console.WriteLine("  " + (found.Length > 400 ? found[..400] : found));
                break;
            }
            case "host":
            {
                if (display is null || display.State != WebSocketState.Open)
                {
                    display = new ClientWebSocket();
                    await display.ConnectAsync(new Uri($"ws://127.0.0.1:{displayPort}/display"), CancellationToken.None);
                }
                var msg = JsonNode.Parse(rest)!.AsObject();
                msg["t"] = "host"; msg["id"] = ++hostId;
                await display.SendAsync(Encoding.UTF8.GetBytes(msg.ToJsonString()), WebSocketMessageType.Text, true, CancellationToken.None);
                var buf = new byte[1 << 20];
                var until = DateTime.UtcNow.AddSeconds(5);
                while (DateTime.UtcNow < until)
                {
                    using var ms = new MemoryStream();
                    WebSocketReceiveResult rr;
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    try { do { rr = await display.ReceiveAsync(buf, cts.Token); ms.Write(buf, 0, rr.Count); } while (!rr.EndOfMessage); }
                    catch (OperationCanceledException) { break; }
                    var m = JsonNode.Parse(ms.ToArray());
                    if (m?["t"]?.GetValue<string>() == "reply" && m["id"]?.GetValue<int>() == hostId)
                    {
                        var txt = m.ToJsonString();
                        Console.WriteLine("  reply " + (txt.Length > 300 ? txt[..300] + "…" : txt));
                        break;
                    }
                }
                break;
            }
            default: Console.WriteLine("  !! unknown command"); exit = 1; break;
        }
    }
    foreach (var e in cdp.Errors) Console.WriteLine("PAGE ERROR " + e);
    if (cdp.Errors.Count > 0) exit = 1;
    try { await cdp.Send("Browser.close", null); } catch { }
}
finally
{
    try { if (!proc.WaitForExit(3000)) proc.Kill(true); } catch { }
}
return exit;

sealed class Cdp
{
    private readonly ClientWebSocket _ws = new();
    private readonly Dictionary<int, TaskCompletionSource<JsonNode?>> _pending = new();
    private readonly Dictionary<string, string> _labels = new();
    private int _id;
    public List<string> Errors { get; } = new();
    public void Label(string session, string name) => _labels[session] = name;

    public async Task Connect(string url)
    {
        _ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
        await _ws.ConnectAsync(new Uri(url), CancellationToken.None);
        _ = Task.Run(Pump);
    }
    public async Task<JsonNode?> Send(string method, JsonObject? p, string? session = null)
    {
        int id; TaskCompletionSource<JsonNode?> tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_pending) { id = ++_id; _pending[id] = tcs; }
        var msg = new JsonObject { ["id"] = id, ["method"] = method, ["params"] = p ?? new JsonObject() };
        if (session is not null) msg["sessionId"] = session;
        await _ws.SendAsync(Encoding.UTF8.GetBytes(msg.ToJsonString()), WebSocketMessageType.Text, true, CancellationToken.None);
        var done = await Task.WhenAny(tcs.Task, Task.Delay(20000));
        if (done != tcs.Task) throw new TimeoutException(method);
        return await tcs.Task;
    }
    private async Task Pump()
    {
        var buf = new byte[1 << 16];
        try
        {
            while (_ws.State == WebSocketState.Open)
            {
                using var ms = new MemoryStream();
                WebSocketReceiveResult r;
                do { r = await _ws.ReceiveAsync(buf, CancellationToken.None); ms.Write(buf, 0, r.Count); } while (!r.EndOfMessage);
                var m = JsonNode.Parse(ms.ToArray());
                if (m is null) continue;
                if (m["id"] is { } idNode)
                {
                    TaskCompletionSource<JsonNode?>? tcs;
                    lock (_pending) { _pending.Remove(idNode.GetValue<int>(), out tcs); }
                    if (m["error"] is { } err) tcs?.TrySetException(new Exception(err.ToJsonString())); else tcs?.TrySetResult(m["result"]);
                    continue;
                }
                string method = m["method"]?.GetValue<string>() ?? "";
                string who = m["sessionId"]?.GetValue<string>() is { } s && _labels.TryGetValue(s, out var n) ? n : "?";
                if (method == "Runtime.exceptionThrown")
                    lock (Errors) Errors.Add($"[{who}] {m["params"]?["exceptionDetails"]?["exception"]?["description"] ?? m["params"]?["exceptionDetails"]?["text"]}");
                else if (method == "Runtime.consoleAPICalled" && m["params"]?["type"]?.GetValue<string>() is "error" or "warning")
                {
                    var parts = m["params"]?["args"]?.AsArray().Select(a => a?["description"]?.ToString() ?? a?["value"]?.ToString() ?? "").ToArray() ?? [];
                    lock (Errors) Errors.Add($"[{who}] console.{m["params"]?["type"]}: {string.Join(" ", parts)}");
                }
            }
        }
        catch { }
    }
}
