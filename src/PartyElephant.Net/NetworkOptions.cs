namespace PartyElephant.Net;

/// <summary>Settings for <see cref="NetworkControl"/>. Defaults suit the shipped game.</summary>
public sealed class NetworkOptions
{
    /// <summary>Address Windows ICS gives the hotspot side (registry SharedAccess\Parameters\ScopeAddress).</summary>
    public string HotspotAddress { get; set; } = "192.168.137.1";

    /// <summary>Wi-Fi adapter (Windows interface alias, e.g. "Wi-Fi") that runs the hotspot and, for phone
    /// uplinks, also joins the phone's hotspot as a client. Null = the first WLAN interface.</summary>
    public string? WifiAdapterName { get; set; }

    /// <summary>Adapters never used as upstream and never touched (substring match on name or description,
    /// case-insensitive). DeskFerry is the user's remote-access tunnel.</summary>
    public List<string> ExcludedAdapterPatterns { get; set; } = ["DeskFerry", "tun2socks"];

    /// <summary>Status poll period (hotspot state, client count, unexpected hotspot stop).</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>Internet reachability check period.</summary>
    public TimeSpan InternetCheckInterval { get; set; } = TimeSpan.FromSeconds(20);

    /// <summary>How long to wait for the Wi-Fi client to join a phone hotspot.</summary>
    public TimeSpan WifiConnectTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Restart the hotspot automatically when it stops on its own (e.g. channel change after the Wi-Fi
    /// client moved to another network, or Windows' idle timeout).</summary>
    public bool AutoRestartHotspot { get; set; } = true;

    /// <summary>Put the user's own Mobile Hotspot name/password/band back when the game stops the hotspot or
    /// is disposed, so the game does not permanently rename the user's hotspot.</summary>
    public bool RestoreUserHotspotConfig { get; set; } = true;

    /// <summary>Turn off Windows' "turn off hotspot when no devices are connected" while the game hotspot runs
    /// (restored afterwards).</summary>
    public bool DisableIdleTimeout { get; set; } = true;

    /// <summary>UDP port range the WebRTC transport binds to; opened inbound for the hotspot subnet by setup.</summary>
    public int WebRtcUdpPortFirst { get; set; } = 47810;
    public int WebRtcUdpPortLast { get; set; } = 47909;   // matches Transport/PhoneTransportOptions.UdpPortMax

    /// <summary>TCP port of the captive portal.</summary>
    public int PortalPort { get; set; } = 80;

    /// <summary>When &gt; 0, the elevated setup raises Windows' Mobile Hotspot peer limit (icssvc WifiMaxPeers,
    /// default 8) to this value, recording the old value so uninstall restores it. 0 = leave it alone.</summary>
    public int SetupMaxClients { get; set; }

    /// <summary>Command used for the elevated setup. Null = this process' executable (PartyElephant.Server.exe)
    /// with <c>--pe-net-setup install</c>. When the process is <c>dotnet.exe</c>, the entry assembly is
    /// passed as first argument automatically.</summary>
    public string? SetupExecutable { get; set; }

    /// <summary>Program the setup's firewall rules are scoped to. Null = this process' executable (the elevated
    /// child is the same exe); "any" = not scoped to a program.</summary>
    public string? SetupFirewallProgram { get; set; }

    /// <summary>Folder for the setup record (must be readable by the non-elevated game).</summary>
    public string SetupStateDirectory { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "PartyElephant");
}
