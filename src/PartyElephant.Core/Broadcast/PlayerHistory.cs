namespace PartyElephant.Core.Broadcast;

/// <summary>
/// What the game remembers about one player across parties (plan 4.7 item 4). Matched by the exact name, so a changed
/// spelling is a different player. Only facts counted from finished games; nothing here is written by a model.
/// </summary>
public sealed record PlayerRecord
{
    public string Name { get; init; } = "";
    public int GamesPlayed { get; init; }
    /// <summary>First place in a game with at least two players.</summary>
    public int Wins { get; init; }
    /// <summary>A top-three place in a game with at least three players (a win counts).</summary>
    public int Podiums { get; init; }
    /// <summary>Best final place ever (1 = won; 0 = unknown) and how many players were in that game.</summary>
    public int BestRank { get; init; }
    public int BestRankField { get; init; }
    public int BestPoints { get; init; }
    /// <summary>Avatar id → games with it.</summary>
    public Dictionary<string, int> Avatars { get; init; } = new();
    public DateTimeOffset LastSeen { get; init; }

    public string? FavouriteAvatar =>
        Avatars.Count == 0 ? null : Avatars.OrderByDescending(a => a.Value).ThenBy(a => a.Key, StringComparer.Ordinal).First().Key;
}

/// <summary>
/// The book of <see cref="PlayerRecord"/>s. Pure logic with JSON in and out; the server keeps one in a local file next
/// to settings.json (<c>playerhistory.json</c>). A finished game counts once (by its game id), however often it is applied.
/// </summary>
public sealed class PlayerHistoryBook
{
    public const int MaxRemembered = 2000;

    private readonly Dictionary<string, PlayerRecord> _players = new(StringComparer.Ordinal);
    private readonly List<string> _applied = [];

    public IReadOnlyCollection<PlayerRecord> Players => _players.Values;
    public int Count => _players.Count;

    /// <summary>The record of this exact name, or null.</summary>
    public PlayerRecord? Lookup(string? name) =>
        name is not null && _players.TryGetValue(name, out var r) ? r : null;

    /// <summary>True when this game was counted already.</summary>
    public bool HasApplied(string gameId) => _applied.Contains(gameId);

    /// <summary>
    /// Counts a finished game: every human who took part (bots and kicked players do not count). Returns false when the
    /// game was counted before, or had no one to count.
    /// </summary>
    public bool Apply(HistoryRecord h)
    {
        if (string.IsNullOrEmpty(h.GameId) || HasApplied(h.GameId)) return false;
        int field = h.Ranking.Count;
        bool any = false;
        foreach (var p in h.Ranking)
        {
            if (p.IsBot || p.Kicked || string.IsNullOrWhiteSpace(p.Name)) continue;
            any = true;
            var r = _players.TryGetValue(p.Name, out var old) ? old : new PlayerRecord { Name = p.Name };
            bool win = p.Rank == 1 && field >= 2;
            bool podium = p.Rank is >= 1 and <= 3 && field >= 3;
            if (win && !podium) podium = true;
            var avatars = new Dictionary<string, int>(r.Avatars);
            if (!string.IsNullOrEmpty(p.AvatarId)) avatars[p.AvatarId] = avatars.GetValueOrDefault(p.AvatarId) + 1;
            bool better = p.Rank >= 1 && (r.BestRank == 0 || p.Rank < r.BestRank || (p.Rank == r.BestRank && field > r.BestRankField));
            _players[p.Name] = r with
            {
                GamesPlayed = r.GamesPlayed + 1,
                Wins = r.Wins + (win ? 1 : 0),
                Podiums = r.Podiums + (podium ? 1 : 0),
                BestRank = better ? p.Rank : r.BestRank,
                BestRankField = better ? field : r.BestRankField,
                BestPoints = Math.Max(r.BestPoints, p.Points),
                Avatars = avatars,
                LastSeen = h.FinishedAt > r.LastSeen ? h.FinishedAt : r.LastSeen,
            };
        }
        if (!any) return false;
        _applied.Add(h.GameId);
        if (_applied.Count > MaxRemembered) _applied.RemoveRange(0, _applied.Count - MaxRemembered);
        return true;
    }

    /// <summary>Forgets everything (the host menu's "clear history").</summary>
    public void Clear()
    {
        _players.Clear();
        _applied.Clear();
    }

    private sealed record File(List<PlayerRecord> Players, List<string> Applied);

    public string ToJson() => CoreJson.Serialize(new File(_players.Values.OrderBy(p => p.Name, StringComparer.Ordinal).ToList(), _applied), indented: true);

    /// <summary>Reads a book; a broken or unknown file gives an empty book.</summary>
    public static PlayerHistoryBook FromJson(string? json)
    {
        var book = new PlayerHistoryBook();
        if (string.IsNullOrWhiteSpace(json)) return book;
        try
        {
            var f = CoreJson.Deserialize<File>(json);
            if (f is null) return book;
            foreach (var p in f.Players ?? [])
                if (!string.IsNullOrWhiteSpace(p?.Name)) book._players[p.Name] = p with { Avatars = p.Avatars ?? new() };
            book._applied.AddRange(f.Applied ?? []);
        }
        catch (System.Text.Json.JsonException) { return new PlayerHistoryBook(); }
        return book;
    }
}
