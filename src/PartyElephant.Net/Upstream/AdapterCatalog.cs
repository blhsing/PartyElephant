using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using PartyElephant.Net.Contracts;
using Windows.Networking.Connectivity;

namespace PartyElephant.Net.Upstream;

/// <summary>An adapter the host can pick as upstream (network menu).</summary>
public sealed record UpstreamCandidate(
    string Name,                 // Windows interface alias ("Wi-Fi", "Ethernet 3")
    string Description,
    UpstreamKind Kind,
    bool Up,
    bool HasInternet,            // Windows' own connectivity level says Internet
    string? ProfileName,         // network (connection profile) name, if connected
    string? IPv4);

/// <summary>Finds adapters and their Windows connection profiles; classifies phone tethering adapters.</summary>
public sealed class AdapterCatalog(NetworkOptions options)
{
    public bool IsExcluded(string name, string description) =>
        options.ExcludedAdapterPatterns.Any(p =>
            name.Contains(p, StringComparison.OrdinalIgnoreCase) ||
            description.Contains(p, StringComparison.OrdinalIgnoreCase));

    public static UpstreamKind Classify(NetworkInterface nic)
    {
        var d = nic.Description;
        bool Has(string s) => d.Contains(s, StringComparison.OrdinalIgnoreCase);
        if (Has("Bluetooth")) return UpstreamKind.PhoneBluetooth;
        if (Has("Remote NDIS") || Has("RNDIS") || Has("Apple Mobile Device") || Has("iPhone") ||
            Has("Android") || Has("UsbNcm") || Has("USB NCM") || Has("Mobile Broadband"))
            return UpstreamKind.PhoneUsb;
        if (nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) return UpstreamKind.VenueWifi;
        if (nic.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet
            or NetworkInterfaceType.FastEthernetT or NetworkInterfaceType.FastEthernetFx)
            return UpstreamKind.Ethernet;   // incl. USB Ethernet dongles; phone USB tethering is RNDIS/NCM above
        return UpstreamKind.Other;
    }

