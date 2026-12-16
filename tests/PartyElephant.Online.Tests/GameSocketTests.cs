using System.Net.Http.Json;
using System.Text.Json;
using PartyElephant.Core;
using PartyElephant.Online.Auth;
using PartyElephant.Online.Hosting;

namespace PartyElephant.Online.Tests;

public class GameSocketTests
{
    private static object Hello(string avatar = "elf_01", string? auth = null) =>
        new { t = "hello", playerKey = "phone-" + Guid.NewGuid().ToString("N")[..8], name = "Typed Name", avatarId = avatar, lang = "en", client = "browser", ua = "test", auth };

    private static string? S(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    [Fact]
    public async Task Join_play_leave_and_rejoin()
    {
        await using var server = await TestServer.StartAsync("""{"minPlayers": 4, "minigames": ["sizzle"]}""");
        var (_, token) = await server.SignInAsync("100001");

        // join: the sign-in decides the key and the name (the typed name is ignored)
        var phone = await WsClient.ConnectAsync(server.WsUri("?auth=" + Uri.EscapeDataString(token)));
        await phone.SendAsync(Hello());
        var welcome = await phone.WaitForTypeAsync("welcome");
        int pid = welcome.GetProperty("playerId").GetInt32();
        Assert.Equal("王小明", welcome.GetProperty("you").GetProperty("name").GetString());
        Assert.True(welcome.GetProperty("registered").GetBoolean());
        Assert.Equal("100001", welcome.GetProperty("tmc").GetProperty("employeeId").GetString());

        // the rotation starts by itself with one human; Easy filler bots fill up to the minimum
        var started = await phone.WaitForAsync(m => S(m, "t") == "state" && S(m, "phase") != "lobby"
            && m.GetProperty("players").GetArrayLength() >= 4);
        Assert.True(started.GetProperty("perpetual").GetProperty("rotation").GetInt32() >= 1);
        // the phase clock (kart pick / capped practice / countdown): whole seconds and the exact time left, which the phone counts
        // down from between states (the state is resent only on a change)
        double endsIn = started.GetProperty("phaseEndsIn").GetDouble();
        Assert.True(started.TryGetProperty("phaseEndsMs", out var endsMs), "phaseEndsMs in the state");
        Assert.InRange(endsMs.GetDouble(), Math.Max(0, (endsIn - 1) * 1000), endsIn * 1000);
        Assert.True(await server.Host.Query(s => s.Player(pid) is { Connected: true, Late: false } && s.State.Participants.Contains(pid)));

        // play: input and ready are taken
        await phone.SendAsync(new { t = "in", sx = 0.5, sy = 0, b = 1, tx = 0, ty = 0, f = 0, seq = 1 });
        await phone.SendAsync(new { t = "ready", ready = true });
        await phone.WaitForAsync(m => S(m, "t") == "state" && S(m, "phase") is "countdown" or "playing", 20000);

        // a second employee with the same display name gets a distinct name
        var (_, token2) = await server.SignInAsync("100002");
        var phone2 = await WsClient.ConnectAsync(server.WsUri("?auth=" + Uri.EscapeDataString(token2)));
        await phone2.SendAsync(Hello("elf_02"));
        var w2 = await phone2.WaitForTypeAsync("welcome");
        var name2 = w2.GetProperty("you").GetProperty("name").GetString();
        Assert.NotEqual("王小明", name2);
        Assert.Contains("002", name2);
        Assert.True(w2.GetProperty("you").GetProperty("late").GetBoolean()); // joined mid-round: waits for the next minigame

        // leave: the player drops out of the round, the game does not pause
        await phone.CloseAsync();
        await WaitUntil(() => server.Host.Query(s => s.Player(pid) is not { Connected: true }));
        Assert.False(await server.Host.Query(s => s.Paused));

        // rejoin by signing in again on a new connection (cookie this time)
        var phone3 = await WsClient.ConnectAsync(server.WsUri("?auth=" + Uri.EscapeDataString(token)));
        await phone3.SendAsync(Hello());
        var w3 = await phone3.WaitForTypeAsync("welcome");
        Assert.Equal("王小明", w3.GetProperty("you").GetProperty("name").GetString());
        int pid3 = w3.GetProperty("playerId").GetInt32();
        Assert.True(await server.Host.Query(s => s.FindByKey("tmc:100001") is { Connected: true, Left: false } p && p.Id == pid3));

        // quit
        await phone3.SendAsync(new { t = "quit" });
        Assert.Equal("quit", S(await phone3.WaitForTypeAsync("bye"), "reason"));
        await phone2.DisposeAsync();
        await phone3.DisposeAsync();
    }

    [Fact]
    public async Task Hello_without_sign_in_is_refused_and_a_tmc_key_cannot_be_claimed()
    {
        await using var server = await TestServer.StartAsync();
        // a phone socket without a sign-in is closed with 4401 (the page signs in again)
        var phone = await WsClient.ConnectAsync(server.WsUri());
        await phone.WaitClosedAsync();
        Assert.Equal(4401, phone.CloseStatus);
        var forged = await WsClient.ConnectAsync(server.WsUri("?auth=v1.forged.token"));
        await forged.WaitClosedAsync();
        Assert.Equal(4401, forged.CloseStatus);
        Assert.Equal(0, await server.Host.Query(s => s.Players.Count(p => !p.IsBot)));

        // a signed-in phone cannot pick a TMC key itself, and gets pongs for its keep-alive pings
        var (_, token) = await server.SignInAsync("100001");
        var ok = await WsClient.ConnectAsync(server.WsUri("?auth=" + Uri.EscapeDataString(token)));
        await ok.SendAsync(new { t = "ping", at = 12.5 });
        Assert.Equal(12.5, (await ok.WaitForTypeAsync("pong")).GetProperty("at").GetDouble());
        await ok.SendAsync(new { t = "hello", playerKey = "tmc:902216", avatarId = "elf_01", lang = "en" });
        await ok.WaitForTypeAsync("welcome");
        Assert.True(await server.Host.Query(s => s.FindByKey("tmc:902216") is null && s.FindByKey("tmc:100001") is not null));
        await phone.DisposeAsync(); await forged.DisposeAsync(); await ok.DisposeAsync();
    }

    [Fact]
    public async Task Tv_view_and_watch_switch_get_the_feed()
    {
        await using var server = await TestServer.StartAsync("""{"minPlayers": 3, "minigames": ["sizzle"], "practiceCapSeconds": 1}""");
        var tv = await WsClient.ConnectAsync(server.WsUri("?role=tv&lang=en"));
        var hello = await tv.WaitForAsync(m => S(m, "t") == "tv" && S(m, "kind") == "hello");
        Assert.Contains("sizzle", hello.GetProperty("minigames").EnumerateArray().Select(e => e.GetString()));
        var session = await tv.WaitForAsync(m => S(m, "t") == "tv" && S(m, "kind") == "session");
        Assert.Equal("", session.GetProperty("view").GetProperty("settings").GetProperty("hotspotPassword").GetString());
        await tv.WaitForAsync(m => S(m, "t") == "tv" && S(m, "kind") == "standings", 10000);

        var (_, token) = await server.SignInAsync("902216");
        var phone = await WsClient.ConnectAsync(server.WsUri("?auth=" + Uri.EscapeDataString(token)));
        await phone.SendAsync(Hello());
        await phone.WaitForTypeAsync("welcome");

        // the minigame starts: TV frames and every participant's view
        var views = await tv.WaitForAsync(m => S(m, "t") == "tv" && S(m, "kind") == "views", 30000);
        Assert.True(views.GetProperty("views").GetArrayLength() >= 3);
        Assert.Equal(JsonValueKind.Number, views.GetProperty("cam").GetProperty("focus").ValueKind);
        await tv.WaitForAsync(m => S(m, "t") == "tv" && S(m, "kind") == "frame", 10000);

        // the phone switches to watching, then back to playing
        await phone.SendAsync(new { t = "watch", on = true });
        await phone.WaitForAsync(m => S(m, "t") == "tv" && S(m, "kind") == "hello");
        Assert.True(await server.Host.Query(s => s.FindByKey("tmc:902216") is null or { Left: true } or { Connected: false }));
        await phone.SendAsync(new { t = "watch", on = false });
        var back = await phone.WaitForTypeAsync("welcome");
        Assert.Equal("Ben Hsing", back.GetProperty("you").GetProperty("name").GetString());

        // the TV state endpoint for the view's bootstrap
        var state = await server.Client().GetFromJsonAsync<JsonElement>("api/online/tv/state");
        Assert.Equal(JsonValueKind.Object, state.GetProperty("view").ValueKind);
        await tv.DisposeAsync();
        await phone.DisposeAsync();
    }

    [Fact]
    public async Task Say_lines_reach_listeners_of_their_language()
    {
        await using var server = await TestServer.StartAsync();
        // hosts in both languages: each listener hears their own
        await server.Host.ApplySettingsAsync(server.Host.Settings with { HostLanguages = ["zh-TW", "en"] });
        var tvEn = await WsClient.ConnectAsync(server.WsUri("?role=tv&lang=en"));
        var tvZh = await WsClient.ConnectAsync(server.WsUri("?role=tv&lang=zh-TW"));
        await tvEn.WaitForAsync(m => S(m, "kind") == "hello");
        await tvZh.WaitForAsync(m => S(m, "kind") == "hello");
        ((IHostsBridgeContext)server.Host).Say(new SayLine("pbp", "clip1", "Hello!", 900, "en"));
        ((IHostsBridgeContext)server.Host).Say(new SayLine("col", null, "大家好", 800, "zh-TW"));
        Assert.Equal("Hello!", S(await tvEn.WaitForTypeAsync("say"), "text"));
        Assert.Equal("大家好", S(await tvZh.WaitForTypeAsync("say"), "text"));
        await Assert.ThrowsAsync<TimeoutException>(() => tvEn.WaitForAsync(m => S(m, "text") == "大家好", 500));
        // zh-TW hosts only (the default): the English listener hears them rather than nothing
        await server.Host.ApplySettingsAsync(server.Host.Settings with { HostLanguages = null });
        ((IHostsBridgeContext)server.Host).Say(new SayLine("col", "clip2", "開始囉", 800, "zh-TW"));
        Assert.Equal("開始囉", S(await tvEn.WaitForAsync(m => S(m, "text") == "開始囉"), "text"));
        await tvEn.DisposeAsync();
        await tvZh.DisposeAsync();
    }

    internal static async Task WaitUntil(Func<Task<bool>> cond, int timeoutMs = 10000)
    {
        var end = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!await cond())
        {
            if (DateTime.UtcNow > end) throw new TimeoutException("condition not met");
            await Task.Delay(50);
        }
    }
}

