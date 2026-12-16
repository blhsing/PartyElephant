using System.Text.Json;
using PartyElephant.Core;
using PartyElephant.Core.Broadcast;
using PartyElephant.Server.Online;

namespace PartyElephant.Server.Game;

// TMC mode (GameSettings.RequireTmcAuth, docs/TMC_LAPTOP_MODE.md). Everything here is reached only when the setting is on, or for players who
// signed in while it was on (their playerKey is "tmc:" + employee ID). With it off (the default) a phone's hello, the results and the history
// are exactly as before: nothing is sent to the online service.
public sealed partial class GameHost
{
    /// <summary>The online service's host API (the real HTTPS client; tests put a fake here).</summary>
    public IOnlineHostApi? OnlineApi { get; set; }
    /// <summary>The host key entered once in Settings (DPAPI).</summary>
    public HostKeyStore HostKey { get; private set; } = null!;
    /// <summary>Round results waiting for upload (disk queue, background worker).</summary>
    public OnlineOutbox Outbox { get; private set; } = null!;

    private TmcTokens? _tokens;
    /// <summary>The laptop's sign-in tokens (the secret file is made on first use, so an install that never uses TMC mode never gets one).</summary>
    public TmcTokens Tokens { get => _tokens ??= TmcTokens.ForDataDir(_data.Root); set => _tokens = value; }

    /// <summary>Profiles fetched at sign-in, used by the hello that follows (employee ID → profile, loop thread).</summary>
    private readonly Dictionary<string, (OnlineProfile Profile, long AtMs)> _profileCache = new();
    /// <summary>Sign-in attempts per account (lower case) in the last <see cref="SigninAccountWindowMs"/> (loop thread).</summary>
    private readonly Dictionary<string, List<long>> _signinByAccount = new();
    private readonly Dictionary<string, long> _tmcProblemAt = new();
    private bool _lastRequireTmc;

    public const int SigninPerConnection = 5, SigninConnectionWindowMs = 60_000;
    public const int SigninPerAccount = 6, SigninAccountWindowMs = 5 * 60_000;
    public const int ProfileCacheMs = 10 * 60_000;
    public const int TmcProblemRepeatMs = 60_000;
    public static readonly TimeSpan VerifyTimeout = TimeSpan.FromSeconds(12), ProfileTimeout = TimeSpan.FromSeconds(5);

    private void InitTmc(ILogger log)
    {
        HostKey = new HostKeyStore(_data.Root, HostKeyStore.DefaultProtector());
        OnlineApi = new OnlineHostClient(() => Session.Settings.EffectiveOnlineServiceUrl, HostKey.Get);
        Outbox = new OnlineOutbox(_data.Root, () => OnlineApi, log);
    }

    /// <summary>Tests: a host key store without DPAPI.</summary>
    public void UseHostKeyStore(HostKeyStore store) => HostKey = store;

    /// <summary>The first-run seed (docs/TMC_LAPTOP_MODE.md "Seeding"): with this install's marker, settings.json gets RequireTmcAuth once.</summary>
    private void ApplySettingsSeeds()
    {
        if (!SettingsSeeds.TmcAuthMarked(_data.Root)) return;
        var cur = _data.LoadSettings() ?? new GameSettings();
        var seeded = SettingsSeeds.Apply(cur, true);
        if (ReferenceEquals(seeded, cur)) return;
        _data.SaveSettings(seeded);
        _log.LogInformation("TMC sign-in turned on by this install's first-run marker");
    }

    // ------------------------------------------------------------------ identity

    /// <summary>The employee ID of a TMC player (their "tmc:" key), else null.</summary>
    public static string? EmployeeIdOf(PlayerState? p) =>
        p is null || p.IsBot ? null : p.Keys.Select(TmcNames.EmployeeIdOf).FirstOrDefault(x => x is not null);

    /// <summary>A registered human of the current game holds this key (they joined before TMC mode, or signed in earlier on this phone).</summary>
    private bool KnownPlayerKey(string key) => Session.State.Players.Any(p => !p.IsBot && p.Registered && p.Keys.Contains(key));

