using PartyElephant.Core.Minigames;

namespace PartyElephant.Core.Broadcast;

/// <summary>
/// Turns a minigame's frame events (<see cref="FrameEvent"/>, already in every snapshot) into broadcast events with a
/// significance score, so the director can filter. Unknown kinds and pure bookkeeping kinds (spawn, newcube, swarm…)
/// give null. Values are in the lobby language because the names come from the roster.
/// </summary>
public static class EventFeed
{
    // significance per (game, kind); 0.8 or more is a big moment
    private static readonly Dictionary<(string Game, string Kind), float> Table = new()
    {
        [("sizzle", "done")] = 0.9f, [("sizzle", "lost")] = 0.7f, [("sizzle", "cooked")] = 0.35f,
        [("sizzle", "hit")] = 0.2f, [("sizzle", "land")] = 0.12f,
        [("glide", "out")] = 0.85f, [("glide", "hit")] = 0.5f, [("glide", "bump")] = 0.3f,
        [("trapdoor", "fell")] = 0.85f, [("trapdoor", "flung")] = 0.55f, [("trapdoor", "shoved")] = 0.5f,
        [("trapdoor", "freeze")] = 0.5f, [("trapdoor", "count")] = 0.4f, [("trapdoor", "brake")] = 0.25f,
        [("trapdoor", "shove")] = 0.2f, [("trapdoor", "land")] = 0.1f,
        [("bumper", "fell")] = 0.85f, [("bumper", "pop")] = 0.5f, [("bumper", "hit")] = 0.4f,
        [("bumper", "dash")] = 0.15f, [("bumper", "land")] = 0.1f,
        // Jingle Rally (docs/RALLY.md "Events for the director"); the value-dependent kinds are refined in RallySignificance()
        [("rally", "lastCall")] = 0.9f, [("rally", "finish")] = 0.3f, [("rally", "lastLap")] = 0.55f, [("rally", "lap")] = 0.2f,
        [("rally", "overtake")] = 0.3f, [("rally", "crash")] = 0.45f, [("rally", "boost")] = 0.15f, [("rally", "fell")] = 0.6f,
        [("rally", "strip")] = 0.1f, [("rally", "bump")] = 0.1f, [("rally", "jump")] = 0.1f, [("rally", "landHard")] = 0.15f, [("rally", "respawn")] = 0.1f,
        [("rally", "santaStart")] = 0.7f, [("rally", "santaGift")] = 0.3f, [("rally", "lightsOn")] = 0.6f,
        // the critters of Critter Country (RallyCritters): a hit (v = the critter kind), a close dodge, a herd or a thrower about to go, the yeti's roar
        [("rally", "hazard")] = 0.45f, [("rally", "dodge")] = 0.3f, [("rally", "critter")] = 0.3f, [("rally", "roar")] = 0.5f,
        // Rally items (JingleRally.Items.cs): uses and hits; RallySignificance() raises the big ones (the Snow Owl, a Gift Swap, the catch-up items)
        [("rally", "itemHit")] = 0.35f, [("rally", "itemUse")] = 0.15f, [("rally", "owlDive")] = 0.8f, [("rally", "swap")] = 0.6f, [("rally", "block")] = 0.2f,
        [("rally", "frost")] = 0.05f, [("rally", "splat")] = 0.05f,
        // kart talents in Rally (P = the user; a shove names the kart that was shoved)
        [("rally", "switch")] = 0.55f, [("rally", "tow")] = 0.4f, [("rally", "shove")] = 0.3f,
        // Jingle Pop (docs/POP.md "Events"); PopSignificance() refines pops and eliminations by cause
        [("pop", "pop")] = 0.3f, [("pop", "steal")] = 0.5f, [("pop", "elim")] = 0.6f, [("pop", "fall")] = 0.5f, [("pop", "zone")] = 0.5f, [("pop", "shake")] = 0.6f,
        [("pop", "gremlin")] = 0.3f, [("pop", "reflect")] = 0.45f, [("pop", "bang")] = 0.3f, [("pop", "block")] = 0.15f, [("pop", "shield")] = 0.15f,
        [("pop", "smash")] = 0.1f, [("pop", "boost")] = 0.1f, [("pop", "strip")] = 0.1f, [("pop", "hazard")] = 0.2f, [("pop", "itemUse")] = 0.1f, [("pop", "landHard")] = 0.1f,
        [("pop", "santaStart")] = 0.7f, [("pop", "santaGift")] = 0.3f,
        // a single Snowball that popped (P = the kart hit): only a trick shot (V bit 1 backward, bit 2 off a wall) is worth a call
        [("pop", "snowHit")] = 0.5f,
    };

