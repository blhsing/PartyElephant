using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using PartyElephant.Core;
using PartyElephant.Server.Contracts;
using PartyElephant.Server.Game;
using PartyElephant.Server.Hosting;
using PartyElephant.Server.Persistence;
using SkiaSharp;

namespace PartyElephant.Tests;

public sealed class ServerFakeTransport : IPhoneTransport
{
    public readonly ConcurrentQueue<(string Conn, JsonElement Msg)> Sent = new();
    public readonly ConcurrentQueue<(string Conn, string Reason)> Closed = new();
    public string Kind => "fake";
    public bool Owns(string connId) => connId.StartsWith("fake:", StringComparison.Ordinal);
    public void Send(string connId, object message) =>
        Sent.Enqueue((connId, message is JsonElement e ? e.Clone() : JsonSerializer.SerializeToElement(message, CoreJson.Options)));
    public void Close(string connId, string reason) => Closed.Enqueue((connId, reason));

    public List<JsonElement> To(string conn, string t) =>
        Sent.Where(x => x.Conn == conn && x.Msg.GetProperty("t").GetString() == t).Select(x => x.Msg).ToList();
}

public sealed class ServerFakeDisplay : IDisplayClient
{
    public readonly ConcurrentQueue<JsonElement> Received = new();
    public string Id => "test-display";
    public bool Closed;
    public void Close(string reason) => Closed = true;
    public void Send(string json) => Received.Enqueue(JsonDocument.Parse(json).RootElement.Clone());
    public List<JsonElement> Of(string t) => Received.Where(m => m.GetProperty("t").GetString() == t).ToList();
    public JsonElement Reply(string cmd) => Of("reply").Last(m => m.GetProperty("cmd").GetString() == cmd);
}

