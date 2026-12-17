using PartyElephant.Core.Contracts;

namespace PartyElephant.Core;

/// <summary>
/// Perpetual mode (docs/ONLINE_SERVICE_PLAN.md item 2): the always-on online game. Only active when
/// <see cref="SessionOptions.Perpetual"/> is set; every hook in the other Session files checks <see cref="IsPerpetual"/>
/// first, so a party game behaves exactly as before.
/// <list type="bullet">
/// <item>No pauses but a phone's settings sheet and a graphics adjustment (their usual limits). A disconnect or quit during a
/// round takes the player out of that round (not scored); a rejoin or a new join is Late until the next minigame.</item>
/// <item>A rotation is one pass of the enabled minigames, then a timed podium (<see cref="RotationFinished"/>), then a new
/// rotation with the scores reset. No White Elephant. It starts by itself with at least one human online and idles in the
/// lobby with none (after <see cref="PerpetualOptions.IdleGraceSeconds"/>).</item>
/// <item>Practice ends when everyone is Ready or after <see cref="PerpetualOptions.PracticeCapSeconds"/>.</item>
/// <item>Filler bots (<see cref="PlayerState.Filler"/>, skill <see cref="PerpetualOptions.FillSkill"/>) top the field up to
/// <see cref="PerpetualOptions.MinPlayers"/> at every minigame boundary, where departed players are also pruned.</item>
/// <item>The ranking of a rotation covers everyone scored in at least one of its rounds, also after they left.</item>
/// </list>
/// </summary>
public sealed partial class Session
{
    /// <summary>A round was scored (both modes; raised as round results begin). The record carries the participants with their
    /// player keys and bot tags. Handlers run on the session's loop thread; an exception in one is caught (event "listenerError").</summary>
    public event Action<RoundRecord>? RoundFinished;

    /// <summary>Perpetual mode: a rotation ended (raised as its podium begins, when at least one round was scored).</summary>
    public event Action<RotationRecord>? RotationFinished;

    /// <summary>Perpetual mode is on.</summary>
    public bool IsPerpetual => _opt.Perpetual is not null;

    /// <summary>The current perpetual options (null for a party game).</summary>
    public PerpetualOptions? Perpetual => _opt.Perpetual;

    /// <summary>Ticks in a row with no human online during a rotation (the idle grace).</summary>
    private int _idleTicks;

    private PerpetualState Pst => State.Perpetual ??= new();

    /// <summary>
    /// Change the perpetual options at runtime (admin). Values are clamped. The new practice cap and podium time apply from
    /// the next tick; the bot count and skill at the next minigame boundary; the minigames from the next rotation. A party
    /// session may be switched to perpetual mode only in the lobby (its bots leave).
    /// </summary>
    public void SetPerpetual(PerpetualOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        bool was = IsPerpetual;
        if (!was && State.Phase != Phase.Lobby) throw new InvalidOperationException("Perpetual mode can only be turned on in the lobby.");
        var o = options.Normalized(_opt.KnownMinigames(), _opt.MaxPlayers);
        _opt = _opt with { Perpetual = o };
        State.Perpetual ??= new();
        if (!was)
        {
            State.Settings = PinPerpetualSettings(State.Settings);
            foreach (var bot in State.Players.Where(p => p.IsBot).ToList()) RemovePlayer(bot, "perpetual");
        }
        Emit("perpetualChanged", new { o.MinPlayers, o.PracticeCapSeconds, o.PodiumSeconds, o.FillSkill, o.Minigames, o.IdleGraceSeconds });
    }

    /// <summary>The settings a perpetual game runs with: no White Elephant, no time limit, no host bot total (filler bots instead).</summary>
    private static GameSettings PinPerpetualSettings(GameSettings s) =>
        s with { WhiteElephant = false, BonusGifts = 0, TotalPlayers = null, TimeLimitMinutes = null };

    /// <summary>The minigames of the next rotation: the options' list (known ids only) or every known minigame.</summary>
    public IReadOnlyList<string> RotationMinigames()
    {
        var known = _opt.KnownMinigames();
        var chosen = _opt.Perpetual?.Minigames?.Where(known.Contains).ToList();
        return chosen is { Count: > 0 } ? chosen : known.ToList();
    }

    /// <summary>Registered humans with a live connection (who keep a rotation going).</summary>
    public int HumansOnline => State.Players.Count(p => !p.IsBot && p.Registered && !p.Left && p.Connected);

    /// <summary>
    /// The current rotation's ranking (everyone scored at least once, players who left included), best first: total points,
    /// then the sum of squared round points, then who was scored first. Empty for a party game.
    /// </summary>
    public IReadOnlyList<RotationStanding> RotationStandings() =>
        State.Perpetual is not { } pst ? [] :
        pst.Standings.OrderByDescending(s => s.TotalPoints).ThenByDescending(s => s.SquaredPoints).ThenBy(s => s.FirstSeq).ToList();

