using System.Collections.Concurrent;
using PartyElephant.Core.Broadcast;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Online.Hosts;

/// <summary>The store's record of a player, for the writer's player-record talk (filler bots are never asked for).</summary>
public interface IHostsHistory
{
    Task<PlayerRecord?> RecordAsync(string playerKey, string name, CancellationToken ct);
}

/// <summary>
/// The online room's hosts (<see cref="IOnlineHosts"/>): one <see cref="HostsChannel"/> per commentary language, each with
/// the party's <see cref="Director"/> pacing and canned lines (<see cref="TemplateLines"/>, <see cref="BanterPool"/>, the
/// <see cref="RankingLines"/> and <see cref="PodiumShow"/> of the show, <see cref="EvergreenBank"/> trivia in the lobby). Speech
/// comes from the Qwen3-TTS service through <see cref="SpeechClips"/> (cached Opus clips; named lines live with a deadline).
/// The paid writer (<see cref="HostsSettings.WriterEnabled"/>, off by default) adds generated banter with the players' records.
/// </summary>
public sealed class OnlineHosts : IOnlineHosts
{

    private static readonly Dictionary<string, (string Zh, string En)> GameNames = new()
    {
        ["sizzle"] = ("滋滋骰子牛", "Sizzle Cube"), ["glide"] = ("滑翔學園", "Glide Academy"), ["trapdoor"] = ("陷阱轉轉樂", "Trapdoor Twirl"),
        ["bumper"] = ("碰碰大亂鬥", "Bumper Bash"), ["rally"] = ("叮噹飆車", "Jingle Rally"), ["pop"] = ("叮噹爆爆樂", "Jingle Pop"),
    };

    private static readonly string[] TriviaLeadZh = ["小知識時間！", "跟大家分享一個冷知識：", "你知道嗎？"];
    private static readonly string[] TriviaLeadEn = ["Fun fact time!", "Here's one for you:", "Did you know?"];
    private static readonly string[] TriviaReplyZh = ["真的假的！我都不知道。", "長知識了！", "這個我要記下來！", "哇，這個可以拿去考同事！"];
    private static readonly string[] TriviaReplyEn = ["No way, I never knew that!", "Learn something new every day!", "I'm writing that one down!", "That's one to quiz the office with!"];

    private readonly HostsOptions _opt;
    private readonly VoiceCatalogue _cat;
    private readonly EvergreenBank _evergreen;
    private readonly ISpeechRenderer _renderer;
    private readonly IHostsHistory? _history;
    private readonly Func<ITextModel?> _writerFactory;
    private readonly HttpClient? _writerHttp;
    private readonly Random _rng;
    private readonly Dictionary<string, HostsChannel> _channels = new();
    private readonly ConcurrentQueue<Action<double>> _posted = new();
    private readonly HashSet<string> _prefetchedCommon = new();
    private readonly PlayJudge _judge = new("");
    private readonly Dictionary<string, PlayerRecord> _records = new(StringComparer.Ordinal);
    private readonly HashSet<string> _asked = new(StringComparer.Ordinal);
    private readonly Dictionary<int, List<(int Round, string Game, int Place)>> _results = new();
    private Dictionary<int, int>? _ranksBefore;
    private Dictionary<int, (int Rank, int Points)> _standing = new();
    private List<HostsPlayer> _roster = [];
    private string _gameId = "";
    private int _lastTick = -1;
    private HostsPhase _phase = HostsPhase.Idle;
    private ITextModel? _writer;
    private bool _writerMade;
    private string _prefetchKey = "";
    private int _said, _skipped, _fellBack;
    // the lobby talk: who came in (welcomed once while people are online), whose record was mentioned this rotation, the game introduced
    private readonly HashSet<string> _greeted = new(StringComparer.Ordinal);
    private readonly List<(HostsPlayer Player, double At)> _joined = [];
    private readonly HashSet<string> _recordSaid = new(StringComparer.Ordinal);
    private string _introGame = "";
    private double _lastWelcome = double.NegativeInfinity;

    /// <summary>A welcome waits this long after a join (so a few people coming in together are welcomed together, and their records are in), and welcomes are this far apart.</summary>
    public const double WelcomeDelay = 1.5, WelcomeGap = 20;

    /// <summary>The writer is asked this many seconds before the caps would let its banter start (its answer takes a moment).</summary>
    public const double WriterLead = 6;

