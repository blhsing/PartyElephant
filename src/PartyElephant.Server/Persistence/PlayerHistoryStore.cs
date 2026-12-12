using PartyElephant.Core;
using PartyElephant.Core.Broadcast;

namespace PartyElephant.Server.Persistence;

/// <summary>
/// The player history of the live broadcast (plan 4.7 item 4): one local file, <c>playerhistory.json</c>, next to
/// settings.json, written atomically. Updated when a game ends; the host menu clears it. Never leaves the laptop on its
/// own (the writer is given only the few facts of the players in the room). Thread-safe.
/// </summary>
public sealed class PlayerHistoryStore
{
    private readonly DataStore _data;
    private readonly object _gate = new();
    private PlayerHistoryBook _book;

    public string Path => System.IO.Path.Combine(_data.Root, "playerhistory.json");

    public PlayerHistoryStore(DataStore data)
    {
        _data = data;
        _book = Load();
    }

    private PlayerHistoryBook Load()
    {
        try { return PlayerHistoryBook.FromJson(File.Exists(Path) ? File.ReadAllText(Path) : null); }
        catch (IOException) { return new PlayerHistoryBook(); }
    }

    /// <summary>Counts a finished game once. True when something changed (and was saved).</summary>
    public bool Apply(HistoryRecord h)
    {
        lock (_gate)
        {
            if (!_book.Apply(h)) return false;
            _data.WriteAtomic(Path, _book.ToJson());
            return true;
        }
    }

    /// <summary>The records of these exact names (names without a record are left out).</summary>
    public List<PlayerRecord> Lookup(IEnumerable<string> names)
    {
        lock (_gate) return names.Distinct(StringComparer.Ordinal).Select(_book.Lookup).OfType<PlayerRecord>().ToList();
    }

    public int Count { get { lock (_gate) return _book.Count; } }

    /// <summary>Forgets every player and deletes the file.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _book.Clear();
            try { if (File.Exists(Path)) File.Delete(Path); } catch (IOException) { _data.WriteAtomic(Path, _book.ToJson()); }
        }
    }
}