    /// <summary>The event kinds of a minigame that the feed scores (for the prefetch planner).</summary>
    public static IEnumerable<string> Kinds(string gameId) => Table.Keys.Where(k => k.Game == gameId).Select(k => k.Kind);

    /// <summary>The highest significance a kind can reach (a strong hit counts for more, see <see cref="From"/>); null when unscored.</summary>
    public static float? MaxSignificance(string gameId, string kind) =>
        Table.TryGetValue((gameId, kind), out float s) ? (kind is "hit" or "shoved" or "pop" ? Math.Min(1f, s + 0.2f) : s) : null;

    /// <summary>Events below this never reach the director's play-by-play.</summary>
    public const float MinSignificance = 0.25f;

    public static BroadcastEvent? From(string gameId, FrameEvent e, Func<int, string?> nameOf)
    {
        if (!Table.TryGetValue((gameId, e.K), out float sig)) return null;
        // a landing is only worth a call when it was a hard one
        if (e.K == "land" && (e.V ?? 0) < 6f) return null;
        // a strong hit counts for more
        if (e.K is "hit" or "shoved" or "pop" && gameId != "pop" && e.V is { } v) sig = Math.Clamp(sig + Math.Min(v / 20f, 0.2f), 0, 1);
        if (gameId == "rally") sig = RallySignificance(e, sig);
        if (gameId == "pop") sig = PopSignificance(e, sig);
        // Rally items name the other kart too (itemHit: the thrower; itemUse: the target; swap: the kart swapped with)
        string? other = gameId == "rally" && e.Q is int q && q >= 0 ? nameOf(q) : null;
        return new BroadcastEvent(gameId, e.K, e.T, e.P, e.P >= 0 ? nameOf(e.P) : null, other, sig);
    }

    /// <summary>Pop: the value of a pop or an elimination is the cause code (PopCause): a boss-hit like a bomb or a stomp is a better story than a zone tick.</summary>
    private static float PopSignificance(FrameEvent e, float sig)
    {
        int v = (int)MathF.Round(e.V ?? 0f);
        switch (e.K)
        {
            case "pop": return v is 3 or 12 or 13 ? 0.4f : v is 8 or 7 ? 0.15f : 0.3f;
            case "elim": return v is 8 ? 0.5f : 0.65f;
            case "snowHit": return (v & 3) != 0 ? 0.5f : 0.15f;
            default: return sig;
        }
    }

    /// <summary>Rally: the value says how big it was (finishing place, the place taken, impact speed, drift tier). The feed does
    /// not know a kart's place when it falls or laps, so those stay at a middling score.</summary>
    private static float RallySignificance(FrameEvent e, float sig)
    {
        int v = (int)MathF.Round(e.V ?? 0f);
        switch (e.K)
        {
            case "finish": return v == 1 ? 0.95f : v is 2 or 3 ? 0.8f : 0.2f;
            case "overtake": return v == 1 ? 0.8f : v <= 3 ? 0.6f : v <= 10 ? 0.3f : 0.2f;
            case "crash": return (e.V ?? 0f) >= 14f ? 0.8f : 0.45f;
            case "boost": return v >= 3 ? 0.35f : v >= 1 ? 0.15f : 0.1f;
            // V = the item (RallyItems): the leader-hunting owl, the swap and the launch traps are the stories; the catch-up items are worth a call when used
            case "itemHit": return v == RallyItems.SnowOwl ? 0.75f : v == RallyItems.GiftSwap ? 0.55f : v is RallyItems.JackInBox or RallyItems.PrankPresent or RallyItems.ShootingStar or RallyItems.GoldenBell ? 0.45f : 0.35f;
            case "itemUse": return v is RallyItems.SnowOwl or RallyItems.Blizzard or RallyItems.ShootingStar or RallyItems.GoldenBell or RallyItems.GiftSwap ? 0.4f : 0.15f;
            default: return sig;
        }
    }

    /// <summary>The winner call at the end of a round (always big, delivered dramatically).</summary>
    public static BroadcastEvent Winner(string gameId, int tick, int playerId, string? name) =>
        new(gameId, "winner", tick, playerId, name, null, 1f);

    /// <summary>The game is about to start (intro line).</summary>
    public static BroadcastEvent Start(string gameId, int tick) => new(gameId, "start", tick, -1, null, null, 0.6f);
}
