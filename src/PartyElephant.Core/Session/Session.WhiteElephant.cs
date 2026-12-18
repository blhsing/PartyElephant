namespace PartyElephant.Core;

/// <summary>What a received gift photo was used for.</summary>
public sealed record PhotoAcceptance(string GiftId, bool Retake, int PhotoVersion);

public sealed partial class Session
{
    private WhiteElephantState We => State.WhiteElephant ??= new WhiteElephantState();

    private void BeginWhiteElephant()
    {
        var st = State;
        var order = WhiteElephantHumans();
        foreach (var p in st.Players) if (order.Contains(p.Id)) p.Late = false;
        st.WhiteElephant = new WhiteElephantState
        {
            Order = order, Queue = [.. order],
            BonusRemaining = Math.Clamp(st.Settings.BonusGifts, 0, GameSettings.MaxBonusGifts),
        };
        SetPhase(Phase.WhiteElephant);
        Emit("whiteElephantStarted", new { order });
        NextTurn();
    }

    /// <summary>White elephant turn order: humans only (bots never take part), not quit, worst-ranked first.
    /// Phones that are away and never got into the game (late, disconnected) join if they come back.</summary>
    private List<int> WhiteElephantHumans()
    {
        bool Away(PlayerState p) => p.Late && !p.Connected;
        return Scoring.Rank(State.Players.Where(p => p.Registered)).Where(p => !p.IsBot && !p.Left && !Away(p))
            .Select(p => p.Id).Reverse().ToList();
    }

    /// <summary>Holds an exchanged gift (a bonus gift does not count: its winner still takes their turn).</summary>
    private bool HoldsGift(int playerId) =>
        State.WhiteElephant?.Gifts.Any(g => !g.Bonus && g.OwnerId == playerId) == true;

    private void AddToWhiteElephant(PlayerState p)
    {
        var we = We;
        p.Late = false;
        if (!we.Order.Contains(p.Id)) we.Order.Add(p.Id);
        if (we.Current != p.Id && !we.Queue.Contains(p.Id) && !HoldsGift(p.Id)) we.Queue.Add(p.Id);
        if (we.Turn == WeTurnState.Done && we.Current is null) NextTurn();
    }

    /// <summary>Starts the next fresh turn (new chain), or finishes the game when everyone has a gift.</summary>
    private void NextTurn()
    {
        var we = We;
        we.Current = null;
        we.TakenFrom.Clear();
        we.Turn = WeTurnState.Choosing;
        we.NextInLine = null;
        we.JumpTicks = 0;
        we.JumpedBy = null;
        we.JumpedOver = null;
        // Drop queue entries that can no longer take a turn.
        while (we.Queue.Count > 0 && (Player(we.Queue[0]) is not { Left: false } || HoldsGift(we.Queue[0])))
            we.Queue.RemoveAt(0);
        if (we.Queue.Count == 0)
        {
            if (BonusDue(endOfExchange: true)) { StartBonusDraw(); return; }
            if (BonusWaitingForPrices()) { StartBonusWait(); return; }
            we.Turn = WeTurnState.Done;
            Emit("whiteElephantDone");
            if (State.Phase == Phase.WhiteElephant) FinishGame();
            return;
        }
        int next = we.Queue[0];
        int seconds = State.Settings.JumpInSeconds;
        if (seconds > 0 && JumpEligible(next).Count > 0)
        {
            // Jump-in countdown: higher-ranked players who have not had their turn may take this one.
            we.Turn = WeTurnState.JumpWindow;
            we.NextInLine = next;
            we.JumpTicks = SessionOptions.Ticks(seconds);
            Emit("weJumpWindow", new { nextPlayerId = next, eligible = JumpEligible(next), seconds });
            return;
        }
        StartFreshTurn(next);
    }

    private void StartFreshTurn(int playerId)
    {
        var we = We;
        we.Queue.Remove(playerId);
        we.Current = playerId;
        we.Turn = WeTurnState.Choosing;
        we.NextInLine = null;
        we.JumpTicks = 0;
        Emit("weTurn", new { playerId });
    }

