using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PartyElephant.Core;
using PartyElephant.Online.Auth;
using PartyElephant.Online.Hosting;
using PartyElephant.Online.Hosts;
using PartyElephant.Online.Store;
using Xunit.Abstractions;

namespace PartyElephant.Online.Tests;

/// <summary>A link that only counts what it is sent (the probe's TV and phone).</summary>
internal sealed class CountingLink : IOnlineLink
{
    public long Messages, Bytes;
    public void Send(string json) { Interlocked.Increment(ref Messages); Interlocked.Add(ref Bytes, json.Length); }
    public void Close(string reason) { }
}

/// <summary>
/// The online game's CPU cost on its real loop thread (<see cref="OnlineOptions.RunLoop"/> on, the real hosts with a silent speech
/// stand-in): idle with nobody, idle with a TV, and a game with one phone playing and a TV watching. Off unless <c>PE_CPU_PROBE=1</c>
/// (it takes a few minutes); <c>PE_CPU_PROBE_SECONDS</c> sets each scenario's length (default 60).
/// <code>PE_CPU_PROBE=1 dotnet test tests/PartyElephant.Online.Tests --filter LoopCpuProbe --logger "console;verbosity=detailed"</code>
/// </summary>
public sealed class LoopCpuProbe(ITestOutputHelper output)
{
    private static bool On => Environment.GetEnvironmentVariable("PE_CPU_PROBE") == "1";
    private static int Seconds => int.TryParse(Environment.GetEnvironmentVariable("PE_CPU_PROBE_SECONDS"), out var s) ? s : 60;

    [Fact]
    public async Task LoopCpu()
    {
        if (!On) return;
        var dir = TestPaths.NewDataDir();
        File.WriteAllText(Path.Combine(dir, "online-settings.json"), Environment.GetEnvironmentVariable("PE_CPU_PROBE_SETTINGS") ?? """{"minPlayers": 8, "practiceCapSeconds": 5, "podiumSeconds": 10, "idleGraceSeconds": 15}""");
        var data = new OnlineDataStore(dir);
        var store = new PlayerStore(data.DatabasePath);
        string root = RepoRoot();
        var hopt = new HostsOptions
        {
            CacheDir = Path.Combine(dir, "speech"), VoicesPath = Path.Combine(root, "game", "data", "voices.json"),
            EvergreenPath = Path.Combine(root, "game", "data", "evergreen.json"),
        };
        using var hosts = new OnlineHosts(hopt, new SilentRenderer(), store, writerFactory: () => null, seed: 5, prefetch: false);
        var bridge = new OnlineHostsBridge(hosts);
        var options = Options.Create(new OnlineOptions { DataDir = dir, RunLoop = true, Fresh = true, RequireTmcAuth = true, Seed = 1234 });
        var host = new OnlineGameHost(options, data, store, bridge, NullLogger<OnlineGameHost>.Instance);
        await host.StartAsync(CancellationToken.None);
        try
        {
            await Task.Delay(3000);  // warm up (JIT)
            await Measure("idle, nobody", () => Task.Delay(Seconds * 1000), null, null, host);

            var tv = new CountingLink();
            var tvConn = host.Connect(tv, new OnlineConnInfo(OnlineRole.Tv, "127.0.0.1", "probe"))!;
            await Measure("idle, one TV", () => Task.Delay(Seconds * 1000), tv, null, host);

            var phone = new CountingLink();
            var conn = host.Connect(phone, new OnlineConnInfo(OnlineRole.Phone, "127.0.0.1", "probe", new TmcIdentity("902216", "Ben Hsing")))!;
            host.OnMessage(conn, JsonDocument.Parse("""{"t":"hello","playerKey":"kprobe","avatarId":"elf_01","lang":"en"}""").RootElement);
            var rng = new Random(3);
            int seq = 0;
            await Measure("game, one phone + one TV", async () =>
            {
                var end = Stopwatch.StartNew();
                while (end.Elapsed.TotalSeconds < Seconds)
                {
                    float sx = (float)(rng.NextDouble() * 2 - 1), sy = (float)(rng.NextDouble() * 2 - 1);
                    host.OnMessage(conn, JsonDocument.Parse($$"""{"t":"in","seq":{{++seq}},"sx":{{sx:0.00}},"sy":{{sy:0.00}},"b":{{(rng.NextDouble() < 0.2 ? 1 : 0)}}}""").RootElement);
                    if (seq % 30 == 0)
                    {
                        host.OnMessage(conn, JsonDocument.Parse("""{"t":"ready","ready":true}""").RootElement);
                        host.OnMessage(conn, JsonDocument.Parse("""{"t":"pick","ready":true}""").RootElement);
                    }
                    await Task.Delay(33);
                }
            }, tv, phone, host);

            host.OnDisconnected(conn);
            await Measure("after the human left (grace, then idle), TV still on", () => Task.Delay(Seconds * 1000), tv, null, host);
            host.OnDisconnected(tvConn);
            await Task.Delay(500);
            await Measure("idle again, nobody", () => Task.Delay(Seconds * 1000), null, null, host);
        }
        finally
        {
            await host.StopAsync(CancellationToken.None);
            host.Dispose();
            try { Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private async Task Measure(string name, Func<Task> run, CountingLink? tv = null, CountingLink? phone = null, OnlineGameHost? host = null)
    {
        var p = Process.GetCurrentProcess();
        p.Refresh();
        var cpu0 = p.TotalProcessorTime;
        long alloc0 = GC.GetTotalAllocatedBytes(false);
        int g0 = GC.CollectionCount(0), g1 = GC.CollectionCount(1), g2 = GC.CollectionCount(2);
        long ticks0 = host?.TickCount ?? 0;
        long tvm = tv?.Messages ?? 0, tvb = tv?.Bytes ?? 0, phm = phone?.Messages ?? 0;
        var sw = Stopwatch.StartNew();
        await run();
        double secs = sw.Elapsed.TotalSeconds;
        p.Refresh();
        double cpuMs = (p.TotalProcessorTime - cpu0).TotalMilliseconds;
        long alloc = GC.GetTotalAllocatedBytes(false) - alloc0;
        string phases = host is null ? "" : $", phase now {await host.Query(s => s.Phase)}";
        if (host is not null) phases += $", ticks {(host.TickCount - ticks0) / secs:0.0}/s, loop {host.LoopStats}";
        output.WriteLine($"{name}: CPU {cpuMs / secs * 60 / 1000:0.00} s/min ({100 * cpuMs / secs / 1000:0.00}% of a core), alloc {alloc / secs * 60 / 1e6:0.0} MB/min, " +
            $"GC gen0/1/2 {GC.CollectionCount(0) - g0}/{GC.CollectionCount(1) - g1}/{GC.CollectionCount(2) - g2}, working set {p.WorkingSet64 / 1e6:0} MB" +
            (tv is null ? "" : $", TV {(tv.Messages - tvm) / secs:0.0} msg/s {(tv.Bytes - tvb) / secs / 1000:0.0} kB/s") +
            (phone is null ? "" : $", phone {(phone.Messages - phm) / secs:0.0} msg/s") + phases);
    }

    private static string RepoRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "game", "data", "voices.json"))) return d.FullName;
        throw new DirectoryNotFoundException("repository root not found");
    }
}
