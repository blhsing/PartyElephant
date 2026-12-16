using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;
using PartyElephant.Core;
using PartyElephant.Core.Broadcast;
using PartyElephant.Game.Ui;

namespace PartyElephant.Game.Commentary;

/// <summary>
/// The live hosts of a game (plan 4.5 and 4.9). One instance lives under the <see cref="ScreenRouter"/>; it works by
/// itself from the session and the minigame frames, so no screen has to call it:
/// <list type="bullet">
/// <item>a minigame starts playing (phase Playing, not practice): a fresh <see cref="Director"/> run and the "start" call;</item>
/// <item>every minigame frame: new frame events -> <see cref="EventFeed.From"/> -> <see cref="Director.Push"/>;</item>
/// <item>the round results show up: the place-1 player is pushed as the "winner" call;</item>
/// <item>every frame: <see cref="Director.Poll"/>; a request is spoken with its seat's voice and delivery through the
/// <see cref="BroadcastClient"/>, and what was really heard goes back through <see cref="Director.Spoken"/>.</item>
/// </list>
/// The director's clock is game time and stops while the game is paused; pause, a window that lost focus, the Commentary
/// switch turned off or an unreachable server silence the hosts at once. Switched off or without a server, nothing is
/// generated and nothing is sent (the /health check only runs when commentary is on and an address is set).
/// </summary>
public partial class BroadcastController : Node
{
    public static BroadcastController? Instance { get; private set; }

    public BroadcastClient Client { get; private set; } = null!;
    /// <summary>The crowd (plan 4.10): beds and reactions on the Crowd bus. Needs no speech server.</summary>
    public CrowdMixer Crowd { get; private set; } = null!;
    private Phase _lastPhase = Phase.Lobby;
    /// <summary>Renders the likely lines ahead into the speech clip cache (plan 4.9).</summary>
    public PrefetchService Prefetch { get; private set; } = null!;
    public VoiceCatalogue? Catalogue => BroadcastData.Voices;
    public SampleLines? Samples => BroadcastData.Samples;
    /// <summary>The caption of a line in games that share the screen: a pill above the bottom edge.</summary>
    public SubtitleBox Strip { get; private set; } = null!;
    /// <summary>The caption in split-screen games: a band under the grid, which gives up its space while the band is reserved.</summary>
    public CaptionBand Band { get; private set; } = null!;
    private bool _bandOn, _layoutSplit, _results;
    private CenterContainer _stripHolder = null!;

    private readonly Random _rng = Args.Int("seed") is { } seed ? new(seed) : new(); // --seed: repeatable director (screenshots)
    private readonly GameClock _clock = new();
    private readonly FrameFeed _feed = new() { Judge = new PlayJudge(""), ItemName = PlayItemName };
    private readonly HealthSchedule _health = new();
    private Director? _director;
    private LineValidator? _validator;
    private string _directorLang = "";
    private PartySetup _setup = PartySetup.None;
    private string? _gpuBlob;
    private EndpointStore? _gpuStore;
    private SessionView? _s;
    private string? _runKey, _runGame;
    private bool _winnerPushed;
    private SpeechLine? _current;
    private HostVoice? _pbp, _col;
    private int _sampleSeq;
    private SpeechLine? _sample;

    // test hooks (docs/ARCHITECTURE.md section 5): --broadcast-url, --broadcast-sample-at=S[,S], --broadcast-cancel-at=S
    private readonly List<double> _testSampleAt = new();
    private double? _testCancelAt;
    private readonly List<double> _testCaptionAt = new(Args.SecondsList("broadcast-caption-at"));

    public HostVoice? PlayByPlayVoice => _pbp;
    public HostVoice? ColourVoice => _col;
    public bool RunActive => _runKey is not null;

