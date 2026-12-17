using PartyElephant.Core.Broadcast;
using PartyElephant.Core.Minigames;
using PartyElephant.Online.Hosts;

namespace PartyElephant.Online.Hosts.Tests;

public class PacingTests
{
    /// <summary>A busy Rally: an overtake every half second, a big crash every three, a boost now and then, for 90 seconds.</summary>
    private static async Task<Rig> BusyRace(int seconds = 90)
    {
        var rig = new Rig();
        rig.Roster(6, fillers: 2);
        rig.Hosts.Phase(HostsPhase.Lobby, rig.Now);
        rig.Hosts.Phase(HostsPhase.Countdown, rig.Now, "rally");
        await rig.Run(3);
        rig.Hosts.RoundStarted("rally", rig.Now);
        var rng = new Random(3);
        int tick = 0;
        double nextOvertake = rig.Now + 0.5, nextCrash = rig.Now + 3;
        await rig.Run(seconds, now =>
        {
            tick += 2;
            var ev = new List<FrameEvent>();
            if (now >= nextOvertake) { nextOvertake += 0.5; ev.Add(new FrameEvent(tick, "overtake", rng.Next(1, 9), rng.Next(1, 8))); }
            if (now >= nextCrash) { nextCrash += 3; ev.Add(new FrameEvent(tick, "crash", rng.Next(1, 9), 16f)); }
            if (tick % 90 == 0) ev.Add(new FrameEvent(tick, "boost", rng.Next(1, 9), 3f));
            rig.Hosts.Frame("rally", tick, ev, now);
        });
        return rig;
    }

    [Fact]
    public async Task TheStartIsCalledFirstAndLinesNeverOverlap()
    {
        using var rig = await BusyRace();
        var said = rig.Said.Where(s => s.Say.Lang == "zh-TW").ToList();
        Assert.True(said.Count >= 8, $"only {said.Count} lines");
        // the countdown's "up next" moment comes first; the start call cuts into it (after an interrupt phrase)
        var starts = TemplateLines.Candidates("zh-TW", "rally", "start");
        Assert.Contains(said.Take(3), s => starts.Any(t => s.Say.Text.EndsWith(t, StringComparison.Ordinal)));
        for (int i = 1; i < said.Count; i++)
        {
            var (at, prev) = said[i - 1];
            if (said[i].Say.Cut) continue;           // a key call may cut banter
            Assert.True(said[i].At >= at + prev.Ms / 1000.0 - 1e-6, $"line {i} starts at {said[i].At:0.00} before line {i - 1} ends ({at:0.00} + {prev.Ms} ms)");
            Assert.NotEqual(prev.Text, said[i].Say.Text);
        }
    }

    [Fact]
    public async Task TheTalkBudgetLeavesSilenceAndMostEventsAreNotCalled()
    {
        using var rig = await BusyRace();
        var said = rig.Said.Select(s => (Start: s.At, End: s.At + s.Say.Ms / 1000.0)).ToList();
        // a cut line ends where the next one starts
        for (int i = 0; i + 1 < said.Count; i++) if (said[i + 1].Start < said[i].End) said[i] = (said[i].Start, said[i + 1].Start);
        double first = said[0].Start, last = said[^1].End;
        for (double w = first; w + Airtime.Window <= last; w += 1)
        {
            double talk = said.Sum(s => Math.Max(0, Math.Min(s.End, w + Airtime.Window) - Math.Max(s.Start, w)));
            Assert.True(talk / Airtime.Window <= Director.KeyBudget + 0.12, $"talk share {talk / Airtime.Window:0.00} in the window from {w:0}");
        }
        int events = 90 * 2 + 30;
        int calls = rig.Said.Count(s => s.Say.Seat is "pbp" or "col");
        Assert.True(calls < events / 3, $"{calls} lines for {events} events");
    }

    [Fact]
    public async Task BothHostsTakeTurns()
    {
        using var rig = await BusyRace();
        int pbp = rig.Said.Count(s => s.Say.Seat == "pbp"), col = rig.Said.Count(s => s.Say.Seat == "col");
        Assert.True(pbp > 0 && col > 0, $"pbp {pbp}, colour {col}");
        Assert.True(Math.Abs(pbp - col) <= Math.Max(3, (pbp + col) / 2), $"pbp {pbp}, colour {col}");
    }

