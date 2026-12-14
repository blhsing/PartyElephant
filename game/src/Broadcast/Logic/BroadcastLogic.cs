using System;
using System.Collections.Generic;
using System.Text.Json;
using PartyElephant.Core;
using PartyElephant.Core.Broadcast;
using PartyElephant.Core.Minigames;

// Plain logic of the live broadcast on the TV. No Godot types in this folder: the unit tests compile these files too
// (tests\PartyElephant.Tests links game\src\Broadcast\Logic\*.cs).
namespace PartyElephant.Game.Commentary;

/// <summary>Turns the address typed in the settings into the base URI of the speech service (null = none).</summary>
public static class BroadcastUrl
{
    /// <summary>"192.168.0.5:8700" and "http://aiml03:8700/" both work; only http and https are accepted.</summary>
    public static Uri? Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        text = text.Trim();
        if (!text.Contains("://", StringComparison.Ordinal)) text = "http://" + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var u)) return null;
        if (u.Scheme is not ("http" or "https") || string.IsNullOrEmpty(u.Host)) return null;
        string path = u.AbsolutePath.TrimEnd('/') + "/";
        return new UriBuilder(u) { Path = path, Query = "", Fragment = "" }.Uri;
    }

    /// <summary>The language code the speech service wants: "zh" for zh-TW, "en" for en.</summary>
    public static string ServiceLang(string gameLanguage) => gameLanguage == "en" ? "en" : "zh";

    /// <summary>Which catalogue label ("zh" or "en") names a host in captions: always the language of the lines.</summary>
    public static string LabelLang(string gameLanguage) => gameLanguage == "en" ? "en" : "zh";

    /// <summary>The level name of the speech service ("calm", "lively", "shouting", "dramatic").</summary>
    public static string ServiceLevel(Delivery d) => d.ToString().ToLowerInvariant();
}

/// <summary>
/// Raw PCM (s16le mono) arrives in arbitrary chunks, possibly cutting a sample in two: this converts to floats and
/// carries the odd byte over to the next chunk.
/// </summary>
public sealed class PcmChunker
{
    private int _carry = -1;

    /// <summary>Samples in -1..1 for the bytes given (plus the byte left over from the previous call); empty when nothing is complete yet.</summary>
    public float[] Convert(ReadOnlySpan<byte> bytes)
    {
        int total = bytes.Length + (_carry >= 0 ? 1 : 0);
        int count = total / 2;
        var result = new float[count];
        int i = 0, o = 0;
        if (_carry >= 0 && bytes.Length > 0)
        {
            result[o++] = (short)(_carry | (bytes[0] << 8)) / 32768f;
            i = 1;
            _carry = -1;
        }
        for (; i + 1 < bytes.Length; i += 2) result[o++] = (short)(bytes[i] | (bytes[i + 1] << 8)) / 32768f;
        if (i < bytes.Length) _carry = bytes[i];
        return result;
    }

    public void Reset() => _carry = -1;
}

/// <summary>
/// One spoken line from request to end, in game seconds. The play-by-play staleness rule of plan 4.5: a line whose
/// first audio comes more than <see cref="LateLimit"/> after the event it was written for is dropped.
/// </summary>
public sealed class LineTracker
{
    /// <summary>The director drops pending calls after 1.5 s; the speech start gets half a second more for the network.</summary>
    public const double LateLimit = Director.StaleSeconds + 0.5;

    public enum State { Requested, Playing, Done, Cancelled, Failed, Dropped }

    public SpeechRequest Request { get; }
    public double RequestedAt { get; }
    public State Status { get; private set; } = State.Requested;
    public double StartedAt { get; private set; } = double.NaN;
    public double Duration { get; private set; }
    public bool Active => Status is State.Requested or State.Playing;
    public bool IsPlayByPlay => Request.IsPlayByPlay;

    public LineTracker(SpeechRequest request, double now) { Request = request; RequestedAt = now; }

