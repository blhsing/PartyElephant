using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using PartyElephant.Core;
using PartyElephant.Core.Broadcast;
using PartyElephant.Server.Contracts;
using PartyElephant.Server.Game;
using PartyElephant.Server.Hosting;
using PartyElephant.Server.Online;
using PartyElephant.Server.Persistence;

namespace PartyElephant.Tests;

/// <summary>A scripted online service (host API) that counts every call.</summary>
public sealed class FakeOnlineApi : IOnlineHostApi
{
    public Func<string, string, TmcVerifyResult> Verify = (_, _) => new(TmcVerifyStatus.BadLogin);
    public readonly List<OnlineProfile> Profiles = [];
    public bool PlayersFail;
    public readonly ConcurrentQueue<OnlineUploadStatus> UploadAnswers = new();
    public readonly ConcurrentQueue<string> Uploads = new();
    public int VerifyCalls, PlayersCalls, UploadCalls;
    public int Calls => VerifyCalls + PlayersCalls + UploadCalls;

    public Task<TmcVerifyResult> VerifyAsync(string account, string password, CancellationToken ct)
    {
        Interlocked.Increment(ref VerifyCalls);
        return Task.FromResult(Verify(account, password));
    }

    public Task<IReadOnlyList<OnlineProfile>?> PlayersAsync(IReadOnlyCollection<string> employeeIds, CancellationToken ct)
    {
        Interlocked.Increment(ref PlayersCalls);
        if (PlayersFail) return Task.FromResult<IReadOnlyList<OnlineProfile>?>(null);
        lock (Profiles) return Task.FromResult<IReadOnlyList<OnlineProfile>?>(Profiles.Where(p => employeeIds.Contains(p.EmployeeId)).ToList());
    }

    public Task<OnlineUploadStatus> UploadResultsAsync(string json, CancellationToken ct)
    {
        Interlocked.Increment(ref UploadCalls);
        var status = UploadAnswers.TryDequeue(out var s) ? s : OnlineUploadStatus.Ok;
        if (status == OnlineUploadStatus.Ok) Uploads.Enqueue(json);
        return Task.FromResult(status);
    }
}

