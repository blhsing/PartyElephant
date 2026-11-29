namespace PartyElephant.Net;

/// <summary>A network operation failed. <see cref="ProblemKey"/> is the i18n key also shown in
/// <c>NetworkStatus.Problem</c>; the message carries technical detail for logs.</summary>
public sealed class NetworkOperationException(string problemKey, string detail) : Exception($"{problemKey}: {detail}")
{
    public string ProblemKey { get; } = problemKey;
}

/// <summary>i18n keys used in <c>NetworkStatus.Problem</c> and thrown errors (see docs/NETWORK.md).</summary>
public static class NetProblems
{
    public const string NoUpstream = "net.problem.noUpstream";
    public const string UpstreamLost = "net.problem.upstreamLost";
    public const string TetheringUnavailable = "net.problem.tetheringUnavailable";
    public const string HotspotFailed = "net.problem.hotspotFailed";
    public const string Offline = "net.problem.offline";
    public const string UpstreamCaptive = "net.problem.upstreamCaptive";
    public const string PhoneWifiFailed = "net.problem.phoneWifiFailed";
    public const string NoWifiAdapter = "net.problem.noWifiAdapter";
    /// <summary>Setup ran, but the probe entries are gone from hosts.ics (Windows ICS regenerates that file);
    /// run the setup again.</summary>
    public const string ProbeEntriesLost = "net.problem.probeEntriesLost";
    /// <summary>Setup is from an older version (e.g. WebRTC firewall rule without the upstream link): run it again.</summary>
    public const string SetupOutdated = "net.problem.setupOutdated";

    // PLAN §6 alternative A (laptop's own connection / nearby Wi-Fi)
    /// <summary>Joining the chosen Wi-Fi network failed; the previous network was restored.</summary>
    public const string WifiJoinFailed = "net.problem.wifiJoinFailed";
    /// <summary>Hotspot could not start, the upstream Wi-Fi is on a 5 GHz radar (DFS) channel: suggest a 2.4 GHz network.</summary>
    public const string DfsChannel = "net.problem.dfsChannel";
    /// <summary>Notice: upstream Wi-Fi is 5 GHz, so the hotspot is 5 GHz too; phones without 5 GHz cannot join.</summary>
    public const string Upstream5GHz = "net.problem.upstream5GHz";
    /// <summary>Notice: upstream Wi-Fi is 6 GHz; most phones cannot join a 6 GHz hotspot.</summary>
    public const string Upstream6GHz = "net.problem.upstream6GHz";
    /// <summary>Notice (60 s): the hotspot restarted (channel change after the upstream moved); phones reconnect by themselves.</summary>
    public const string HotspotRestarted = "net.problem.hotspotRestarted";
    public const string WifiEnterprise = "net.err.wifiEnterprise";
    public const string WifiPasswordRequired = "net.err.passwordRequired";
    public const string AdapterNotFound = "net.err.adapterNotFound";
    public const string AdapterExcluded = "net.err.adapterExcluded";
}
