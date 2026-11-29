namespace PartyElephant.Core;

/// <summary>What a received gift photo was used for.</summary>
public sealed record PhotoAcceptance(string GiftId, bool Retake, int PhotoVersion);

public sealed partial class Session
{
    private WhiteElephantState We => State.WhiteElephant ??= new WhiteElephantState();

    private void BeginWhiteElephant()
    {
        var st = State;
        var order = Scoring.Rank(st.Players.Where(p => p.Registered)).Where(p => !p.Left).Select(p => p.Id).Reverse().ToList();
        foreach (var p in st.Players) p.Late = false;
        st.WhiteElephant = new WhiteElephantState { Order = order, Queue = [.. order] };
        SetPhase(Phase.WhiteElephant);
        Emit("whiteElephantStarted", new { order });
        NextTurn();
    }

    private bool HoldsGift(int playerId) => State.WhiteElephant?.Gifts.Any(g => g.OwnerId == playerId) == true;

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
        while (we.Queue.Count > 0)
        {
            int id = we.Queue[0];
            we.Queue.RemoveAt(0);
            var p = Player(id);
            if (p is null || p.Left || HoldsGift(id)) continue;
            we.Current = id;
            Emit("weTurn", new { playerId = id });
            return;
        }
        we.Turn = WeTurnState.Done;
        Emit("whiteElephantDone");
        if (State.Phase == Phase.WhiteElephant) FinishGame();
    }

    /// <summary>Gift cannot be stolen any more under the current steal limit.</summary>
    public bool IsGiftLocked(GiftState g)
    {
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
        return we.Gifts.Where(g => g.OwnerId is { } o && o != cur && g.Id != forbidden && !IsGiftLocked(g))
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
            we.RetakeGiftId = null;
            Emit("photoAdded", new { giftId = rg.Id, retake = true, rg.PhotoVersion, fromPlayerId });
            return new PhotoAcceptance(rg.Id, true, rg.PhotoVersion);
        }
        if (State.Phase != Phase.WhiteElephant || we.Turn != WeTurnState.AwaitingPhoto || we.Current is not { } cur)
            return null;
        var gift = new GiftState
        {
            Number = we.Gifts.Count + 1, OwnerId = cur, UnwrappedBy = cur, PhotoVersion = 1, OwnerHistory = [cur],
        };
        gift.Id = $"{State.GameId}-{gift.Number}";
        we.Gifts.Add(gift);
        we.Log.Add(new WeLogEntry("unwrap", cur, gift.Id, null));
        Emit("unwrap", new { playerId = cur, giftId = gift.Id });
        Emit("photoAdded", new { giftId = gift.Id, retake = false, gift.PhotoVersion, fromPlayerId });
        NextTurn();
        return new PhotoAcceptance(gift.Id, false, gift.PhotoVersion);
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
        if (we.Current == playerId) NextTurn();
    }
}
