using System.Collections.Concurrent;
using System.Text.Json;
using PartyElephant.Core;
using PartyElephant.Core.Contracts;
using PartyElephant.Online.Auth;
using PartyElephant.Online.Store;

namespace PartyElephant.Online.Hosting;

/// <summary>One connection's way out (the WebSocket). Thread-safe and non-blocking; messages keep their order.</summary>
public interface IOnlineLink
{
    void Send(string json);
    void Close(string reason);
}

public enum OnlineRole { Phone, Tv }

/// <summary>What the transport knows about a new connection. <see cref="Identity"/>: the sign-in of the request (cookie or
/// <c>?auth=</c>); a phone may also sign in with <c>hello.auth</c>. <see cref="Prefs"/>: that player's stored preferences.</summary>
public sealed record OnlineConnInfo(OnlineRole Role, string? RemoteIp, string? UserAgent, TmcIdentity? Identity = null,
    PlayerPrefs? Prefs = null, bool Banned = false, string? Lang = null);

public sealed partial class OnlineGameHost
{
    private sealed class Conn(string id, IOnlineLink link, OnlineConnInfo info)
    {
        public string Id { get; } = id;
        public IOnlineLink Link { get; } = link;
        public OnlineConnInfo Info { get; } = info;
        public OnlineRole Role = info.Role;
        public TmcIdentity? Identity = info.Identity;
        public PlayerPrefs Prefs = info.Prefs ?? PlayerPrefs.Empty;
        public int? PlayerId;
        /// <summary>A phone watching the TV view instead of playing (<c>watch {on:true}</c>).</summary>
        public bool Watching;
        public JsonElement? LastHello;
        public int LastSeq = int.MinValue;
        public string? LastStateJson;
        public long LastMessageMs;
        public long ConnectedMs;
        /// <summary>TV feed: the minigame | practice whose full views this connection got.</summary>
        public string? TvFullFor;
        /// <summary>The listener's language for host lines (a TV view's <c>?lang=</c> or <c>watch {lang}</c>; null = all).</summary>
        public string? Lang = info.Lang is "en" or "zh-TW" ? info.Lang : null;
        public bool IsTvFeed => Role == OnlineRole.Tv || Watching;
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

    private sealed class ViewTracker
    {
        public string? LastBody;
        public long LastSentMs = -1000;
        public long LastTick = -1;
        public string? FullFor;
    }

    /// <summary>Phone view rate over the WebSocket (as the party's relay): ~20/s; an unchanged view is resent every 500 ms.</summary>
    public const int ViewMs = 50, ViewKeepMs = 500;
    public const int HapticIntervalMs = 66;
    private const int MaxQueuedHaptics = 8;

    /// <summary>Live links (any thread) and connection state (loop thread).</summary>
    private readonly ConcurrentDictionary<string, IOnlineLink> _links = new();
    private readonly Dictionary<string, Conn> _conns = new();
    private readonly Dictionary<int, string> _connByPlayer = new();
    private readonly Dictionary<int, FeedbackTracker> _fb = new();
    private readonly Dictionary<int, ViewTracker> _views = new();
    private int _nextConn;
    private int _tvCount;

    public int ConnectionCount => _links.Count;

    // ------------------------------------------------------------------ transport side (any thread)

    /// <summary>A new connection. Returns its id (null when shutting down: the link is closed).</summary>
    public string? Connect(IOnlineLink link, OnlineConnInfo info)
    {
        if (_shuttingDown) { link.Close("shutdown"); return null; }
        var id = (info.Role == OnlineRole.Tv ? "tv:" : "ws:") + Interlocked.Increment(ref _nextConn);
        _links[id] = link;
        Post(() =>
        {
            var c = new Conn(id, link, info) { ConnectedMs = NowMs, LastMessageMs = NowMs };
            _conns[id] = c;
            if (c.IsTvFeed) StartTvFeed(c);
        });
        return id;
    }

