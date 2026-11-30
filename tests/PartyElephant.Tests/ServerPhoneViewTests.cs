using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using PartyElephant.Core;
using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;
using PartyElephant.Server.Contracts;
using PartyElephant.Server.Game;
using PartyElephant.Server.Hosting;
using PartyElephant.Server.Persistence;

namespace PartyElephant.Tests;

/// <summary>A fake transport that records which messages went out on the unreliable path.</summary>
public sealed class ServerFakeSplitTransport : IPhoneTransport
{
    public readonly ConcurrentQueue<(string Conn, JsonElement Msg, bool Reliable)> Sent = new();
    public string Kind => "fake";
    public bool Owns(string connId) => connId.StartsWith("fake:", StringComparison.Ordinal);
    public void Send(string connId, object message) => Sent.Enqueue((connId, El(message), true));
    public void SendUnreliable(string connId, object message) => Sent.Enqueue((connId, El(message), false));
    public void Close(string connId, string reason) { }
    private static JsonElement El(object m) => m is JsonElement e ? e.Clone() : JsonSerializer.SerializeToElement(m, CoreJson.Options);

    public List<(JsonElement Msg, bool Reliable)> To(string conn, string t) =>
        Sent.Where(x => x.Conn == conn && x.Msg.GetProperty("t").GetString() == t).Select(x => (x.Msg, x.Reliable)).ToList();
}

