using System.Text.Json;
using PartyElephant.Core;
using PartyElephant.Core.Contracts;
using PartyElephant.Server.Contracts;
using PartyElephant.Server.Persistence;

using SessionOptions = PartyElephant.Core.SessionOptions;

namespace PartyElephant.Server.Game;

public sealed partial class GameHost
{
    private sealed class PhoneConn(string connId, PhoneLinkInfo info)
    {
        public string ConnId { get; } = connId;
        public PhoneLinkInfo Info { get; } = info;
        public string? Key;
        /// <summary>hello `client` is not "browser": the page runs in the OS Wi-Fi sign-in popup (or did not say).</summary>
        public bool Popup;
        public int? PlayerId;
        public int LastSeq = int.MinValue;
        public string? LastStateJson;
        public string? LastWeJson;
        public readonly Dictionary<string, Upload> Uploads = new();
        // TMC mode (GameHost.Tmc.cs)
        /// <summary>Told to sign in (`tmcNeeded`); its hello waits in <see cref="PendingHello"/>.</summary>
        public bool AwaitingTmc;
        public JsonElement? PendingHello;
        /// <summary>The signed-in TMC identity of this phone (null = not a TMC phone).</summary>
        public PartyElephant.Server.Online.TmcIdentity? Tmc;
        public bool SigninBusy;
        public readonly List<long> SigninAt = [];
    }

    private sealed class Upload
    {
        public int NextSeq;
        public int Bytes;
        public readonly List<string> Chunks = [];
    }

    private sealed class FeedbackTracker
    {
        public string? LastJson;
        public string? CurrentJson;
        public PhoneFeedback? Current;
        public long LastSentMs = -1000;
        public long LastHapticMs = -1000;
        public readonly Queue<(string Name, float Strength)> Haptics = new();
    }

    /// <summary>Live phone view of a minigame (Sizzle: the player's own pan, PROTOCOL "Phone views").</summary>
    private sealed class ViewTracker
    {
        public string? LastBody;
        public long LastSentMs = -1000;
        public long LastTick = -1;
        /// <summary>conn | minigame | practice that last got the "full" message (constant data, sent reliably).</summary>
        public string? FullFor;
    }

    /// <summary>Phone view rate: direct data channel ~30/s (unreliable, latest wins), relay / dev socket ~20/s.</summary>
    public const int ViewDirectMs = 33, ViewRelayMs = 50;
    /// <summary>An unchanged view (cube at rest, game paused) is resent only this often.</summary>
    public const int ViewKeepMs = 500;

    private readonly Dictionary<int, ViewTracker> _views = new();

    /// <summary>At most one haptic per this many ms per phone (~15/s).</summary>
    public const int HapticIntervalMs = 66;
    private const int MaxQueuedHaptics = 8;
    private const int PhotoChunkChars = 48 * 1024;

    private readonly Dictionary<string, PhoneConn> _conns = new();
    private readonly Dictionary<int, string> _connByPlayer = new();
    private readonly Dictionary<int, FeedbackTracker> _fb = new();

    // ------------------------------------------------------------------ IPhoneLinkSink (any thread)

    public void OnConnected(string connId, PhoneLinkInfo info)
    {
        _live[connId] = 0;
        if (_shuttingDown) { CloseLive(connId, "shutdown"); return; }
        Post(() => _conns[connId] = new PhoneConn(connId, info));
    }

    public void OnMessage(string connId, JsonElement message)
    {
        var msg = message.Clone();
        Post(() =>
        {
            if (!_conns.TryGetValue(connId, out var c)) return;
            try { HandlePhone(c, msg); }
            catch (Exception ex) { _log.LogWarning(ex, "bad phone message from {Conn}", connId); }
        });
    }

    public void OnDisconnected(string connId) => PostDisconnect(connId, () =>
    {
        if (!_conns.Remove(connId, out var c)) return;
        if (c.PlayerId is { } pid && _connByPlayer.TryGetValue(pid, out var cur) && cur == connId)
        {
            _connByPlayer.Remove(pid);
            Session.SetConnected(pid, false);
        }
        PortalMarkGoneIfLast(c);
    });

    // ------------------------------------------------------------------ sending

