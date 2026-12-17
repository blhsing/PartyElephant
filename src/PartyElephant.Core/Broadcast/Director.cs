namespace PartyElephant.Core.Broadcast;

/// <summary>
/// Caps on the hosts' banter (2026-12-17, the online hosts "banter and joke around too much": the play comes first). Zero
/// leaves a cap off; <see cref="None"/> (every cap off) is the party laptop's pacing, unchanged.
/// </summary>
public sealed record BanterCaps
{
    /// <summary>No caps: the pacing of <see cref="Director"/> alone.</summary>
    public static readonly BanterCaps None = new();

    /// <summary>During a round, banter starts only after this many seconds without a notable event (a major or key event, or a burst of routine ones).</summary>
    public double PlayQuietSeconds { get; init; }

    /// <summary>During a round, banter lines (an exchange of the hosts, the writer's) are at least this far apart: about one exchange per this many seconds.</summary>
    public double PlayGapSeconds { get; init; }

    /// <summary>Between rounds (lobby, practice), chatter (banter, trivia) is at least this far apart.</summary>
    public double BetweenGapSeconds { get; init; }

    /// <summary>During a round, this many routine events within <see cref="Director.BurstWindow"/> seconds are a burst: notable like a major event (0 = routine events never count).</summary>
    public int BurstEvents { get; init; }

    /// <summary>Summary lines of a busy stretch at most once per this many seconds (0 = <see cref="Director.SummaryGap"/>): few canned lines.</summary>
    public double SummaryGapSeconds { get; init; }

    /// <summary>A major event cuts the banter being spoken (and drops the rest of its exchange) instead of waiting behind it and going stale.</summary>
    public bool MajorCutsBanter { get; init; }
}

/// <summary>
/// The live broadcast's state machine (plan 4.5), shared by every minigame and the party framing. No model decides timing:
/// events come in, speech requests come out. Time is seconds on any steady clock the caller keeps (a pause stops it).
/// <para><b>Pacing</b> (2026-12-15: the hosts called nearly every event, leaving no silence and no room for banter):</para>
/// <list type="bullet">
/// <item><b>Tiers.</b> Only the big events cut through (<see cref="TierOf"/>): a <see cref="CallTier.Key"/> event (the start, the
/// winner, a finish for first, the last-call countdown, anything at 0.9 or more) may cut banter; a <see cref="CallTier.Major"/> one
/// (a lead change, a big crash, a fall, an elimination, the first final lap, a big good play) is called only after a short silence,
/// within the talk budget, never twice of a kind within <see cref="KindCooldown"/> nor for the same player within
/// <see cref="SameEventCooldown"/>, and at most one per <see cref="CallGapSeconds"/>. <see cref="CallTier.Routine"/> events (hits and
/// overtakes in the pack, item uses, boosts) are not called one by one: they are counted, and a busy stretch gets an occasional
/// summary line (<c>*.summary</c>); a stronger one may be called alone in a long quiet spell.</item>
/// <item><b>Priority and staleness.</b> When several events compete only the best is called and the rest are dropped; a call that
/// cannot start within <see cref="StaleSeconds"/> of its event is dropped, never queued up late.</item>
/// <item><b>Budget and silence.</b> <see cref="Airtime.Share"/> of the last minute: event calls stop at <see cref="BudgetMax"/>,
/// banter starts only under <see cref="BanterStartShare"/> after <see cref="QuietSeconds"/> of silence.</item>
/// <item><b>Banter.</b> In the quiet stretches the hosts talk: the live writer's exchange when one is on (<see cref="WantsBanter"/>),
/// otherwise a two-person exchange from <see cref="BanterPool"/> (a tip asked and answered, a joke, chat about the game).</item>
/// <item><b>Equal turns.</b> Either host may call an event: the one with less airtime (<see cref="Airtime.Lead"/>) takes it, the
/// other answers (reactions, reviews); banter exchanges are opened by the host whose turn it is.</item>
/// <item>The excitement level (0..1, decays) picks the delivery: lively, shouting, or dramatic for a winner call.</item>
/// <item>Memory: a line said recently is not said again; a validator rejects bad lines and the next candidate is used.</item>
/// </list>
/// </summary>
public sealed class Director
{
    public enum CallTier { Routine, Major, Key }

