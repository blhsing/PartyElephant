using System.Text.Json;

namespace PartyElephant.Net.Setup;

/// <summary>Record of exactly what the elevated setup added, so uninstall can remove exactly that.
/// Stored in %ProgramData%\PartyElephant\network-setup.json (readable by the non-elevated game).</summary>
public sealed class SetupState
{
    public int Version { get; set; } = 1;
    public DateTime InstalledUtc { get; set; }
    public string Address { get; set; } = "";
    public bool StateDirCreated { get; set; }

    public bool HostsIcsExistedBefore { get; set; }
    public string? HostsIcsBackup { get; set; }
    public string? HostsIcsBlockHash { get; set; }

    public List<string> FirewallRules { get; set; } = [];
    /// <summary>Setup version (NetworkSetup.CurrentSetupVersion); 1 = first version (missing in old records).</summary>
    public int FirewallScopeVersion { get; set; } = 1;
    public string? WebRtcRemote { get; set; }
    public string? PortalRemote { get; set; }

    public bool MaxPeersApplied { get; set; }
    public bool MaxPeersHadValue { get; set; }
    public int MaxPeersPrevious { get; set; }
    public int MaxPeersValue { get; set; }

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string PathIn(string dir) => System.IO.Path.Combine(dir, "network-setup.json");

    public static SetupState? Load(string dir)
    {
        try
        {
            var p = PathIn(dir);
            return File.Exists(p) ? JsonSerializer.Deserialize<SetupState>(File.ReadAllText(p), Json) : null;
        }
        catch { return null; }
    }

    public void Save(string dir) => File.WriteAllText(PathIn(dir), JsonSerializer.Serialize(this, Json));
}
