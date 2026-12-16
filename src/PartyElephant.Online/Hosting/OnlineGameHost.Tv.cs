using System.Text;
using System.Text.Json;
using PartyElephant.Core;
using PartyElephant.Core.Contracts;

namespace PartyElephant.Online.Hosting;

/// <summary>
/// The browser TV view's feed (contract "WebSocket", <c>?role=tv</c>, and phones that sent <c>watch {on:true}</c>). Every message is
/// <c>{t:'tv', kind, ...}</c>:
/// <list type="bullet">
/// <item><c>session</c> <c>{view}</c>: the SessionView (≤ 10/s, on change; settings without party secrets), with
///   <c>view.perpetual</c> (rotation, minigames, standings).</item>
/// <item><c>standings</c> <c>{rotation, standings}</c>: the rotation's ranking, when it changed.</item>
/// <item><c>frame</c> <c>{game, k, practice, final?, data}</c>: the minigame's TV frame (all players; what the Godot TV gets), ~20/s.</item>
/// <item><c>views</c> <c>{game, k, practice, full, cam:{focus}, views:[{id, t, ...}]}</c>: the phone view payloads of every
///   participant (<c>t</c> = <c>sz</c> | <c>view</c>, as phones get them), ~10/s; the first per connection and minigame is
///   <c>full</c>. <c>cam.focus</c> is the broadcast camera hint (a participant id, held a few seconds).</item>
/// <item><c>event</c> <c>{name, data}</c>: session events (round results, eliminations, rotation start/finish ...).</item>
/// </list>
/// Host lines arrive as plain <c>say</c> messages.
/// </summary>
public sealed partial class OnlineGameHost
{
    public const int TvFrameMs = 50, TvViewsMs = 100;
    /// <summary>The broadcast camera holds one player this long.</summary>
    public const int CamHoldMs = 8000;

    private int? _camFocus;
    private long _camSinceMs = -100_000;
    private string? _lastTvSessionJson;
    private string? _lastStandingsJson;

    public int TvViewerCount => _tvCount;

    private void StartTvFeed(Conn c)
    {
        _tvCount++;
        c.TvFullFor = null;
        Send(c, new { t = "tv", kind = "hello", online = true, tmcAuth = _options.RequireTmcAuth, minigames = Session.RotationMinigames() });
        var view = TvView(Session);
        Send(c, new { t = "tv", kind = "session", view });
        if (view.Perpetual is { } pv) Send(c, new { t = "tv", kind = "standings", rotation = pv.Rotation, standings = pv.Standings });
    }

    private void StopTvFeed(Conn c) => _tvCount--;

    private void BroadcastTv(object message) => BroadcastTvRaw(Json(message));

    private void BroadcastTvRaw(string json)
    {
        foreach (var c in _conns.Values) if (c.IsTvFeed) SendRaw(c, json);
    }

    /// <summary>The session view for spectators: the settings without party-only secrets (hotspot password, uplink, URLs).</summary>
    internal static SessionView TvView(Session s)
    {
        var v = s.GetView();
        return v with
        {
            Settings = v.Settings with { HotspotPassword = "", Uplink = null, BroadcastUrl = null, RoomCode = "" },
            Kicked = null,
        };
    }

    private void PushTvSession()
    {
        var view = TvView(Session);
        var json = Json(new { t = "tv", kind = "session", view = view with { Version = 0 } });
        if (json != _lastTvSessionJson)
        {
            _lastTvSessionJson = json;
            BroadcastTv(new { t = "tv", kind = "session", view });
        }
        if (view.Perpetual is { } pv)
        {
            var sj = Json(new { t = "tv", kind = "standings", rotation = pv.Rotation, standings = pv.Standings });
            if (sj != _lastStandingsJson)
            {
                _lastStandingsJson = sj;
                BroadcastTvRaw(sj);
            }
        }
    }