    public const double StaleSeconds = 1.5;
    public const double MinGapSeconds = 0.7;
    /// <summary>The same kind for the same player is not called again within this many seconds.</summary>
    public const double SameEventCooldown = 30;
    /// <summary>The same kind (any player) is not called again within this many seconds (a key event: <see cref="KeyKindCooldown"/>).</summary>
    public const double KindCooldown = 18, KeyKindCooldown = 4;
    /// <summary>Two major event calls start at least this far apart.</summary>
    public const double CallGapSeconds = 10;
    /// <summary>Silence after any line before a major call may start (a key call: <see cref="KeySilence"/>).</summary>
    public const double CallSilence = 1.0, KeySilence = 0.3;
    /// <summary>Silence before banter (or a summary) may start.</summary>
    public const double QuietSeconds = 3.5;
    /// <summary>After a burst of talk the rest before banter grows with it: at least this share of the burst's length (an eight-second exchange is followed by about seven seconds of quiet).</summary>
    public const double RestFactor = 0.9;
    /// <summary>The rest after a burst is never longer than this (no dead air after a long stretch of talk).</summary>
    public const double MaxRest = 8;
    /// <summary>The pause between two lines of one exchange (a quick back-and-forth).</summary>
    public const double ExchangeGap = 0.4;
    /// <summary>An exchange whose next line cannot start within this many seconds of the last one is dropped.</summary>
    public const double ExchangePatience = 12;
    /// <summary>The talk budget over <see cref="Airtime.Window"/>: event calls and reactions stop at <see cref="BudgetMax"/>, banter and summaries only start under <see cref="BanterStartShare"/> (an exchange then fills up to the budget), key calls go on up to <see cref="KeyBudget"/>.</summary>
    public const double BudgetWindow = Airtime.Window, BudgetMax = 0.48, BanterStartShare = 0.38, KeyBudget = 0.65;
    /// <summary>After a major or key call, banter waits this long (the other host may react first).</summary>
    public const double AfterCallHold = 3.0;
    /// <summary>A routine event is called alone only when it is at least this significant, after <see cref="RoutineQuiet"/> s of silence and <see cref="RoutineGap"/> s since the last one.</summary>
    public const float RoutineCallMin = 0.45f;
    public const double RoutineQuiet = 6, RoutineGap = 40;
    /// <summary>A summary of a busy stretch: at least <see cref="SummaryMinEvents"/> routine events in the last <see cref="SummaryWindow"/> s, at most one per <see cref="SummaryGap"/> s.</summary>
    public const int SummaryMinEvents = 6;
    public const double SummaryWindow = 20, SummaryGap = 45;
    /// <summary>With <see cref="BanterCaps.BurstEvents"/>: that many routine events within this many seconds are a burst (a notable stretch, no banter).</summary>
    public const double BurstWindow = 10;
    /// <summary>At this significance an event is a key event (cuts banter).</summary>
    public const float KeyAt = 0.9f;
    public const double ExcitementHalfLife = 4.0;
    public const double ReactDelay = 1.4, ReactPatience = 1.5;
    public const double ReviewPatience = 6.0;
    private const int MemorySize = 12;
    /// <summary>A template is never used again within this many lines (whatever name fills it): no phrase twice in a row.</summary>
    public const int NoRepeatLines = 2;
    /// <summary>Seconds before the same reaction or review template may come back (calls only follow the line rule); a banter exchange waits <see cref="BanterRepeatSeconds"/>.</summary>
    public const double IdleRepeatSeconds = 120, ColourRepeatSeconds = 30, BanterRepeatSeconds = 240;
    /// <summary>Good plays (<see cref="PlayJudge"/>): at most one call per <see cref="PlayGapSeconds"/> (<see cref="PlayGapBig"/> for a big one), so the hosts pick the good ones.</summary>
    public const double PlayGapSeconds = 20, PlayGapBig = 8;
    /// <summary>A good play scored at least this is a major call (within <see cref="PlayGapSeconds"/>, or <see cref="PlayGapBig"/> for a big one); a lesser one counts as routine.</summary>
    public const float PlayMajorAt = 0.6f;
    /// <summary>The other host follows a play call with a short review this often.</summary>
    public const double PlayReviewChance = 0.35;
    /// <summary>The other host reacts to a big call this often.</summary>
    public const double ReactChance = 0.25;
    /// <summary>A wasted item is teased now and then: this often, at most once per <see cref="TeaseGapSeconds"/>, and only within <see cref="TeasePatience"/> s of it.</summary>
    public const double TeaseChance = 0.3, TeaseGapSeconds = 60, TeasePatience = 4;

    /// <summary>Kinds that are major whatever their score (elimination, a dropped steak, the first final lap ...).</summary>
    private static readonly HashSet<(string Game, string Kind)> MajorKinds =
    [
        ("pop", "elim"), ("pop", "shake"), ("pop", "santaStart"), ("sizzle", "lost"), ("rally", "lastLap"), ("rally", "lightsOn"),
        ("rally", "santaStart"), ("rally", "fell"), ("trapdoor", "freeze"),
    ];
    /// <summary>Kinds that only count as major the first time in a game (every kart starts its final lap; only the first one is news).</summary>
    private static readonly HashSet<(string Game, string Kind)> FirstOnly = [("rally", "lastLap"), ("rally", "lightsOn"), ("pop", "zone")];