    /// <summary>Players who may jump in ahead of <paramref name="next"/>: still waiting for their turn, not quit,
    /// without a gift, and ranked higher than <paramref name="next"/>.</summary>
    public IReadOnlyList<int> JumpEligible(int next)
    {
        var we = State.WhiteElephant;
        if (we is null) return [];
        var ranking = Ranking();
        int nextRank = ranking.FindIndex(p => p.Id == next);
        if (nextRank < 0) return [];
        return we.Queue.Where(id => id != next && Player(id) is { Left: false } && !HoldsGift(id)
                                    && ranking.FindIndex(p => p.Id == id) is var r && r >= 0 && r < nextRank).ToList();
    }

    /// <summary>Tick of the jump-in countdown (called from Tick while unpaused).</summary>
    private void TickWhiteElephant()
    {
        var we = State.WhiteElephant;
        if (we is null) return;
        if (we.Turn == WeTurnState.BonusDraw)
        {
            if (we.BonusWinnerId is null)
            {
                // Lowest mode, exchange over, price estimates still landing: pick as soon as they settle
                // (or when the wait runs out, with whatever estimates there are).
                if (!BonusWaitingForPrices() || --we.BonusTicks <= 0) StartBonusDraw();
                else if (we.BonusTicks % SessionOptions.TickRate == 0) Touch();
                return;
            }
            if (--we.BonusTicks <= 0) { BeginBonusPhoto(); return; }
            if (we.BonusTicks % SessionOptions.TickRate == 0) Touch();
            return;
        }
        if (we.Turn != WeTurnState.JumpWindow || we.NextInLine is not { } next) return;
        int max = SessionOptions.Ticks(State.Settings.JumpInSeconds); // setting may change mid-window
        if (we.JumpTicks > max) we.JumpTicks = max;
        if (--we.JumpTicks <= 0) { StartFreshTurn(next); return; }
        if (we.JumpTicks % SessionOptions.TickRate == 0) Touch();
    }

    /// <summary>
    /// "I'll go next!" from a phone during the jump-in countdown. The first request wins. Returns null on success,
    /// else the reason: "notOpen" (no countdown running), "taken" (someone else jumped first), "notEligible".
    /// </summary>
    public string? WeJump(int playerId)
    {
        var we = State.WhiteElephant;
        if (State.Phase != Phase.WhiteElephant || we is null) return "notOpen";
        if (we.Turn != WeTurnState.JumpWindow || we.NextInLine is not { } next)
            return we.JumpedBy is not null && we.JumpedBy != playerId ? "taken" : "notOpen";
        if (!JumpEligible(next).Contains(playerId)) return "notEligible";
        StartFreshTurn(playerId);           // the jumper's own later turn is used up
        we.JumpedBy = playerId;
        we.JumpedOver = next;               // stays at the head of the queue
        we.Log.Add(new WeLogEntry("jump", playerId, "", next));
        Emit("weJumped", new { playerId, overPlayerId = next });
        return null;
    }

    /// <summary>Host: end the jump-in countdown now (the next player in line starts).</summary>
    public bool WeSkipCountdown()
    {
        var we = State.WhiteElephant;
        if (State.Phase != Phase.WhiteElephant || we is null || we.Turn != WeTurnState.JumpWindow || we.NextInLine is not { } next)
            return false;
        StartFreshTurn(next);
        return true;
    }

    /// <summary>Gift cannot be stolen any more under the current steal limit.</summary>
    public bool IsGiftLocked(GiftState g)
    {
        if (g.Bonus) return true;
        var s = State.Settings;
        if (s.StealLimitScope == StealLimitScope.PerGift) return g.StealCount >= s.StealLimit;
        return g.OwnerId is { } o && We.TimesRobbed.GetValueOrDefault(o) >= s.StealLimit;
    }

    /// <summary>Gift ids the current player may steal now.</summary>
    public IReadOnlyList<string> StealableGifts()
    {
        var we = State.WhiteElephant;
        if (State.Phase != Phase.WhiteElephant || we is null || we.Current is not { } cur || we.Turn != WeTurnState.Choosing)
            return [];
        we.TakenFrom.TryGetValue(cur, out var forbidden);
        return we.Gifts.Where(g => !g.Bonus && g.OwnerId is { } o && o != cur && g.Id != forbidden && !IsGiftLocked(g))
                       .Select(g => g.Id).ToList();
    }

