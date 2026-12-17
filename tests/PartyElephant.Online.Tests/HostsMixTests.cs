using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PartyElephant.Core;
using PartyElephant.Core.Broadcast;
using PartyElephant.Online.Auth;
using PartyElephant.Online.Hosting;
using PartyElephant.Online.Hosts;
using PartyElephant.Online.Store;
using Xunit.Abstractions;

namespace PartyElephant.Online.Tests;

/// <summary>A speech service stand-in for the measurements: a silent clip as long as the line would be, at once (nothing is sent anywhere).</summary>
internal sealed class SilentRenderer : ISpeechRenderer
{
    public int Calls;
    public Task<RenderedSpeech?> RenderAsync(SpeechJob job, CancellationToken ct)
    {
        Interlocked.Increment(ref Calls);
        int n = (int)(SpeechCacheMath.EstimateSeconds(job.Lang, job.Text) * 8000);
        return Task.FromResult<RenderedSpeech?>(new RenderedSpeech(new byte[n * 2], 8000));
    }
    public Task<bool> HealthAsync(CancellationToken ct) => Task.FromResult(true);
}

/// <summary>One line the hosts said in the measured session: when, on which screen, what it was.</summary>
internal sealed record MixLine(double At, string Phase, string Game, HostsSay Say)
{
    public double End => At + Say.Ms / 1000.0;
    public string Source => Say.Source ?? "?";
}

/// <summary>
/// A scripted perpetual session with the real online hosts (fake speech, simulated clock): the loop of <see cref="OnlineGameHost"/>
/// with its sims and filler bots, three dev-account phones that join one after the other and play with random input, and every
/// line the hosts say logged with the screen it was said on and what it was (<see cref="HostsLineSource"/>).
/// </summary>
internal sealed class HostsMixSession : IDisposable
{
    public const double Step = 0.1;      // six loop ticks
    public double Now { get; private set; }
    public OnlineHosts Hosts { get; }
    public OnlineGameHost Host { get; }
    public PlayerStore Store { get; }
    public List<MixLine> Lines { get; } = [];
    public List<(double At, string Phase, string Game)> Phases { get; } = [];
    private readonly string _dir;
    private readonly List<(string Conn, RecordingLink Link, string Name)> _phones = [];
    private readonly Random _rng = new(11);
    private int _seq;

    public HostsMixSession(HostsSettings settings, string onlineSettingsJson = """{"minPlayers": 8, "practiceCapSeconds": 45, "podiumSeconds": 20}""")
    {
        _dir = TestPaths.NewDataDir();
        File.WriteAllText(Path.Combine(_dir, "online-settings.json"), onlineSettingsJson);
        var data = new OnlineDataStore(_dir);
        Store = new PlayerStore(data.DatabasePath);
        string root = RepoRoot();
        var opt = new HostsOptions
        {
            CacheDir = Path.Combine(_dir, "speech"), VoicesPath = Path.Combine(root, "game", "data", "voices.json"),
            EvergreenPath = Path.Combine(root, "game", "data", "evergreen.json"),
        };
        Hosts = new OnlineHosts(opt, new SilentRenderer(), Store, writerFactory: () => null, seed: 5, clock: () => Now, prefetch: false);
        var bridge = new OnlineHostsBridge(Hosts, () => Now);
        var options = Options.Create(new OnlineOptions { DataDir = _dir, RunLoop = false, Fresh = true, RequireTmcAuth = true, Seed = 1234 });
        Host = new OnlineGameHost(options, data, Store, bridge, NullLogger<OnlineGameHost>.Instance);
        Hosts.Configure(settings);
        Hosts.Say += s => Lines.Add(new MixLine(Now, PhaseName(), Game(), s));
    }

