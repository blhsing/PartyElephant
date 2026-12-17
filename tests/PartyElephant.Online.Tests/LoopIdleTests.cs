using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PartyElephant.Core;
using PartyElephant.Online.Auth;
using PartyElephant.Online.Hosting;
using PartyElephant.Online.Store;

namespace PartyElephant.Online.Tests;

/// <summary>
/// The real loop thread (<see cref="OnlineOptions.RunLoop"/> on): it sleeps while the perpetual game idles in its lobby with no human
/// online, wakes at once for a hello, ticks at 60 Hz while anyone plays, and goes back to sleep when the idle grace has run out.
/// </summary>
public sealed class LoopIdleTests : IAsyncLifetime
{
    private string _dir = "";
    private OnlineGameHost _host = null!;
    private PlayerStore _store = null!;

    public async Task InitializeAsync()
    {
        _dir = TestPaths.NewDataDir();
        File.WriteAllText(Path.Combine(_dir, "online-settings.json"), """{"minPlayers": 4, "practiceCapSeconds": 60, "podiumSeconds": 5, "idleGraceSeconds": 1}""");
        var data = new OnlineDataStore(_dir);
        _store = new PlayerStore(data.DatabasePath);
        var options = Options.Create(new OnlineOptions { DataDir = _dir, RunLoop = true, Fresh = true, RequireTmcAuth = true, Seed = 1234 });
        _host = new OnlineGameHost(options, data, _store, new NullHostsBridge(), NullLogger<OnlineGameHost>.Instance);
        await _host.StartAsync(CancellationToken.None);
    }

    public async Task DisposeAsync()
    {
        await _host.StopAsync(CancellationToken.None);
        _host.Dispose();
        try { Directory.Delete(_dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private async Task WaitUntil(Func<bool> condition, int timeoutMs, string what)
    {
        var sw = Stopwatch.StartNew();
        while (!condition())
        {
            if (sw.ElapsedMilliseconds > timeoutMs) throw new TimeoutException(what);
            await Task.Delay(5);
        }
    }

    private string JoinPhone(RecordingLink link, string employeeId = "902216")
    {
        var conn = _host.Connect(link, new OnlineConnInfo(OnlineRole.Phone, "127.0.0.1", "test", new TmcIdentity(employeeId, "Ben Hsing")))!;
        _host.OnMessage(conn, JsonDocument.Parse($$"""{"t":"hello","playerKey":"k{{employeeId}}","avatarId":"elf_01","lang":"en"}""").RootElement);
        return conn;
    }

    [Fact]
    public async Task IdleLobbyRunsNoTicks()
    {
        await WaitUntil(() => _host.Idle, 3000, "the loop never went idle");
        long ticks = _host.TickCount;
        await Task.Delay(1000);
        Assert.True(_host.Idle);
        Assert.Equal(ticks, _host.TickCount);
        // the loop still answers (a query is a posted action and wakes it), and answering does not tick
        var sw = Stopwatch.StartNew();
        Assert.Equal(Phase.Lobby, await _host.Query(s => s.Phase));
        Assert.True(sw.ElapsedMilliseconds < OnlineGameHost.IdleWakeMs, $"query took {sw.ElapsedMilliseconds} ms");
        Assert.Equal(ticks, _host.TickCount);
    }

    [Fact]
    public async Task TvWatchersAloneDoNotStartAGame()
    {
        await WaitUntil(() => _host.Idle, 3000, "the loop never went idle");
        var tv = new RecordingLink();
        _host.Connect(tv, new OnlineConnInfo(OnlineRole.Tv, "127.0.0.1", "test"));
        await WaitUntil(() => tv.OfType("tv").Any(), 1000, "the TV got no hello");
        long ticks = _host.TickCount;
        await Task.Delay(700);
        Assert.True(_host.Idle);
        Assert.Equal(ticks, _host.TickCount);
        var (phase, players) = await _host.Query(s => (s.Phase, s.Players.Count(p => !p.Left)));
        Assert.Equal(Phase.Lobby, phase);
        Assert.Equal(0, players);   // no bots playing to an empty room
    }

    [Fact]
    public async Task HelloWakesTheLoopAtOnceAndItTicksInRealTime()
    {
        await WaitUntil(() => _host.Idle, 3000, "the loop never went idle");
        long ticks = _host.TickCount;
        var sw = Stopwatch.StartNew();
        JoinPhone(new RecordingLink());
        // the rotation starts on the first tick after the hello: filler bots join, the first minigame is up
        await WaitUntil(() => _host.Query(s => s.Phase).Result != Phase.Lobby, 1000, "no rotation after the hello");
        Assert.True(sw.ElapsedMilliseconds < 100, $"the rotation started {sw.ElapsedMilliseconds} ms after the hello");
        Assert.False(_host.Idle);
        Assert.True(_host.TickCount > ticks);
        Assert.Equal(3, await _host.Query(s => s.Players.Count(p => p.IsBot)));
        // 60 ticks a second while someone plays (the perpetual timers are counted in ticks)
        long t0 = _host.TickCount;
        var clock = Stopwatch.StartNew();
        await Task.Delay(1000);
        double rate = (_host.TickCount - t0) / clock.Elapsed.TotalSeconds;
        Assert.InRange(rate, 54, 66);
    }

    [Fact]
    public async Task InputIsAppliedWithoutWakingTheLoop()
    {
        var conn = JoinPhone(new RecordingLink());
        await WaitUntil(() => !_host.Idle && _host.TickCount > 0, 1000, "no game");
        int pid = await _host.Query(s => s.Players.First(p => !p.IsBot).Id);
        _host.OnMessage(conn, JsonDocument.Parse("""{"t":"in","seq":7,"sx":0.5,"sy":0,"b":0}""").RootElement);
        float sx = 0;
        await WaitUntil(() => { sx = _host.Query(s => s.InputOf(pid).StickX).Result; return sx > 0.4f; }, 500, "the input never arrived");
        Assert.Equal(0.5f, sx, 3);
    }

    [Fact]
    public async Task AfterTheLastHumanLeavesTheGraceRunsThenTheLoopSleeps()
    {
        var conn = JoinPhone(new RecordingLink());
        await WaitUntil(() => _host.Query(s => s.Phase).Result != Phase.Lobby, 1000, "no rotation");
        var sw = Stopwatch.StartNew();
        _host.OnDisconnected(conn);
        // the 1 s idle grace is counted in ticks: the bots go on for about a second, then the game idles and the loop sleeps
        await WaitUntil(() => _host.Idle, 4000, "the loop never went idle after the human left");
        Assert.InRange(sw.ElapsedMilliseconds, 800, 3000);
        var (phase, players) = await _host.Query(s => (s.Phase, s.Players.Count));
        Assert.Equal(Phase.Lobby, phase);
        Assert.Equal(0, players);
        long ticks = _host.TickCount;
        await Task.Delay(500);
        Assert.Equal(ticks, _host.TickCount);
    }
}
