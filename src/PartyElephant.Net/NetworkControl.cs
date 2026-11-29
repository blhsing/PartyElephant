using System.Net;
using System.Net.NetworkInformation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PartyElephant.Net.Contracts;
using PartyElephant.Net.Hotspot;
using PartyElephant.Net.Setup;
using PartyElephant.Net.Upstream;
using Windows.Networking.Connectivity;
using Windows.Networking.NetworkOperators;

namespace PartyElephant.Net;

/// <summary>
/// Windows implementation of <see cref="INetworkControl"/>: Mobile Hotspot (WinRT tethering API), upstream
/// selection (phone hotspot joined by the same Wi-Fi adapter, or any adapter), internet reachability and the
/// one-time elevated setup. Operations are serialized; a background loop keeps <see cref="Status"/> current and
/// restarts the hotspot if it stops on its own (e.g. a channel change after the Wi-Fi client moved).
/// </summary>
public sealed class NetworkControl : INetworkControl, IAsyncDisposable
{
    private readonly NetworkOptions _o;
    private readonly ILogger _log;
    private readonly AdapterCatalog _catalog;
    private readonly InternetProbe _probe;
    private readonly HotspotController _hotspot;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _loop;
    private readonly Lock _sync = new();

    // desired state
    private bool _desiredOn;
    private HotspotConfig? _config;
    private Guid? _upstreamNic;              // null = automatic (Windows' internet profile)
    private UpstreamKind _upstreamKind;
    private string? _upstreamName;
    private int? _providerId;
    private InternetSource _source;
    private OwnWifi? _ownWifi;               // our temporary WLAN profile in use (phone hotspot or joined network)
    private string? _upstreamBand;
    private int? _upstreamChannel;
    private DateTime _restartedUntilUtc;
    private string? _userWifiProfile;        // the user's Wi-Fi profile before we joined a phone
    private bool _userWifiRecorded;

    // user's hotspot settings captured before we first changed them
    private (string Ssid, string Pass, TetheringWiFiBand Band)? _userAp;
    private bool _userHotspotWasOn;
    private bool? _idleTimeoutWasEnabled;

    // observed state
    private bool _hotspotOn;
    private int _clients;
    private bool _internetOk;
    private bool _internetChecked;
    private bool _upstreamCaptive;
    private string? _opProblem;
    private string? _hotspotProblem;
    private string? _upstreamProblem;
    private bool _setupDone;
    private int _restartFailures;
    private DateTime _nextRestartUtc;
    private DateTime _nextInternetCheckUtc;
    private NetworkStatus _status;

    public NetworkControl(NetworkOptions? options = null, ILoggerFactory? loggers = null)
    {
        _o = options ?? new NetworkOptions();
        loggers ??= NullLoggerFactory.Instance;
        _log = loggers.CreateLogger<NetworkControl>();
        _catalog = new AdapterCatalog(_o);
        _probe = new InternetProbe(_log, _o.HotspotAddress);
        _hotspot = new HotspotController(_log);
        if (UserHotspotBackup.Load() is { } pending)
        {
            // A previous run was killed before it could put the user's hotspot back: keep that original, not
            // whatever the hotspot is configured as now (the game's settings); restored on stop / dispose.
            _userAp = (pending.Ssid, pending.Passphrase, pending.Band);
            _userHotspotWasOn = pending.WasOn;
            _idleTimeoutWasEnabled = pending.IdleTimeoutWasEnabled;
            _log.LogWarning("Found the user's hotspot settings from an interrupted run (SSID {Ssid}); will restore them", pending.Ssid);
        }
        RefreshSetupState();
        _status = Compose();
        NetworkInformation.NetworkStatusChanged += OnNetworkStatusChanged;
        _loop = Task.Run(() => LoopAsync(_stop.Token));
    }

    public NetworkOptions Options => _o;
    public NetworkStatus Status { get { lock (_sync) return _status; } }
    public event Action<NetworkStatus>? StatusChanged;

    // ================================================================ hotspot

    public async Task StartHotspotAsync(HotspotConfig config, CancellationToken ct = default)
    {
        if (HotspotConfigValidator.Validate(config) is { } err) throw new ArgumentException(err);
        await _gate.WaitAsync(ct);
        try
        {
            _config = config;
            _desiredOn = true;
            _opProblem = null;
            _restartFailures = 0;
            await ApplyHotspotAsync(forceRestart: false, ct);
        }
        finally { _gate.Release(); Publish(); }
    }

    /// <summary>Applies new SSID/password by restarting the hotspot (every phone must rejoin).</summary>
    public async Task RestartHotspotAsync(HotspotConfig? config = null, CancellationToken ct = default)
    {
        config ??= _config ?? throw new InvalidOperationException("Hotspot was never started");
        if (HotspotConfigValidator.Validate(config) is { } err) throw new ArgumentException(err);
        await _gate.WaitAsync(ct);
        try
        {
            _config = config;
            _desiredOn = true;
            _opProblem = null;
            await ApplyHotspotAsync(forceRestart: true, ct);
        }
        finally { _gate.Release(); Publish(); }
    }