    /// <summary>
    /// The TMC part of a hello. Returns the key and name to say hello with, or null when the phone must sign in first (it has been told so).
    /// Only called with TMC mode on.
    /// </summary>
    private (string Key, TmcIdentity? Tmc)? TmcHello(PhoneConn c, string key, JsonElement m)
    {
        var auth = Str(m, "auth");
        var tmc = Tokens.Verify(auth);
        if (tmc is not null) return (TmcNames.PlayerKey(tmc.EmployeeId), tmc);
        if (KnownPlayerKey(key)) return (key, null);                 // already playing in this game: never locked out
        c.AwaitingTmc = true;
        c.PendingHello = m;
        SendPhone(c.ConnId, new { t = "tmcNeeded", expired = auth is { Length: > 0 } ? true : (bool?)null });
        return null;
    }

    /// <summary>After a TMC hello bound the player: the phone's own key joins the player's keys (a reconnect with TMC mode switched off still
    /// finds them), the AD name is set (fitted, made unique), and the online profile is applied (cached from the sign-in, else fetched).</summary>
    private void AfterTmcHello(PhoneConn c, PlayerState p, TmcIdentity tmc, string phoneKey)
    {
        c.Tmc = tmc;
        if (!p.Keys.Contains(phoneKey) && phoneKey.Length <= 128) p.Keys.Add(phoneKey);
        EnsureTmcName(p, tmc);
        if (_profileCache.TryGetValue(tmc.EmployeeId, out var cached) && NowMs - cached.AtMs < ProfileCacheMs)
        {
            _profileCache.Remove(tmc.EmployeeId);
            ApplyProfile(p.Id, cached.Profile);
        }
        else FetchProfile(p.Id, tmc.EmployeeId);
    }

    private void EnsureTmcName(PlayerState p, TmcIdentity tmc)
    {
        if (p.Name is not null) return;
        var fitted = TmcNames.Fit(tmc.Name);
        if (fitted.Length == 0) fitted = TmcNames.TrimToBudget(tmc.EmployeeId);
        string id = tmc.EmployeeId;
        foreach (var name in new[] { fitted, TmcNames.WithSuffix(fitted, id.Length > 2 ? id[^2..] : id), TmcNames.WithSuffix(fitted, id) })
            if (Session.SetName(p.Id, name) is null) return;
    }

    private void FetchProfile(int playerId, string employeeId)
    {
        var api = OnlineApi;
        if (api is null) return;
        _ = Task.Run(async () =>
        {
            IReadOnlyList<OnlineProfile>? list = null;
            try { using var cts = new CancellationTokenSource(ProfileTimeout); list = await api.PlayersAsync([employeeId], cts.Token).ConfigureAwait(false); }
            catch (Exception) { list = null; }
            var prof = list?.FirstOrDefault(x => x.EmployeeId == employeeId);
            if (prof is not null) Post(() => ApplyProfile(playerId, prof));
        });
    }

    /// <summary>Presets the avatar (when the player has none yet and it is free), the kart's paint, talent and car, and keeps the online record
    /// for the hosts. Loop thread.</summary>
    private void ApplyProfile(int playerId, OnlineProfile prof)
    {
        if (prof.Record is { } rec && _playerHistory.SetOnline(rec))
            BroadcastDisplays(new { t = "event", name = "onlineHistory", data = new { employeeId = rec.EmployeeId } });
        var p = Session.Player(playerId);
        if (p is null || EmployeeIdOf(p) != prof.EmployeeId || prof.Prefs is not { } prefs) return;
        bool identity = false;
        if (p.AvatarId is null && prefs.Avatar is { Length: > 0 } av && KnownAvatar(av))
            identity = Session.SetAvatar(playerId, av) is null;
        Session.PresetKart(playerId, prefs.Paint, prefs.Talent, prefs.Car);
        if (identity && _connByPlayer.TryGetValue(playerId, out var connId) && _conns.TryGetValue(connId, out var c)) SendWelcome(c);
    }

    private bool KnownAvatar(string id)
    {
        IReadOnlyList<string> ids;
        try { ids = _sessionOptions.AvatarIds(); } catch (Exception) { ids = []; }
        return ids.Count == 0 ? !id.StartsWith(Session.BotAvatarPrefix, StringComparison.Ordinal) : ids.Contains(id);
    }

