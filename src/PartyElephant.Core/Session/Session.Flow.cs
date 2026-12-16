using PartyElephant.Core.Contracts;

namespace PartyElephant.Core;

public sealed partial class Session
{
    // ------------------------------------------------------------------ pause

    /// <summary>Players whose connection/visibility can pause the game right now.</summary>
    private IEnumerable<PlayerState> ActivePlayers()
    {
        var st = State;
        if (IsRoundPhase(st.Phase))
            return st.Players.Where(p => !p.IsBot && !p.Left && st.Participants.Contains(p.Id) && !IsDropped(p.Id));
        if (st.Phase is Phase.Podium or Phase.WhiteElephant)
            return st.Players.Where(p => !p.IsBot && !p.Left && p.Registered && !p.Late);
        return [];
    }

    public IReadOnlyList<PauseInfo> PauseReasons()
    {
        var st = State;
        var list = new List<PauseInfo>();
        if (st.Phase == Phase.Finished) return list;
        // Perpetual mode never pauses for the host, a manual pause, a dropped phone or a hidden page: only the settings
        // sheet and graphics adjustments hold the game (with their usual limits).
        bool perpetual = IsPerpetual;
        if (st.ManualPause && !perpetual) list.Add(new(PauseReason.Manual));
        if (st.Phase == Phase.Lobby) return list;
        if (st.HostUnfocused && !perpetual) list.Add(new(PauseReason.HostUnfocused));
        foreach (var p in ActivePlayers())
        {
            if (p.PauseWaived) continue;
            if (!p.Connected) { if (!perpetual) list.Add(new(PauseReason.PhoneDisconnected, p.Id)); }
            else if (p.Hidden) { if (!perpetual) list.Add(new(PauseReason.PhoneHidden, p.Id)); }
            else if (HoldsForGfx(p)) list.Add(new(PauseReason.GraphicsAdjust, p.Id, GfxSecondsLeft())); // Session.GraphicsPause.cs
            else if (HoldsForSettings(p))
                list.Add(new(PauseReason.PhoneSettings, p.Id, SettingsTicksLeft(p) is var left && left > 0 ? (left + SessionOptions.TickRate - 1) / SessionOptions.TickRate : 0,
                    p.SettingsTicks >= SessionOptions.Ticks(_opt.SettingsSkipSeconds)));
        }
        return list;
    }

    // ------------------------------------------------------------------ settings pause (a phone's settings sheet during play)

    /// <summary>Only a minigame being played for real waits for a player in settings: the start countdown and the run
    /// itself. Practice, results, podium, white elephant and the lobby carry on (nothing there runs against the clock).</summary>
    private bool SettingsPausePhase => State.Phase is Phase.Countdown or Phase.Playing;

    /// <summary>The player's open settings sheet holds the game now (connection and visibility reasons come first; a
    /// graphics adjustment of theirs stands for it, so its clock stops meanwhile).</summary>
    private bool HoldsForSettings(PlayerState p) => SettingsPausePhase && p.InSettings && !p.SettingsWaived && p.Connected && !p.Hidden && !p.PauseWaived && !HoldsForGfx(p);

    /// <summary>Ticks until this opening stops holding the game: the per-opening limit or what is left of the round budget.</summary>
    private int SettingsTicksLeft(PlayerState p) =>
        Math.Min(SessionOptions.Ticks(_opt.SettingsPauseSeconds) - p.SettingsTicks, SessionOptions.Ticks(_opt.SettingsBudgetSeconds) - p.SettingsRoundTicks);

    /// <summary>
    /// Phone `settings {open}`: the player opened or closed the settings sheet. During the start countdown or the run of
    /// a minigame they take part in, an open sheet pauses the game for everyone (deterministically: the session simply
    /// does not tick) until it closes, times out or the wait is skipped; elsewhere it changes nothing but the flag.
    /// </summary>
    public void SetInSettings(int playerId, bool open)
    {
        var p = Player(playerId);
        if (p is null || p.IsBot || p.InSettings == open) return;
        p.InSettings = open;
        p.SettingsTicks = 0;
        p.SettingsWaived = false;
        if (open)
        {
            p.PauseWaived = false;
            // the round's settings budget is spent: the sheet opens, but the game no longer waits
            if (p.SettingsRoundTicks >= SessionOptions.Ticks(_opt.SettingsBudgetSeconds)) p.SettingsWaived = true;
        }
        bool holds = HoldsForSettings(p) && ActivePlayers().Contains(p);
        Emit(open ? "settingsOpened" : "settingsClosed", new { playerId, pauses = holds, budgetSpent = open && p.SettingsWaived });
    }

