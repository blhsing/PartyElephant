using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using PartyElephant.Online.Hosting;

namespace PartyElephant.Online.Store;

/// <summary>
/// The player store kept on a fast local disk with copies on durable storage (docs/AZURE_GAME_SERVER_PLAN.md "Store on Azure").
/// On Azure App Service (Windows) the live <c>players.db</c> sits in <see cref="OnlineOptions.StoreDir"/> on the instance's local
/// disk (<c>D:\local</c>: survives this app's process restarts, is reset by a site restart and is not carried to another
/// instance), and a consistent copy (SQLite's online backup) is written to <c>{DataDir}\players.db</c> on <c>D:\home</c> (the
/// persistent share) every <see cref="OnlineOptions.SnapshotSeconds"/> when the store changed, and on shutdown.
/// <list type="bullet">
/// <item><b>Restore</b> (<see cref="Prepare"/>, before the store opens): no local database but a snapshot → the snapshot is copied in.</item>
/// <item><b>Import</b> (<see cref="Prepare"/>): a file <c>{DataDir}\import\players.db</c> (a copy of aiservices' store, see
///   <see cref="ExportCopy"/>) replaces the live database once; the replaced one is kept as <c>{DataDir}\players.db.before-import-{time}</c>
///   and the import file is renamed <c>players.db.imported-{time}</c>.</item>
/// </list>
/// SQLite never opens a file on the share: snapshots are written to a local temporary file first, then copied and renamed.
/// </summary>
public sealed class StoreSnapshots : BackgroundService, IOnlineHealthProbe
{
    public const string ImportFolder = "import";

    private readonly OnlineDataStore _data;
    private readonly PlayerStore _store;
    private readonly ILogger<StoreSnapshots> _log;
    private readonly TimeSpan _every;
    private readonly object _gate = new();
    private (long, long, long, long) _lastSeen = (-1, -1, -1, -1);

    public StoreSnapshots(OnlineDataStore data, PlayerStore store, IOptions<OnlineOptions> options, ILogger<StoreSnapshots> log)
    {
        _data = data;
        _store = store;
        _log = log;
        Enabled = options.Value.SnapshotsStore;
        _every = TimeSpan.FromSeconds(Math.Clamp(options.Value.SnapshotSeconds, 5, 3600));
    }

    public bool Enabled { get; }
    public DateTimeOffset? LastSnapshot { get; private set; }
    public string? LastProblem { get; private set; }
    public int Snapshots { get; private set; }

    public string Name => "storeSnapshot";