public sealed class ServerHostTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pe_server_tests", Guid.NewGuid().ToString("N"));
    private readonly ServerFakeTransport _t = new();
    private readonly ServerFakeDisplay _d = new();
    private readonly GameHost _host;
    private readonly DataStore _data;

    public ServerHostTests()
    {
        _data = new DataStore(_dir);
        var opt = new ServerOptions { DataDir = _dir, NoNetwork = true, Fresh = true };
        _data.SaveSettings(CoreKit.Settings(1));
        _host = new GameHost(opt, _data, new PhotoStore(_data), NullLogger.Instance, () => [_t], new NullNetworkControl(),
            CoreKit.Options(durationTicks: 60));
        _host.AddDisplay(_d);
        _host.Step(0);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private static JsonElement J(object o) => JsonSerializer.SerializeToElement(o, CoreJson.Options);

    private string Phone(string name, string avatar, bool vibration = true)
    {
        var conn = "fake:" + name;
        _host.OnConnected(conn, new PhoneLinkInfo("fake", "192.168.137.20", "test"));
        _host.OnMessage(conn, J(new { t = "hello", playerKey = "k-" + name, name, avatarId = avatar, lang = "en", client = "browser", ua = "x", vibration }));
        _host.Step(0);
        return conn;
    }

    private void Host(object cmd)
    {
        _host.OnDisplayMessage(_d, JsonSerializer.Serialize(cmd));
        _host.Step(0);
    }

    private int PlayerId(string conn) => _t.To(conn, "welcome").Last().GetProperty("playerId").GetInt32();

    private void StepUntil(Func<bool> cond, int maxMs = 10_000)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (!cond())
        {
            Assert.True(sw.ElapsedMilliseconds < maxMs, "timed out");
            _host.Step(1);
            Thread.Sleep(1);
        }
    }

    [Fact]
    public void Hello_gets_welcome_and_state_and_clashing_name_is_rejected()
    {
        var a = Phone("Ann", "cat");
        var w = _t.To(a, "welcome").Single();
        Assert.True(w.GetProperty("registered").GetBoolean());
        Assert.Equal("Ann", w.GetProperty("you").GetProperty("name").GetString());
        Assert.False(w.GetProperty("you").TryGetProperty("keys", out _));
        Assert.NotEmpty(_t.To(a, "state"));

        var b = "fake:b2";
        _host.OnConnected(b, new PhoneLinkInfo("fake", null, null));
        _host.OnMessage(b, J(new { t = "hello", playerKey = "k-b2", name = "ＡＮＮ", avatarId = "cat", lang = "en" }));
        _host.Step(0);
        var rejects = _t.To(b, "reject").Select(r => r.GetProperty("reason").GetString()).ToList();
        Assert.Contains("nameTaken", rejects);
        Assert.Contains("avatarTaken", rejects);
        Assert.False(_t.To(b, "welcome").Single().GetProperty("registered").GetBoolean());

        // Display sees the roster.
        var view = _d.Of("session").Last().GetProperty("view");
        Assert.Equal(1, view.GetProperty("players").GetArrayLength());
    }

    [Fact]
    public void Full_round_over_phones_with_haptics_and_frames()
    {
        var a = Phone("Ann", "cat");
        var b = Phone("Bob", "dog", vibration: false);
        Host(new { t = "host", cmd = "start", id = 1 });
        Assert.True(_d.Reply("start").GetProperty("ok").GetBoolean());
        Assert.Equal(1, _d.Reply("start").GetProperty("id").GetInt32());

        _host.OnMessage(a, J(new { t = "ready", ready = true }));
        _host.OnMessage(b, J(new { t = "ready", ready = true }));
        _host.Step(1);
        StepUntil(() => _t.To(a, "fb").Any(f => f.TryGetProperty("haptic", out var h) && h.GetString() == "tap"), 2000);
        Assert.DoesNotContain(_t.To(b, "fb"), f => f.TryGetProperty("haptic", out _)); // vibration off

        StepUntil(() => _host.Session.Phase == Phase.Playing);
        _host.OnMessage(a, J(new { t = "in", sx = 0.5, sy = 0, b = 1, tx = 0, ty = 0, f = 0, seq = 1 }));
        StepUntil(() => _host.Session.Phase == Phase.RoundResults);
        Assert.Contains(_t.To(a, "fb"), f => f.TryGetProperty("haptic", out var h) && h.GetString() == "go");
        Assert.Contains(_t.To(a, "fb"), f => f.TryGetProperty("haptic", out var h) && h.GetString() == "bump");
        Assert.Contains(_t.To(a, "fb"), f => f.TryGetProperty("state", out var s) && s.GetString() == "play");
        Assert.NotEmpty(_d.Of("frame"));
        Assert.Contains(_d.Of("event"), e => e.GetProperty("name").GetString() == "roundResults");
        var st = _t.To(a, "state").Last();
        Assert.Equal("roundResults", st.GetProperty("phase").GetString());
        Assert.True(st.TryGetProperty("lastResults", out _));
        // "next round in": whole seconds plus the exact time left, which the phone counts down from (the state is not resent
        // every second in round results; a phone showing phaseEndsIn as it came stood still)
        double secs = st.GetProperty("phaseEndsIn").GetDouble();
        Assert.True(st.TryGetProperty(PhoneStateClock.Field, out var ms), "phaseEndsMs in the round-results state");
        Assert.InRange(ms.GetDouble(), Math.Max(1, (secs - 1) * 1000), secs * 1000);
    }

    [Fact]
    public void Phone_state_clock_stamps_the_exact_time_left_first()
    {
        Assert.Equal("{\"phaseEndsMs\":13950,\"t\":\"state\",\"phaseEndsIn\":14}", PhoneStateClock.Stamp("{\"t\":\"state\",\"phaseEndsIn\":14}", 13.9504));
        Assert.Equal("{\"phaseEndsMs\":0}", PhoneStateClock.Stamp("{}", -0.2));
        Assert.Equal("{\"t\":\"state\"}", PhoneStateClock.Stamp("{\"t\":\"state\"}", null));
        Assert.Equal("{\"t\":\"state\"}", PhoneStateClock.Stamp("{\"t\":\"state\"}", double.NaN));
        using var doc = JsonDocument.Parse(PhoneStateClock.Stamp("{\"t\":\"state\",\"phase\":\"podium\"}", 19.5));
        Assert.Equal(19500, doc.RootElement.GetProperty("phaseEndsMs").GetInt32());
        Assert.Equal("podium", doc.RootElement.GetProperty("phase").GetString());
    }

    [Fact]
    public void Haptics_are_rate_limited_but_not_dropped()
    {
        var a = Phone("Ann", "cat");
        int pid = PlayerId(a);
        for (int i = 0; i < 5; i++) _host.QueueHaptic(pid, "bump", 0.3f);
        _host.Step(0);
        int Count() => _t.To(a, "fb").Count(f => f.TryGetProperty("haptic", out _));
        Assert.True(Count() >= 1);
        StepUntil(() => Count() == 5, 3000);
    }

    [Fact]
    public void Photo_upload_in_white_elephant_creates_gift_and_thumbnail()
    {
        var a = Phone("Ann", "cat");
        var b = Phone("Bob", "dog");
        Host(new { t = "host", cmd = "start" });
        Host(new { t = "host", cmd = "forceStart" });
        StepUntil(() => _host.Session.Phase == Phase.RoundResults);
        Host(new { t = "host", cmd = "next" });
        Host(new { t = "host", cmd = "next" });
        Assert.Equal(Phase.WhiteElephant, _host.Session.Phase);
        int cur = _host.Session.State.WhiteElephant!.Current!.Value;
        var curConn = PlayerId(a) == cur ? a : b;
        var other = curConn == a ? b : a;
        Assert.Contains(_t.To(curConn, "fb"), f => f.TryGetProperty("haptic", out var h) && h.GetString() == "yourTurn");
        Assert.NotEmpty(_t.To(other, "we"));

        _host.OnMessage(curConn, J(new { t = "we", act = "unwrap" }));
        _host.Step(0);
        Assert.NotEmpty(_t.To(other, "photoReq"));

        // Any phone sends the photo: 2000x1000 JPEG in two chunks.
        using var bmp = new SKBitmap(2000, 1000);
        using (var c = new SKCanvas(bmp)) c.Clear(SKColors.OrangeRed);
        var jpeg = SKImage.FromBitmap(bmp).Encode(SKEncodedImageFormat.Jpeg, 80).ToArray();
        var b64 = Convert.ToBase64String(jpeg);
        int half = b64.Length / 2;
        _host.OnMessage(other, J(new { t = "photo", upId = "u1", seq = 0, last = false, data = b64[..half] }));
        _host.OnMessage(other, J(new { t = "photo", upId = "u1", seq = 1, last = true, data = b64[half..] }));
        StepUntil(() => _t.To(other, "photoAck").Count > 0);
        var ack = _t.To(other, "photoAck").Single();
        Assert.True(ack.GetProperty("ok").GetBoolean());
        var giftId = ack.GetProperty("giftId").GetString()!;
        var gift = _host.Session.State.WhiteElephant!.Gifts.Single();
        Assert.Equal(cur, gift.OwnerId);

        var thumb = _host.Photos.Read(giftId, thumb: true)!;
        var full = _host.Photos.Read(giftId, thumb: false)!;
        using (var t = SKBitmap.Decode(thumb)) Assert.Equal(320, t.Width);
        using (var f = SKBitmap.Decode(full)) Assert.Equal(1600, f.Width);

        _host.OnMessage(a, J(new { t = "getPhoto", giftId, size = "thumb" }));
        StepUntil(() => _t.To(a, "photo").Any(p => p.GetProperty("last").GetBoolean()));
        var data = string.Concat(_t.To(a, "photo").OrderBy(p => p.GetProperty("seq").GetInt32()).Select(p => p.GetProperty("data").GetString()));
        Assert.Equal(thumb, Convert.FromBase64String(data));

        // Unwanted photo is refused.
        Host(new { t = "host", cmd = "weCancelTurn" });
    }

    [Fact]
    public void Host_settings_save_load_history_and_kick()
    {
        var a = Phone("Ann", "cat");
        Host(new { t = "host", cmd = "settings", settings = CoreKit.Settings(1) with { MusicVolume = 0.25, WhiteElephant = false } });
        Assert.True(_d.Reply("settings").GetProperty("ok").GetBoolean());
        Assert.Equal(0.25, _data.LoadSettings()!.MusicVolume);

        Host(new { t = "host", cmd = "kick", playerId = PlayerId(a) });
        Assert.False(_d.Reply("kick").GetProperty("ok").GetBoolean()); // not paused

        Host(new { t = "host", cmd = "start" });
        Host(new { t = "host", cmd = "save", name = "my game" });
        Assert.True(File.Exists(Path.Combine(_data.SavesDir, "my game.json")));
        Host(new { t = "host", cmd = "listSaves" });
        Assert.Equal("my game", _d.Reply("listSaves").GetProperty("data")[0].GetProperty("name").GetString());

        Host(new { t = "host", cmd = "forceStart" });
        StepUntil(() => _host.Session.Phase == Phase.RoundResults);
        Host(new { t = "host", cmd = "load", name = "my game" });
        Assert.Equal(Phase.Practice, _host.Session.Phase);   // restored mid-minigame → practice
        Assert.True(_host.Session.Paused);                     // host resumes deliberately
        Assert.True(_host.Session.Player(PlayerId(a))!.Connected); // phone re-identified by key

        Host(new { t = "host", cmd = "resume" });
        Host(new { t = "host", cmd = "forceStart" });
        StepUntil(() => _host.Session.Phase == Phase.RoundResults);
        Host(new { t = "host", cmd = "next" });
        Host(new { t = "host", cmd = "next" });
        Assert.Equal(Phase.Finished, _host.Session.Phase);
        Host(new { t = "host", cmd = "history" });
        var list = _d.Reply("history").GetProperty("data");
        Assert.Equal(1, list.GetArrayLength());
        var gameId = list[0].GetProperty("gameId").GetString();
        Host(new { t = "host", cmd = "historyGet", gameId });
        Assert.Equal("Ann", _d.Reply("historyGet").GetProperty("data").GetProperty("ranking")[0].GetProperty("name").GetString());

        // the player history (plan 4.7 item 4) counted the finished game once, by exact name; the host can clear it
        Host(new { t = "host", cmd = "playerHistory", names = new[] { "Ann", "Nobody" } });
        var ph = _d.Reply("playerHistory").GetProperty("data");
        Assert.Equal(1, ph.GetProperty("players").GetArrayLength());
        Assert.Equal(1, ph.GetProperty("players")[0].GetProperty("gamesPlayed").GetInt32());
        Assert.True(File.Exists(Path.Combine(_data.Root, "playerhistory.json")));
        Host(new { t = "host", cmd = "clearPlayerHistory" });
        Host(new { t = "host", cmd = "playerHistory", names = new[] { "Ann" } });
        Assert.Equal(0, _d.Reply("playerHistory").GetProperty("data").GetProperty("players").GetArrayLength());
        Assert.False(File.Exists(Path.Combine(_data.Root, "playerhistory.json")));

        Host(new { t = "host", cmd = "newGame" });
        Host(new { t = "host", cmd = "pause" });
        Host(new { t = "host", cmd = "kick", playerId = PlayerId(a) });
        Assert.True(_d.Reply("kick").GetProperty("ok").GetBoolean());
        Assert.Contains(_t.To(a, "reject"), r => r.GetProperty("reason").GetString() == "kicked");
        Assert.Contains(_t.Closed, c => c.Conn == a);
    }

    [Fact]
    public void Disconnect_pauses_and_autosave_is_written()
    {
        var a = Phone("Ann", "cat");
        Host(new { t = "host", cmd = "start" });
        _host.OnDisconnected(a);
        _host.Step(1);
        Assert.True(_host.Session.Paused);
        var st = _d.Of("session").Last().GetProperty("view");
        Assert.True(st.GetProperty("paused").GetBoolean());
        Assert.Equal("phoneDisconnected", st.GetProperty("pauseReasons")[0].GetProperty("reason").GetString());
        StepUntil(() => { try { return File.Exists(_data.AutosavePath) && File.ReadAllText(_data.AutosavePath).Contains("\"practice\""); } catch (IOException) { return false; } }); // the file is replaced atomically while we read
    }

    [Fact]
    public void Phone_settings_sheet_pauses_play_for_everyone_and_skip_wait_is_refused_early()
    {
        var a = Phone("Ann", "cat");
        var b = Phone("Bob", "dog");
        Host(new { t = "host", cmd = "start" });
        Host(new { t = "host", cmd = "forceStart" });
        StepUntil(() => _host.Session.Phase == Phase.Countdown);
        _host.OnMessage(a, J(new { t = "settings", open = true }));
        _host.Step(1);
        Assert.True(_host.Session.Paused);
        var view = _d.Of("session").Last().GetProperty("view");
        var reason = view.GetProperty("pauseReasons")[0];
        Assert.Equal("phoneSettings", reason.GetProperty("reason").GetString());
        Assert.Equal(PlayerId(a), reason.GetProperty("playerId").GetInt32());
        Assert.Equal(60, reason.GetProperty("secondsLeft").GetInt32());
        var st = _t.To(b, "state").Last();                // the other phone shows the same waiting notice
        Assert.Equal("phoneSettings", st.GetProperty("pauseReasons")[0].GetProperty("reason").GetString());

        _host.OnMessage(b, J(new { t = "skipWait" }));
        _host.Step(0);
        Assert.Contains(_t.To(b, "toast"), x => x.GetProperty("key").GetString() == "settings.skipNotYet");
        Assert.True(_host.Session.Paused);

        _host.OnMessage(a, J(new { t = "settings", open = false }));
        _host.Step(1);
        Assert.False(_host.Session.Paused);
        StepUntil(() => _host.Session.Phase == Phase.Playing);
    }

    [Fact]
    public void Options_parse()
    {
        var o = ServerOptions.Parse(["--dev", "--bots", "12", "--no-network", "--data", _dir]);
        Assert.True(o.Dev);
        Assert.Equal(12, o.Bots);
        Assert.True(o.NoNetwork);
        Assert.Equal(Path.GetFullPath(_dir), o.DataDir);
    }
}