    /// <summary>Every participant's phone view, for spectators.</summary>
    private void PushTvViews(long now)
    {
        if (Session.CurrentMinigame is null) return;
        var parts = Session.State.Participants;
        if (parts.Count == 0) return;
        UpdateCamera(now, parts);
        string? gameId = null;
        long tick = 0;
        bool practice = false;
        StringBuilder? delta = null, full = null;
        foreach (var c in _conns.Values)
        {
            if (!c.IsTvFeed) continue;
            delta ??= BuildViews(parts, false, ref gameId, ref tick, ref practice);
            if (gameId is null) return;
            string key = gameId + "|" + practice;
            bool needFull = c.TvFullFor != key;
            if (needFull) full ??= BuildViews(parts, true, ref gameId, ref tick, ref practice);
            var body = needFull ? full! : delta;
            SendRaw(c, $"{{\"t\":\"tv\",\"kind\":\"views\",\"game\":\"{gameId}\",\"k\":{tick},\"practice\":{(practice ? "true" : "false")},\"full\":{(needFull ? "true" : "false")},\"cam\":{{\"focus\":{(_camFocus?.ToString() ?? "null")}}},\"views\":[{body}]}}");
            c.TvFullFor = key;
        }
    }

    /// <summary>
    /// The spectator view of a game whose phones all see one shared scene (Glide <c>PhoneView(-1)</c>, Trapdoor <c>PhoneView(-1)</c>, Bumper
    /// <c>SpectatorView</c>, which unlike its PhoneView is never throttled between samples): one entry with id -1, not one per player.
    /// Null for the games with per-player views (Sizzle, Rally, Pop).
    /// </summary>
    internal static object? SharedSpectatorView(IMinigame? game, bool full)
    {
        try
        {
            return game switch
            {
                PartyElephant.Core.Minigames.BumperBash b => b.SpectatorView(full),
                PartyElephant.Core.Minigames.GlideAcademy or PartyElephant.Core.Minigames.TrapdoorTwirl => game.PhoneView(-1, full),
                _ => null,
            };
        }
        catch (Exception) { return null; }
    }

    private StringBuilder BuildViews(IReadOnlyList<int> parts, bool full, ref string? gameId, ref long tick, ref bool practice)
    {
        var sb = new StringBuilder();
        var st = Session.State;
        if (Session.CurrentMinigame is { } game && game is PartyElephant.Core.Minigames.BumperBash or PartyElephant.Core.Minigames.GlideAcademy
                or PartyElephant.Core.Minigames.TrapdoorTwirl)
        {
            if (!Session.IsMinigamePhase(st.Phase) || st.RoundIndex < 0 || st.RoundIndex >= st.Order.Count) return sb;
            if (SharedSpectatorView(game, full) is not { } shared) return sb;
            string body;
            try { body = JsonSerializer.Serialize(shared, shared.GetType(), CoreJson.Options); }
            catch (Exception) { return sb; }
            if (body.Length < 2 || body[0] != '{') return sb;
            gameId = st.Order[st.RoundIndex]; tick = st.PhaseElapsed; practice = Session.CurrentMinigameIsPractice;
            sb.Append("{\"id\":-1,\"t\":\"view\"");
            if (body.Length > 2) sb.Append(',').Append(body, 1, body.Length - 1); else sb.Append('}');
            return sb;
        }
        foreach (var id in parts)
        {
            if (Session.PhoneView(id, full) is not { } v) continue;
            gameId = v.MinigameId; tick = v.Tick; practice = v.Practice;
            string body;
            try { body = JsonSerializer.Serialize(v.View, v.View.GetType(), CoreJson.Options); }
            catch (Exception) { continue; }
            if (body.Length < 2 || body[0] != '{') continue;
            if (sb.Length > 0) sb.Append(',');
            sb.Append("{\"id\":").Append(id).Append(",\"t\":\"").Append(v.MinigameId == "sizzle" ? "sz" : "view").Append('"');
            if (body.Length > 2) sb.Append(',').Append(body, 1, body.Length - 1); else sb.Append('}');
        }
        return sb;
    }

    /// <summary>The broadcast camera hint: one participant (people before bots, still in the game) held for a few seconds.</summary>
    private void UpdateCamera(long now, IReadOnlyList<int> parts)
    {
        bool valid = _camFocus is { } f && parts.Contains(f) && Session.Player(f) is { Left: false };
        if (valid && now - _camSinceMs < CamHoldMs) return;
        var people = parts.Where(id => Session.Player(id) is { IsBot: false, Left: false, Connected: true }).ToList();
        var pool = people.Count > 0 ? people : parts.ToList();
        int idx = _camFocus is { } cur ? (pool.IndexOf(cur) + 1) % pool.Count : 0;
        _camFocus = pool[Math.Max(0, idx)];
        _camSinceMs = now;
    }
}