    private readonly string _lang;
    private readonly Random _rng;
    private readonly LineValidator _validator;
    private readonly List<(BroadcastEvent E, double At, CallTier Tier)> _pending = [];
    private readonly List<(double At, float Sig)> _recent = [];
    private readonly List<double> _routine = [];
    private readonly List<string> _memory = [];
    private readonly List<string> _recentTemplates = [];
    private readonly Dictionary<string, double> _templateUsedAt = [];
    private readonly Dictionary<(string Kind, int Player), double> _lastCall = [];
    private readonly Dictionary<string, double> _lastKind = [];
    private readonly HashSet<string> _seenOnce = [];
    private readonly Queue<(HostSeat Seat, string Text, bool Laugh)> _exchange = new();
    private double _exchangeLast = double.NegativeInfinity;
    private double _lastSpeechEnd = double.NegativeInfinity;
    private double _lastCallStart = double.NegativeInfinity, _lastBigCall = double.NegativeInfinity;
    private double _lastRoutineCall = double.NegativeInfinity, _lastSummary = double.NegativeInfinity;
    private double _reactAt = -1;
    private HostSeat _callSeat = HostSeat.PlayByPlay, _requestSeat = HostSeat.PlayByPlay;
    private bool _replayActive;
    private string? _reviewKind;
    private double _reviewAt = -1, _reviewExpires = -1;
    private double _lastPlayCall = double.NegativeInfinity, _lastTease = double.NegativeInfinity;
    private double _lastNotable = double.NegativeInfinity, _lastBanter = double.NegativeInfinity;
    private bool _speakingChatter;
    private (BroadcastEvent E, double At)? _playReview, _tease;

    public Director(string lang, Random rng, LineValidator validator)
    {
        _lang = lang == "en" ? "en" : "zh-TW";
        _rng = rng;
        _validator = validator;
    }

    /// <summary>The minigame being called (picks its templates and tips).</summary>
    public string GameId { get; set; } = "";

    /// <summary>True when a live writer supplies banter: then the fallback exchanges stay off and <see cref="WantsBanter"/> says when to ask.</summary>
    public bool UseWriter { get; set; }

    /// <summary>Banter is wanted in this phase at all (the caller turns it off for the podium, the gift exchange ...).</summary>
    public bool BanterOn { get; set; } = true;

    /// <summary>What the fallback banter talks about: the game being played, or the party between rounds.</summary>
    public BanterPool.Setting BanterSetting { get; set; } = BanterPool.Setting.Round;

    /// <summary>The caller's own queue is busy (a moment waiting, or an exchange half spoken): major calls wait for it and no banter starts; key calls still go.</summary>
    public bool QueueBusy { get; set; }

    /// <summary>The caps on banter (default <see cref="BanterCaps.None"/>: the party laptop's pacing).</summary>
    public BanterCaps Caps { get; set; } = BanterCaps.None;

    /// <summary>When the last notable event of the round came in (a major or key event; a burst of routine ones counts at its last).</summary>
    public double LastNotable => _lastNotable;

    /// <summary>When the last banter line started (the director's own exchanges and whatever the caller reported with <see cref="NoteBanter"/>).</summary>
    public double LastBanter => _lastBanter;

    /// <summary>The caller started a banter line of its own (the writer's exchange, a piece of trivia): it counts towards <see cref="BanterCaps"/>.</summary>
    public void NoteBanter(double now) => _lastBanter = Math.Max(_lastBanter, now);

    /// <summary>Who talked when (shared over the party): the talk budget and the host balance.</summary>
    public Airtime Air { get; } = new();

    /// <summary>What became of each event (<c>called</c>, <c>dropped:stale</c>, <c>dropped:cooldown</c>, <c>dropped:budget</c>, <c>dropped:priority</c>, <c>batched</c> ...), for the stats.</summary>
    public Action<string>? Outcome { get; set; }

    public IReadOnlyList<string> Memory => _memory;

    /// <summary>True while an instant replay is on screen: live calls that are not big are dropped (the inset shows them and the replay call comes first), banter is not asked for.</summary>
    public bool ReplayActive => _replayActive;

    /// <summary>Review kinds with a template (<c>*.review.kind</c>).</summary>
    public static readonly string[] ReviewKinds = ["overtake", "crash", "jump", "fell", "item", "boost", "steal", "pop", "finish"];

    /// <summary>Forget everything about the last game (the memory of used lines and the airtime stay across games).</summary>
    public void ResetGame(string gameId, double now)
    {
        GameId = gameId;
        _pending.Clear(); _recent.Clear(); _lastCall.Clear(); _lastKind.Clear(); _seenOnce.Clear(); _routine.Clear(); _exchange.Clear();
        _replayActive = false; _reviewKind = null; _reviewAt = -1;
        _reactAt = -1;
        _playReview = null; _tease = null;
        _lastPlayCall = _lastTease = _lastRoutineCall = _lastSummary = _lastBigCall = double.NegativeInfinity;
        _lastSpeechEnd = now;       // the first banter waits for a quiet spell, not for the game start
        _lastNotable = now;         // and, with caps, for a quiet stretch of the game
    }