    public bool WeUnwrap(int playerId)
    {
        var we = State.WhiteElephant;
        if (State.Phase != Phase.WhiteElephant || we is null || we.Current != playerId || we.Turn != WeTurnState.Choosing)
            return false;
        we.Turn = WeTurnState.AwaitingPhoto;
        Emit("photoRequest", new { giftId = (string?)null, forPlayerId = playerId });
        return true;
    }

    public bool WeSteal(int playerId, string giftId)
    {
        var we = State.WhiteElephant;
        if (State.Phase != Phase.WhiteElephant || we is null || we.Current != playerId || we.Turn != WeTurnState.Choosing)
            return false;
        if (!StealableGifts().Contains(giftId)) return false;
        var g = we.Gifts.First(x => x.Id == giftId);
        int from = g.OwnerId!.Value;
        g.OwnerId = playerId;
        g.StealCount++;
        g.OwnerHistory.Add(playerId);
        we.TimesRobbed[from] = we.TimesRobbed.GetValueOrDefault(from) + 1;
        we.TakenFrom[from] = giftId;
        we.Log.Add(new WeLogEntry("steal", playerId, giftId, from));
        Emit("steal", new { playerId, giftId, fromPlayerId = from });

        // The robbed player takes the next turn (unless they have left: then the chain ends).
        if (Player(from) is { Left: false })
        {
            we.Current = from;
            we.Turn = WeTurnState.Choosing;
            Emit("weTurn", new { playerId = from, robbed = true });
        }
        else NextTurn();
        return true;
    }

    /// <summary>
    /// A complete photo arrived from any phone. Host retake requests take priority; otherwise it is the
    /// photo of the gift the current player is unwrapping (the current player becomes its owner).
    /// Returns null when no photo is wanted right now.
    /// </summary>
    public PhotoAcceptance? AcceptPhoto(int? fromPlayerId)
    {
        var we = State.WhiteElephant;
        if (we is null) return null;
        if (we.RetakeGiftId is { } rid && we.Gifts.FirstOrDefault(g => g.Id == rid) is { } rg)
        {
            rg.PhotoVersion++;
            rg.Crop = null;      // a new photo: auto-crop runs again
            rg.Cropped = false;
            rg.PriceShot++;      // a new photo: the old price lookup is void (its late result is ignored)
            rg.Price = null;
            rg.PriceStatus = PriceStatus.None;
            we.RetakeGiftId = null;
            Emit("photoAdded", new { giftId = rg.Id, retake = true, rg.PhotoVersion, fromPlayerId });
            return new PhotoAcceptance(rg.Id, true, rg.PhotoVersion);
        }
        if (State.Phase != Phase.WhiteElephant || we.Turn != WeTurnState.AwaitingPhoto || we.Current is not { } cur)
            return null;
        bool bonus = we.BonusPending;
        var gift = new GiftState
        {
            Number = we.Gifts.Count + 1, OwnerId = cur, UnwrappedBy = cur, PhotoVersion = 1, OwnerHistory = [cur],
            Bonus = bonus,
        };
        gift.Id = $"{State.GameId}-{gift.Number}";
        we.Gifts.Add(gift);
        we.Log.Add(new WeLogEntry(bonus ? "bonusUnwrap" : "unwrap", cur, gift.Id, null));
        Emit("unwrap", new { playerId = cur, giftId = gift.Id, bonus });
        Emit("photoAdded", new { giftId = gift.Id, retake = false, gift.PhotoVersion, fromPlayerId });
        if (bonus)
        {
            we.BonusPending = false;
            we.BonusWinnerId = null;
            we.BonusDrawWeights.Clear();
            we.BonusDrawPrices.Clear();
            ContinueAfterBonus();
        }
        else if (BonusDue()) StartBonusDraw();
        else NextTurn();
        return new PhotoAcceptance(gift.Id, false, gift.PhotoVersion);
    }