    /// <summary>A message from a connection (any thread). A <c>hello</c> with <c>auth</c> is checked here (off the loop
    /// thread), and the player's stored preferences and ban flag are read.</summary>
    public void OnMessage(string connId, JsonElement message, Func<string?, TmcIdentity?>? validateToken = null)
    {
        var msg = message.Clone();
        string? type = msg.ValueKind == JsonValueKind.Object ? Str(msg, "t") : null;
        TmcIdentity? helloIdentity = null;
        PlayerPrefs? prefs = null;
        bool banned = false;
        if (type == "hello")
        {
            helloIdentity = validateToken?.Invoke(Str(msg, "auth"));
            var empId = helloIdentity?.EmployeeId;
            if (empId is not null)
            {
                try { banned = _store.IsBanned(empId); prefs = _store.GetPrefs(empId); }
                catch (Exception ex) { _log.LogWarning(ex, "player store read failed"); }
            }
        }
        Post(() =>
        {
            if (!_conns.TryGetValue(connId, out var c)) return;
            c.LastMessageMs = NowMs;
            if (msg.ValueKind != JsonValueKind.Object) return;
            try
            {
                if (Str(msg, "t") == "hello") HandleHello(c, msg, helloIdentity, prefs, banned);
                else HandlePhone(c, msg);
            }
            catch (Exception ex) { _log.LogWarning(ex, "bad message from {Conn}", connId); }
        }, urgent: type != "in");   // input is read by the next tick: no wake-up for each packet
    }

    public void OnDisconnected(string connId)
    {
        _links.TryRemove(connId, out _);
        Post(() =>
        {
            if (!_conns.Remove(connId, out var c)) return;
            if (c.IsTvFeed) _tvCount--;
            if (c.PlayerId is { } pid && _connByPlayer.TryGetValue(pid, out var cur) && cur == connId)
            {
                _connByPlayer.Remove(pid);
                Session.SetConnected(pid, false);   // perpetual: out of this round, no pause
            }
        });
    }

    // ------------------------------------------------------------------ sending (loop thread)

    private static string Json(object message) => message is JsonElement el ? el.GetRawText() : JsonSerializer.Serialize(message, CoreJson.Options);

    private void Send(Conn c, object message)
    {
        try { c.Link.Send(Json(message)); }
        catch (Exception ex) { _log.LogWarning(ex, "send to {Conn} failed", c.Id); }
    }

    private void SendRaw(Conn c, string json)
    {
        try { c.Link.Send(json); }
        catch (Exception ex) { _log.LogWarning(ex, "send to {Conn} failed", c.Id); }
    }

    private void SendPlayer(int playerId, object message)
    {
        if (_connByPlayer.TryGetValue(playerId, out var id) && _conns.TryGetValue(id, out var c)) Send(c, message);
    }

    private void BroadcastPhones(object message)
    {
        var json = Json(message);
        foreach (var c in _conns.Values) if (c.PlayerId is not null) SendRaw(c, json);
    }

    private void CloseConn(Conn c, string reason)
    {
        try { c.Link.Close(reason); } catch (Exception) { }
    }

    private void Reject(Conn c, RejectReason reason, string? detail = null) => Send(c, new { t = "reject", reason, detail });

    /// <summary>
    /// A host line to every phone and TV view (any thread), in the listener's language. A listener whose language has no hosts
    /// (the admin's <c>hostLanguages</c>, default zh-TW only) hears the first configured language rather than nothing: an English
    /// phone or browser in a zh-TW-only room still gets the commentary.
    /// </summary>
    public void Say(SayLine line) => Post(() =>
    {
        if (!Settings.VoiceEnabled && line.Clip is not null) line = line with { Clip = null };
        var json = Json(new { t = "say", seat = line.Seat, clip = line.Clip, text = line.Text, ms = line.Ms, lang = line.Lang, cut = line.Cut ? true : (bool?)null, name = string.IsNullOrEmpty(line.Name) ? null : line.Name });
        foreach (var c in _conns.Values)
        {
            if (c.PlayerId is null && !c.IsTvFeed) continue;
            string? lang = c.PlayerId is { } pid && Session.Player(pid) is { } p ? p.Lang : c.Lang;
            if (line.Lang is null || HostsLanguageFor(lang) == line.Lang) SendRaw(c, json);
        }
    });

