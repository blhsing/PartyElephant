using System.Text.Json;
using Microsoft.Extensions.Logging;
using Windows.Networking.NetworkOperators;

namespace PartyElephant.Net.Hotspot;

/// <summary>
/// The user's own Mobile Hotspot settings, saved to disk *before* the game changes them, so they can be put back
/// even if the game process is killed (%LOCALAPPDATA%\PartyElephant\hotspot-restore.json, the user's own
/// profile folder; the passphrase is the user's own hotspot key, which Windows Settings shows that user anyway).
/// Deleted once restored.
/// </summary>
public sealed record UserHotspotBackup(string Ssid, string Passphrase, TetheringWiFiBand Band, bool WasOn, bool? IdleTimeoutWasEnabled)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string FilePath { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PartyElephant", "hotspot-restore.json");

    public static UserHotspotBackup? Load()
    {
        try { return File.Exists(FilePath) ? JsonSerializer.Deserialize<UserHotspotBackup>(File.ReadAllText(FilePath), Json) : null; }
        catch { return null; }
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
    }

    public static void Delete()
    {
        try { File.Delete(FilePath); } catch { /* best effort */ }
    }

    /// <summary>Stand-alone recovery (e.g. after the game was killed): stop the hotspot if it was off before,
    /// put the settings back, delete the backup. Returns false when there is nothing to restore.</summary>
    public static async Task<bool> RestoreAsync(NetworkOptions options, ILogger? log = null)
    {
        var b = Load();
        if (b is null) return false;
        var source = new Upstream.AdapterCatalog(options).DefaultInternet()
                     ?? throw new InvalidOperationException("No connection profile to bind the hotspot API to");
        var h = new HotspotController(log);
        h.Bind(source.Profile);
        if (!b.WasOn) await h.StopAsync();
        if (b.Ssid.Length > 0 && b.Passphrase.Length >= 8) await h.ConfigureAsync(b.Ssid, b.Passphrase, b.Band);
        if (b.WasOn && h.Snapshot()?.State != TetheringOperationalState.On) await h.StartAsync();
        if (b.IdleTimeoutWasEnabled == true) await HotspotController.SetIdleTimeoutAsync(true);
        Delete();
        return true;
    }
}