    /// <summary>Seconds of real time from <paramref name="now"/> until this line is too late to start (infinite for banter).</summary>
    public double SecondsUntilLate(double now) =>
        IsPlayByPlay ? Math.Max(0, Request.CreatedAt + LateLimit - now) : double.PositiveInfinity;

    /// <summary>First audio is here. False when the line is too late (it is then dropped and must not be played).</summary>
    public bool Start(double now)
    {
        if (!Active) return false;
        if (IsPlayByPlay && now - Request.CreatedAt > LateLimit) { Status = State.Dropped; return false; }
        Status = State.Playing;
        StartedAt = now;
        return true;
    }

    /// <summary>The audio ended by itself; <paramref name="audioSeconds"/> is what was played.</summary>
    public void Finish(double audioSeconds)
    {
        if (!Active) return;
        Duration = Math.Max(0, audioSeconds);
        Status = Status == State.Playing ? State.Done : State.Failed;
    }

    /// <summary>Stopped early (interrupt, pause, switch off). Duration is what was heard so far.</summary>
    public void Cancel(double audioSeconds)
    {
        if (!Active) return;
        Duration = Status == State.Playing ? Math.Max(0, audioSeconds) : 0;
        Status = State.Cancelled;
    }

    public void Fail() { if (Active) Status = State.Failed; }

    /// <summary>The line was spoken (even partly) and should be reported to <see cref="Director.Spoken"/>.</summary>
    public bool WasHeard => !double.IsNaN(StartedAt) && Duration > 0;
}

/// <summary>A game clock that stops while the game is paused (the director's time, plan 4.5).</summary>
public sealed class GameClock
{
    public double Now { get; private set; }
    public void Advance(double delta, bool running) { if (running && delta > 0 && delta < 1) Now += delta; }
}

/// <summary>When the controller may talk at all.</summary>
public static class BroadcastGate
{
    public static bool Allowed(bool commentaryOn, bool hasCatalogue, bool serverReachable, bool inRound, bool paused, bool suspended) =>
        commentaryOn && hasCatalogue && serverReachable && inRound && !paused && !suspended;
}

/// <summary>
/// When to ask the server's /health again: often while it is down (so the hosts come back soon), rarely while it
/// answers. Times are real seconds.
/// </summary>
public sealed class HealthSchedule
{
    public const double DownEvery = 12, UpEvery = 40;
    private double _next;
    public bool Reachable { get; private set; }
    public bool EverChecked { get; private set; }

    public bool Due(double now) => now >= _next;

    public void Checked(double now, bool ok)
    {
        Reachable = ok;
        EverChecked = true;
        _next = now + (ok ? UpEvery : DownEvery);
    }

    public void Restart() { _next = 0; EverChecked = false; Reachable = false; }
}

/// <summary>The subtitle of the line being spoken: who and what, fading some time after the line ended.</summary>
public sealed class SubtitleState
{
    public const double HoldAfter = 1.1, FadeTime = 0.45;
    public string Speaker { get; private set; } = "";
    public string Text { get; private set; } = "";
    private double _endedAt = double.NaN;
    private bool _shown;

    public void Show(string speaker, string text)
    {
        Speaker = speaker; Text = text; _shown = true; _endedAt = double.NaN;
    }

    /// <summary>The line stopped sounding at <paramref name="now"/> (same clock as <see cref="Alpha"/>).</summary>
    public void Ended(double now) { if (_shown && double.IsNaN(_endedAt)) _endedAt = now; }

    public void Clear() { _shown = false; _endedAt = double.NaN; }

    public double Alpha(double now)
    {
        if (!_shown) return 0;
        if (double.IsNaN(_endedAt)) return 1;
        double t = now - _endedAt - HoldAfter;
        return t <= 0 ? 1 : Math.Clamp(1 - t / FadeTime, 0, 1);
    }
}