/// <summary>
/// TMC mode on the party laptop (docs/TMC_LAPTOP_MODE.md): with RequireTmcAuth off (the default) the join, the results and the history are
/// exactly as before and the online service is never called; with it on, phones sign in through the (fake) online service, play under their
/// AD name with their profile preset, and their round results are uploaded through the disk queue.
/// </summary>
public sealed class ServerTmcTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pe_tmc_tests", Guid.NewGuid().ToString("N"));
    private readonly ServerFakeTransport _t = new();
    private readonly ServerFakeDisplay _d = new();
    private readonly FakeOnlineApi _api = new();
    private GameHost _host;
    private readonly DataStore _data;

    public ServerTmcTests()
    {
        _data = new DataStore(_dir);
        _data.SaveSettings(CoreKit.Settings(1));
        _host = NewHost();
    }

    private GameHost NewHost(bool fresh = true)
    {
        var opt = new ServerOptions { DataDir = _dir, NoNetwork = true, Fresh = fresh };
        var host = new GameHost(opt, _data, new PhotoStore(_data), NullLogger.Instance, () => [_t], new NullNetworkControl(),
            CoreKit.Options(durationTicks: 60) with { AvatarIds = () => ["cat", "dog", "fox", "owl"] });
        host.OnlineApi = _api;
        host.UseHostKeyStore(new HostKeyStore(_dir, protector: null, env: _ => null));
        host.AddDisplay(_d);
        host.Step(0);
        return host;
    }

    public void Dispose()
    {
        _host.Outbox.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private static JsonElement J(object o) => JsonSerializer.SerializeToElement(o, CoreJson.Options);

    private void Host(object cmd)
    {
        _host.OnDisplayMessage(_d, JsonSerializer.Serialize(cmd, CoreJson.Options));
        _host.Step(0);
    }

    private void SetTmc(bool on) => Host(new { t = "host", cmd = "settings", settings = _host.Session.Settings with { RequireTmcAuth = on } });

    private string Connect(string name)
    {
        var conn = "fake:" + name;
        _host.OnConnected(conn, new PhoneLinkInfo("fake", "192.168.137.30", "test"));
        return conn;
    }

    private string Phone(string name, string avatar, string? auth = null)
    {
        var conn = Connect(name);
        _host.OnMessage(conn, J(new { t = "hello", playerKey = "k-" + name, name, avatarId = avatar, lang = "en", client = "browser", ua = "x", auth }));
        _host.Step(0);
        return conn;
    }

    private void StepUntil(Func<bool> cond, int maxMs = 10_000)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (!cond())
        {
            Assert.True(sw.ElapsedMilliseconds < maxMs, "timed out");
            _host.Step(1);
            Thread.Sleep(2);
        }
    }

    private static string? Prop(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private void GoodLogin(string employeeId = "100200", string name = "王小明 Ming Wang") =>
        _api.Verify = (acct, pw) => acct == "ben" && pw == "secret" ? new(TmcVerifyStatus.Ok, employeeId, name) : new(TmcVerifyStatus.BadLogin);

    private JsonElement SignIn(string conn, string account = "ben", string password = "secret")
    {
        int before = _t.To(conn, "tmcSignin").Count;
        _host.OnMessage(conn, J(new { t = "tmcSignin", account, password }));
        StepUntil(() => _t.To(conn, "tmcSignin").Count > before);
        return _t.To(conn, "tmcSignin").Last();
    }

    private void PlayOneRound()
    {
        Host(new { t = "host", cmd = "start" });
        Host(new { t = "host", cmd = "forceStart" });
        StepUntil(() => _host.Session.Phase == Phase.RoundResults);
    }

    // ------------------------------------------------------------------ off (the default): unchanged

    [Fact]
    public void Off_by_default_join_is_unchanged_and_the_online_service_is_never_called()
    {
        Assert.False(new GameSettings().RequireTmcAuth);
        Assert.False(_host.Session.Settings.RequireTmcAuth);
        _host.HostKey.Set("host-key");
        var a = Phone("Ann", "cat");
        var w = _t.To(a, "welcome").Single();
        Assert.True(w.GetProperty("registered").GetBoolean());
        Assert.Equal("Ann", w.GetProperty("you").GetProperty("name").GetString());
        Assert.False(w.TryGetProperty("tmc", out _));          // the welcome is as before
        Assert.Empty(_t.To(a, "tmcNeeded"));
        Assert.Equal("k-Ann", _host.Session.State.Players.Single().Keys.Single());

        // even a phone that kept a token from a TMC party joins by its own key and typed name
        var token = _host.Tokens.Issue("123456", "Someone Else");
        var b = Phone("Bob", "dog", auth: token);
        Assert.Equal("Bob", _t.To(b, "welcome").Single().GetProperty("you").GetProperty("name").GetString());
        Assert.Equal("k-Bob", _host.Session.State.Players.Single(p => p.Name == "Bob").Keys.Single());

        PlayOneRound();
        Thread.Sleep(50);
        _host.Step(0);
        Assert.Equal(0, _api.Calls);
        Assert.Equal(0, _host.Outbox.Pending);
        Assert.False(Directory.Exists(_host.Outbox.Dir));
        Assert.DoesNotContain(_d.Of("event"), e => Prop(e, "name") is "tmcProblem" or "onlineHistory");
    }

    [Fact]
    public void Off_sign_in_message_is_refused_and_setName_works_as_before()
    {
        var a = Phone("Ann", "cat");
        _host.OnMessage(a, J(new { t = "tmcSignin", account = "ben", password = "secret" }));
        _host.Step(0);
        Assert.Equal("off", Prop(_t.To(a, "tmcSignin").Single(), "error"));
        Assert.Equal(0, _api.Calls);
        _host.OnMessage(a, J(new { t = "setName", name = "Annie" }));
        _host.Step(0);
        Assert.Equal("Annie", _host.Session.State.Players.Single().Name);
    }

    [Fact]
    public void Off_player_history_reply_has_no_online_record()
    {
        Host(new { t = "host", cmd = "playerHistory", names = new[] { "Ann" } });
        var r = _d.Reply("playerHistory");
        Assert.True(r.GetProperty("ok").GetBoolean());
        Assert.Equal(0, r.GetProperty("data").GetProperty("players").GetArrayLength());
    }

    [Fact]
    public void Seed_marker_turns_tmc_on_once_and_a_later_off_stays_off()
    {
        // no marker: nothing changes
        Assert.False(_data.LoadSettings()!.RequireTmcAuth);
        Assert.False(_data.LoadSettings()!.TmcAuthSeeded);
        _host.Outbox.Dispose();
        File.WriteAllText(Path.Combine(_dir, SettingsSeeds.TmcAuthMarkerFile), "");
        _host = NewHost();
        Assert.True(_host.Session.Settings.RequireTmcAuth);
        Assert.True(_data.LoadSettings()!.TmcAuthSeeded);
        // the host switches it off; the marker is still there; a restart keeps it off
        SetTmc(false);
        Assert.False(_data.LoadSettings()!.RequireTmcAuth);
        _host.Outbox.Dispose();
        _host = NewHost();
        Assert.False(_host.Session.Settings.RequireTmcAuth);
    }

    [Fact]
    public void Reset_to_defaults_turns_tmc_off_and_the_seed_does_not_come_back()
    {
        _host.Outbox.Dispose();
        File.WriteAllText(Path.Combine(_dir, SettingsSeeds.TmcAuthMarkerFile), "");
        _host = NewHost();
        Assert.True(_host.Session.Settings.RequireTmcAuth);
        Host(new { t = "host", cmd = "resetSettings" });
        Assert.False(_host.Session.Settings.RequireTmcAuth);
        Assert.True(_data.LoadSettings()!.TmcAuthSeeded);
        _host.Outbox.Dispose();
        _host = NewHost();
        Assert.False(_host.Session.Settings.RequireTmcAuth);
    }

    [Fact]
    public void Seed_reads_the_environment_marker_and_ignores_other_values()
    {
        Assert.True(SettingsSeeds.TmcAuthMarked(null, n => n == SettingsSeeds.TmcAuthEnv ? "1" : null));
        Assert.True(SettingsSeeds.TmcAuthMarked(null, n => n == SettingsSeeds.TmcAuthEnv ? "TRUE" : null));
        Assert.False(SettingsSeeds.TmcAuthMarked(null, n => n == SettingsSeeds.TmcAuthEnv ? "0" : null));
        Assert.False(SettingsSeeds.TmcAuthMarked(_dir, _ => null));
        var s = new GameSettings();
        Assert.Same(s, SettingsSeeds.Apply(s, false));
        var seeded = SettingsSeeds.Apply(s, true);
        Assert.True(seeded.RequireTmcAuth && seeded.TmcAuthSeeded);
        var off = seeded with { RequireTmcAuth = false };
        Assert.Same(off, SettingsSeeds.Apply(off, true));
    }

    // ------------------------------------------------------------------ on

    [Fact]
    public void On_phone_without_token_is_asked_to_sign_in_and_does_not_join()
    {
        SetTmc(true);
        var a = Phone("Ann", "cat");
        Assert.Single(_t.To(a, "tmcNeeded"));
        Assert.Empty(_t.To(a, "welcome"));
        Assert.Empty(_host.Session.State.Players);
    }

    [Fact]
    public void On_sign_in_success_joins_under_the_AD_name_with_the_profile_preset()
    {
        SetTmc(true);
        _host.HostKey.Set("host-key");
        GoodLogin();
        _api.Profiles.Add(new OnlineProfile("100200", "王小明 Ming Wang", new OnlinePrefs("fox", "sleigh", 7, "sugarRush", "zh-TW"),
            OnlineRecord.FromRounds("100200", "王小明 Ming Wang", [new OnlineRound("rally", 1, 10, 8, DateTimeOffset.UtcNow.AddDays(-1), "online")], DateTimeOffset.UtcNow)));
        var a = Phone("Ann", "cat");
        var res = SignIn(a);
        Assert.True(res.GetProperty("ok").GetBoolean());
        Assert.Equal("王小明", Prop(res, "name"));
        var token = Prop(res, "token")!;
        Assert.NotNull(_host.Tokens.Verify(token));

        _host.OnMessage(a, J(new { t = "hello", playerKey = "k-Ann", lang = "en", client = "browser", auth = token }));
        _host.Step(0);
        var w = _t.To(a, "welcome").Last();
        Assert.True(w.GetProperty("tmc").GetBoolean());
        var p = _host.Session.State.Players.Single();
        Assert.Equal("王小明", p.Name);
        Assert.Contains("tmc:100200", p.Keys);
        Assert.Contains("k-Ann", p.Keys);                    // a reconnect with TMC mode off still finds the player
        Assert.Equal("fox", p.AvatarId);                     // preset avatar: joined at once
        Assert.True(p.Registered);
        Assert.Equal(7, p.Paint);
        Assert.Equal("100200", GameHost.EmployeeIdOf(p));
        Assert.Contains(_d.Of("event"), e => Prop(e, "name") == "onlineHistory");

        // the name is not typed in TMC mode
        _host.OnMessage(a, J(new { t = "setName", name = "Benny" }));
        _host.Step(0);
        Assert.Equal("王小明", p.Name);

        // the hosts get the online record for that name
        Host(new { t = "host", cmd = "playerHistory", names = new[] { "王小明" } });
        var rec = _d.Reply("playerHistory").GetProperty("data").GetProperty("players")[0];
        Assert.Equal(1, rec.GetProperty("online").GetProperty("roundWins").GetInt32());
        Assert.Equal("100200", rec.GetProperty("online").GetProperty("employeeId").GetString());
    }

    [Fact]
    public void On_profile_is_fetched_at_hello_when_not_cached_and_a_taken_avatar_is_left_to_the_phone()
    {
        SetTmc(true);
        _host.HostKey.Set("host-key");
        var b = Phone("Bob", "cat");                          // TMC on: Bob is asked to sign in
        Assert.Single(_t.To(b, "tmcNeeded"));
        SetTmc(false);                                        // Bob joins the plain way, holding "cat"
        Assert.Equal("Bob", _host.Session.State.Players.Single().Name);
        SetTmc(true);
        _api.Profiles.Add(new OnlineProfile("100001", "Carol Chen", new OnlinePrefs("cat", null, null, null, null), null));
        var token = _host.Tokens.Issue("100001", "Carol Chen");
        var c = Phone("Carol", "dog", auth: token);
        StepUntil(() => _api.PlayersCalls > 0);
        Thread.Sleep(30);
        _host.Step(0);
        var p = _host.Session.State.Players.Single(x => x.Keys.Contains("tmc:100001"));
        Assert.Equal("Carol Chen", p.Name);
        Assert.Null(p.AvatarId);                              // "cat" is Bob's: the phone picks one
        Assert.False(_t.To(c, "welcome").Last().GetProperty("registered").GetBoolean());
    }

    [Fact]
    public void On_wrong_password_unreachable_and_missing_key_are_told_to_the_phone_and_the_TV()
    {
        SetTmc(true);
        var a = Phone("Ann", "cat");
        // no host key entered on this laptop
        Assert.Equal("notConfigured", Prop(SignInNoWait(a), "error"));
        Assert.Contains(_d.Of("event"), e => Prop(e, "name") == "tmcProblem");
        Assert.Equal(0, _api.VerifyCalls);

        _host.HostKey.Set("host-key");
        GoodLogin();
        Assert.Equal("badLogin", Prop(SignIn(a, "ben", "wrong"), "error"));
        _api.Verify = (_, _) => new(TmcVerifyStatus.Unreachable);
        Assert.Equal("unreachable", Prop(SignIn(a), "error"));
        Assert.Contains(_d.Of("event"), e => Prop(e, "name") == "tmcProblem" && e.GetProperty("data").GetProperty("kind").GetString() == "unreachable");
        _api.Verify = (_, _) => new(TmcVerifyStatus.Rejected);
        Assert.Equal("hostKey", Prop(SignIn(a), "error"));
        _api.Verify = (_, _) => throw new HttpRequestException("down");
        Assert.Equal("unreachable", Prop(SignIn(a), "error"));
        Assert.Empty(_host.Session.State.Players);
    }

    private JsonElement SignInNoWait(string conn)
    {
        _host.OnMessage(conn, J(new { t = "tmcSignin", account = "ben", password = "secret" }));
        _host.Step(0);
        return _t.To(conn, "tmcSignin").Last();
    }

    [Fact]
    public void On_sign_in_attempts_are_throttled()
    {
        SetTmc(true);
        _host.HostKey.Set("host-key");
        GoodLogin();
        var a = Phone("Ann", "cat");
        for (int i = 0; i < GameHost.SigninPerConnection; i++) Assert.Equal("badLogin", Prop(SignIn(a, "ben", "bad" + i), "error"));
        Assert.Equal("throttled", Prop(SignInNoWait(a), "error"));
        Assert.Equal(GameHost.SigninPerConnection, _api.VerifyCalls);
    }

    [Fact]
    public void Fallback_switching_tmc_off_mid_session_lets_waiting_phones_join_at_once()
    {
        SetTmc(true);
        var a = Phone("Ann", "cat");
        Assert.Single(_t.To(a, "tmcNeeded"));
        SetTmc(false);
        Assert.Single(_t.To(a, "tmcOff"));
        var w = _t.To(a, "welcome").Single();                 // the waiting hello was replayed
        Assert.Equal("Ann", w.GetProperty("you").GetProperty("name").GetString());
        Assert.False(w.TryGetProperty("tmc", out _));
    }

    [Fact]
    public void On_players_who_joined_before_tmc_was_switched_on_reconnect_without_signing_in()
    {
        var a = Phone("Ann", "cat");
        SetTmc(true);
        _host.OnDisconnected(a);
        _host.Step(0);
        var a2 = Connect("Ann-again");
        _host.OnMessage(a2, J(new { t = "hello", playerKey = "k-Ann", lang = "en", client = "browser" }));
        _host.Step(0);
        Assert.Empty(_t.To(a2, "tmcNeeded"));
        Assert.Single(_t.To(a2, "welcome"));
        Assert.Single(_host.Session.State.Players);
    }

    [Fact]
    public void On_expired_or_forged_token_asks_again()
    {
        SetTmc(true);
        var forged = _host.Tokens.Issue("1", "X")[..^2] + "AA";
        var a = Phone("Ann", "cat", auth: forged);
        var need = _t.To(a, "tmcNeeded").Single();
        Assert.True(need.GetProperty("expired").GetBoolean());
        var old = new TmcTokens(new byte[32], () => DateTimeOffset.UtcNow.AddDays(-61)).Issue("1", "X");
        Assert.Null(new TmcTokens(new byte[32]).Verify(old));
        Assert.NotNull(new TmcTokens(new byte[32], () => DateTimeOffset.UtcNow.AddDays(-59)).Verify(new TmcTokens(new byte[32], () => DateTimeOffset.UtcNow.AddDays(-59)).Issue("1", "X")));
    }

    [Fact]
    public async Task Round_results_of_tmc_players_are_uploaded_through_the_disk_queue_with_retry()
    {
        SetTmc(true);
        _host.HostKey.Set("host-key");
        _api.UploadAnswers.Enqueue(OnlineUploadStatus.Retry);     // the uplink drops the first try
        var a = Phone("Ann", "cat", auth: _host.Tokens.Issue("100200", "Ming Wang"));
        _host.OnMessage(a, J(new { t = "setAvatar", avatarId = "cat" }));
        _host.Step(0);
        SetTmc(false);                                          // a plain player too
        var b = Phone("Bob", "dog");
        PlayOneRound();
        StepUntil(() => _api.UploadCalls >= 1);
        Assert.Empty(_api.Uploads);
        Assert.Equal(1, _host.Outbox.Pending);                  // kept on disk for the retry
        Assert.True(await _host.Outbox.SendPendingAsync());
        Assert.Equal(0, _host.Outbox.Pending);
        var body = JsonDocument.Parse(_api.Uploads.Single()).RootElement;
        Assert.Equal("party", body.GetProperty("source").GetString());
        var round = body.GetProperty("rounds")[0];
        Assert.StartsWith("g", round.GetProperty("game").GetString());
        Assert.Equal(2, round.GetProperty("field").GetInt32());
        var players = round.GetProperty("players");
        Assert.Equal(1, players.GetArrayLength());              // Bob (no TMC account) is not uploaded
        Assert.Equal("100200", players[0].GetProperty("employeeId").GetString());
        Assert.True(players[0].GetProperty("place").GetInt32() >= 1);
    }

    [Fact]
    public async Task Outbox_survives_a_restart_and_drops_a_refused_body_aside()
    {
        var box = new OnlineOutbox(_dir, () => _api, NullLogger.Instance);
        _api.UploadAnswers.Enqueue(OnlineUploadStatus.Retry);
        await box.Enqueue("g-r1", "{\"a\":1}");
        StepUntil(() => _api.UploadCalls >= 1);
        box.Dispose();
        Assert.Equal(1, box.Pending);
        var again = new OnlineOutbox(_dir, () => _api, NullLogger.Instance);
        _api.UploadAnswers.Enqueue(OnlineUploadStatus.Drop);
        Assert.True(await again.SendPendingAsync());
        Assert.Equal(0, again.Pending);
        Assert.Single(Directory.GetFiles(again.RejectedDir));
        again.Dispose();
    }
}