public sealed class ServerFakeCaptive : PartyElephant.Server.Portal.ICaptiveClients
{
    public readonly HashSet<string> Joined = [];
    public readonly HashSet<string> Popup = [];
    public string? RoomCode { get; set; }
    public void MarkJoined(string ip, bool popup = false)
    {
        Joined.Add(ip);
        if (popup) Popup.Add(ip); else Popup.Remove(ip);
    }
    public void MarkLeft(string ip) { Joined.Remove(ip); Popup.Remove(ip); }
    public bool MarkJoinedByToken(string token) => false;
    public bool IsJoined(string ip) => Joined.Contains(ip);
    public bool IsJoinedInPopup(string ip) => Popup.Contains(ip);
    public void Clear() { Joined.Clear(); Popup.Clear(); }
    public IReadOnlyCollection<string> JoinedIps => Joined;
    public string? Problem => "net.problem.portalPort";
}

public sealed class ServerPortalTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pe_server_tests", Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void Direct_hotspot_phones_are_marked_joined_relay_and_provider_are_not()
    {
        var data = new DataStore(_dir);
        var t = new ServerFakeTransport();
        var d = new ServerFakeDisplay();
        var captive = new ServerFakeCaptive();
        var host = new GameHost(new ServerOptions { DataDir = _dir, NoNetwork = true, Fresh = true }, data, new PhotoStore(data),
            NullLogger.Instance, () => [t], new NullNetworkControl(), CoreKit.Options()) { Captive = captive };
        JsonElement J(object o) => JsonSerializer.SerializeToElement(o, CoreJson.Options);
        void Connect(string conn, string kind, string ip, string name)
        {
            host.OnConnected(conn, new PhoneLinkInfo(kind, ip, null));
            host.OnMessage(conn, J(new { t = "hello", playerKey = "k" + name, name, avatarId = "av" + name, lang = "en" }));
        }
        Connect("fake:1", "webrtc", "192.168.137.5", "A");
        Connect("fake:2", "relay", "20.1.2.3", "B");
        Connect("fake:3", "webrtc", "10.0.0.7", "C");
        host.AddDisplay(d);
        host.Step(0);
        Assert.Equal(["192.168.137.5"], captive.Joined);
        Assert.Equal("net.problem.portalPort", d.Of("net").Last().GetProperty("portalProblem").GetString());

        // The provider phone hands over its hotspot: it is no longer "joined".
        host.OnMessage("fake:1", J(new { t = "uplink", ssid = "phone", password = "12345678" }));
        host.Step(0);
        Assert.Empty(captive.Joined);
        Assert.True(host.Session.Players.Single(p => p.Name == "A").IsProvider);
        host.OnMessage("fake:1", J(new { t = "hello", playerKey = "kA" }));
        host.Step(0);
        Assert.Empty(captive.Joined);
    }

    [Fact]
    public void Popup_phones_stay_captive_until_a_real_browser_joins_and_closed_phones_are_forgotten()
    {
        var data = new DataStore(_dir);
        var t = new ServerFakeTransport();
        var captive = new ServerFakeCaptive();
        var host = new GameHost(new ServerOptions { DataDir = _dir, NoNetwork = true, Fresh = true }, data, new PhotoStore(data),
            NullLogger.Instance, () => [t], new NullNetworkControl(), CoreKit.Options()) { Captive = captive };
        JsonElement J(object o) => JsonSerializer.SerializeToElement(o, CoreJson.Options);
        void Hello(string conn, string ip, string client, string key)
        {
            host.OnConnected(conn, new PhoneLinkInfo("webrtc", ip, null));
            host.OnMessage(conn, J(new { t = "hello", playerKey = key, name = key, avatarId = "av" + key, lang = "en", client }));
        }
        const string ip = "192.168.137.20";

        // Android sign-in popup: joined, but kept captive (an "online" probe answer would close the popup).
        Hello("fake:p", ip, "portal", "kP");
        host.Step(0);
        Assert.True(captive.IsJoined(ip));
        Assert.True(captive.IsJoinedInPopup(ip));

        // Same phone also plays in its real browser: now the network may be validated.
        Hello("fake:b", ip, "browser", "kB");
        host.Step(0);
        Assert.True(captive.IsJoined(ip));
        Assert.False(captive.IsJoinedInPopup(ip));

        // Browser gone, popup still there: captive again.
        host.OnDisconnected("fake:b");
        host.Step(0);
        Assert.True(captive.IsJoinedInPopup(ip));

        // Last connection gone (popup dismissed / phone left): forgotten, so the next probe reopens the popup.
        host.OnDisconnected("fake:p");
        host.Step(0);
        Assert.False(captive.IsJoined(ip));
    }
}