    /// <summary>
    /// "Don't wait": stops every settings pause that may be skipped (open for at least <see cref="SessionOptions.SettingsSkipSeconds"/>).
    /// <paramref name="byPlayerId"/> = a phone (must be an active, connected human not in settings itself); null = the host,
    /// who may skip at once. The skipped sheets stay open; their phones are told. False when nothing was skipped.
    /// </summary>
    public bool SkipSettingsWait(int? byPlayerId)
    {
        if (byPlayerId is { } by && (Player(by) is not { IsBot: false, Left: false, Connected: true, Registered: true } bp || bp.InSettings)) return false;
        var skipped = new List<int>();
        foreach (var p in ActivePlayers())
        {
            if (!HoldsForSettings(p)) continue;
            if (byPlayerId is not null && p.SettingsTicks < SessionOptions.Ticks(_opt.SettingsSkipSeconds)) continue;
            p.SettingsWaived = true;
            skipped.Add(p.Id);
        }
        if (skipped.Count == 0) return false;
        Emit("settingsSkipped", new { by = byPlayerId, playerIds = skipped });
        return true;
    }

    /// <summary>Counts the settings pauses (every tick of a minigame phase, paused or not) and ends the ones that ran out.</summary>
    private void TickSettingsPause()
    {
        if (!SettingsPausePhase) return;
        int skip = SessionOptions.Ticks(_opt.SettingsSkipSeconds);
        foreach (var p in ActivePlayers())
        {
            if (!HoldsForSettings(p)) continue;
            p.SettingsTicks++;
            p.SettingsRoundTicks++;
            int left = SettingsTicksLeft(p);
            if (left <= 0)
            {
                p.SettingsWaived = true;
                Emit("settingsTimeout", new { playerId = p.Id });
            }
            else if (left % SessionOptions.TickRate == 0 || p.SettingsTicks == skip) Touch(); // the seconds shown, "skip" unlocked
        }
    }

    public bool Paused => PauseReasons().Count > 0;
    /// <summary>Paused, or counting down to resume: the game clock is stopped.</summary>
    public bool Frozen => Paused || State.ResumeTicks > 0;

    public void Pause()
    {
        if (State.ManualPause || State.Phase == Phase.Finished || IsPerpetual) return; // perpetual: no manual pause
        State.ManualPause = true;
        Touch(); // the "paused" event is emitted by the next Tick
    }

    /// <summary>
    /// Host resume: clears the manual pause and the host-focus flag, and waives current phone problems
    /// (a phone that is still away will not hold the game; it pauses again on its next drop).
    /// </summary>
    public void Resume()
    {
        State.ManualPause = false;
        State.HostUnfocused = false;
        foreach (var p in ActivePlayers()) if (!p.Connected || p.Hidden) p.PauseWaived = true;
        SkipSettingsWait(null); // players still in their settings no longer hold the game (their sheets stay open)
        Touch();
    }

    public void SetHostFocused(bool focused)
    {
        if (State.HostUnfocused == !focused || IsPerpetual) return; // perpetual: there is no host window
        State.HostUnfocused = !focused;
        Touch();
    }

    // ------------------------------------------------------------------ flow commands

    public bool Start()
    {
        var st = State;
        if (IsPerpetual)
        {
            // perpetual: a rotation starts by itself with a human online; Start only brings that forward
            if (st.Phase != Phase.Lobby || HumansOnline == 0) return false;
            StartRotation();
            return true;
        }
        if (st.Phase != Phase.Lobby || !st.Players.Any(p => p.Registered && !p.Left)) return false;
        st.StartedAt = _opt.Clock();
        st.Demo = AllBots; // every player is a bot: the game plays itself and never goes to history
        st.Settings = st.Settings.Normalized(_opt.KnownMinigames());
        st.Order.Clear();
        st.OrderAnchor = 0;
        MinigameOrder.Fill(st.Order, 0, st.Settings.Minigames, st.Settings.Rounds, NextRng());
        st.PlayTicks = 0;
        st.ManualPause = false;
        // Phones that are away when the game starts never hold it up: they wait for the next minigame (late).
        foreach (var p in st.Players) if (p.Registered && !p.IsBot && !p.Left && !p.Connected) p.Late = true;
        Emit("gameStarted", new { order = st.Order.ToArray() });
        BeginRound(0, restart: false);
        return true;
    }

