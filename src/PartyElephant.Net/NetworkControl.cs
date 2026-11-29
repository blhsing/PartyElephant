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
    private string? _phoneProfile;           // our temporary WLAN profile while on a phone hotspot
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
        _probe = new InternetProbe(_log);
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
        if (HotspotConfigValidator.Validate(config) is { } err) throw new ArgumentException(err, nameof(config));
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
        if (HotspotConfigValidator.Validate(config) is { } err) throw new ArgumentException(err, nameof(config));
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
            _hotspotProblem = NetProblems.HotspotFailed;
            throw new NetworkOperationException(NetProblems.HotspotFailed, error);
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
        if (_catalog.DefaultInternet() is { } d)
        {
            _upstreamKind = AdapterCatalog.Classify(d.Nic);
            _upstreamName = d.Profile.ProfileName is { Length: > 0 } pn && _upstreamKind == UpstreamKind.VenueWifi ? pn : d.Nic.Name;
            return d;
        }
        _upstreamKind = UpstreamKind.None;
        _upstreamName = null;
        _upstreamProblem = NetProblems.NoUpstream;
        return null;
    }

    // ================================================================ upstream

    /// <summary>Adapters the host can choose as upstream (network menu).</summary>
    public IReadOnlyList<UpstreamCandidate> ListUpstreamCandidates() => _catalog.Candidates();

    public async Task UsePhoneUplinkAsync(int providerPlayerId, string ssid, string password, CancellationToken ct = default)
    {
        if (HotspotConfigValidator.ValidateSsid(ssid) is { } e1) throw new ArgumentException(e1, nameof(ssid));
        if (HotspotConfigValidator.ValidatePassphrase(password, allowHexKey: true) is { } e2) throw new ArgumentException(e2, nameof(password));

        await _gate.WaitAsync(ct);
        try
        {
            _opProblem = null;
            var (iface, nic) = WifiInterface();
            using var wlan = new WlanClient();
            RecordUserWifi(wlan, iface);

            if (_hotspot.IsBound && _hotspotOn) { await _hotspot.StopAsync(); _hotspotOn = false; }

            var name = WlanProfileXml.ProfileName(ssid);
            var oldPhone = _phoneProfile;
            var connected = false;
            foreach (var auth in new[] { WlanAuth.Wpa2Psk, WlanAuth.Wpa3Sae })
            {
                var xml = WlanProfileXml.Build(name, ssid, password, auth);
                wlan.SetProfile(iface, name, xml);
                _log.LogInformation("Joining phone hotspot {Ssid} ({Auth}) with profile {Profile}", ssid, auth, name);
                try { wlan.ConnectProfile(iface, name); }
                catch (Exception ex) { _log.LogWarning(ex, "WlanConnect failed"); continue; }
                if (await WaitWifiConnectedAsync(wlan, iface, name, ssid, _o.WifiConnectTimeout, ct)) { connected = true; break; }
            }

            if (!connected)
            {
                if (name != oldPhone) wlan.DeleteOwnProfile(iface, name);
                await ReturnWifiAsync(wlan, iface, oldPhone, ct);
                _opProblem = NetProblems.PhoneWifiFailed;
                if (_desiredOn) await TryApplyAsync(ct);
                throw new NetworkOperationException(NetProblems.PhoneWifiFailed, $"Could not join {ssid}");
            }

            if (oldPhone is not null && oldPhone != name) wlan.DeleteOwnProfile(iface, oldPhone);
            _phoneProfile = name;
            _upstreamNic = AdapterCatalog.NicGuid(nic);
            _upstreamKind = UpstreamKind.PhoneWifi;
            _upstreamName = ssid;
            _providerId = providerPlayerId;

            await WaitForProfileAsync(nic, TimeSpan.FromSeconds(20), ct);
            await CheckInternetAsync(ct);
            if (_desiredOn) await ApplyHotspotAsync(forceRestart: true, ct);
        }
        finally { _gate.Release(); Publish(); }
    }

    public async Task UseAdapterUplinkAsync(string adapterName, int? providerPlayerId, CancellationToken ct = default)
    {
        var nic = _catalog.FindNic(adapterName) ?? throw new ArgumentException(NetProblems.AdapterNotFound, nameof(adapterName));
        if (_catalog.IsExcluded(nic.Name, nic.Description)) throw new ArgumentException(NetProblems.AdapterExcluded, nameof(adapterName));

        await _gate.WaitAsync(ct);
        try
        {
            _opProblem = null;
            await ReleasePhoneWifiAsync(ct);
            var kind = AdapterCatalog.Classify(nic);
            if (providerPlayerId is not null && kind is UpstreamKind.Ethernet or UpstreamKind.Other) kind = UpstreamKind.PhoneUsb;
            _upstreamNic = AdapterCatalog.NicGuid(nic);
            _upstreamKind = kind;
            _upstreamName = nic.Name;
            _providerId = providerPlayerId;
            await WaitForProfileAsync(nic, TimeSpan.FromSeconds(20), ct);
            await CheckInternetAsync(ct);
            if (_desiredOn) await ApplyHotspotAsync(forceRestart: false, ct);
        }
        finally { _gate.Release(); Publish(); }
    }

    /// <summary>Back to automatic upstream (Windows' own internet connection); leaves any phone hotspot and
    /// returns the Wi-Fi client to the user's previous network.</summary>
    public async Task UseAutomaticUplinkAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            _opProblem = null;
            await ReleasePhoneWifiAsync(ct);
            _upstreamNic = null;
            _providerId = null;
            if (_desiredOn) await ApplyHotspotAsync(forceRestart: false, ct);
        }
        finally { _gate.Release(); Publish(); }
    }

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
            "Record the Wi-Fi client's current profile (to return to it later)",
            "Stop the game hotspot (its sharing source is about to change)",
            $"WlanSetProfile '{name}' (manual connect, WPA2-Personal; retried as WPA3-SAE if WPA2 fails)",
            $"WlanConnect with '{name}', wait up to {_o.WifiConnectTimeout.TotalSeconds:0}s for SSID '{ssid}'",
            _phoneProfile is { } old && old != name ? $"Delete the previous phone profile '{old}'" : "No previous phone profile to delete",
            "Wait for the Wi-Fi connection profile + DHCP address, run the internet check through it",
            "Bind the hotspot to the new connection profile and restart it (channel may change; phones rejoin)",
            "On failure: delete the new profile, reconnect the previous network, restart the hotspot on it",
        };
        var netsh = new List<string>
        {
            $"netsh wlan add profile filename=\"{name}.xml\" interface=\"{ifaceText.Split(' ')[0]}\" user=all",
            $"netsh wlan connect name=\"{name}\" ssid=\"{ssid}\"",
            $"netsh wlan delete profile name=\"{name}\"   (when leaving the phone)",
        };
        return new PhoneUplinkPlan(err, ifaceText, name, xml, steps, netsh);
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

    private void RecordUserWifi(WlanClient wlan, Guid iface)
    {
        if (_userWifiRecorded) return;
        var cur = wlan.CurrentConnection(iface);
        if (cur is { State: WlanNative.StateConnected } && !cur.ProfileName.StartsWith(WlanProfileXml.Prefix, StringComparison.Ordinal))
            _userWifiProfile = cur.ProfileName;
        _userWifiRecorded = true;
        _log.LogInformation("User's Wi-Fi profile before phone uplink: {Profile}", _userWifiProfile ?? "(none)");
    }

    /// <summary>Leaves the phone hotspot (if any): deletes our profile and reconnects the user's network.</summary>
    private async Task ReleasePhoneWifiAsync(CancellationToken ct)
    {
        if (_phoneProfile is null) return;
        try
        {
            var (iface, _) = WifiInterface();
            using var wlan = new WlanClient();
            if (_hotspot.IsBound && _hotspotOn) { await _hotspot.StopAsync(); _hotspotOn = false; }
            wlan.DeleteOwnProfile(iface, _phoneProfile);
            _log.LogInformation("Left phone hotspot, deleted profile {Profile}", _phoneProfile);
            _phoneProfile = null;
            await ReturnWifiAsync(wlan, iface, null, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.LogWarning(ex, "Releasing the phone hotspot failed");
        }
        if (_upstreamKind == UpstreamKind.PhoneWifi) { _upstreamNic = null; _providerId = null; }
    }

    /// <summary>Reconnect the Wi-Fi client to <paramref name="profile"/> (a previous phone) or the user's own
    /// previous network; otherwise trigger a scan so Windows auto-connects.</summary>
    private async Task ReturnWifiAsync(WlanClient wlan, Guid iface, string? profile, CancellationToken ct)
    {
        var target = profile ?? _userWifiProfile;
        try
        {
            if (target is not null && wlan.ProfileNames(iface).Contains(target))
            {
                wlan.ConnectProfile(iface, target);
                await WaitWifiConnectedAsync(wlan, iface, target, null, TimeSpan.FromSeconds(20), ct);
            }
            else wlan.Scan(iface);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.LogWarning(ex, "Reconnecting Wi-Fi profile {Profile} failed", target);
        }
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

    private async Task WaitForProfileAsync(NetworkInterface nic, TimeSpan timeout, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            var fresh = _catalog.FindNic(AdapterCatalog.NicGuid(nic));
            var ip = fresh is null ? null : AdapterCatalog.IPv4Of(fresh);
            if (fresh is not null && _catalog.ProfileFor(fresh) is not null && ip is not null && !ip.StartsWith("169.254."))
                return;
            await Task.Delay(500, ct);
        }
        _log.LogWarning("No connection profile / address on {Adapter} after {Timeout}", nic.Name, timeout);
    }

    private async Task TryApplyAsync(CancellationToken ct)
    {
        try { await ApplyHotspotAsync(forceRestart: true, ct); }
        catch (NetworkOperationException ex) { _log.LogWarning("Hotspot restart failed: {Error}", ex.Message); }
    }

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
                    if (p == _phoneProfile) continue;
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
        _probeEntriesLost = !_setupDone && SetupState.Load(_o.SetupStateDirectory) is not null;
    }

    private bool _probeEntriesLost;

    private NetworkStatus Compose()
    {
        var problem = _opProblem ?? _hotspotProblem ?? _upstreamProblem ??
                      (_internetChecked && !_internetOk ? (_upstreamCaptive ? NetProblems.UpstreamCaptive : NetProblems.Offline) : null) ??
                      (_desiredOn && _probeEntriesLost ? NetProblems.ProbeEntriesLost : null);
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
            Problem: problem);
    }

    private void Publish()
    {
        NetworkStatus next;
        lock (_sync)
        {
            next = Compose();
            if (next == _status) return;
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
            await ReleasePhoneWifiAsync(CancellationToken.None);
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
