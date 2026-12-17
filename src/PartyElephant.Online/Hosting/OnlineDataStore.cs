using System.Text.Json;
using PartyElephant.Core;
using PartyElephant.Core.Contracts;

namespace PartyElephant.Online.Hosting;

/// <summary>
/// The admin's rotation settings (contract: <c>GET/PUT /api/online/admin/settings</c>
/// <c>{minPlayers, practiceCapSeconds, podiumSeconds, minigames, rallyLaps, writerEnabled, voiceEnabled, banterQuietSeconds, banterGapSeconds, lobbyChatGapSeconds}</c>), kept in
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
    /// <summary>The hosts' banter caps (<see cref="Hosts.HostsSettings"/>): during a round banter only after this many quiet seconds
    /// (no notable event), at most one exchange per <see cref="BanterGapSeconds"/>; lobby and practice chatter at most once per
    /// <see cref="LobbyChatGapSeconds"/>. 0 = that cap off.</summary>
    public double BanterQuietSeconds { get; init; } = Hosts.HostsSettings.DefaultBanterQuiet;
    public double BanterGapSeconds { get; init; } = Hosts.HostsSettings.DefaultBanterGap;
    public double LobbyChatGapSeconds { get; init; } = Hosts.HostsSettings.DefaultLobbyChatGap;

    /// <summary>The hosts' settings: the admin switches and the banter caps.</summary>
    public Hosts.HostsSettings HostsSettings() => new(VoiceEnabled, WriterEnabled, HostLanguages,
        BanterQuietSeconds, BanterGapSeconds, LobbyChatGapSeconds);

    public PerpetualOptions ToPerpetual() => new()
    {
        MinPlayers = MinPlayers,
        PracticeCapSeconds = PracticeCapSeconds,
        PodiumSeconds = PodiumSeconds,
        IdleGraceSeconds = IdleGraceSeconds,
        FillSkill = BotSkill.Easy,
        Minigames = Minigames,
    };

    private static double Clamp(double v, double lo, double hi, double fallback) => double.IsFinite(v) ? Math.Clamp(v, lo, hi) : fallback;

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
            BanterQuietSeconds = Clamp(BanterQuietSeconds, 0, 120, Hosts.HostsSettings.DefaultBanterQuiet),
            BanterGapSeconds = Clamp(BanterGapSeconds, 0, 600, Hosts.HostsSettings.DefaultBanterGap),
            LobbyChatGapSeconds = Clamp(LobbyChatGapSeconds, 0, 600, Hosts.HostsSettings.DefaultLobbyChatGap),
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
