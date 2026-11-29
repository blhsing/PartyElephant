using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;

namespace PartyElephant.Server.Transport;

/// <summary>One local network interface, as the candidate policy sees it (testable without real adapters).</summary>
public sealed record LocalInterfaceInfo(
    string Name, string Description, NetworkInterfaceType Type, OperationalStatus Status,
    IReadOnlyList<IPAddress> Addresses, bool HasIPv4Gateway);

/// <summary>Which local addresses may be offered as WebRTC host candidates, and which are preferred.
/// <para>Offered: every address of every interface that is up, except loopback, tunnel and virtual adapters (VPNs,
/// Hyper-V/WSL/Docker switches, the DeskFerry tun2socks adapter …), link-local addresses and the excluded subnets.
/// This includes the game hotspot (192.168.137.1) and the upstream link: the provider phone's Wi-Fi hotspot
/// (Android 192.168.43.x and others, iPhone 172.20.10.x) or USB/Bluetooth tether (e.g. 192.168.42.x RNDIS), over
/// which the provider phone reaches the laptop directly.</para>
/// <para>Interfaces are judged by type and name, not by subnet: the iPhone hotspot's 172.20.10.0/28 lies inside
/// 172.16.0.0/12, which Hyper-V and WSL also use. The game hotspot runs on a "Wi-Fi Direct Virtual Adapter"; it is
/// never excluded (its subnet is always kept).</para></summary>
public sealed class CandidatePolicy
{
    public static readonly string[] DefaultVirtualPatterns =
    [
        "Hyper-V", "vEthernet", "VMware", "VirtualBox", "WSL", "Docker", "Wintun", "WireGuard", "Tailscale",
        "ZeroTier", "TAP-Windows", "OpenVPN", "tun2socks", "DeskFerry", "Npcap Loopback", "Teredo", "isatap",
    ];

    private readonly HashSet<IPAddress> _usable;
    private readonly HashSet<IPAddress> _upstream;

    public CandidatePolicy(IEnumerable<LocalInterfaceInfo> interfaces, string[] virtualPatterns,
        Func<IPAddress, bool> isExcluded, Func<IPAddress, bool> isPreferred, IPAddress? upstreamOverride = null)
    {
        _usable = [];
        _upstream = [];
        foreach (var i in interfaces)
        {
            if (i.Status != OperationalStatus.Up) continue;
            var virtualAdapter = i.Type is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel
                || (i.Type == (NetworkInterfaceType)53 /* PropVirtual */ && !i.Description.Contains("Wi-Fi Direct", StringComparison.OrdinalIgnoreCase))
                || virtualPatterns.Any(p => i.Name.Contains(p, StringComparison.OrdinalIgnoreCase) || i.Description.Contains(p, StringComparison.OrdinalIgnoreCase));
            foreach (var raw in i.Addresses)
            {
                var a = raw.IsIPv4MappedToIPv6 ? raw.MapToIPv4() : raw;
                if (IPAddress.IsLoopback(a) || a.IsIPv6LinkLocal || IsIPv4LinkLocal(a) || isExcluded(a)) continue;
                if (virtualAdapter && !isPreferred(a)) continue;
                _usable.Add(a);
                if (i.HasIPv4Gateway && !isPreferred(a)) _upstream.Add(a);
            }
        }
        if (upstreamOverride is not null) _upstream.Add(upstreamOverride);
        Usable = _usable;
        Upstream = _upstream;
    }

    public IReadOnlySet<IPAddress> Usable { get; }
    public IReadOnlySet<IPAddress> Upstream { get; }

    /// <summary>False when the interface list could not be read; then only address rules apply.</summary>
    public bool Known => _usable.Count > 0;

    public bool IsUsable(IPAddress a) => !Known || _usable.Contains(a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : a);
    public bool IsUpstream(IPAddress a) => _upstream.Contains(a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : a);

    internal static bool IsIPv4LinkLocal(IPAddress a) =>
        a.AddressFamily == AddressFamily.InterNetwork && a.GetAddressBytes() is [169, 254, ..];

    /// <summary>The machine's interfaces now.</summary>
    public static List<LocalInterfaceInfo> Snapshot()
    {
        var list = new List<LocalInterfaceInfo>();
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                var props = ni.GetIPProperties();
                list.Add(new LocalInterfaceInfo(ni.Name, ni.Description, ni.NetworkInterfaceType, ni.OperationalStatus,
                    props.UnicastAddresses.Select(u => u.Address).ToList(),
                    props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any))));
            }
        }
        catch (NetworkInformationException) { }
        return list;
    }

    // SIPSorcery enumerates the local addresses once per process (NetServices._localIPAddresses, never refreshed)
    // and caches "local address for remote" for 300 s. The laptop changes networks during a game (it joins the
    // provider phone's hotspot), so both caches are cleared whenever the interfaces change. If a library update
    // renames the fields this does nothing (new interfaces would then only appear after a restart).
    private static readonly Type? NetServices = typeof(SIPSorcery.Net.RTCPeerConnection).Assembly.GetType("SIPSorcery.Sys.NetServices");

    public static bool ResetLibraryAddressCache()
    {
        try
        {
            var f = NetServices?.GetField("_localIPAddresses", BindingFlags.NonPublic | BindingFlags.Static);
            if (f is null) return false;
            f.SetValue(null, null);
            if (NetServices!.GetField("m_localAddressTable", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) is System.Collections.IDictionary table)
                table.Clear();
            return true;
        }
        catch { return false; }
    }
}
