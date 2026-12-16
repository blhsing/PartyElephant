using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using PartyElephant.Core;
using PartyElephant.Core.Broadcast;
using PartyElephant.Game.Characters;

namespace PartyElephant.Game.Commentary;

/// <summary>
/// Layer B and the moments of the live hosts (plan 4.4 to 4.8): banter exchanges written by the model of the banter slot a few
/// seconds ahead and queued, template moments (greeting, welcome, before a game, round result, gift picker and steal, podium,
/// sign-off) each with an optional writer exchange behind its key lines, and the silent fall-back to template tips whenever the
/// writer is off, slow or failing. Nothing is requested while the commentary is off or the server is not reachable (the
/// gate in <c>_Process</c>), and the writer is only ever given the facts sheet (names, standings, history, the party setup).
/// </summary>
public partial class BroadcastController
{
    private readonly LineQueue _queue = new();
    private readonly StoryTracker _story = new();
    private readonly Dictionary<string, PlayerRecord> _history = new();
    private MomentTracker? _momentTracker;
    private string _historyKey = "", _storyGame = "";
    private bool _banterInFlight, _speakingBanter;
    private double _nextBanterAt, _writerBackoffUntil, _lastLineEnd, _nextMomentPoll;
    private int _writerFailures, _epoch;

    private MomentTracker Moments => _momentTracker ??= new MomentTracker(GameName);

    private static string GameName(string id) => I18n.T($"mg.{id}.name");

    /// <summary>The banter slot is on and has not failed lately (after failures the hosts use the template tips for a while).</summary>
    private bool WriterUsable()
    {
        double now = Log.Now;
        if (now >= _writerCheckAt) { _writerCheckAt = now + 0.5; _writerConfigured = EndpointService.Store.Config.BanterWriter() is not null; }
        return now >= _writerBackoffUntil && _writerConfigured;
    }
    private double _writerCheckAt;
    private bool _writerConfigured;

    private BanterWriter? MakeWriter()
    {
        var store = EndpointService.Store;
        if (store.Config.BanterWriter() is not { } slot) return null;
        return TextModels.Create(store, slot, EndpointService.Http) is { } model ? new BanterWriter(model, Lang) : null;
    }

    private void WriterResult(BanterResult r)
    {
        if (r.Ok) { _writerFailures = 0; return; }
        _writerFailures++;
        _writerBackoffUntil = Log.Now + Math.Min(120, 20 * _writerFailures);        // silent: the hosts use the template tips meanwhile
        Log.Info("broadcast", $"banter writer gave nothing ({r.Failure}, {r.Attempts} tries, {r.Rejected.Count} lines rejected); template tips for {Math.Min(120, 20 * _writerFailures)} s");
    }

    // ------------------------------------------------------------------ session hooks

    private void BanterOnSession(SessionView s)
    {
        if (s.GameId != _storyGame)
        {
            _storyGame = s.GameId;
            _story.Reset();
            _queue.Clear();
            _epoch++;
            _historyKey = "";
            _picker.Reset();
            _researchBanterCount = 0;
        }
        if (s.Settings.CommentaryOn && EndpointService.Store.Config.BanterWriter() is not null)
            RefreshHistory(s);
    }

    /// <summary>TMC mode: an online record arrived after the roster was asked about: ask again (the next session update does).</summary>
    private void OnServerEvent(string name, System.Text.Json.JsonElement data)
    {
        if (name == "onlineHistory") _historyKey = "";
    }

    private sealed record HistoryReply(List<PlayerRecord>? Players, int Known);

    /// <summary>Asks the server for the records of the players in the room (exact names), once per roster and game.</summary>
    private async void RefreshHistory(SessionView s)
    {
        var names = s.Players.Where(p => !p.IsBot && !p.Left && !p.Hidden).Select(p => p.Name).Distinct().OrderBy(n => n, StringComparer.Ordinal).ToList();
        string key = s.GameId + "|" + string.Join("\n", names);
        if (names.Count == 0 || key == _historyKey) return;
        _historyKey = key;
        var r = await GameClient.Instance.PlayerHistory(names);
        if (!r.Ok || _historyKey != key) return;
        _history.Clear();
        foreach (var p in r.As<HistoryReply>()?.Players ?? []) _history[p.Name] = p;
    }

    // ------------------------------------------------------------------ every frame

    private void BanterTick(SessionView s, bool speaking)
    {
        double now = Log.Now;
        if (now >= _nextMomentPoll)
        {
            _nextMomentPoll = now + 0.1;
            foreach (var m in Moments.Observe(s, now, true)) EnqueueMoment(s, m);
        }
        // the writer's banter starts when the director says it is quiet enough (the same budget in a round and between rounds)
        bool banterOk = _director is not null && _director.WantsBanter(_clock.Now, speaking);
        if (_queue.Next(now, speaking, banterOk) is { } line) SayLine(line);
        MaybeRequestBanter(s, speaking);
    }

