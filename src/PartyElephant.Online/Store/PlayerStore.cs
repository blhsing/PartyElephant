using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace PartyElephant.Online.Store;

/// <summary>A player's preferences (contract: <c>{avatar, car, paint, talent, lang, gfx, voiceMute}</c>). Null = not set.</summary>
public sealed record PlayerPrefs(string? Avatar = null, string? Car = null, int? Paint = null, string? Talent = null,
    string? Lang = null, string? Gfx = null, bool? VoiceMute = null)
{
    public static readonly PlayerPrefs Empty = new();

    /// <summary>Values cut to sane sizes (they come from phones).</summary>
    public PlayerPrefs Sanitized() => new(Cut(Avatar), Cut(Car), Paint is >= 0 and < 36 ? Paint : null, Cut(Talent),
        Lang is "en" or "zh-TW" ? Lang : null, Cut(Gfx, 16), VoiceMute);

    /// <summary>The fields set in <paramref name="patch"/> replace these.</summary>
    public PlayerPrefs Merge(PlayerPrefs patch) => new(patch.Avatar ?? Avatar, patch.Car ?? Car, patch.Paint ?? Paint,
        patch.Talent ?? Talent, patch.Lang ?? Lang, patch.Gfx ?? Gfx, patch.VoiceMute ?? VoiceMute);

    private static string? Cut(string? s, int max = 64) => string.IsNullOrWhiteSpace(s) ? null : s.Length > max ? s[..max] : s;
}

public sealed record StoredPlayer(string EmployeeId, string Name, string? Mail, string? Department, PlayerPrefs Prefs,
    bool Banned, DateTimeOffset FirstSeen, DateTimeOffset LastSeen);

/// <summary>One recorded round result of one player. <see cref="Source"/>: <c>online</c> or <c>party</c>.</summary>
public sealed record StoredRound(string EmployeeId, string GameId, int RoundIndex, int Rotation, string Minigame, int Place,
    int Points, int Field, DateTimeOffset At, string Source);

public sealed record RoundEntry(string EmployeeId, int Place, int Points, string? Name = null);

public sealed record RotationEntry(string EmployeeId, int Place, int Points, int RoundsPlayed);

public sealed record MinigameStats(string Minigame, int Played, int Wins, int BestPlace, int Points, double AvgPlace = 0);

/// <summary>What the hosts and the profile page say about a player's record.</summary>
public sealed record PlayerSummary(string EmployeeId, int Rounds, int Wins, int Podiums, int Points, int Rotations,
    int RotationWins, int? BestRotationPlace, IReadOnlyList<MinigameStats> Minigames, DateTimeOffset? LastPlayed);

/// <summary>
/// The player store (SQLite, <c>players.db</c> in the data folder; docs/ONLINE_SERVICE_PLAN.md item 6): players by employee id
/// with their preferences and ban flag, every recorded round (online and party) and every finished rotation. Bots are
/// never recorded (callers pass people only). Thread-safe (a connection per call, pooled).
/// </summary>
public sealed class PlayerStore : Hosts.IHostsHistory
{
    private readonly string _cs;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

    public string Path { get; }