    // ------------------------------------------------------------------ admin controls

    /// <summary>
    /// Admin "skip": the kart pick or practice ends now; a minigame in its countdown or run is dropped unscored and the next
    /// round (or the podium) follows; round results and the podium move on. False in the lobby.
    /// </summary>
    public bool Skip()
    {
        var st = State;
        switch (st.Phase)
        {
            case Phase.Pick:
            case Phase.Practice:
                return ForceStart();
            case Phase.Countdown:
            case Phase.Playing:
                _game = null;
                Emit("roundSkipped", new { round = st.RoundIndex + 1, minigame = st.Order[st.RoundIndex] });
                if (IsLastRound) GoPodium(); else BeginRound(st.RoundIndex + 1, restart: false);
                return true;
            case Phase.RoundResults:
            case Phase.Podium:
                return Next();
            default:
                return false;
        }
    }

    /// <summary>Perpetual mode, admin "reset": the current rotation stops (unrecorded; rounds already scored were reported) and a
    /// new one starts at once with the scores reset (or the game idles when no human is online). False for a party game.</summary>
    public bool ResetRotation()
    {
        if (!IsPerpetual) return false;
        _game = null;
        Emit("rotationReset", new { rotation = Pst.Rotation });
        NextRotation();
        return true;
    }

    // ------------------------------------------------------------------ flow

    /// <summary>Perpetual part of <see cref="Tick"/>: auto-start, the idle grace. True when the tick is done.</summary>
    private bool TickPerpetual()
    {
        var st = State;
        if (st.Phase is Phase.Lobby or Phase.Finished)
        {
            _idleTicks = 0;
            if (HumansOnline > 0) StartRotation();
            else if (st.Phase == Phase.Finished) GoIdle();
            return true;
        }
        TickDropGrace();
        if (HumansOnline > 0) { _idleTicks = 0; return false; }
        if (++_idleTicks >= SessionOptions.Ticks(_opt.Perpetual!.IdleGraceSeconds)) { GoIdle(); return true; }
        return false;
    }

    /// <summary>A new rotation: scores reset, one shuffled pass of the minigames, first round.</summary>
    private void StartRotation()
    {
        var st = State;
        var pst = Pst;
        var games = RotationMinigames();
        if (games.Count == 0) return;
        var now = _opt.Clock();
        ResetRotationState();
        pst.Rotation++;
        pst.RotationStartedAt = now;
        st.GameId = NewGameId(now);
        st.CreatedAt = now;
        st.StartedAt = now;
        st.FinishedAt = null;
        st.Settings = PinPerpetualSettings(st.Settings) with { Minigames = [.. games], Rounds = games.Count };
        st.Order.Clear();
        st.OrderAnchor = 0;
        MinigameOrder.Fill(st.Order, 0, games, games.Count, NextRng());
        if (st.Order.Count > 1 && st.Order[0] == pst.LastMinigame)
        {
            int j = 1 + NextRng().Next(st.Order.Count - 1);
            (st.Order[0], st.Order[j]) = (st.Order[j], st.Order[0]);
        }
        st.Demo = false;
        st.ManualPause = false;
        st.HostUnfocused = false;
        st.EndedByTimeLimit = false;
        st.TrimBotsToZero = false;
        st.WhiteElephant = null;
        st.PlayTicks = 0;
        _idleTicks = 0;
        Emit("rotationStarted", new { rotation = pst.Rotation, order = st.Order.ToArray() });
        Emit("gameStarted", new { order = st.Order.ToArray() });
        BeginRound(0, restart: false);
    }

    /// <summary>Scores, rounds and standings back to zero (players stay).</summary>
    private void ResetRotationState()
    {
        var st = State;
        var pst = Pst;
        _game = null;
        foreach (var p in st.Players) { p.RoundPoints.Clear(); p.Ready = false; }
        st.RoundIndex = -1;
        st.Participants.Clear();
        st.Rounds.Clear();
        st.SettingsLog.Clear();
        st.PhaseTicks = 0; st.PhaseElapsed = 0; st.ResumeTicks = 0;
        pst.Standings.Clear();
        pst.NextStandingSeq = 1;
        pst.Dropped.Clear();
    }

    /// <summary>After the podium (or an admin reset): the departed leave, then a new rotation or the idle lobby.</summary>
    private void NextRotation()
    {
        var st = State;
        if (st.RoundIndex >= 0 && st.RoundIndex < st.Order.Count) Pst.LastMinigame = st.Order[st.RoundIndex];
        PruneDeparted();
        if (HumansOnline > 0) StartRotation(); else GoIdle();
    }