    /// <summary>The commentary language a listener hears: their own when the hosts speak it, else the first configured one.</summary>
    internal string HostsLanguageFor(string? lang)
    {
        string[] langs = Settings.HostLanguages is { Length: > 0 } l ? l : ["zh-TW"];
        return lang is not null && langs.Contains(lang) ? lang : langs[0];
    }

    // ------------------------------------------------------------------ messages

    private static string? Str(JsonElement m, string name) =>
        m.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool? Bool(JsonElement m, string name) =>
        m.TryGetProperty(name, out var v) ? v.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => null } : null;

    private static int? Int(JsonElement m, string name) =>
        m.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : null;

    private static float Float(JsonElement m, string name) =>
        m.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? (float)v.GetDouble() : 0f;

    private void HandlePhone(Conn c, JsonElement m)
    {
        string? t = Str(m, "t");
        if (t == "watch")
        {
            if (Str(m, "lang") is "en" or "zh-TW") c.Lang = Str(m, "lang");
            HandleWatch(c, Bool(m, "on") ?? true);
            return;
        }
        if (t == "ping")
        {
            // the page's keep-alive (and its round-trip clock)
            if (m.TryGetProperty("at", out var at) && at.ValueKind == JsonValueKind.Number) Send(c, new { t = "pong", at = at.GetDouble() });
            else Send(c, new { t = "pong" });
            return;
        }
        if (c.Role == OnlineRole.Tv) return;               // the TV view only listens
        if (c.PlayerId is not { } pid) return;             // everything else needs a hello first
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
                // Glide's own-glider picture (PROTOCOL "Own-avatar prediction"): the drawn swarm tick and the drawn glider (cm)
                if (m.TryGetProperty("gk", out var gk) && gk.ValueKind == JsonValueKind.Number && Session.CurrentMinigame is PartyElephant.Core.Minigames.GlideAcademy glide)
                    glide.ReportView(pid, (float)gk.GetDouble(), Float(m, "gx") / 100f, Float(m, "gy") / 100f);
                break;
            }
            case "setName":
                // TMC mode: the name is the directory's display name
                if (c.Identity is not null) Reject(c, RejectReason.Locked, "name");
                else if (Session.SetName(pid, Str(m, "name") ?? "") is { } r1) Reject(c, r1, "name");
                SendWelcome(c);
                break;
            case "setAvatar":
            {
                var avatar = Str(m, "avatarId") ?? "";
                if (Session.SetAvatar(pid, avatar) is { } r2) Reject(c, r2, "avatar");
                else SavePrefs(c, new PlayerPrefs(Avatar: avatar));
                SendWelcome(c);
                break;
            }
            case "ready":
                Session.SetReady(pid, Bool(m, "ready") ?? true);
                break;
            case "pick":
            {
                var res = Session.SetPick(pid, Int(m, "paint"), Str(m, "talent"), Bool(m, "ready"), Str(m, "car"));
                if (res is PickResult.Taken or PickResult.Invalid)
                    Send(c, new { t = "toast", key = res == PickResult.Taken ? "toast.pickTaken" : "toast.pickInvalid", args = new { } });
                else if (res == PickResult.Ok)
                    SavePrefs(c, new PlayerPrefs(Car: Str(m, "car"), Paint: Int(m, "paint"), Talent: Str(m, "talent")));
                break;
            }
            case "vis":
                Session.SetVisible(pid, Bool(m, "visible") ?? true);
                break;
            case "quit":
                Session.Quit(pid);
                if (Session.Player(pid) is null) { c.PlayerId = null; _connByPlayer.Remove(pid); }
                Send(c, new { t = "bye", reason = "quit" });
                break;
            case "rejoin":
                Session.Rejoin(pid);
                SendWelcome(c);
                break;
            case "settings":
                Session.SetInSettings(pid, Bool(m, "open") ?? false);
                break;
            case "skipWait":
                if (!Session.SkipSettingsWait(pid)) Send(c, new { t = "toast", key = "settings.skipNotYet", args = new { } });
                break;
            case "gfxAdjust":
                Session.AdjustGraphics(pid);
                break;
            case "gfxReady":
                Session.GraphicsReady(pid);
                break;
            case "prefs":
            {
                var lang = Str(m, "lang");
                if (lang is not null) Session.SetLang(pid, lang);
                if (Bool(m, "vibration") is { } vib) Session.SetVibration(pid, vib);
                SavePrefs(c, new PlayerPrefs(Lang: lang, Gfx: Str(m, "gfx"), VoiceMute: Bool(m, "voiceMute")));
                break;
            }
        }
    }

    /// <summary>Remember a signed-in player's choice (written by the store worker).</summary>
    private void SavePrefs(Conn c, PlayerPrefs patch)
    {
        if (c.Identity is not { } id) return;
        c.Prefs = c.Prefs.Merge(patch.Sanitized());
        StoreWork(() => _store.UpdatePrefs(id.EmployeeId, patch));
    }

    private void HandleHello(Conn c, JsonElement m, TmcIdentity? helloIdentity, PlayerPrefs? prefs, bool banned)
    {
        if (c.Role == OnlineRole.Tv) return;
        if (helloIdentity is not null)
        {
            c.Identity = helloIdentity;
            if (prefs is not null) c.Prefs = prefs;
        }
        else if (c.Identity is not null && c.Identity == c.Info.Identity) banned |= c.Info.Banned; // signed in by cookie at connect
        c.LastHello = m;
        if (_options.RequireTmcAuth && c.Identity is null)
        {
            Reject(c, RejectReason.Invalid, "auth"); // the page shows the sign-in form
            return;
        }
        if (banned)
        {
            Reject(c, RejectReason.Kicked);
            CloseConn(c, "banned");
            return;
        }
        if (c.Watching) { c.Watching = false; StopTvFeed(c); }
        BindHello(c, m);
    }

    private void BindHello(Conn c, JsonElement m)
    {
        var id = c.Identity;
        string? key = id?.PlayerKey ?? Str(m, "playerKey");
        if (string.IsNullOrWhiteSpace(key) || key.Length > 128) { Reject(c, RejectReason.Invalid, "playerKey"); return; }
        if (id is null && key.StartsWith("tmc:", StringComparison.Ordinal)) { Reject(c, RejectReason.Invalid, "playerKey"); return; } // only a sign-in gives a TMC key
        if (c.PlayerId is { } old && _connByPlayer.TryGetValue(old, out var oc) && oc == c.Id) _connByPlayer.Remove(old);

        string? name = id is null ? Str(m, "name") : FitName(id.Name, id.EmployeeId, Session.FindByKey(key)?.Id ?? 0);
        string? avatar = Str(m, "avatarId") ?? c.Prefs.Avatar;
        string? lang = Str(m, "lang") ?? c.Prefs.Lang;
        var res = Session.Hello(key, name, avatar, lang);
        if (res.Player is null)
        {
            var why = res.Rejects.FirstOrDefault(RejectReason.Invalid);
            Reject(c, why);
            CloseConn(c, why.ToString());
            return;
        }
        if (Bool(m, "vibration") is { } vib) Session.SetVibration(res.Player.Id, vib);
        // a signed-in player keeps the directory name (a returning player may have had a fitted variant)
        if (id is not null && res.Player.Name is null && name is not null) Session.SetName(res.Player.Id, name);
        BindPlayer(c, res.Player.Id);
        SendWelcome(c);
        foreach (var r in res.Rejects)
            if (!(id is not null && r is RejectReason.NameTaken or RejectReason.NameTooLong))
                Reject(c, r, r is RejectReason.NameTaken or RejectReason.NameTooLong ? "name" : "avatar");
    }

    /// <summary>
    /// The display name as a player name: the AD displayName, shortened to the name budget only if it is too wide (first word,
    /// then cut), and made unique with the employee number's last digits when another player has it.
    /// </summary>
    internal string FitName(string displayName, string employeeId, int exceptPlayerId)
    {
        string Fit(string s)
        {
            s = NameRules.Clean(s);
            if (NameRules.FitsBudget(s)) return s;
            var first = s.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? s;
            if (NameRules.FitsBudget(first) && first.Length >= 2) return first;
            var e = System.Globalization.StringInfo.GetTextElementEnumerator(s);
            var sb = new System.Text.StringBuilder();
            while (e.MoveNext() && NameRules.FitsBudget(sb + e.GetTextElement())) sb.Append(e.GetTextElement());
            return sb.ToString().TrimEnd();
        }
        var name = Fit(displayName);
        if (name.Length == 0) name = Fit(employeeId);
        if (!Session.IsNameTaken(name, exceptPlayerId)) return name;
        var digits = employeeId.Length > 3 ? employeeId[^3..] : employeeId;
        for (int n = digits.Length; n <= employeeId.Length; n++)
        {
            var suffix = " " + employeeId[^n..];
            var baseName = name;
            while (baseName.Length > 0 && !NameRules.FitsBudget(baseName + suffix)) baseName = baseName[..^1];
            var candidate = (baseName.TrimEnd() + suffix).Trim();
            if (!Session.IsNameTaken(candidate, exceptPlayerId)) return candidate;
        }
        return Fit(employeeId);
    }

    private void BindPlayer(Conn c, int playerId)
    {
        if (_connByPlayer.TryGetValue(playerId, out var other) && other != c.Id && _conns.TryGetValue(other, out var oc))
        {
            oc.PlayerId = null;
            Send(oc, new { t = "bye", reason = "replaced" });
            CloseConn(oc, "replaced");
        }
        _connByPlayer[playerId] = c.Id;
        c.PlayerId = playerId;
        c.LastSeq = int.MinValue;
        c.LastStateJson = null;
        Session.SetConnected(playerId, true);
    }

    /// <summary><c>watch {on}</c>: a phone becomes a spectator (leaves the game; gets the TV feed) or plays again.</summary>
    private void HandleWatch(Conn c, bool on)
    {
        if (c.Role == OnlineRole.Tv || c.Watching == on) return;
        if (on)
        {
            if (c.PlayerId is { } pid)
            {
                Session.Quit(pid);
                _connByPlayer.Remove(pid);
                Session.SetConnected(pid, false);
                c.PlayerId = null;
            }
            c.Watching = true;
            StartTvFeed(c);
        }
        else
        {
            c.Watching = false;
            StopTvFeed(c);
            if (c.LastHello is { } hello) HandleHello(c, hello, null, null, false); // play again (a returning player waits for the next minigame)
        }
    }

    private static readonly object NameUnits = new
    {
        wide = NameRules.WideUnits, space = NameRules.SpaceUnits,
        narrow = NameRules.NarrowUnits, narrowChars = "ijlI.,'`!|:;",
        semi = NameRules.SemiUnits, semiChars = "ftr1-()[]/",
        broad = NameRules.BroadUnits, broadChars = "mwMW",
        capital = NameRules.CapitalUnits, normal = NameRules.NormalUnits,
    };

    private void SendWelcome(Conn c)
    {
        if (c.PlayerId is not { } pid || Session.Player(pid) is not { } p) return;
        if (_fb.TryGetValue(pid, out var fbTr)) fbTr.LastJson = null;
        _views.Remove(pid);
        Send(c, new
        {
            t = "welcome",
            playerId = pid,
            you = Session.GetPlayerView(pid),
            registered = p.Registered,
            canEdit = Session.CanEditIdentity(p),
            taken = Session.TakenAvatars,
            phase = Session.Phase,
            lang = p.Lang,
            room = (string?)null,
            nameBudget = NameRules.Budget,
            nameWidth = p.Name is null ? 0 : NameRules.Width(p.Name),
            nameUnits = NameUnits,
            demo = Session.State.Demo,
            // online additions: the sign-in and the stored preferences (avatar, kart, graphics, voice)
            online = true,
            tmc = c.Identity is { } id ? new { employeeId = id.EmployeeId, name = id.Name } : null,
            prefs = c.Identity is null ? null : c.Prefs,
        });
        c.LastStateJson = null;
        _phonesDirty = true;
    }

    /// <summary>The kart pick opened: signed-in players get their stored colour, talent and car (a taken colour is skipped).</summary>
    private void ApplyPickPrefs()
    {
        foreach (var c in _conns.Values)
        {
            if (c.Identity is null || c.PlayerId is not { } pid || !Session.State.Participants.Contains(pid)) continue;
            var pr = c.Prefs;
            if (pr.Paint is null && pr.Talent is null && pr.Car is null) continue;
            if (Session.SetPick(pid, pr.Paint, pr.Talent, null, pr.Car) is PickResult.Taken or PickResult.Invalid && (pr.Talent is not null || pr.Car is not null))
                Session.SetPick(pid, null, pr.Talent, null, pr.Car);
        }
    }

    /// <summary>Per-phone <c>state</c> (only when it changed).</summary>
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
        var perpetual = view.Perpetual is null ? (JsonElement?)null : JsonSerializer.SerializeToElement(view.Perpetual, CoreJson.Options);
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
                room = (string?)null,
                demo = view.Demo,
                labelStyle = view.Settings.LabelStyle,
                perpetual,
            };
            var json = Json(state);
            if (json != c.LastStateJson)
            {
                c.LastStateJson = json;
                SendRaw(c, PhoneStateClock.Stamp(json, view.PhaseEndsIn)); // + the exact time left (not part of the change check)
            }
        }
    }

    // ------------------------------------------------------------------ feedback + haptics (as the party server)

    private void CollectFeedback()
    {
        var st = Session.State;
        if (Session.CurrentMinigame is null)
        {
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
                Level = fb.Level is { } lv ? MathF.Round(lv * 20f) / 20f : null,
                Detail = fb.Detail is { } dt ? dt.Select(v => MathF.Round(v * 10f) / 10f).ToArray() : null };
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

    private void QueueHaptic(int playerId, string name, float strength)
    {
        if (Session.Player(playerId) is not { IsBot: false, Vibration: true }) return;
        var tr = Tracker(playerId);
        strength = float.IsFinite(strength) ? Math.Clamp(strength, 0f, 1f) : 1f;
        if (tr.Haptics.Count >= MaxQueuedHaptics)
        {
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
            if (!_connByPlayer.TryGetValue(pid, out var connId) || !_conns.TryGetValue(connId, out var c)) { tr.Haptics.Clear(); continue; }
            bool hapticDue = tr.Haptics.Count > 0 && (force || now - tr.LastHapticMs >= HapticIntervalMs);
            tr.CurrentJson ??= tr.Current is null ? null : JsonSerializer.Serialize(tr.Current, CoreJson.Options);
            bool changed = tr.CurrentJson != tr.LastJson && (force || now - tr.LastSentMs >= 50);
            if (!hapticDue && !changed) continue;
            var f = tr.Current;
            (string Name, float Strength)? h = hapticDue ? tr.Haptics.Dequeue() : null;
            Send(c, new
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

    /// <summary>Per-player live views (Sizzle's <c>sz</c>, the kart games' <c>view</c>), ~20/s; the first per connection and
    /// minigame is "full" (constant data). An unchanged view is resent only every <see cref="ViewKeepMs"/>.</summary>
    private void FlushViews(long now, bool force)
    {
        if (Session.CurrentMinigame is null) { _views.Clear(); return; }
        foreach (var id in Session.State.Participants)
        {
            if (!_connByPlayer.TryGetValue(id, out var connId) || !_conns.TryGetValue(connId, out var c)) continue;
            if (!_views.TryGetValue(id, out var tr)) _views[id] = tr = new ViewTracker();
            if (!force && now - tr.LastSentMs < ViewMs) continue;
            var probe = Session.PhoneView(id, false);
            if (probe is not { } v) continue;
            string key = connId + "|" + v.MinigameId + "|" + v.Practice;
            bool full = tr.FullFor != key || v.Tick < tr.LastTick;
            if (full && Session.PhoneView(id, true) is { } fv) v = fv;
            string body;
            try { body = JsonSerializer.Serialize(v.View, v.View.GetType(), CoreJson.Options); }
            catch (Exception ex) { _log.LogWarning(ex, "phone view serialize failed"); continue; }
            if (!full && body == tr.LastBody && now - tr.LastSentMs < ViewKeepMs) continue;
            if (body.Length < 2 || body[0] != '{') continue;
            string t = v.MinigameId == "sizzle" ? "sz" : "view";
            SendRaw(c, $"{{\"t\":\"{t}\",\"k\":{v.Tick}{(body.Length > 2 ? "," : "")}{body[1..]}");
            tr.LastBody = body;
            tr.LastSentMs = now;
            tr.LastTick = v.Tick;
            if (full) tr.FullFor = key;
        }
    }

    // ------------------------------------------------------------------ events → phones

    private static int? IntProp(JsonElement el, string name) =>
        el.ValueKind == JsonValueKind.Object && el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : null;

    private static string? StrProp(JsonElement el, string name) =>
        el.ValueKind == JsonValueKind.Object && el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private void HandleEventForPhones(string name, JsonElement data)
    {
        switch (name)
        {
            case "phase" when StrProp(data, "phase") == "playing":
                foreach (var id in Session.State.Participants) QueueHaptic(id, Haptics.Go, 1f);
                break;
            case "roundResults":
                if (data.ValueKind == JsonValueKind.Object && data.TryGetProperty("placements", out var pl))
                    foreach (var p in pl.EnumerateArray())
                        if (p.GetProperty("place").GetInt32() == 1) QueueHaptic(p.GetProperty("playerId").GetInt32(), Haptics.Win, 1f);
                break;
            case "ready":
                if (IntProp(data, "playerId") is { } rid) QueueHaptic(rid, Haptics.Tap, 0.5f);
                break;
            case "settingsTimeout":
                if (IntProp(data, "playerId") is { } toId) SendPlayer(toId, new { t = "toast", key = "settings.timeoutToast", args = new { } });
                break;
            case "settingsSkipped":
            {
                string by = IntProp(data, "by") is { } byId && Session.Player(byId)?.Name is { } n ? n : "";
                if (data.TryGetProperty("playerIds", out var ids))
                    foreach (var id in ids.EnumerateArray())
                        SendPlayer(id.GetInt32(), new { t = "toast", key = by.Length > 0 ? "settings.skippedToast" : "settings.hostSkippedToast", args = new { name = by } });
                break;
            }
            case "settingsOpened" when data.TryGetProperty("budgetSpent", out var bs) && bs.ValueKind == JsonValueKind.True:
                if (IntProp(data, "playerId") is { } bsId) SendPlayer(bsId, new { t = "toast", key = "settings.budgetToast", args = new { } });
                break;
            case "playerKicked":
                if (IntProp(data, "playerId") is { } kid && _connByPlayer.TryGetValue(kid, out var kc) && _conns.TryGetValue(kc, out var kconn))
                {
                    Reject(kconn, RejectReason.Kicked);
                    CloseConn(kconn, "kicked");
                }
                break;
        }
    }
}
