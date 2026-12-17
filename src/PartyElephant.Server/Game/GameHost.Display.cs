using System.Text.Json;
using PartyElephant.Core;
using PartyElephant.Core.Contracts;
using PartyElephant.Net.Contracts;
using PartyElephant.Server.Contracts;

using SessionOptions = PartyElephant.Core.SessionOptions;

namespace PartyElephant.Server.Game;

public sealed partial class GameHost
{
    private readonly List<IDisplayClient> _displays = [];

    public void AddDisplay(IDisplayClient client) => PostDisplay(client, () =>
    {
        _displays.Add(client);
        client.Send(Json(new
        {
            t = "hello",
            server = "PartyElephant.Server",
            protocol = 1,
            dev = _options.Dev,
            devUrl = _options.Dev ? $"http://localhost:{_options.DevPort}/?room={Session.Settings.RoomCode}" : null,
            dataDir = _data.Root,
            photoUrl = $"http://127.0.0.1:{_options.DisplayPort}/photos/{{giftId}}.jpg?size=thumb",
        }));
        client.Send(Json(new { t = "session", view = Session.GetView() }));
        client.Send(Json(NetMessage(Network.Status)));
    });

    public void RemoveDisplay(IDisplayClient client)
    {
        _liveDisplays.TryRemove(client, out _);
        Post(() => _displays.Remove(client));
    }

    public void OnDisplayMessage(IDisplayClient client, string json)
    {
        JsonElement m;
        try { m = JsonDocument.Parse(json).RootElement.Clone(); }
        catch (JsonException) { client.Send(Json(new { t = "reply", ok = false, error = "badJson" })); return; }
        Post(() =>
        {
            try { HandleDisplay(client, m); }
            catch (Exception ex)
            {
                _log.LogWarning(ex, "host command failed");
                client.Send(Json(new { t = "reply", cmd = Str(m, "cmd"), id = IdOf(m), ok = false, error = ErrorKey(ex, "error.unexpected") }));
            }
        });
    }

    private static string Json(object o) => JsonSerializer.Serialize(o, CoreJson.Options);

    private void BroadcastDisplays(object message)
    {
        if (_displays.Count == 0) return;
        var json = Json(message);
        foreach (var d in _displays) d.Send(json);
    }

    private static JsonElement? IdOf(JsonElement m) => m.TryGetProperty("id", out var id) ? id.Clone() : null;