public sealed class ServerCaptivePortalHandlerTests
{
    private const string Phone = "192.168.137.42";

    private static (PartyElephant.Server.Portal.CaptivePortalHandler H, PartyElephant.Server.Portal.CaptiveClients C) Make(bool keep = true)
    {
        var clients = new PartyElephant.Server.Portal.CaptiveClients { RoomCode = "ABC234" };
        var o = Microsoft.Extensions.Options.Options.Create(new PartyElephant.Server.Portal.CaptivePortalOptions { KeepPopupPhonesCaptive = keep });
        return (new PartyElephant.Server.Portal.CaptivePortalHandler(o, clients,
            NullLogger<PartyElephant.Server.Portal.CaptivePortalHandler>.Instance), clients);
    }

    private static async Task<(int Status, string? Location, string Body)> Probe(
        PartyElephant.Server.Portal.CaptivePortalHandler h, string host, string path)
    {
        var ctx = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        ctx.Connection.RemoteIpAddress = System.Net.IPAddress.Parse(Phone);
        ctx.Connection.LocalIpAddress = System.Net.IPAddress.Parse("192.168.137.1");
        ctx.Request.Host = new Microsoft.AspNetCore.Http.HostString(host);
        ctx.Request.Path = path;
        var body = new MemoryStream();
        ctx.Response.Body = body;
        await h.HandleAsync(ctx);
        return (ctx.Response.StatusCode, ctx.Response.Headers.Location.ToString() is { Length: > 0 } l ? l : null,
            System.Text.Encoding.UTF8.GetString(body.ToArray()));
    }