    private static string RepoRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "game", "data", "voices.json"))) return d.FullName;
        throw new DirectoryNotFoundException("repository root not found");
    }

    public string PhaseName() => Host.Session.Phase switch
    {
        Phase.Lobby or Phase.Finished => "lobby",
        Phase.Pick => "pick",
        Phase.Practice => "practice",
        Phase.Countdown => "intro",
        Phase.Playing => "playing",
        Phase.RoundResults => "results",
        Phase.Podium => "podium",
        var p => p.ToString().ToLowerInvariant(),
    };

    private string Game()
    {
        var st = Host.Session.State;
        return st.RoundIndex >= 0 && st.RoundIndex < st.Order.Count ? st.Order[st.RoundIndex] : "";
    }

    public void Join(string employeeId, string name)
    {
        var link = new RecordingLink();
        var conn = Host.Connect(link, new OnlineConnInfo(OnlineRole.Phone, "127.0.0.1", "test", new TmcIdentity(employeeId, name)))!;
        Host.OnMessage(conn, JsonDocument.Parse($$"""{"t":"hello","playerKey":"k{{employeeId}}","avatarId":"elf_0{{_phones.Count + 1}}","lang":"zh-TW"}""").RootElement);
        _phones.Add((conn, link, name));
    }

    /// <summary>Runs the loop for <paramref name="seconds"/> of simulated time; the phones play with random input and ready up in practice.</summary>
    public async Task Run(double seconds, Action<HostsMixSession>? each = null)
    {
        double end = Now + seconds;
        while (Now < end)
        {
            each?.Invoke(this);
            foreach (var (conn, link, _) in _phones)
            {
                link.Sent.Clear();
                var ph = Host.Session.Phase;
                if (ph == Phase.Practice && _rng.NextDouble() < 0.004) Send(conn, """{"t":"ready","ready":true}""");
                if (ph == Phase.Pick && _rng.NextDouble() < 0.01) Send(conn, """{"t":"pick","ready":true}""");
                if (ph is Phase.Playing or Phase.Practice && _rng.NextDouble() < 0.3)
                {
                    float sx = (float)(_rng.NextDouble() * 2 - 1), sy = (float)(_rng.NextDouble() * 2 - 1);
                    int b = _rng.NextDouble() < 0.3 ? 1 << _rng.Next(5) : 0;
                    Send(conn, $$"""{"t":"in","seq":{{++_seq}},"sx":{{sx:0.00}},"sy":{{sy:0.00}},"b":{{b}}}""");
                }
            }
            Host.Step(6);
            await Hosts.PendingRenders(TimeSpan.FromSeconds(2));
            Now += Step;
            string p = PhaseName(), g = Game();
            if (Phases.Count == 0 || Phases[^1].Phase != p || Phases[^1].Game != g) Phases.Add((Now, p, g));
        }
    }

    private void Send(string conn, string json) => Host.OnMessage(conn, JsonDocument.Parse(json).RootElement);

    public void Dispose()
    {
        Host.Dispose();
        Hosts.Dispose();
        try { Directory.Delete(_dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    // ------------------------------------------------------------------ the report

    /// <summary>Seconds spent on each screen.</summary>
    public Dictionary<string, double> PhaseSeconds()
    {
        var d = new Dictionary<string, double>();
        for (int i = 0; i < Phases.Count; i++)
        {
            double end = i + 1 < Phases.Count ? Phases[i + 1].At : Now;
            d[Phases[i].Phase] = d.GetValueOrDefault(Phases[i].Phase) + end - Phases[i].At;
        }
        return d;
    }

    /// <summary>Banter exchanges: runs of banter lines (canned, writer, trivia) with less than four seconds between them.</summary>
    public static int Exchanges(IEnumerable<MixLine> lines)
    {
        int n = 0;
        MixLine? prev = null;
        foreach (var l in lines)
        {
            bool banter = !HostsLineSource.IsGame(l.Source);
            if (banter && (prev is null || HostsLineSource.IsGame(prev.Source) || l.At - prev.End > 4)) n++;
            prev = l;
        }
        return n;
    }

    public string Report(string title)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"=== {title}: {Now / 60:0.0} min simulated, {Lines.Count} lines ===");
        var secs = PhaseSeconds();
        string[] order = ["lobby", "pick", "practice", "intro", "playing", "results", "podium"];
        string[] sources = [HostsLineSource.Call, HostsLineSource.Reaction, HostsLineSource.Summary, HostsLineSource.Intro, HostsLineSource.Welcome,
            HostsLineSource.Record, HostsLineSource.Standings, HostsLineSource.Banter, HostsLineSource.WriterBanter, HostsLineSource.Evergreen];
        sb.AppendLine("phase     min   lines  /min  game%  exch  exch/min  talk%  gap(med/min s)  " + string.Join(" ", sources.Select(s => s[..Math.Min(5, s.Length)].PadLeft(5))));
        foreach (var ph in order.Where(secs.ContainsKey).Append("ALL"))
        {
            var ls = ph == "ALL" ? Lines : Lines.Where(l => l.Phase == ph).ToList();
            double s = ph == "ALL" ? Now : secs[ph];
            int game = ls.Count(l => HostsLineSource.IsGame(l.Source));
            int ex = Exchanges(ls);
            double talk = ls.Sum(l => l.Say.Ms / 1000.0);
            var gaps = ls.Zip(ls.Skip(1), (a, b) => b.At - a.End).Where(g => g > -0.01 && g < 60).OrderBy(g => g).ToList();
            string gap = gaps.Count == 0 ? "-" : $"{gaps[gaps.Count / 2]:0.0}/{gaps[0]:0.0}";
            sb.AppendLine($"{ph,-8} {s / 60,4:0.0} {ls.Count,6} {ls.Count / Math.Max(s / 60, 1e-9),5:0.0} {(ls.Count == 0 ? 0 : 100.0 * game / ls.Count),5:0}% {ex,5} {ex / Math.Max(s / 60, 1e-9),8:0.00} {100 * talk / Math.Max(s, 1e-9),5:0}%  {gap,14}  "
                + string.Join(" ", sources.Select(src => ls.Count(l => l.Source == src).ToString().PadLeft(5))));
        }
        double pbp = Lines.Where(l => l.Say.Seat == "pbp").Sum(l => l.Say.Ms) / 1000.0, col = Lines.Where(l => l.Say.Seat == "col").Sum(l => l.Say.Ms) / 1000.0;
        sb.AppendLine($"airtime: play-by-play {pbp:0} s ({Lines.Count(l => l.Say.Seat == "pbp")} lines), colour {col:0} s ({Lines.Count(l => l.Say.Seat == "col")} lines)");
        var evergreen = Lines.Where(l => l.Source == HostsLineSource.Evergreen).GroupBy(l => l.Say.Text).Where(g => g.Count() > 1).ToList();
        sb.AppendLine($"evergreen lines {Lines.Count(l => l.Source == HostsLineSource.Evergreen)}, repeated texts {evergreen.Count}");
        // the timeline: a letter per line in each minute
        sb.AppendLine("timeline (C call, R reaction, S summary, I intro, W welcome, P record, T standings, b banter, w writer, e evergreen; | = screen change):");
        int minutes = (int)Math.Ceiling(Now / 60);
        for (int m = 0; m < minutes; m++)
        {
            var row = new StringBuilder();
            var events = Lines.Where(l => l.At >= m * 60 && l.At < (m + 1) * 60).Select(l => (l.At, Tag: Letter(l.Source)))
                .Concat(Phases.Where(p => p.At >= m * 60 && p.At < (m + 1) * 60).Select(p => (p.At, Tag: "|" + p.Phase[..3] + (p.Game.Length > 0 && p.Phase == "playing" ? ":" + p.Game : "") + " ")))
                .OrderBy(x => x.At);
            foreach (var (_, tag) in events) row.Append(tag);
            sb.AppendLine($"  {m,2}: {row}");
        }
        return sb.ToString();
    }

    private static string Letter(string s) => s switch
    {
        HostsLineSource.Call => "C", HostsLineSource.Reaction => "R", HostsLineSource.Summary => "S", HostsLineSource.Intro => "I",
        HostsLineSource.Welcome => "W", HostsLineSource.Record => "P", HostsLineSource.Standings => "T", HostsLineSource.Banter => "b",
        HostsLineSource.WriterBanter => "w", HostsLineSource.Evergreen => "e", _ => "?",
    };

    /// <summary>The lines with their times, for the detailed log.</summary>
    public string Transcript() =>
        string.Join("\n", Lines.Select(l => $"{l.At,7:0.0} {l.Phase,-8} {l.Game,-8} {l.Say.Seat,-3} {l.Source,-9} {l.Say.Ms / 1000.0,4:0.0}s {(l.Say.Cut ? "CUT " : "")}{l.Say.Text}"));
}

