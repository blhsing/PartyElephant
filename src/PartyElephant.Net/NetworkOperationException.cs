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
    public const string AdapterNotFound = "net.err.adapterNotFound";
    public const string AdapterExcluded = "net.err.adapterExcluded";
}