    /// <summary>The screen changed under the hosts (the ranking screen, the podium): whatever was waiting (calls, answers, the rest of an exchange) is dropped.</summary>
    public void Hush()
    {
        _pending.Clear(); _exchange.Clear();
        _reactAt = -1; _playReview = null; _tease = null; _reviewKind = null;
    }

    /// <summary>How an event is treated: key (cuts through), major (called when there is room) or routine (counted, summarised).</summary>
    public static CallTier TierOf(BroadcastEvent e)
    {
        if (e.Kind is "start" or "winner" || e.Significance >= KeyAt) return CallTier.Key;
        if (e.Big || e.Kind == "replay" || MajorKinds.Contains((e.GameId, e.Kind))) return CallTier.Major;
        return CallTier.Routine;
    }

    private void Count(string outcome) => Outcome?.Invoke(outcome);

    /// <summary>
    /// Counts an event towards the excitement level only: no speech request follows. The crowd uses this when the hosts
    /// are not available (no speech server, the Fallback and crowd-only modes), so the beds still follow the action.
    /// </summary>
    public void Observe(BroadcastEvent e, double now)
    {
        _recent.Add((now, e.Significance));
        if (_recent.Count > 64) _recent.RemoveRange(0, _recent.Count - 64);
    }

    /// <summary>
    /// An instant replay starts (highlight layer): a host calls it ("and here is the replay"), and while it runs live calls that are
    /// not big are dropped. <paramref name="reviewKind"/> (one of <see cref="ReviewKinds"/>, or null for none) is what the other host reviews after it.
    /// </summary>
    public void ReplayStarted(string? reviewKind, int playerId, string? name, double now)
    {
        _replayActive = true;
        _reviewKind = reviewKind is not null && Array.IndexOf(ReviewKinds, reviewKind) >= 0 ? reviewKind : null;
        _reviewAt = -1;
        _playReview = null; _tease = null;          // no talk over the replay
        _pending.RemoveAll(p => !p.E.Big && p.E.Kind != "replay");
        var e = new BroadcastEvent(GameId, "replay", 0, playerId, name, null, 0.6f);
        _pending.Add((e, now, CallTier.Major));
    }

    /// <summary>The replay is over: the other host reviews it (a short analysis) once the line before it has ended, if the talk budget allows.</summary>
    public void ReplayEnded(double now)
    {
        _replayActive = false;
        if (_reviewKind is not null) { _reviewAt = now + 0.4; _reviewExpires = now + ReviewPatience; }
    }

    public void Push(BroadcastEvent e, double now)
    {
        if (e.IsPlay) { PushPlay(e, now); return; }
        Observe(e, now);
        var tier = TierOf(e);
        if (FirstOnly.Contains((e.GameId, e.Kind)) && !_seenOnce.Add(e.Kind)) tier = CallTier.Routine;
        if (tier == CallTier.Routine)
        {
            _routine.Add(now);
            if (Caps.BurstEvents > 0 && _routine.Count(t => now - t <= BurstWindow) >= Caps.BurstEvents) _lastNotable = now;     // a burst of routine events is not a quiet stretch
            // a stronger routine event may be called alone in a long quiet spell; the rest only count towards a summary
            if (e.Significance >= RoutineCallMin && RoutineOpen(now)) _pending.Add((e, now, tier));
            else Count("batched");
            return;
        }
        _lastNotable = now;
        if (e.Significance >= EventFeed.MinSignificance || e.Kind is "start" or "winner") _pending.Add((e, now, tier));
        else Count("batched");
    }

    private bool RoutineOpen(double now) =>
        now - _lastSpeechEnd >= RoutineQuiet && now - _lastRoutineCall >= RoutineGap && now - _lastCallStart >= CallGapSeconds;

    /// <summary>
    /// A good play (<see cref="PlayJudge"/>, kind <c>play.*</c>): it replaces the plain calls of the same moment (the pop, the
    /// steal, the block of the players involved). A strong one (<see cref="PlayMajorAt"/>) is a major call (at most one per <see cref="PlayGapSeconds"/>, <see cref="PlayGapBig"/> for a big one); the others
    /// count as routine (at most one per <see cref="PlayGapSeconds"/>, and only in a quiet spell). A waste is not called: the other
    /// host may tease it lightly when things are quiet.
    /// </summary>
    private void PushPlay(BroadcastEvent e, double now)
    {
        if (e.Play?.Waste == true || e.Kind == "play.waste")
        {
            if (_replayActive || _tease is not null || now - _lastTease < TeaseGapSeconds || _rng.NextDouble() >= TeaseChance) return;
            _tease = (e, now);
            return;
        }
        var tier = e.Significance >= PlayMajorAt ? CallTier.Major : CallTier.Routine;
        if (tier == CallTier.Major) _lastNotable = now;
        // rate limit: too soon after the last play call, the plain calls stay (the excitement already counted the raw events)
        if (e.Significance < EventFeed.MinSignificance || now - _lastPlayCall < (e.Big ? PlayGapBig : PlayGapSeconds)
            || (tier == CallTier.Routine && !RoutineOpen(now))) { Count("batched"); return; }
        int other = e.Play?.OtherId ?? -1;
        _pending.RemoveAll(p => !p.E.IsPlay && p.E.Kind is not ("start" or "winner" or "replay") && Math.Abs(p.E.Tick - e.Tick) <= 2
            && (p.E.PlayerId == e.PlayerId || (other >= 0 && p.E.PlayerId == other)));
        _pending.Add((e, now, tier));
    }

