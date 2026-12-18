namespace PartyElephant.Core;

public sealed partial class Session
{
    private int RoundsSlots => Math.Max(State.Settings.Rounds, State.Rounds.Count == 0 ? 0 : State.Rounds.Max(r => r.Index) + 1);

    public SessionView GetView()
    {
        var st = State;
        var ranking = Ranking();
        var rank = new Dictionary<int, int>();
        for (int i = 0; i < ranking.Count; i++) rank[ranking[i].Id] = st.Phase == Phase.Lobby ? 0 : i + 1;

        var players = st.Players.Where(p => p.Registered).OrderBy(p => p.JoinSeq)
            .Select(p => ToView(p, rank.GetValueOrDefault(p.Id))).ToList();

        var reasons = PauseReasons();
        string? mgId = st.RoundIndex >= 0 && st.RoundIndex < st.Order.Count && st.Phase != Phase.Lobby ? st.Order[st.RoundIndex] : null;
        double? phaseEndsIn = st.Phase is Phase.Countdown or Phase.RoundResults or Phase.Pick || (st.Phase == Phase.Podium && _opt.PodiumSeconds is not null)
            ? st.PhaseTicks / (double)SessionOptions.TickRate : null;
        if (IsPerpetual)
        {
            // perpetual: the podium is timed and the practice capped
            if (st.Phase == Phase.Podium) phaseEndsIn = st.PhaseTicks / (double)SessionOptions.TickRate;
            else if (st.Phase == Phase.Practice)
                phaseEndsIn = Math.Max(0, SessionOptions.Ticks(_opt.Perpetual!.PracticeCapSeconds) - st.PhaseElapsed) / (double)SessionOptions.TickRate;
        }
        double? timeLeft = st.Settings.TimeLimitMinutes is { } m
            ? Math.Max(0, m * 60.0 - st.PlayTicks / (double)SessionOptions.TickRate) : null;
        var last = st.Rounds.OrderBy(r => r.Index).LastOrDefault();

        return new SessionView(
            Version: Revision,
            GameId: st.GameId,
            Phase: st.Phase,
            Paused: reasons.Count > 0,
            PauseReasons: reasons,
            ResumeIn: st.ResumeTicks > 0 ? st.ResumeTicks / (double)SessionOptions.TickRate : null,
            Round: st.RoundIndex + 1,
            Rounds: st.Settings.Rounds,
            RoundsPlayed: st.Rounds.Count,
            MinigameOrder: st.Order.ToArray(),
            Minigame: mgId is null ? null : InfoFor(mgId),
            RulesKey: mgId is null ? null : $"mg.{mgId}.rules",
            PhaseEndsIn: phaseEndsIn,
            LastRound: Started && IsLastRound,
            PlaySeconds: st.PlayTicks / (double)SessionOptions.TickRate,
            TimeLeftSeconds: timeLeft,
            Players: players,
            LastResults: last is null ? null : new RoundResultView(last.Index + 1, last.MinigameId, last.Placements),
            WhiteElephant: GetWhiteElephantView(),
            Settings: st.Settings,
            TakenAvatars: TakenAvatars,
            EndedByTimeLimit: st.EndedByTimeLimit,
            Demo: st.Demo,
            Kicked: st.KickedList.Select(r => new KickedView(r.Id, r.Name, r.AvatarId)).ToArray(),
            Perpetual: IsPerpetual ? BuildPerpetualView() : null);
    }

    public PlayerView? GetPlayerView(int playerId)
    {
        var p = Player(playerId);
        if (p is null) return null;
        int rank = 0;
        if (State.Phase != Phase.Lobby && p.Registered) rank = Ranking().FindIndex(x => x.Id == p.Id) + 1;
        return ToView(p, rank);
    }

    private PlayerView ToView(PlayerState p, int rank)
    {
        int slots = RoundsSlots;
        var rp = new int?[slots];
        foreach (var (i, pts) in p.RoundPoints) if (i >= 0 && i < slots) rp[i] = pts;
        // a perpetual player dropped from the round (away past the reconnect grace) waits for the next minigame: no drive screen with a dead kart
        bool playing = IsRoundPhase(State.Phase) && State.Participants.Contains(p.Id) && !IsDropped(p.Id);
        return new PlayerView(
            Id: p.Id, Name: p.Name ?? "", AvatarId: p.AvatarId ?? "", Points: p.TotalPoints, Rank: rank,
            Connected: p.Connected, Ready: p.Ready, Left: p.Left, Late: p.Late, IsProvider: p.IsProvider,
            IsBot: p.IsBot, Hidden: p.Hidden, Kicked: p.Kicked, Playing: playing,
            SquaredPoints: p.SquaredPoints, JoinSeq: p.JoinSeq, Slot: p.Slot, RoundPoints: rp, Lang: p.Lang, Vibration: p.Vibration,
            BotSkill: p.IsBot ? EffectiveSkill(p) : null, BotSkillOverride: p.IsBot ? p.BotSkillOverride : null, Paint: p.Paint, Talent: p.Talent, Car: p.Car);
    }