public class HostRecordingTests
{
    [Fact]
    public async Task A_played_round_is_recorded_for_people_only()
    {
        var (host, store, _) = HostFactory.Create("""{"minPlayers": 3, "minigames": ["trapdoor"], "practiceCapSeconds": 0}""");
        var link = new RecordingLink();
        var id = new TmcIdentity("100001", "王小明");
        var conn = host.Connect(link, new OnlineConnInfo(OnlineRole.Phone, "127.0.0.1", "test", id))!;
        host.OnMessage(conn, JsonDocument.Parse("""{"t":"hello","playerKey":"x","avatarId":"elf_01","lang":"en"}""").RootElement);
        host.Step(2);
        Assert.Single(link.OfType("welcome"));

        for (int i = 0; i < 400 && host.Session.State.Rounds.Count == 0; i++) host.Step(60);
        Assert.NotEmpty(host.Session.State.Rounds);
        await host.FlushStoreAsync();
        var rounds = store.Rounds("100001");
        var r = Assert.Single(rounds);
        Assert.Equal("trapdoor", r.Minigame);
        Assert.Equal("online", r.Source);
        Assert.True(r.Field >= 3);
        Assert.Equal(1, store.Counts().Players);   // no bots in the store
        Assert.Contains(link.OfType("state"), m => m.GetProperty("phase").GetString() == "roundResults");
    }
}