    /// <summary>0..1, recent significance summed with an exponential fade.</summary>
    public double Excitement(double now)
    {
        double sum = 0;
        foreach (var (at, sig) in _recent) sum += sig * Math.Pow(0.5, Math.Max(0, now - at) / ExcitementHalfLife);
        return Math.Clamp(sum / 1.5, 0, 1);
    }

    public Delivery DeliveryFor(BroadcastEvent? e, double now)
    {
        if (e?.Kind == "winner") return Delivery.Dramatic;
        double ex = Excitement(now);
        if (ex >= 0.85) return Delivery.Dramatic;
        return ex >= 0.4 || (e?.Big ?? false) ? Delivery.Shouting : Delivery.Lively;
    }

    /// <summary>Report that a line was heard (start time and length in seconds) and by which host (default: the host of the last request), for the talk budget, the balance and the quiet timer.</summary>
    public void Spoken(double start, double duration, HostSeat? seat = null)
    {
        Air.Spoken(start, duration, seat ?? _requestSeat);
        _lastSpeechEnd = Math.Max(_lastSpeechEnd, start + duration);
        if (_exchange.Count > 0) _exchangeLast = start + duration;
    }

    /// <summary>Fraction of the last minute that speech filled.</summary>
    public double TalkShare(double now) => Air.Share(now);

    /// <summary>Nothing else wants the air and it has been quiet long enough, under the budget, for banter to start.</summary>
    private bool BanterReady(double now, bool speaking) =>
        BanterOn && !speaking && !QueueBusy && !_replayActive && _reviewKind is null && _playReview is null && _tease is null && _reactAt < 0
        && _exchange.Count == 0 && !_pending.Any(p => p.Tier != CallTier.Routine)
        && now - _lastSpeechEnd >= Math.Clamp(RestFactor * Air.LastBurst, QuietSeconds, MaxRest) && now - _lastBigCall >= AfterCallHold && Air.Share(now) < BanterStartShare;

    /// <summary>The writer should be asked for banter now: quiet long enough and under the talk budget (busy races included: banter is what fills their quiet stretches).</summary>
    public bool WantsBanter(double now, bool speaking) => UseWriter && BanterAllowed(now, speaking);

    /// <summary>Banter may start now: <see cref="BanterReady"/> and the <see cref="Caps"/> allow it (the caller's own chatter asks this too).</summary>
    public bool BanterAllowed(double now, bool speaking) => BanterReady(now, speaking) && CapsAllow(now);

    /// <summary>
    /// The <see cref="Caps"/> allow banter at <paramref name="now"/> + <paramref name="ahead"/> if nothing notable happens meanwhile: in a round only
    /// after a quiet stretch of the game and a while after the last banter, between rounds a while after the last chatter.
    /// </summary>
    public bool CapsAllow(double now, double ahead = 0)
    {
        double t = now + ahead;
        if (BanterSetting == BanterPool.Setting.Round)
            return !(Caps.PlayQuietSeconds > 0 && t - _lastNotable < Caps.PlayQuietSeconds) && !(Caps.PlayGapSeconds > 0 && t - _lastBanter < Caps.PlayGapSeconds);
        return !(Caps.BetweenGapSeconds > 0 && t - _lastBanter < Caps.BetweenGapSeconds);
    }