public class HostsMixTests(ITestOutputHelper output)
{
    /// <summary>A scripted perpetual session (one rotation of all six games and the start of the next): three phones join one after the other.</summary>
    internal static async Task<HostsMixSession> Session(HostsSettings settings, double minutes = 20)
    {
        var s = new HostsMixSession(settings);
        // two of them played before: their records are in the store
        var past = DateTimeOffset.Now.AddDays(-2);
        s.Store.UpsertPlayer("100002", "李美華");
        s.Store.UpsertPlayer("100003", "陳志豪");
        s.Store.RecordRotation("seed", 1, past, past.AddMinutes(15), ["rally", "pop"], 8,
            [new RotationEntry("100002", 1, 40, 2), new RotationEntry("100003", 3, 25, 2)]);
        s.Join("100001", "王小明");
        await s.Run(25);
        s.Join("100002", "李美華");
        await s.Run(40);
        s.Join("100003", "陳志豪");
        await s.Run(minutes * 60 - 65);
        return s;
    }

    /// <summary>The measurement (writes the report and the transcript to the test output and to <c>%TEMP%\pe-hosts-mix-*.txt</c>).</summary>
    [Fact]
    public async Task Measure_the_hosts_mix_over_a_perpetual_session()
    {
        using var s = await Session(new HostsSettings());
        string report = s.Report("online hosts, writer off");
        output.WriteLine(report);
        string path = Path.Combine(Path.GetTempPath(), $"pe-hosts-mix-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
        File.WriteAllText(path, report + "\n" + s.Transcript());
        output.WriteLine("written to " + path);
        output.WriteLine(s.Transcript());
        Assert.NotEmpty(s.Lines);

        // the targets (2026-12-17): during play the lines follow the game, banter at most about once a minute
        var play = s.Lines.Where(l => l.Phase == "playing").ToList();
        double playMinutes = s.PhaseSeconds()["playing"] / 60;
        Assert.True(play.Count(l => HostsLineSource.IsGame(l.Source)) >= 0.7 * play.Count, "most lines in play are about the game");
        Assert.True(HostsMixSession.Exchanges(play) <= playMinutes, $"{HostsMixSession.Exchanges(play)} banter exchanges in {playMinutes:0.0} min of play");
        // nothing of the lobby once a game is on, never the same trivia twice, both hosts heard about as much
        Assert.DoesNotContain(play, l => l.Source is HostsLineSource.Intro or HostsLineSource.Welcome or HostsLineSource.Evergreen);
        var trivia = s.Lines.Where(l => l.Source == HostsLineSource.Evergreen && l.Say.Text.Length > 20).Select(l => l.Say.Text).ToList();
        Assert.Equal(trivia.Count, trivia.Distinct().Count());
        double pbp = s.Lines.Where(l => l.Say.Seat == "pbp").Sum(l => l.Say.Ms), col = s.Lines.Where(l => l.Say.Seat == "col").Sum(l => l.Say.Ms);
        Assert.True(Math.Abs(pbp - col) <= 0.2 * (pbp + col), $"play-by-play {pbp / 1000:0} s, colour {col / 1000:0} s");
        // the players who came in are welcomed (the regulars with their record)
        Assert.Contains(s.Lines, l => l.Source == HostsLineSource.Welcome && l.Say.Text.Contains("李美華"));
    }
}