    /// <summary>Host force start: practice → countdown without waiting for Ready; kart pick → practice at once (everyone keeps the
    /// colour and talent they hold now).</summary>
    public bool ForceStart()
    {
        if (State.Phase == Phase.Pick) { EndPick(); return true; }
        if (State.Phase != Phase.Practice) return false;
        BeginCountdown();
        return true;
    }

    /// <summary>Host "continue": skips round results, leaves the podium.</summary>
    public bool Next()
    {
        switch (State.Phase)
        {
            case Phase.RoundResults: AfterRoundResults(); return true;
            case Phase.Podium: AfterPodium(); return true;
            default: return false;
        }
    }

    // ------------------------------------------------------------------ tick

    /// <summary>Advance one fixed step (1/60 s).</summary>
    public void Tick()
    {
        var st = State;
        if (IsPerpetual && TickPerpetual()) return; // auto-start, idle (Session.Perpetual.cs)
        if (st.Phase is Phase.Lobby or Phase.Finished)
        {
            if (_pausedLastTick && !Paused) { _pausedLastTick = false; Emit("resumed"); }
            else if (!_pausedLastTick && Paused) { _pausedLastTick = true; Emit("paused", new { reasons = PauseReasons() }); }
            return;
        }

        TickSettingsPause();
        TickGraphicsPause();
        if (Paused)
        {
            if (st.ResumeTicks != 0) { st.ResumeTicks = 0; Touch(); }
            if (!_pausedLastTick) { _pausedLastTick = true; Emit("paused", new { reasons = PauseReasons() }); }
            return;
        }
        if (_pausedLastTick)
        {
            _pausedLastTick = false;
            // The 3-2-1 only matters while a minigame is played for real. Elsewhere the game carries on at once:
            // the start countdown is a 3-2-1 itself (two in a row after a restore), practice is not scored, and
            // results, podium and white elephant are not real-time.
            if (st.Phase == Phase.Playing)
            {
                st.ResumeTicks = SessionOptions.Ticks(_opt.ResumeSeconds);
                Emit("resuming", new { seconds = _opt.ResumeSeconds });
            }
            else { Emit("resumed"); Touch(); }
        }
        if (st.ResumeTicks > 0)
        {
            st.ResumeTicks--;
            if (st.ResumeTicks % SessionOptions.TickRate == 0) Touch();
            if (st.ResumeTicks == 0) Emit("resumed");
            return;
        }

        if (IsRoundPhase(st.Phase)) st.PlayTicks++;
        st.PhaseElapsed++;

        if (TimeUp && st.Settings.TimeLimitMode == TimeLimitMode.Abort && IsRoundRunning(st.Phase))
        {
            AbortRoundForTimeLimit();
            return;
        }

        switch (st.Phase)
        {
            case Phase.Pick: TickPick(); break;
            case Phase.Practice: TickPractice(); break;
            case Phase.Countdown:
                if (--st.PhaseTicks <= 0) BeginPlaying();
                else if (st.PhaseTicks % SessionOptions.TickRate == 0) Touch();
                break;
            case Phase.Playing: TickPlaying(); break;
            case Phase.RoundResults:
                if (--st.PhaseTicks <= 0) AfterRoundResults();
                break;
            case Phase.Podium:
                if (IsPerpetual) { if (--st.PhaseTicks <= 0) AfterPodium(); }
                else if (st.Demo ? st.PhaseElapsed >= SessionOptions.Ticks(_opt.DemoPodiumSeconds)
                            : _opt.PodiumSeconds is not null && --st.PhaseTicks <= 0) AfterPodium();
                break;
            case Phase.WhiteElephant: TickWhiteElephant(); break;
        }
    }

    private void SetPhase(Phase phase, int ticks = 0)
    {
        State.Phase = phase;
        State.PhaseTicks = ticks;
        State.PhaseElapsed = 0;
        Emit("phase", new { phase, round = State.RoundIndex + 1 });
    }

