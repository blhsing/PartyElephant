namespace PartyElephant.Core.Broadcast;

/// <summary>
/// What waits to be spoken beside the play-by-play (plan 4.5 and 4.6): banter exchanges and moments. Pure logic on the
/// caller's clock. An item holds lines in speaking order; a moment item may wait for the writer for a while and then falls
/// back to its template lines. Banter is dropped by play-by-play and when stale; moments keep their place until they expire.
/// </summary>
public sealed class LineQueue
{
    public enum ItemKind { Banter, Moment }

    private sealed class Item
    {
        public ItemKind Kind;
        public List<BanterLine> Lines = [];
        public bool Pending;                      // waiting for the writer
        public double Deadline;                   // while pending: when the fallback is used
        public IReadOnlyList<BanterLine> Fallback = [];
        public double ExpiresAt;
        public int Token;
        public string Tag = "";
    }

    /// <summary>Silence after a line ends before the next line of the same item (a quick back-and-forth) or of a moment; before a new banter exchange <see cref="ItemGap"/>.</summary>
    public const double LineGap = 0.4, ItemGap = 1.5;
    private double _endedAt = double.NegativeInfinity;
    private bool _wasSpeaking;
    private Item? _current;
    private readonly List<Item> _items = [];
    private double _notBefore;
    private int _next = 1;

    public int BanterWaiting => _items.Count(i => i.Kind == ItemKind.Banter);
    public int Count => _items.Count;
    public bool MomentWaiting => _items.Any(i => i.Kind == ItemKind.Moment);

    /// <summary>A moment is waiting, or an item has been started and has lines left: the director holds its calls (but a key one) and starts no banter of its own.</summary>
    public bool Busy => MomentWaiting || (_current is not null && _items.Contains(_current));

    /// <summary>Like <see cref="Busy"/> but for moments only: a banter exchange half spoken does not count (a call may cut it).</summary>
    public bool MomentBusy => MomentWaiting || (_current is { Kind: ItemKind.Moment } && _items.Contains(_current));

    /// <summary>The kind of item the last line <see cref="Next"/> gave came from.</summary>
    public ItemKind LastKind { get; private set; }

    /// <summary>The tag of the item the last line came from: a moment's <see cref="MomentPlan.FactsName"/>, or the tag given to <see cref="AddBanter"/>.</summary>
    public string LastTag { get; private set; } = "";

    /// <summary>Queues a banter exchange written for now; it goes stale after <paramref name="expiresIn"/> seconds.</summary>
    public void AddBanter(IReadOnlyList<BanterLine> lines, double now, double expiresIn = 45, string tag = "banter")
    {
        if (lines.Count > 0) _items.Add(new Item { Kind = ItemKind.Banter, Lines = [.. lines], ExpiresAt = now + expiresIn, Tag = tag });
    }

    /// <summary>Queues the key lines of a moment (ready now). Returns a token for <see cref="Settle"/> when a writer exchange or fallback follows.</summary>
    public int AddMoment(MomentPlan plan, double now, bool writerAvailable)
    {
        double expires = now + plan.ExpiresIn;
        if (plan.Key.Count > 0) _items.Add(new Item { Kind = ItemKind.Moment, Lines = [.. plan.Key], ExpiresAt = expires, Tag = plan.FactsName });
        var tail = new Item { Kind = ItemKind.Moment, ExpiresAt = expires, Token = _next++, Tag = plan.FactsName };
        if (plan.Writer && writerAvailable)
        {
            tail.Pending = true;
            tail.Deadline = now + plan.WaitSeconds;
            tail.Fallback = plan.Fallback;
            _items.Add(tail);
            return tail.Token;
        }
        tail.Lines = [.. plan.Fallback];
        if (tail.Lines.Count > 0) _items.Add(tail);
        return 0;
    }

    /// <summary>The writer's exchange for a moment arrived (or failed: null/empty keeps the fallback).</summary>
    public void Settle(int token, IReadOnlyList<BanterLine>? writer)
    {
        if (token == 0) return;
        var it = _items.FirstOrDefault(i => i.Token == token);
        if (it is null || !it.Pending) return;
        it.Pending = false;
        it.Lines = writer is { Count: > 0 } ? [.. writer] : [.. it.Fallback];
        if (it.Lines.Count == 0) _items.Remove(it);
    }

    /// <summary>
    /// The next line to speak, or null. <paramref name="banterAllowed"/>: the director says it is quiet enough for
    /// banter (moments do not wait for that). Nothing is returned while a line is being spoken or in the gap after one.
    /// </summary>
    public BanterLine? Next(double now, bool speaking, bool banterAllowed)
    {
        _items.RemoveAll(i => now > i.ExpiresAt);
        foreach (var i in _items.Where(i => i.Pending && now >= i.Deadline)) { i.Pending = false; i.Lines = [.. i.Fallback]; }
        _items.RemoveAll(i => !i.Pending && i.Lines.Count == 0);
        if (speaking) { _wasSpeaking = true; return null; }
        if (_wasSpeaking) { _wasSpeaking = false; _endedAt = now; }
        if (now < _notBefore) return null;
        // a moment goes first and blocks what comes after it only while it is still waiting for its writer
        foreach (var it in _items.OrderBy(i => i.Kind == ItemKind.Moment ? 0 : 1))
        {
            if (it.Pending) { if (it.Kind == ItemKind.Moment) return null; continue; }
            bool sameItem = it == _current;
            if (it.Kind == ItemKind.Banter && !banterAllowed && !sameItem) continue;      // an exchange once started runs on
            if (now < _endedAt + (sameItem || it.Kind == ItemKind.Moment ? LineGap : ItemGap)) return null;
            var line = it.Lines[0];
            it.Lines.RemoveAt(0);
            LastKind = it.Kind;
            LastTag = it.Tag;
            _current = it;
            if (it.Lines.Count == 0) _items.Remove(it);
            _notBefore = now + LineGap;
            return line;
        }
        return null;
    }

    /// <summary>Play-by-play cut in: the banter waiting is dropped (moments stay).</summary>
    public void Interrupted() => _items.RemoveAll(i => i.Kind == ItemKind.Banter);

    public void Clear() { _items.Clear(); _notBefore = 0; _current = null; }
}