    /// <summary>
    /// Ask what to say now. <paramref name="speaking"/>: a line is being spoken; <paramref name="speakingBanter"/>: it is
    /// banter (so a key call may cut it); <paramref name="speakingChatter"/>: it is chatter, not a line of the show (so, with
    /// <see cref="BanterCaps.MajorCutsBanter"/>, a major call may cut it too; default <paramref name="speakingBanter"/>). Returns null when there is nothing to say yet.
    /// </summary>
    public SpeechRequest? Poll(double now, bool speaking, bool speakingBanter, bool? speakingChatter = null)
    {
        _speakingChatter = speakingChatter ?? speakingBanter;
        if (double.IsNegativeInfinity(_lastSpeechEnd)) _lastSpeechEnd = now;      // the quiet timer starts at the first poll
        int before = _pending.Count;
        _pending.RemoveAll(p => now - p.At > StaleSeconds);
        for (int i = _pending.Count; i < before; i++) Count("dropped:stale");
        if (_replayActive)
        {
            before = _pending.Count;
            _pending.RemoveAll(p => !p.E.Big && p.E.Kind != "replay");     // a live call would talk over the replay
            for (int i = _pending.Count; i < before; i++) Count("dropped:replay");
        }

        if (_pending.Count > 0 && TryCall(now, speaking, speakingBanter) is { } call) return call;
        if (speaking) return null;

        // the rest of an exchange: a quick back-and-forth, nothing cuts in but a key call
        if (_exchange.Count > 0)
        {
            if (now - _exchangeLast > ExchangePatience) _exchange.Clear();
            else if (now - _lastSpeechEnd >= ExchangeGap)
            {
                var (seat, text, laugh) = _exchange.Dequeue();
                _exchangeLast = now;
                _lastBanter = now;
                return Request(seat, text, Delivery.Lively, LineKind.Banter, now, laugh);
            }
            else return null;
        }

        if (_reviewKind is not null && !_replayActive)
        {
            if (_reviewAt < 0 || now > _reviewExpires) { if (now > _reviewExpires) _reviewKind = null; }
            else if (now >= _reviewAt && _pending.Count == 0)
            {
                string kind = _reviewKind;
                _reviewKind = null;
                if (Air.Share(now) < BudgetMax)
                {
                    var t = PickFresh(GameId, "review." + kind, null, now, ColourRepeatSeconds);
                    if (t is not null && _validator.Check(t, playByPlay: false).Ok)
                        return Request(Airtime.Other(_callSeat), t, Delivery.Lively, LineKind.Reaction, now);
                }
            }
        }

        if (_reactAt >= 0)
        {
            if (now > _reactAt + ReactPatience) _reactAt = -1;
            else if (now >= _reactAt)
            {
                _reactAt = -1;
                var t = Air.Share(now) < BudgetMax ? PickFresh(GameId, "react", null, now, ColourRepeatSeconds) : null;
                if (t is not null && _validator.Check(t, playByPlay: false).Ok)
                    return Request(Airtime.Other(_callSeat), t, DeliveryFor(null, now), LineKind.Reaction, now);
            }
        }

        if (_playReview is { } pr)
        {
            if (_replayActive || now > pr.At + ReactPatience) _playReview = null;
            else if (now >= pr.At && _pending.Count == 0)
            {
                _playReview = null;
                if (Air.Share(now) < BudgetMax)
                {
                    var t = PickFresh(GameId, "review." + pr.E.Kind, pr.E.Name, now, ColourRepeatSeconds, pr.E.Item);
                    if (t is not null && _validator.Check(t, playByPlay: false).Ok)
                        return Request(Airtime.Other(_callSeat), t, Delivery.Lively, LineKind.Reaction, now);
                }
            }
        }

        // a wasted item: a light tease, only in a calm moment
        if (_tease is { } tz)
        {
            if (_replayActive || now > tz.At + TeasePatience) _tease = null;
            else if (_pending.Count == 0 && _playReview is null && _reviewKind is null && now - _lastSpeechEnd >= CallSilence && Air.Share(now) < BanterStartShare)
            {
                _tease = null;
                var t = PickFresh(GameId, tz.E.Kind, tz.E.Name, now, ColourRepeatSeconds, tz.E.Item);
                if (t is not null && _validator.Check(t, playByPlay: false).Ok)
                {
                    _lastTease = now;
                    return Request(Air.Lead(), t, Delivery.Lively, LineKind.Reaction, now, laugh: true);
                }
            }
        }

        if (!BanterReady(now, speaking)) return null;

        // a busy stretch that was not called event by event: one summary line now and then
        _routine.RemoveAll(t => now - t > SummaryWindow);
        if (_routine.Count >= SummaryMinEvents && now - _lastSummary >= (Caps.SummaryGapSeconds > 0 ? Caps.SummaryGapSeconds : SummaryGap) && BanterSetting == BanterPool.Setting.Round)
        {
            var t = PickFresh(GameId, "summary", null, now, IdleRepeatSeconds);
            if (t is not null && _validator.Check(t, playByPlay: false).Ok)
            {
                _lastSummary = now;
                _routine.Clear();
                return Request(Air.Lead(), t, DeliveryFor(null, now), LineKind.Summary, now);
            }
        }

        // banter: the writer's (asked for by the caller) or the hosts' own exchange
        if (!UseWriter && CapsAllow(now) && NextExchange(now) is { } first) { _lastBanter = now; return first; }
        return null;
    }

