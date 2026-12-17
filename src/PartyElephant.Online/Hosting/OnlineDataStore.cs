using System.Text.Json;
using PartyElephant.Core;
using PartyElephant.Core.Contracts;

namespace PartyElephant.Online.Hosting;

/// <summary>
/// The admin's rotation settings (contract: <c>GET/PUT /api/online/admin/settings</c>
/// <c>{minPlayers, practiceCapSeconds, podiumSeconds, minigames, rallyLaps, writerEnabled, voiceEnabled}</c>), kept in
/// <c>online-settings.json</c>.
/// </summary>
public sealed record OnlineSettings
{
    public int MinPlayers { get; init; } = 8;
    public double PracticeCapSeconds { get; init; } = 60;
    public double PodiumSeconds { get; init; } = 20;
    public double IdleGraceSeconds { get; init; } = 15;
    /// <summary>null = every registered minigame.</summary>
    public string[]? Minigames { get; init; }
    public int RallyLaps { get; init; } = 3;
    public bool WriterEnabled { get; init; }
    public bool VoiceEnabled { get; init; } = true;
    /// <summary>The hosts' commentary languages (<c>zh-TW</c>, <c>en</c>; each a pair of hosts and its own speech); null = zh-TW.</summary>
    public string[]? HostLanguages { get; init; }

    public PerpetualOptions ToPerpetual() => new()
    {
        MinPlayers = MinPlayers,
        PracticeCapSeconds = PracticeCapSeconds,
        PodiumSeconds = PodiumSeconds,
        IdleGraceSeconds = IdleGraceSeconds,
        FillSkill = BotSkill.Easy,
        Minigames = Minigames,
    };

    /// <summary>Values clamped like Core clamps them (the perpetual part) and the rally laps to 1..9.</summary>
    public OnlineSettings Normalized(IReadOnlyCollection<string> known, int maxPlayers)
    {
        var p = ToPerpetual().Normalized(known, maxPlayers);
        return this with
        {
            MinPlayers = p.MinPlayers,
            PracticeCapSeconds = p.PracticeCapSeconds,
            PodiumSeconds = p.PodiumSeconds,
            IdleGraceSeconds = p.IdleGraceSeconds,
            Minigames = p.Minigames?.ToArray(),
            RallyLaps = Math.Clamp(RallyLaps, 1, 9),
            HostLanguages = HostLanguages?.Where(l => l is "zh-TW" or "en").Distinct().ToArray() is { Length: > 0 } langs ? langs : null,
        };
    }
}

/// <summary>Files in the data folder: <c>settings.json</c> (GameSettings), <c>online-settings.json</c>, <c>autosave.json</c>.</summary>
public sealed class OnlineDataStore
{
    public string Root { get; }
    public string SettingsPath => Path.Combine(Root, "settings.json");
    public string OnlineSettingsPath => Path.Combine(Root, "online-settings.json");
    public string AutosavePath => Path.Combine(Root, "autosave.json");
    /// <summary>The live player database (in <see cref="Root"/> unless a separate store folder is given: Azure's local disk).</summary>
    public string DatabasePath { get; }
    /// <summary>Where a store kept apart is snapshotted to (<c>{Root}\players.db</c>).</summary>
    public string SnapshotPath => Path.Combine(Root, "players.db");

    public OnlineDataStore(string root, string? storeDir = null)
    {
        Root = root;
        Directory.CreateDirectory(root);
        if (storeDir is not null) Directory.CreateDirectory(storeDir);
        DatabasePath = Path.Combine(storeDir ?? root, "players.db");
    }

    public GameSettings? LoadSettings() => Read<GameSettings>(SettingsPath);
    public void SaveSettings(GameSettings s) => WriteAtomic(SettingsPath, CoreJson.Serialize(s, indented: true));

    public OnlineSettings? LoadOnlineSettings() => Read<OnlineSettings>(OnlineSettingsPath);
    public void SaveOnlineSettings(OnlineSettings s) => WriteAtomic(OnlineSettingsPath, CoreJson.Serialize(s, indented: true));

    public string? ReadAutosave() => File.Exists(AutosavePath) ? File.ReadAllText(AutosavePath) : null;
    public void WriteAutosave(string json) => WriteAtomic(AutosavePath, json);

    private static T? Read<T>(string path) where T : class
    {
        try { return File.Exists(path) ? CoreJson.Deserialize<T>(File.ReadAllText(path)) : null; }
        catch (JsonException) { return null; }
    }

    private static readonly object WriteLock = new();

    private static void WriteAtomic(string path, string text)
    {
        lock (WriteLock)
        {
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, text);
            File.Move(tmp, path, overwrite: true);
        }
    }
}
