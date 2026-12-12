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
        if (e.K is "hit" or "shoved" or "pop" && e.V is { } v) sig = Math.Clamp(sig + Math.Min(v / 20f, 0.2f), 0, 1);
        return new BroadcastEvent(gameId, e.K, e.T, e.P, e.P >= 0 ? nameOf(e.P) : null, null, sig);
    }

    /// <summary>The winner call at the end of a round (always big, delivered dramatically).</summary>
    public static BroadcastEvent Winner(string gameId, int tick, int playerId, string? name) =>
        new(gameId, "winner", tick, playerId, name, null, 1f);

    /// <summary>The game is about to start (intro line).</summary>
    public static BroadcastEvent Start(string gameId, int tick) => new(gameId, "start", tick, -1, null, null, 0.6f);
}