    // ------------------------------------------------------------------ sign-in (phone `tmcSignin {account, password}`)

    private void HandleTmcSignin(PhoneConn c, JsonElement m)
    {
        void Fail(string error) => SendPhone(c.ConnId, new { t = "tmcSignin", ok = false, error });
        if (!Session.Settings.RequireTmcAuth) { Fail("off"); SendPhone(c.ConnId, new { t = "tmcOff" }); return; }
        var account = Str(m, "account")?.Trim();
        var password = Str(m, "password");
        if (string.IsNullOrEmpty(account) || account.Length > 128 || string.IsNullOrEmpty(password) || password.Length > 256) { Fail("invalid"); return; }
        if (c.SigninBusy) { Fail("busy"); return; }
        long now = NowMs;
        c.SigninAt.RemoveAll(t => now - t > SigninConnectionWindowMs);
        var acctKey = account.ToLowerInvariant();
        if (!_signinByAccount.TryGetValue(acctKey, out var byAcct)) _signinByAccount[acctKey] = byAcct = [];
        byAcct.RemoveAll(t => now - t > SigninAccountWindowMs);
        if (c.SigninAt.Count >= SigninPerConnection || byAcct.Count >= SigninPerAccount) { Fail("throttled"); return; }
        if (_signinByAccount.Count > 500) foreach (var k in _signinByAccount.Where(kv => kv.Value.Count == 0).Select(kv => kv.Key).ToList()) _signinByAccount.Remove(k);
        var api = OnlineApi;
        if (api is null || !HostKey.IsSet) { Fail("notConfigured"); TmcProblem("notConfigured"); return; }
        c.SigninAt.Add(now);
        byAcct.Add(now);
        c.SigninBusy = true;
        string connId = c.ConnId;
        _ = Task.Run(async () =>
        {
            TmcVerifyResult result;
            OnlineProfile? profile = null;
            try
            {
                using var cts = new CancellationTokenSource(VerifyTimeout);
                result = await api.VerifyAsync(account, password, cts.Token).ConfigureAwait(false);
            }
            catch (Exception) { result = new TmcVerifyResult(TmcVerifyStatus.Unreachable); }
            if (result is { Status: TmcVerifyStatus.Ok, EmployeeId: { } id })
            {
                try
                {
                    using var cts = new CancellationTokenSource(ProfileTimeout);
                    profile = (await api.PlayersAsync([id], cts.Token).ConfigureAwait(false))?.FirstOrDefault(x => x.EmployeeId == id);
                }
                catch (Exception) { profile = null; }   // the profile is a bonus: sign-in goes on without it
            }
            Post(() => CompleteSignin(connId, result, profile));
        });
    }

    private void CompleteSignin(string connId, TmcVerifyResult result, OnlineProfile? profile)
    {
        if (!_conns.TryGetValue(connId, out var c)) return;
        c.SigninBusy = false;
        if (result is { Status: TmcVerifyStatus.Ok, EmployeeId: { } id })
        {
            var name = string.IsNullOrWhiteSpace(result.Name) ? id : result.Name!.Trim();
            if (profile is not null) _profileCache[id] = (profile, NowMs);
            _log.LogInformation("TMC sign-in ok for employee {Id}", id);
            SendPhone(connId, new { t = "tmcSignin", ok = true, token = Tokens.Issue(id, name), name = TmcNames.Fit(name) });
            return;
        }
        string error = result.Status switch
        {
            TmcVerifyStatus.BadLogin => "badLogin",
            TmcVerifyStatus.Throttled => "throttled",
            TmcVerifyStatus.NotConfigured => "notConfigured",
            TmcVerifyStatus.Rejected => "hostKey",
            _ => "unreachable",
        };
        if (error is "unreachable" or "hostKey" or "notConfigured") TmcProblem(error);
        SendPhone(connId, new { t = "tmcSignin", ok = false, error });
    }