    private IPhoneTransport? TransportFor(string connId) => Transports.FirstOrDefault(t => t.Owns(connId));

    /// <summary>Send to one phone. Messages are pre-serialized with CoreJson (camelCase, string enums) as a JsonElement.</summary>
    private void SendPhone(string connId, object message)
    {
        var t = TransportFor(connId);
        if (t is null) return;
        try { t.Send(connId, JsonSerializer.SerializeToElement(message, CoreJson.Options)); }
        catch (Exception ex) { _log.LogWarning(ex, "send to {Conn} failed", connId); }
    }

    private void SendPlayer(int playerId, object message)
    {
        if (_connByPlayer.TryGetValue(playerId, out var connId)) SendPhone(connId, message);
    }

    private void BroadcastPhones(object message)
    {
        var el = JsonSerializer.SerializeToElement(message, CoreJson.Options);
        foreach (var c in _conns.Values)
            if (c.PlayerId is not null) TransportFor(c.ConnId)?.Send(c.ConnId, el);
    }

    private void ClosePhone(string connId, string reason)
    {
        try { TransportFor(connId)?.Close(connId, reason); } catch (Exception) { }
    }

    private void Reject(string connId, RejectReason reason, string? detail = null) =>
        SendPhone(connId, new { t = "reject", reason, detail });

    // ------------------------------------------------------------------ messages

