using PartyElephant.Core.Broadcast;
using PartyElephant.Core.Minigames;
using PartyElephant.Online.Hosts;

namespace PartyElephant.Online.Hosts.Tests;

/// <summary>
/// The banter caps (2026-12-17: the online hosts bantered too much): during a round banter only after a quiet stretch of the game,
/// at most one exchange per gap, never over a pending event; a major event cuts banter; both hosts get about equal airtime.
/// </summary>
public class BanterCapsTests
{
    private static readonly BanterCaps Caps = new HostsSettings().Caps;

    /// <summary>A director on a simulated clock: every request is "spoken" at once for its estimated length.</summary>
    private sealed class Sim
    {
        public Director D { get; }
        public double Now = 100;
        public List<(double At, SpeechRequest Req)> Said { get; } = [];
        private (double Start, double End, SpeechRequest Req)? _cur;

        public Sim(BanterCaps caps, string game = "rally", int seed = 3)
        {
            var v = new LineValidator("zh-TW");
            v.SetRoster(Rig.ZhNames);
            D = new Director("zh-TW", new Random(seed), v) { Caps = caps, BanterSetting = BanterPool.Setting.Round };
            D.ResetGame(game, Now);
        }

        public bool Speaking => _cur is not null;

        public void Run(double seconds, Action<double>? each = null)
        {
            double end = Now + seconds;
            while (Now < end)
            {
                each?.Invoke(Now);
                if (_cur is { } c && Now >= c.End) { D.Spoken(c.Start, c.End - c.Start, c.Req.Seat); _cur = null; }      // heard when it ends
                var req = D.Poll(Now, Speaking, _cur?.Req.IsPlayByPlay == false, _cur?.Req.Kind == LineKind.Banter);
                if (req is not null)
                {
                    if (_cur is { } old) D.Spoken(old.Start, Now - old.Start, old.Req.Seat);       // cut: heard up to now
                    Said.Add((Now, req));
                    _cur = (Now, Now + Seconds(req), req);
                }
                Now += 0.1;
            }
        }

        private static double Seconds(SpeechRequest r) => SpeechCacheMath.EstimateSeconds("zh", r.Text);

        public void Major(string name = "小明", int player = 1) =>
            D.Push(new BroadcastEvent(D.GameId, "crash", 0, player, name, null, 0.85f), Now);

        /// <summary>The starts of banter exchanges: a banter line after anything else or after a pause.</summary>
        public List<double> ExchangeStarts()
        {
            var starts = new List<double>();
            for (int i = 0; i < Said.Count; i++)
                if (Said[i].Req.Kind == LineKind.Banter && (i == 0 || Said[i - 1].Req.Kind != LineKind.Banter || Said[i].At - Said[i - 1].At > 15)) starts.Add(Said[i].At);
            return starts;
        }
    }

    [Fact]
    public void Banter_is_suppressed_while_events_keep_coming_and_starts_after_a_quiet_stretch()
    {
        var sim = new Sim(Caps);
        double next = sim.Now;
        int k = 0;
        sim.Run(120, now => { if (now >= next) { next += 7; sim.Major(Rig.ZhNames[k % 4], k++ % 4 + 1); } });
        Assert.DoesNotContain(sim.Said, s => s.Req.Kind == LineKind.Banter);
        Assert.Contains(sim.Said, s => s.Req.Kind == LineKind.Call);

        // the burst is over: banter only once the game has been quiet for the cap
        double lastEvent = next - 7;
        sim.Run(40);
        var first = sim.Said.FirstOrDefault(s => s.Req.Kind == LineKind.Banter);
        Assert.NotNull(first.Req);
        Assert.True(first.At - lastEvent >= Caps.PlayQuietSeconds - 0.01, $"banter {first.At - lastEvent:0.0} s after the last event");
    }

