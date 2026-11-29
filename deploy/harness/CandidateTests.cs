using System.Net;
using System.Net.NetworkInformation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using PartyElephant.Server.Transport;
using SIPSorcery.Net;

/// <summary>`candidates` mode: the laptop's host-candidate policy with a fake interface list (the provider-phone
/// cases this laptop cannot reproduce), then the real interfaces of this machine and a real SIPSorcery answer.</summary>
static class CandidateTests
{
    static int _fail;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "PASS " : "FAIL ") + what); if (!ok) _fail++; }

    static LocalInterfaceInfo If(string name, string desc, NetworkInterfaceType type, string addr, bool gw, OperationalStatus st = OperationalStatus.Up) =>
        new(name, desc, type, st, [IPAddress.Parse(addr)], gw);

    public static async Task<int> RunAsync()
    {
        var opt = new PhoneTransportOptions();
        var t = new WebRtcPhoneTransport(new SinkAccessor(new ServiceCollection().BuildServiceProvider()), opt, NullLogger<WebRtcPhoneTransport>.Instance);

        // ---- 1. policy over a fake interface list
        var fake = new List<LocalInterfaceInfo>
        {
            If("Local Area Connection* 10", "Microsoft Wi-Fi Direct Virtual Adapter #2", NetworkInterfaceType.Wireless80211, "192.168.137.1", false), // game hotspot
            If("Wi-Fi", "MediaTek Wi-Fi 7 MT7925 Wireless LAN Card", NetworkInterfaceType.Wireless80211, "192.168.43.7", true),            // Android hotspot client
            If("Ethernet 3", "Remote NDIS based Internet Sharing Device", NetworkInterfaceType.Ethernet, "192.168.42.129", true),          // Android USB tether
            If("Ethernet 4", "Apple Mobile Device Ethernet", NetworkInterfaceType.Ethernet, "172.20.10.3", true),                       // iPhone USB tether
            If("Bluetooth Network Connection", "Bluetooth Device (Personal Area Network)", NetworkInterfaceType.Ethernet, "192.168.44.2", true),
            If("vEthernet (WSL)", "Hyper-V Virtual Ethernet Adapter", NetworkInterfaceType.Ethernet, "172.28.16.1", false),
            If("wg0", "WireGuard Tunnel", NetworkInterfaceType.Unknown, "10.6.0.2", false),
            If("DeskFerry", "tun2socks Tunnel", (NetworkInterfaceType)53, "198.18.0.1", false),
            If("Loopback Pseudo-Interface 1", "Software Loopback Interface 1", NetworkInterfaceType.Loopback, "127.0.0.1", false),
            If("Wi-Fi 4", "MediaTek Wi-Fi 7 MT7925 Wireless LAN Card #4", NetworkInterfaceType.Wireless80211, "169.254.241.228", false, OperationalStatus.Down),
        };
        bool Excluded(IPAddress a) => a.GetAddressBytes() is [198, 18 or 19, ..];
        bool Hotspot(IPAddress a) => a.GetAddressBytes() is [192, 168, 137, _];
        var policy = new CandidatePolicy(fake, CandidatePolicy.DefaultVirtualPatterns, Excluded, Hotspot);
        var expectUsable = new[] { "192.168.137.1", "192.168.43.7", "192.168.42.129", "172.20.10.3", "192.168.44.2" };
        Check(policy.Usable.Select(a => a.ToString()).Order().SequenceEqual(expectUsable.Order()),
            "fake interfaces: usable = hotspot + Android Wi-Fi/USB, iPhone USB, Bluetooth: " + string.Join(", ", policy.Usable));
        Check(!policy.IsUpstream(IPAddress.Parse("192.168.137.1")) && policy.IsUpstream(IPAddress.Parse("192.168.43.7")) && policy.IsUpstream(IPAddress.Parse("172.20.10.3")),
            "fake interfaces: upstream = interfaces with a gateway, never the game hotspot");
        // The hotspot adapter reported as a virtual type must still be kept.
        var p2 = new CandidatePolicy([If("Local Area Connection* 10", "Microsoft Wi-Fi Direct Virtual Adapter #2", (NetworkInterfaceType)53, "192.168.137.1", false),
                                      If("Wi-Fi", "Intel Wi-Fi", NetworkInterfaceType.Wireless80211, "172.20.10.2", true)],
            CandidatePolicy.DefaultVirtualPatterns, Excluded, Hotspot);
        Check(p2.IsUsable(IPAddress.Parse("192.168.137.1")) && p2.IsUsable(IPAddress.Parse("172.20.10.2")),
            "hotspot on a PropVirtual 'Wi-Fi Direct Virtual Adapter' kept; iPhone Wi-Fi hotspot client 172.20.10.2 kept");

        // Candidate lines as SIPSorcery writes them → kept/dropped and priority order.
        string Line(string ip) => $"candidate:1 1 udp 2113937663 {ip} 47810 typ host generation 0";
        long Prio(string? l) => l is null ? -1 : long.Parse(l.Split(' ')[3]);
        var hot = t.AdjustCandidate(Line("192.168.137.1"), policy);
        var up = t.AdjustCandidate(Line("192.168.43.7"), policy);
        var usb = t.AdjustCandidate(Line("192.168.42.129"), policy);
        var wsl = t.AdjustCandidate(Line("172.28.16.1"), policy);
        var desk = t.AdjustCandidate(Line("198.18.0.1"), policy);
        var wg = t.AdjustCandidate(Line("10.6.0.2"), policy);
        var lo = t.AdjustCandidate(Line("127.0.0.1"), policy);
        var srflx = t.AdjustCandidate("candidate:2 1 udp 1677730047 223.143.247.148 28940 typ srflx raddr 0.0.0.0 rport 0 generation 0", policy);
        Check(hot is not null && up is not null && usb is not null, "candidates kept: hotspot, phone hotspot, USB tether");
        Check(wsl is null && desk is null && wg is null && lo is null, "candidates dropped: Hyper-V/WSL, DeskFerry, WireGuard, loopback");
        Check(Prio(hot) > Prio(up) && Prio(up) == Prio(usb) && Prio(up) > Prio(t.AdjustCandidate(Line("192.168.44.2"), new CandidatePolicy(
                [If("x", "LAN", NetworkInterfaceType.Ethernet, "192.168.44.2", false)], CandidatePolicy.DefaultVirtualPatterns, Excluded, Hotspot))),
            $"priority: game hotspot {Prio(hot)} > upstream {Prio(up)} > other LAN");
        Check(srflx is not null, "server-reflexive (STUN) candidate kept");

        // Remote (phone) candidates: an mDNS name is kept (SIPSorcery resolves it, or learns the phone peer-reflexive).
        Check(!t.IsUnusableRemote("candidate:3 1 udp 2113937663 4f2a1c9e-7b1d-4c55-9c1e-0123456789ab.local 54321 typ host generation 0")
              && t.IsUnusableRemote("candidate:3 1 udp 2113937663 198.18.0.1 54321 typ host generation 0"),
            "remote: mDNS candidate kept, tunnel address dropped");

        // ---- 2. this machine
        var real = t.CurrentPolicy();
        Console.WriteLine("this machine: usable " + string.Join(", ", real.Usable) + "; upstream " + string.Join(", ", real.Upstream));
        Check(!real.Usable.Any(a => a.ToString().StartsWith("198.18.")) && !real.Usable.Any(IPAddress.IsLoopback), "this machine: DeskFerry and loopback not offered");

        // A real SIPSorcery answer (offer from a second local peer) after the cache reset.
        var phone = new RTCPeerConnection(new RTCConfiguration { X_ICEIncludeAllInterfaceAddresses = true });
        await phone.createDataChannel("msg", new RTCDataChannelInit());
        var offer = phone.createOffer(null);
        await phone.setLocalDescription(offer);
        var lap = new RTCPeerConnection(new RTCConfiguration { X_ICEIncludeAllInterfaceAddresses = true });
        lap.setRemoteDescription(new RTCSessionDescriptionInit { type = RTCSdpType.offer, sdp = offer.sdp });
        var ans = lap.createAnswer(null);
        var lines = ans.sdp.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.StartsWith("a=candidate:")).ToList();
        foreach (var l in lines) Console.WriteLine($"  raw {l}\n   -> {t.AdjustCandidate(l) ?? "(dropped)"}");
        var kept = lines.Select(l => t.AdjustCandidate(l)).Where(l => l is not null).ToList();
        Check(kept.Count > 0 && kept.All(l => !l!.Contains("198.18.")), $"real answer: {kept.Count} host candidates offered, none on DeskFerry");
        phone.close(); lap.close();

        Console.WriteLine(_fail == 0 ? "ALL PASS" : $"{_fail} FAILED");
        return _fail == 0 ? 0 : 1;
    }
}