    private const string Android = "connectivitycheck.gstatic.com";
    private const string Apple = "captive.apple.com";

    [Fact]
    public async Task Not_joined_phones_are_redirected_to_the_game()
    {
        var (h, _) = Make();
        var r = await Probe(h, Android, "/generate_204");
        Assert.Equal(302, r.Status);
        Assert.Equal("https://test-officialwebsite.azurewebsites.net/PartyElephant/?room=ABC234", r.Location);
        Assert.Equal(302, (await Probe(h, Apple, "/hotspot-detect.html")).Status);
    }

    [Theory]
    [InlineData(Android, "/generate_204")]
    [InlineData("connectivitycheck.android.com", "/generate_204")]
    [InlineData("connect.rom.miui.com", "/generate_204")]
    [InlineData("captive.samsung.com", "/whatever")]
    public async Task Popup_controller_keeps_android_style_probes_captive_for_the_whole_party(string host, string path)
    {
        var (h, c) = Make();
        c.MarkJoined(Phone, popup: true);
        for (int i = 0; i < 3; i++) // every re-probe (each popup page load, NetworkMonitor re-checks) stays captive
            Assert.Equal(302, (await Probe(h, host, path)).Status);
    }

    [Fact]
    public async Task Popup_controller_on_apple_stays_captive_so_the_sheet_keeps_showing_the_game()
    {
        var (h, c) = Make();
        c.MarkJoined(Phone, popup: true);
        for (int i = 0; i < 3; i++)
        {
            var r = await Probe(h, Apple, "/hotspot-detect.html");
            Assert.Equal(302, r.Status);
            Assert.DoesNotContain("Success", r.Body);
        }
        // once only the real browser is connected, Apple gets Success again
        c.MarkJoined(Phone, popup: false);
        var ok = await Probe(h, Apple, "/hotspot-detect.html");
        Assert.Equal(200, ok.Status);
        Assert.Contains("Success", ok.Body);
    }