    [Fact]
    public async Task VoiceOffSaysNothingAndSendsNothing()
    {
        using var rig = new Rig(new HostsSettings(VoiceEnabled: false));
        rig.Roster(4);
        rig.Hosts.Phase(HostsPhase.Lobby, rig.Now);
        rig.Hosts.RoundStarted("rally", rig.Now);
        await rig.Run(20, now => rig.Hosts.Frame("rally", (int)(now * 60), [new FrameEvent((int)(now * 60), "crash", 1, 16f)], now));
        Assert.Empty(rig.Said);
        Assert.Equal(0, rig.Renderer.Calls);
    }

    [Fact]
    public async Task EachLanguageHasItsOwnHosts()
    {
        using var rig = new Rig(new HostsSettings(Languages: ["zh-TW", "en"]));
        rig.Roster(4);
        rig.Hosts.Phase(HostsPhase.Lobby, rig.Now);
        rig.Hosts.RoundStarted("pop", rig.Now);
        await rig.Run(8);
        Assert.Contains(rig.Said, s => s.Say.Lang == "zh-TW" && TemplateLines.Candidates("zh-TW", "pop", "start").Contains(s.Say.Text));
        Assert.Contains(rig.Said, s => s.Say.Lang == "en" && TemplateLines.Candidates("en", "pop", "start").Contains(s.Say.Text));
    }

    [Fact]
    public async Task TheRankingScreenNamesTheWinnerAndThePodiumTheChampion()
    {
        using var rig = new Rig();
        rig.Roster(4);
        rig.Hosts.Phase(HostsPhase.Lobby, rig.Now);
        rig.Hosts.RoundStarted("sizzle", rig.Now);
        await rig.Run(5);
        var places = Enumerable.Range(0, 4).Select(i => new HostsStanding(i + 1, Rig.ZhNames[i], i + 1, 10 - 2 * i)).ToList();
        rig.Hosts.RoundFinished(new HostsRound("sizzle", 1, places, places, 12), rig.Now);
        int before = rig.Said.Count;
        await rig.Run(12);
        Assert.Contains(rig.Said.Skip(before), s => s.Say.Text.Contains(Rig.ZhNames[0]));

        rig.Hosts.RotationFinished(places, rig.Now);
        before = rig.Said.Count;
        await rig.Run(30);
        var podium = rig.Said.Skip(before).Select(s => s.Say.Text).ToList();
        Assert.Contains(podium, t => t.Contains("冠軍") && t.Contains(Rig.ZhNames[0]));
        Assert.Contains(podium, t => t.Contains(Rig.ZhNames[2]));
    }
}

public class DeadlineTests
{
    /// <summary>Starts a Rally whose start line renders at once; lines naming 小明 take <paramref name="namedDelay"/> (null = never).</summary>
    private static async Task<Rig> Start(TimeSpan? namedDelay)
    {
        var rig = new Rig();
        rig.Renderer.Hook = async (job, ct) =>
        {
            if (job.Text.Contains("小明"))
            {
                if (namedDelay is not { } d) { await Task.Delay(Timeout.Infinite, ct); return null; }
                await Task.Delay(d, ct);
            }
            return FakeRenderer.Tone(SpeechCacheMath.EstimateSeconds(job.Lang, job.Text));
        };
        rig.Roster(2);
        rig.Hosts.Phase(HostsPhase.Lobby, rig.Now);
        rig.Hosts.RoundStarted("rally", rig.Now);
        // the start call, then a short pause (before the hosts' own banter would begin)
        for (int i = 0; i < 100 && rig.Said.Count == 0; i++) await rig.Run(0.1);
        Assert.NotEmpty(rig.Said);
        await rig.Run(rig.Said[0].Say.Ms / 1000.0 + 0.6);
        return rig;
    }

    /// <summary>小明 wins the race: a key call ("{name} crosses the line!").</summary>
    private static void Finish(Rig rig) => rig.Hosts.Frame("rally", 5000, [new FrameEvent(5000, "finish", 1, 1f)], rig.Now);

    private static async Task CacheNameless(Rig rig, string kind)
    {
        var ch = rig.Hosts.Channels.Single();
        foreach (var t in TemplateLines.Candidates("zh-TW", "rally", kind).Where(t => t.Contains("{name}")))
            foreach (var seat in Enum.GetValues<HostSeat>())
                foreach (var level in Enum.GetValues<Delivery>())
                    Assert.NotNull(await rig.Hosts.Clips.GetAsync(rig.Hosts.Job(ch, seat, level, t.Replace("{name}", "某位玩家"))!));
    }

