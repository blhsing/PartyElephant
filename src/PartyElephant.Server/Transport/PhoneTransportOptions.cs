namespace PartyElephant.Server.Transport;

/// <summary>Configuration section "Transport" (appsettings.json or environment, e.g. Transport__Room=ABC234).</summary>
public sealed class PhoneTransportOptions
{
    public const string Section = "Transport";

    /// <summary>Base URL of the Azure app (https or wss, or http/ws for a local PartyElephant.Cloud).</summary>
    public string CloudUrl { get; set; } = "https://test-officialwebsite.azurewebsites.net/PartyElephant";

    /// <summary>Room code to host. Usually set at runtime with <see cref="CloudHostLink.SetRoom"/> from the
    /// session settings; null = do not connect to Azure until a room is set.</summary>
    public string? Room { get; set; }

    /// <summary>Global host key the Azure app may require (its app setting PE_HOST_KEY). Also read from the
    /// environment variable PE_HOST_KEY.</summary>
    public string? HostKey { get; set; }

    /// <summary>Per-laptop secret that lets this laptop take its room back after a dropped connection while the
    /// old socket still looks alive on Azure. Generated once and kept in
    /// %LOCALAPPDATA%\PartyElephant\transport.json when not set here.</summary>
    public string? RoomSecret { get; set; }

    /// <summary>Connect to Azure and accept relayed phones.</summary>
    public bool EnableCloud { get; set; } = true;

    /// <summary>Answer WebRTC offers (direct data channels).</summary>
    public bool EnableWebRtc { get; set; } = true;

    /// <summary>STUN/TURN URLs used by the laptop's WebRTC stack (phones get theirs from Azure).</summary>
    public string[] IceServers { get; set; } = ["stun:stun.l.google.com:19302"];

    /// <summary>Host candidates in this subnet (the Windows Mobile Hotspot) get the highest ICE priority.</summary>
    public string PreferredSubnet { get; set; } = "192.168.137.0/24";

    /// <summary>Never offered or tried as ICE candidates. 198.18.0.0/15 (benchmark range) is where VPN/remote-access
    /// TUN adapters live, e.g. this laptop's DeskFerry adapter at 198.18.0.1; UDP sent there vanishes into the tunnel.</summary>
    public string[] ExcludedSubnets { get; set; } = ["198.18.0.0/15"];

    /// <summary>Adapters whose name or description contains one of these are never offered (VPN, Hyper-V, WSL …).
    /// Null = <see cref="CandidatePolicy.DefaultVirtualPatterns"/>. All other interfaces that are up are offered,
    /// including the upstream link to the provider phone's hotspot or USB/Bluetooth tether.</summary>
    public string[]? ExcludedInterfacePatterns { get; set; }

    /// <summary>UDP ports used for WebRTC (one per phone). The firewall must allow inbound UDP on them.</summary>
    public int UdpPortMin { get; set; } = 47810;
    public int UdpPortMax { get; set; } = 47909;

    public int MaxWebRtcSessions { get; set; } = 80;
    public int MaxMessageBytes { get; set; } = 128 * 1024;

    /// <summary>Pass SIPSorcery's own logs to the app's logger factory (noisy; for debugging).</summary>
    public bool LibraryLogging { get; set; }
}