    private List<MinigamePlayer> ParticipantList()
    {
        // Slot = the player's stable game slot (0..35; may have gaps after quits), the same number the TV and phones use.
        var list = new List<MinigamePlayer>();
        foreach (var p in State.Players.Where(p => State.Participants.Contains(p.Id)).OrderBy(p => p.JoinSeq))
            list.Add(new MinigamePlayer(p.Id, p.Slot, p.Name ?? "", p.AvatarId ?? "", p.IsBot));
        return list;
    }

    private void BeginRound(int index, bool restart)
    {
        var st = State;
        st.RoundIndex = index;
        if (index >= st.Order.Count)
            MinigameOrder.Fill(st.Order, st.OrderAnchor, st.Settings.Minigames, Math.Max(st.Settings.Rounds, index + 1), NextRng());
        bool perpetual = IsPerpetual;
        if (perpetual) PerpetualRoundBoundary(); // prune the departed, swap filler bots (Session.Perpetual.cs)
        foreach (var p in st.Players)
        {
            p.Ready = false;
            p.Car = null;                                                        // chosen again by the kart pick of a kart round
            p.SettingsRoundTicks = 0; p.SettingsTicks = 0; p.SettingsWaived = false; // a fresh settings budget each round
            if (perpetual) { if (p.Registered && !p.Left) p.Late = !(p.IsBot || p.Connected); continue; } // perpetual: everyone online plays
            // A late joiner who is not connected keeps waiting (restored rounds take everyone back).
            if (p.Registered && !p.Left && (restart || p.IsBot || p.Connected || !p.Late)) p.Late = false;
        }
        st.Participants = st.Players.Where(p => p.Registered && !p.Left && !p.Late).OrderBy(p => p.JoinSeq).Select(p => p.Id).ToList();
        _inputs.Clear();
        if (st.Participants.Count == 0) { if (perpetual) GoIdle(); else GoPodium(); return; }

        st.MinigameSeed = NextRng().Next();
        _game = null;
        if (UsesKartPick(st.Order[index]))
        {
            AssignPicks();          // everyone holds a free colour and a talent from the start (the demo keeps them)
            if (!st.Demo)
            {
                SetPhase(Phase.Pick, SessionOptions.Ticks(_opt.PickSeconds));
                Emit("roundStarting", new { round = index + 1, minigame = st.Order[index], restart });
                return;
            }
        }
        BeginPractice();
        Emit("roundStarting", new { round = index + 1, minigame = st.Order[index], restart });
        if (st.Demo) BeginCountdown(); // demo: practice is skipped
    }

    /// <summary>The practice run of the current round (after the kart pick for a kart game).</summary>
    private void BeginPractice()
    {
        var st = State;
        _game = CreateGame(st.Order[st.RoundIndex]);
        _gameIsPractice = true;
        _gameTicks = 0;
        _botRng = new Random(st.MinigameSeed ^ 0x2F6B1C3);
        _game.Start(ParticipantList(), st.MinigameSeed ^ 0x1234567, practice: true);
        SetPhase(Phase.Practice);
    }

    private IMinigame CreateGame(string id)
    {
        var game = _opt.MinigameFactory(id);
        // Jingle Rally takes its lap count and time of day from the settings (and picks a mirrored variant, and a random time of day, from the seed)
        if (game is PartyElephant.Core.Minigames.JingleRally rally)
            rally.Options = rally.Options with { Laps = State.Settings.RallyLaps, TrackId = State.Settings.RallyTrack, RandomVariant = true, TimeOfDay = State.Settings.RallyTimeOfDay, GridOrder = RallyGridOrder(), Cars = PickedCars() ?? (RallyGarage.Count == 0 ? null : RallyGarage),
                Talents = PickedTalents(), Paints = PickedPaints() };
        // the kart pick: colour and talent of every participant (Jingle Pop takes its own options from the server; only these two are set here)
        else if (game is PartyElephant.Core.Minigames.JinglePop pop)
            pop.Options = pop.Options with { Talents = PickedTalents(), Paints = PickedPaints(), Cars = PickedCars() };
        return game;
    }

    /// <summary>The garage hook: car id (RallyCars) per player id. Empty = humans drive the default car (Dasher) and bots a seeded one (SeededCar, chosen at the kart pick).
    /// The phone's car choice on the kart pick fills it (SetPick); it lasts for the session, so a chosen car stays for the next kart rounds.</summary>
    public Dictionary<int, string> RallyGarage { get; } = new();