    private void SayLine(BanterLine line)
    {
        if (_validator is null || !_validator.Check(line.Text, playByPlay: false).Ok) { Log.Info("broadcast", "a queued line failed the check and was skipped"); return; }
        if (!FitsPhase(line.Text)) { Log.Info("broadcast", "a queued line would run past the ranking screen and was skipped"); return; }
        _director?.Remember(line.Text);
        Say(new SpeechRequest(line.Seat, line.Text, line.Delivery ?? Delivery.Lively, false) { CreatedAt = _clock.Now, Laugh = line.Laugh, Kind = _queue.LastKind == LineQueue.ItemKind.Moment ? LineKind.Moment : LineKind.Banter });
    }

    // ------------------------------------------------------------------ banter (layer B)

    private static bool PhaseWantsBanter(SessionView s, int humans) => s.Phase switch
    {
        Phase.Lobby => humans >= 2,
        Phase.Playing => true,
        // the ranking screen (about ten seconds) has its own quick exchange (RankingLines); the podium its show (PodiumShow)
        _ => false,
    };

    private void MaybeRequestBanter(SessionView s, bool speaking)
    {
        double now = Log.Now;
        if (_banterInFlight || _queue.BanterWaiting > 0 || now < _nextBanterAt || !WriterUsable()) return;
        int humans = s.Players.Count(p => !p.IsBot && !p.Left && !p.Hidden);
        if (!PhaseWantsBanter(s, humans)) return;
        // written a few seconds ahead: asked for while the talk budget leaves room (busy races included), started by WantsBanter
        if (_director is null || _director.TalkShare(_clock.Now) >= Director.BanterStartShare) return;
        if (MakeWriter() is not { } writer) return;

        bool en = Lang == "en";
        string moment = s.Phase switch
        {
            Phase.Lobby => en ? "lobby chat" : "大廳閒聊",
            Phase.RoundResults => en ? "between rounds" : "兩局之間",
            _ => en ? "quiet stretch during the game" : "比賽中的空檔",
        };
        string note = s.Phase switch
        {
            Phase.Lobby => en ? "the lobby is filling up: rivalries from the history, predictions, a countdown to the first game" : "大廳慢慢坐滿：從過去的紀錄聊對手關係、做預測、倒數第一個遊戲",
            Phase.RoundResults => en ? "the break between rounds: the standings and who is chasing whom" : "兩局之間的休息：聊排名和誰在追誰",
            _ => en ? "a strategy tip one player could use now, a recap of someone's recent bad luck, or a running joke" : "給某位玩家一個現在能用的策略、回顧誰最近運氣不好，或延續之前的玩笑",
        };
        // equal turns: the host who has talked less opens the exchange
        string opens = _director.Air.Lead() == HostSeat.PlayByPlay ? "pbp" : "colour";
        var input = BuildFacts(s, moment, new Dictionary<string, object?> { [en ? "note" : "說明"] = note, [en ? "first_speaker" : "先開口"] = opens }, null, BanterNotes(s));
        RunBanterAsync(writer, input, s.Players.Where(p => !p.Left && !p.Hidden).Select(p => p.Name).ToList(), PartySetup.From(s.Settings));
    }

    private async void RunBanterAsync(BanterWriter writer, FactsInput input, List<string> roster, PartySetup setup)
    {
        _banterInFlight = true;
        int epoch = _epoch;
        _nextBanterAt = Log.Now + 3;
        var validator = new LineValidator(Lang);
        validator.SetRoster(roster, setup.AllowedTerms());
        var memory = _director?.Memory.ToList() ?? [];
        BanterResult r;
        try { r = await writer.WriteAsync(input, validator, memory, CancellationToken.None); }
        catch (Exception e) { r = new BanterResult([], ModelFailure.Network, 1, []); Log.Warn("broadcast", "banter writer failed: " + e.GetType().Name); }
        if (epoch != _epoch) { _banterInFlight = false; return; }       // the situation changed while it was written
        _banterInFlight = false;
        WriterResult(r);
        if (r.Ok) _queue.AddBanter(r.Lines, Log.Now);
    }

    // ------------------------------------------------------------------ moments

