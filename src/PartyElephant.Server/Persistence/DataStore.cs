using System.Text;
using PartyElephant.Core;

namespace PartyElephant.Server.Persistence;

/// <summary>
/// Files under the data folder (%LOCALAPPDATA%\PartyElephant): settings.json, autosave.json, saves\, history\,
/// photos\, logs\. All writes are atomic (temp file + replace). Thread-safe.
/// </summary>
public sealed class DataStore
{
    private readonly object _gate = new();

    public string Root { get; }
    public string SettingsPath => Path.Combine(Root, "settings.json");
    public string AutosavePath => Path.Combine(Root, "autosave.json");
    public string SavesDir => Path.Combine(Root, "saves");
    public string HistoryDir => Path.Combine(Root, "history");
    public string PhotosDir => Path.Combine(Root, "photos");
    public string LogsDir => Path.Combine(Root, "logs");

    public DataStore(string root)
    {
        Root = root;
        foreach (var d in new[] { Root, SavesDir, HistoryDir, PhotosDir, LogsDir }) Directory.CreateDirectory(d);
    }

    // ---------------------------------------------------------------- settings

    public GameSettings? LoadSettings()
    {
        try { return File.Exists(SettingsPath) ? CoreJson.Deserialize<GameSettings>(File.ReadAllText(SettingsPath)) : null; }
        catch (Exception) { return null; }
    }

    public void SaveSettings(GameSettings s) => WriteAtomic(SettingsPath, CoreJson.Serialize(s, indented: true));

    // ---------------------------------------------------------------- autosave / saves

    public void WriteAutosave(string json) => WriteAtomic(AutosavePath, json);

    public string? ReadAutosave() => File.Exists(AutosavePath) ? File.ReadAllText(AutosavePath) : null;

    /// <summary>Save names: letters/digits/space/-/_ (any script), max 64 chars.</summary>
    public static string? CleanName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var sb = new StringBuilder();
        foreach (var ch in name.Trim())
            if (char.IsLetterOrDigit(ch) || ch is ' ' or '-' or '_') sb.Append(ch);
        var s = sb.ToString().Trim();
        if (s.Length == 0) return null;
        return s.Length > 64 ? s[..64] : s;
    }

    public string? SavePath(string name) => CleanName(name) is { } n ? Path.Combine(SavesDir, n + ".json") : null;

    public bool WriteSave(string name, string json)
    {
        var path = SavePath(name);
        if (path is null) return false;
        WriteAtomic(path, json);
        return true;
    }

    public string? ReadSave(string name)
    {
        var path = SavePath(name);
        return path is not null && File.Exists(path) ? File.ReadAllText(path) : null;
    }

    public bool DeleteSave(string name)
    {
        var path = SavePath(name);
        if (path is null || !File.Exists(path)) return false;
        File.Delete(path);
        return true;
    }

    public List<SaveSummary> ListSaves()
    {
        var list = new List<SaveSummary>();
        foreach (var f in Directory.EnumerateFiles(SavesDir, "*.json"))
        {
            try
            {
                var save = CoreJson.Deserialize<SessionSave>(File.ReadAllText(f));
                if (save is null) continue;
                var st = save.State;
                list.Add(new SaveSummary(Path.GetFileNameWithoutExtension(f), save.SavedAt, st.Phase,
                    st.Players.Count(p => p.Registered), st.RoundIndex + 1, st.Settings.Rounds));
            }
            catch (Exception) { /* skip unreadable */ }
        }
        return list.OrderByDescending(s => s.SavedAt).ToList();
    }

    // ---------------------------------------------------------------- history

    public static bool IsSafeId(string? id) =>
        !string.IsNullOrEmpty(id) && id.Length <= 80 && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    public void WriteHistory(HistoryRecord h) =>
        WriteAtomic(Path.Combine(HistoryDir, h.GameId + ".json"), CoreJson.Serialize(h, indented: true));

    public HistoryRecord? ReadHistory(string gameId)
    {
        if (!IsSafeId(gameId)) return null;
        var path = Path.Combine(HistoryDir, gameId + ".json");
        try { return File.Exists(path) ? CoreJson.Deserialize<HistoryRecord>(File.ReadAllText(path)) : null; }
        catch (Exception) { return null; }
    }

    public List<HistorySummary> ListHistory()
    {
        var list = new List<HistorySummary>();
        foreach (var f in Directory.EnumerateFiles(HistoryDir, "*.json"))
        {
            try
            {
                var h = CoreJson.Deserialize<HistoryRecord>(File.ReadAllText(f));
                if (h is null) continue;
                list.Add(new HistorySummary(h.GameId, h.FinishedAt, h.Ranking.Count, h.Rounds.Count, h.Ranking.FirstOrDefault()?.Name));
            }
            catch (Exception) { }
        }
        return list.OrderByDescending(h => h.FinishedAt).ToList();
    }

    // ---------------------------------------------------------------- helpers

    public void WriteAtomic(string path, string text) => WriteAtomic(path, Encoding.UTF8.GetBytes(text));

    public void WriteAtomic(string path, byte[] bytes)
    {
        lock (_gate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var tmp = path + ".tmp";
            File.WriteAllBytes(tmp, bytes);
            File.Move(tmp, path, overwrite: true);
        }
    }
}