    /// <summary>No human online: every bot and departed player leaves, the scores reset, the lobby waits for the next human.</summary>
    private void GoIdle()
    {
        var st = State;
        _idleTicks = 0;
        _dropIn.Clear();
        if (st.RoundIndex >= 0 && st.RoundIndex < st.Order.Count) Pst.LastMinigame = st.Order[st.RoundIndex];
        foreach (var p in st.Players.Where(p => p.Registered && (p.IsBot || p.Left || !p.Connected)).ToList()) RemovePlayer(p, "idle");
        ResetRotationState();
        foreach (var p in st.Players) p.Late = false;
        st.Order.Clear();
        st.OrderAnchor = 0;
        st.StartedAt = null;
        st.ManualPause = false;
        st.WhiteElephant = null;
        SetPhase(Phase.Lobby);
        Emit("idle", new { rotation = Pst.Rotation });
    }

    /// <summary>Perpetual part of <see cref="BeginRound"/> (a minigame boundary): prune the departed, let the humans online
    /// in, and swap filler bots for humans (or back) to reach <see cref="PerpetualOptions.MinPlayers"/>.</summary>
    private void PerpetualRoundBoundary()
    {
        PruneDeparted();
        Pst.Dropped.Clear();
        _dropIn.Clear();
        SyncFillers();
    }

    /// <summary>Removes players who left, or humans whose phone is gone (their rotation standing stays).</summary>
    private void PruneDeparted()
    {
        foreach (var p in State.Players.Where(p => p.Registered && (p.Left || (!p.IsBot && !p.Connected))).ToList())
            RemovePlayer(p, "pruned");
    }

    private void RemovePlayer(PlayerState p, string why)
    {
        State.Players.Remove(p);
        _inputs.Remove(p.Id);
        RallyGarage.Remove(p.Id);
        Emit("playerLeft", new { playerId = p.Id, removed = true, bot = p.IsBot, why });
    }

    /// <summary>Filler bots to <see cref="PerpetualOptions.MinPlayers"/> minus the humans online (and any other bots): the newest
    /// fillers leave first; new ones join with the fill skill.</summary>
    private void SyncFillers()
    {
        var o = _opt.Perpetual!;
        var st = State;
        int humans = HumansOnline;
        int otherBots = st.Players.Count(p => p.IsBot && !p.Filler && p.Registered && !p.Left);
        int want = Math.Max(0, Math.Min(o.MinPlayers, _opt.MaxPlayers) - humans - otherBots);
        var fillers = st.Players.Where(p => p.Filler && !p.Left).OrderBy(p => p.JoinSeq).ToList();
        for (int i = fillers.Count - 1; i >= want; i--) RemovePlayer(fillers[i], "swap");
        foreach (var f in fillers.Take(want)) f.BotSkillOverride = o.FillSkill;
        for (int i = fillers.Count; i < want; i++)
            if (AddBotCore(b => { b.Filler = true; b.BotSkillOverride = o.FillSkill; }) is null) break;
    }

    /// <summary>
    /// Perpetual: a registering human needs a seat and all are taken. A departed player not in the running round gives theirs
    /// up first, then a filler bot (one outside the round, else the newest; a bot taken out of a running round is not scored).
    /// </summary>
    private bool FreeSlotPerpetual()
    {
        var st = State;
        bool InRound(PlayerState p) => IsRoundRunning(st.Phase) && st.Participants.Contains(p.Id);
        var victim = st.Players.Where(p => p.Slot >= 0 && p.Registered && (p.Left || (!p.IsBot && !p.Connected)) && !InRound(p)).OrderBy(p => p.JoinSeq).FirstOrDefault()
                  ?? st.Players.Where(p => p.Filler && !InRound(p)).OrderByDescending(p => p.JoinSeq).FirstOrDefault()
                  ?? st.Players.Where(p => p.Filler).OrderByDescending(p => p.JoinSeq).FirstOrDefault();
        if (victim is null) return false;
        if (InRound(victim)) RemoveFromPlay(victim); // practice: out of the list; a run: eliminated, dropped (unscored)
        RemovePlayer(victim, "seat");
        return LowestFreeSlot() >= 0;
    }

    /// <summary>Perpetual: players whose phone went away mid-round, and the ticks until they are dropped from it (DropAfterGrace).</summary>
    private readonly Dictionary<int, int> _dropIn = new();

    /// <summary>Perpetual: a phone gone mid-round is dropped from the round after <see cref="PerpetualOptions.IdleGraceSeconds"/> unless it
    /// says hello again first (a page reload: the same kart races on, its input idle meanwhile).</summary>
    private void DropAfterGrace(PlayerState p)
    {
        int grace = SessionOptions.Ticks(_opt.Perpetual!.IdleGraceSeconds);
        if (grace <= 0) DropFromRound(p);
        else _dropIn[p.Id] = grace;
    }