    /// <summary>Jingle Rally grid (docs/KART_BROADCAST_PLAN 2.3): the reverse of the overall ranking, so the leaders start at the back and the
    /// last place on pole. Player ids, pole position first. Null before any round was scored (the first race: seeded random order).</summary>
    internal List<int>? RallyGridOrder()
    {
        if (State.Rounds.Count == 0) return null;
        var inGame = State.Participants.ToHashSet();
        var order = Ranking().Where(p => inGame.Contains(p.Id)).Select(p => p.Id).ToList();
        order.Reverse();
        return order;
    }

    private void TickPractice()
    {
        var st = State;
        if (_game is not null) { TickGame(); }
        if (st.PhaseElapsed >= SessionOptions.Ticks(_opt.BotReadySeconds))
            foreach (var p in st.Players.Where(p => p.IsBot && st.Participants.Contains(p.Id))) SetReady(p.Id, true);
        // perpetual: the practice cap ends it for everyone
        bool capped = IsPerpetual && st.PhaseElapsed >= SessionOptions.Ticks(_opt.Perpetual!.PracticeCapSeconds);
        if (st.Phase == Phase.Practice && (capped || st.Participants.All(id => Player(id) is { } p && (p.Ready || p.Left))))
            BeginCountdown();
    }

    private void BeginCountdown()
    {
        var st = State;
        _game = CreateGame(st.Order[st.RoundIndex]);
        _gameIsPractice = false;
        _gameTicks = 0;
        _botRng = new Random(st.MinigameSeed ^ 0x5BD1E995);
        _game.Start(ParticipantList(), st.MinigameSeed, practice: false);
        SetPhase(Phase.Countdown, SessionOptions.Ticks(_opt.CountdownSeconds));
    }

    private void BeginPlaying() => SetPhase(Phase.Playing);

    private void TickPlaying()
    {
        if (_game is null) { FinishRound([]); return; }
        TickGame();
        if (_game.IsFinished) FinishRound(_game.Results);
    }

    private void TickGame()
    {
        var game = _game!;
        _tickInputs.Clear();
        foreach (var id in State.Participants)
        {
            var p = Player(id);
            if (p is null || p.Left || IsDropped(id)) _tickInputs[id] = PlayerInput.Idle;
            else if (p.IsBot) _tickInputs[id] = game.BotInput(id, _botRng ??= new Random(id), EffectiveSkill(p));
            else _tickInputs[id] = _inputs.TryGetValue(id, out var inp) ? inp : PlayerInput.Idle;
        }
        game.Tick(_tickInputs);
        _gameTicks++;
    }

    private void FinishRound(IReadOnlyList<Placement> placements)
    {
        var st = State;
        // Keep the last frame (with its end/elimination events) for the display before the minigame goes away.
        if (_game is not null)
            try { _finalFrame = (st.Order[st.RoundIndex], _gameTicks, false, _game.Snapshot()); } catch { _finalFrame = null; }
        // perpetual: whoever dropped out of the round (disconnect, quit) is not scored
        IReadOnlyCollection<int> scored = IsPerpetual ? st.Participants.Where(id => !IsDropped(id)).ToList() : st.Participants;
        var points = Scoring.RoundPoints(placements, scored);
        foreach (var rp in points)
            if (Player(rp.PlayerId) is { } p) p.RoundPoints[st.RoundIndex] = rp.Points;
        var record = new RoundRecord
        {
            Index = st.RoundIndex, MinigameId = st.Order[st.RoundIndex], Placements = points, FinishedAt = _opt.Clock(),
            Participants = RoundParticipants(points), Rotation = State.Perpetual?.Rotation ?? 0, GameId = st.GameId,
        };
        st.Rounds.RemoveAll(r => r.Index == st.RoundIndex);
        st.Rounds.Add(record);
        if (IsPerpetual) UpdateStandings(record);
        double extraFinale = _game is { } fg && _opt.RoundResultsSeconds >= SessionOptions.RoundFinaleSeconds + SessionOptions.RoundBoardSeconds ? Math.Max(0, fg.ExtraFinaleSeconds) : 0;
        _game = null;
        SetPhase(Phase.RoundResults, SessionOptions.Ticks(_opt.RoundResultsSeconds + extraFinale));
        Emit("roundResults", new RoundResultView(st.RoundIndex + 1, record.MinigameId, points));
        Raise(RoundFinished, record, nameof(RoundFinished));
    }