    private void EnqueueMoment(SessionView s, Moment m)
    {
        if (m.Kind == MomentKind.GiftSteal && m.Other is not null) _story.Stolen(m.Who, m.Other);
        var setup = PartySetup.From(s.Settings);
        // the greeting mentions one local or seasonal fact of the research sheet (never a date)
        var greetingNotes = m.Kind == MomentKind.LobbyGreeting
            ? ResearchNotes(1, ResearchTopics.Christmas, ResearchTopics.Local, ResearchTopics.Weather)
            : [];
        if (m.Kind is MomentKind.PodiumThird or MomentKind.PodiumSecond or MomentKind.PodiumFirst)
        {
            // the podium show (PodiumTick) builds up to each reveal and reacts to it; the crowd still marks the reveal
            if (CrowdOn(s)) Crowd.Moment(m.Kind);
            return;
        }
        var plan = m.Kind == MomentKind.RoundResult
            ? RankingPlan(s, m)            // a quick exchange that fits the ranking screen's countdown
            : MomentPlans.Plan(m, Lang, setup, FactsSheet.DaysToChristmas(DateTimeOffset.Now), _rng, greetingNotes.Count > 0 ? greetingNotes[0].Text : null);
        if (_director is not null && m.Kind != MomentKind.RoundResult) plan = MomentPlans.Orient(plan, _director.Air.Lead());      // either host may open a moment: equal turns
        MakeWriterFor(plan, out var writer);
        if (CrowdOn(s) && m.Kind != MomentKind.RoundResult) Crowd.Moment(m.Kind);       // the ranking screen is crowd-silent
        int token = _queue.AddMoment(plan, Log.Now, writer is not null);
        Log.Info("broadcast", $"moment {m.Kind}{(writer is not null ? " (writer)" : "")}");
        if (writer is null || token == 0) return;
        var input = BuildFacts(s, plan.FactsName, plan.Facts, m, greetingNotes.Count > 0 ? greetingNotes.Select(n => n.Text).ToList() : null);
        RunMomentAsync(writer, input, token, s.Players.Where(p => !p.Left && !p.Hidden).Select(p => p.Name).ToList(), setup, plan.WaitSeconds, _epoch);
    }

    private void MakeWriterFor(MomentPlan plan, out BanterWriter? writer) =>
        writer = plan.Writer && WriterUsable() ? MakeWriter() : null;

    private async void RunMomentAsync(BanterWriter writer, FactsInput input, int token, List<string> roster, PartySetup setup, double wait, int epoch)
    {
        var validator = new LineValidator(Lang);
        validator.SetRoster(roster, setup.AllowedTerms());
        var memory = _director?.Memory.ToList() ?? [];
        BanterResult r;
        try { r = await writer.WriteAsync(input, validator, memory, CancellationToken.None, TimeSpan.FromSeconds(wait + 1)); }
        catch (Exception e) { r = new BanterResult([], ModelFailure.Network, 1, []); Log.Warn("broadcast", "moment writer failed: " + e.GetType().Name); }
        WriterResult(r);
        _queue.Settle(token, r.Ok ? r.Lines : null);       // late or failed: the fallback lines are used
    }

    // ------------------------------------------------------------------ facts

    private FactsInput BuildFacts(SessionView s, string momentName, IReadOnlyDictionary<string, object?>? extra, Moment? m = null, IReadOnlyList<string>? research = null)
    {
        string lang = Lang;
        bool en = lang == "en";
        var players = s.Players.Where(p => !p.Left && !p.Hidden)
            .OrderBy(p => p.Rank == 0 ? int.MaxValue : p.Rank)
            .Select(p => new FactsPlayer(p.Name, AvatarFaces.StyleOf(p.AvatarId).ToString().ToLowerInvariant(), p.Points, s.Phase == Phase.Lobby ? 0 : p.Rank,
                p.IsBot ? null : _history.GetValueOrDefault(p.Name), _story.Lines(p.Id, lang, GameName)))
            .ToList();
        var evidence = new HashSet<string>(_story.Evidence);
        var facts = extra is null ? new Dictionary<string, object?>() : new Dictionary<string, object?>(extra);
        if (m is { Kind: MomentKind.PodiumThird or MomentKind.PodiumSecond or MomentKind.PodiumFirst or MomentKind.SignOff }) evidence.Add("podium");
        if (m is { Kind: MomentKind.PodiumFirst or MomentKind.SignOff or MomentKind.RoundResult }) evidence.Add("win");
        if (m is { Kind: MomentKind.GiftSteal }) evidence.Add("steal");
        if (m is { Kind: MomentKind.PodiumThird or MomentKind.PodiumSecond or MomentKind.PodiumFirst or MomentKind.SignOff })
            facts[en ? "night_highlights" : "今晚亮點"] = _story.Highlights(lang, GameName);
        // clever plays (and the odd wasted item) of the round being played: the writer may mention one, a waste only as a light tease
        if (s.Phase == Phase.Playing && _story.RecentPlays(lang) is { Count: > 0 } plays)
            facts[en ? "clever_plays_this_round" : "這一局的妙招"] = plays;
        string? gameId = m?.GameId ?? s.Minigame?.Id;
        string? gameName = gameId is null ? null : GameName(gameId);
        string? rules = gameId is null ? null : I18n.T($"mg.{gameId}.goal");
        return new FactsInput(lang, DateTimeOffset.Now, PartySetup.From(s.Settings), players, momentName, gameName, rules,
            Math.Max(0, s.Round), s.Rounds, facts, evidence, [], null, research);
    }
}