    /// <summary>The best pending event, if one may be called now: see the tiers in the class summary.</summary>
    private SpeechRequest? TryCall(double now, bool speaking, bool speakingBanter)
    {
        double share = Air.Share(now), silence = Air.Silence(now);      // silence since the last line was heard (infinite before the first)
        bool hold = QueueBusy || _exchange.Count > 0;
        // with the caps a major call does not wait behind banter: it cuts the line being said and drops the rest of the exchange
        bool cutsBanter = Caps.MajorCutsBanter;
        bool holdMajor = QueueBusy || (_exchange.Count > 0 && !cutsBanter);
        double majorSilence = cutsBanter && _exchange.Count > 0 ? KeySilence : CallSilence;
        foreach (var p in _pending.OrderByDescending(p => p.Tier).ThenByDescending(p => p.E.Significance).ThenByDescending(p => p.At).ToList())
        {
            var e = p.E;
            bool fixedCall = e.Kind is "start" or "winner";
            string? drop = null;
            bool wait = false;
            switch (p.Tier)
            {
                case CallTier.Key:
                    if (speaking && !speakingBanter) wait = true;                  // never over another call
                    else if (!speaking && silence < KeySilence) wait = true;
                    else if (now - _lastCallStart < MinGapSeconds) wait = true;
                    else if (!fixedCall && share >= KeyBudget) drop = "budget";
                    else if (!fixedCall && Cooling(e, now, KeyKindCooldown)) drop = "cooldown";
                    break;
                case CallTier.Major:
                    if ((speaking && !(cutsBanter && _speakingChatter)) || holdMajor || (!speaking && silence < majorSilence)) wait = true;     // a major call waits for a free moment (and goes stale if there is none)
                    else if (share >= BudgetMax) drop = "budget";
                    else if (now - _lastCallStart < CallGapSeconds) drop = "gap";
                    else if (Cooling(e, now, KindCooldown)) drop = "cooldown";
                    else if (e.IsPlay && now - _lastPlayCall < PlayGapBig) drop = "gap";
                    break;
                default:
                    if (speaking || hold || silence < RoutineQuiet) wait = true;
                    else if (share >= BanterStartShare) drop = "budget";
                    else if (now - _lastRoutineCall < RoutineGap || now - _lastCallStart < CallGapSeconds) drop = "gap";
                    else if (Cooling(e, now, KindCooldown)) drop = "cooldown";
                    else if (e.IsPlay && now - _lastPlayCall < PlayGapSeconds) drop = "gap";
                    break;
            }
            if (wait) return null;          // the best one waits, and nothing lesser jumps ahead of it
            if (drop is not null) { _pending.Remove(p); Count("dropped:" + drop); continue; }

            string? text = null;
            for (int attempt = 0; attempt < 3 && text is null; attempt++)
            {
                var t = PickFresh(e.GameId, e.Kind, e.Name, now, 0, e.Item);
                if (t is not null && _validator.Check(t, playByPlay: true).Ok) text = t;
            }
            _pending.Remove(p);
            if (text is null) { Count("dropped:no-line"); continue; }

            // only the best: whatever else was waiting is dropped (a key event keeps its place)
            int others = _pending.RemoveAll(q => q.Tier != CallTier.Key);
            for (int i = 0; i < others; i++) Count("dropped:priority");
            Count("called");

            var delivery = DeliveryFor(e, now);
            bool cut = speaking;
            if (cut || (cutsBanter && p.Tier != CallTier.Routine)) _exchange.Clear();   // the rest of the banter is gone
            _lastCall[(e.Kind, e.PlayerId)] = now;
            _lastKind[e.Kind] = now;
            _lastCallStart = now;
            if (p.Tier == CallTier.Routine) _lastRoutineCall = now; else _lastBigCall = now;
            var seat = Air.Lead();
            _callSeat = seat;
            if (e.IsPlay)
            {
                _lastPlayCall = now;
                // the other host may add a short review of the play (instead of the generic reaction)
                if (_rng.NextDouble() < PlayReviewChance) _playReview = (e, now + ReactDelay);
            }
            else if (e.Big && e.Kind is not ("start" or "replay") && _rng.NextDouble() < ReactChance) _reactAt = now + ReactDelay;
            string? phrase = cut ? PickFresh(e.GameId, "interrupt", null, now, 0) : null;
            var req = Request(seat, text, delivery, LineKind.Call, now, pbp: true, interrupt: cut, phrase: phrase);
            return req with { CreatedAt = p.At };
        }
        return null;
    }

    private bool Cooling(BroadcastEvent e, double now, double kindCooldown) =>
        (_lastCall.TryGetValue((e.Kind, e.PlayerId), out double last) && now - last < SameEventCooldown)
        || (_lastKind.TryGetValue(e.Kind, out double k) && now - k < kindCooldown);