/// <summary>Sizzle Cube's live phone view (`sz`, PROTOCOL "Phone views").</summary>
public sealed class ServerPhoneViewTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pe_server_tests", Guid.NewGuid().ToString("N"));
    private readonly ServerFakeSplitTransport _t = new();
    private readonly GameHost _host;

    public ServerPhoneViewTests() : this("sizzle", real: true) { }

    private ServerPhoneViewTests(string game, bool real)
    {
        var data = new DataStore(_dir);
        data.SaveSettings(CoreKit.Settings(1, game));
        var opt = CoreKit.Options(durationTicks: 600);
        if (real) opt = opt with { MinigameFactory = MinigameRegistry.Create, KnownMinigames = () => MinigameRegistry.Builtin };
        _host = new GameHost(new ServerOptions { DataDir = _dir, NoNetwork = true, Fresh = true }, data, new PhotoStore(data),
            NullLogger.Instance, () => [_t], new NullNetworkControl(), opt);
        _host.Step(0);
    }

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private static JsonElement J(object o) => JsonSerializer.SerializeToElement(o, CoreJson.Options);

    private string Phone(string name, string kind = "webrtc", string? key = null, string? conn = null)
    {
        conn ??= "fake:" + name;
        _host.OnConnected(conn, new PhoneLinkInfo(kind, "192.168.137.20", "test"));
        _host.OnMessage(conn, J(new { t = "hello", playerKey = key ?? "k-" + name, name, avatarId = "av-" + name, lang = "en", client = "browser" }));
        _host.Step(0);
        return conn;
    }

    private void StartPractice()
    {
        Assert.True(_host.Session.Start());
        _host.Step(1);
        Assert.Equal(Phase.Practice, _host.Session.Phase);
    }

    private int PlayerId(string conn) =>
        _t.Sent.Last(x => x.Conn == conn && x.Msg.GetProperty("t").GetString() == "welcome").Msg.GetProperty("playerId").GetInt32();

    [Fact]
    public void Each_phone_gets_its_own_pan_with_geometry_once_and_the_rest_unreliable()
    {
        var a = Phone("Ann");
        var b = Phone("Bob", kind: "relay");
        StartPractice();
        for (int i = 0; i < 40; i++) { _host.Step(1); Thread.Sleep(2); }

        foreach (var conn in new[] { a, b })
        {
            var views = _t.To(conn, "sz");
            Assert.NotEmpty(views);
            var first = views[0];
            Assert.True(first.Reliable);
            Assert.Equal(6, first.Msg.GetProperty("geo").GetArrayLength());
            Assert.Equal(SizzlePhysics.Cube, first.Msg.GetProperty("geo")[0].GetSingle(), 3);
            Assert.All(views.Skip(1), v => Assert.False(v.Msg.TryGetProperty("geo", out _)));
            foreach (var (m, _) in views)
            {
                Assert.Equal(4, m.GetProperty("q").GetArrayLength());
                Assert.Equal(3, m.GetProperty("p").GetArrayLength());
                Assert.Equal(5, m.GetProperty("pa").GetArrayLength());
                Assert.Equal(6, m.GetProperty("c").GetArrayLength());
                Assert.True(m.GetProperty("k").GetInt64() >= 0);
                Assert.False(m.TryGetProperty("id", out _));   // only this player's pan: no id, no list
            }
            // ticks only go forward
            var ks = views.Select(v => v.Msg.GetProperty("k").GetInt64()).ToList();
            Assert.Equal(ks.OrderBy(k => k).ToList(), ks);
        }
        // the direct channel carries the stream unreliably; the relay path has no unreliable channel (Send fallback
        // is the transport's business, the host still asks for unreliable)
        Assert.Contains(_t.To(a, "sz").Skip(1), v => !v.Reliable);
        // a resting cube whose face has cooked to the cap (200 %): nothing to resend for a while (only the 0.5 s keepalive)
        for (int i = 0; i < 400; i++) _host.Step(1);
        Assert.Equal(200, _t.To(a, "sz").Last().Msg.GetProperty("c")[3].GetInt32());
        int before = _t.To(a, "sz").Count;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        int steps = 0;
        while (sw.ElapsedMilliseconds < 300) { _host.Step(1); steps++; }
        Assert.True(steps > 20);
        // (the resting cube may still twitch by 0.001 now and then: those changes are sent)
        Assert.True(_t.To(a, "sz").Count - before <= 2 + steps / 100, $"resent an unchanged view {_t.To(a, "sz").Count - before} times");
        Assert.True(_t.To(a, "sz").Last().Msg.GetRawText().Length < 260);
    }

    [Fact]
    public void View_matches_the_players_pan_on_the_tv_and_carries_its_events()
    {
        var a = Phone("Ann");
        var b = Phone("Bob");
        StartPractice();
        int pa = PlayerId(a), pb = PlayerId(b);
        for (int i = 0; i < 60; i++) _host.Step(1);
        // Bob flicks; Ann does nothing
        _host.OnMessage(b, J(new { t = "in", seq = 1, tx = 0f, ty = 0f, f = 2.0f }));
        _host.Step(1);
        for (int i = 0; i < 4; i++) _host.Step(1);

        var frame = _host.Session.CurrentFrame()!.Value;
        var tv = (SizzleFrame)frame.Data;
        foreach (var (conn, id) in new[] { (a, pa), (b, pb) })
        {
            var v = (SizzleView)_host.Session.PhoneView(id, false)!.Value.View;
            var pan = tv.Pn.Single(p => p.Id == id);
            Assert.Equal(pan.Q, v.Q);
            Assert.Equal(pan.P, v.P);
            Assert.Equal(pan.Pa, v.Pa);
            Assert.Equal(pan.C, v.C);
            Assert.Equal(pan.S, v.S);
        }
        Assert.Contains(_t.To(b, "sz"), v => v.Msg.TryGetProperty("ev", out var ev) && ev.EnumerateArray().Any(e => e.GetProperty("k").GetString() is "flip" or "hop"));
        Assert.DoesNotContain(_t.To(a, "sz"), v => v.Msg.TryGetProperty("ev", out var ev) && ev.EnumerateArray().Any(e => e.GetProperty("k").GetString() is "flip" or "hop"));
        // the tossed pan moves: Bob's stream changed, Ann's pan stayed level
        Assert.Contains(_t.To(b, "sz"), v => v.Msg.GetProperty("pa").EnumerateArray().Any(x => x.GetInt32() != 0));
    }

    [Fact]
    public void A_reconnected_phone_gets_the_geometry_again()
    {
        var a = Phone("Ann");
        StartPractice();
        for (int i = 0; i < 10; i++) _host.Step(1);
        Assert.Single(_t.To(a, "sz"), v => v.Msg.TryGetProperty("geo", out _));
        // same player on a new path (e.g. relay → direct)
        var a2 = Phone("Ann", key: "k-Ann", conn: "fake:Ann2");
        for (int i = 0; i < 10; i++) _host.Step(1);
        var again = _t.To(a2, "sz");
        Assert.NotEmpty(again);
        Assert.True(again[0].Msg.TryGetProperty("geo", out _));
        Assert.True(again[0].Reliable);
    }

    [Fact]
    public void Games_without_a_phone_view_send_nothing()
    {
        using var t = new FakeGameCase();
        t.Run();
    }

    private sealed class FakeGameCase : IDisposable
    {
        private readonly ServerPhoneViewTests _inner = new("glide", real: false);
        public void Run()
        {
            var a = _inner.Phone("Ann");
            _inner.StartPractice();
            for (int i = 0; i < 30; i++) _inner._host.Step(1);
            Assert.NotEmpty(_inner._t.To(a, "fb"));
            Assert.Empty(_inner._t.To(a, "sz"));
            Assert.Empty(_inner._t.To(a, "view"));
        }
        public void Dispose() => _inner.Dispose();
    }

    [Fact]
    public void Sizzle_view_has_this_players_events_only_and_geo_only_when_full()
    {
        var g = new SizzleCube();
        g.Start([new MinigamePlayer(10, 0, "A", "a", false), new MinigamePlayer(20, 1, "B", "b", false)], 7, practice: true);
        var idle = new Dictionary<int, PlayerInput> { [10] = PlayerInput.Idle, [20] = PlayerInput.Idle };
        for (int i = 0; i < 30; i++) g.Tick(idle);
        g.Tick(new Dictionary<int, PlayerInput> { [10] = new PlayerInput(0, 0, Buttons.None, 0, 0, 2f, 5), [20] = PlayerInput.Idle });
        var va = (SizzleView)g.PhoneView(10, true)!;
        var vb = (SizzleView)g.PhoneView(20, false)!;
        Assert.NotNull(va.Geo);
        Assert.Null(vb.Geo);
        Assert.Contains(va.Ev!, e => e.K is "flip" or "hop");
        Assert.True(vb.Ev is null || vb.Ev.All(e => e.K is not ("flip" or "hop")));
        Assert.Null(g.PhoneView(99, false));
        var json = JsonSerializer.Serialize(vb, CoreJson.Options);
        Assert.DoesNotContain("\"geo\"", json);
        Assert.DoesNotContain("\"ev\"", json);
    }
}