    /// <summary>
    /// Auto-crop result for a gift photo (server, off the game loop). Ignored when the photo changed since
    /// (<paramref name="photoVersion"/> is the version the crop was computed for). Turns the crop on.
    /// </summary>
    public bool SetAutoCrop(string giftId, int photoVersion, CropRect crop)
    {
        var g = State.WhiteElephant?.Gifts.FirstOrDefault(x => x.Id == giftId);
        if (g is null || g.PhotoVersion != photoVersion) return false;
        g.Crop = crop;
        g.Cropped = true;
        g.PhotoVersion++; // the served image changed
        Emit("giftCropped", new { giftId, cropped = true, auto = true, crop, g.PhotoVersion });
        return true;
    }

    // ---------------------------------------------------------------- gift prices (docs/GIFT_PRICE_PLAN.md)

    /// <summary>Prices are shown and looked up now: the setting is on and the self-test has not turned them off.</summary>
    public bool GiftPricesActive => State.Settings.GiftPrices && State.WhiteElephant?.PriceOff is null;

    private GiftState? FindGift(string giftId) => State.WhiteElephant?.Gifts.FirstOrDefault(x => x.Id == giftId);

    /// <summary>Server: a lookup for this photo take was queued (the "pricing…" shimmer). False when the take changed.</summary>
    public bool MarkGiftPricePending(string giftId, int shot)
    {
        var g = FindGift(giftId);
        if (g is null || g.PriceShot != shot) return false;
        g.PriceStatus = PriceStatus.Pending;
        g.Price = null;
        Emit("giftPriceStatus", new { giftId, status = g.PriceStatus });
        return true;
    }

    /// <summary>
    /// Server: the lookup of photo take <paramref name="shot"/> finished (any phase, also after a steal or after the
    /// exchange). <paramref name="price"/> null = nothing recognised (no tag). Ignored (false) when the photo was retaken
    /// since or the gift is not in this game (the server then writes it into the history record).
    /// </summary>
    public bool SetGiftPrice(string giftId, int shot, GiftPrice? price)
    {
        var g = FindGift(giftId);
        if (g is null || g.PriceShot != shot) return false;
        g.Price = price;
        g.PriceStatus = PriceStatus.Ready;
        Emit("giftPriced", new { giftId, priced = price is not null, items = price?.Items.Count ?? 0 });
        return true;
    }

    /// <summary>Server: the lookup of this take failed; the shimmer fades and nothing is shown.</summary>
    public bool FailGiftPrice(string giftId, int shot)
    {
        var g = FindGift(giftId);
        if (g is null || g.PriceShot != shot || g.PriceStatus == PriceStatus.Ready) return false;
        g.PriceStatus = PriceStatus.Failed;
        Emit("giftPriceStatus", new { giftId, status = g.PriceStatus });
        return true;
    }

    /// <summary>Host only: hide (or show again) one gift's price on the TV, the phones and in the history.</summary>
    public bool HideGiftPrice(string giftId, bool hide)
    {
        var g = FindGift(giftId);
        if (g is null) return false;
        if (g.PriceHidden == hide) return true;
        g.PriceHidden = hide;
        State.WhiteElephant!.Log.Add(new WeLogEntry(hide ? "priceHide" : "priceShow", 0, giftId, null));
        Emit("giftPriceHidden", new { giftId, hidden = hide });
        return true;
    }

    /// <summary>Server: turn prices off for this game (the self-test failed; reason "selfTest"), or back on (null).
    /// Queued and running lookups lose their shimmer when turned off.</summary>
    public void SetGiftPricesOff(string? reason)
    {
        var we = State.WhiteElephant;
        if (we is null || we.PriceOff == reason) return;
        we.PriceOff = reason;
        if (reason is not null)
            foreach (var g in we.Gifts.Where(g => g.PriceStatus == PriceStatus.Pending)) g.PriceStatus = PriceStatus.None;
        Emit("giftPricesOff", new { reason });
    }

    /// <summary>Host only: show the auto-crop or the original. Recorded in the exchange log and history.</summary>
    public bool UseGiftCrop(string giftId, bool use)
    {
        var g = State.WhiteElephant?.Gifts.FirstOrDefault(x => x.Id == giftId);
        if (g is null || (use && g.Crop is null)) return false;
        if (g.Cropped == use) return true;
        g.Cropped = use;
        g.PhotoVersion++;
        State.WhiteElephant!.Log.Add(new WeLogEntry(use ? "cropOn" : "cropOff", 0, giftId, null));
        Emit("giftCropped", new { giftId, cropped = use, auto = false, crop = g.Crop, g.PhotoVersion });
        return true;
    }