    public WhiteElephantView? GetWhiteElephantView()
    {
        var we = State.WhiteElephant;
        if (we is null) return null;
        bool prices = GiftPricesActive;
        var gifts = we.Gifts.Select(g => new GiftView(
            g.Id, g.Number, g.OwnerId, g.UnwrappedBy, g.StealCount, IsGiftLocked(g), g.PhotoVersion, g.OwnerHistory.ToArray(), g.Cropped, g.Crop,
            PriceStatus: prices ? g.PriceStatus : PriceStatus.None,
            Price: prices && !g.PriceHidden ? g.Price : null,
            PriceHidden: g.PriceHidden,
            Bonus: g.Bonus)).ToList();
        string? forbidden = we.Current is { } c && we.TakenFrom.TryGetValue(c, out var f) ? f : null;
        int wrapped = we.Order.Count(id => Player(id) is { Left: false } && !HoldsGift(id));
        bool window = State.Phase == Phase.WhiteElephant && we.Turn == WeTurnState.JumpWindow;
        return new WhiteElephantView(
            Order: we.Order.ToArray(),
            Queue: we.Queue.ToArray(),
            CurrentPlayerId: we.Current,
            Turn: we.Turn,
            ForbiddenGiftId: forbidden,
            Stealable: StealableGifts(),
            CanUnwrap: State.Phase == Phase.WhiteElephant && we.Current is not null && we.Turn == WeTurnState.Choosing,
            Gifts: gifts,
            StealLimit: State.Settings.StealLimit,
            StealLimitScope: State.Settings.StealLimitScope,
            TimesRobbed: new Dictionary<int, int>(we.TimesRobbed),
            RetakeGiftId: we.RetakeGiftId,
            Wrapped: wrapped,
            Log: we.Log.ToArray(),
            JumpInSeconds: State.Settings.JumpInSeconds,
            NextInLineId: window ? we.NextInLine : null,
            JumpSecondsLeft: window ? we.JumpTicks / (double)SessionOptions.TickRate : null,
            JumpEligible: window && we.NextInLine is { } nx ? JumpEligible(nx) : [],
            JumpedBy: we.JumpedBy,
            JumpedOver: we.JumpedOver,
            GiftPrices: prices,
            PriceOff: State.Settings.GiftPrices ? we.PriceOff : null,
            BonusRemaining: we.BonusRemaining,
            BonusWinners: we.BonusWinners.ToArray(),
            BonusWinnerId: we.BonusWinnerId,
            BonusPending: we.BonusPending,
            BonusSecondsLeft: we.Turn == WeTurnState.BonusDraw ? we.BonusTicks / (double)SessionOptions.TickRate : null,
            BonusWeights: we.Turn == WeTurnState.BonusDraw ? new Dictionary<int, double>(we.BonusDrawWeights) : null,
            BonusMode: State.Settings.BonusMode,
            BonusPrices: we.Turn == WeTurnState.BonusDraw ? new Dictionary<int, double>(we.BonusDrawPrices) : null);
    }

    /// <summary>History record of this game (complete once the phase is Finished).</summary>
    public HistoryRecord BuildHistory()
    {
        var st = State;
        var ranking = Ranking();
        int slots = RoundsSlots;
        var hp = ranking.Select((p, i) =>
        {
            var rp = new int?[slots];
            foreach (var (r, pts) in p.RoundPoints) if (r >= 0 && r < slots) rp[r] = pts;
            return new HistoryPlayer(p.Id, p.Name ?? "", p.AvatarId ?? "", i + 1, p.TotalPoints, p.SquaredPoints,
                p.Left, p.Kicked, p.IsBot, p.JoinedAt, rp);
        }).ToList();
        var gifts = (st.WhiteElephant?.Gifts ?? []).Select(g =>
            new HistoryGift(g.Id, g.Id, g.Number, g.OwnerId, g.UnwrappedBy, g.StealCount, g.OwnerHistory.ToArray(), g.Cropped, g.Crop,
                g.Price, g.PriceHidden, g.Bonus)).ToList();
        return new HistoryRecord(
            st.GameId, st.StartedAt ?? st.CreatedAt, st.FinishedAt ?? _opt.Clock(), st.Settings,
            st.Rounds.OrderBy(r => r.Index).Select(r => r.MinigameId).ToArray(),
            hp, st.Rounds.OrderBy(r => r.Index).ToList(), st.SettingsLog.ToArray(), gifts,
            st.WhiteElephant?.Log.ToArray() ?? [], st.EndedByTimeLimit);
    }

    public HistorySummary Summarize(HistoryRecord h) =>
        new(h.GameId, h.FinishedAt, h.Ranking.Count, h.Rounds.Count, h.Ranking.FirstOrDefault()?.Name);
}
