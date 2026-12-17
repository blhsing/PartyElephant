using System.Text.Json;

namespace PartyElephant.Online.Tests;

/// <summary>
/// "I can't accelerate at all when I return to the rally after reloading the page": a reload mid-race closes the phone's socket and
/// says hello again a few seconds later. Perpetual play dropped a disconnected player from the round at once (their kart eliminated,
/// their input idle) while the reloaded phone still got a drive screen (the player was still a participant). Within the reconnect grace
/// the same kart races on; past it the phone is told it waits for the next minigame (state `playing` false).
/// </summary>
public class RallyReloadTests
{
    private static string? S(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static object Hello(string key) => new { t = "hello", playerKey = key, name = "Ada", avatarId = "elf_01", lang = "en", client = "browser", ua = "test" };

    private static double Speed(JsonElement view) =>
        view.TryGetProperty("me", out var me) && me.TryGetProperty("vx", out var vx) && me.TryGetProperty("vz", out var vz) ? Math.Sqrt(vx.GetDouble() * vx.GetDouble() + vz.GetDouble() * vz.GetDouble()) : 0;

    /// <summary>Holds the gas for <paramref name="ms"/> (an `in` packet every 33 ms, seq from <paramref name="seq"/>) and returns the fastest own-kart speed seen.</summary>
    private static async Task<(double Max, int Seq)> DriveAsync(WsClient phone, int seq, int ms)
    {
        double max = 0;
        var until = DateTime.UtcNow.AddMilliseconds(ms);
        while (DateTime.UtcNow < until)
        {
            await phone.SendAsync(new { t = "in", sx = 0, sy = 0, b = 1, tx = 0, ty = 0, f = 0, seq = seq++ });
            try { var v = await phone.WaitForAsync(m => S(m, "t") == "view", 100); max = Math.Max(max, Speed(v)); } catch (TimeoutException) { }
        }
        return (max, seq);
    }

    [Fact]
    public async Task A_reload_mid_race_keeps_the_kart_and_the_gas_drives_it()
    {
        await using var server = await TestServer.StartAsync("""{"minPlayers": 2, "minigames": ["rally"], "practiceCapSeconds": 1, "podiumSeconds": 1, "rallyLaps": 3}""");
        var (_, token) = await server.SignInAsync("100001");
        var uri = server.WsUri("?auth=" + Uri.EscapeDataString(token));
        var phone = await WsClient.ConnectAsync(uri);
        await phone.SendAsync(Hello("phone-reload"));
        int pid = (await phone.WaitForTypeAsync("welcome")).GetProperty("playerId").GetInt32();
        await phone.WaitForAsync(m => S(m, "t") == "state" && S(m, "phase") == "playing", 120_000);
        var (before, seq) = await DriveAsync(phone, 1, 2500);
        Assert.True(before > 5, "the kart drives before the reload: " + before);

        // the reload: the old page's socket closes, the new page connects and says hello a moment later
        await phone.CloseAsync();
        await Task.Delay(1500);
        var again = await WsClient.ConnectAsync(uri);
        await again.SendAsync(Hello("phone-reload"));
        Assert.Equal(pid, (await again.WaitForTypeAsync("welcome")).GetProperty("playerId").GetInt32());
        var st = await again.WaitForAsync(m => S(m, "t") == "state");
        Assert.True(st.GetProperty("playing").GetBoolean(), "the reloaded phone races on (a drive screen)");
        Assert.False(await server.Host.Query(s => s.Player(pid)!.Late));

        // the new page counts its packets from 1 again; first let the kart coast to a crawl, then the gas must speed it up
        await Task.Delay(2500);
        var (after, _) = await DriveAsync(again, 1, 3000);
        Assert.True(after > 8, "the gas drives the kart after the reload: " + after);
        Assert.False(await server.Host.Query(s => s.State.Perpetual!.Dropped.Contains(pid)));
        _ = seq;
    }
}