/// <summary>The pure parts: settings, names, the online record and the facts the writer gets, the host API's JSON.</summary>
public sealed class CoreTmcTests
{
    [Fact]
    public void Settings_defaults_normalize_and_machine_preferences()
    {
        var s = new GameSettings();
        Assert.False(s.RequireTmcAuth);
        Assert.Null(s.OnlineServiceUrl);
        Assert.Equal(GameSettings.DefaultOnlineServiceUrl, s.EffectiveOnlineServiceUrl);
        Assert.Null((s with { OnlineServiceUrl = "ftp://x" }).Normalized().OnlineServiceUrl);
        Assert.Equal("http://aiservices/PartyElephant/", (s with { OnlineServiceUrl = " http://aiservices/PartyElephant " }).Normalized().OnlineServiceUrl);
        var saved = s with { RequireTmcAuth = false };
        var machine = s with { RequireTmcAuth = true, TmcAuthSeeded = true };
        var merged = saved.WithMachinePreferencesFrom(machine);
        Assert.True(merged.RequireTmcAuth && merged.TmcAuthSeeded);
    }

    [Theory]
    [InlineData("王小明 Ming Wang", "王小明")]
    [InlineData("Ann", "Ann")]
    [InlineData("Christopher Wallace", "Christopher")]
    [InlineData("Ming Wang", "Ming Wang")]
    [InlineData("Maximilian Wolfgang", "Maximilian")]
    public void Tmc_names_fit_the_budget(string ad, string expected)
    {
        var fit = TmcNames.Fit(ad);
        Assert.True(NameRules.FitsBudget(fit));
        Assert.Equal(expected, fit);
        Assert.True(NameRules.FitsBudget(TmcNames.WithSuffix("王小明", "16")));
        Assert.EndsWith(" 16", TmcNames.WithSuffix("Christopher", "16"));
        Assert.Equal("100200", TmcNames.EmployeeIdOf("tmc:100200"));
        Assert.Null(TmcNames.EmployeeIdOf("k-abc"));
    }

