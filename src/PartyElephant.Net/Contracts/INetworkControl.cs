// Lead-owned contract between the server and the Windows network module.
namespace PartyElephant.Net.Contracts;

public sealed record HotspotConfig(string Ssid, string Password);

public enum UpstreamKind { None, PhoneWifi, PhoneUsb, PhoneBluetooth, VenueWifi, Ethernet, Other }

/// <summary>PLAN §6 internet source: A = the laptop's own connection, B = a player's phone.</summary>
public enum InternetSource { None, Laptop, Phone }

/// <summary>A nearby Wi-Fi network (network menu, alternative A).</summary>
public sealed record WifiNetwork(
    string Ssid,
    int SignalPercent,
    string Band,                      // "2.4GHz" | "5GHz" | "6GHz" (strongest access point)
    int? Channel,
    bool Secured,
    string Auth,                      // "open" | "wpa2" | "wpa3" | "wpa2/wpa3" | "owe" | "enterprise" | "other"
    bool Joinable,                    // false for enterprise (802.1X) networks: cannot be joined with a password
    bool Saved,                       // the user has a saved Windows profile for it (used as is)
    bool Connected,
    bool? NeedsSignIn);               // null = unknown until joined; true = browser sign-in detected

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
    string? Problem,                  // i18n key of the current problem, if any
    // --- added by the network module (PLAN §6 "Internet source"); optional so existing constructions compile ---
    InternetSource Source = InternetSource.None,     // A = Laptop (its own Wi-Fi/Ethernet), B = Phone
    string? UpstreamBand = null,                     // "2.4GHz" | "5GHz" | "6GHz" when the upstream is Wi-Fi
    int? UpstreamChannel = null,
    IReadOnlyList<string>? Notices = null,           // every active net.problem.* key (Problem = the most important)
    string? UpstreamAddress = null);                 // laptop address on the upstream link, CIDR ("192.168.43.7/24"), when Source = Phone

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

    // --- added by the network module (PLAN §6 alternative A); default bodies keep other implementations compiling ---

    /// <summary>Alternative A: share the laptop's own connection (its current Wi-Fi network or Ethernet). Leaves a
    /// phone's hotspot and returns the Wi-Fi to the network it was on before. Rolls back if that fails.</summary>
    Task UseLaptopConnectionAsync(CancellationToken ct = default) => Task.CompletedTask;

    /// <summary>Scans for nearby Wi-Fi networks (network menu). Does not change the connection.</summary>
    Task<IReadOnlyList<WifiNetwork>> ScanWifiAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<WifiNetwork>>([]);

    /// <summary>Alternative A: joins another Wi-Fi network with the laptop (the user's saved profile when there is
    /// one, else a temporary profile removed later) and shares it. Rolls back to the previous network on failure.</summary>
    Task JoinWifiAsync(string ssid, string? password, CancellationToken ct = default) =>
        Task.FromException(new NotSupportedException("Network control not available"));
}
