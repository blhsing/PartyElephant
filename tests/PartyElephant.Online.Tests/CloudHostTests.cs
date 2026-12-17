using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using PartyElephant.Online.Store;

namespace PartyElephant.Online.Tests;

/// <summary>
/// The game hosted inside the Azure app (PartyElephant.Cloud, <c>Online:Mode=local</c>; docs/AZURE_GAME_SERVER_PLAN.md): a whole
/// session through the Cloud's pipeline, the player store on its "local disk" with snapshots in the data folder, restore and
/// import at start, and the tunnel mode that forwards instead.
/// </summary>
public class CloudHostTests
{
    private static string? S(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    [Fact]
    public async Task A_session_runs_in_the_cloud_app_and_its_store_survives_a_new_instance()
    {
        var server = await TestServer.StartAsync(TestHost.Cloud, """{"minPlayers": 3, "minigames": ["sizzle"], "practiceCapSeconds": 1}""");
        server.KeepData = true;
        string dataDir = server.DataDir, storeDir = server.StoreDir!;
        try
        {
            // the Cloud's own routes, in local mode
            var anon = server.Client();
            var health = await anon.GetFromJsonAsync<JsonElement>("api/health");
            Assert.Equal("PartyElephant.Cloud", S(health, "app"));
            Assert.Equal("local", S(health, "online"));
            var tunnel = await anon.GetFromJsonAsync<JsonElement>("_tunnel/status");
            Assert.Equal("local", S(tunnel, "mode"));
            Assert.True((await anon.GetFromJsonAsync<JsonElement>("api/online/health")).GetProperty("ok").GetBoolean());
            // the game's CSRF guard runs in the Cloud's pipeline: a non-GET API call without X-PE: 1 is refused
            using var bare = new HttpClient { BaseAddress = server.BaseUri };
            Assert.Equal(HttpStatusCode.BadRequest, (await bare.PostAsync("api/online/auth/signout", null)).StatusCode);

            // the TV feed needs no sign-in
            var tv = await WsClient.ConnectAsync(server.WsUri("?role=tv&lang=en"));
            await tv.WaitForAsync(m => S(m, "t") == "tv" && S(m, "kind") == "hello");
            await tv.WaitForAsync(m => S(m, "t") == "tv" && S(m, "kind") == "session");

            // join and play
            var (_, token) = await server.SignInAsync("100001");
            var phone = await WsClient.ConnectAsync(server.WsUri("?auth=" + Uri.EscapeDataString(token)));
            await phone.SendAsync(new { t = "hello", playerKey = "p1", avatarId = "elf_01", lang = "en" });
            var welcome = await phone.WaitForTypeAsync("welcome");
            Assert.Equal("王小明", welcome.GetProperty("you").GetProperty("name").GetString());
            await phone.SendAsync(new { t = "in", sx = 0.5, sy = 0, b = 1, tx = 0, ty = 0, f = 0, seq = 1 });
            await phone.SendAsync(new { t = "ready", ready = true });
            await tv.WaitForAsync(m => S(m, "t") == "tv" && S(m, "kind") is "views" or "frame", 30000);

            // a store write through the API
            var (me, _) = await server.SignInAsync("100001");
            (await me.PutAsJsonAsync("api/online/me/prefs", new { car = "sleigh", lang = "en" })).EnsureSuccessStatusCode();

            // the admin, with the snapshot line among its checks
            var (admin, _) = await server.SignInAsync("902216");
            var ah = await admin.GetFromJsonAsync<JsonElement>("api/online/admin/health");
            Assert.True(ah.GetProperty("ok").GetBoolean());
            Assert.Equal("ok", S(ah.GetProperty("checks").GetProperty("storeSnapshot"), "state"));
            Assert.Equal(HttpStatusCode.Forbidden, (await me.GetAsync("api/online/admin/state")).StatusCode);

            // the live database is on the "local disk", the snapshot in the data folder
            Assert.True(File.Exists(Path.Combine(storeDir, "players.db")));
            var snaps = server.App.Services.GetRequiredService<StoreSnapshots>();
            Assert.True(snaps.TrySnapshot(force: true));
            Assert.True(File.Exists(Path.Combine(dataDir, "players.db")));
            Assert.False(File.Exists(Path.Combine(dataDir, "players.db-wal")));   // one self-contained file

            await phone.DisposeAsync();
            await tv.DisposeAsync();
        }
        finally { await server.DisposeAsync(); }

        // a new instance: the local disk is empty, the snapshot is restored
        var fresh = TestPaths.NewDataDir();
        var second = await TestServer.StartAsync(TestHost.Cloud, dataDir: dataDir, storeDir: fresh);
        try
        {
            var p = second.Store.GetPlayer("100001");
            Assert.NotNull(p);
            Assert.Equal("sleigh", p!.Prefs.Car);
            Assert.NotNull(second.Store.GetPlayer("902216"));
            var (me, _) = await second.SignInAsync("100001");
            var prefs = await me.GetFromJsonAsync<JsonElement>("api/online/me/prefs");
            Assert.Equal("sleigh", S(prefs.TryGetProperty("prefs", out var inner) ? inner : prefs, "car"));
        }
        finally
        {
            await second.DisposeAsync();
            try { Directory.Delete(storeDir, true); } catch { }
        }
    }

    [Fact]
    public async Task Shutdown_takes_a_last_snapshot_and_an_import_replaces_the_store_once()
    {
        var server = await TestServer.StartAsync(TestHost.Cloud);
        server.KeepData = true;
        string dataDir = server.DataDir, storeDir = server.StoreDir!;
        await server.SignInAsync("100002");
        await server.DisposeAsync();   // a graceful stop: StoreSnapshots.StopAsync copies the last changes
        Assert.True(File.Exists(Path.Combine(dataDir, "players.db")));

        // the export tool (aiservices' copy) of another store, dropped into {data}\import
        var other = TestPaths.NewDataDir();
        var aiservices = new PlayerStore(Path.Combine(other, "players.db"));
        aiservices.UpsertPlayer("555555", "Imported Player");
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        Directory.CreateDirectory(Path.Combine(dataDir, StoreSnapshots.ImportFolder));
        StoreSnapshots.ExportCopy(aiservices.Path, Path.Combine(dataDir, StoreSnapshots.ImportFolder, "players.db"));

        var second = await TestServer.StartAsync(TestHost.Cloud, dataDir: dataDir, storeDir: storeDir);
        try
        {
            Assert.NotNull(second.Store.GetPlayer("555555"));
            Assert.Null(second.Store.GetPlayer("100002"));   // replaced ...
            Assert.Single(Directory.GetFiles(dataDir, "players.db.before-import-*"));   // ... but kept
            Assert.False(File.Exists(Path.Combine(dataDir, StoreSnapshots.ImportFolder, "players.db")));
            Assert.Single(Directory.GetFiles(Path.Combine(dataDir, StoreSnapshots.ImportFolder), "players.db.imported-*"));
        }
        finally
        {
            await second.DisposeAsync();
            try { Directory.Delete(other, true); } catch { }
        }
    }

    [Fact]
    public async Task Tunnel_mode_forwards_the_online_paths_instead()
    {
        // Online:Mode unset (tunnel): no game here, the online paths answer "offline" without a tunnel connection
        var server = await TestServer.StartAsync(TestHost.Cloud, extra: new Dictionary<string, string?> { ["Online:Mode"] = null, ["Tunnel:WaitSeconds"] = "0" });
        try
        {
            var anon = server.Client();
            Assert.Equal("tunnel", S(await anon.GetFromJsonAsync<JsonElement>("api/health"), "online"));
            var r = await anon.GetAsync("api/online/health");
            Assert.Equal(HttpStatusCode.ServiceUnavailable, r.StatusCode);
            Assert.Null(server.App.Services.GetService<PartyElephant.Online.Hosting.OnlineGameHost>());
        }
        finally { await server.DisposeAsync(); }
    }
}