/// <summary>
/// Reads the new frame events out of a minigame frame (the "ev" array every TV frame has, each event stays 20 ticks)
/// and turns them into broadcast events, once each. With a <see cref="Judge"/> it also judges good use of items and
/// talents (<see cref="PlayJudge"/>) and appends those plays (<c>play.*</c>) after the frame's own events, so they can
/// replace the plain calls of the same moment.
/// </summary>
public sealed class FrameFeed
{
    private int _last = -1;

    /// <summary>Judges good plays when set (null = off).</summary>
    public PlayJudge? Judge { get; set; }

    /// <summary>The language of the item names (when <see cref="ItemName"/> has none).</summary>
    public string Lang { get; set; } = "zh-TW";

    /// <summary>The spoken name of an item or talent (game, id, talent?), e.g. from the TV's i18n; null falls back to <see cref="PlayNames"/>.</summary>
    public Func<string, int, bool, string?>? ItemName { get; set; }

    public void Reset() { _last = -1; Judge?.Reset(Judge.GameId); }

    public List<BroadcastEvent> Take(string gameId, JsonElement frame, Func<int, string?> nameOf)
    {
        var result = new List<BroadcastEvent>();
        if (frame.ValueKind != JsonValueKind.Object || !frame.TryGetProperty("ev", out var ev) || ev.ValueKind != JsonValueKind.Array) return result;
        int max = _last;
        var fresh = Judge is null ? null : new List<FrameEvent>();
        foreach (var e in ev.EnumerateArray())
        {
            FrameEvent fe;
            try { fe = e.Deserialize<FrameEvent>(CoreJson.Options); }
            catch (JsonException) { continue; }
            if (fe.K is null) continue;
            if (fe.T > max) max = fe.T;
            if (fe.T <= _last) continue;
            fresh?.Add(fe);
            if (EventFeed.From(gameId, fe, nameOf) is { } be) result.Add(be);
        }
        _last = max;
        result.Sort((a, b) => a.Tick.CompareTo(b.Tick));

        if (Judge is { } judge && fresh is not null && (fresh.Count > 0 || judge.Waiting))
        {
            if (judge.GameId != gameId) judge.Reset(gameId);
            fresh.Sort((a, b) => a.T.CompareTo(b.T));
            int tick = frame.TryGetProperty("t", out var t) && t.ValueKind == JsonValueKind.Number ? t.GetInt32() : max;
            foreach (var p in judge.Feed(fresh, tick, States(gameId, frame)))
            {
                string? item = p.ItemId < 0 ? null : ItemName?.Invoke(gameId, p.ItemId, p.IsTalent) ?? PlayNames.Of(Lang, gameId, p.ItemId, p.IsTalent);
                result.Add(PlayJudge.ToEvent(gameId, p, nameOf, item));
            }
        }
        return result;
    }

    /// <summary>Every kart's position, heading, place and balloons from the frame's "k" array (Pop and Rally frames), by player id.</summary>
    public static Dictionary<int, PlayState>? States(string gameId, JsonElement frame)
    {
        if (!frame.TryGetProperty("k", out var k) || k.ValueKind != JsonValueKind.Array) return null;
        var d = new Dictionary<int, PlayState>();
        static float F(JsonElement o, string n) => o.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetSingle() : 0f;
        static int I(JsonElement o, string n, int def) => o.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? (int)v.GetDouble() : def;
        foreach (var o in k.EnumerateArray())
        {
            if (o.ValueKind != JsonValueKind.Object || !o.TryGetProperty("id", out var idv) || idv.ValueKind != JsonValueKind.Number) continue;
            int balloons = gameId == "pop" ? I(o, "b", 0) : -1;
            // Pop: states 0..2 drive (3+ fall, carried, out, gremlin ...); other games: always in play
            bool active = gameId != "pop" || (I(o, "s", 0) <= 2 && balloons > 0);
            d[idv.GetInt32()] = new PlayState(F(o, "x"), F(o, "z"), F(o, "h"), I(o, "pl", 0), balloons, active);
        }
        return d;
    }
}