    [Fact]
    public async Task Browser_controller_gets_the_online_answer()
    {
        var (h, c) = Make();
        c.MarkJoined(Phone, popup: false);
        Assert.Equal(204, (await Probe(h, Android, "/generate_204")).Status);
        Assert.Equal(200, (await Probe(h, Apple, "/hotspot-detect.html")).Status);
        // a page request typed by hand still goes to the game
        Assert.Equal(302, (await Probe(h, "192.168.137.1", "/")).Status);
    }

    [Fact]
    public async Task Old_behaviour_is_available_as_an_option_and_a_left_phone_is_redirected_again()
    {
        var (h, c) = Make(keep: false);
        c.MarkJoined(Phone, popup: true);
        Assert.Equal(204, (await Probe(h, Android, "/generate_204")).Status);
        c.MarkLeft(Phone);
        Assert.Equal(302, (await Probe(h, Android, "/generate_204")).Status);
    }
}

public sealed class ServerJumpInTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pe_server_tests", Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void Jump_requests_first_wins_with_haptic_and_replies()
    {
        var data = new DataStore(_dir);
        data.SaveSettings(CoreKit.Settings(1) with { JumpInSeconds = 5 });
        var t = new ServerFakeTransport();
        var host = new GameHost(new ServerOptions { DataDir = _dir, NoNetwork = true, Fresh = true }, data, new PhotoStore(data),
            NullLogger.Instance, () => [t], new NullNetworkControl(),
            CoreKit.Options(durationTicks: 30, onCreate: g => g.FixedPlace = id => id));
        JsonElement J(object o) => JsonSerializer.SerializeToElement(o, CoreJson.Options);
        string[] conns = ["fake:a", "fake:b", "fake:c"];
        foreach (var c in conns)
        {
            host.OnConnected(c, new PhoneLinkInfo("fake", null, null));
            host.OnMessage(c, J(new { t = "hello", playerKey = c, name = c, avatarId = c, lang = "en" }));
        }
        host.Step(0);
        host.Session.Start();
        host.Session.ForceStart();
        for (int i = 0; i < 2000 && host.Session.Phase != Phase.RoundResults; i++) host.Step(1);
        host.Session.Next();
        host.Session.Next();
        host.Step(0);
        Assert.Equal(WeTurnState.JumpWindow, host.Session.State.WhiteElephant!.Turn); // fake:c (worst) is next
        for (int i = 0; i < 10; i++) host.Step(1);
        Assert.Contains(t.To("fake:a", "fb"), f => f.TryGetProperty("haptic", out var h) && h.GetString() == "yourChance");
        Assert.Contains(t.To("fake:b", "fb"), f => f.TryGetProperty("haptic", out var h) && h.GetString() == "yourChance");
        Assert.DoesNotContain(t.To("fake:c", "fb"), f => f.TryGetProperty("haptic", out var h) && h.GetString() == "yourChance");

        host.OnMessage("fake:b", J(new { t = "we", act = "jump" }));
        host.OnMessage("fake:a", J(new { t = "we", act = "jump" }));
        host.Step(0);
        Assert.True(t.To("fake:b", "weJump").Single().GetProperty("ok").GetBoolean());
        Assert.Equal("taken", t.To("fake:a", "weJump").Single().GetProperty("reason").GetString());
        Assert.Equal(host.Session.State.WhiteElephant.Current, host.Session.Players.Single(p => p.Name == "fake:b").Id);
    }
}

public sealed class ServerLinkSwitchTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pe_server_tests", Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private GameHost NewHost(ServerFakeTransport t)
    {
        var data = new DataStore(_dir);
        data.SaveSettings(CoreKit.Settings(2));
        return new GameHost(new ServerOptions { DataDir = _dir, NoNetwork = true, Fresh = true }, data, new PhotoStore(data),
            NullLogger.Instance, () => [t], new NullNetworkControl(), CoreKit.Options(durationTicks: 100_000));
    }

    private static JsonElement J(object o) => JsonSerializer.SerializeToElement(o, CoreJson.Options);

    [Fact]
    public void Relay_to_direct_switch_ignores_the_stale_disconnect()
    {
        var t = new ServerFakeTransport();
        var host = NewHost(t);
        host.OnConnected("fake:relay1", new PhoneLinkInfo("relay", null, null));
        host.OnMessage("fake:relay1", J(new { t = "hello", playerKey = "k1", name = "Ann", avatarId = "cat", lang = "en" }));
        host.Step(0);
        host.Session.Start();
        host.Step(1);
        Assert.False(host.Session.Paused);

        // The direct channel's hello arrives ~5 ms before the relay's disconnect.
        host.OnConnected("fake:rtc1", new PhoneLinkInfo("webrtc", "192.168.137.9", null));
        host.OnMessage("fake:rtc1", J(new { t = "hello", playerKey = "k1", lang = "en" }));
        host.OnDisconnected("fake:relay1");
        host.Step(1);

        var ann = host.Session.Players.Single();
        Assert.True(ann.Connected);
        Assert.False(host.Session.Paused);
        Assert.DoesNotContain(host.Session.DrainEvents(), e => e.Name is "playerDisconnected" or "paused");
        Assert.Contains(t.To("fake:relay1", "bye"), b => b.GetProperty("reason").GetString() == "replaced");
        // Traffic now goes to the direct connection and its input is used.
        host.OnMessage("fake:rtc1", J(new { t = "ready", ready = true }));
        host.Step(1);
        Assert.True(ann.Ready || host.Session.Phase != Phase.Practice);
        Assert.NotEmpty(t.To("fake:rtc1", "welcome"));

        // A real drop of the current connection still pauses.
        host.OnDisconnected("fake:rtc1");
        host.Step(1);
        Assert.False(ann.Connected);
        Assert.True(host.Session.Paused);
    }

    [Fact]
    public void Sink_is_safe_to_call_from_many_threads()
    {
        var t = new ServerFakeTransport();
        var host = NewHost(t);
        Parallel.For(0, 24, i =>
        {
            var c = $"fake:{i}";
            host.OnConnected(c, new PhoneLinkInfo("relay", null, null));
            host.OnMessage(c, J(new { t = "hello", playerKey = "k" + i, name = "P" + i, avatarId = "a" + i, lang = "en" }));
            for (int s = 0; s < 50; s++) host.OnMessage(c, J(new { t = "in", sx = 0.1, sy = 0, b = 0, tx = 0, ty = 0, f = 0, seq = s }));
            if (i % 2 == 0) host.OnDisconnected(c);
        });
        host.Step(1);
        Assert.Equal(24, host.Session.Players.Count);
        Assert.Equal(12, host.Session.Players.Count(p => p.Connected));
    }
}