    /// <summary>Host only: the next photo from any phone replaces this gift's photo. Null cancels.</summary>
    public bool RequestRetake(string? giftId)
    {
        var we = State.WhiteElephant;
        if (we is null) return false;
        if (giftId is null) { we.RetakeGiftId = null; Touch(); return true; }
        if (!we.Gifts.Any(g => g.Id == giftId)) return false;
        we.RetakeGiftId = giftId;
        var owner = we.Gifts.First(g => g.Id == giftId).OwnerId;
        Emit("photoRequest", new { giftId, forPlayerId = owner, retake = true });
        return true;
    }

    /// <summary>
    /// Host: cancel the current turn. While waiting for an unwrap photo, back to choosing; otherwise the
    /// current player is skipped and moved to the end of the queue.
    /// </summary>
    public bool WeCancelTurn()
    {
        var we = State.WhiteElephant;
        if (State.Phase == Phase.WhiteElephant && we?.Turn == WeTurnState.JumpWindow) return WeSkipCountdown();
        if (State.Phase == Phase.WhiteElephant && we?.Turn == WeTurnState.BonusDraw)
        {
            // Waiting for price estimates (lowest mode): the host forces the pick with what there is.
            if (we.BonusWinnerId is null) StartBonusDraw(); else BeginBonusPhoto();
            return true;
        }
        if (State.Phase == Phase.WhiteElephant && we is { Turn: WeTurnState.AwaitingPhoto, BonusPending: true })
        {
            // Lowest mode is deterministic: a cancelled pick passes that player, or they would be picked again.
            ReturnBonusToSack(passed: State.Settings.BonusMode == BonusModes.Lowest);
            if (State.Settings.BonusMode != BonusModes.Lowest)
                we.BonusHoldUntilUnwraps = we.Gifts.Count(g => !g.Bonus) + 1; // not redrawn at once
            ContinueAfterBonus();
            return true;
        }
        if (State.Phase != Phase.WhiteElephant || we is null || we.Current is not { } cur) return false;
        if (we.Turn == WeTurnState.AwaitingPhoto)
        {
            we.Turn = WeTurnState.Choosing;
            Emit("weTurn", new { playerId = cur, cancelled = true });
            return true;
        }
        if (we.Queue.Count == 0) return false; // nobody else to go first
        we.Queue.Add(cur);
        Emit("weSkipped", new { playerId = cur });
        NextTurn();
        return true;
    }

    private void WhiteElephantPlayerLeft(int playerId)
    {
        var we = State.WhiteElephant;
        if (we is null) return;
        we.Queue.Remove(playerId);
        if (we.BonusWinnerId == playerId && we.Turn is WeTurnState.BonusDraw or WeTurnState.AwaitingPhoto)
        {
            ReturnBonusToSack();
            ContinueAfterBonus();
            return;
        }
        if (we.Current == playerId || (we.Turn == WeTurnState.JumpWindow && we.NextInLine == playerId)) NextTurn();
    }
    // ---------------------------------------------------------------- Santa's Bonus Sack

    /// <summary>Seconds the draw winner is revealed before the bonus unwrap photo is asked for.</summary>
    public const int BonusRevealSeconds = 6;

    /// <summary>Players who can still win a bonus gift: in the exchange, not quit, no bonus gift yet,
    /// not passed over by the host (lowest mode).</summary>
    public IReadOnlyList<int> BonusEligible()
    {
        var we = State.WhiteElephant;
        if (we is null) return [];
        return we.Order.Where(id => Player(id) is { Left: false } && !we.BonusWinners.Contains(id)
                                    && !we.BonusPassed.Contains(id)).ToList();
    }

    private bool BonusLowest => State.Settings.BonusMode == BonusModes.Lowest;