    [Fact]
    public void A_burst_of_routine_events_counts_as_notable()
    {
        var sim = new Sim(Caps);
        var rng = new Random(5);
        // a busy pack: an overtake every half second for a minute (routine, mostly not called one by one)
        double next = sim.Now;
        sim.Run(60, now => { if (now >= next) { next += 0.5; sim.D.Push(new BroadcastEvent("rally", "overtake", 0, rng.Next(1, 9), Rig.ZhNames[rng.Next(8)], null, 0.3f), now); } });
        Assert.DoesNotContain(sim.Said, s => s.Req.Kind == LineKind.Banter);
    }

    [Fact]
    public void At_most_one_banter_exchange_per_gap_in_a_quiet_game()
    {
        var sim = new Sim(Caps);
        sim.Run(600);
        var starts = sim.ExchangeStarts();
        Assert.InRange(starts.Count, 3, (int)(600 / Caps.PlayGapSeconds) + 1);
        for (int i = 1; i < starts.Count; i++)
            Assert.True(starts[i] - starts[i - 1] >= Caps.PlayGapSeconds, $"exchanges {starts[i] - starts[i - 1]:0.0} s apart");
        // and without the caps (the party laptop's pacing) the same quiet game is talked through much more
        var free = new Sim(BanterCaps.None);
        free.Run(600);
        int capped = sim.Said.Count(s => s.Req.Kind == LineKind.Banter), uncapped = free.Said.Count(s => s.Req.Kind == LineKind.Banter);
        Assert.True(uncapped > capped * 2, $"{uncapped} banter lines uncapped, {capped} capped");
    }

    [Fact]
    public void A_major_event_cuts_the_banter_and_drops_the_rest_of_the_exchange()
    {
        foreach (bool capped in new[] { true, false })
        {
            var sim = new Sim(capped ? Caps : BanterCaps.None, seed: 11);
            // quiet until banter starts, then a big crash a moment into its first line
            sim.Run(120, now => { });
            int at = sim.Said.FindIndex(s => s.Req.Kind == LineKind.Banter);
            Assert.True(at >= 0);
            var sim2 = new Sim(capped ? Caps : BanterCaps.None, seed: 11);
            double bang = sim.Said[at].At + 0.5;
            bool pushed = false;
            sim2.Run(sim.Said[at].At - sim2.Now + 12, now => { if (!pushed && now >= bang) { pushed = true; sim2.Major(); } });
            var call = sim2.Said.FirstOrDefault(s => s.Req.Kind == LineKind.Call && s.At >= bang);
            if (capped)
            {
                Assert.NotNull(call.Req);
                Assert.True(call.Req.Interrupt, "the call cuts the banter");
                Assert.True(call.At - bang < Director.StaleSeconds, $"called {call.At - bang:0.0} s after the event");
                Assert.DoesNotContain(sim2.Said, s => s.Req.Kind == LineKind.Banter && s.At > call.At && s.At < call.At + 8);   // the rest of the exchange is gone
            }
            else Assert.Null(call.Req);         // the laptop's pacing: a major call waits behind the exchange and goes stale
        }
    }

    [Fact]
    public void Banter_never_starts_over_a_pending_event()
    {
        var sim = new Sim(Caps);
        sim.Run(Caps.PlayQuietSeconds - 0.15);         // banter is due in a moment
        Assert.Empty(sim.Said);
        sim.Major();
        sim.Run(Caps.PlayQuietSeconds);
        Assert.Equal(LineKind.Call, sim.Said[0].Req.Kind);
        Assert.DoesNotContain(sim.Said, s => s.Req.Kind == LineKind.Banter);
    }

    [Fact]
    public void Both_hosts_get_about_equal_airtime()
    {
        var sim = new Sim(Caps);
        var rng = new Random(9);
        double next = sim.Now;
        sim.Run(900, now => { if (now >= next) { next += rng.Next(4, 30); sim.Major(Rig.ZhNames[rng.Next(8)], rng.Next(1, 9)); } });
        double pbp = sim.D.Air.Seconds(HostSeat.PlayByPlay), col = sim.D.Air.Seconds(HostSeat.Colour);
        Assert.True(pbp > 0 && col > 0);
        Assert.True(Math.Abs(pbp - col) <= 0.2 * (pbp + col), $"play-by-play {pbp:0} s, colour {col:0} s");
    }