    public override void _EnterTree()
    {
        Instance = this;
        ProcessMode = ProcessModeEnum.Always;
        Client = new BroadcastClient { Name = "BroadcastClient" };
        AddChild(Client);
        Crowd = new CrowdMixer { Name = "CrowdMixer" };
        AddChild(Crowd);
        Prefetch = new PrefetchService { Name = "Prefetch" };
        AddChild(Prefetch);
        Prefetch.Init(Client);
        Client.StateChanged += OnServerState;
        var layer = new CanvasLayer { Layer = 25, Name = "SubtitleLayer" };
        AddChild(layer);
        Strip = new SubtitleBox(40, false, 1500) { Theme = PeTheme.Get() };
        // centred above the bottom edge; the pill grows upward with its text
        var holder = _stripHolder = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore, GrowVertical = Control.GrowDirection.Begin };
        holder.Anchor(0, 1, 1, 1, 0, -30, 0, -30);
        holder.AddChild(Strip);
        layer.AddChild(holder);
        Band = new CaptionBand { Theme = PeTheme.Get() };
        layer.AddChild(Band);
        _testSampleAt.AddRange(Args.SecondsList("broadcast-sample-at"));
        _testCancelAt = Args.Seconds("broadcast-cancel-at");
    }

    public override void _Ready()
    {
        var c = GameClient.Instance;
        c.SessionChanged += OnSession;
        c.FrameReceived += OnFrame;
        c.Event += OnServerEvent;
        I18n.LanguageChanged += OnLanguage;
        if (c.Session is { } s) OnSession(s);
    }

    public override void _ExitTree()
    {
        StatsQuit();
        if (GameClient.Instance is { } c) { c.SessionChanged -= OnSession; c.FrameReceived -= OnFrame; c.Event -= OnServerEvent; }
        I18n.LanguageChanged -= OnLanguage;
        if (Instance == this) Instance = null;
    }

    private static string Lang => I18n.Language == I18n.En ? "en" : "zh-TW";

    private void OnLanguage()
    {
        _queue.Clear(); _epoch++;
        if (_current is { Active: true }) _current.Cancel();
        CapClear();
    }

    private void OnServerState(SpeechServerState st)
    {
        if (st == SpeechServerState.Connected) _health.Checked(Log.Now, true);
        else if (st == SpeechServerState.NotReachable) _health.Checked(Log.Now, false);
        if (st != SpeechServerState.Connected) CancelCommentary();
        if (_s is { } cur) UpdateBand(cur);
    }

    // ------------------------------------------------------------------ session

    private void OnSession(SessionView s)
    {
        _s = s;
        var st = s.Settings;
        EndpointService.AdoptSettings(st);
        string? url = Args.Value("broadcast-url") is { Length: > 0 } forced ? forced : EndpointService.SpeechUrl(st);
        if (EndpointService.Store.Config.Gpu.ProtectedKey is var blob && blob != _gpuBlob || _gpuStore != EndpointService.Store)
        {
            _gpuBlob = blob; _gpuStore = EndpointService.Store;
            Client.SetKey(_gpuStore.GetKey(SlotIds.Gpu));
        }
        bool changed = Client.Configure(url);
        if (changed && Client.State == SpeechServerState.Unknown) _health.Restart();

        if (Catalogue is { } cat)
        {
            _pbp = cat.Resolve(HostSeat.PlayByPlay, st.HostVoicePlayByPlay, st.HostVoiceColour);
            _col = cat.Resolve(HostSeat.Colour, st.HostVoiceColour, _pbp.Id);
        }

        var names = s.Players.Where(p => !p.Left && !p.Hidden).Select(p => p.Name).ToList();
        EnsureDirector(names, PartySetup.From(st));
        BanterOnSession(s);
        ShowOnSession(s);
        Prefetch.OnSession(s, _pbp, _col, Lang, _setup);
        UpdateBand(s);

        bool playing = s.Phase == Phase.Playing && s.Minigame is not null;
        bool results = s.Phase == Phase.RoundResults && s.LastResults is not null;
        string key = $"{s.GameId}|{s.Round}|{(results ? s.LastResults!.MinigameId : s.Minigame?.Id)}";
        if (playing && key != _runKey) StartRun(key, s.Minigame!.Id);
        else if (s.Phase == Phase.RoundResults && _runKey == key) PushWinner(s);
        else if (s.Phase is not (Phase.Playing or Phase.RoundResults)) EndRun();
        else if (_runKey is not null && _runKey != key) EndRun();
    }


    /// <summary>The spoken name of an item or talent from the TV's strings (<c>mgScenes.game.item.id</c> / <c>.talent.id</c>), so a new item reads right at once; null = none.</summary>
    private static string? PlayItemName(string gameId, int id, bool talent)
    {
        string key = $"mgScenes.{gameId}.{(talent ? "talent" : "item")}.{id}";
        return I18n.Has(key) ? I18n.T(key) :
            // Rally keys its item names by id (mgScenes.rally.item.snowball)
            PlayJudge.IdOf(gameId, id, talent) is { } name && I18n.Has(key = $"mgScenes.{gameId}.{(talent ? "talent" : "item")}.{name}") ? I18n.T(key) : null;
    }

    private void EnsureDirector(List<string> names, PartySetup setup)
    {
        string lang = Lang;
        if (_director is null || _directorLang != lang)
        {
            _validator = new LineValidator(lang);
            _director = new Director(lang, new Random(_rng.Next()), _validator) { Outcome = o => StatsEvent(o) };
            _directorLang = lang;
            if (_runGame is not null) _director.ResetGame(_runGame, _clock.Now);
        }
        _validator!.SetRoster(names, setup.AllowedTerms());
        _setup = setup;
    }

    private bool Allowed()
    {
        if (_s is not { } s) return false;
        bool suspended = AudioService.Instance?.IsSuspended ?? false;
        return BroadcastGate.Allowed(s.Settings.CommentaryOn, Catalogue is not null, Client.State == SpeechServerState.Connected,
            _runKey is not null, s.Paused, suspended);
    }

    /// <summary>The hosts may talk in any phase of the party (greeting, moments, banter), not only while a round is played.
    /// A demo game has its hosts and crowd too (it shows what the party sounds like); only the hosted-model banter writer and the
    /// research stay off in a demo, and the moment tracker skips the party moments of the self-looping demo.</summary>
    private bool AllowedShow()
    {
        if (_s is not { } s) return false;
        bool suspended = AudioService.Instance?.IsSuspended ?? false;
        return BroadcastGate.Allowed(s.Settings.CommentaryOn, Catalogue is not null, Client.State == SpeechServerState.Connected,
            true, s.Paused, suspended);
    }

    private void StartRun(string key, string gameId)
    {
        _runKey = key;
        _runGame = gameId;
        _winnerPushed = false;
        _feed.Reset();
        _feed.Lang = Lang;
        _story.StartRound(_s?.Round ?? 0, gameId);
        _queue.Interrupted(); _epoch++;       // banter written for the lobby is stale now
        CancelCommentary();
        if (_director is null) return;
        _director.ResetGame(gameId, _clock.Now);
        Crowd.NewRound();
        if (Allowed()) _director.Push(EventFeed.Start(gameId, 0), _clock.Now);
        Log.Info("broadcast", $"run {key} ({Lang}); hosts {_pbp?.Id}/{_col?.Id}; server {Client.State}");
    }

    private void EndRun()
    {
        if (_runKey is null) return;
        Log.Info("broadcast", $"run {_runKey} over");
        _runKey = null; _runGame = null;
        CancelCommentary();
    }

    private void PushWinner(SessionView s)
    {
        if (_winnerPushed || _director is null || _runGame is null) return;
        if (s.LastResults is not { } lr || lr.MinigameId != _runGame) return;
        _winnerPushed = true;
        _story.RoundDone(lr.Round, lr.MinigameId, lr.Placements.Select(p => (p.PlayerId, s.Players.FirstOrDefault(x => x.Id == p.PlayerId)?.Name, p.Place)), lr.Placements.Count);
        var first = lr.Placements.Where(p => p.Place == 1).Select(p => (int?)p.PlayerId).FirstOrDefault();
        if (first is not { } id) return;
        string? name = s.Players.FirstOrDefault(p => p.Id == id)?.Name;
        if (!Allowed())
        {
            // no hosts (crowd only / fallback): the crowd still reacts to the winner
            var win = EventFeed.Winner(_runGame, (int)GameClient.Instance.FrameTick, id, name);
            _director.Observe(win, _clock.Now);
            if (CrowdOn(s)) Crowd.Event(win);
            return;
        }
        var winner = EventFeed.Winner(_runGame, (int)GameClient.Instance.FrameTick, id, name);
        if (CrowdOn(s)) Crowd.Event(winner);
        // the ranking screen's exchange names the winner (RankingLines), timed to fit its countdown: no separate call here
        _director.Observe(winner, _clock.Now);
    }

    // ------------------------------------------------------------------ frames

    private void OnFrame(string gameId, JsonElement frame)
    {
        if (_runKey is null || _director is null || gameId != _runGame || GameClient.Instance.FramePractice || _s is not { } s) return;
        var events = _feed.Take(gameId, frame, id => s.Players.FirstOrDefault(p => p.Id == id)?.Name);
        if (events.Count == 0 || !s.Settings.CommentaryOn) return;
        foreach (var e in events)
            if (e.Play is { } gp) Log.Info("broadcast", $"play {gp.Kind} {e.Name} item={e.Item ?? "-"} other={e.OtherName ?? "-"} score={gp.Score:0.00}{(gp.Range is { } r ? $" range={r:0}m" : "")}");
        foreach (var e in events) _story.Push(e);
        StatsEvent("offered", events.Count);
        bool crowd = CrowdOn(s);
        if (crowd) foreach (var e in events) Crowd.Event(e);
        if (!Allowed() || s.Phase != Phase.Playing)
        {
            // the hosts are not talking (or the ranking screen has its own lines), but the crowd's excitement still follows the action
            if (crowd) foreach (var e in events) _director.Observe(e, _clock.Now);
            return;
        }
        foreach (var e in events) _director.Push(e, _clock.Now);
    }

    // ------------------------------------------------------------------ every frame

    public override void _Process(double delta)
    {
        TestHooks();
        if (_s is not { } s) return;
        var st = s.Settings;
        _clock.Advance(delta, !s.Paused);      // the show clock: runs through the whole party (the pacing spans the framing too), stops while paused
        DriveCrowd(s, delta);

        // /health: only while commentary is on and an address is set
        if (st.CommentaryOn && Client.BaseUri is not null && Catalogue is not null && _health.Due(Log.Now))
        {
            _health.Checked(Log.Now, Client.State == SpeechServerState.Connected);   // re-armed now, answered below
            _ = Client.CheckHealthAsync();
        }

        ResearchTick(s);

        if (!AllowedShow())
        {
            if (_current is { Active: true } || CapVisible) CancelCommentary();
            if (_queue.Count > 0) _queue.Clear();
            if (_banterInFlight) { _epoch++; _banterInFlight = false; }
            return;
        }
        if (_director is null || _pbp is null || _col is null) return;
        bool speaking = _current is { Active: true };
        // one director paces the whole show (every minigame and the framing between them): calls, banter, the budget, the turns
        int humans = s.Players.Count(p => !p.IsBot && !p.Left && !p.Hidden);
        _director.UseWriter = WriterUsable();
        _director.QueueBusy = _queue.Busy;
        _director.BanterOn = PhaseWantsBanter(s, humans);
        _director.BanterSetting = s.Phase == Phase.Playing && _runKey is not null ? BanterPool.Setting.Round : BanterPool.Setting.Between;
        var req = _director.Poll(_clock.Now, speaking, speaking && _speakingBanter);
        if (req is not null) { if (req.IsPlayByPlay) _queue.Interrupted(); Say(req); return; }
        PodiumTick(s, speaking);
        if (_current is { Active: true } && !speaking) return;      // the podium just spoke
        BanterTick(s, speaking);
    }

    private bool CrowdOn(SessionView s) => CrowdGate.Enabled(s.Settings.CommentaryOn, s.Settings.CrowdVolume);   // demo games too

    /// <summary>Every frame: the crowd follows the settings, the phase and the director's excitement (also with no speech server).</summary>
    private void DriveCrowd(SessionView s, double delta)
    {
        bool on = CrowdOn(s);
        if (on && s.Phase != _lastPhase && s.Phase == Phase.Countdown) { Crowd.NewRound(); Crowd.Countdown(); }
        _lastPhase = s.Phase;
        double ex = _director?.Excitement(_clock.Now) ?? 0;
        ex = s.Phase switch { Phase.Podium => 0.75, Phase.WhiteElephant => 0.4, Phase.RoundResults => Math.Min(ex, 0.45), Phase.Countdown => 0.2, _ => ex };
        bool suspended = AudioService.Instance?.IsSuspended ?? false;
        Crowd.Drive(on, suspended, s.Paused, CrowdGate.BedPhase(s.Phase), ex, delta);
    }

    private void Say(SpeechRequest req)
    {
        var voice = req.Seat == HostSeat.PlayByPlay ? _pbp! : _col!;
        string lang = Lang;
        string text = req.Text;
        if (req.Interrupt && !string.IsNullOrEmpty(req.InterruptPhrase))
            text = req.InterruptPhrase + (lang == "en" ? " " : "") + text;
        if (_current is { Active: true } old) old.Cancel();   // the cut banter is reported to the director by its Ended handler

        _speakingBanter = !req.IsPlayByPlay;
        var tracker = new LineTracker(req, _clock.Now);
        double? deadline = req.IsPlayByPlay ? Log.Now + tracker.SecondsUntilLate(_clock.Now) : null;
        var slot = req.Seat == HostSeat.PlayByPlay ? SpeechSlot.PlayByPlay : SpeechSlot.Colour;
        var line = Client.Speak(slot, voice.Id, BroadcastUrl.ServiceLang(lang), req.Delivery, _setup.ForSpeech(text), startDeadline: deadline);
        line.Tag = tracker;
        _current = line;
        string who = voice.Label(BroadcastUrl.LabelLang(lang));
        line.Started += l =>
        {
            if (l.Tag is LineTracker t && !t.Start(_clock.Now)) { l.Cancel(); return; }
            if (_current == l) CapShow(who, text);
            Log.Info("broadcast", $"say {(req.Seat == HostSeat.PlayByPlay ? "pbp" : "colour")} {req.Kind.ToString().ToLowerInvariant()}: {text}");
        };
        line.Ended += l =>
        {
            if (l.Tag is LineTracker t)
            {
                switch (l.Status)
                {
                    case LineStatus.Finished: t.Finish(l.AudioSeconds); break;
                    case LineStatus.Cancelled: t.Cancel(l.AudioSeconds); break;
                    default: t.Fail(); break;
                }
                if (t.WasHeard) { _director?.Spoken(t.StartedAt, t.Duration, req.Seat); StatsLine(t.StartedAt, t.Duration, req.Seat, req.Kind); }
            }
            if (l.Status == LineStatus.Finished && req.Laugh && _s is { } cs && CrowdOn(cs)) Crowd.JokeTag();      // the writer tagged this line as a joke
            if (_current == l) { _current = null; _speakingBanter = false; _lastLineEnd = Log.Now; CapEnded(); }
        };
        Log.Debug("broadcast", $"say [{req.Seat}/{req.Delivery}{(req.Interrupt ? "/interrupt" : "")}] {text}");
    }

    private void CancelCommentary()
    {
        Client.Cancel(SpeechSlot.PlayByPlay);
        Client.Cancel(SpeechSlot.Colour);
        _current = null;
        CapClear();
    }

    // ------------------------------------------------------------------ captions

    /// <summary>The band is used only while the round is played: the results screen has its own buttons along the bottom edge.</summary>
    private bool UseBand => _bandOn && !_results;
    private bool CapVisible => UseBand ? Band.Visible : Strip.Visible;
    private string _capWho = "", _capText = "";

    private void CapShow(string who, string text)
    {
        _capWho = who; _capText = text;
        if (UseBand) Band.Show(who, text); else Strip.Show(who, text);
    }

    private void CapEnded()
    {
        if (UseBand) Band.Ended(); else Strip.Ended();
    }

    private void CapClear()
    {
        Band.Clear();
        Strip.Clear();
    }

    /// <summary>
    /// Split-screen games fill the screen with cells (up to 6 x 6), so the caption must not sit on them: while commentary
    /// is on and the server is connected, the bottom <see cref="CaptionBand.Height"/> of the minigame HUD (and with it the
    /// grid) is given to the caption band. It stays reserved for the whole round so the grid is laid out once; with
    /// commentary off or no server nothing changes. On the round results screen the caption is the pill again, kept left
    /// of the Next button.
    /// </summary>
    private void UpdateBand(SessionView s)
    {
        if (s.Minigame is { } mg) _layoutSplit = mg.Layout == Core.Contracts.ScreenLayout.Split;
        bool inRound = s.Phase is Phase.Countdown or Phase.Playing or Phase.RoundResults;
        bool want = _layoutSplit && inRound && s.Settings.CommentaryOn && Catalogue is not null && Client.State == SpeechServerState.Connected;
        bool results = s.Phase == Phase.RoundResults;
        bool modeChanged = want != _bandOn || results != _results;
        _results = results;
        _stripHolder.OffsetRight = results ? -440 : 0;      // the Next button of the results screen sits bottom right
        Strip.FitWidth = results ? 1250 : 1500;
        if (!modeChanged) return;
        bool reserveChanged = want != _bandOn;
        _bandOn = want;
        Band.Visible = UseBand;
        if (reserveChanged && MinigameHost.Instance?.Hud is { } hud) hud.OffsetBottom = want ? -CaptionBand.Height : 0;
        CapClear();
        if (_current is { Active: true, Status: LineStatus.Playing }) CapShow(_capWho, _capText);     // the line still sounds: keep its caption
        if (reserveChanged) Log.Info("broadcast", want ? "caption band reserved under the split-screen grid" : "caption band released");
    }

    // ------------------------------------------------------------------ voice sample (settings)

    public enum SampleResult { Playing, NoServer, CommentaryOff, NoData, Superseded }

    /// <summary>
    /// The picker's sample (plan 4.9): a random short line in this voice at lively delivery, on the Commentary bus; the
    /// next call cancels it. Needs the server and the commentary switch; <paramref name="line"/> (when Playing) reports
    /// Started and Ended so the caller can show the subtitle.
    /// </summary>
    public async Task<(SampleResult result, SpeechLine? line, string text)> PlaySampleAsync(HostVoice voice)
    {
        int seq = ++_sampleSeq;
        CancelSample();
        var cat = Catalogue; var bank = Samples;
        if (cat is null || bank is null) return (SampleResult.NoData, null, "");
        if (_s is { } s && !s.Settings.CommentaryOn) return (SampleResult.CommentaryOff, null, "");
        if (Client.BaseUri is null) return (SampleResult.NoServer, null, "");
        if (Client.State != SpeechServerState.Connected && !await Client.CheckHealthAsync()) return (SampleResult.NoServer, null, "");
        if (seq != _sampleSeq) return (SampleResult.Superseded, null, "");
        string? text = bank.Next(Lang, _rng);
        if (text is null) return (SampleResult.NoData, null, "");
        _sample = Client.Speak(SpeechSlot.Sample, voice.Id, BroadcastUrl.ServiceLang(Lang), Delivery.Lively, text, sample: true);
        return (SampleResult.Playing, _sample, text);
    }

    public void CancelSample()
    {
        if (_sample is { Active: true } l) l.Cancel();
        _sample = null;
    }

    // ------------------------------------------------------------------ test hooks

    private void TestHooks()
    {
        double now = Log.Now;
        if (_testSampleAt.Count > 0 && now >= _testSampleAt[0] && Catalogue is { } cat)
        {
            _testSampleAt.RemoveAt(0);
            var voice = _pbp ?? cat.Resolve(HostSeat.PlayByPlay, null, null);
            Log.Info("test", "--broadcast-sample-at: sample in " + voice.Id);
            _ = RunTestSample(voice);
        }
        if (_testCaptionAt.Count > 0 && now >= _testCaptionAt[0])
        {
            _testCaptionAt.RemoveAt(0);
            string text = Lang == "en"
                ? "Hold on everybody, this might be the closest finish of the whole party, and the toy shop is going wild right now!"
                : "各位觀眾請注意！這是今晚最精彩的一場對決，玩具工廠的大家都瘋狂了！";
            Log.Info("test", "--broadcast-caption-at: long caption");
            CapShow((_pbp ?? Catalogue?.Resolve(HostSeat.PlayByPlay, null, null))?.Label(BroadcastUrl.LabelLang(Lang)) ?? "", text);
        }
        if (_testCancelAt is { } c && now >= c)
        {
            _testCancelAt = null;
            Log.Info("test", "--broadcast-cancel-at: cancelling the sample");
            CancelSample();
        }
    }

    private async Task RunTestSample(HostVoice voice)
    {
        var (r, line, text) = await PlaySampleAsync(voice);
        Log.Info("test", $"sample result {r}: {text}");
        if (line is null) return;
        line.Started += l => { Log.Info("test", $"sample started {l.StartedAt:0.000}"); };
        line.Ended += l => { Log.Info("test", $"sample ended {l.Status} audio={l.AudioSeconds:0.00}s"); };
    }
}
