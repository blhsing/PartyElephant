using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace PartyElephant.Online.Tests;

public class AdminTests
{
    [Fact]
    public async Task Only_admins_get_in()
    {
        await using var server = await TestServer.StartAsync();
        var anon = server.Client();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("api/online/admin/state")).StatusCode);
        var (player, _) = await server.SignInAsync("100001");
        foreach (var path in new[] { "state", "settings", "players", "export.csv", "health" })
            Assert.Equal(HttpStatusCode.Forbidden, (await player.GetAsync("api/online/admin/" + path)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await player.PostAsync("api/online/admin/skip", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await player.PostAsJsonAsync("api/online/admin/ban", new { employeeId = "100001", on = false })).StatusCode);

        var (admin, _) = await server.SignInAsync("902216");
        var state = await admin.GetFromJsonAsync<JsonElement>("api/online/admin/state");
        Assert.Equal("Lobby", state.GetProperty("phase").GetString());
        Assert.Equal(JsonValueKind.Array, state.GetProperty("standings").ValueKind);
        var health = await admin.GetFromJsonAsync<JsonElement>("api/online/admin/health");
        Assert.True(health.GetProperty("ok").GetBoolean());
        Assert.True(health.GetProperty("store").GetProperty("ok").GetBoolean());
        var checks = health.GetProperty("checks");
        foreach (var k in new[] { "directory", "tts", "writer", "tunnel" })
            Assert.Contains(checks.GetProperty(k).GetProperty("state").GetString(), new[] { "ok", "degraded", "down", "disabled" });
        var csv = await admin.GetStringAsync("api/online/admin/export.csv");
        Assert.Contains("date,source,rotation,game,employeeId,name,place,of,points", csv);
        var players = await admin.GetFromJsonAsync<JsonElement>("api/online/admin/players?q=100001");
        var row = Assert.Single(players.GetProperty("players").EnumerateArray());
        Assert.Equal(0, row.GetProperty("rounds").GetInt32());
        Assert.False(row.GetProperty("banned").GetBoolean());
        var profile = await admin.GetFromJsonAsync<JsonElement>("api/online/admin/players/100001");
        Assert.Equal("王小明", profile.GetProperty("name").GetString());
        Assert.Equal(JsonValueKind.Array, profile.GetProperty("perGame").ValueKind);
        Assert.Equal(JsonValueKind.Array, profile.GetProperty("rotations").ValueKind);
        Assert.Equal(JsonValueKind.Object, profile.GetProperty("prefs").ValueKind);
        var live = await admin.GetFromJsonAsync<JsonElement>("api/online/admin/state");
        Assert.True(live.GetProperty("idle").GetBoolean());
        Assert.Equal(-1, live.GetProperty("index").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("api/online/admin/players/nobody")).StatusCode);
    }

    [Fact]
    public async Task Settings_apply_to_the_session_and_persist()
    {
        await using var server = await TestServer.StartAsync();
        var (admin, _) = await server.SignInAsync("902216");
        var bad = await admin.PutAsJsonAsync("api/online/admin/settings", new { podiumSeconds = 5000, minigames = new[] { "nope" } });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        var errors = (await bad.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors");
        Assert.Equal("range", errors.GetProperty("podiumSeconds").GetString());
        Assert.Equal("empty", errors.GetProperty("minigames").GetString());

        var put = await admin.PutAsJsonAsync("api/online/admin/settings", new
        {
            minPlayers = 12, practiceCapSeconds = 30, podiumSeconds = 45, minigames = new[] { "rally", "nope" }, rallyLaps = 2, writerEnabled = true, voiceEnabled = false,
        });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        Assert.Equal(12, (await put.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("settings").GetProperty("minPlayers").GetInt32());
        // a partial change keeps the rest
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("api/online/admin/settings", new { idleGraceSeconds = 30 })).StatusCode);
        var s = await admin.GetFromJsonAsync<JsonElement>("api/online/admin/settings");
        Assert.Equal(12, s.GetProperty("minPlayers").GetInt32());
        Assert.Equal(45, s.GetProperty("podiumSeconds").GetDouble());
        Assert.Equal(30, s.GetProperty("idleGraceSeconds").GetDouble());
        Assert.Contains(s.GetProperty("known").EnumerateArray(), k => k.GetProperty("id").GetString() == "pop" && k.GetProperty("nameEn").GetString()!.Length > 0);
        Assert.Equal(["rally"], s.GetProperty("minigames").EnumerateArray().Select(e => e.GetString()!).ToArray());
        Assert.True(s.GetProperty("writerEnabled").GetBoolean());
        Assert.Equal(12, await server.Host.Query(x => x.Perpetual!.MinPlayers));
        Assert.Equal(2, await server.Host.Query(x => x.Settings.RallyLaps));
        Assert.Contains("\"minPlayers\": 12", File.ReadAllText(Path.Combine(server.DataDir, "online-settings.json")));
        var cfg = await server.Client().GetFromJsonAsync<JsonElement>("api/online/config");
        Assert.Equal(["rally"], cfg.GetProperty("minigames").EnumerateArray().Select(e => e.GetString()!).ToArray());
        Assert.True(cfg.GetProperty("tmcAuth").GetBoolean());
        // controls answer (nothing to skip in the idle lobby)
        var skip = await (await admin.PostAsync("api/online/admin/skip", null)).Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(skip.GetProperty("ok").GetBoolean());
        Assert.False(skip.GetProperty("done").GetBoolean());
        Assert.True((await (await admin.PostAsync("api/online/admin/reset", null)).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("done").GetBoolean());
    }

    [Fact]
    public async Task A_ban_removes_the_player_and_blocks_sign_in()
    {
        await using var server = await TestServer.StartAsync();
        var (_, token) = await server.SignInAsync("100001");
        var phone = await WsClient.ConnectAsync(server.WsUri("?auth=" + Uri.EscapeDataString(token)));
        await phone.SendAsync(new { t = "hello", playerKey = "k", avatarId = "elf_01", lang = "en" });
        await phone.WaitForTypeAsync("welcome");

        var (admin, _) = await server.SignInAsync("902216");
        var ban = await admin.PostAsJsonAsync("api/online/admin/ban", new { employeeId = "100001", on = true });
        Assert.Equal(HttpStatusCode.OK, ban.StatusCode);
        var rej = await phone.WaitForTypeAsync("reject");
        Assert.Equal("kicked", rej.GetProperty("reason").GetString());
        await phone.WaitClosedAsync();
        Assert.True(server.Store.IsBanned("100001"));

        var again = await server.Client().PostAsJsonAsync("api/online/auth/signin", new { account = "100001", password = "pw-100001" });
        Assert.Equal(HttpStatusCode.Forbidden, again.StatusCode);
        // the old token is refused at hello too
        var phone2 = await WsClient.ConnectAsync(server.WsUri("?auth=" + Uri.EscapeDataString(token)));
        await phone2.SendAsync(new { t = "hello", playerKey = "k", avatarId = "elf_01", lang = "en" });
        Assert.Equal("kicked", (await phone2.WaitForTypeAsync("reject")).GetProperty("reason").GetString());

        await admin.PostAsJsonAsync("api/online/admin/ban", new { employeeId = "100001", on = false });
        var ok = await server.Client().PostAsJsonAsync("api/online/auth/signin", new { account = "100001", password = "pw-100001" });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var phone3 = await WsClient.ConnectAsync(server.WsUri("?auth=" + Uri.EscapeDataString(token)));
        await phone3.SendAsync(new { t = "hello", playerKey = "k", avatarId = "elf_01", lang = "en" });
        await phone3.WaitForTypeAsync("welcome");
        await phone.DisposeAsync(); await phone2.DisposeAsync(); await phone3.DisposeAsync();
    }
}
