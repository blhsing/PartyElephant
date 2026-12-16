namespace PartyElephant.Core;

/// <summary>
/// One-time first-run defaults for one install, set by a marker the coordinator places on that machine (never hard-coded for every
/// install; docs/TMC_LAPTOP_MODE.md "Seeding"):
/// <list type="bullet">
/// <item>the environment variable <see cref="TmcAuthEnv"/> = <c>1</c> (or <c>true</c>), or</item>
/// <item>an (empty) file <see cref="TmcAuthMarkerFile"/> in the data folder (<c>%LOCALAPPDATA%\PartyElephant</c>).</item>
/// </list>
/// With a marker, the first start turns <see cref="GameSettings.RequireTmcAuth"/> on and sets <see cref="GameSettings.TmcAuthSeeded"/>, so
/// it is done once: switched off later in Settings, it stays off. Without a marker nothing changes.
/// </summary>
public static class SettingsSeeds
{
    public const string TmcAuthEnv = "PARTYELEPHANT_SEED_TMC_AUTH";
    public const string TmcAuthMarkerFile = "seed-tmc-auth";

    /// <summary>True when this install is marked for TMC sign-in (the environment value or the marker file in <paramref name="dataDir"/>).</summary>
    public static bool TmcAuthMarked(string? dataDir, Func<string, string?>? env = null)
    {
        var v = (env ?? Environment.GetEnvironmentVariable)(TmcAuthEnv)?.Trim();
        if (v is "1" || string.Equals(v, "true", StringComparison.OrdinalIgnoreCase)) return true;
        try { return dataDir is not null && File.Exists(Path.Combine(dataDir, TmcAuthMarkerFile)); }
        catch (Exception) { return false; }
    }

    /// <summary>The settings with the one-time seeds applied (the same object when nothing applies).</summary>
    public static GameSettings Apply(GameSettings s, bool tmcAuthMarked)
    {
        if (!tmcAuthMarked || s.TmcAuthSeeded) return s;
        return s with { RequireTmcAuth = true, TmcAuthSeeded = true };
    }
}