    public PlayerStore(string path)
    {
        Path = path;
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))!);
        _cs = new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadWriteCreate, Cache = SqliteCacheMode.Shared, Pooling = true }.ToString();
        using var c = Open();
        Exec(c, "PRAGMA journal_mode=WAL;");
        Exec(c, """
            CREATE TABLE IF NOT EXISTS players(
              employee_id TEXT PRIMARY KEY, name TEXT NOT NULL, mail TEXT, department TEXT,
              prefs TEXT NOT NULL DEFAULT '{}', banned INTEGER NOT NULL DEFAULT 0,
              first_seen TEXT NOT NULL, last_seen TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS rounds(
              id INTEGER PRIMARY KEY AUTOINCREMENT, employee_id TEXT NOT NULL, game_id TEXT NOT NULL, round_index INTEGER NOT NULL,
              rotation INTEGER NOT NULL, minigame TEXT NOT NULL, place INTEGER NOT NULL, points INTEGER NOT NULL,
              field INTEGER NOT NULL, at TEXT NOT NULL, source TEXT NOT NULL,
              UNIQUE(source, game_id, round_index, employee_id));
            CREATE INDEX IF NOT EXISTS rounds_player ON rounds(employee_id, at);
            CREATE TABLE IF NOT EXISTS rotations(
              id INTEGER PRIMARY KEY AUTOINCREMENT, game_id TEXT NOT NULL UNIQUE, rotation INTEGER NOT NULL,
              started_at TEXT NOT NULL, finished_at TEXT NOT NULL, minigames TEXT NOT NULL, field INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS rotation_results(
              rotation_id INTEGER NOT NULL, employee_id TEXT NOT NULL, place INTEGER NOT NULL, points INTEGER NOT NULL,
              rounds_played INTEGER NOT NULL, PRIMARY KEY(rotation_id, employee_id));
            CREATE INDEX IF NOT EXISTS rotation_results_player ON rotation_results(employee_id);
            """);
    }

    private SqliteConnection Open()
    {
        var c = new SqliteConnection(_cs);
        c.Open();
        Exec(c, "PRAGMA busy_timeout=5000;");
        return c;
    }

    private static void Exec(SqliteConnection c, string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static SqliteCommand Cmd(SqliteConnection c, string sql, params (string Name, object? Value)[] args)
    {
        var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (n, v) in args) cmd.Parameters.AddWithValue(n, v ?? DBNull.Value);
        return cmd;
    }

    private static string Iso(DateTimeOffset t) => t.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
    private static DateTimeOffset ParseIso(string s) => DateTimeOffset.Parse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    /// <summary>"tmc:902216" → "902216"; null for other keys (anonymous phones and bots are not stored).</summary>
    public static string? EmployeeIdOfKey(string? playerKey) =>
        playerKey is not null && playerKey.StartsWith("tmc:", StringComparison.Ordinal) && playerKey.Length > 4 ? playerKey[4..] : null;

    // ------------------------------------------------------------------ players

    /// <summary>A signed-in player: created or refreshed (name, mail, department, last seen).</summary>
    public void UpsertPlayer(string employeeId, string name, string? mail = null, string? department = null, DateTimeOffset? now = null)
    {
        var t = Iso(now ?? DateTimeOffset.UtcNow);
        using var c = Open();
        using var cmd = Cmd(c, """
            INSERT INTO players(employee_id, name, mail, department, first_seen, last_seen) VALUES($id, $name, $mail, $dept, $t, $t)
            ON CONFLICT(employee_id) DO UPDATE SET name = $name, mail = COALESCE($mail, mail), department = COALESCE($dept, department), last_seen = $t;
            """, ("$id", employeeId), ("$name", name), ("$mail", mail), ("$dept", department), ("$t", t));
        cmd.ExecuteNonQuery();
    }

    public StoredPlayer? GetPlayer(string employeeId)
    {
        using var c = Open();
        using var cmd = Cmd(c, "SELECT employee_id, name, mail, department, prefs, banned, first_seen, last_seen FROM players WHERE employee_id = $id", ("$id", employeeId));
        using var r = cmd.ExecuteReader();
        return r.Read() ? ReadPlayer(r) : null;
    }

    public IReadOnlyList<StoredPlayer> GetPlayers(IEnumerable<string> employeeIds) =>
        employeeIds.Distinct().Select(GetPlayer).Where(p => p is not null).Select(p => p!).ToList();

    /// <summary>Players whose id, name, mail or department contains <paramref name="q"/> (all when empty), most recent first.</summary>
    public IReadOnlyList<StoredPlayer> SearchPlayers(string? q, int limit = 200)
    {
        using var c = Open();
        using var cmd = Cmd(c, """
            SELECT employee_id, name, mail, department, prefs, banned, first_seen, last_seen FROM players
            WHERE $q = '' OR employee_id LIKE $like ESCAPE '\' OR name LIKE $like ESCAPE '\' OR mail LIKE $like ESCAPE '\' OR department LIKE $like ESCAPE '\'
            ORDER BY last_seen DESC LIMIT $limit
            """, ("$q", q?.Trim() ?? ""), ("$like", "%" + Escape(q?.Trim() ?? "") + "%"), ("$limit", Math.Clamp(limit, 1, 5000)));
        using var r = cmd.ExecuteReader();
        var list = new List<StoredPlayer>();
        while (r.Read()) list.Add(ReadPlayer(r));
        return list;
    }

    private static string Escape(string s) => s.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    private static StoredPlayer ReadPlayer(SqliteDataReader r) => new(
        r.GetString(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3),
        ParsePrefs(r.GetString(4)), r.GetInt64(5) != 0, ParseIso(r.GetString(6)), ParseIso(r.GetString(7)));

    private static PlayerPrefs ParsePrefs(string json)
    {
        try { return JsonSerializer.Deserialize<PlayerPrefs>(json, Json) ?? PlayerPrefs.Empty; }
        catch (JsonException) { return PlayerPrefs.Empty; }
    }

    public PlayerPrefs GetPrefs(string employeeId) => GetPlayer(employeeId)?.Prefs ?? PlayerPrefs.Empty;

    /// <summary>Merge a change into the player's preferences (the fields set in <paramref name="patch"/>). Returns the result;
    /// null when the player is unknown.</summary>
    public PlayerPrefs? UpdatePrefs(string employeeId, PlayerPrefs patch)
    {
        using var c = Open();
        using var tx = c.BeginTransaction();
        string? json;
        using (var get = Cmd(c, "SELECT prefs FROM players WHERE employee_id = $id", ("$id", employeeId)))
        {
            get.Transaction = tx;
            json = get.ExecuteScalar() as string;
        }
        if (json is null) return null;
        var merged = ParsePrefs(json).Merge(patch.Sanitized()).Sanitized();
        using (var set = Cmd(c, "UPDATE players SET prefs = $p WHERE employee_id = $id", ("$id", employeeId), ("$p", JsonSerializer.Serialize(merged, Json))))
        {
            set.Transaction = tx;
            set.ExecuteNonQuery();
        }
        tx.Commit();
        return merged;
    }

    /// <summary>Ban or unban (an unknown id is created as a placeholder, so a ban can precede the first sign-in).</summary>
    public void SetBanned(string employeeId, bool banned)
    {
        var t = Iso(DateTimeOffset.UtcNow);
        using var c = Open();
        using var cmd = Cmd(c, """
            INSERT INTO players(employee_id, name, banned, first_seen, last_seen) VALUES($id, $id, $b, $t, $t)
            ON CONFLICT(employee_id) DO UPDATE SET banned = $b;
            """, ("$id", employeeId), ("$b", banned ? 1 : 0), ("$t", t));
        cmd.ExecuteNonQuery();
    }

    public bool IsBanned(string employeeId)
    {
        using var c = Open();
        using var cmd = Cmd(c, "SELECT banned FROM players WHERE employee_id = $id", ("$id", employeeId));
        return cmd.ExecuteScalar() is long b && b != 0;
    }

    // ------------------------------------------------------------------ rounds and rotations

    /// <summary>Record one round (people only). A round already recorded (same source, game and round index) is not added
    /// again. Returns the rows added.</summary>
    public int RecordRound(string source, string gameId, int roundIndex, int rotation, string minigame, int field,
        DateTimeOffset at, IEnumerable<RoundEntry> entries)
    {
        using var c = Open();
        using var tx = c.BeginTransaction();
        int added = 0;
        foreach (var e in entries)
        {
            EnsurePlayer(c, tx, e.EmployeeId, at, e.Name);
            using var cmd = Cmd(c, """
                INSERT OR IGNORE INTO rounds(employee_id, game_id, round_index, rotation, minigame, place, points, field, at, source)
                VALUES($id, $g, $i, $rot, $mg, $place, $pts, $field, $at, $src)
                """, ("$id", e.EmployeeId), ("$g", gameId), ("$i", roundIndex), ("$rot", rotation), ("$mg", minigame),
                ("$place", e.Place), ("$pts", e.Points), ("$field", field), ("$at", Iso(at)), ("$src", source));
            cmd.Transaction = tx;
            added += cmd.ExecuteNonQuery();
        }
        tx.Commit();
        return added;
    }

    /// <summary>Record a finished rotation's ranking (people only). Once per game id.</summary>
    public bool RecordRotation(string gameId, int rotation, DateTimeOffset startedAt, DateTimeOffset finishedAt,
        IReadOnlyList<string> minigames, int field, IEnumerable<RotationEntry> entries)
    {
        using var c = Open();
        using var tx = c.BeginTransaction();
        long id;
        using (var ins = Cmd(c, """
            INSERT OR IGNORE INTO rotations(game_id, rotation, started_at, finished_at, minigames, field) VALUES($g, $r, $s, $f, $m, $field);
            SELECT changes(), last_insert_rowid();
            """, ("$g", gameId), ("$r", rotation), ("$s", Iso(startedAt)), ("$f", Iso(finishedAt)), ("$m", string.Join(",", minigames)), ("$field", field)))
        {
            ins.Transaction = tx;
            using var r = ins.ExecuteReader();
            r.Read();
            if (r.GetInt64(0) == 0) return false;
            id = r.GetInt64(1);
        }
        foreach (var e in entries)
        {
            EnsurePlayer(c, tx, e.EmployeeId, finishedAt);
            using var cmd = Cmd(c, "INSERT OR IGNORE INTO rotation_results(rotation_id, employee_id, place, points, rounds_played) VALUES($r, $id, $p, $pts, $n)",
                ("$r", id), ("$id", e.EmployeeId), ("$p", e.Place), ("$pts", e.Points), ("$n", e.RoundsPlayed));
            cmd.Transaction = tx;
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
        return true;
    }

    /// <summary>Results may name someone who never signed in here (party uploads): keep a placeholder row.</summary>
    private static void EnsurePlayer(SqliteConnection c, SqliteTransaction tx, string employeeId, DateTimeOffset at, string? name = null)
    {
        using var cmd = Cmd(c, "INSERT OR IGNORE INTO players(employee_id, name, first_seen, last_seen) VALUES($id, $name, $t, $t)",
            ("$id", employeeId), ("$name", string.IsNullOrWhiteSpace(name) ? employeeId : name.Trim()), ("$t", Iso(at)));
        cmd.Transaction = tx;
        cmd.ExecuteNonQuery();
    }

    /// <summary>The player's recorded rounds, newest first.</summary>
    public IReadOnlyList<StoredRound> Rounds(string employeeId, int limit = 100)
    {
        using var c = Open();
        using var cmd = Cmd(c, """
            SELECT employee_id, game_id, round_index, rotation, minigame, place, points, field, at, source FROM rounds
            WHERE employee_id = $id ORDER BY at DESC, id DESC LIMIT $n
            """, ("$id", employeeId), ("$n", Math.Clamp(limit, 1, 10000)));
        using var r = cmd.ExecuteReader();
        var list = new List<StoredRound>();
        while (r.Read())
            list.Add(new(r.GetString(0), r.GetString(1), r.GetInt32(2), r.GetInt32(3), r.GetString(4), r.GetInt32(5), r.GetInt32(6),
                r.GetInt32(7), ParseIso(r.GetString(8)), r.GetString(9)));
        return list;
    }

    public PlayerSummary Summary(string employeeId)
    {
        using var c = Open();
        var games = new List<MinigameStats>();
        int rounds = 0, wins = 0, podiums = 0, points = 0;
        DateTimeOffset? last = null;
        using (var cmd = Cmd(c, """
            SELECT minigame, COUNT(*), SUM(place = 1), MIN(place), SUM(points), SUM(place <= 3), MAX(at), AVG(place) FROM rounds
            WHERE employee_id = $id GROUP BY minigame ORDER BY COUNT(*) DESC
            """, ("$id", employeeId)))
        using (var r = cmd.ExecuteReader())
        {
            while (r.Read())
            {
                var s = new MinigameStats(r.GetString(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3), r.GetInt32(4), Math.Round(r.GetDouble(7), 2));
                games.Add(s);
                rounds += s.Played; wins += s.Wins; points += s.Points; podiums += r.GetInt32(5);
                var at = ParseIso(r.GetString(6));
                if (last is null || at > last) last = at;
            }
        }
        int rotations = 0, rotationWins = 0;
        int? best = null;
        using (var cmd = Cmd(c, "SELECT COUNT(*), COALESCE(SUM(place = 1), 0), MIN(place) FROM rotation_results WHERE employee_id = $id", ("$id", employeeId)))
        using (var r = cmd.ExecuteReader())
        {
            if (r.Read())
            {
                rotations = r.GetInt32(0);
                rotationWins = r.GetInt32(1);
                best = r.IsDBNull(2) ? null : r.GetInt32(2);
            }
        }
        return new(employeeId, rounds, wins, podiums, points, rotations, rotationWins, best, games, last);
    }

    /// <summary>
    /// The hosts' view of a player's record (<see cref="Hosts.IHostsHistory"/>): finished rotations online count as games (wins,
    /// podiums, best place and its field, best points), and so do party games (by their rounds' game id, best round place).
    /// Null for anyone not signed in with a TMC key or with nothing recorded.
    /// </summary>
    public Task<Core.Broadcast.PlayerRecord?> RecordAsync(string playerKey, string name, CancellationToken ct)
    {
        if (EmployeeIdOfKey(playerKey) is not { } id) return Task.FromResult<Core.Broadcast.PlayerRecord?>(null);
        return Task.Run(() => HostsRecord(id, name), ct);
    }

    internal Core.Broadcast.PlayerRecord? HostsRecord(string employeeId, string name)
    {
        using var c = Open();
        int games = 0, wins = 0, podiums = 0, best = 0, bestField = 0, bestPoints = 0;
        DateTimeOffset last = default;
        void Take(int place, int field, int points, string at)
        {
            games++;
            if (place == 1 && field >= 2) wins++;
            if (place <= 3 && field >= 3) podiums++;
            if (best == 0 || place < best || (place == best && field > bestField)) { best = place; bestField = field; }
            bestPoints = Math.Max(bestPoints, points);
            var t = ParseIso(at);
            if (t > last) last = t;
        }
        using (var cmd = Cmd(c, """
            SELECT rr.place, r.field, rr.points, r.finished_at FROM rotation_results rr JOIN rotations r ON r.id = rr.rotation_id
            WHERE rr.employee_id = $id
            """, ("$id", employeeId)))
        using (var r = cmd.ExecuteReader())
            while (r.Read()) Take(r.GetInt32(0), r.GetInt32(1), r.GetInt32(2), r.GetString(3));
        using (var cmd = Cmd(c, """
            SELECT MIN(place), MAX(field), SUM(points), MAX(at) FROM rounds WHERE employee_id = $id AND source = 'party' GROUP BY game_id
            """, ("$id", employeeId)))
        using (var r = cmd.ExecuteReader())
            while (r.Read()) Take(r.GetInt32(0), r.GetInt32(1), r.GetInt32(2), r.GetString(3));
        if (games == 0) return null;
        var avatar = GetPrefs(employeeId).Avatar;
        return new Core.Broadcast.PlayerRecord
        {
            Name = name, GamesPlayed = games, Wins = wins, Podiums = podiums, BestRank = best, BestRankField = bestField,
            BestPoints = bestPoints, LastSeen = last,
            Avatars = avatar is null ? new() : new() { [avatar] = games },
        };
    }

    public (int Players, int Rounds, int Rotations) Counts()
    {
        using var c = Open();
        using var cmd = Cmd(c, "SELECT (SELECT COUNT(*) FROM players), (SELECT COUNT(*) FROM rounds), (SELECT COUNT(*) FROM rotations)");
        using var r = cmd.ExecuteReader();
        r.Read();
        return (r.GetInt32(0), r.GetInt32(1), r.GetInt32(2));
    }

    /// <summary>The players for the admin's list: id, name, last seen, rounds recorded, ban flag (most recent first).</summary>
    public IReadOnlyList<(StoredPlayer Player, int Rounds)> PlayerList(string? q, int limit = 200)
    {
        var players = SearchPlayers(q, limit);
        if (players.Count == 0) return [];
        using var c = Open();
        var counts = new Dictionary<string, int>();
        using (var cmd = Cmd(c, "SELECT employee_id, COUNT(*) FROM rounds GROUP BY employee_id"))
        using (var r = cmd.ExecuteReader())
            while (r.Read()) counts[r.GetString(0)] = r.GetInt32(1);
        return players.Select(p => (p, counts.GetValueOrDefault(p.EmployeeId))).ToList();
    }

    public sealed record RotationResult(int Rotation, string GameId, DateTimeOffset FinishedAt, int Place, int Field, int Points, int RoundsPlayed);

    /// <summary>The player's finished rotations, newest first.</summary>
    public IReadOnlyList<RotationResult> Rotations(string employeeId, int limit = 100)
    {
        using var c = Open();
        using var cmd = Cmd(c, """
            SELECT r.rotation, r.game_id, r.finished_at, rr.place, r.field, rr.points, rr.rounds_played
            FROM rotation_results rr JOIN rotations r ON r.id = rr.rotation_id WHERE rr.employee_id = $id ORDER BY r.finished_at DESC LIMIT $n
            """, ("$id", employeeId), ("$n", Math.Clamp(limit, 1, 10000)));
        using var r = cmd.ExecuteReader();
        var list = new List<RotationResult>();
        while (r.Read())
            list.Add(new(r.GetInt32(0), r.GetString(1), ParseIso(r.GetString(2)), r.GetInt32(3), r.GetInt32(4), r.GetInt32(5), r.GetInt32(6)));
        return list;
    }

    /// <summary>Every recorded round as CSV (<c>date,source,rotation,game,employeeId,name,place,of,points</c>, the admin UI's
    /// export). Excel opens it as UTF-8 (BOM written by the caller).</summary>
    public void ExportCsv(TextWriter w)
    {
        w.WriteLine("date,source,rotation,game,employeeId,name,place,of,points");
        using var c = Open();
        using var cmd = Cmd(c, """
            SELECT r.at, r.source, r.rotation, r.minigame, r.employee_id, p.name, r.place, r.field, r.points
            FROM rounds r LEFT JOIN players p ON p.employee_id = r.employee_id ORDER BY r.at, r.id
            """);
        using var r = cmd.ExecuteReader();
        var sb = new StringBuilder();
        while (r.Read())
        {
            sb.Clear();
            for (int i = 0; i < 9; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(CsvField(r.IsDBNull(i) ? "" : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture) ?? ""));
            }
            w.WriteLine(sb.ToString());
        }
    }

    /// <summary>CSV quoting, and a leading apostrophe for cells a spreadsheet would run as a formula.</summary>
    internal static string CsvField(string s)
    {
        if (s.Length > 0 && s[0] is '=' or '+' or '-' or '@' or '\t' or '\r' && !double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out _)) s = "'" + s;
        return s.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
    }
}