    /// <summary>Counts down the reconnect graces (every perpetual tick outside the lobby); a phone still away is dropped from the round.</summary>
    private void TickDropGrace()
    {
        if (_dropIn.Count == 0) return;
        foreach (var id in _dropIn.Keys.ToList())
        {
            int left = _dropIn[id] - 1;
            if (left > 0) { _dropIn[id] = left; continue; }
            _dropIn.Remove(id);
            if (Player(id) is { Connected: false, Left: false, Registered: true } p && State.Phase != Phase.Lobby) DropFromRound(p);
        }
    }

    /// <summary>Perpetual: a disconnect during a round takes the player out of it (no pause); they are Late until the next minigame.</summary>
    private void DropFromRound(PlayerState p)
    {
        p.Late = true;
        p.Ready = false;
        if (IsRoundRunning(State.Phase) && State.Participants.Contains(p.Id)) RemoveFromPlay(p);
    }

    /// <summary>Perpetual: a dropped player is not scored in the round they dropped out of.</summary>
    private bool IsDropped(int playerId) => State.Perpetual is { } pst && pst.Dropped.Contains(playerId);

    /// <summary>Perpetual: a player registering again (new id after being pruned) gets back their points of this rotation.</summary>
    private void RestoreStanding(PlayerState p)
    {
        if (State.Perpetual is not { } pst) return;
        var s = pst.Standings.FirstOrDefault(x => p.Keys.Contains(x.PlayerKey));
        if (s is null) return;
        s.PlayerId = p.Id;
        p.RoundPoints = new Dictionary<int, int>(s.RoundPoints);
    }

    // ------------------------------------------------------------------ records

    /// <summary>The scored participants of a round, with keys and bot tags (place order).</summary>
    private List<RoundParticipant> RoundParticipants(IReadOnlyList<RoundPlacement> points)
    {
        var list = new List<RoundParticipant>(points.Count);
        foreach (var rp in points)
            if (Player(rp.PlayerId) is { } p)
                list.Add(new RoundParticipant(p.Id, p.PlayerKey, p.Name ?? "", p.AvatarId ?? "", p.IsBot, p.Filler, rp.Place, rp.Points));
        return list;
    }

    private void UpdateStandings(RoundRecord record)
    {
        var pst = Pst;
        foreach (var part in record.Participants.OrderBy(x => Player(x.PlayerId)?.JoinSeq ?? long.MaxValue))
        {
            var s = pst.Standings.FirstOrDefault(x => x.PlayerKey == part.PlayerKey);
            if (s is null) { s = new RotationStanding { PlayerKey = part.PlayerKey, FirstSeq = pst.NextStandingSeq++ }; pst.Standings.Add(s); }
            s.PlayerId = part.PlayerId;
            s.Name = part.Name;
            s.AvatarId = part.AvatarId;
            s.IsBot = part.IsBot;
            s.Filler = part.Filler;
            s.RoundPoints[record.Index] = part.Points;
        }
    }

    private RotationRecord BuildRotationRecord()
    {
        var st = State;
        var pst = Pst;
        var ranking = RotationStandings().Select((s, i) => new RotationRank(
            i + 1, s.PlayerId, s.PlayerKey, s.Name, s.AvatarId, s.IsBot, s.Filler, s.TotalPoints, s.SquaredPoints, s.RoundsPlayed)).ToList();
        return new RotationRecord(pst.Rotation, st.GameId, pst.RotationStartedAt ?? st.StartedAt ?? st.CreatedAt, _opt.Clock(),
            st.Order.ToArray(), st.Rounds.OrderBy(r => r.Index).ToList(), ranking);
    }

    private PerpetualView BuildPerpetualView()
    {
        var o = _opt.Perpetual!;
        var present = State.Players.Select(p => p.Id).ToHashSet();
        var standings = RotationStandings().Select((s, i) => new PerpetualStandingView(
            i + 1, present.Contains(s.PlayerId) ? s.PlayerId : null, s.Name, s.AvatarId, s.IsBot, s.TotalPoints, s.RoundsPlayed)).ToList();
        return new PerpetualView(Pst.Rotation, State.Phase == Phase.Lobby, o.MinPlayers, o.PracticeCapSeconds, o.PodiumSeconds,
            RotationMinigames(), standings);
    }

    /// <summary>Calls every handler, so one failing listener (the player store) neither stops the others nor the game loop.</summary>
    private void Raise<T>(Action<T>? handler, T arg, string name)
    {
        if (handler is null) return;
        foreach (var d in handler.GetInvocationList().Cast<Action<T>>())
        {
            try { d(arg); }
            catch (Exception ex) { Emit("listenerError", new { @event = name, error = ex.Message }); }
        }
    }
}