    // ------------------------------------------------------------------ the online hosts

    /// <summary>A writer stand-in with a different exchange each time (the writer's memory rejects a repeat).</summary>
    private sealed class CyclingWriterModel : ITextModel
    {
        private static readonly (string A, string B)[] Lines =
        [
            ("這一局大家都很拚！", "對啊，每個人都想拿冠軍！"), ("轉盤轉得好快喔！", "站穩一點才不會掉下去！"),
            ("今天的手感好像都不錯。", "練習有差，看得出來！"), ("最後誰會留下來呢？", "我猜是最冷靜的那一位。"),
            ("場上好安靜，大家都在專心。", "暴風雨前的寧靜啦！"), ("這個遊戲很考驗耐心。", "急不得，慢慢來比較快。"),
            ("有人已經開始緊張了。", "看手機的手都在抖！"), ("下一輪會更刺激嗎？", "一定會，越後面越精彩！"),
        ];
        private int _calls;
        public int Calls => _calls;
        public string SlotId => SlotIds.OpenAi;

        public Task<ModelReply> CompleteAsync(string system, string user, int maxOutputTokens, CancellationToken ct)
        {
            var (a, b) = Lines[(Interlocked.Increment(ref _calls) - 1) % Lines.Length];
            return Task.FromResult(new ModelReply($$"""{"lines":[{"who":"pbp","text":"{{a}}"},{"who":"colour","text":"{{b}}"}]}""", ModelFailure.None, null, 5));
        }
    }

    private static async Task<Rig> QuietRound(HostsSettings settings, Func<ITextModel?>? writer = null, double seconds = 300)
    {
        var rig = new Rig(settings, writer);
        rig.Roster(4, fillers: 4);
        rig.Hosts.Phase(HostsPhase.Lobby, rig.Now);
        rig.Hosts.RoundStarted("trapdoor", rig.Now);
        await rig.Run(seconds);
        return rig;
    }

    private static List<double> Starts(Rig rig, string source)
    {
        var lines = rig.Said.Where(s => s.Say.Source == source).ToList();
        var starts = new List<double>();
        for (int i = 0; i < lines.Count; i++) if (i == 0 || lines[i].At - lines[i - 1].At > 15) starts.Add(lines[i].At);
        return starts;
    }

    [Fact]
    public async Task The_online_hosts_banter_at_most_once_per_gap_and_tag_their_lines()
    {
        using var rig = await QuietRound(new HostsSettings());
        Assert.All(rig.Said, s => Assert.NotNull(s.Say.Source));
        var starts = Starts(rig, HostsLineSource.Banter);
        Assert.NotEmpty(starts);
        for (int i = 1; i < starts.Count; i++) Assert.True(starts[i] - starts[i - 1] >= HostsSettings.DefaultBanterGap - 0.1, $"{starts[i] - starts[i - 1]:0.0} s");
        // the admin's caps are taken: a shorter gap lets more banter in
        using var chatty = await QuietRound(new HostsSettings(BanterGapSeconds: 20, BanterQuietSeconds: 5));
        Assert.True(Starts(chatty, HostsLineSource.Banter).Count > starts.Count);
    }

    [Fact]
    public async Task The_writers_banter_follows_the_same_caps()
    {
        var model = new CyclingWriterModel();
        using var rig = await QuietRound(new HostsSettings(WriterEnabled: true), () => model);
        var starts = Starts(rig, HostsLineSource.WriterBanter);
        Assert.NotEmpty(starts);
        Assert.InRange(starts.Count, 1, (int)(300 / HostsSettings.DefaultBanterGap) + 1);
        for (int i = 1; i < starts.Count; i++) Assert.True(starts[i] - starts[i - 1] >= HostsSettings.DefaultBanterGap - 0.1, $"{starts[i] - starts[i - 1]:0.0} s");
        Assert.True(model.Calls <= 2 * starts.Count + 3, $"{model.Calls} writer calls for {starts.Count} exchanges");      // not asked over and over
    }

