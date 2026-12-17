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

/// <summary>
/// Laptop mode: a phone reloads its page mid-race (the socket closes, a new one says hello with the same key; the new page counts its
/// input packets from 1 again). The game pauses for the dropped phone and resumes when it is back; the gas must drive the same kart.
/// (The online service: PartyElephant.Online.Tests RallyReloadTests.)
/// </summary>
public sealed class ServerRallyReloadTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pe_server_tests", Guid.NewGuid().ToString("N"));
    private readonly ServerFakeSplitTransport _t = new();
    private readonly GameHost _host;

    public ServerRallyReloadTests()
    {
        var data = new DataStore(_dir);
        data.SaveSettings(CoreKit.Settings(1, "rally"));
        var opt = CoreKit.Options(durationTicks: 600) with { MinigameFactory = MinigameRegistry.Create, KnownMinigames = () => MinigameRegistry.All };
        _host = new GameHost(new ServerOptions { DataDir = _dir, NoNetwork = true, Fresh = true }, data, new PhotoStore(data),
            NullLogger.Instance, () => [_t], new NullNetworkControl(), opt);
        _host.Step(0);
    }

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private static JsonElement J(object o) => JsonSerializer.SerializeToElement(o, CoreJson.Options);

    private void Hello(string conn)
    {
        _host.OnConnected(conn, new PhoneLinkInfo("webrtc", "192.168.137.20", "test"));
        _host.OnMessage(conn, J(new { t = "hello", playerKey = "k-ann", name = "Ann", avatarId = "av-ann", lang = "en", client = "browser" }));
        _host.Step(0);
    }

    private double LastSpeed(string conn)
    {
        var v = _t.To(conn, "view").LastOrDefault().Msg;
        if (v.ValueKind != JsonValueKind.Object || !v.TryGetProperty("me", out var me)) return 0;
        return Math.Sqrt(me.GetProperty("vx").GetDouble() * me.GetProperty("vx").GetDouble() + me.GetProperty("vz").GetDouble() * me.GetProperty("vz").GetDouble());
    }

    /// <summary>Gas held for <paramref name="ticks"/> (one `in` packet per tick from <paramref name="seq"/>); the fastest view speed seen.</summary>
    private double Drive(string conn, ref int seq, int ticks)
    {
        double max = 0;
        for (int i = 0; i < ticks; i++)
        {
            _host.OnMessage(conn, J(new { t = "in", sx = 0, sy = 0, b = 1, tx = 0, ty = 0, f = 0, seq = seq++ }));
            _host.Step(1);
            max = Math.Max(max, LastSpeed(conn));
        }
        return max;
    }

    [Fact]
    public void A_reload_mid_race_resumes_and_the_gas_drives_the_same_kart()
    {
        Hello("fake:ann1");
        Assert.True(_host.Session.Start());
        for (int i = 0; i < 4000 && _host.Session.Phase != Phase.Playing; i++)
        {
            _host.OnMessage("fake:ann1", J(new { t = "pick", ready = true }));
            _host.OnMessage("fake:ann1", J(new { t = "ready", ready = true }));
            _host.Step(10);
        }
        Assert.Equal(Phase.Playing, _host.Session.Phase);
        int seq = 1;
        double first = Drive("fake:ann1", ref seq, 150);
        Assert.True(first > 8, $"the kart drives before the reload: {first:F1} m/s, views {_t.To("fake:ann1", "view").Count}, game {_host.Session.CurrentMinigame?.GetType().Name} parts {string.Join(",", _host.Session.State.Participants)} frame {_host.Session.CurrentFrame()?.Tick} sent {string.Join(",", _t.Sent.Select(x => x.Msg.GetProperty("t").GetString()).Distinct())}");

        // the reload: the old socket closes (the game pauses for the phone), the new page says hello with the same key
        _host.OnDisconnected("fake:ann1");
        _host.Step(120);
        Assert.True(_host.Session.Paused);
        Hello("fake:ann2");
        Assert.False(_host.Session.Paused);
        var st = _t.To("fake:ann2", "state").Last().Msg;
        Assert.True(st.GetProperty("playing").GetBoolean());
        _host.Step(4 * 60);                                   // the 3-2-1 back into the race; the kart coasts
        double coast = LastSpeed("fake:ann2");
        int seq2 = 1;                                         // the new page counts from 1 again
        double after = Drive("fake:ann2", ref seq2, 180);
        Assert.True(after > Math.Max(8, coast + 3), $"the gas drives the kart after the reload: {after:F1} m/s (coasting {coast:F1})");
    }
}