    public async Task StopHotspotAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            _desiredOn = false;
            _hotspotProblem = null;
            if (_hotspot.IsBound) await _hotspot.StopAsync();
            _hotspotOn = false;
            _clients = 0;
            await RestoreUserHotspotAsync();
        }
        finally { _gate.Release(); Publish(); }
    }

    /// <summary>(Re)binds the hotspot to the current upstream and starts it with the game config.</summary>
    private async Task ApplyHotspotAsync(bool forceRestart, CancellationToken ct)
    {
        if (_config is null) return;
        var resolved = ResolveSource();
        if (resolved is null)
        {
            _hotspotProblem = _upstreamProblem ?? NetProblems.NoUpstream;
            _hotspotOn = false;
            return;
        }
        var (source, nic) = resolved.Value;

        var cap = HotspotController.CapabilityFor(source);
        if (cap != TetheringCapability.Enabled)
        {
            _log.LogWarning("Tethering capability for {Adapter}: {Capability}", nic.Name, cap);
            _hotspotProblem = NetProblems.TetheringUnavailable;
            return;
        }

        var sameSource = _hotspot.Source?.NetworkAdapter?.NetworkAdapterId == source.NetworkAdapter?.NetworkAdapterId &&
                         _hotspot.Source?.ProfileName == source.ProfileName;
        var before = _hotspot.IsBound ? _hotspot.Snapshot() : null;
        if (!forceRestart && sameSource && before is { State: TetheringOperationalState.On } &&
            before.Ssid == _config.Ssid && before.Passphrase == _config.Password)
        {
            _hotspotOn = true;
            _hotspotProblem = null;
            return;
        }

        if (_hotspot.IsBound && before is { State: not TetheringOperationalState.Off }) await _hotspot.StopAsync();
        _hotspot.Bind(source);
        var snap = _hotspot.Snapshot();
        if (_userAp is null && snap is not null)
        {
            // Saved to disk before anything is changed, so a killed process can still restore it next time.
            _userAp = (snap.Ssid ?? "", snap.Passphrase ?? "", snap.Band);
            _userHotspotWasOn = snap.State == TetheringOperationalState.On;
            _idleTimeoutWasEnabled = HotspotController.IsIdleTimeoutEnabled();
            new UserHotspotBackup(_userAp.Value.Ssid, _userAp.Value.Pass, snap.Band, _userHotspotWasOn, _idleTimeoutWasEnabled).Save();
            _log.LogInformation("Recorded the user's hotspot settings (SSID {Ssid}, was on: {On})", snap.Ssid, _userHotspotWasOn);
        }
        if (snap is { State: not TetheringOperationalState.Off }) await _hotspot.StopAsync();

        if (_o.DisableIdleTimeout && _idleTimeoutWasEnabled == true)
        {
            try { await HotspotController.SetIdleTimeoutAsync(false); }
            catch (Exception ex) { _log.LogWarning(ex, "Could not disable the hotspot idle timeout"); }
        }

        await _hotspot.ConfigureAsync(_config.Ssid, _config.Password);
        string? error = null;
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            error = await _hotspot.StartAsync();
            if (error is null) break;
            await Task.Delay(TimeSpan.FromSeconds(2 * attempt), ct);
        }
        if (error is not null)
        {
            _hotspotOn = false;
            // The hotspot shares the upstream Wi-Fi's channel; on 5 GHz radar (DFS) channels Windows usually refuses.
            RefreshUpstreamRadio();
            _hotspotProblem = _upstreamBand == WlanBands.Band5 && (_upstreamChannel is null || WlanBands.IsDfs(_upstreamBand, _upstreamChannel))
                ? NetProblems.DfsChannel : NetProblems.HotspotFailed;
            throw new NetworkOperationException(_hotspotProblem, error);
        }
        _hotspotOn = true;
        _hotspotProblem = null;
        _clients = _hotspot.Snapshot()?.ClientCount ?? 0;
        _log.LogInformation("Hotspot {Ssid} on, sharing {Adapter} ({Profile})", _config.Ssid, nic.Name, source.ProfileName);
    }

    private async Task RestoreUserHotspotAsync()
    {
        var ok = true;
        if (_o.RestoreUserHotspotConfig && _userAp is { } ap)
        {
            try
            {
                if (!_hotspot.IsBound && ResolveSource() is var (source, _)) _hotspot.Bind(source);
                if (_hotspot.IsBound)
                {
                    if (!_userHotspotWasOn) await _hotspot.StopAsync();
                    if (ap.Ssid.Length > 0 && ap.Pass.Length >= 8) await _hotspot.ConfigureAsync(ap.Ssid, ap.Pass, ap.Band);
                    if (_userHotspotWasOn) await _hotspot.StartAsync();
                    _log.LogInformation("Restored the user's hotspot settings (SSID {Ssid})", ap.Ssid);
                    _userAp = null;
                }
                else ok = false;
            }
            catch (Exception ex) { ok = false; _log.LogWarning(ex, "Could not restore the user's hotspot settings"); }
        }
        if (_idleTimeoutWasEnabled == true)
        {
            try { await HotspotController.SetIdleTimeoutAsync(true); }
            catch (Exception ex) { ok = false; _log.LogWarning(ex, "Could not re-enable the hotspot idle timeout"); }
        }
        _idleTimeoutWasEnabled = null;
        if (ok) UserHotspotBackup.Delete(); // else kept for the next start / `--pe-net-setup restore-hotspot`
    }

    /// <summary>The sharing source: the chosen adapter's connection profile, or Windows' internet profile.</summary>
    private (ConnectionProfile, NetworkInterface)? ResolveSource()
    {
        _upstreamProblem = null;
        if (_upstreamNic is { } id)
        {
            var nic = _catalog.FindNic(id);
            var profile = nic is null ? null : _catalog.ProfileFor(nic);
            if (nic is null || profile is null) { _upstreamProblem = NetProblems.UpstreamLost; return null; }
            return (profile, nic);
        }
        // Automatic = alternative A, the laptop's own connection (Wi-Fi or Ethernet). A tethered phone is only used
        // when the host picks it, so prefer non-phone adapters.
        if (_catalog.DefaultInternet(preferNonPhone: true) is { } d)
        {
            _upstreamKind = AdapterCatalog.Classify(d.Nic);
            _upstreamName = d.Profile.ProfileName is { Length: > 0 } pn && _upstreamKind == UpstreamKind.VenueWifi ? pn : d.Nic.Name;
            _source = _upstreamKind is UpstreamKind.PhoneUsb or UpstreamKind.PhoneBluetooth ? InternetSource.Phone : InternetSource.Laptop;
            return d;
        }
        _upstreamKind = UpstreamKind.None;
        _upstreamName = null;
        _source = InternetSource.None;
        _upstreamProblem = NetProblems.NoUpstream;
        return null;
    }

    // ================================================================ upstream

    /// <summary>Our temporary WLAN profile currently in use (phone hotspot or a network joined from the game).</summary>
    private sealed record OwnWifi(string Profile, string Ssid, string? Password, WlanAuth Auth, bool IsPhone);

    /// <summary>Everything needed to put the upstream back after a failed switch.</summary>
    private sealed record UpstreamSnapshot(Guid? Nic, UpstreamKind Kind, string? Name, int? Provider, InternetSource Source,
        OwnWifi? Own, string? WifiProfileBefore);

    /// <summary>Adapters the host can choose as upstream (network menu).</summary>
    public IReadOnlyList<UpstreamCandidate> ListUpstreamCandidates() => _catalog.Candidates();

    // ---------------------------------------------------------------- B: phone hotspot

    public async Task UsePhoneUplinkAsync(int providerPlayerId, string ssid, string password, CancellationToken ct = default)
    {
        if (HotspotConfigValidator.ValidateSsid(ssid) is { } e1) throw new ArgumentException(e1);
        if (HotspotConfigValidator.ValidatePassphrase(password, allowHexKey: true) is { } e2) throw new ArgumentException(e2);

        await _gate.WaitAsync(ct);
        try
        {
            _opProblem = null;
            var (iface, nic) = WifiInterface();
            using var wlan = new WlanClient();
            var snap = Capture(wlan, iface);
            await StopHotspotForSwitchAsync();

            var own = await ConnectOwnAsync(wlan, iface, ssid, password, [WlanAuth.Wpa2Psk, WlanAuth.Wpa3Sae], isPhone: true, ct);
            if (own is null)
                await RollbackAndThrowAsync(wlan, iface, snap, ssid, NetProblems.PhoneWifiFailed, $"Could not join {ssid}", ct);

            SetUpstream(AdapterCatalog.NicGuid(nic), UpstreamKind.PhoneWifi, ssid, providerPlayerId, InternetSource.Phone, own);
            await FinishSwitchAsync(wlan, iface, nic, snap, ssid, ct);
        }
        finally { _gate.Release(); Publish(); }
    }

    // ---------------------------------------------------------------- A: laptop's own connection

    public async Task UseLaptopConnectionAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            _opProblem = null;
            WlanClient? wlan = null;
            Guid iface = Guid.Empty;
            try { (iface, _) = WifiInterface(); wlan = new WlanClient(); }
            catch (NetworkOperationException) { _opProblem = null; /* no Wi-Fi adapter: Ethernet only */ }
            using var _w = wlan;
            var snap = wlan is null ? Capture(null, iface) : Capture(wlan, iface);

            // Leave a phone's hotspot first: back to the network the laptop was on before.
            if (_ownWifi is { IsPhone: true } && wlan is not null)
            {
                await StopHotspotForSwitchAsync();
                if (!await LeaveOwnWifiAsync(wlan, iface, keepUnlessConnected: true, ct))
                    await RollbackAndThrowAsync(wlan, iface, snap, null, NetProblems.NoUpstream, "Previous network not reachable", ct);
            }

            SetUpstream(null, UpstreamKind.None, null, null, InternetSource.Laptop, _ownWifi);
            if (ResolveSource() is null)
            {
                if (wlan is not null) await RollbackAndThrowAsync(wlan, iface, snap, null, NetProblems.NoUpstream, "Laptop is offline", ct);
                throw new NetworkOperationException(NetProblems.NoUpstream, "Laptop is offline");
            }
            await CheckInternetAsync(ct);
            await ApplyOrRollbackAsync(wlan, iface, snap, forceRestart: false, ct);
            if (wlan is not null && snap.Own is { IsPhone: true } old) DeleteOwnIfUnused(wlan, iface, old.Profile);
        }
        finally { _gate.Release(); Publish(); }
    }

    /// <summary>Kept for callers of the first version; same as <see cref="UseLaptopConnectionAsync"/>.</summary>
    public Task UseAutomaticUplinkAsync(CancellationToken ct = default) => UseLaptopConnectionAsync(ct);

    public async Task<IReadOnlyList<WifiNetwork>> ScanWifiAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var (iface, _) = WifiInterface();
            using var wlan = new WlanClient();
            wlan.Scan(iface);
            await Task.Delay(TimeSpan.FromSeconds(4), ct);   // WlanScan completes within ~4 s per the API docs
            return BuildWifiList(wlan, iface);
        }
        finally { _gate.Release(); }
    }

    private IReadOnlyList<WifiNetwork> BuildWifiList(WlanClient wlan, Guid iface)
    {
        var avail = wlan.AvailableNetworks(iface);
        var bss = wlan.BssList(iface);
        var list = new List<WifiNetwork>();
        foreach (var g in avail.Where(a => a.Ssid.Length > 0).GroupBy(a => a.Ssid))
        {
            var best = bss.Where(b => b.Ssid == g.Key).OrderByDescending(b => b.LinkQuality).FirstOrDefault();
            var first = g.First();
            var (auth, joinable) = WlanBands.Auth(first.AuthAlgorithm, first.Secured);
            var connected = g.Any(a => (a.Flags & WlanNative.AvailableNetworkConnected) != 0);
            var saved = g.Any(a => a.ProfileName.Length > 0 && !a.ProfileName.StartsWith(WlanProfileXml.Prefix, StringComparison.Ordinal));
            if (g.Select(a => a.AuthAlgorithm).Distinct().Count() > 1 &&
                g.Any(a => a.AuthAlgorithm == 7) && g.Any(a => a.AuthAlgorithm == 9)) auth = "wpa2/wpa3";
            list.Add(new WifiNetwork(g.Key, g.Max(a => a.SignalPercent), best?.Band ?? WlanBands.Band24, best?.Channel,
                g.Any(a => a.Secured), auth, joinable, saved, connected,
                connected && _upstreamCaptive ? true : null));
        }
        return list.OrderByDescending(n => n.Connected).ThenByDescending(n => n.SignalPercent).ToList();
    }

    /// <summary>Alternative A with another nearby network. Uses the user's saved profile for that SSID if there is
    /// one (never modified); otherwise a temporary profile that is deleted when the game moves on or exits.</summary>
    public async Task JoinWifiAsync(string ssid, string? password, CancellationToken ct = default)
    {
        if (HotspotConfigValidator.ValidateSsid(ssid) is { } e1) throw new ArgumentException(e1);
        if (!string.IsNullOrEmpty(password) && HotspotConfigValidator.ValidatePassphrase(password, allowHexKey: true) is { } e2)
            throw new ArgumentException(e2);

        await _gate.WaitAsync(ct);
        try
        {
            _opProblem = null;
            var (iface, nic) = WifiInterface();
            using var wlan = new WlanClient();
            var plan = PlanJoin(wlan, iface, ssid, password);
            if (plan.Error is { } err) throw new ArgumentException(err);
            var snap = Capture(wlan, iface);
            await StopHotspotForSwitchAsync();

            OwnWifi? own = null;
            var ok = false;
            if (plan.SavedProfile is { } saved)
            {
                _log.LogInformation("Joining {Ssid} with the user's saved profile {Profile}", ssid, saved);
                try { wlan.ConnectProfile(iface, saved); ok = await WaitWifiConnectedAsync(wlan, iface, saved, ssid, _o.WifiConnectTimeout, ct); }
                catch (Exception ex) when (ex is not OperationCanceledException) { _log.LogWarning(ex, "WlanConnect failed"); }
            }
            if (!ok && (plan.SavedProfile is null || !string.IsNullOrEmpty(password)))
            {
                own = await ConnectOwnAsync(wlan, iface, ssid, password, plan.Auths, isPhone: false, ct);
                ok = own is not null;
            }
            if (!ok) await RollbackAndThrowAsync(wlan, iface, snap, ssid, NetProblems.WifiJoinFailed, $"Could not join {ssid}", ct);

            SetUpstream(AdapterCatalog.NicGuid(nic), UpstreamKind.VenueWifi, ssid, null, InternetSource.Laptop, own);
            await FinishSwitchAsync(wlan, iface, nic, snap, ssid, ct);
        }
        catch (NetworkOperationException ex) when (ex.ProblemKey is not (NetProblems.DfsChannel or NetProblems.WifiJoinFailed))
        {
            // One signal for the TV: any join failure is wifiJoinFailed (previous network restored), except DFS.
            _opProblem = NetProblems.WifiJoinFailed;
            throw new NetworkOperationException(NetProblems.WifiJoinFailed, ex.Message);
        }
        finally { _gate.Release(); Publish(); }
    }

    /// <summary>Dry run of <see cref="JoinWifiAsync"/> (no scan, no connection change).</summary>
    public WifiJoinPlan PlanWifiJoin(string ssid, string? password)
    {
        var (iface, _) = WifiInterface();
        using var wlan = new WlanClient();
        return PlanJoin(wlan, iface, ssid, password);
    }

    private WifiJoinPlan PlanJoin(WlanClient wlan, Guid iface, string ssid, string? password)
    {
        var seen = wlan.AvailableNetworks(iface).Where(a => a.Ssid == ssid).ToList();
        var saved = seen.Select(a => a.ProfileName)
            .FirstOrDefault(p => p.Length > 0 && !p.StartsWith(WlanProfileXml.Prefix, StringComparison.Ordinal));
        string? error = null;
        WlanAuth[] auths = [WlanAuth.Wpa2Psk, WlanAuth.Wpa3Sae];
        if (seen.FirstOrDefault() is { } a)
        {
            var (name, joinable) = WlanBands.Auth(a.AuthAlgorithm, a.Secured);
            if (!joinable && saved is null) error = NetProblems.WifiEnterprise;
            auths = name switch
            {
                "open" => [WlanAuth.Open],
                "owe" => [WlanAuth.Owe],
                "wpa3" => [WlanAuth.Wpa3Sae],
                _ => auths,
            };
            if (a.Secured && name != "owe" && saved is null && string.IsNullOrEmpty(password)) error ??= NetProblems.WifiPasswordRequired;
        }
        else if (saved is null && string.IsNullOrEmpty(password)) auths = [WlanAuth.Open];
        var profile = WlanProfileXml.ProfileName(ssid);
        var xml = saved is null ? WlanProfileXml.Redact(WlanProfileXml.Build(profile, ssid, password ?? "", auths[0]), password ?? "") : null;
        return new WifiJoinPlan(error, ssid, saved, saved is null ? profile : null, auths, xml, seen.Count > 0);
    }

    // ---------------------------------------------------------------- any adapter (USB/Bluetooth phone, Ethernet, Wi-Fi)

    public async Task UseAdapterUplinkAsync(string adapterName, int? providerPlayerId, CancellationToken ct = default)
    {
        var nic = _catalog.FindNic(adapterName) ?? throw new ArgumentException(NetProblems.AdapterNotFound);
        if (_catalog.IsExcluded(nic.Name, nic.Description)) throw new ArgumentException(NetProblems.AdapterExcluded);
        var kind = AdapterCatalog.Classify(nic);
        if (kind == UpstreamKind.VenueWifi && providerPlayerId is null)
        {
            await UseLaptopConnectionAsync(ct);   // the Wi-Fi adapter's own network = alternative A
            return;
        }

        await _gate.WaitAsync(ct);
        try
        {
            _opProblem = null;
            WlanClient? wlan = null;
            var iface = Guid.Empty;
            try { (iface, _) = WifiInterface(); wlan = new WlanClient(); }
            catch (NetworkOperationException) { _opProblem = null; }
            using var _w = wlan;
            var snap = Capture(wlan, iface);

            // Nothing changes until the new adapter is usable, so a failure here leaves the old upstream working.
            if (!await WaitForProfileAsync(nic, TimeSpan.FromSeconds(20), ct))
            {
                _opProblem = NetProblems.UpstreamLost;
                throw new NetworkOperationException(NetProblems.UpstreamLost, $"{nic.Name} has no connection");
            }
            if (providerPlayerId is not null && kind is UpstreamKind.Ethernet or UpstreamKind.Other) kind = UpstreamKind.PhoneUsb;
            var source = providerPlayerId is not null || kind is UpstreamKind.PhoneUsb or UpstreamKind.PhoneBluetooth
                ? InternetSource.Phone : InternetSource.Laptop;
            SetUpstream(AdapterCatalog.NicGuid(nic), kind, nic.Name, providerPlayerId, source, _ownWifi);
            await CheckInternetAsync(ct);
            await ApplyOrRollbackAsync(wlan, iface, snap, forceRestart: false, ct);

            // A phone hotspot is no longer the upstream: give the Wi-Fi back to the user's network (best effort; the
            // game hotspot may move channel and is restarted by the monitor).
            if (wlan is not null && _ownWifi is { IsPhone: true })
                await LeaveOwnWifiAsync(wlan, iface, keepUnlessConnected: false, ct);
        }
        finally { _gate.Release(); Publish(); }
    }

    // ---------------------------------------------------------------- dry run (phone)

    /// <summary>Dry run of <see cref="UsePhoneUplinkAsync"/>: validates and lists what would happen. Changes nothing.</summary>
    public PhoneUplinkPlan PlanPhoneUplink(string ssid, string password)
    {
        var err = HotspotConfigValidator.ValidateSsid(ssid) ?? HotspotConfigValidator.ValidatePassphrase(password, allowHexKey: true);
        string ifaceText;
        try { var (g, n) = WifiInterface(); ifaceText = $"{n.Name} {{{g}}} ({n.Description})"; }
        catch (Exception ex) { ifaceText = "none: " + ex.Message; }
        var name = WlanProfileXml.ProfileName(ssid ?? "");
        var xml = WlanProfileXml.Redact(WlanProfileXml.Build(name, ssid ?? "", password ?? "", WlanAuth.Wpa2Psk), password ?? "");
        var steps = new List<string>
        {
            "Record the current upstream and Wi-Fi profile (rollback point; the user's profile is also remembered for later)",
            "Stop the game hotspot (its sharing source is about to change)",
            $"WlanSetProfile '{name}' (manual connect, WPA2-Personal; retried as WPA3-SAE if WPA2 fails)",
            $"WlanConnect with '{name}', wait up to {_o.WifiConnectTimeout.TotalSeconds:0}s for SSID '{ssid}'",
            "Wait for the Wi-Fi connection profile + DHCP address, run the internet check through it",
            "Bind the hotspot to the new connection profile and restart it (channel may change; phones rejoin)",
            _ownWifi is { } old && old.Profile != name ? $"Then delete the previous temporary profile '{old.Profile}'" : "No previous temporary profile to delete",
            "On any failure (join, DHCP, hotspot start e.g. DFS channel): delete the new profile, reconnect the previous network, restore the previous upstream, restart the hotspot on it",
        };
        var netsh = new List<string>
        {
            $"netsh wlan add profile filename=\"{name}.xml\" interface=\"{ifaceText.Split(' ')[0]}\" user=all",
            $"netsh wlan connect name=\"{name}\" ssid=\"{ssid}\"",
            $"netsh wlan delete profile name=\"{name}\"   (when leaving the phone)",
        };
        return new PhoneUplinkPlan(err, ifaceText, name, xml, steps, netsh);
    }

    // ---------------------------------------------------------------- switching machinery

    private UpstreamSnapshot Capture(WlanClient? wlan, Guid iface)
    {
        string? before = null;
        if (wlan is not null)
        {
            var cur = wlan.CurrentConnection(iface);
            if (cur is { State: WlanNative.StateConnected }) before = cur.ProfileName;
            if (!_userWifiRecorded)
            {
                if (before is not null && !before.StartsWith(WlanProfileXml.Prefix, StringComparison.Ordinal)) _userWifiProfile = before;
                _userWifiRecorded = true;
                _log.LogInformation("User's Wi-Fi profile before the first switch: {Profile}", _userWifiProfile ?? "(none)");
            }
        }
        return new UpstreamSnapshot(_upstreamNic, _upstreamKind, _upstreamName, _providerId, _source, _ownWifi, before);
    }

    private void SetUpstream(Guid? nic, UpstreamKind kind, string? name, int? provider, InternetSource source, OwnWifi? own)
    {
        _upstreamNic = nic;
        _upstreamKind = kind;
        _upstreamName = name;
        _providerId = provider;
        _source = source;
        _ownWifi = own;
    }

    private async Task StopHotspotForSwitchAsync()
    {
        if (_hotspot.IsBound && _hotspotOn) { await _hotspot.StopAsync(); _hotspotOn = false; }
    }

    /// <summary>Creates/overwrites our temporary profile for <paramref name="ssid"/> and connects with it.</summary>
    private async Task<OwnWifi?> ConnectOwnAsync(WlanClient wlan, Guid iface, string ssid, string? password, WlanAuth[] auths,
        bool isPhone, CancellationToken ct)
    {
        var name = WlanProfileXml.ProfileName(ssid);
        foreach (var auth in auths)
        {
            wlan.SetProfile(iface, name, WlanProfileXml.Build(name, ssid, password ?? "", auth));
            _log.LogInformation("Joining {Ssid} ({Auth}) with temporary profile {Profile}", ssid, auth, name);
            try { wlan.ConnectProfile(iface, name); }
            catch (Exception ex) when (ex is not OperationCanceledException) { _log.LogWarning(ex, "WlanConnect failed"); continue; }
            if (await WaitWifiConnectedAsync(wlan, iface, name, ssid, _o.WifiConnectTimeout, ct))
                return new OwnWifi(name, ssid, password, auth, isPhone);
        }
        return null;
    }

    /// <summary>After a successful Wi-Fi join: DHCP, internet check, hotspot on the new source; rollback if the
    /// hotspot cannot start there (e.g. DFS channel); then drop the previous temporary profile.</summary>
    private async Task FinishSwitchAsync(WlanClient wlan, Guid iface, NetworkInterface nic, UpstreamSnapshot snap, string ssid,
        CancellationToken ct)
    {
        if (!await WaitForProfileAsync(nic, TimeSpan.FromSeconds(20), ct))
            await RollbackAndThrowAsync(wlan, iface, snap, ssid, NetProblems.WifiJoinFailed, $"No address from {ssid}", ct);
        RefreshUpstreamRadio(wlan, iface);
        await CheckInternetAsync(ct);
        await ApplyOrRollbackAsync(wlan, iface, snap, forceRestart: true, ct, newSsid: ssid);
        if (snap.Own is { } old && old.Profile != _ownWifi?.Profile) DeleteOwnIfUnused(wlan, iface, old.Profile);
        if (_desiredOn && _hotspotOn) MarkRestarted();
    }

    private async Task ApplyOrRollbackAsync(WlanClient? wlan, Guid iface, UpstreamSnapshot snap, bool forceRestart,
        CancellationToken ct, string? newSsid = null)
    {
        if (!_desiredOn) return;
        try
        {
            await ApplyHotspotAsync(forceRestart, ct);
            if (!_hotspotOn)
                throw new NetworkOperationException(_hotspotProblem ?? NetProblems.HotspotFailed, "Hotspot not running on the new upstream");
        }
        catch (NetworkOperationException ex)
        {
            var key = _hotspotProblem ?? ex.ProblemKey;
            if (wlan is not null) await RollbackAndThrowAsync(wlan, iface, snap, newSsid, key, ex.Message, ct);
            RestoreFields(snap);
            await TryApplyAsync(ct);
            _opProblem = key;
            throw new NetworkOperationException(key, ex.Message);
        }
    }

    /// <summary>Puts the previous upstream back (Wi-Fi network, our profile, fields, hotspot) and throws.</summary>
    [System.Diagnostics.CodeAnalysis.DoesNotReturn]
    private async Task RollbackAndThrowAsync(WlanClient wlan, Guid iface, UpstreamSnapshot snap, string? newSsid,
        string problem, string detail, CancellationToken ct)
    {
        _log.LogWarning("Switch failed ({Problem}: {Detail}); restoring the previous upstream", problem, detail);
        try
        {
            var newProfile = newSsid is null ? null : WlanProfileXml.ProfileName(newSsid);
            if (snap.Own is { } prev && prev.Profile == newProfile)
                wlan.SetProfile(iface, prev.Profile, WlanProfileXml.Build(prev.Profile, prev.Ssid, prev.Password ?? "", prev.Auth));
            else if (newProfile is not null) wlan.DeleteOwnProfile(iface, newProfile);
            if (snap.Own is { } own && !wlan.ProfileNames(iface).Contains(own.Profile))
                wlan.SetProfile(iface, own.Profile, WlanProfileXml.Build(own.Profile, own.Ssid, own.Password ?? "", own.Auth));

            var cur = wlan.CurrentConnection(iface);
            if (snap.WifiProfileBefore is { } before && (cur is not { State: WlanNative.StateConnected } || cur.ProfileName != before))
            {
                wlan.ConnectProfile(iface, before);
                await WaitWifiConnectedAsync(wlan, iface, before, null, TimeSpan.FromSeconds(20), CancellationToken.None);
            }
            else if (snap.WifiProfileBefore is null) wlan.Scan(iface);
        }
        catch (Exception ex) { _log.LogWarning(ex, "Restoring the previous Wi-Fi network failed"); }

        RestoreFields(snap);
        if (snap.Nic is { } id && _catalog.FindNic(id) is { } n) await WaitForProfileAsync(n, TimeSpan.FromSeconds(15), CancellationToken.None);
        RefreshUpstreamRadio(wlan, iface);
        if (_desiredOn) await TryApplyAsync(CancellationToken.None);
        _opProblem = problem;
        throw new NetworkOperationException(problem, detail);
    }

    private void RestoreFields(UpstreamSnapshot s) => SetUpstream(s.Nic, s.Kind, s.Name, s.Provider, s.Source, s.Own);

    /// <summary>Leaves our temporary Wi-Fi profile: reconnect the user's previous network, then delete ours.
    /// With <paramref name="keepUnlessConnected"/>, ours is kept (and reconnected) if no other network comes up.</summary>
    private async Task<bool> LeaveOwnWifiAsync(WlanClient wlan, Guid iface, bool keepUnlessConnected, CancellationToken ct)
    {
        if (_ownWifi is not { } own) return true;
        var back = false;
        if (_userWifiProfile is { } user && wlan.ProfileNames(iface).Contains(user))
        {
            try
            {
                wlan.ConnectProfile(iface, user);
                back = await WaitWifiConnectedAsync(wlan, iface, user, null, TimeSpan.FromSeconds(20), ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { _log.LogWarning(ex, "Reconnecting {Profile} failed", user); }
        }
        if (!back)
        {
            // No saved network to return to (or it is out of range): drop ours and let Windows auto-connect.
            wlan.DeleteOwnProfile(iface, own.Profile);
            wlan.Scan(iface);
            await Task.Delay(TimeSpan.FromSeconds(8), ct);
            back = _catalog.DefaultInternet() is not null;
            if (!back && keepUnlessConnected)
            {
                wlan.SetProfile(iface, own.Profile, WlanProfileXml.Build(own.Profile, own.Ssid, own.Password ?? "", own.Auth));
                wlan.ConnectProfile(iface, own.Profile);
                await WaitWifiConnectedAsync(wlan, iface, own.Profile, own.Ssid, TimeSpan.FromSeconds(20), CancellationToken.None);
                return false;
            }
        }
        else wlan.DeleteOwnProfile(iface, own.Profile);
        _log.LogInformation("Left {Ssid}; deleted temporary profile {Profile}", own.Ssid, own.Profile);
        _ownWifi = null;
        return back;
    }

    private void DeleteOwnIfUnused(WlanClient wlan, Guid iface, string profile)
    {
        if (profile == _ownWifi?.Profile) return;
        try { wlan.DeleteOwnProfile(iface, profile); }
        catch (Exception ex) { _log.LogWarning(ex, "Deleting {Profile} failed", profile); }
    }

    private (Guid Iface, NetworkInterface Nic) WifiInterface()
    {
        var nics = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 &&
                        !n.Description.Contains("Virtual", StringComparison.OrdinalIgnoreCase));
        if (_o.WifiAdapterName is { } wanted)
            nics = nics.Where(n => string.Equals(n.Name, wanted, StringComparison.OrdinalIgnoreCase));
        using var wlan = new WlanClient();
        var ifaces = wlan.Interfaces();
        foreach (var nic in nics)
        {
            var g = AdapterCatalog.NicGuid(nic);
            if (ifaces.Any(i => i.Id == g)) return (g, nic);
        }
        _opProblem = NetProblems.NoWifiAdapter;
        throw new NetworkOperationException(NetProblems.NoWifiAdapter, "No WLAN interface found");
    }

    private static async Task<bool> WaitWifiConnectedAsync(WlanClient wlan, Guid iface, string profile, string? ssid,
        TimeSpan timeout, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + timeout;
        var sawAttempt = false;
        DateTime? disconnectedSince = null;
        while (DateTime.UtcNow < deadline)
        {
            await Task.Delay(500, ct);
            var cur = wlan.CurrentConnection(iface);
            if (cur is { State: WlanNative.StateConnected } &&
                (cur.ProfileName == profile || (ssid is not null && cur.Ssid == ssid)))
                return true;
            // interface states: 4 disconnected, 5 associating, 6 discovering, 7 authenticating
            var state = cur?.State ?? 4;
            if (state is 5 or 6 or 7) { sawAttempt = true; disconnectedSince = null; }
            else if (state == 4 && sawAttempt)
            {
                disconnectedSince ??= DateTime.UtcNow;
                if (DateTime.UtcNow - disconnectedSince > TimeSpan.FromSeconds(4)) return false; // attempt failed
            }
        }
        return false;
    }

    private async Task<bool> WaitForProfileAsync(NetworkInterface nic, TimeSpan timeout, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            var fresh = _catalog.FindNic(AdapterCatalog.NicGuid(nic));
            var ip = fresh is null ? null : AdapterCatalog.IPv4Of(fresh);
            if (fresh is not null && _catalog.ProfileFor(fresh) is not null && ip is not null && !ip.StartsWith("169.254."))
                return true;
            await Task.Delay(500, ct);
        }
        _log.LogWarning("No connection profile / address on {Adapter} after {Timeout}", nic.Name, timeout);
        return false;
    }

    private async Task TryApplyAsync(CancellationToken ct)
    {
        try { await ApplyHotspotAsync(forceRestart: true, ct); }
        catch (NetworkOperationException ex) { _log.LogWarning("Hotspot restart failed: {Error}", ex.Message); }
    }

    // ---------------------------------------------------------------- upstream radio (band / channel)

    /// <summary>Band and channel of the Wi-Fi upstream (the hotspot follows them).</summary>
    private void RefreshUpstreamRadio(WlanClient? wlan, Guid iface)
    {
        _upstreamBand = null;
        _upstreamChannel = null;
        var upstreamNic = _upstreamNic is { } id ? _catalog.FindNic(id) : _catalog.DefaultInternet()?.Nic;
        if (wlan is null || upstreamNic is null || AdapterCatalog.NicGuid(upstreamNic) != iface) return;
        try
        {
            var cur = wlan.CurrentConnection(iface);
            if (cur is not { State: WlanNative.StateConnected }) return;
            var bss = wlan.BssList(iface).FirstOrDefault(b => b.Bssid == cur.Bssid);
            if (bss is null) return;
            _upstreamBand = bss.Band;
            _upstreamChannel = bss.Channel;
        }
        catch (Exception ex) { _log.LogDebug(ex, "Upstream band lookup failed"); }
    }

    private void RefreshUpstreamRadio()
    {
        try
        {
            var (iface, _) = WifiInterface();
            using var wlan = new WlanClient();
            RefreshUpstreamRadio(wlan, iface);
        }
        catch (NetworkOperationException) { _opProblem = _opProblem == NetProblems.NoWifiAdapter ? null : _opProblem; }
        catch (Exception ex) { _log.LogDebug(ex, "Upstream band lookup failed"); }
    }

    private void MarkRestarted() => _restartedUntilUtc = DateTime.UtcNow + TimeSpan.FromSeconds(60);

    // ================================================================ internet

    /// <summary>Runs the reachability check through the current upstream now.</summary>
    public async Task<InternetCheckResult> CheckInternetAsync(CancellationToken ct = default)
    {
        IPAddress? bind = null;
        var nic = _upstreamNic is { } id ? _catalog.FindNic(id) : _catalog.DefaultInternet()?.Nic;
        if (nic is not null) bind = AdapterCatalog.IPv4AddressOf(nic);
        var r = await _probe.CheckAsync(bind, ct);
        _internetOk = r.Online;
        _upstreamCaptive = r.Captive;
        _internetChecked = true;
        _nextInternetCheckUtc = DateTime.UtcNow + _o.InternetCheckInterval;
        _log.LogDebug("Internet check via {Bind}: {Result}", bind, r);
        Publish();
        return r;
    }

    // ================================================================ setup, lookup

    public async Task<bool> RunElevatedSetupAsync(CancellationToken ct = default)
    {
        var ok = await NetworkSetup.RunElevatedAsync(_o, "install", ct);
        RefreshSetupState();
        Publish();
        return ok && _setupDone;
    }

    /// <summary>Removes exactly what the setup added (UAC prompt).</summary>
    public async Task<bool> RunElevatedUninstallAsync(CancellationToken ct = default)
    {
        var ok = await NetworkSetup.RunElevatedAsync(_o, "uninstall", ct);
        RefreshSetupState();
        Publish();
        return ok;
    }

    public string? MacForIp(string ip)
    {
        foreach (var c in _hotspot.Clients())
            if (c.HostNames.Contains(ip)) return c.Mac;
        return ArpTable.MacFor(ip);
    }

    /// <summary>Phones on the hotspot (MAC + host names/IPs Windows knows).</summary>
    public IReadOnlyList<HotspotClient> HotspotClients() => _hotspot.Clients();

    // ================================================================ monitoring

    private void OnNetworkStatusChanged(object? sender) => _nextInternetCheckUtc = DateTime.UtcNow;

    private async Task LoopAsync(CancellationToken ct)
    {
        SweepStaleProfiles();
        using var timer = new PeriodicTimer(_o.PollInterval);
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await TickAsync(ct);
                await timer.WaitForNextTickAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex) { _log.LogWarning(ex, "Network monitor tick failed"); }
        }
    }

    private async Task TickAsync(CancellationToken ct)
    {
        if (!await _gate.WaitAsync(0, ct)) return; // an operation is running; it publishes itself
        try
        {
            if (_hotspot.IsBound && _hotspot.Snapshot() is { } s)
            {
                _hotspotOn = s.State == TetheringOperationalState.On;
                _clients = _hotspotOn ? s.ClientCount : 0;
                if (_desiredOn && s.State == TetheringOperationalState.Off && _o.AutoRestartHotspot &&
                    DateTime.UtcNow >= _nextRestartUtc)
                {
                    _log.LogWarning("Hotspot stopped on its own; restarting (attempt {N})", _restartFailures + 1);
                    try
                    {
                        await ApplyHotspotAsync(forceRestart: true, ct);
                        _restartFailures = 0;
                        MarkRestarted();   // usually a channel change after the upstream Wi-Fi moved
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        _restartFailures++;
                        _nextRestartUtc = DateTime.UtcNow + TimeSpan.FromSeconds(Math.Min(60, 5 * _restartFailures));
                        _log.LogWarning(ex, "Hotspot restart failed");
                    }
                }
            }
            if (DateTime.UtcNow >= _nextInternetCheckUtc)
            {
                if (_upstreamNic is null) ResolveSource(); // refresh automatic upstream name/kind
                RefreshUpstreamRadio();
                RefreshSetupState();
                await CheckInternetAsync(ct);
            }
        }
        finally { _gate.Release(); }
        Publish();
    }

    private void SweepStaleProfiles()
    {
        try
        {
            using var wlan = new WlanClient();
            foreach (var i in wlan.Interfaces())
                foreach (var p in wlan.ProfileNames(i.Id).Where(p => p.StartsWith(WlanProfileXml.Prefix, StringComparison.Ordinal)))
                {
                    if (p == _ownWifi?.Profile) continue;
                    wlan.DeleteOwnProfile(i.Id, p);
                    _log.LogInformation("Deleted stale Wi-Fi profile {Profile}", p);
                }
        }
        catch (Exception ex) { _log.LogDebug(ex, "Stale profile sweep skipped"); }
    }

    /// <summary>hosts.ics is user-readable: detect when Windows ICS regenerated it without our probe block.</summary>
    private void RefreshSetupState()
    {
        _setupDone = NetworkSetup.IsInstalled(_o);
        var state = SetupState.Load(_o.SetupStateDirectory);
        var blockPresent = HostsIcsFile.ExtractBlock(HostsIcsFile.ReadOrNull()) is not null;   // any version of our block
        _setupOutdated = !_setupDone && state is not null && blockPresent;   // old block or old firewall scope: repair
        _probeEntriesLost = !_setupDone && state is not null && !blockPresent;
    }

    private bool _probeEntriesLost;
    private bool _setupOutdated;

    private NetworkStatus Compose()
    {
        // Most important first; Problem = the first, Notices = all of them.
        var notices = new List<string>();
        void Add(string? key) { if (key is not null && !notices.Contains(key)) notices.Add(key); }
        Add(_opProblem);
        Add(_hotspotProblem);
        Add(_upstreamProblem);
        if (_internetChecked && !_internetOk) Add(_upstreamCaptive ? NetProblems.UpstreamCaptive : NetProblems.Offline);
        if (_desiredOn && _probeEntriesLost) Add(NetProblems.ProbeEntriesLost);
        if (_setupOutdated) Add(NetProblems.SetupOutdated);
        if (DateTime.UtcNow < _restartedUntilUtc) Add(NetProblems.HotspotRestarted);
        if (_upstreamBand == WlanBands.Band5) Add(NetProblems.Upstream5GHz);
        if (_upstreamBand == WlanBands.Band6) Add(NetProblems.Upstream6GHz);
        return new NetworkStatus(
            HotspotOn: _hotspotOn,
            Ssid: _config?.Ssid,
            Password: _config?.Password,
            HotspotAddress: _o.HotspotAddress,
            ClientCount: _clients,
            InternetOk: _internetOk,
            Upstream: _upstreamKind,
            UpstreamName: _upstreamName,
            ProviderPlayerId: _providerId,
            SetupDone: _setupDone,
            Problem: notices.FirstOrDefault(),
            Source: _source,
            UpstreamBand: _upstreamBand,
            UpstreamChannel: _upstreamChannel,
            Notices: notices,
            UpstreamAddress: _source == InternetSource.Phone ? UpstreamCidr() : null);
    }

    /// <summary>Laptop address on the upstream link (CIDR), so the transport can prefer it for the provider phone.</summary>
    private string? UpstreamCidr()
    {
        var nic = _upstreamNic is { } id ? _catalog.FindNic(id) : _catalog.DefaultInternet(preferNonPhone: true)?.Nic;
        return nic is null ? null : AdapterCatalog.IPv4CidrOf(nic);
    }

    private static bool SameStatus(NetworkStatus a, NetworkStatus b) =>
        a with { Notices = null } == b with { Notices = null } &&
        (a.Notices ?? []).SequenceEqual(b.Notices ?? []);

    private void Publish()
    {
        NetworkStatus next;
        lock (_sync)
        {
            next = Compose();
            if (SameStatus(next, _status)) return;
            _status = next;
        }
        try { StatusChanged?.Invoke(next); }
        catch (Exception ex) { _log.LogWarning(ex, "StatusChanged handler threw"); }
    }

    /// <summary>Stops the game hotspot, leaves any phone hotspot and puts the user's hotspot settings and
    /// Wi-Fi connection back.</summary>
    public async ValueTask DisposeAsync()
    {
        NetworkInformation.NetworkStatusChanged -= OnNetworkStatusChanged;
        _stop.Cancel();
        try { await _loop; } catch { /* stopping */ }
        await _gate.WaitAsync();
        try
        {
            if (_ownWifi is not null)
            {
                // Our temporary profile goes; the Wi-Fi returns to the user's network (or Windows auto-connects).
                var (iface, _) = WifiInterface();
                using var wlan = new WlanClient();
                await LeaveOwnWifiAsync(wlan, iface, keepUnlessConnected: false, CancellationToken.None);
            }
            if (_desiredOn || _userAp is not null)
            {
                _desiredOn = false;
                if (_hotspot.IsBound) await _hotspot.StopAsync();
                await RestoreUserHotspotAsync();
            }
        }
        catch (Exception ex) { _log.LogWarning(ex, "Network cleanup failed"); }
        finally
        {
            _hotspotOn = false;
            _clients = 0;
            _gate.Release();
        }
        Publish();
    }
}