    /// <summary>Tells the TV the sign-in service cannot be used (at most once a minute per kind), so the host can switch TMC sign-in off.</summary>
    private void TmcProblem(string kind)
    {
        long now = NowMs;
        if (_tmcProblemAt.TryGetValue(kind, out var at) && now - at < TmcProblemRepeatMs) return;
        _tmcProblemAt[kind] = now;
        _log.LogWarning("TMC sign-in problem: {Kind}", kind);
        BroadcastDisplays(new { t = "event", name = "tmcProblem", data = new { kind } });
    }

    /// <summary>Follows the setting (each publish): switched off, every phone still at the sign-in form joins as before (its waiting hello is
    /// replayed) and is told so.</summary>
    private void CheckTmcMode()
    {
        bool on = Session.Settings.RequireTmcAuth;
        if (on == _lastRequireTmc) return;
        _lastRequireTmc = on;
        _log.LogInformation("TMC sign-in {State}", on ? "on" : "off");
        if (on) return;
        foreach (var c in _conns.Values.Where(x => x.AwaitingTmc).ToList())
        {
            c.AwaitingTmc = false;
            SendPhone(c.ConnId, new { t = "tmcOff" });
            if (c.PendingHello is { } hello) { c.PendingHello = null; HandleHello(c, hello); }
        }
    }

    // ------------------------------------------------------------------ results upload

    /// <summary>A finished round with TMC players in it: its results go to the outbox (written and sent off the loop thread).</summary>
    private void QueueRoundUpload()
    {
        var st = Session.State;
        if (st.Demo || st.Rounds.FirstOrDefault(r => r.Index == st.RoundIndex) is not { } round) return;
        var players = new List<object>();
        foreach (var pl in round.Placements)
            if (Session.Player(pl.PlayerId) is { } p && EmployeeIdOf(p) is { } eid)
                players.Add(new { employeeId = eid, name = p.Name, place = pl.Place, points = pl.Points });
        if (players.Count == 0) return;
        string key = $"{st.GameId}-r{round.Index + 1}";
        var body = new
        {
            source = "party",
            gameId = st.GameId,
            rounds = new[]
            {
                new { key, round = round.Index + 1, game = round.MinigameId, at = round.FinishedAt, field = round.Placements.Count, players },
            },
        };
        _ = Outbox.Enqueue(key, JsonSerializer.Serialize(body, CoreJson.Options));
    }

    // ------------------------------------------------------------------ host commands

    private bool HandleTmcDisplay(string cmd, JsonElement m, Action<bool, object?, string?> reply)
    {
        switch (cmd)
        {
            case "onlineStatus":
                reply(true, OnlineStatus(), null);
                return true;
            case "onlineKey":
            {
                bool ok = HostKey.Set(Str(m, "key"));
                reply(ok, OnlineStatus(), ok ? null : "tooLong");
                if (ok && HostKey.IsSet) Outbox.StartIfPending();
                return true;
            }
            case "onlineTest":
            {
                // checks the address and the host key with a harmless players query
                var api = OnlineApi;
                if (api is null || !HostKey.IsSet) { reply(false, OnlineStatus(), "notConfigured"); return true; }
                _ = Task.Run(async () =>
                {
                    IReadOnlyList<OnlineProfile>? r = null;
                    try { using var cts = new CancellationTokenSource(ProfileTimeout * 2); r = await api.PlayersAsync(["0"], cts.Token).ConfigureAwait(false); }
                    catch (Exception) { r = null; }
                    Post(() => reply(r is not null, OnlineStatus(), r is null ? "unreachable" : null));
                });
                return true;
            }
        }
        return false;
    }

    private object OnlineStatus() => new
    {
        keySet = HostKey.IsSet,
        keySource = HostKey.Source,
        url = Session.Settings.EffectiveOnlineServiceUrl,
        pending = Outbox.Pending,
        lastError = Outbox.LastError,
    };

    /// <summary>name → employee ID of the TMC players in this game (for the hosts' history lookup).</summary>
    private Func<string, string?> TmcNameMap()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var p in Session.State.Players)
            if (p.Name is { } n && EmployeeIdOf(p) is { } id) map.TryAdd(n, id);
        return n => map.GetValueOrDefault(n);
    }
}