    [Fact]
    public void Online_record_counts_rounds_wins_and_games()
    {
        var now = DateTimeOffset.UtcNow;
        var r = OnlineRecord.FromRounds("1", "A", [
            new OnlineRound("rally", 1, 10, 8, now.AddDays(-3), "online"),
            new OnlineRound("rally", 2, 7, 8, now.AddDays(-2), "online"),
            new OnlineRound("pop", 1, 10, 1, now.AddDays(-1), "party"),     // alone: no win
            new OnlineRound("sizzle", 3, 5, 3, now, "party"),
            new OnlineRound("", 1, 1, 1, now, "online"),
        ], now);
        Assert.Equal(4, r.RoundsPlayed);
        Assert.Equal(2, r.RoundsOnline);
        Assert.Equal(2, r.RoundsParty);
        Assert.Equal(1, r.RoundWins);
        Assert.Equal(3, r.RoundPodiums);
        Assert.Equal("rally", r.FavouriteGame);
        Assert.Equal("rally", r.BestGame);
        Assert.Equal(now, r.LastPlayed);
    }

    [Fact]
    public void Book_keeps_online_records_by_employee_id_and_unchanged_json_without_them()
    {
        var book = new PlayerHistoryBook();
        var plain = book.ToJson();
        Assert.DoesNotContain("online", plain);
        Assert.Null(book.Lookup("Ann", "1"));
        Assert.True(book.SetOnline(new OnlineRecord { EmployeeId = "1", Name = "Ann", RoundsPlayed = 3 }));
        Assert.False(book.SetOnline(new OnlineRecord { EmployeeId = "" }));
        var r = book.Lookup("Ann", "1")!;
        Assert.Equal(0, r.GamesPlayed);
        Assert.Equal(3, r.Online!.RoundsPlayed);
        Assert.Null(book.Lookup("Ann"));
        var back = PlayerHistoryBook.FromJson(book.ToJson());
        Assert.Equal(3, back.LookupOnline("1")!.RoundsPlayed);
        back.Clear();
        Assert.Null(back.LookupOnline("1"));
    }