    /// <summary>Physical-ish adapters usable as upstream (excludes loopback, tunnels on the exclusion list, and
    /// the hotspot's own virtual adapter).</summary>
    public IReadOnlyList<UpstreamCandidate> Candidates()
    {
        var profiles = ConnectedProfiles();
        var wlanIds = new HashSet<Guid>();
        try { using var w = new WlanClient(); foreach (var i in w.Interfaces()) wlanIds.Add(i.Id); }
        catch { /* WLAN service not running */ }
        var list = new List<UpstreamCandidate>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            if (IsExcluded(nic.Name, nic.Description) || IsPseudo(nic)) continue;
            var ipv4 = IPv4Of(nic);
            if (ipv4 == options.HotspotAddress) continue;          // the hotspot side itself
            // Wi-Fi: only real WLAN client interfaces (the driver's extra virtual ports are not upstreams)
            if (nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 && !wlanIds.Contains(NicGuid(nic))) continue;
            profiles.TryGetValue(NicGuid(nic), out var profile);
            var internet = profile?.GetNetworkConnectivityLevel() == NetworkConnectivityLevel.InternetAccess;
            list.Add(new UpstreamCandidate(nic.Name, nic.Description, Classify(nic),
                nic.OperationalStatus == OperationalStatus.Up, internet, profile?.ProfileName, ipv4));
        }
        return list;
    }

    /// <summary>Filter-driver bindings, WAN miniports, debugger and Wi-Fi Direct ports that Windows lists as
    /// interfaces but that can never carry internet for the game.</summary>
    public static bool IsPseudo(NetworkInterface nic)
    {
        var d = nic.Description;
        string[] patterns = ["Filter", "Packet Scheduler", "WAN Miniport", "Kernel Debug", "Wi-Fi Direct Virtual",
                             "Microsoft Hosted Network", "Teredo", "ISATAP", "6to4", "IP-HTTPS"];
        return patterns.Any(p => d.Contains(p, StringComparison.OrdinalIgnoreCase)) || nic.Name.EndsWith("-0000", StringComparison.Ordinal);
    }

    public NetworkInterface? FindNic(string name) =>
        NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n =>
            string.Equals(n.Name, name, StringComparison.OrdinalIgnoreCase)) ??
        NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n =>
            string.Equals(n.Description, name, StringComparison.OrdinalIgnoreCase));

    public NetworkInterface? FindNic(Guid id) =>
        NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n => NicGuid(n) == id);

    /// <summary>The connection profile of a connected adapter (the sharing source for the hotspot).</summary>
    public ConnectionProfile? ProfileFor(NetworkInterface nic) =>
        ConnectedProfiles().GetValueOrDefault(NicGuid(nic));

    /// <summary>Windows' current internet profile unless it belongs to an excluded adapter.</summary>
    public (ConnectionProfile Profile, NetworkInterface Nic)? DefaultInternet(bool preferNonPhone = false)
    {
        bool IsPhone(NetworkInterface n) => Classify(n) is UpstreamKind.PhoneUsb or UpstreamKind.PhoneBluetooth;
        (ConnectionProfile, NetworkInterface)? phoneFallback = null;
        var p = NetworkInformation.GetInternetConnectionProfile();
        if (p?.NetworkAdapter is { } a && FindNic(a.NetworkAdapterId) is { } nic && !IsExcluded(nic.Name, nic.Description))
        {
            if (!preferNonPhone || !IsPhone(nic)) return (p, nic);
            phoneFallback = (p, nic);
        }
        // any other non-excluded profile with internet
        foreach (var (id, prof) in ConnectedProfiles())
        {
            if (prof.GetNetworkConnectivityLevel() != NetworkConnectivityLevel.InternetAccess) continue;
            if (FindNic(id) is { } n && !IsExcluded(n.Name, n.Description) && IPv4Of(n) != options.HotspotAddress)
            {
                if (preferNonPhone && IsPhone(n)) { phoneFallback ??= (prof, n); continue; }
                return (prof, n);
            }
        }
        return phoneFallback;
    }

    private static Dictionary<Guid, ConnectionProfile> ConnectedProfiles()
    {
        var map = new Dictionary<Guid, ConnectionProfile>();
        foreach (var p in NetworkInformation.GetConnectionProfiles())
        {
            try
            {
                if (p.NetworkAdapter is not { } a) continue;
                if (p.GetNetworkConnectivityLevel() == NetworkConnectivityLevel.None) continue;
                var id = a.NetworkAdapterId;
                if (!map.TryGetValue(id, out var existing) ||
                    p.GetNetworkConnectivityLevel() > existing.GetNetworkConnectivityLevel())
                    map[id] = p;
            }
            catch { /* profile vanished */ }
        }
        return map;
    }

    public static Guid NicGuid(NetworkInterface nic) => Guid.TryParse(nic.Id, out var g) ? g : Guid.Empty;

    public static string? IPv4Of(NetworkInterface nic)
    {
        try
        {
            return nic.GetIPProperties().UnicastAddresses
                .FirstOrDefault(u => u.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString();
        }
        catch { return null; }
    }

    /// <summary>First IPv4 address with prefix, e.g. "192.168.43.7/24".</summary>
    public static string? IPv4CidrOf(NetworkInterface nic)
    {
        try
        {
            var u = nic.GetIPProperties().UnicastAddresses
                .FirstOrDefault(x => x.Address.AddressFamily == AddressFamily.InterNetwork);
            return u is null ? null : $"{u.Address}/{u.PrefixLength}";
        }
        catch { return null; }
    }

    public static IPAddress? IPv4AddressOf(NetworkInterface nic) =>
        IPv4Of(nic) is { } s ? IPAddress.Parse(s) : null;
}
