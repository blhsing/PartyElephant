using System.Collections.Concurrent;
using PartyElephant.Core.Broadcast;
using PartyElephant.Online.Hosts;

namespace PartyElephant.Online.Hosts.Tests;

/// <summary>A speech service stand-in: a tone as long as the line would be, at once (or whatever <see cref="Hook"/> says).</summary>
internal sealed class FakeRenderer : ISpeechRenderer
{
    private int _calls;
    public int Calls => _calls;
    public ConcurrentQueue<SpeechJob> Jobs { get; } = new();
    public Func<SpeechJob, CancellationToken, Task<RenderedSpeech?>>? Hook { get; set; }
    public bool Healthy { get; set; } = true;

    public Task<RenderedSpeech?> RenderAsync(SpeechJob job, CancellationToken ct)
    {
        Interlocked.Increment(ref _calls);
        Jobs.Enqueue(job);
        return Hook is { } h ? h(job, ct) : Task.FromResult<RenderedSpeech?>(Tone(SpeechCacheMath.EstimateSeconds(job.Lang, job.Text)));
    }

    public Task<bool> HealthAsync(CancellationToken ct) => Task.FromResult(Healthy);

    public static RenderedSpeech Tone(double seconds, int rate = 24000)
    {
        int n = (int)(seconds * rate);
        var pcm = new byte[n * 2];
        for (int i = 0; i < n; i++)
        {
            short s = (short)(3000 * Math.Sin(2 * Math.PI * 220 * i / rate));
            pcm[2 * i] = (byte)s;
            pcm[2 * i + 1] = (byte)(s >> 8);
        }
        return new RenderedSpeech(pcm, rate);
    }
}

/// <summary>A writer stand-in: always the same short exchange; remembers the last facts it was given.</summary>
internal sealed class FakeWriterModel(string json) : ITextModel
{
    private int _calls;
    public int Calls => _calls;
    public string? LastUser { get; private set; }
    public string SlotId => SlotIds.OpenAi;

    public Task<ModelReply> CompleteAsync(string system, string user, int maxOutputTokens, CancellationToken ct)
    {
        Interlocked.Increment(ref _calls);
        LastUser = user;
        return Task.FromResult(new ModelReply(json, ModelFailure.None, null, 5));
    }
}

internal sealed class FakeHistory : IHostsHistory
{
    public int Calls;
    public Task<PlayerRecord?> RecordAsync(string playerKey, string name, CancellationToken ct)
    {
        Interlocked.Increment(ref Calls);
        return Task.FromResult<PlayerRecord?>(new PlayerRecord { Name = name, GamesPlayed = 12, Wins = 3, Podiums = 5, BestRank = 1, BestRankField = 10 });
    }
}

internal static class Repo
{
    public static string Root { get; } = Find();

    private static string Find()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "game", "data", "voices.json"))) return d.FullName;
        throw new DirectoryNotFoundException("repository root (game/data/voices.json) not found");
    }

    public static string Voices => Path.Combine(Root, "game", "data", "voices.json");
    public static string Evergreen => Path.Combine(Root, "game", "data", "evergreen.json");

    public static string TempDir()
    {
        string d = Path.Combine(Path.GetTempPath(), "pe-hosts-" + Guid.NewGuid().ToString("N")[..10]);
        Directory.CreateDirectory(d);
        return d;
    }
}

/// <summary>The online hosts on a simulated clock, with a fake speech service.</summary>
internal sealed class Rig : IDisposable
{
    public string Dir { get; } = Repo.TempDir();
    public FakeRenderer Renderer { get; } = new();
    public OnlineHosts Hosts { get; }
    public List<(double At, HostsSay Say)> Said { get; } = [];
    public double Now { get; set; } = 100;
    /// <summary>Wait for each live render before the next tick (off for the deadline tests, whose renders hang on purpose).</summary>
    public bool Settle { get; set; } = true;

    public Rig(HostsSettings? settings = null, Func<ITextModel?>? writer = null, IHostsHistory? history = null, int seed = 7)
    {
        var opt = new HostsOptions { CacheDir = Dir, VoicesPath = Repo.Voices, EvergreenPath = Repo.Evergreen };
        Hosts = new OnlineHosts(opt, Renderer, history, writerFactory: writer ?? (() => null), seed: seed, clock: () => Now, prefetch: false);
        Hosts.Say += s => Said.Add((Now, s));
        Hosts.Configure(settings ?? new HostsSettings());
    }

    public static readonly string[] ZhNames = ["小明", "小華", "阿美", "志豪", "雅婷", "家豪", "怡君", "冠宇"];

    public void Roster(int humans = 8, int fillers = 0)
    {
        var list = new List<HostsPlayer>();
        for (int i = 0; i < humans; i++) list.Add(new HostsPlayer(i + 1, ZhNames[i], "tmc:9000" + i));
        for (int i = 0; i < fillers; i++) list.Add(new HostsPlayer(100 + i, "機器人" + ChineseNumber.From(i + 1), "", IsBot: true, Filler: true));
        Hosts.Roster(list, Now);
    }

    public async Task Run(double seconds, Action<double>? each = null, double dt = 1 / 30.0)
    {
        double end = Now + seconds;
        while (Now < end)
        {
            each?.Invoke(Now);
            Hosts.Tick(Now);
            if (Settle) await Hosts.PendingRenders(TimeSpan.FromSeconds(2));
            var t0 = DateTime.UtcNow;
            while (Hosts.WriterBusy && !Hosts.HasPosted && DateTime.UtcNow - t0 < TimeSpan.FromSeconds(3)) await Task.Delay(2);
            Now += dt;
        }
    }

    public void Dispose()
    {
        Hosts.Dispose();
        try { Directory.Delete(Dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