    private static FactsInput Input(PlayerRecord? h) => new("en", new DateTimeOffset(2026, 12, 18, 17, 0, 0, TimeSpan.Zero), new PartySetup(null, null, null, true),
        [new FactsPlayer("Ann", "cute", 0, 0, h, [])], "lobby", null, null, 0, 0, null, [], []);

    [Fact]
    public void Facts_sheet_tells_the_writer_the_online_record_and_is_unchanged_without_it()
    {
        var none = FactsSheet.Build(Input(null));
        Assert.Contains("first time playing", none.Json);
        Assert.DoesNotContain("online_record", none.Json);
        Assert.Equal(none.Json, FactsSheet.Build(Input(new PlayerRecord { Name = "Ann" })).Json);

        var online = new OnlineRecord { EmployeeId = "1", RoundsPlayed = 12, RoundsOnline = 12, RoundWins = 3, RoundPodiums = 5, FavouriteGame = "rally", BestGame = "pop",
            LastPlayed = new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.Zero) };
        var f = FactsSheet.Build(Input(new PlayerRecord { Name = "Ann", Online = online }));
        Assert.Contains("online_record", f.Json);
        Assert.DoesNotContain("first time playing", f.Json);
        Assert.Contains("Jingle Rally", f.Json);
        Assert.Contains("Jingle Pop", f.Json);
        Assert.Contains("yesterday", f.Json);
        Assert.Contains("win", f.Evidence);
        Assert.Contains("podium", f.Evidence);
        Assert.Contains("12", f.ValuesText);
        var zh = FactsSheet.Build(Input(new PlayerRecord { Name = "Ann", Online = online }) with { Lang = "zh-TW" });
        Assert.Contains("線上紀錄", zh.Json);
        Assert.Contains("叮噹飆車", zh.Json);
    }

    [Fact]
    public void Host_api_json_is_parsed_tolerantly()
    {
        var now = DateTimeOffset.UtcNow;
        var doc = JsonDocument.Parse("""
            {"players":[
              {"employeeId":"100200","name":"Ben","prefs":{"avatar":"fox","car":"sleigh","paint":"4","talent":"sugarRush","lang":"en","gfx":"high"},
               "history":[{"game":"rally","place":1,"points":10,"field":8,"at":"2026-12-16T10:00:00Z","source":"online"},{"game":"pop","place":0}]},
              {"employeeId":123,"history":{"rounds":[{"minigame":"pop","rank":2,"players":5,"date":"2026-12-15"}]}},
              {"name":"no id"}
            ]}
            """);
        var list = OnlineHostJson.ParsePlayers(doc.RootElement, now);
        Assert.Equal(2, list.Count);
        Assert.Equal("fox", list[0].Prefs!.Avatar);
        Assert.Equal(4, list[0].Prefs!.Paint);
        Assert.Equal(1, list[0].Record!.RoundsPlayed);
        Assert.Equal("123", list[1].EmployeeId);
        Assert.Equal(1, list[1].Record!.RoundPodiums);
        Assert.Empty(OnlineHostJson.ParsePlayers(JsonDocument.Parse("{}").RootElement, now));
        Assert.Equal(TmcVerifyStatus.Ok, OnlineHostJson.ParseVerify(JsonDocument.Parse("""{"ok":true,"employeeId":"1","name":"A"}""").RootElement).Status);
        Assert.Equal(TmcVerifyStatus.BadLogin, OnlineHostJson.ParseVerify(JsonDocument.Parse("""{"ok":false}""").RootElement).Status);
        Assert.Equal(OnlineUploadStatus.Ok, OnlineHostClient.Classify(System.Net.HttpStatusCode.Created));
        Assert.Equal(OnlineUploadStatus.Retry, OnlineHostClient.Classify(System.Net.HttpStatusCode.ServiceUnavailable));
        Assert.Equal(OnlineUploadStatus.Retry, OnlineHostClient.Classify(System.Net.HttpStatusCode.Forbidden));
        Assert.Equal(OnlineUploadStatus.Drop, OnlineHostClient.Classify(System.Net.HttpStatusCode.BadRequest));
    }

    [Fact]
    public void Session_presets_kart_choices_without_overriding_this_sessions_picks()
    {
        var s = CoreKit.NewSession();
        var p = s.Join("Ann", "cat");
        Assert.True(s.PresetKart(p.Id, 5, "sugarRush", PartyElephant.Core.Minigames.RallyCars.All[^1].Id));
        Assert.Equal(5, p.Paint);
        Assert.Equal(PartyElephant.Core.Minigames.RallyCars.All[^1].Id, s.RallyGarage[p.Id]);
        Assert.False(s.PresetKart(p.Id, 6, "sugarRush", "nope"));
        Assert.Equal(5, p.Paint);
        var q = s.Join("Bob", "dog");
        Assert.False(s.PresetKart(q.Id, 999, "nope", "nope"));
        Assert.Null(q.Paint);
    }

    [Fact]
    public void Host_key_store_keeps_the_key_encrypted_and_env_overrides()
    {
        var dir = Path.Combine(Path.GetTempPath(), "pe_hostkey", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var prot = new ReverseProtector();
            var store = new HostKeyStore(dir, prot, _ => null);
            Assert.False(store.IsSet);
            Assert.True(store.Set("abc123"));
            Assert.DoesNotContain("abc123", File.ReadAllText(Path.Combine(dir, "onlinehostkey.dat")));
            Assert.Equal("abc123", new HostKeyStore(dir, prot, _ => null).Get());
            Assert.Equal("stored", store.Source);
            Assert.Equal("env-key", new HostKeyStore(dir, prot, n => n == HostKeyStore.EnvName ? "env-key" : null).Get());
            Assert.True(store.Set(""));
            Assert.False(new HostKeyStore(dir, prot, _ => null).IsSet);
            Assert.False(store.Set(new string('x', HostKeyStore.MaxLength + 1)));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    private sealed class ReverseProtector : IKeyProtector
    {
        public string Protect(string plain) => Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(new string(plain.Reverse().ToArray())));
        public string? Unprotect(string b64) => new string(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(b64)).Reverse().ToArray());
    }
}
