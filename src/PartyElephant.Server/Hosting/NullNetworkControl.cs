using PartyElephant.Net.Contracts;

namespace PartyElephant.Server.Hosting;

/// <summary>Used with --no-network or when no network module registered an INetworkControl. Does nothing.</summary>
public sealed class NullNetworkControl : INetworkControl
{
    public NetworkStatus Status { get; } = new(
        HotspotOn: false, Ssid: null, Password: null, HotspotAddress: "127.0.0.1", ClientCount: 0,
        InternetOk: false, Upstream: UpstreamKind.None, UpstreamName: null, ProviderPlayerId: null,
        SetupDone: false, Problem: "net.disabled");

    public event Action<NetworkStatus>? StatusChanged { add { } remove { } }

    public Task StartHotspotAsync(HotspotConfig config, CancellationToken ct = default) => Task.CompletedTask;
    public Task StopHotspotAsync(CancellationToken ct = default) => Task.CompletedTask;
    public Task UsePhoneUplinkAsync(int providerPlayerId, string ssid, string password, CancellationToken ct = default) => Task.CompletedTask;
    public Task UseAdapterUplinkAsync(string adapterName, int? providerPlayerId, CancellationToken ct = default) => Task.CompletedTask;
    public Task<bool> RunElevatedSetupAsync(CancellationToken ct = default) => Task.FromResult(false);
    public string? MacForIp(string ip) => null;
}