    /// <summary>The usable estimate of the exchanged gift a player holds (midpoint of the range), or -1:
    /// prices off, no estimate yet, or the host hid it.</summary>
    private double BonusPriceOf(int playerId)
    {
        var we = State.WhiteElephant;
        if (we is null || !GiftPricesActive) return -1;
        var g = we.Gifts.FirstOrDefault(x => !x.Bonus && x.OwnerId == playerId);
        return g is { PriceHidden: false, Price: { } p } ? (p.TotalLow + p.TotalHigh) / 2.0 : -1;
    }

    /// <summary>Lowest mode at the end of the exchange: an eligible player's exchanged gift still has a
    /// price lookup in flight, so the pick waits for it (bounded by BonusPriceWaitSeconds).</summary>
    private bool BonusWaitingForPrices()
    {
        var we = State.WhiteElephant;
        if (!BonusLowest || State.Phase != Phase.WhiteElephant || we is null || we.BonusRemaining <= 0
            || we.BonusPending || !GiftPricesActive)
            return false;
        var eligible = BonusEligible();
        // Pending, or None with no estimate yet: the server queues the lookup right after the unwrap
        // photo lands, so the final gift is briefly None before it is marked pending.
        return eligible.Count > 0 && we.Gifts.Any(g => !g.Bonus && !g.PriceHidden
            && (g.PriceStatus == PriceStatus.Pending || (g.PriceStatus == PriceStatus.None && g.Price is null))
            && g.OwnerId is { } o && eligible.Contains(o));
    }

    /// <summary>Longest the lowest-mode pick waits for pending price estimates.</summary>
    public const int BonusPriceWaitSeconds = 120;

    private void StartBonusWait()
    {
        var we = We;
        we.Current = null;
        we.BonusWinnerId = null;
        we.Turn = WeTurnState.BonusDraw;
        we.BonusTicks = SessionOptions.Ticks(BonusPriceWaitSeconds);
        Emit("bonusWait", new { remaining = we.BonusRemaining });
        Touch();
    }

    /// <summary>
    /// Draw weights of the eligible players (shown as odds on the phones). Everyone starts at 1; a worse
    /// game rank adds up to 2, holding a cheaper gift than the dearest adds up to 2 (no gift / no price
    /// estimate yet counts as the middle), and each time robbed adds 0.5 (at most 1.5).
    /// </summary>
    public IReadOnlyDictionary<int, double> BonusWeights()
    {
        var we = State.WhiteElephant;
        var result = new Dictionary<int, double>();
        if (we is null) return result;
        var ranking = Ranking();
        // Prices only count while gift pricing is on; a price the host hid does not count either.
        bool prices = GiftPricesActive;
        double PriceOf(int id)
        {
            if (!prices) return -1;
            var g = we.Gifts.FirstOrDefault(x => !x.Bonus && x.OwnerId == id);
            return g is { PriceHidden: false, Price: { } p } ? (p.TotalLow + p.TotalHigh) / 2.0 : -1;
        }
        double dearest = !prices ? 0 : we.Gifts.Where(g => !g.Bonus && !g.PriceHidden && g.Price is not null)
            .Select(g => (g.Price!.TotalLow + g.Price.TotalHigh) / 2.0).DefaultIfEmpty(0).Max();
        foreach (int id in BonusEligible())
        {
            int rank = ranking.FindIndex(p => p.Id == id);
            double rankPart = ranking.Count > 1 && rank >= 0 ? 2.0 * rank / (ranking.Count - 1) : 1.0;
            double price = PriceOf(id);
            double pricePart = price < 0 || dearest <= 0 ? 1.0 : 2.0 * (1 - price / dearest);
            double robbedPart = Math.Min(1.5, 0.5 * we.TimesRobbed.GetValueOrDefault(id));
            result[id] = 1 + rankPart + pricePart + robbedPart;
        }
        return result;
    }