    private static string? Str(JsonElement m, string name) =>
        m.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool? Bool(JsonElement m, string name) =>
        m.TryGetProperty(name, out var v) ? v.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => null } : null;

    private static int? Int(JsonElement m, string name) =>
        m.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : null;

    private static float Float(JsonElement m, string name) =>
        m.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? (float)v.GetDouble() : 0f;

    private void HandlePhone(PhoneConn c, JsonElement m)
    {
        string? t = Str(m, "t");
        if (t == "hello") { HandleHello(c, m); return; }
        if (t == "tmcSignin") { HandleTmcSignin(c, m); return; }
        if (c.PlayerId is not { } pid) return; // everything else needs a hello first
        switch (t)
        {
            case "in":
            {
                int seq = Int(m, "seq") ?? 0;
                if (seq <= c.LastSeq && c.LastSeq - seq < 10_000) return; // stale/out of order
                c.LastSeq = seq;
                float Clamp(float v) => float.IsFinite(v) ? Math.Clamp(v, -1f, 1f) : 0f;
                var input = new PlayerInput(Clamp(Float(m, "sx")), Clamp(Float(m, "sy")), (Buttons)(uint)(Int(m, "b") ?? 0),
                    Clamp(Float(m, "tx")), Clamp(Float(m, "ty")), Math.Max(0f, float.IsFinite(Float(m, "f")) ? Float(m, "f") : 0f), seq);
                Session.SetInput(pid, input);
                break;
            }
            case "setName":
                if (c.Tmc is not null || EmployeeIdOf(Session.Player(pid)) is not null) { SendWelcome(c); break; }   // TMC: the AD name, never typed
                if (Session.SetName(pid, Str(m, "name") ?? "") is { } r1) Reject(c.ConnId, r1, "name");
                SendWelcome(c);
                break;
            case "setAvatar":
                if (Session.SetAvatar(pid, Str(m, "avatarId") ?? "") is { } r2) Reject(c.ConnId, r2, "avatar");
                SendWelcome(c);
                break;
            case "ready":
                Session.SetReady(pid, Bool(m, "ready") ?? true);
                break;
            case "pick":
            {
                // kart pick (phase "pick"): colour and/or talent and/or car and/or ready; a refused colour (taken by someone else) is told with a toast
                var res = Session.SetPick(pid, Int(m, "paint"), Str(m, "talent"), Bool(m, "ready"), Str(m, "car"));
                if (res is PickResult.Taken or PickResult.Invalid)
                    SendPhone(c.ConnId, new { t = "toast", key = res == PickResult.Taken ? "toast.pickTaken" : "toast.pickInvalid", args = new { } });
                break;
            }
            case "vis":
                Session.SetVisible(pid, Bool(m, "visible") ?? true);
                break;
            case "quit":
                Session.Quit(pid);
                { var info = c.Info; Raise(() => PlayerGone?.Invoke(pid, info)); }
                if (Session.Player(pid) is null) { c.PlayerId = null; _connByPlayer.Remove(pid); }
                SendPhone(c.ConnId, new { t = "bye", reason = "quit" });
                break;
            case "rejoin":
                Session.Rejoin(pid);
                SendWelcome(c);
                break;
            case "claim":
                if (Int(m, "playerId") is { } target && Session.Claim(pid, target) is { } claimed)
                {
                    _connByPlayer.Remove(pid);
                    BindPlayer(c, claimed.Id);
                    SendWelcome(c);
                    PortalMarkJoined(c);
                }
                else Reject(c.ConnId, RejectReason.Invalid, "claim");
                break;
            case "we" when Str(m, "act") == "jump":
            {
                // First request received wins; everyone after gets a reason.
                var why = Session.WeJump(pid);
                SendPhone(c.ConnId, new { t = "weJump", ok = why is null, reason = why });
                break;
            }
            case "we":
            {
                bool ok = Str(m, "act") switch
                {
                    "unwrap" => Session.WeUnwrap(pid),
                    "steal" => Str(m, "giftId") is { } g && Session.WeSteal(pid, g),
                    _ => false,
                };
                if (!ok) SendPhone(c.ConnId, new { t = "toast", key = "toast.weNotAllowed", args = new { } });
                break;
            }
            case "photo":
                HandlePhotoChunk(c, pid, m);
                break;
            case "getPhoto":
                SendPhotoTo(c.ConnId, Str(m, "giftId"), Str(m, "size") != "full", Bool(m, "crop"));
                break;
            case "uplink":
            {
                var ssid = Str(m, "ssid");
                var pw = Str(m, "password");
                if (string.IsNullOrEmpty(ssid)) break;
                Session.SetProvider(pid);
                PortalMarkLeft(c.Info); // the provider leaves the game Wi-Fi: never "joined" on the portal
                _ = RunNetwork("uplink", () => Network.UsePhoneUplinkAsync(pid, ssid, pw ?? ""));
                break;
            }
            case "settings":
                // the phone's settings sheet opened / closed: during a minigame's countdown or run it pauses everyone
                Session.SetInSettings(pid, Bool(m, "open") ?? false);
                break;
            case "skipWait":
                // "Don't wait": another player ends a settings pause that has lasted long enough
                if (!Session.SkipSettingsWait(pid)) SendPhone(c.ConnId, new { t = "toast", key = "settings.skipNotYet", args = new { } });
                break;
            case "gfxAdjust":
                // Graphics or Resolution changed: while a kart game is paused, this player holds it until `gfxReady` (≤ 60 s per pause)
                Session.AdjustGraphics(pid);
                break;
            case "gfxReady":
                Session.GraphicsReady(pid);
                break;
            case "prefs":
                if (Str(m, "lang") is { } lang) Session.SetLang(pid, lang);
                if (Bool(m, "vibration") is { } vib) Session.SetVibration(pid, vib);
                break;
        }
    }

    private void HandleHello(PhoneConn c, JsonElement m)
    {
        var key = Str(m, "playerKey");
        if (string.IsNullOrWhiteSpace(key) || key.Length > 128) { Reject(c.ConnId, RejectReason.Invalid, "playerKey"); return; }
        if (c.PlayerId is { } old && _connByPlayer.TryGetValue(old, out var oc) && oc == c.ConnId) _connByPlayer.Remove(old);
        c.Key = key;
        c.Popup = Str(m, "client") != "browser";
        _log.LogInformation("Phone hello from {Ip}: client={Client}, popup={Popup}, ua={Ua}", c.Info?.RemoteIp, Str(m, "client"), c.Popup, Str(m, "ua"));
        // TMC mode: a signed-in phone plays as "tmc:" + employee ID; one without a valid token signs in first (GameHost.Tmc.cs)
        PartyElephant.Server.Online.TmcIdentity? tmc = null;
        string helloKey = key;
        c.Tmc = null;
        if (Session.Settings.RequireTmcAuth)
        {
            if (TmcHello(c, key, m) is not { } th)
            {
                // asked to sign in: a not-yet-registered player this phone held is let go (as on a disconnect)
                if (c.PlayerId is { } held) { c.PlayerId = null; if (!_connByPlayer.ContainsKey(held)) Session.SetConnected(held, false); }
                return;
            }
            (helloKey, tmc) = th;
            c.Key = helloKey;
        }
        c.AwaitingTmc = false;
        c.PendingHello = null;
        var res = tmc is null ? Session.Hello(key, Str(m, "name"), Str(m, "avatarId"), Str(m, "lang")) : Session.Hello(helloKey, null, null, Str(m, "lang"));
        if (res.Player is null)
        {
            Reject(c.ConnId, res.Rejects.FirstOrDefault(RejectReason.Invalid));
            ClosePhone(c.ConnId, res.Rejects.FirstOrDefault().ToString());
            return;
        }
        if (Bool(m, "vibration") is { } vib) Session.SetVibration(res.Player.Id, vib);
        BindPlayer(c, res.Player.Id);
        if (tmc is not null) AfterTmcHello(c, res.Player, tmc, key);
        SendWelcome(c);
        PortalMarkJoined(c);
        foreach (var r in res.Rejects) Reject(c.ConnId, r, r is RejectReason.NameTaken or RejectReason.NameTooLong ? "name" : "avatar");
    }

    private void BindPlayer(PhoneConn c, int playerId)
    {
        if (_connByPlayer.TryGetValue(playerId, out var other) && other != c.ConnId)
        {
            if (_conns.TryGetValue(other, out var oc)) oc.PlayerId = null;
            SendPhone(other, new { t = "bye", reason = "replaced" });
            ClosePhone(other, "replaced");
        }
        _connByPlayer[playerId] = c.ConnId;
        c.PlayerId = playerId;
        c.LastSeq = int.MinValue;
        c.LastStateJson = null;
        c.LastWeJson = null;
        Session.SetConnected(playerId, true);
        var linkInfo = c.Info;
        Raise(() => PlayerLinked?.Invoke(playerId, linkInfo));
    }

    /// <summary>The width table of NameRules.Width, for the phone's live "room left" display.</summary>
    private static readonly object NameUnits = new
    {
        wide = NameRules.WideUnits, space = NameRules.SpaceUnits,
        narrow = NameRules.NarrowUnits, narrowChars = "ijlI.,'`!|:;",
        semi = NameRules.SemiUnits, semiChars = "ftr1-()[]/",
        broad = NameRules.BroadUnits, broadChars = "mwMW",
        capital = NameRules.CapitalUnits, normal = NameRules.NormalUnits,
    };

    private void SendWelcome(PhoneConn c)
    {
        if (c.PlayerId is not { } pid || Session.Player(pid) is not { } p) return;
        // a (re)connected phone has no minigame feedback yet: make the next feedback pass resend the current one
        // (cooldown rings, progress, state) instead of waiting for it to change
        if (_fb.TryGetValue(pid, out var fbTr)) fbTr.LastJson = null;
        _views.Remove(pid);   // and the live view starts over with a full (geometry) message
        SendPhone(c.ConnId, new
        {
            t = "welcome",
            playerId = pid,
            you = Session.GetPlayerView(pid),
            registered = p.Registered,
            canEdit = Session.CanEditIdentity(p),
            taken = Session.TakenAvatars,
            phase = Session.Phase,
            lang = p.Lang,
            room = Session.Settings.RoomCode,
            // Name width budget (PLAN §3 "Name length"): the phone can show the remaining room while typing.
            nameBudget = NameRules.Budget,
            nameWidth = p.Name is null ? 0 : NameRules.Width(p.Name),
            nameUnits = NameUnits,
            demo = Session.State.Demo,
            tmc = c.Tmc is not null || EmployeeIdOf(p) is not null ? true : (bool?)null,   // TMC mode: the name is the AD name (no name box)
        });
        c.LastStateJson = null;
        _phonesDirty = true;
    }

    /// <summary>Per-phone `state` (only when it changed) and `we` (on change).</summary>
    private void PushPhoneStates()
    {
        if (_conns.Count == 0) return;
        var view = Session.GetView();
        var players = JsonSerializer.SerializeToElement(view.Players, CoreJson.Options);
        var minigame = view.Minigame is null ? (object?)null : new
        {
            view.Minigame.Id, view.Minigame.NameZh, view.Minigame.NameEn, view.Minigame.Layout, view.Minigame.Controls,
            view.Minigame.NeedsMotion, view.Minigame.MinPlayers, view.Minigame.MaxPlayers, rulesKey = view.RulesKey,
        };
        string? weJson = view.WhiteElephant is null ? null : JsonSerializer.Serialize(view.WhiteElephant, CoreJson.Options);
        JsonElement? weEl = weJson is null ? null : JsonDocument.Parse(weJson).RootElement.Clone();

        foreach (var c in _conns.Values)
        {
            if (c.PlayerId is not { } pid || Session.Player(pid) is not { } p) continue;
            var you = view.Players.FirstOrDefault(x => x.Id == pid) ?? Session.GetPlayerView(pid);
            var state = new
            {
                t = "state",
                phase = view.Phase,
                you,
                registered = p.Registered,
                canEdit = Session.CanEditIdentity(p),
                playing = you?.Playing ?? false,
                players,
                minigame,
                paused = view.Paused,
                pauseReason = view.PauseReasons.FirstOrDefault()?.Reason,
                pauseReasons = view.PauseReasons,
                resumeIn = view.ResumeIn is { } r ? Math.Ceiling(r) : (double?)null,
                round = view.Round,
                rounds = view.Rounds,
                lastRound = view.LastRound,
                phaseEndsIn = view.PhaseEndsIn is { } e ? Math.Ceiling(e) : (double?)null,
                lastResults = view.Phase == Phase.RoundResults ? view.LastResults : null,
                taken = view.TakenAvatars,
                room = view.Settings.RoomCode,
                demo = view.Demo,
                labelStyle = view.Settings.LabelStyle,
            };
            var el = JsonSerializer.SerializeToElement(state, CoreJson.Options);
            var json = el.GetRawText();
            if (json != c.LastStateJson)
            {
                c.LastStateJson = json;
                // + the exact time left (not part of the change check: it changes every tick)
                var stamped = view.PhaseEndsIn is null ? el : JsonDocument.Parse(PhoneStateClock.Stamp(json, view.PhaseEndsIn)).RootElement.Clone();
                TransportFor(c.ConnId)?.Send(c.ConnId, stamped);
            }
            if (weEl is not null && weJson != c.LastWeJson)
            {
                c.LastWeJson = weJson;
                SendPhone(c.ConnId, new { t = "we", view = weEl });
            }
        }
    }

    // ------------------------------------------------------------------ feedback + haptics

    private void CollectFeedback()
    {
        var st = Session.State;
        if (Session.CurrentMinigame is null)
        {
            // No minigame running: clear the phones' minigame cues once (an fb with no fields means "clear").
            foreach (var tr in _fb.Values) if (tr.Current is not null) { tr.Current = null; tr.CurrentJson = null; tr.LastJson = "stale"; }
            return;
        }
        foreach (var id in st.Participants)
        {
            if (!_connByPlayer.ContainsKey(id)) continue;
            var fb = Session.Feedback(id);
            if (fb is null) continue;
            var tr = Tracker(id);
            var core = fb with { Vibrate = false, Haptic = null, HapticStrength = 1f, Progress = fb.Progress is { } pr ? MathF.Round(pr, 2) : null,
                Level = fb.Level is { } lv ? MathF.Round(lv * 20f) / 20f : null,   // 0.05 steps: changes ≤ ~20/s
                Detail = fb.Detail is { } dt ? dt.Select(v => MathF.Round(v * 10f) / 10f).ToArray() : null };
            // records compare lists by reference: compare Detail by content so an unchanged picture isn't resent
            bool same = tr.Current is { } cur && Equals(core with { Detail = null }, cur with { Detail = null })
                && (core.Detail is null ? cur.Detail is null : cur.Detail is not null && core.Detail.SequenceEqual(cur.Detail));
            if (!same)
            {
                tr.Current = core;
                tr.CurrentJson = null;
            }
            string? h = fb.Haptic ?? (fb.Vibrate ? Haptics.Tap : null);
            if (h is not null) QueueHaptic(id, h, fb.HapticStrength);
        }
    }

    private FeedbackTracker Tracker(int playerId)
    {
        if (!_fb.TryGetValue(playerId, out var tr)) _fb[playerId] = tr = new FeedbackTracker();
        return tr;
    }

    /// <summary>Queue a one-shot haptic for a phone (dropped if the player turned vibration off).</summary>
    public void QueueHaptic(int playerId, string name, float strength)
    {
        if (Session.Player(playerId) is not { IsBot: false, Vibration: true }) return;
        var tr = Tracker(playerId);
        strength = float.IsFinite(strength) ? Math.Clamp(strength, 0f, 1f) : 1f;
        if (tr.Haptics.Count >= MaxQueuedHaptics)
        {
            // Never silently lose the cue: merge into the last queued one, keeping the stronger.
            var arr = tr.Haptics.ToArray();
            tr.Haptics.Clear();
            for (int i = 0; i < arr.Length - 1; i++) tr.Haptics.Enqueue(arr[i]);
            var last = arr[^1];
            tr.Haptics.Enqueue(strength >= last.Strength ? (name, strength) : last);
            return;
        }
        tr.Haptics.Enqueue((name, strength));
    }

    private void FlushFeedback(long now, bool force)
    {
        foreach (var (pid, tr) in _fb)
        {
            if (!_connByPlayer.TryGetValue(pid, out var connId)) { tr.Haptics.Clear(); continue; }
            bool hapticDue = tr.Haptics.Count > 0 && (force || now - tr.LastHapticMs >= HapticIntervalMs);
            tr.CurrentJson ??= tr.Current is null ? null : JsonSerializer.Serialize(tr.Current, CoreJson.Options);
            bool changed = tr.CurrentJson != tr.LastJson && (force || now - tr.LastSentMs >= 50);
            if (!hapticDue && !changed) continue;
            var f = tr.Current;
            (string Name, float Strength)? h = hapticDue ? tr.Haptics.Dequeue() : null;
            SendPhone(connId, new
            {
                t = "fb",
                state = f?.State, progress = f?.Progress, lives = f?.Lives, hint = f?.Hint,
                level = f?.Level, detail = f?.Detail,
                haptic = h?.Name, strength = h?.Strength,
            });
            tr.LastJson = tr.CurrentJson;
            tr.LastSentMs = now;
            if (h is not null) tr.LastHapticMs = now;
        }
    }

    /// <summary>
    /// Per-player live views (`sz` for Sizzle Cube): each participant's phone gets only its own part of the scene,
    /// ~30/s on the direct data channel (unreliable: a late packet is simply superseded) and ~20/s on the relay or
    /// the dev socket. The first message for a connection and minigame is "full" (adds the constant data) and goes
    /// reliably. An unchanged view is resent only every <see cref="ViewKeepMs"/>.
    /// </summary>
    private void FlushViews(long now, bool force)
    {
        if (Session.CurrentMinigame is null) { _views.Clear(); return; }
        foreach (var id in Session.State.Participants)
        {
            if (!_connByPlayer.TryGetValue(id, out var connId) || !_conns.TryGetValue(connId, out var c)) continue;
            if (!_views.TryGetValue(id, out var tr)) _views[id] = tr = new ViewTracker();
            bool direct = c.Info.Kind == "webrtc";
            if (!force && now - tr.LastSentMs < (direct ? ViewDirectMs : ViewRelayMs)) continue;
            var probe = Session.PhoneView(id, false);
            if (probe is not { } v) continue;
            string key = connId + "|" + v.MinigameId + "|" + v.Practice;
            bool full = tr.FullFor != key || v.Tick < tr.LastTick;   // new connection, new game, or the sim restarted
            if (full && Session.PhoneView(id, true) is { } fv) v = fv;
            string body;
            try { body = JsonSerializer.Serialize(v.View, v.View.GetType(), CoreJson.Options); }
            catch (Exception ex) { _log.LogWarning(ex, "phone view serialize failed"); continue; }
            if (!full && body == tr.LastBody && now - tr.LastSentMs < ViewKeepMs) continue;
            if (body.Length < 2 || body[0] != '{') continue;
            string t = v.MinigameId == "sizzle" ? "sz" : "view";
            var msg = JsonDocument.Parse($"{{\"t\":\"{t}\",\"k\":{v.Tick}{(body.Length > 2 ? "," : "")}{body[1..]}").RootElement.Clone();
            var transport = TransportFor(connId);
            if (transport is null) continue;
            try
            {
                if (full) transport.Send(connId, msg);
                else transport.SendUnreliable(connId, msg);
            }
            catch (Exception ex) { _log.LogWarning(ex, "view to {Conn} failed", connId); continue; }
            tr.LastBody = body;
            tr.LastSentMs = now;
            tr.LastTick = v.Tick;
            if (full) tr.FullFor = key;
        }
    }

    // ------------------------------------------------------------------ photos

    private void HandlePhotoChunk(PhoneConn c, int pid, JsonElement m)
    {
        var upId = Str(m, "upId");
        var data = Str(m, "data");
        int seq = Int(m, "seq") ?? -1;
        bool last = Bool(m, "last") ?? false;
        if (string.IsNullOrEmpty(upId) || upId.Length > 64 || data is null) return;
        if (!c.Uploads.TryGetValue(upId, out var up))
        {
            if (c.Uploads.Count >= 4) c.Uploads.Clear();
            c.Uploads[upId] = up = new Upload();
        }
        if (seq != up.NextSeq || data.Length > PhotoChunkChars * 2)
        {
            c.Uploads.Remove(upId);
            SendPhone(c.ConnId, new { t = "photoAck", upId, ok = false, error = "sequence" });
            return;
        }
        up.NextSeq++;
        up.Bytes += data.Length;
        up.Chunks.Add(data);
        if (up.Bytes > PhotoStore.MaxUploadBytes * 4 / 3 + 1024)
        {
            c.Uploads.Remove(upId);
            SendPhone(c.ConnId, new { t = "photoAck", upId, ok = false, error = "tooLarge" });
            return;
        }
        if (!last) return;
        c.Uploads.Remove(upId);
        string b64 = string.Concat(up.Chunks);
        string connId = c.ConnId;
        Task.Run(() =>
        {
            PreparedPhoto? prepared = null;
            try { prepared = PhotoStore.Prepare(Convert.FromBase64String(b64)); }
            catch (Exception ex) { _log.LogWarning(ex, "photo decode failed"); }
            Post(() => CompletePhoto(connId, pid, upId, prepared));
        });
    }

    private void CompletePhoto(string connId, int pid, string upId, PreparedPhoto? prepared)
    {
        if (prepared is null) { SendPhone(connId, new { t = "photoAck", upId, ok = false, error = "notAnImage" }); return; }
        var acc = Session.AcceptPhoto(pid);
        if (acc is null) { SendPhone(connId, new { t = "photoAck", upId, ok = false, error = "notWanted" }); return; }
        try { _photos.Write(acc.GiftId, prepared); Cropper?.Enqueue(acc.GiftId, acc.PhotoVersion); QueuePrice(acc.GiftId); }
        catch (Exception ex) { _log.LogError(ex, "photo write failed"); }
        SendPhone(connId, new { t = "photoAck", upId, ok = true, giftId = acc.GiftId, retake = acc.Retake });
    }

    private void SendPhotoTo(string connId, string? giftId, bool thumb, bool? crop = null)
    {
        if (giftId is null || !DataStore.IsSafeId(giftId)) return;
        string size = thumb ? "thumb" : "full";
        bool cropped = crop ?? GiftUsesCrop(giftId);
        Task.Run(() =>
        {
            var bytes = _photos.Read(giftId, thumb, cropped);
            if (bytes is null) { Post(() => SendPhone(connId, new { t = "photo", giftId, size, seq = 0, last = true, data = "", missing = true })); return; }
            var b64 = Convert.ToBase64String(bytes);
            var chunks = new List<string>();
            for (int i = 0; i < b64.Length; i += PhotoChunkChars) chunks.Add(b64.Substring(i, Math.Min(PhotoChunkChars, b64.Length - i)));
            Post(() =>
            {
                for (int i = 0; i < chunks.Count; i++)
                    SendPhone(connId, new { t = "photo", giftId, size, seq = i, last = i == chunks.Count - 1, data = chunks[i] });
            });
        });
    }
}