    /// <summary>
    /// Host commands (PROTOCOL §3): {t:"host", cmd, id?, …}. Every command is answered with
    /// {t:"reply", cmd, id, ok, data?, error?}.
    /// </summary>
    private void HandleDisplay(IDisplayClient client, JsonElement m)
    {
        if (Str(m, "t") != "host") return;
        string cmd = Str(m, "cmd") ?? "";
        var id = IdOf(m);
        void Reply(bool ok, object? data = null, string? error = null) =>
            client.Send(Json(new { t = "reply", cmd, id, ok, data, error }));

        var s = Session;
        switch (cmd)
        {
            case "start": Reply(s.Start()); break;
            case "forceStart": Reply(s.ForceStart()); break;
            case "next": Reply(s.Next()); break;
            case "pause": s.Pause(); Reply(true); break;
            case "resume": s.Resume(); Reply(true); break;
            case "focus": s.SetHostFocused(Bool(m, "focused") ?? true); Reply(true); break;
            case "unkick": Reply(s.Unkick(Int(m, "kickId") ?? -1)); break;
            case "kick":
            {
                int pid = Int(m, "playerId") ?? -1;
                bool ok = s.Kick(pid);
                if (ok && _connByPlayer.Remove(pid, out var connId))
                {
                    PhoneLinkInfo? info = null;
                    if (_conns.TryGetValue(connId, out var c)) { c.PlayerId = null; info = c.Info; }
                    Raise(() => PlayerGone?.Invoke(pid, info));
                    PortalMarkLeft(info);
                    Reject(connId, RejectReason.Kicked);
                    ClosePhone(connId, "kicked");
                }
                Reply(ok, error: ok ? null : "notPaused");
                break;
            }
            case "settings":
            {
                if (!m.TryGetProperty("settings", out var se)) { Reply(false, error: "missing settings"); break; }
                var requested = CoreJson.Deserialize<GameSettings>(se);
                if (requested is null) { Reply(false, error: "bad settings"); break; }
                var result = s.ChangeSettings(requested);
                _data.SaveSettings(result.Effective);
                // A new hotspot name/password is applied only by network{op:"restartHotspot"}, which the host
                // UI sends after confirming (every phone has to rejoin).
                Reply(true, new { settings = result.Effective, changes = result.Changes, adjusted = result.Adjusted });
                break;
            }
            case "resetSettings":
            {
                var cur = s.Settings;
                // Defaults, but keep the network identity so connected phones are not dropped.
                var def = new GameSettings() with
                {
                    HotspotName = cur.HotspotName, HotspotPassword = cur.HotspotPassword, RoomCode = cur.RoomCode, Uplink = cur.Uplink,
                    // the party setup is remembered between parties (plan 4.7 item 6)
                    PartyCity = cur.PartyCity, PartyGroup = cur.PartyGroup, PartyGroupSpelling = cur.PartyGroupSpelling, NameJokes = cur.NameJokes, PartySetupDone = cur.PartySetupDone,
                    // TMC sign-in goes back to off, but the one-time seed stays used (it must not turn it on again at the next start)
                    TmcAuthSeeded = cur.TmcAuthSeeded, OnlineServiceUrl = cur.OnlineServiceUrl,
                };
                var result = s.ChangeSettings(def);
                _data.SaveSettings(result.Effective);
                Reply(true, new { settings = result.Effective, changes = result.Changes, adjusted = result.Adjusted });
                break;
            }
            case "save":
            {
                var name = DataStore_CleanName(Str(m, "name"));
                if (name is null) { Reply(false, error: "badName"); break; }
                _data.WriteSave(name, s.ToJson(name, indented: true));
                Reply(true, new { name });
                break;
            }
            case "load":
            {
                var json = _data.ReadSave(Str(m, "name") ?? "");
                if (json is null) { Reply(false, error: "notFound"); break; }
                ReplaceSession(Session.FromJson(json, _sessionOptions));
                Reply(true);
                break;
            }
            case "deleteSave": Reply(_data.DeleteSave(Str(m, "name") ?? "")); break;
            case "listSaves": Reply(true, _data.ListSaves()); break;
            // Player history of the live broadcast (plan 4.7 item 4): records of these exact names, or all cleared.
            case "playerHistory":
            {
                var names = m.TryGetProperty("names", out var ns) && ns.ValueKind == JsonValueKind.Array
                    ? ns.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).Take(64).ToList() : [];
                // TMC players also get the online service's record of their employee ID
                var tmcIds = TmcNameMap();
                bool anyTmc = names.Any(n => tmcIds(n) is not null);
                Reply(true, new { players = anyTmc ? _playerHistory.Lookup(names, tmcIds) : _playerHistory.Lookup(names), known = _playerHistory.Count });
                break;
            }
            case "clearPlayerHistory": _playerHistory.Clear(); Reply(true); break;
            case "history": Reply(true, _data.ListHistory()); break;
            case "historyGet":
            {
                var h = _data.ReadHistory(Str(m, "gameId") ?? "");
                Reply(h is not null, h, h is null ? "notFound" : null);
                break;
            }
            case "retake": Reply(s.RequestRetake(Str(m, "giftId"))); break;
            case "giftCrop":
            {
                // Host only: {giftId, use, gameId?}: show the auto-crop (true) or the original (false). Gifts of the
                // current game change live (and its history file if already written); gifts of an earlier game
                // (gameId, or not in the current game) are changed in their history file.
                var gid = Str(m, "giftId");
                bool use = Bool(m, "use") ?? true;
                var gameId = Str(m, "gameId") ?? (gid is null ? null : GameIdOfGift(gid));
                bool ok = gid is not null && (gameId == s.State.GameId && s.State.WhiteElephant?.Gifts.Any(g => g.Id == gid) == true
                    ? s.UseGiftCrop(gid, use)
                    : gameId is not null && UpdateHistoryGift(gameId, gid, g => g.Crop is null ? null : g with { Cropped = use }));
                Reply(ok, error: ok ? null : "noCrop");
                break;
            }
            // Host only: {giftId, hide, gameId?}: hide or show one gift's AI price (current game live, else its history file).
            case "giftPriceHide": Reply(HideGiftPrice(Str(m, "giftId"), Bool(m, "hide") ?? true, Str(m, "gameId"))); break;
            // Host only: retry gift prices after the start-up check failed (and re-run failed lookups).
            case "giftPriceRetry": Reply(RetryPrices(), error: Session.State.WhiteElephant is null ? "noExchange" : null); break;
            case "weCancelTurn": Reply(s.WeCancelTurn()); break;
            case "weSkipCountdown": Reply(s.WeSkipCountdown()); break;
            case "newGame": s.NewGame(); Reply(true); break;
            case "addBots":
            {
                // Raises the player total by `count` (bots fill it; PLAN §3 "Bots").
                int n = Math.Clamp(Int(m, "count") ?? 1, 0, 36);
                int before = s.Players.Count(p => p.IsBot && !p.Left);
                int active = s.Players.Count(p => p.Registered && !p.Left);
                s.ChangeSettings(s.Settings with { TotalPlayers = Math.Clamp(active + n, 1, 36) });
                Reply(true, new { added = s.Players.Count(p => p.IsBot && !p.Left) - before, totalPlayers = s.Settings.TotalPlayers });
                break;
            }
            case "removeBot":
            {
                // Lowers the player total by one and removes this bot (lobby: at once; in a game: marked left).
                int pid = Int(m, "playerId") ?? -1;
                bool isBot = s.Player(pid) is { IsBot: true, Left: false };
                if (isBot && s.Settings.TotalPlayers is { } tp)
                {
                    bool ok = s.RemoveBot(pid);
                    s.ChangeSettings(s.Settings with { TotalPlayers = tp > 1 ? tp - 1 : null });
                    Reply(ok);
                }
                else Reply(isBot && s.RemoveBot(pid));
                break;
            }
            case "botSkill":
            {
                // {playerId, skill: "easy"|"normal"|"hard"|"expert"|null}
                BotSkill? skill = m.TryGetProperty("skill", out var sk) && sk.ValueKind == JsonValueKind.String
                    && Enum.TryParse<BotSkill>(sk.GetString(), ignoreCase: true, out var parsed) ? parsed : null;
                Reply(s.SetBotSkill(Int(m, "playerId") ?? -1, skill));
                break;
            }
            case "stopDemo": Reply(s.StopDemo()); break;
            case "devWe" when _options.Dev:
            {
                // Dev only (added by godot-spine for the game's --autoplay): a white elephant choice on behalf of a
                // player that has no phone (bots). Same rules as the phone's `we` message.
                int pid = Int(m, "playerId") ?? -1;
                string? why = null;
                bool ok = Str(m, "act") switch
                {
                    // A bot has no camera: its unwrap gets a generated stub photo at once (stubPhoto:false to wait for a phone).
                    "unwrap" => s.WeUnwrap(pid) && (Bool(m, "stubPhoto") == false || s.Player(pid) is not { IsBot: true } || StubPhoto(pid)),
                    "steal" => Str(m, "giftId") is { } g && s.WeSteal(pid, g),
                    "jump" => (why = s.WeJump(pid)) is null,
                    "photo" => StubPhoto(pid),
                    _ => false,
                };
                Reply(ok, error: ok ? null : why ?? "notAllowed");
                break;
            }
            case "devWe": Reply(false, error: "devOnly"); break;
            case "getSession": Reply(true, s.GetView()); break;
            case "onlineStatus" or "onlineKey" or "onlineTest": HandleTmcDisplay(cmd, m, (ok, d, e) => Reply(ok, d, e)); break;
            case "network": HandleNetworkCommand(m, Reply); break;
            default: Reply(false, error: "unknownCommand"); break;
        }
    }

    /// <summary>Dev only: a generated placeholder photo for the pending unwrap (or retake), as if a phone sent it.</summary>
    private bool StubPhoto(int byPlayerId)
    {
        var pending = Session.State.WhiteElephant;
        if (pending is null || (pending.Turn != WeTurnState.AwaitingPhoto && pending.RetakeGiftId is null)) return false;
        int n = pending.Gifts.Count + 1;
        using var bmp = new SkiaSharp.SKBitmap(640, 480);
        using (var c = new SkiaSharp.SKCanvas(bmp))
        {
            c.Clear(SkiaSharp.SKColor.FromHsl(n * 47 % 360, 60, 55));
            using var paint = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.White };
            using var font = new SkiaSharp.SKFont { Size = 160 };
            c.DrawText($"#{n}", 320, 300, SkiaSharp.SKTextAlign.Center, font, paint);
        }
        using var img = SkiaSharp.SKImage.FromBitmap(bmp);
        var prepared = Persistence.PhotoStore.Prepare(img.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 80).ToArray());
        if (prepared is null) return false;
        var acc = Session.AcceptPhoto(byPlayerId);
        if (acc is null) return false;
        _photos.Write(acc.GiftId, prepared);
        Cropper?.Enqueue(acc.GiftId, acc.PhotoVersion);
        QueuePrice(acc.GiftId);
        return true;
    }

    private static string? DataStore_CleanName(string? name) => Persistence.DataStore.CleanName(name);

    private void ReplaceSession(Session next)
    {
        Session = next;
        _fb.Clear();
        _connByPlayer.Clear();
        // Re-identify every connected phone in the loaded game by its key.
        foreach (var c in _conns.Values.ToList())
        {
            c.PlayerId = null;
            if (c.Key is null) continue;
            var res = next.Hello(c.Key);
            if (res.Player is null)
            {
                Reject(c.ConnId, res.Rejects.FirstOrDefault(RejectReason.Invalid));
                ClosePhone(c.ConnId, "reload");
                continue;
            }
            BindPlayer(c, res.Player.Id);
            if (c.Tmc is { } tmc) EnsureTmcName(res.Player, tmc);   // TMC phone in a loaded game: its AD name
            SendWelcome(c);
        }
        _lastRevisionPublished = -1;
        _data.SaveSettings(next.Settings);
        RefreshGiftCropMap();
        Raise(() => GameReset?.Invoke());
    }

    private void HandleNetworkCommand(JsonElement m, Action<bool, object?, string?> reply)
    {
        string op = Str(m, "op") ?? "status";
        var st = Session.Settings;
        switch (op)
        {
            case "status": reply(true, NetMessage(Network.Status), null); return;
            case "restartHotspot":
                // After the host confirmed a hotspot name/password change (every phone must rejoin).
                if (Network is PartyElephant.Net.NetworkControl rc)
                    _ = RunNetwork(op, () => rc.RestartHotspotAsync(new HotspotConfig(st.HotspotName, st.HotspotPassword)));
                else _ = RunNetwork(op, () => Network.StartHotspotAsync(new HotspotConfig(st.HotspotName, st.HotspotPassword)));
                break;
            case "useAuto":
                if (Network is not PartyElephant.Net.NetworkControl ac) { reply(false, null, "unavailable"); return; }
                Session.SetProvider(null);
                _ = RunNetwork(op, () => ac.UseAutomaticUplinkAsync());
                break;
            case "adapters":
                if (Network is not PartyElephant.Net.NetworkControl lc) { reply(true, Array.Empty<object>(), null); return; }
                reply(true, lc.ListUpstreamCandidates(), null);
                return;
            case "uninstallSetup":
                if (Network is not PartyElephant.Net.NetworkControl uc) { reply(false, null, "unavailable"); return; }
                _ = RunNetwork(op, () => uc.RunElevatedUninstallAsync());
                break;
            case "startHotspot":
                _ = RunNetwork(op, () => Network.StartHotspotAsync(new HotspotConfig(st.HotspotName, st.HotspotPassword)));
                break;
            case "stopHotspot": _ = RunNetwork(op, () => Network.StopHotspotAsync()); break;
            case "setup": _ = RunNetwork(op, () => Network.RunElevatedSetupAsync()); break;
            case "useAdapter":
            {
                var adapter = Str(m, "adapter");
                if (adapter is null) { reply(false, null, "missing adapter"); return; }
                int? provider = Int(m, "playerId");
                Session.SetProvider(provider);
                if (provider is { } pp && _connByPlayer.TryGetValue(pp, out var pconn) && _conns.TryGetValue(pconn, out var pc))
                    PortalMarkLeft(pc.Info);
                _ = RunNetwork(op, () => Network.UseAdapterUplinkAsync(adapter, provider));
                break;
            }
            // --- network module (PLAN §6 alternative A), additive ---
            case "useLaptop":
                Session.SetProvider(null);
                _ = RunNetwork(op, () => Network.UseLaptopConnectionAsync());
                break;
            case "wifiScan":
                _ = RunNetwork(op, async () =>
                {
                    var networks = await Network.ScanWifiAsync();
                    Post(() => BroadcastDisplays(new { t = "event", name = "wifiNetworks", data = new { networks } }));
                });
                break;
            case "wifiJoin":
            {
                var ssid = Str(m, "ssid");
                if (string.IsNullOrEmpty(ssid)) { reply(false, null, "missing ssid"); return; }
                var password = Str(m, "password");
                Session.SetProvider(null);
                _ = RunNetwork(op, () => Network.JoinWifiAsync(ssid, password));
                break;
            }
            // --- end network module ---
            case "requestUplink":
            {
                // Ask the chosen phone to turn on its hotspot and send `uplink{ssid,password}`.
                if (Int(m, "playerId") is not { } pid || !_connByPlayer.ContainsKey(pid)) { reply(false, null, "notConnected"); return; }
                SendPlayer(pid, new { t = "uplinkReq" });
                break;
            }
            default: reply(false, null, "unknownOp"); return;
        }
        reply(true, null, null);
    }

    /// <summary>Runs a network call off the loop thread; failures are logged and announced to displays.</summary>
    private async Task RunNetwork(string op, Func<Task> call)
    {
        try { await call(); }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "network {Op} failed", op);
            Post(() => BroadcastDisplays(new { t = "event", name = "networkError", data = new { op, error = ErrorKey(ex) } }));
        }
    }

    /// <summary>Translatable key for the display (the exception text goes to the log only).</summary>
    private static string ErrorKey(Exception ex, string fallback = "net.err.unexpected") =>
        (ex as PartyElephant.Net.NetworkOperationException ?? ex.InnerException as PartyElephant.Net.NetworkOperationException)?.ProblemKey
        ?? (ex is OperationCanceledException ? "net.err.cancelled" : fallback);
}