    /// <summary>
    /// A bonus drop is due: gifts remain, someone can still win, and the exchange has unwrapped its share
    /// (drops are spread evenly over the unwraps), or the exchange is ending with gifts still in the sack.
    /// </summary>
    private bool BonusDue(bool endOfExchange = false)
    {
        var we = State.WhiteElephant;
        if (State.Phase != Phase.WhiteElephant || we is null || we.BonusRemaining <= 0 || we.BonusPending
            || we.Turn == WeTurnState.BonusDraw || BonusEligible().Count == 0)
            return false;
        if (BonusLowest) return endOfExchange && !BonusWaitingForPrices();
        if (endOfExchange) return true;
        if (we.Gifts.Count(g => !g.Bonus) < we.BonusHoldUntilUnwraps) return false;
        int players = Math.Max(1, we.Order.Count);
        int total = we.BonusDropsDone + we.BonusRemaining;
        int threshold = (int)Math.Ceiling((we.BonusDropsDone + 1) * (double)players / (total + 1));
        return we.Gifts.Count(g => !g.Bonus) >= threshold;
    }

    /// <summary>Pick the next bonus winner and reveal them, then ask for the bonus unwrap photo
    /// (TickWhiteElephant). Weighted mode draws by BonusWeights; lowest mode takes the eligible holder of
    /// the cheapest exchanged gift (no usable estimate sorts last; ties go to the worse game rank, then
    /// the more robbed).</summary>
    private void StartBonusDraw()
    {
        var we = We;
        int winner;
        if (BonusLowest)
        {
            var eligible = BonusEligible();
            if (eligible.Count == 0) { NextTurn(); return; }
            var ranking = Ranking();
            double PriceKey(int id) => BonusPriceOf(id) is var p && p >= 0 ? p : double.MaxValue;
            int RankKey(int id) => ranking.FindIndex(p => p.Id == id);
            winner = eligible
                .OrderBy(PriceKey)
                .ThenByDescending(RankKey)
                .ThenByDescending(id => we.TimesRobbed.GetValueOrDefault(id))
                .ThenBy(id => we.Order.IndexOf(id))
                .First();
            we.BonusDrawWeights.Clear();
            we.BonusDrawPrices = eligible.ToDictionary(id => id, BonusPriceOf);
        }
        else
        {
            var weights = BonusWeights();
            if (weights.Count == 0) { NextTurn(); return; }
            double roll = NextRng().NextDouble() * weights.Values.Sum();
            winner = weights.Keys.Last();
            foreach (var (id, w) in weights) { if ((roll -= w) < 0) { winner = id; break; } }
            we.BonusDrawWeights = new Dictionary<int, double>(weights);
            we.BonusDrawPrices.Clear();
        }
        we.BonusRemaining--;
        we.BonusDropsDone++;
        we.BonusWinners.Add(winner);
        we.BonusWinnerId = winner;
        we.Current = winner;
        we.Turn = WeTurnState.BonusDraw;
        we.BonusTicks = SessionOptions.Ticks(BonusRevealSeconds);
        we.Log.Add(new WeLogEntry("bonus", winner, "", null));
        Emit("bonusDraw", new { playerId = winner, remaining = we.BonusRemaining, mode = State.Settings.BonusMode });
    }

    private void BeginBonusPhoto()
    {
        var we = We;
        if (we.BonusWinnerId is not { } winner) { NextTurn(); return; }
        we.Current = winner;
        we.Turn = WeTurnState.AwaitingPhoto;
        we.BonusPending = true;
        Emit("photoRequest", new { giftId = (string?)null, forPlayerId = winner, bonus = true });
    }

    /// <summary>The pending bonus gift goes back into the sack (host cancel, or the winner quit).</summary>
    private void ReturnBonusToSack(bool passed = false)
    {
        var we = We;
        if (we.BonusWinnerId is { } winner)
        {
            we.BonusWinners.Remove(winner);
            if (passed && !we.BonusPassed.Contains(winner)) we.BonusPassed.Add(winner);
        }
        we.BonusWinnerId = null;
        we.BonusPending = false;
        we.BonusDrawWeights.Clear();
        we.BonusDrawPrices.Clear();
        we.BonusRemaining++;
        we.BonusDropsDone = Math.Max(0, we.BonusDropsDone - 1);
    }

    /// <summary>After a bonus gift is settled: draw the next one when due, else resume the exchange.</summary>
    private void ContinueAfterBonus()
    {
        var we = We;
        bool exchangeOver = we.Queue.All(id => Player(id) is not { Left: false } || HoldsGift(id));
        if (BonusDue(endOfExchange: exchangeOver)) StartBonusDraw();
        else NextTurn();
    }
}