public sealed class ServerShutdownAndDevTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pe_server_tests", Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private GameHost NewHost(ServerFakeTransport t, bool dev)
    {
        var data = new DataStore(_dir);
        data.SaveSettings(CoreKit.Settings(1));
        return new GameHost(new ServerOptions { DataDir = _dir, NoNetwork = true, Fresh = true, Dev = dev }, data, new PhotoStore(data),
            NullLogger.Instance, () => [t], new NullNetworkControl(), CoreKit.Options(durationTicks: 30, onCreate: g => g.FixedPlace = id => id));
    }

    [Fact]
    public void Shutdown_closes_every_socket_and_refuses_new_ones()
    {
        var t = new ServerFakeTransport();
        var host = NewHost(t, dev: false);
        var d = new ServerFakeDisplay();
        host.AddDisplay(d);
        host.OnConnected("fake:1", new PhoneLinkInfo("relay", null, null));
        host.OnConnected("fake:2", new PhoneLinkInfo("webrtc", null, null));
        host.OnDisconnected("fake:2");
        host.Step(0);
        host.CloseAllConnections("shutdown");
        Assert.True(d.Closed);
        Assert.Equal(["fake:1"], t.Closed.Select(c => c.Conn));
        host.OnConnected("fake:3", new PhoneLinkInfo("relay", null, null));
        var d2 = new ServerFakeDisplay();
        host.AddDisplay(d2);
        Assert.Contains(t.Closed, c => c.Conn == "fake:3");
        Assert.True(d2.Closed);
    }

    [Fact]
    public void DevWe_plays_turns_for_phoneless_players_with_stub_photos_only_in_dev()
    {
        foreach (var dev in new[] { false, true })
        {
            var host = NewHost(new ServerFakeTransport(), dev);
            var d = new ServerFakeDisplay();
            host.AddDisplay(d);
            // Bots never take part in the white elephant; devWe acts for humans without a phone (autoplay).
            host.Session.Hello("kA", "Ann", "cat");
            host.Session.Hello("kB", "Bob", "dog");
            host.Session.Start();
            host.Session.ForceStart();
            for (int i = 0; i < 3000 && host.Session.Phase != Phase.RoundResults; i++) host.Step(1);
            host.Session.Next();
            host.Session.Next();
            int cur = host.Session.State.WhiteElephant!.Current!.Value;
            host.OnDisplayMessage(d, JsonSerializer.Serialize(new { t = "host", cmd = "devWe", playerId = cur, act = "unwrap" }));
            host.Step(0);
            var reply = d.Reply("devWe");
            if (!dev)
            {
                Assert.Equal("devOnly", reply.GetProperty("error").GetString());
                continue;
            }
            Assert.True(reply.GetProperty("ok").GetBoolean());
            Assert.Empty(host.Session.State.WhiteElephant.Gifts); // a human unwrap waits for a photo…
            host.OnDisplayMessage(d, JsonSerializer.Serialize(new { t = "host", cmd = "devWe", playerId = cur, act = "photo" }));
            host.Step(0);                                         // …which devWe can stub
            var gift = host.Session.State.WhiteElephant.Gifts.Single();
            Assert.Equal(cur, gift.OwnerId);
            Assert.NotNull(host.Photos.Read(gift.Id, thumb: true));
            int next = host.Session.State.WhiteElephant.Current!.Value;
            host.OnDisplayMessage(d, JsonSerializer.Serialize(new { t = "host", cmd = "devWe", playerId = next, act = "steal", giftId = gift.Id }));
            host.Step(0);
            Assert.True(d.Reply("devWe").GetProperty("ok").GetBoolean());
            Assert.Equal(next, gift.OwnerId);
        }
    }
}

