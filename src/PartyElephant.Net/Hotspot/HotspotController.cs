using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Windows.Networking.Connectivity;
using Windows.Networking.NetworkOperators;

namespace PartyElephant.Net.Hotspot;

public sealed record HotspotSnapshot(
    TetheringOperationalState State,
    int ClientCount,
    int MaxClientCount,
    string? Ssid,
    string? Passphrase,
    TetheringWiFiBand Band);

public sealed record HotspotClient(string Mac, IReadOnlyList<string> HostNames);

/// <summary>Thin wrapper over the WinRT Mobile Hotspot API (NetworkOperatorTetheringManager).
/// One instance is bound to one sharing source (upstream connection profile).</summary>
public sealed class HotspotController
{
    private readonly ILogger _log;
    private NetworkOperatorTetheringManager? _manager;

    public HotspotController(ILogger? log = null) => _log = log ?? NullLogger.Instance;

    /// <summary>The connection profile currently shared (the upstream).</summary>
    public ConnectionProfile? Source { get; private set; }

    public static TetheringCapability CapabilityFor(ConnectionProfile profile) =>
        NetworkOperatorTetheringManager.GetTetheringCapabilityFromConnectionProfile(profile);

    /// <summary>Binds to a new sharing source. Does not start or stop anything.</summary>
    public void Bind(ConnectionProfile source)
    {
        _manager = NetworkOperatorTetheringManager.CreateFromConnectionProfile(source);
        Source = source;
    }

    public bool IsBound => _manager is not null;

    public HotspotSnapshot? Snapshot()
    {
        var m = _manager;
        if (m is null) return null;
        try
        {
            var ap = m.GetCurrentAccessPointConfiguration();
            return new HotspotSnapshot(m.TetheringOperationalState, (int)m.ClientCount, (int)m.MaxClientCount,
                ap.Ssid, ap.Passphrase, ap.Band);
        }
        catch (Exception ex)
        {
            _log.LogDebug(ex, "Hotspot snapshot failed");
            return null;
        }
    }

    public IReadOnlyList<HotspotClient> Clients()
    {
        var m = _manager;
        if (m is null) return [];
        try
        {
            return m.GetTetheringClients()
                .Select(c => new HotspotClient(NormalizeMac(c.MacAddress),
                    c.HostNames.Select(h => h.CanonicalName).ToList()))
                .ToList();
        }
        catch (Exception ex)
        {
            _log.LogDebug(ex, "GetTetheringClients failed");
            return [];
        }
    }

    public async Task ConfigureAsync(string ssid, string passphrase, TetheringWiFiBand? band = null)
    {
        var m = _manager ?? throw new InvalidOperationException("Hotspot not bound to a source");
        var ap = m.GetCurrentAccessPointConfiguration();
        ap.Ssid = ssid;
        ap.Passphrase = passphrase;
        if (band is { } b && ap.IsBandSupported(b)) ap.Band = b;
        await m.ConfigureAccessPointAsync(ap);
    }

    /// <summary>Starts tethering; returns null on success or the failure description.</summary>
    public async Task<string?> StartAsync()
    {
        var m = _manager ?? throw new InvalidOperationException("Hotspot not bound to a source");
        var r = await m.StartTetheringAsync();
        if (r.Status == TetheringOperationStatus.Success) return null;
        var msg = $"{r.Status}{(string.IsNullOrEmpty(r.AdditionalErrorMessage) ? "" : ": " + r.AdditionalErrorMessage)}";
        _log.LogWarning("StartTethering failed: {Message}", msg);
        return msg;
    }

    public async Task<string?> StopAsync()
    {
        var m = _manager;
        if (m is null) return null;
        if (m.TetheringOperationalState == TetheringOperationalState.Off) return null;
        var r = await m.StopTetheringAsync();
        if (r.Status == TetheringOperationStatus.Success) return null;
        var msg = $"{r.Status}{(string.IsNullOrEmpty(r.AdditionalErrorMessage) ? "" : ": " + r.AdditionalErrorMessage)}";
        _log.LogWarning("StopTethering failed: {Message}", msg);
        return msg;
    }

    /// <summary>Windows turns an idle hotspot off after 5 minutes unless this is disabled.</summary>
    public static bool IsIdleTimeoutEnabled()
    {
        try { return NetworkOperatorTetheringManager.IsNoConnectionsTimeoutEnabled(); }
        catch { return false; }
    }

    public static async Task SetIdleTimeoutAsync(bool enabled)
    {
        if (enabled) await NetworkOperatorTetheringManager.EnableNoConnectionsTimeoutAsync();
        else await NetworkOperatorTetheringManager.DisableNoConnectionsTimeoutAsync();
    }

    public static string NormalizeMac(string mac) =>
        mac.Replace('-', ':').ToLowerInvariant();
}
