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
    /// <summary>TMC mode: this player's record kept by the online service (keyed by employee ID; null = none, the default).</summary>
    public OnlineRecord? Online { get; init; }

    public string? FavouriteAvatar =>
        Avatars.Count == 0 ? null : Avatars.OrderByDescending(a => a.Value).ThenBy(a => a.Key, StringComparer.Ordinal).First().Key;
}

/// <summary>One round in the online service's history of a player (online rotation or a party laptop's upload).</summary>
public sealed record OnlineRound(string Game, int Place, int Points, int Field, DateTimeOffset At, string Source);

/// <summary>
/// A TMC player's record from the online service (docs/TMC_LAPTOP_MODE.md), keyed by employee ID. Counted by round, since the online game has
/// no "game" of several rounds: rounds played, round wins (first place with at least two players), top-three finishes (at least three players),
/// the most played and the best minigame. Only numbers the service reported; nothing here is written by a model.
/// </summary>
public sealed record OnlineRecord
{
    public string EmployeeId { get; init; } = "";
    public string? Name { get; init; }
    public int RoundsPlayed { get; init; }
    public int RoundsOnline { get; init; }
    public int RoundsParty { get; init; }
    public int RoundWins { get; init; }
    public int RoundPodiums { get; init; }
    /// <summary>Minigame id played most often (null = none).</summary>
    public string? FavouriteGame { get; init; }
    /// <summary>Minigame id with the most round wins (null = no win).</summary>
    public string? BestGame { get; init; }
    public DateTimeOffset? LastPlayed { get; init; }
    public DateTimeOffset FetchedAt { get; init; }

    /// <summary>The record counted from the service's rounds (any order; rounds with an empty game id or no place are skipped).</summary>
    public static OnlineRecord FromRounds(string employeeId, string? name, IEnumerable<OnlineRound> rounds, DateTimeOffset fetchedAt)
    {
        int played = 0, online = 0, party = 0, wins = 0, podiums = 0;
        DateTimeOffset? last = null;
        var byGame = new Dictionary<string, int>(StringComparer.Ordinal);
        var winsByGame = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var r in rounds)
        {
            if (string.IsNullOrWhiteSpace(r.Game) || r.Place < 1) continue;
            played++;
            if (string.Equals(r.Source, "party", StringComparison.OrdinalIgnoreCase)) party++; else online++;
            bool win = r.Place == 1 && (r.Field <= 0 || r.Field >= 2);
            bool podium = r.Place <= 3 && (r.Field <= 0 || r.Field >= 3) || win;
            if (win) { wins++; winsByGame[r.Game] = winsByGame.GetValueOrDefault(r.Game) + 1; }
            if (podium) podiums++;
            byGame[r.Game] = byGame.GetValueOrDefault(r.Game) + 1;
            if (last is null || r.At > last) last = r.At;
        }
        static string? Top(Dictionary<string, int> d) =>
            d.Count == 0 ? null : d.OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.Ordinal).First().Key;
        return new OnlineRecord
        {
            EmployeeId = employeeId, Name = name, RoundsPlayed = played, RoundsOnline = online, RoundsParty = party, RoundWins = wins, RoundPodiums = podiums,
            FavouriteGame = Top(byGame), BestGame = Top(winsByGame), LastPlayed = last, FetchedAt = fetchedAt,
        };
    }

    /// <summary>The minigame's name in the game's language (the id itself when unknown).</summary>
    public static string GameName(string id, string lang) => (id, lang == "en") switch
    {
        ("sizzle", true) => "Sizzle Cube", ("sizzle", false) => "滋滋骰子牛",
        ("glide", true) => "Glide Academy", ("glide", false) => "滑翔學園",
        ("trapdoor", true) => "Trapdoor Twirl", ("trapdoor", false) => "陷阱轉轉樂",
        ("bumper", true) => "Bumper Bash", ("bumper", false) => "碰碰大亂鬥",
        ("rally", true) => "Jingle Rally", ("rally", false) => "叮噹飆車",
        ("pop", true) => "Jingle Pop", ("pop", false) => "叮噹爆爆樂",
        _ => id,
    };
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

    // ---- TMC mode: the online service's records, keyed by employee ID (none unless TMC players joined) ----
    private readonly Dictionary<string, OnlineRecord> _online = new(StringComparer.Ordinal);

    public int OnlineCount => _online.Count;

    /// <summary>Keeps (replaces) the online record of <see cref="OnlineRecord.EmployeeId"/>. False when it has no employee ID.</summary>
    public bool SetOnline(OnlineRecord record)
    {
        if (string.IsNullOrWhiteSpace(record.EmployeeId)) return false;
        _online[record.EmployeeId] = record;
        if (_online.Count > MaxRemembered)
            foreach (var old in _online.Values.OrderBy(r => r.FetchedAt).Take(_online.Count - MaxRemembered).ToList()) _online.Remove(old.EmployeeId);
        return true;
    }

    public OnlineRecord? LookupOnline(string? employeeId) =>
        employeeId is not null && _online.TryGetValue(employeeId, out var r) ? r : null;

    /// <summary>
    /// The record of this name with the online record of <paramref name="employeeId"/> attached (a TMC player). With only an online record the
    /// result is a record of that name with no local games. Null when there is neither.
    /// </summary>
    public PlayerRecord? Lookup(string? name, string? employeeId)
    {
        var local = Lookup(name);
        var online = LookupOnline(employeeId);
        if (online is null) return local;
        return (local ?? new PlayerRecord { Name = name ?? online.Name ?? "" }) with { Online = online };
    }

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
        _online.Clear();
    }

    private sealed record File(List<PlayerRecord> Players, List<string> Applied, List<OnlineRecord>? Online = null);

    public string ToJson() => CoreJson.Serialize(new File(_players.Values.OrderBy(p => p.Name, StringComparer.Ordinal).ToList(), _applied,
        _online.Count == 0 ? null : _online.Values.OrderBy(o => o.EmployeeId, StringComparer.Ordinal).ToList()), indented: true);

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
            foreach (var o in f.Online ?? []) if (o is not null) book.SetOnline(o);
        }
        catch (System.Text.Json.JsonException) { return new PlayerHistoryBook(); }
        return book;
    }
}