public sealed class ServerRestartTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pe_server_tests", Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void Restart_with_a_lobby_autosave_starts_an_empty_lobby_and_phones_rejoin()
    {
        var data = new DataStore(_dir);
        var lobby = CoreKit.NewSession();
        lobby.Join("Ann", "cat");
        data.WriteAutosave(lobby.ToJson());
        var t = new ServerFakeTransport();
        var host = new GameHost(new ServerOptions { DataDir = _dir, NoNetwork = true }, data, new PhotoStore(data),
            NullLogger.Instance, () => [t], new NullNetworkControl(), CoreKit.Options());
        Assert.Equal(Phase.Lobby, host.Session.Phase);
        Assert.Empty(host.Session.Players);
        host.OnConnected("fake:1", new PhoneLinkInfo("relay", null, null));
        host.OnMessage("fake:1", JsonSerializer.SerializeToElement(new { t = "hello", playerKey = "key-Ann", name = "Ann", avatarId = "cat", lang = "en" }));
        host.Step(1);
        Assert.True(host.Session.Players.Single().Registered);
        Assert.True(host.Session.Start());
        host.Step(1);
        Assert.False(host.Session.Paused);
    }
}

public sealed class ServerFinalFrameTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pe_server_tests", Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void Final_frame_is_sent_before_the_round_results_session_update()
    {
        var data = new DataStore(_dir);
        data.SaveSettings(CoreKit.Settings(2));
        var host = new GameHost(new ServerOptions { DataDir = _dir, NoNetwork = true, Fresh = true }, data, new PhotoStore(data),
            NullLogger.Instance, () => [], new NullNetworkControl(), CoreKit.Options(durationTicks: 90));
        var d = new ServerFakeDisplay();
        host.AddDisplay(d);
        host.Session.AddBot();
        host.Session.Start();
        host.Session.ForceStart();
        for (int i = 0; i < 1000 && host.Session.Phase != Phase.RoundResults; i++) host.Step(1);
        host.Step(5);
        var msgs = d.Received.ToList();
        int fin = msgs.FindIndex(m => m.GetProperty("t").GetString() == "frame" && m.TryGetProperty("final", out _));
        Assert.True(fin >= 0, "no final frame");
        Assert.Equal(90, msgs[fin].GetProperty("data").GetProperty("t").GetInt32()); // the last simulated tick
        int results = msgs.FindIndex(m => m.GetProperty("t").GetString() == "session"
            && m.GetProperty("view").GetProperty("phase").GetString() == "roundResults");
        Assert.True(fin < results);
        Assert.Single(msgs, m => m.TryGetProperty("final", out _));
        Assert.DoesNotContain(msgs.Skip(fin + 1), m => m.GetProperty("t").GetString() == "frame"); // stream stops in results
    }
}

public sealed class ServerBotTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pe_server_tests", Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void Bots_switch_sets_the_total_and_a_demo_never_writes_history()
    {
        var data = new DataStore(_dir);
        data.SaveSettings(CoreKit.Settings(1));
        var t = new ServerFakeTransport();
        var host = new GameHost(new ServerOptions { DataDir = _dir, NoNetwork = true, Fresh = true, Bots = 3 }, data, new PhotoStore(data),
            NullLogger.Instance, () => [t], new NullNetworkControl(),
            CoreKit.Options(durationTicks: 20) with { DemoPodiumSeconds = 0.1 });
        Assert.Equal(3, host.Session.Settings.TotalPlayers);
        Assert.Equal(3, host.Session.Players.Count(p => p.IsBot));
        Assert.True(host.Session.Start());
        var first = host.Session.State.GameId;
        for (int i = 0; i < 3000 && host.Session.State.GameId == first; i++) host.Step(1);
        Assert.NotEqual(first, host.Session.State.GameId); // looped into a new demo game
        Assert.Empty(Directory.GetFiles(data.HistoryDir));

        // A phone sees the demo flag; joining ends the demo at the next round break.
        host.OnConnected("fake:1", new PhoneLinkInfo("relay", null, null));
        host.OnMessage("fake:1", JsonSerializer.SerializeToElement(new { t = "hello", playerKey = "k", name = "Ann", avatarId = "cat", lang = "en" }));
        host.Step(0);
        Assert.True(t.To("fake:1", "welcome").Last().GetProperty("demo").GetBoolean());
        for (int i = 0; i < 3000 && host.Session.Phase != Phase.Lobby; i++) host.Step(1);
        Assert.Equal(Phase.Lobby, host.Session.Phase);
        Assert.False(t.To("fake:1", "state").Last().GetProperty("demo").GetBoolean());
        Assert.Equal(2, host.Session.Players.Count(p => p.IsBot));
    }
}

public class ServerPortalLanguageTests
{
    [Theory]
    [InlineData("zh-TW,zh;q=0.9,en;q=0.8", true)]
    [InlineData("zh-Hant-TW", true)]
    [InlineData("en-US,en;q=0.9,zh-TW;q=0.8", false)]
    [InlineData("en;q=0.5, zh-TW;q=0.9", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("*", false)]
    public void Portal_fallback_picks_one_language_from_accept_language(string? header, bool zh) =>
        Assert.Equal(zh, PartyElephant.Server.Portal.CaptivePortalHandler.PrefersChinese(header));
}