    [Fact]
    public async Task ANamedLineRenderedInTimeIsSaidWithTheName()
    {
        using var rig = await Start(TimeSpan.FromMilliseconds(150));
        int before = rig.Said.Count;
        Finish(rig);
        await rig.Run(3);
        Assert.Contains(rig.Said.Skip(before), s => s.Say.Text.Contains("小明"));
        Assert.Equal(0, rig.Hosts.Counts.FellBack);
    }

    [Fact]
    public async Task ALateNamedCallFallsBackToItsCachedNamelessVariant()
    {
        using var rig = await Start(null);
        await CacheNameless(rig, "finish");
        rig.Settle = false;
        int before = rig.Said.Count;
        double pushed = rig.Now;
        Finish(rig);
        await rig.Run(4);
        var line = Assert.Single(rig.Said.Skip(before), s => s.Say.Text.Contains("某位玩家"));
        Assert.DoesNotContain("小明", line.Say.Text);
        Assert.True(line.At >= pushed + rig.Hosts.Options.CallDeadline - 0.1, $"said at {line.At - pushed:0.00} s, before the deadline");
        Assert.Equal(1, rig.Hosts.Counts.FellBack);
    }

    [Fact]
    public async Task ALateNamedCallWithoutACachedVariantIsSkipped()
    {
        using var rig = await Start(null);
        rig.Settle = false;
        int before = rig.Said.Count, skipped = rig.Hosts.Counts.Skipped;
        Finish(rig);
        await rig.Run(rig.Hosts.Options.CallDeadline + 0.5);
        Assert.DoesNotContain(rig.Said.Skip(before), s => s.Say.Text.Contains("小明") || s.Say.Text.Contains("某位玩家"));
        Assert.True(rig.Hosts.Counts.Skipped > skipped);
    }

    [Fact]
    public async Task ClipsAreServedByIdOnly()
    {
        using var rig = await Start(TimeSpan.Zero);
        var first = rig.Said[0].Say;
        var clip = rig.Hosts.TryGetClip(first.Clip);
        Assert.NotNull(clip);
        Assert.True(File.Exists(clip!.Path));
        Assert.Null(rig.Hosts.TryGetClip("../../secrets"));
        Assert.Null(rig.Hosts.TryGetClip(new string('0', 64)));
    }
}

public class WriterToggleTests
{
    private const string Exchange = """{"lines":[{"who":"pbp","text":"今天大家都來練習了，氣氛好熱鬧！"},{"who":"colour","text":"對啊，尾牙前先熱身一下準沒錯！"}]}""";

    private static async Task<(Rig Rig, FakeWriterModel Model, FakeHistory History)> Lobby(bool writer)
    {
        var model = new FakeWriterModel(Exchange);
        var history = new FakeHistory();
        var rig = new Rig(new HostsSettings(WriterEnabled: writer), () => model, history);
        rig.Roster(3, fillers: 2);
        rig.Hosts.Phase(HostsPhase.Lobby, rig.Now);
        await rig.Run(60);
        return (rig, model, history);
    }

    [Fact]
    public async Task WriterOffByDefaultTheHostsUseCannedLinesAndNeverCallIt()
    {
        Assert.False(new HostsSettings().WriterEnabled);
        var (rig, model, history) = await Lobby(writer: false);
        using var _ = rig;
        Assert.Equal(0, model.Calls);
        Assert.Equal(3, history.Calls);                  // the store's records (local) are read for the welcome lines, the humans only
        Assert.NotEmpty(rig.Said);                       // welcomes, records, canned banter or trivia fill the lobby
        Assert.DoesNotContain(rig.Said, s => s.Say.Text.StartsWith("今天大家都來練習了"));
        Assert.Equal("off", rig.Hosts.Health().Writer);
    }

    [Fact]
    public async Task WriterOnBringsGeneratedBanterWithThePlayersRecords()
    {
        var (rig, model, history) = await Lobby(writer: true);
        using var _ = rig;
        Assert.True(model.Calls > 0);
        Assert.Equal(3, history.Calls);                  // the humans only, never the filler bots
        Assert.Contains(rig.Said, s => s.Say.Text == "今天大家都來練習了，氣氛好熱鬧！");
        Assert.Contains("小明", model.LastUser);
        Assert.DoesNotContain("機器人", model.LastUser);
    }

    [Fact]
    public async Task SwitchingTheWriterOffStopsItAtOnce()
    {
        var (rig, model, _) = await Lobby(writer: true);
        using var __ = rig;
        rig.Hosts.Configure(new HostsSettings(WriterEnabled: false));
        int calls = model.Calls;
        await rig.Run(60);
        Assert.Equal(calls, model.Calls);
    }
}
