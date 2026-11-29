// Lead-owned contract between the server and the Windows network module.
namespace PartyElephant.Net.Contracts;

public sealed record HotspotConfig(string Ssid, string Password);

public enum UpstreamKind { None, PhoneWifi, PhoneUsb, PhoneBluetooth, VenueWifi, Ethernet, Other }

public sealed record NetworkStatus(
    bool HotspotOn,
    string? Ssid,
    string? Password,
    string HotspotAddress,            // normally 192.168.137.1
    int ClientCount,
    bool InternetOk,
    UpstreamKind Upstream,
    string? UpstreamName,             // e.g. the provider phone's SSID or adapter name
    int? ProviderPlayerId,
    bool SetupDone,                   // one-time elevated setup (hosts.ics, firewall) completed
    string? Problem);                 // i18n key of the current problem, if any

public interface INetworkControl
{
    NetworkStatus Status { get; }
    event Action<NetworkStatus>? StatusChanged;

    Task StartHotspotAsync(HotspotConfig config, CancellationToken ct = default);
    Task StopHotspotAsync(CancellationToken ct = default);

    /// <summary>Join the provider phone's own hotspot as upstream and share it to the game hotspot.</summary>
    Task UsePhoneUplinkAsync(int providerPlayerId, string ssid, string password, CancellationToken ct = default);

    /// <summary>Use a USB/Bluetooth tethered phone or any other adapter as upstream.</summary>
    Task UseAdapterUplinkAsync(string adapterName, int? providerPlayerId, CancellationToken ct = default);

    /// <summary>Runs the one-time elevated setup (UAC prompt): hosts.ics probe entries, firewall rules.</summary>
    Task<bool> RunElevatedSetupAsync(CancellationToken ct = default);

    /// <summary>Phone IP on the hotspot → MAC, where Windows exposes it (null otherwise).</summary>
    string? MacForIp(string ip);
}