    /// <summary>Starts a fallback exchange (two hosts, the one whose turn it is opens) and returns its first line.</summary>
    private SpeechRequest? NextExchange(double now)
    {
        var pool = BanterPool.Exchanges(_lang, GameId, BanterSetting);
        if (pool.Count == 0) return null;
        string Key(BanterPool.Line[] ex) => "banter:" + ex[0].Text;
        bool Fresh(BanterPool.Line[] ex) => !(_templateUsedAt.TryGetValue(Key(ex), out double at) && now - at < BanterRepeatSeconds);
        var fresh = pool.Where(Fresh).ToList();
        if (fresh.Count == 0) return null;
        double Last(BanterPool.Line[] ex) => _templateUsedAt.TryGetValue(Key(ex), out double at) ? at : double.NegativeInfinity;
        double oldest = fresh.Min(Last);
        var best = fresh.Where(ex => Last(ex) == oldest).ToList();
        var pick = best[_rng.Next(best.Count)];
        if (pick.Any(l => !_validator.Check(l.Text, playByPlay: false).Ok)) { _templateUsedAt[Key(pick)] = now; return null; }
        _templateUsedAt[Key(pick)] = now;
        var lead = Air.Lead();
        _exchange.Clear();
        foreach (var l in pick.Skip(1)) _exchange.Enqueue((l.Role == BanterPool.Role.A ? lead : Airtime.Other(lead), l.Text, l.Laugh));
        _exchangeLast = now;
        var f = pick[0];
        return Request(f.Role == BanterPool.Role.A ? lead : Airtime.Other(lead), f.Text, Delivery.Lively, LineKind.Banter, now, f.Laugh);
    }

    private SpeechRequest Request(HostSeat seat, string text, Delivery delivery, LineKind kind, double now, bool laugh = false,
        bool pbp = false, bool interrupt = false, string? phrase = null)
    {
        Remember(text);
        _requestSeat = seat;
        Air.Starting(seat);
        _lastSpeechEnd = Math.Max(_lastSpeechEnd, now);
        return new SpeechRequest(seat, text, delivery, pbp, interrupt, phrase) { CreatedAt = now, Kind = kind, Laugh = laugh };
    }

    /// <summary>
    /// A template line for this kind with the name filled in, never the template of the line before (so "X's balloon
    /// popped!" is not followed by "Y's balloon popped!"), not one of the last <see cref="NoRepeatLines"/> while another
    /// choice exists, and not one used less than <paramref name="minGap"/> seconds ago; among the rest the ones not used for longest come first. Null (say nothing) when every choice is too
    /// recent: silence beats a repeated phrase.
    /// </summary>
    private string? PickFresh(string gameId, string kind, string? name, double now, double minGap, string? item = null)
    {
        var pool = TemplateLines.Candidates(_lang, gameId, kind);
        // an item slot needs an item name: without one only the lines that do not name it
        // and with one, the lines that name it (the others are for an unknown item)
        if (string.IsNullOrWhiteSpace(item)) pool = pool.Where(t => !t.Contains("{item}", StringComparison.Ordinal)).ToArray();
        else if (pool.Any(t => t.Contains("{item}", StringComparison.Ordinal)) && pool.Any(t => !t.Contains("{item}", StringComparison.Ordinal)))
            pool = pool.Where(t => t.Contains("{item}", StringComparison.Ordinal)).ToArray();
        if (pool.Length == 0) return null;
        bool GapOk(string t) => !(_templateUsedAt.TryGetValue(t, out double at) && now - at < minGap);
        var ok = pool.Where(t => !_recentTemplates.Contains(t) && GapOk(t)).ToArray();
        // a small pool: anything but the very last template (never the same phrase twice in a row)
        if (ok.Length == 0) ok = pool.Where(t => (_recentTemplates.Count == 0 || t != _recentTemplates[^1]) && GapOk(t)).ToArray();
        if (ok.Length == 0) return null;
        double Last(string t) => _templateUsedAt.TryGetValue(t, out double at) ? at : double.NegativeInfinity;
        double oldest = ok.Min(Last);
        var best = ok.Where(t => Last(t) == oldest || !_memory.Any(m => SameTemplate(m, t))).ToArray();
        string tpl = best[_rng.Next(best.Length)];
        _recentTemplates.Add(tpl);
        if (_recentTemplates.Count > NoRepeatLines) _recentTemplates.RemoveAt(0);
        _templateUsedAt[tpl] = now;
        string who = string.IsNullOrWhiteSpace(name) ? (_lang == "en" ? "a player" : "某位玩家") : name;
        var text = tpl.Replace("{name}", who);
        return item is null ? text : text.Replace("{item}", item);
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, System.Text.RegularExpressions.Regex> TemplateShapes = new();

    /// <summary>The line was made from this template, whatever name (and item) fills it.</summary>
    private static bool SameTemplate(string line, string template)
    {
        if (!template.Contains('{')) return line == template;
        var rx = TemplateShapes.GetOrAdd(template, t =>
        {
            var parts = System.Text.RegularExpressions.Regex.Split(t, @"\{(?:name|item)\}").Select(System.Text.RegularExpressions.Regex.Escape);
            return new System.Text.RegularExpressions.Regex("^" + string.Join(".+", parts) + "$", System.Text.RegularExpressions.RegexOptions.Singleline);
        });
        return rx.IsMatch(line);
    }

    /// <summary>Record a line (also one written by the live writer) so it is not repeated soon.</summary>
    public void Remember(string text)
    {
        _memory.Add(text);
        if (_memory.Count > MemorySize) _memory.RemoveAt(0);
    }
}