    public Task<HealthCheck> CheckAsync(CancellationToken ct) => Task.FromResult(
        !Enabled ? HealthCheck.Disabled("the store is in the data folder")
        : LastProblem is { } p ? HealthCheck.Degraded($"last snapshot failed: {p}")
        : HealthCheck.Ok(detail: LastSnapshot is { } at ? $"{Snapshots} snapshots, last {at:HH:mm:ss} UTC" : "no change yet"));

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        if (!Enabled) return;
        // a restored or imported store gets its first copy at once, so a crash right after the start cannot lose it
        await Task.Yield();
        TrySnapshot(force: false);
        using var timer = new PeriodicTimer(_every);
        try { while (await timer.WaitForNextTickAsync(stop)) TrySnapshot(force: false); }
        catch (OperationCanceledException) { }
    }

    public override async Task StopAsync(CancellationToken ct)
    {
        await base.StopAsync(ct);
        if (Enabled) TrySnapshot(force: false);
    }

    /// <summary>Takes a snapshot when the live files changed since the last one (or always with <paramref name="force"/>).</summary>
    public bool TrySnapshot(bool force)
    {
        if (!Enabled) return false;
        lock (_gate)
        {
            var seen = Signature(_store.Path);
            if (!force && seen == _lastSeen) return false;
            try
            {
                WriteSnapshot(_store.Path, _data.SnapshotPath);
                _lastSeen = seen;
                LastSnapshot = DateTimeOffset.UtcNow;
                LastProblem = null;
                Snapshots++;
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SqliteException)
            {
                LastProblem = ex.GetType().Name;
                _log.LogWarning("player store snapshot failed: {Message}", ex.Message);
                return false;
            }
        }
    }

    /// <summary>The database's and its WAL's size and write time: any commit changes one of them.</summary>
    private static (long, long, long, long) Signature(string db)
    {
        static (long, long) Of(string p) { var f = new FileInfo(p); return f.Exists ? (f.Length, f.LastWriteTimeUtc.Ticks) : (0, 0); }
        var (a, b) = Of(db);
        var (c, d) = Of(db + "-wal");
        return (a, b, c, d);
    }

    /// <summary>A consistent single-file copy of <paramref name="source"/> (SQLite online backup, rollback journal) at <paramref name="target"/>;
    /// built in a local temporary file, then copied beside the target and renamed over it.</summary>
    public static void WriteSnapshot(string source, string target)
    {
        var localTmp = source + ".snapshot.tmp";
        var targetTmp = target + ".tmp";
        try
        {
            ExportCopy(source, localTmp);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(target))!);
            File.Copy(localTmp, targetTmp, overwrite: true);
            File.Move(targetTmp, target, overwrite: true);
        }
        finally
        {
            TryDelete(localTmp);
            TryDelete(targetTmp);
        }
    }

    /// <summary>
    /// The export tool: a consistent copy of a (possibly live) store, opened read-only, as one self-contained file. Used for the
    /// snapshots and, on aiservices, for the one-time move to Azure (<c>PartyElephant.Online.exe export-store &lt;file&gt;</c>).
    /// </summary>
    public static void ExportCopy(string source, string target)
    {
        if (!File.Exists(source)) throw new FileNotFoundException("no player store", source);
        TryDelete(target);
        var src = new SqliteConnectionStringBuilder { DataSource = source, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString();
        var dst = new SqliteConnectionStringBuilder { DataSource = target, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false }.ToString();
        using var from = new SqliteConnection(src);
        using var to = new SqliteConnection(dst);
        from.Open();
        to.Open();
        from.BackupDatabase(to);
        using var cmd = to.CreateCommand();
        cmd.CommandText = "PRAGMA journal_mode=DELETE;";   // one file, no -wal beside it
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// Before the store opens: imports <c>{DataDir}\import\players.db</c> when present, else restores the snapshot when the live
    /// database is missing. Returns what it did (for the log), or null.
    /// </summary>
    public static string? Prepare(OnlineDataStore data, bool snapshots, TimeProvider? time = null)
    {
        var live = data.DatabasePath;
        var stamp = (time ?? TimeProvider.System).GetUtcNow().ToString("yyyyMMdd-HHmmss");
        var import = Path.Combine(data.Root, ImportFolder, "players.db");
        if (File.Exists(import))
        {
            if (File.Exists(live)) WriteSnapshot(live, Path.Combine(data.Root, $"players.db.before-import-{stamp}"));
            var counts = ReplaceLive(import, live);   // throws on a file that is not a player store: the service then does not start
            File.Move(import, Path.Combine(data.Root, ImportFolder, $"players.db.imported-{stamp}"));
            return $"imported {import} ({counts})";
        }
        if (snapshots && !File.Exists(live) && File.Exists(data.SnapshotPath))
        {
            var counts = ReplaceLive(data.SnapshotPath, live);
            return $"restored the snapshot {data.SnapshotPath} ({counts})";
        }
        return null;
    }

    /// <summary>Copies a single-file store (a snapshot or an export) to the local disk, checks it, and makes it the live database.</summary>
    private static string ReplaceLive(string from, string live)
    {
        var copy = live + ".incoming.tmp";
        var tmp = live + ".restore.tmp";
        try
        {
            File.Copy(from, copy, overwrite: true);
            var counts = Validate(copy);
            ExportCopy(copy, tmp);
            SqliteConnection.ClearAllPools();
            foreach (var f in new[] { live + "-wal", live + "-shm" }) TryDelete(f);
            File.Move(tmp, live, overwrite: true);
            return counts;
        }
        finally
        {
            TryDelete(copy);
            TryDelete(tmp);
        }
    }

    /// <summary>The file is a player store: it opens and has the players and rounds tables. Returns the counts.</summary>
    private static string Validate(string path)
    {
        var cs = new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString();
        using var c = new SqliteConnection(cs);
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT (SELECT COUNT(*) FROM players), (SELECT COUNT(*) FROM rounds)";
        try
        {
            using var r = cmd.ExecuteReader();
            r.Read();
            return $"{r.GetInt64(0)} players, {r.GetInt64(1)} rounds";
        }
        catch (SqliteException ex) { throw new InvalidDataException($"{path} is not a Party Elephant player store: {ex.Message}", ex); }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