    [Fact]
    public async Task The_lobby_welcomes_players_with_their_records_and_trivia_is_rare_and_never_repeated()
    {
        using var rig = new Rig(history: new FakeHistory());
        rig.Hosts.Phase(HostsPhase.Lobby, rig.Now);
        rig.Roster(2);
        await rig.Run(15 * 60);
        var said = rig.Said.Select(s => s.Say).ToList();
        Assert.Contains(said, s => s.Source == HostsLineSource.Welcome && s.Text.Contains("歡迎") && s.Text.Contains(Rig.ZhNames[0]));
        Assert.Contains(said, s => s.Source is HostsLineSource.Welcome or HostsLineSource.Record && s.Text.Contains("冠軍"));    // FakeHistory: 3 wins
        var openers = rig.Said.Where(s => s.Say.Source == HostsLineSource.Evergreen).Select(s => s.Say.Text).Where(t => t.Length > 20).ToList();
        Assert.Equal(openers.Count, openers.Distinct().Count());
        Assert.InRange(openers.Count, 1, (int)(15 * 60 / HostsSettings.DefaultTriviaGap) + 1);
        // chatter in the lobby is spaced out: real silences
        var chatter = rig.Said.Where(s => !HostsLineSource.IsGame(s.Say.Source)).ToList();
        double talk = rig.Said.Sum(s => s.Say.Ms / 1000.0);
        Assert.True(talk / (15 * 60) < 0.2, $"talk share {talk / (15 * 60):0.00}");
        Assert.True(chatter.Count / 2.0 <= 15 * 60 / HostsSettings.DefaultLobbyChatGap + 2, $"{chatter.Count} chatter lines");
    }

    [Fact]
    public async Task The_game_is_introduced_in_practice_and_nothing_of_the_lobby_is_said_after_the_start()
    {
        using var rig = new Rig();
        rig.Roster(4);
        rig.Hosts.Phase(HostsPhase.Lobby, rig.Now, "pop");          // its practice
        await rig.Run(20);
        Assert.Contains(rig.Said, s => s.Say.Source == HostsLineSource.Intro);
        int before = rig.Said.Count;
        rig.Hosts.Phase(HostsPhase.Countdown, rig.Now, "pop");
        await rig.Run(3);
        Assert.Equal(before, rig.Said.Count(s => s.Say.Source != HostsLineSource.Call));     // not introduced twice
        rig.Hosts.RoundStarted("pop", rig.Now);
        int start = rig.Said.Count;
        await rig.Run(30);
        Assert.DoesNotContain(rig.Said.Skip(start), s => s.Say.Source is HostsLineSource.Intro or HostsLineSource.Welcome or HostsLineSource.Evergreen);
    }

    [Fact]
    public void Record_lines_spell_numbers_out_in_Chinese()
    {
        var r = new PlayerRecord { Name = "小明", GamesPlayed = 12, Wins = 3, Podiums = 5, BestRank = 1, BestRankField = 10 };
        var zh = OnlineHosts.RecordLine("zh-TW", "小明", r)!;
        Assert.Contains("十二", zh);
        Assert.Contains("三次冠軍", zh);
        Assert.DoesNotMatch("[0-9A-Za-z]", zh);
        Assert.Equal("Amy has 3 wins in 12 games so far. One to watch!", OnlineHosts.RecordLine("en", "Amy", r));
        Assert.Contains("2nd", OnlineHosts.RecordLine("en", "Amy", r with { Wins = 0, Podiums = 0, BestRank = 2 }));
        Assert.Null(OnlineHosts.RecordLine("en", "Amy", new PlayerRecord { Name = "Amy" }));
    }
}