    public OnlineHosts(HostsOptions options, ISpeechRenderer? renderer = null, IHostsHistory? history = null,
        VoiceCatalogue? catalogue = null, EvergreenBank? evergreen = null, Func<ITextModel?>? writerFactory = null,
        int? seed = null, Func<double>? clock = null, bool prefetch = true, Action<string>? log = null, HttpClient? speechHttp = null)
    {
        _opt = options;
        _cat = catalogue ?? VoiceCatalogue.Load(options.VoicesPath);
        _evergreen = evergreen ?? (File.Exists(options.EvergreenPath) ? EvergreenBank.Load(options.EvergreenPath) : EvergreenBank.Empty);
        // speechHttp: the host's "tts" client (on Azure the intranet bridge's, whose aiservices end adds the key). Without one
        // the speech service is on the internal network: always direct, never through the machine's proxy settings (a service
        // account may inherit WinINet auto-detection, which would send these calls to the outbound proxy)
        if (speechHttp is not null) speechHttp.Timeout = Timeout.InfiniteTimeSpan;   // each render has its own deadline
        _renderer = renderer ?? new HttpSpeechRenderer(
            speechHttp ?? new HttpClient(new SocketsHttpHandler { UseProxy = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) }) { Timeout = Timeout.InfiniteTimeSpan },
            new Uri(options.TtsUrl), options.TtsKey, new ReferenceClips(options.RefsDir));
        _history = history;
        if (writerFactory is null) { _writerHttp = options.WriterHttp(); writerFactory = () => options.WriterModelFor(_writerHttp); }
        _writerFactory = writerFactory;
        _rng = seed is { } s ? new Random(s) : new Random();
        Clips = new SpeechClips(new OnlineClipCache(options.CacheDir, options.CacheMaxBytes), _renderer, clock);
        PrefetchOn = prefetch;
        if (log is not null)
            Clips.OnFailure = n => { if (n == 1 || n % 50 == 0) log($"speech render failed ({n} so far, {Clips.Rendered} ok): {_renderer.LastError ?? "unknown"}"); };
        // only voices whose reference clips were shipped can be cloned: a chosen voice without them gives way to the seat's default
        string? Usable(string? id) => id is not null && _renderer.HasVoice(id) ? id : null;
        PlayByPlay = _cat.Resolve(HostSeat.PlayByPlay, Usable(options.PlayByPlayVoice), Usable(options.ColourVoice));
        Colour = _cat.Resolve(HostSeat.Colour, Usable(options.ColourVoice), PlayByPlay.Id);
        Configure(new HostsSettings());
    }

    public event Action<HostsSay>? Say;
    public HostsSettings Settings { get; private set; } = new();
    internal HostsOptions Options => _opt;
    internal SpeechClips Clips { get; }
    public HostVoice PlayByPlay { get; }
    public HostVoice Colour { get; }
    private bool PrefetchOn { get; }

    /// <summary>The roster's names (longest first), as the lines name them.</summary>
    internal IReadOnlyList<string> Names { get; private set; } = [];

    internal IEnumerable<HostsChannel> Channels => _channels.Values;

    /// <summary>Every live render a line waits for (tests await it, so simulated time does not race the thread pool).</summary>
    internal Task PendingRenders(TimeSpan max) =>
        Task.WhenAny(Task.WhenAll(_channels.Values.Select(c => c.PendingRender).OfType<Task>()), Task.Delay(max));

    /// <summary>Waits until the writer results posted from the thread pool are in (tests).</summary>
    internal bool HasPosted => !_posted.IsEmpty;
    internal bool WriterBusy => _channels.Values.Any(c => c.WriterInFlight);

    // ------------------------------------------------------------------ settings

    public void Configure(HostsSettings settings)
    {
        Settings = settings;
        var langs = settings.Langs;
        foreach (var gone in _channels.Keys.Where(l => !langs.Contains(l)).ToList()) _channels.Remove(gone);
        foreach (var l in langs)
            if (!_channels.ContainsKey(l))
            {
                var ch = new HostsChannel(l, new Random(_rng.Next()));
                ch.Validator.SetRoster(_roster.Select(p => p.Name));
                if (_gameId.Length > 0) ch.Director.ResetGame(_gameId, 0);
                _channels[l] = ch;
            }
        foreach (var ch in _channels.Values) ch.Director.Caps = settings.Caps;
        Clips.PrefetchEnabled = settings.VoiceEnabled && PrefetchOn;
        if (!settings.VoiceEnabled) { Clips.ClearPrefetch(); foreach (var ch in _channels.Values) ch.Hush(0); }
        else { PrefetchCommon(); _prefetchKey = ""; PrefetchRoster(); }
        RefreshRecords();
    }

    // ------------------------------------------------------------------ the room

    public void Roster(IReadOnlyList<HostsPlayer> players, double now)
    {
        _roster = players.Where(p => !string.IsNullOrWhiteSpace(p.Name)).ToList();
        Names = _roster.Select(p => p.Name.Trim()).Where(n => n.Length > 0).Distinct(StringComparer.Ordinal).OrderByDescending(n => n.Length).ToList();
        foreach (var ch in _channels.Values) ch.Validator.SetRoster(Names);
        // the humans who just came in are welcomed (once while people are online), filler bots never
        foreach (var p in _roster.Where(p => !p.IsBot && !p.Filler))
            if (_greeted.Add(GreetKey(p))) _joined.Add((p, now));
        PrefetchRoster();
        RefreshRecords();
    }

    private static string GreetKey(HostsPlayer p) => p.PlayerKey.Length > 0 ? p.PlayerKey : "name:" + p.Name.Trim();

    public void Phase(HostsPhase phase, double now, string? gameId = null)
    {
        if (phase != _phase)
        {
            var was = _phase;
            _phase = phase;
            if (phase is HostsPhase.Results or HostsPhase.Podium or HostsPhase.Idle || (phase == HostsPhase.Lobby && was == HostsPhase.Podium))
                foreach (var ch in _channels.Values) ch.Hush(now);       // a scene cut: the race talk is over
            if (phase != HostsPhase.Podium) foreach (var ch in _channels.Values) ch.Podium = null;
            if (phase == HostsPhase.Idle) ForgetSession();
            if (was == HostsPhase.Podium) _recordSaid.Clear();         // a new rotation: the regulars' records may come up again
        }
        // "up next": once per round, when its kart pick or practice begins (the countdown is too short: the start call would cut it)
        if (phase is HostsPhase.Lobby or HostsPhase.Countdown && gameId is not null && gameId != _introGame && Settings.VoiceEnabled)
        {
            _introGame = gameId;
            if (gameId != _gameId) { _gameId = gameId; PrefetchRoster(); }
            foreach (var ch in _channels.Values) BeforeGame(ch, gameId, now);
        }
    }

    /// <summary>Nobody is online any more: the next people in are welcomed again, and the trivia starts over.</summary>
    private void ForgetSession()
    {
        _greeted.Clear();
        _joined.Clear();
        _recordSaid.Clear();
        _introGame = "";
        foreach (var ch in _channels.Values) { ch.TriviaUsed.Clear(); ch.LastTriviaAt = double.NegativeInfinity; }
    }

    public void RoundStarted(string gameId, double now)
    {
        _gameId = gameId;
        _introGame = "";
        _lastTick = -1;
        _judge.Reset(gameId);
        _phase = HostsPhase.Playing;
        foreach (var ch in _channels.Values)
        {
            ch.Queue.Clear();           // what was left of the lobby talk ("up next", a welcome) is stale once the game is on
            ch.Epoch++;
            ch.Director.ResetGame(gameId, now);
            if (Settings.VoiceEnabled) ch.Director.Push(EventFeed.Start(gameId, 0), now);
        }
        PrefetchRoster();
    }

    public void Frame(string gameId, int tick, IReadOnlyList<FrameEvent> events, double now)
    {
        if (gameId != _gameId || _phase != HostsPhase.Playing) return;
        var fresh = events.Where(e => e.K is not null && e.T > _lastTick).OrderBy(e => e.T).ToList();
        if (fresh.Count == 0 && !_judge.Waiting) return;
        if (fresh.Count > 0) _lastTick = fresh[^1].T;
        var plays = _judge.Feed(fresh, tick);
        if (!Settings.VoiceEnabled) return;
        foreach (var ch in _channels.Values)
        {
            foreach (var e in fresh)
                if (EventFeed.From(gameId, e, NameOf) is { } be) ch.Director.Push(be, now);
            foreach (var p in plays)
            {
                string? item = p.ItemId < 0 ? null : PlayNames.Of(ch.Lang, gameId, p.ItemId, p.IsTalent);
                ch.Director.Push(PlayJudge.ToEvent(gameId, p, NameOf, item), now);
            }
        }
    }

    private string? NameOf(int id) => _roster.FirstOrDefault(p => p.Id == id)?.Name;

    public void RoundFinished(HostsRound round, double now)
    {
        _phase = HostsPhase.Results;
        foreach (var p in round.Placements)
        {
            if (!_results.TryGetValue(p.PlayerId, out var list)) _results[p.PlayerId] = list = [];
            list.Add((round.Round, round.GameId, p.Rank));
        }
        var before = _ranksBefore;
        _ranksBefore = round.Standings.Where(s => s.Rank > 0).ToDictionary(s => s.PlayerId, s => s.Rank);
        _standing = round.Standings.ToDictionary(s => s.PlayerId, s => (s.Rank, s.Points));
        var winner = round.Placements.Where(p => p.Rank == 1).OrderBy(p => p.PlayerId).FirstOrDefault();
        foreach (var ch in _channels.Values)
        {
            ch.Hush(now);
            if (winner is null || !Settings.VoiceEnabled) continue;
            ch.Director.Observe(EventFeed.Winner(round.GameId, 0, winner.PlayerId, winner.Name), now);
            var rows = round.Standings.Where(s => s.Rank > 0).Select(s => new StandingRow(s.PlayerId, s.Name, s.Rank, s.Points)).ToList();
            var lines = RankingLines.Plan(ch.Lang, winner.Name, GameName(round.GameId, ch.Lang), rows, before,
                round.ScreenSeconds, ch.Director.Air.Lead(), _rng);
            ch.Queue.AddMoment(new MomentPlan(MomentKind.RoundResult, lines, [], false, 0, Math.Max(1, round.ScreenSeconds), "round result",
                new Dictionary<string, object?>()), now, false);
        }
    }

    public void RotationFinished(IReadOnlyList<HostsStanding> ranking, double now)
    {
        _phase = HostsPhase.Podium;
        int field = ranking.Count;
        foreach (var ch in _channels.Values)
        {
            ch.Hush(now);
            if (!Settings.VoiceEnabled) continue;
            var top = ranking.Where(r => r.Rank is >= 1 and <= 3).OrderBy(r => r.Rank)
                .Select(r => new PodiumEntry(r.Rank, r.Name, PodiumShow.Stat(ch.Lang, _results.GetValueOrDefault(r.PlayerId) ?? [], field, null, r.Points,
                    g => GameName(g, ch.Lang) ?? g))).ToList();
            if (top.Count == 0) continue;
            ch.Podium = new PodiumShow(ch.Lang, top, ch.Director.Air.Lead(), _rng);
            ch.PodiumNextReveal = 3;
        }
        // a new rotation starts from scratch
        _results.Clear();
        _ranksBefore = null;
        _standing = new();
    }

    // ------------------------------------------------------------------ every tick

    public void Tick(double now)
    {
        while (_posted.TryDequeue(out var a)) a(now);
        foreach (var ch in _channels.Values) ch.Resolve(now, this);
        if (!Settings.VoiceEnabled || _phase == HostsPhase.Idle) return;
        foreach (var ch in _channels.Values) ChannelTick(ch, now);
    }

    private void ChannelTick(HostsChannel ch, double now)
    {
        var d = ch.Director;
        bool speaking = ch.Speaking;
        d.UseWriter = WriterUsable(ch, now);
        d.BanterOn = _phase is HostsPhase.Lobby or HostsPhase.Playing;
        d.BanterSetting = _phase == HostsPhase.Playing ? BanterPool.Setting.Round : BanterPool.Setting.Between;
        // a banter exchange half spoken does not hold a call back: a major event cuts it (BanterCaps.MajorCutsBanter)
        d.QueueBusy = ch.Queue.MomentBusy;
        if (!speaking && _phase == HostsPhase.Lobby) LobbyTalk(ch, now);
        var req = d.Poll(now, speaking, ch.SpeakingBanter, ch.SpeakingChatter);
        if (req is not null)
        {
            if (req.IsPlayByPlay) ch.Queue.Interrupted();
            ch.Start(req, now, this);
            return;
        }
        if (_phase == HostsPhase.Podium && ch.Podium is { } show)
        {
            // the browser podium reveals each place once the hosts have built up to it
            while (ch.PodiumNextReveal >= 1 && !show.HoldsReveal(ch.PodiumNextReveal, now)) show.Revealed(ch.PodiumNextReveal--, now);
            if (show.Next(now, speaking) is { } pl) { SayQueued(ch, pl, now, LineKind.Moment, HostsLineSource.Standings); return; }
        }
        if (ch.Queue.Next(now, speaking, d.WantsBanter(now, speaking)) is { } line)
        {
            SayQueued(ch, line, now, ch.Queue.LastKind == LineQueue.ItemKind.Moment ? LineKind.Moment : LineKind.Banter, SourceOfTag(ch.Queue.LastTag));
            return;
        }
        MaybeWriteBanter(ch, now);
    }

    private void SayQueued(HostsChannel ch, BanterLine line, double now, LineKind kind, string source)
    {
        if (!ch.Validator.Check(line.Text, playByPlay: false).Ok) { _skipped++; return; }
        ch.Director.Remember(line.Text);
        if (source is HostsLineSource.Banter or HostsLineSource.WriterBanter or HostsLineSource.Evergreen or HostsLineSource.Record)
            ch.Director.NoteBanter(now);        // chatter of the caller's own counts towards the director's caps
        ch.Start(new SpeechRequest(line.Seat, line.Text, line.Delivery ?? Delivery.Lively, false) { CreatedAt = now, Laugh = line.Laugh, Kind = kind }, now, this, source);
    }

    // the queue's item tags: the moments' FactsName, or the tag given with AddBanter
    internal const string TriviaTag = "trivia", WriterTag = "writer", WelcomeTag = "player joins", RecordTag = "record";

    private static string SourceOfTag(string tag) => tag switch
    {
        TriviaTag => HostsLineSource.Evergreen,
        WriterTag => HostsLineSource.WriterBanter,
        WelcomeTag => HostsLineSource.Welcome,
        RecordTag => HostsLineSource.Record,
        "before a minigame" => HostsLineSource.Intro,
        "round result" => HostsLineSource.Standings,
        "banter" => HostsLineSource.Banter,
        _ => HostsLineSource.Standings,
    };

    /// <summary>
    /// The lobby, kart pick and practice talk (light and infrequent, about the room): who just came in (with their record when
    /// they have one), then within the lobby cap (<see cref="HostsSettings.LobbyChatGapSeconds"/>) a present player's record, or
    /// now and then (<see cref="HostsSettings.TriviaGapSeconds"/>, without the writer) a piece of evergreen trivia never said
    /// before while people have been online. Otherwise the director's own short exchange, under the same cap.
    /// </summary>
    private void LobbyTalk(HostsChannel ch, double now)
    {
        var d = ch.Director;
        if (ch.Queue.Count > 0) return;
        Welcome(ch, now);
        if (ch.Queue.Count > 0 || !d.BanterAllowed(now, false)) return;
        if (RecordChat(ch, now) || d.UseWriter) return;
        Trivia(ch, now);
    }

    /// <summary>The players who came in a moment ago (still here) are welcomed together; with a record, the other host mentions it.</summary>
    private void Welcome(HostsChannel ch, double now)
    {
        _joined.RemoveAll(j => !_roster.Any(p => GreetKey(p) == GreetKey(j.Player)));
        if (_joined.Count == 0 || now - _joined[0].At < WelcomeDelay || now - _lastWelcome < WelcomeGap) return;
        if (ch.Director.Air.Silence(now) < Director.CallSilence) return;
        var who = _joined.Take(3).Select(j => j.Player).ToList();
        _joined.RemoveRange(0, who.Count);
        _lastWelcome = now;
        foreach (var c in _channels.Values)
        {
            var plan = MomentPlans.Plan(new Moment(MomentKind.Welcome, who.Select(p => p.Name.Trim()).ToList()), c.Lang, PartySetup.None, null, _rng);
            var rec = who.Select(p => (p, Line: RecordOf(p) is { } r ? RecordLine(c.Lang, p.Name.Trim(), r) : null)).FirstOrDefault(x => x.Line is not null);
            if (rec.Line is not null)
            {
                _recordSaid.Add(GreetKey(rec.p));
                plan = plan with { Fallback = [new BanterLine(HostSeat.Colour, rec.Line, Delivery.Lively)] };
            }
            plan = MomentPlans.Orient(plan, c.Director.Air.Lead());
            c.Queue.AddMoment(plan with { Writer = false }, now, false);
        }
    }

    private PlayerRecord? RecordOf(HostsPlayer p) => !p.IsBot && p.PlayerKey.Length > 0 ? _records.GetValueOrDefault(p.PlayerKey) : null;

    /// <summary>Lobby chatter about a player in the room: their record (once a rotation each).</summary>
    private bool RecordChat(HostsChannel ch, double now)
    {
        foreach (var p in _roster.Where(p => !p.IsBot && !p.Filler && !_recordSaid.Contains(GreetKey(p))))
        {
            if (RecordOf(p) is not { } r || RecordLine(ch.Lang, p.Name.Trim(), r) is not { } text || !ch.Validator.Check(text, false).Ok) continue;
            _recordSaid.Add(GreetKey(p));
            ch.Queue.AddMoment(new MomentPlan(MomentKind.Welcome, [new BanterLine(ch.Director.Air.Lead(), text, Delivery.Lively)], [], false, 0, 20,
                RecordTag, new Dictionary<string, object?>()), now, false);
            ch.Director.NoteBanter(now);
            return true;
        }
        return false;
    }

    /// <summary>One line on a player's record from the store (null when there is nothing to say). Chinese lines spell numbers out.</summary>
    internal static string? RecordLine(string lang, string name, PlayerRecord r)
    {
        if (r.GamesPlayed <= 0) return null;
        bool en = lang == "en";
        string N(int n) => en ? n.ToString(System.Globalization.CultureInfo.InvariantCulture) : ChineseNumber.From(n);
        static string Ord(int n) => n + (n % 100 is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });
        if (r.Wins > 0)
            return en ? $"{name} has {N(r.Wins)} {(r.Wins == 1 ? "win" : "wins")} in {N(r.GamesPlayed)} {(r.GamesPlayed == 1 ? "game" : "games")} so far. One to watch!"
                      : $"{name}已經玩了{N(r.GamesPlayed)}場，拿過{N(r.Wins)}次冠軍，大家要小心！";
        if (r.Podiums > 0)
            return en ? $"{name} has made the top three {N(r.Podiums)} {(r.Podiums == 1 ? "time" : "times")} so far. Can they win one tonight?"
                      : $"{name}已經上過{N(r.Podiums)}次前三名，今天能不能拿下冠軍？";
        if (r.BestRank > 0)
            return en ? $"{name}'s best so far is {Ord(r.BestRank)} place. Time to beat it!" : $"{name}目前最好的成績是第{N(r.BestRank)}名，今天來挑戰看看！";
        return en ? $"{name} has played {N(r.GamesPlayed)} games with us already!" : $"{name}已經跟我們玩了{N(r.GamesPlayed)}場了！";
    }

    /// <summary>Now and then a host shares a piece of evergreen trivia and the other reacts; never the same fact twice while people have been online.</summary>
    private void Trivia(HostsChannel ch, double now)
    {
        var d = ch.Director;
        if (now - ch.LastTriviaAt < Settings.TriviaGapSeconds) return;
        var facts = _evergreen.Eligible(ch.Lang, DateTimeOffset.Now).Where(f => !ch.TriviaUsed.Contains(f.Text)).ToList();
        if (facts.Count == 0) return;
        bool en = ch.Lang == "en";
        foreach (var f in facts.OrderBy(_ => _rng.Next()).Take(4))
        {
            ch.TriviaUsed.Add(f.Text);
            string open = (en ? TriviaLeadEn[_rng.Next(TriviaLeadEn.Length)] + " " : TriviaLeadZh[_rng.Next(TriviaLeadZh.Length)]) + f.Text;
            if (!ch.Validator.Check(open, false).Ok) continue;
            var replies = en ? TriviaReplyEn : TriviaReplyZh;
            int ri = _rng.Next(replies.Length);
            if (ri == ch.LastTriviaReply) ri = (ri + 1) % replies.Length;
            ch.LastTriviaReply = ri;
            ch.LastTriviaAt = now;
            var lead = d.Air.Lead();
            ch.Queue.AddMoment(new MomentPlan(MomentKind.Welcome, [new BanterLine(lead, open), new BanterLine(Airtime.Other(lead), replies[ri])], [], false, 0, 30,
                TriviaTag, new Dictionary<string, object?>()), now, false);
            d.NoteBanter(now);
            return;
        }
    }

    private void BeforeGame(HostsChannel ch, string gameId, double now)
    {
        var plan = MomentPlans.Plan(new Moment(MomentKind.BeforeGame, [], gameId, GameName(gameId, ch.Lang)), ch.Lang, PartySetup.None,
            FactsSheet.DaysToChristmas(DateTimeOffset.Now), _rng);
        plan = MomentPlans.Orient(plan, ch.Director.Air.Lead());
        bool writer = WriterUsable(ch, now) && Writer() is not null;
        int token = ch.Queue.AddMoment(plan, now, writer);
        if (token != 0) RunWriter(ch, Facts(ch, plan.FactsName, plan.Facts, gameId), plan.WaitSeconds + 1, (r, _) => ch.Queue.Settle(token, r.Ok ? r.Lines : null));
    }

    // ------------------------------------------------------------------ speech

    internal SpeechJob? Job(HostsChannel ch, HostSeat seat, Delivery level, string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 400) return null;
        var voice = seat == HostSeat.PlayByPlay ? PlayByPlay : Colour;
        string key = ClipKey.Compute(voice.Id, level, ch.SvcLang, text, ClipKey.VoiceVersion(_cat, voice, level, ch.SvcLang));
        return new SpeechJob(key, voice.Id, level, ch.SvcLang, text);
    }

    /// <summary>The line with every player's name replaced by "a player" (what the director says for an unknown name).</summary>
    internal string Nameless(HostsChannel ch, string text)
    {
        bool en = ch.Lang == "en";
        string generic = en ? "a player" : "某位玩家";
        foreach (var n in Names) text = text.Replace(n, generic, StringComparison.Ordinal);
        if (en && text.StartsWith(generic, StringComparison.Ordinal)) text = "A" + text[1..];
        return text;
    }

    internal void Emit(HostsSay say)
    {
        _said++;
        try { Say?.Invoke(say); } catch (Exception) { /* a failing listener never stops the loop */ }
    }

    internal void Skipped() => _skipped++;
    internal void FellBack() => _fellBack++;

    public ClipRef? TryGetClip(string clipId) => ClipKey.IsValid(clipId) ? Clips.Cache.TryGet(clipId) : null;

    public async Task<bool> CheckSpeechAsync(CancellationToken ct)
    {
        bool ok = await _renderer.HealthAsync(ct).ConfigureAwait(false);
        if (ok) Clips.ServiceBack();
        return ok;
    }

    public HostsHealth Health()
    {
        string tts = !Settings.VoiceEnabled ? "off" : !Clips.ServiceUsable ? "down" : Clips.LastOk switch { true => "up", false => "failing", null => "unknown" };
        string writer = !Settings.WriterEnabled ? "off" : !_opt.WriterConfigured && !_writerMade ? "not configured"
            : _channels.Values.Any(c => c.WriterFailures > 0) ? "failing" : "on";
        return new HostsHealth(Settings.VoiceEnabled, Settings.WriterEnabled, Settings.Langs, tts, !string.IsNullOrEmpty(_opt.TtsKey) || _opt.TtsKeyOnBridge,
            Clips.Cache.Count, Clips.Cache.TotalBytes, Clips.Rendered, Clips.Failed, Clips.PrefetchWaiting, writer, _said, _skipped,
            Clips.LastOk == false ? _renderer.LastError : null);
    }

    /// <summary>Lines said, skipped (no clip in time) and said as their nameless variant, for the tests and the stats.</summary>
    public (int Said, int Skipped, int FellBack) Counts => (_said, _skipped, _fellBack);

    // ------------------------------------------------------------------ prefetch

    /// <summary>The name-free lines of every game, once per language: the generic calls with "a player", tips, banter, trivia, the show's build-ups.</summary>
    private void PrefetchCommon()
    {
        if (!PrefetchOn) return;
        foreach (var ch in _channels.Values)
        {
            if (!_prefetchedCommon.Add(ch.Lang)) continue;
            var jobs = new List<(SpeechJob, double)>();
            void Add(HostSeat seat, Delivery level, string text, double pri)
            {
                if (ch.Validator.Check(text, false).Ok && Job(ch, seat, level, text) is { } j) jobs.Add((j, pri));
            }
            foreach (var game in GameNames.Keys)
            {
                foreach (var item in PrefetchPlanner.Plan(Input(ch, game, [], PlayByPlay, Colour)).Items) jobs.Add((ItemJob(item), item.Priority / 10));
                foreach (var item in PrefetchPlanner.Plan(Input(ch, game, [], Colour, PlayByPlay)).Items) jobs.Add((ItemJob(item), item.Priority / 20));
                string generic = ch.Lang == "en" ? "a player" : "某位玩家";
                foreach (string kind in EventFeed.Kinds(game).Append("winner").Distinct())
                    foreach (var t in TemplateLines.Candidates(ch.Lang, game, kind).Where(t => t.Contains("{name}") && !t.Contains("{item}")))
                        foreach (var seat in new[] { HostSeat.PlayByPlay, HostSeat.Colour })
                            foreach (var level in new[] { Delivery.Shouting, Delivery.Lively })
                            {
                                string text = t.Replace("{name}", generic);
                                if (ch.Lang == "en" && text.StartsWith(generic, StringComparison.Ordinal)) text = "A" + text[1..];
                                Add(seat, level, text, 0.5);
                            }
            }
            foreach (var ex in BanterPool.Exchanges(ch.Lang, "", BanterPool.Setting.Between))
                foreach (var l in ex)
                    foreach (var seat in new[] { HostSeat.PlayByPlay, HostSeat.Colour }) Add(seat, Delivery.Lively, l.Text, 0.3);
            foreach (var r in ch.Lang == "en" ? TriviaReplyEn : TriviaReplyZh)
                foreach (var seat in new[] { HostSeat.PlayByPlay, HostSeat.Colour }) Add(seat, Delivery.Lively, r, 0.2);
            Clips.Prefetch(jobs);
        }
    }

    /// <summary>The current game's lines with this roster's names (both hosts may call), best first.</summary>
    private void PrefetchRoster()
    {
        if (!PrefetchOn || !Settings.VoiceEnabled || _gameId.Length == 0) return;
        var humans = _roster.Where(p => !p.IsBot).Select(p => p.Name).Concat(_roster.Where(p => p.IsBot).Select(p => p.Name)).ToList();
        string key = _gameId + "|" + string.Join("\n", humans) + "|" + string.Join(",", _channels.Keys);
        if (key == _prefetchKey) return;
        _prefetchKey = key;
        var jobs = new List<(SpeechJob, double)>();
        foreach (var ch in _channels.Values)
        {
            foreach (var item in PrefetchPlanner.Plan(Input(ch, _gameId, humans, PlayByPlay, Colour)).Items) jobs.Add((ItemJob(item), item.Priority + 100));
            foreach (var item in PrefetchPlanner.Plan(Input(ch, _gameId, humans, Colour, PlayByPlay)).Items) jobs.Add((ItemJob(item), item.Priority * 0.8 + 100));
        }
        Clips.Prefetch(jobs);
    }

    private PrefetchInput Input(HostsChannel ch, string game, IReadOnlyList<string> names, HostVoice first, HostVoice second) =>
        new(_cat, first, second, ch.Lang, game, GameName(game, ch.Lang), names, PartySetup.None, null, PartyMoments: false);

    private static SpeechJob ItemJob(PrefetchItem i) => new(i.Key, i.VoiceId, i.Level, i.Lang, i.Text);

    internal static string? GameName(string? gameId, string lang) =>
        gameId is not null && GameNames.TryGetValue(gameId, out var n) ? (lang == "en" ? n.En : n.Zh) : null;

    // ------------------------------------------------------------------ the paid writer

    private ITextModel? Writer()
    {
        if (!_writerMade) { _writerMade = true; _writer = _writerFactory(); }
        return _writer;
    }

    private bool WriterUsable(HostsChannel ch, double now) => Settings.WriterEnabled && now >= ch.WriterBackoffUntil && Writer() is not null;

    private void MaybeWriteBanter(HostsChannel ch, double now)
    {
        var d = ch.Director;
        if (!d.UseWriter || ch.WriterInFlight || ch.Queue.BanterWaiting > 0 || now < ch.NextBanterAt) return;
        if (_phase is not (HostsPhase.Lobby or HostsPhase.Playing) || d.TalkShare(now) >= Director.BanterStartShare) return;
        // the same caps as the canned banter: asked a little ahead, so its exchange is ready when the caps let it start
        if (!d.CapsAllow(now, WriterLead)) return;
        if (!_roster.Any(p => !p.IsBot)) return;
        bool en = ch.Lang == "en";
        string moment = _phase == HostsPhase.Lobby ? (en ? "lobby chat" : "大廳閒聊") : (en ? "quiet stretch during the game" : "比賽中的空檔");
        string note = _phase == HostsPhase.Lobby
            ? (en ? "players drop in to practise before the Christmas party: their records so far, rivalries, a tip for the next game" : "大家趁尾牙前上線練習：聊聊他們目前的紀錄、誰跟誰是對手、下一場的小技巧")
            : (en ? "a strategy tip one player could use now, or something from a player's record" : "給某位玩家一個現在能用的策略，或聊聊某位玩家過去的紀錄");
        string opens = d.Air.Lead() == HostSeat.PlayByPlay ? "pbp" : "colour";
        var facts = new Dictionary<string, object?> { [en ? "note" : "說明"] = note, [en ? "first_speaker" : "先開口"] = opens };
        ch.NextBanterAt = now + 3;
        int epoch = ch.Epoch;
        RunWriter(ch, Facts(ch, moment, facts, _phase == HostsPhase.Playing ? _gameId : null), null, (r, at) =>
        {
            if (r.Ok && ch.Epoch == epoch) ch.Queue.AddBanter(r.Lines, at, tag: WriterTag);
        });
    }

    /// <summary>Runs the writer off the loop thread; the result is handled on the loop thread at the next tick.</summary>
    private void RunWriter(HostsChannel ch, FactsInput input, double? budgetSeconds, Action<BanterResult, double> done)
    {
        if (Writer() is not { } model) return;
        ch.WriterInFlight = true;
        var validator = new LineValidator(ch.Lang);
        validator.SetRoster(Names);
        var memory = ch.Director.Memory.ToList();
        var writer = new BanterWriter(model, ch.Lang);
        _ = Task.Run(async () =>
        {
            BanterResult r;
            try { r = await writer.WriteAsync(input, validator, memory, CancellationToken.None, budgetSeconds is { } b ? TimeSpan.FromSeconds(b) : null).ConfigureAwait(false); }
            catch (Exception) { r = new BanterResult([], ModelFailure.Network, 1, []); }
            _posted.Enqueue(now =>
            {
                ch.WriterInFlight = false;
                if (r.Ok) ch.WriterFailures = 0;
                else
                {
                    ch.WriterFailures++;
                    ch.WriterBackoffUntil = now + Math.Min(120, 20 * ch.WriterFailures);     // the canned banter fills in meanwhile
                }
                done(r, now);
            });
        });
    }

    /// <summary>The writer's facts: the humans and regular bots in the room with their standings and store records (filler bots left out).</summary>
    private FactsInput Facts(HostsChannel ch, string moment, IReadOnlyDictionary<string, object?> extra, string? gameId)
    {
        var players = _roster.Where(p => !p.Filler)
            .Select(p =>
            {
                var (rank, points) = _standing.GetValueOrDefault(p.Id);
                var rec = !p.IsBot && p.PlayerKey.Length > 0 ? _records.GetValueOrDefault(p.PlayerKey) : null;
                return new FactsPlayer(p.Name, null, points, _phase == HostsPhase.Lobby ? 0 : rank, rec, []);
            })
            .OrderBy(p => p.Rank == 0 ? int.MaxValue : p.Rank).ToList();
        var research = _evergreen.Eligible(ch.Lang, DateTimeOffset.Now);
        var notes = research.Count > 0 ? new List<string> { research[_rng.Next(research.Count)].Text } : null;
        return new FactsInput(ch.Lang, DateTimeOffset.Now, PartySetup.None, players, moment, GameName(gameId, ch.Lang), null,
            0, 0, new Dictionary<string, object?>(extra), new HashSet<string>(), [], null, notes);
    }

    /// <summary>Loads the store records of the humans in the room (once each) for the writer's player-record talk.</summary>
    private void RefreshRecords()
    {
        if (_history is null) return;
        foreach (var p in _roster.Where(p => !p.IsBot && !p.Filler && p.PlayerKey.Length > 0 && !_asked.Contains(p.PlayerKey)).ToList())
        {
            _asked.Add(p.PlayerKey);         // asked once per service run
            var key = p.PlayerKey;
            var name = p.Name;
            _ = Task.Run(async () =>
            {
                PlayerRecord? rec = null;
                try { rec = await _history.RecordAsync(key, name, CancellationToken.None).ConfigureAwait(false); }
                catch (Exception) { _posted.Enqueue(_ => _asked.Remove(key)); return; }      // asked again next time
                if (rec is not null) _posted.Enqueue(_ => _records[key] = rec with { Name = name });
            });
        }
    }

    public void Dispose()
    {
        Clips.Dispose();
        _writerHttp?.Dispose();
    }
}