    private void AbortRoundForTimeLimit()
    {
        var st = State;
        _game = null;
        st.EndedByTimeLimit = true;
        Emit("timeLimitAbort", new { round = st.RoundIndex + 1 });
        GoPodium();
    }

    private void AfterRoundResults()
    {
        if (IsPerpetual)
        {
            // perpetual: one pass of the minigames, then the podium (bots are swapped at the next round's start)
            if (IsLastRound) GoPodium(); else BeginRound(State.RoundIndex + 1, restart: false);
            return;
        }
        // Round break. A phone joined a demo: stop the demo and go back to the lobby.
        if (State.Demo && HumansActive > 0) { NewGame(); return; }
        TrimBotsAtRoundBreak(); // a lowered player total removes bots now (marked left, points kept)
        if (IsLastRound)
        {
            if (TimeUp && State.RoundIndex + 1 < State.Settings.Rounds) State.EndedByTimeLimit = true;
            GoPodium();
        }
        else BeginRound(State.RoundIndex + 1, restart: false);
    }

    private void GoPodium()
    {
        _game = null;
        foreach (var p in State.Players) p.Ready = false;
        if (IsPerpetual)
        {
            // perpetual: a timed podium; the rotation's ranking is final now
            SetPhase(Phase.Podium, Math.Max(1, SessionOptions.Ticks(_opt.Perpetual!.PodiumSeconds)));
            var rec = BuildRotationRecord();
            Emit("rotationFinished", new { rotation = rec.Rotation, rounds = rec.Rounds.Count });
            if (rec.Rounds.Count > 0) Raise(RotationFinished, rec, nameof(RotationFinished));
            return;
        }
        SetPhase(Phase.Podium, _opt.PodiumSeconds is { } s ? SessionOptions.Ticks(s) : 0);
    }

    private void AfterPodium()
    {
        if (IsPerpetual) { NextRotation(); return; } // perpetual: no White Elephant, a new rotation
        if (State.Demo) { AfterDemoPodium(); return; }
        // Bots never take part in the white elephant; it needs at least two humans.
        if (State.Settings.WhiteElephant && HumansActive >= 2) BeginWhiteElephant();
        else FinishGame();
    }

    private void FinishGame()
    {
        State.FinishedAt = _opt.Clock();
        State.ManualPause = false;
        SetPhase(Phase.Finished);
        Emit("gameFinished", new { State.GameId });
    }

    // ------------------------------------------------------------------ minigame output

    /// <summary>Display frame of the running minigame (practice or real); null outside minigame phases.</summary>
    private (string MinigameId, long Tick, bool Practice, object Data)? _finalFrame;

    /// <summary>The final frame of the round that just finished (once; null otherwise). Send it before the session update.</summary>
    public (string MinigameId, long Tick, bool Practice, object Data)? TakeFinalFrame()
    {
        var f = _finalFrame;
        _finalFrame = null;
        return f;
    }

    public (string MinigameId, long Tick, bool Practice, object Data)? CurrentFrame()
    {
        if (_game is null || !IsMinigamePhase(State.Phase)) return null;
        return (State.Order[State.RoundIndex], _gameTicks, _gameIsPractice, _game.Snapshot());
    }

    public PhoneFeedback? Feedback(int playerId)
    {
        if (_game is null || !State.Participants.Contains(playerId)) return null;
        try { return _game.PhoneFeedback(playerId); } catch { return null; }
    }

    /// <summary>The running minigame's live view for one participant's phone (IMinigame.PhoneView), with the minigame
    /// id, practice flag and tick; null when there is none.</summary>
    public (string MinigameId, bool Practice, long Tick, object View)? PhoneView(int playerId, bool full)
    {
        if (_game is null || !IsMinigamePhase(State.Phase) || !State.Participants.Contains(playerId)) return null;
        object? v;
        try { v = _game.PhoneView(playerId, full); } catch { v = null; }
        return v is null ? null : (State.Order[State.RoundIndex], _gameIsPractice, _gameTicks, v);
    }
}
