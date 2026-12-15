using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PartyElephant.Core.Broadcast;

// Plain logic of the crowd (plan 4.10): no Godot types here, the unit tests compile this file too.
namespace PartyElephant.Game.Commentary;

/// <summary>The one-shot reactions of the crowd. The bed layers are separate (<see cref="CrowdBed"/>).</summary>
public enum CrowdKind { Cheer, Roar, Gasp, Ooh, Laugh, Groan, Boo, Applause, Chant }

/// <summary>The three looping layers cross-faded by the excitement level.</summary>
public enum CrowdBed { Murmur, Lively, Roaring }

/// <summary>One audio file of the crowd: path relative to <c>res://assets/audio/</c> and its trim in dB.</summary>
public sealed record CrowdFile(string File, float GainDb);

/// <summary>
/// <c>res://assets/audio/crowd/crowd.json</c>: the three beds and the takes of every one-shot kind. Kept apart from
/// <c>manifest.json</c> (which the audio tool regenerates) so the crowd owns its own list.
/// </summary>
public sealed class CrowdBank
{
    public IReadOnlyDictionary<CrowdBed, CrowdFile> Beds { get; }
    public IReadOnlyDictionary<CrowdKind, IReadOnlyList<CrowdFile>> OneShots { get; }

    public CrowdBank(IReadOnlyDictionary<CrowdBed, CrowdFile> beds, IReadOnlyDictionary<CrowdKind, IReadOnlyList<CrowdFile>> oneShots)
    {
        Beds = beds;
        OneShots = oneShots;
    }

    public int Takes(CrowdKind k) => OneShots.TryGetValue(k, out var l) ? l.Count : 0;

    public IEnumerable<string> AllFiles() => Beds.Values.Select(f => f.File).Concat(OneShots.Values.SelectMany(l => l.Select(f => f.File)));

    /// <summary>Parses the file; unknown ids are ignored, a missing or empty section gives an empty one (the mixer then skips that kind).</summary>
    public static CrowdBank Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var beds = new Dictionary<CrowdBed, CrowdFile>();
        var shots = new Dictionary<CrowdKind, IReadOnlyList<CrowdFile>>();
        var r = doc.RootElement;
        if (r.TryGetProperty("beds", out var b) && b.ValueKind == JsonValueKind.Object)
            foreach (var p in b.EnumerateObject())
                if (Enum.TryParse<CrowdBed>(p.Name, true, out var id) && ReadFile(p.Value) is { } f) beds[id] = f;
        if (r.TryGetProperty("oneshots", out var o) && o.ValueKind == JsonValueKind.Object)
            foreach (var p in o.EnumerateObject())
                if (Enum.TryParse<CrowdKind>(p.Name, true, out var id) && p.Value.ValueKind == JsonValueKind.Array)
                    shots[id] = p.Value.EnumerateArray().Select(ReadFile).Where(f => f is not null).Select(f => f!).ToList();
        return new CrowdBank(beds, shots);
    }

    private static CrowdFile? ReadFile(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty("file", out var f) || f.ValueKind != JsonValueKind.String) return null;
        float g = e.TryGetProperty("gain_db", out var gd) && gd.ValueKind == JsonValueKind.Number ? (float)gd.GetDouble() : 0;
        return new CrowdFile(f.GetString()!, g);
    }
}

/// <summary>Picks a take at random, never the same take twice in a row (per kind).</summary>
public sealed class TakePicker(Random rng)
{
    private readonly Dictionary<CrowdKind, int> _last = new();

    public int Next(CrowdKind kind, int count)
    {
        if (count <= 0) return -1;
        int pick = count == 1 ? 0 : rng.Next(count);
        if (count > 1 && _last.TryGetValue(kind, out int last) && pick == last) pick = (pick + 1 + rng.Next(count - 1)) % count;
        _last[kind] = pick;
        return pick;
    }
}

/// <summary>A reaction to play after <paramref name="Delay"/> seconds, at <paramref name="Level"/> (1 = the file's own level).</summary>
public sealed record CrowdCue(CrowdKind Kind, double Delay = 0, float Level = 1f, double Probability = 1);

/// <summary>
/// The per-kind mapping table: which reactions an event of the feed, a moment or a phase starts. Rows of one event kind
/// are checked from the highest minimum significance down and the first row that fits wins. Boos only come from the
/// villain kinds (a sneaky shove, a gift steal): never from falling, being out or losing.
/// </summary>
public static class CrowdMap
{
    private sealed record Row(string Event, float MinSig, CrowdCue[] Cues);

    private static CrowdCue C(CrowdKind k, double delay = 0, float level = 1f, double p = 1) => new(k, delay, level, p);

    private static readonly Row[] Rows =
    [
        // racing and general
        new("overtake", 0.55f, [C(CrowdKind.Cheer), C(CrowdKind.Ooh, 0.25f, 0.7f, 0.5)]),
        new("overtake", 0.25f, [C(CrowdKind.Cheer, 0, 0.8f, 0.7)]),
        new("crash", 0.6f, [C(CrowdKind.Gasp), C(CrowdKind.Laugh, 1.0, 0.8f, 0.4)]),
        new("crash", 0.3f, [C(CrowdKind.Ooh, 0, 1, 0.9)]),
        new("finish", 0.0f, [C(CrowdKind.Cheer), C(CrowdKind.Applause, 0.8, 0.8f, 0.6)]),
        new("photofinish", 0.0f, [C(CrowdKind.Gasp), C(CrowdKind.Roar, 0.9)]),
        new("steal", 0.0f, [C(CrowdKind.Ooh, 0, 0.8f), C(CrowdKind.Boo, 0.5, 0.9f, 0.7)]),
        // instant replays (highlight layer): a hum as it starts, an ooh or a gasp on the slow-motion peak
        new("replay", 0.0f, [C(CrowdKind.Ooh, 0.3, 0.55f, 0.6)]),
        new("replaypeak", 0.6f, [C(CrowdKind.Gasp, 0, 0.9f), C(CrowdKind.Ooh, 0.35, 0.7f, 0.5)]),
        new("replaypeak", 0.0f, [C(CrowdKind.Ooh, 0, 0.9f, 0.85)]),
        // the four minigames
        new("done", 0.0f, [C(CrowdKind.Cheer), C(CrowdKind.Applause, 0.7, 0.7f, 0.5)]),
        new("cooked", 0.3f, [C(CrowdKind.Cheer, 0, 0.6f, 0.35)]),
        new("lost", 0.0f, [C(CrowdKind.Groan)]),
        new("out", 0.0f, [C(CrowdKind.Gasp), C(CrowdKind.Groan, 0.8, 0.8f, 0.5)]),
        new("hit", 0.55f, [C(CrowdKind.Gasp)]),
        new("hit", 0.35f, [C(CrowdKind.Ooh, 0, 0.9f, 0.7)]),
        new("bump", 0.3f, [C(CrowdKind.Ooh, 0, 0.7f, 0.4)]),
        new("pop", 0.45f, [C(CrowdKind.Ooh), C(CrowdKind.Cheer, 0.4, 0.7f, 0.4)]),
        new("fell", 0.0f, [C(CrowdKind.Gasp), C(CrowdKind.Laugh, 1.0, 0.8f, 0.4), C(CrowdKind.Groan, 1.0, 0.7f, 0.25)]),
        new("flung", 0.0f, [C(CrowdKind.Ooh), C(CrowdKind.Laugh, 0.9, 0.7f, 0.3)]),
        new("shoved", 0.0f, [C(CrowdKind.Ooh, 0, 0.8f), C(CrowdKind.Boo, 0.3, 0.8f, 0.5)]),    // the sneaky shove is the villain move
        new("freeze", 0.4f, [C(CrowdKind.Ooh, 0, 0.8f, 0.7)]),
        new("winner", 0.0f, [C(CrowdKind.Roar), C(CrowdKind.Applause, 1.2)]),
    ];

    /// <summary>Event kinds a boo may come from (a villain move). Everything else is never booed.</summary>
    public static readonly IReadOnlySet<string> VillainEvents = new HashSet<string> { "steal", "shoved" };

    public static IEnumerable<string> EventKinds => Rows.Select(r => r.Event).Distinct();

    public static IReadOnlyList<CrowdCue> ForEvent(string kind, float significance)
    {
        foreach (var r in Rows.Where(r => r.Event == kind).OrderByDescending(r => r.MinSig))
            if (significance >= r.MinSig) return r.Cues;
        return [];
    }

    public static IReadOnlyList<CrowdCue> ForMoment(MomentKind kind) => kind switch
    {
        MomentKind.PodiumThird => [C(CrowdKind.Applause, 0, 0.7f)],
        MomentKind.PodiumSecond => [C(CrowdKind.Cheer), C(CrowdKind.Applause, 0.3, 0.9f)],
        MomentKind.PodiumFirst => [C(CrowdKind.Roar), C(CrowdKind.Applause, 0.8)],
        MomentKind.SignOff => [C(CrowdKind.Applause), C(CrowdKind.Cheer, 0.5, 0.8f)],
        MomentKind.RoundResult => [C(CrowdKind.Applause, 0, 0.7f)],
        MomentKind.GiftPicker => [C(CrowdKind.Cheer, 0, 0.6f, 0.6)],
        MomentKind.GiftSteal => [C(CrowdKind.Ooh, 0, 0.8f), C(CrowdKind.Boo, 0.5, 0.9f, 0.7)],     // a gift steal is a villain moment
        MomentKind.Welcome => [C(CrowdKind.Cheer, 0, 0.5f, 0.7)],
        _ => [],
    };

    public static IReadOnlyList<CrowdCue> Countdown() => [C(CrowdKind.Chant)];
    public static IReadOnlyList<CrowdCue> AfterJoke() => [C(CrowdKind.Laugh, 0.25, 0.9f)];
}

/// <summary>Minimum spacing so the crowd never machine-guns: one global gap, one gap per kind, and a cap on overlaps.</summary>
public sealed class CrowdRules
{
    public const double GlobalGap = 0.35;
    public const int MaxOverlap = 4;
    /// <summary>Small reactions (everything but roar, applause and chant) start at most <see cref="BudgetCount"/> times per <see cref="BudgetSeconds"/>: a busy game must not turn the crowd into a machine gun.</summary>
    public const int BudgetCount = 5;
    public const double BudgetSeconds = 10;
    private readonly List<double> _small = new();
    private readonly Dictionary<CrowdKind, double> _lastStart = new();
    private readonly List<double> _ends = new();
    private double _lastAny = double.NegativeInfinity;

    public static double Cooldown(CrowdKind k) => k switch
    {
        CrowdKind.Cheer => 2.5, CrowdKind.Roar => 5, CrowdKind.Gasp => 2.0, CrowdKind.Ooh => 2.5, CrowdKind.Laugh => 3,
        CrowdKind.Groan => 3, CrowdKind.Boo => 4, CrowdKind.Applause => 4, CrowdKind.Chant => 3, _ => 1,
    };

    /// <param name="bigMoment">a big event or a moment: it may go past the budget of small reactions (never past the cooldown or the overlap cap)</param>
    public bool Allow(CrowdKind k, double now, bool bigMoment = false)
    {
        if (now - _lastAny < GlobalGap) return false;
        if (_lastStart.TryGetValue(k, out double t) && now - t < Cooldown(k)) return false;
        _ends.RemoveAll(e => e <= now);
        if (_ends.Count >= MaxOverlap) return false;
        if (IsSmall(k) && !bigMoment) { _small.RemoveAll(t0 => now - t0 >= BudgetSeconds); if (_small.Count >= BudgetCount) return false; }
        return true;
    }

    private static bool IsSmall(CrowdKind k) => k is not (CrowdKind.Roar or CrowdKind.Applause or CrowdKind.Chant);

    public void Started(CrowdKind k, double now, double length)
    {
        _lastAny = now;
        _lastStart[k] = now;
        _ends.Add(now + Math.Max(0.1, length));
        if (IsSmall(k)) _small.Add(now);
    }

    public void Reset() { _lastStart.Clear(); _ends.Clear(); _small.Clear(); _lastAny = double.NegativeInfinity; }
}

/// <summary>A one-shot to play now: which kind, which take, how loud relative to its file.</summary>
public sealed record CrowdPlay(CrowdKind Kind, int Take, float Level, string Why);

/// <summary>
/// The decision part of the mixer: events, moments and tags go in, plays come out. Cues with a delay wait in a short
/// queue; a cue that is more than <see cref="StaleSeconds"/> late is dropped (the moment has passed). All times are
/// seconds on the caller's steady clock.
/// </summary>
public sealed class CrowdBrain
{
    public const double StaleSeconds = 1.5;
    private const int MaxQueue = 8;
    private readonly Random _rng;
    private readonly TakePicker _picker;
    private readonly CrowdRules _rules = new();
    private readonly List<(CrowdCue Cue, double At, string Why, bool Big)> _queue = new();
    private readonly Func<CrowdKind, int> _takes;
    private readonly Func<CrowdKind, int, double> _length;

    /// <param name="takes">number of takes of a kind (0 = nothing to play)</param>
    /// <param name="length">length in seconds of a take (for the overlap cap)</param>
    public CrowdBrain(Random rng, Func<CrowdKind, int> takes, Func<CrowdKind, int, double>? length = null)
    {
        _rng = rng;
        _picker = new TakePicker(rng);
        _takes = takes;
        _length = length ?? ((_, _) => 2);
    }

    public int Waiting => _queue.Count;

    public void Event(string kind, float significance, double now) => Add(CrowdMap.ForEvent(kind, significance), now, "event " + kind, significance >= BroadcastEvent.BigAt);
    public void Moment(MomentKind kind, double now) => Add(CrowdMap.ForMoment(kind), now, "moment " + kind, true);
    public void Countdown(double now) => Add(CrowdMap.Countdown(), now, "countdown", true);
    public void JokeTag(double now) => Add(CrowdMap.AfterJoke(), now, "joke", true);

    private void Add(IReadOnlyList<CrowdCue> cues, double now, string why, bool big)
    {
        foreach (var c in cues)
        {
            if (c.Probability < 1 && _rng.NextDouble() >= c.Probability) continue;
            if (_queue.Count >= MaxQueue) _queue.RemoveAt(0);
            _queue.Add((c, now + c.Delay, why, big));
        }
    }

    /// <summary>The plays that are due now.</summary>
    public List<CrowdPlay> Tick(double now)
    {
        var result = new List<CrowdPlay>();
        for (int i = 0; i < _queue.Count;)
        {
            var (cue, at, why, big) = _queue[i];
            if (now - at > StaleSeconds) { _queue.RemoveAt(i); continue; }
            if (now < at) { i++; continue; }
            int n = _takes(cue.Kind);
            if (n <= 0) { _queue.RemoveAt(i); continue; }
            if (!_rules.Allow(cue.Kind, now, big)) { if (now - at > 0.6) _queue.RemoveAt(i); else i++; continue; }     // a short wait, then dropped
            int take = _picker.Next(cue.Kind, n);
            _rules.Started(cue.Kind, now, _length(cue.Kind, take));
            result.Add(new CrowdPlay(cue.Kind, take, cue.Level, why));
            _queue.RemoveAt(i);
        }
        return result;
    }

    public void Clear() { _queue.Clear(); _rules.Reset(); }
}

/// <summary>
/// Excitement (0..1) to the three bed levels, smoothed: the murmur is always there at a low level and gives way to the
/// lively layer, which gives way to the roaring one. Levels are linear gains 0..1; <see cref="Db"/> turns one into dB.
/// </summary>
public sealed class BedBlender
{
    public const double RiseSeconds = 0.7, FallSeconds = 2.0;
    private readonly double[] _level = new double[3];

    public double Level(CrowdBed b) => _level[(int)b];

    private static double Smooth(double a, double b, double x)
    {
        double t = Math.Clamp((x - a) / (b - a), 0, 1);
        return t * t * (3 - 2 * t);
    }

    public static (double Murmur, double Lively, double Roaring) Target(double excitement)
    {
        double x = Math.Clamp(excitement, 0, 1);
        double roaring = Smooth(0.55, 0.95, x);
        double lively = Smooth(0.08, 0.4, x) * (1 - Smooth(0.6, 0.95, x));
        double murmur = 1 - 0.6 * Smooth(0.25, 0.7, x);        // never fully gone: a crowd does not fall silent
        return (murmur, lively, roaring);
    }

    public void Update(double dt, double excitement)
    {
        var (m, l, r) = Target(excitement);
        Step(0, m, dt); Step(1, l, dt); Step(2, r, dt);
    }

    private void Step(int i, double target, double dt)
    {
        double tau = target > _level[i] ? RiseSeconds : FallSeconds;
        _level[i] += (target - _level[i]) * (1 - Math.Exp(-dt / tau));
    }

    public void Reset() => Array.Clear(_level);

    public static float Db(double level) => level <= 0.001 ? -80f : (float)(20 * Math.Log10(level));
}

/// <summary>
/// Ducking under speech and the swell in the gaps. Input: the level of the Commentary bus in dB (its peak, which is
/// below -50 when nothing is said). While speech is heard (with a short hold so the pauses between words do not make the
/// crowd flutter) the crowd goes down by <see cref="DuckDb"/>; when the hosts stop it comes back and, after a short wait,
/// swells a little above its normal level for a few seconds, then settles.
/// </summary>
public sealed class CrowdDucker
{
    public const float SpeechThresholdDb = -48f;
    public const float DuckDb = -9f, SwellDb = 2.5f;
    public const double Hold = 0.35, AttackSeconds = 0.12, ReleaseSeconds = 0.6;
    public const double SwellAfter = 0.8, SwellFor = 4.0, SwellRise = 1.5, SwellFall = 2.5;
    private double _heard = double.NegativeInfinity;
    private double _clock;
    private double _duck;     // 0..1 how far down
    private double _swell;    // 0..1
    private double _gapStart = double.NaN;

    public bool Speaking { get; private set; }
    public double Duck => _duck;
    public double Swell => _swell;

    /// <summary>Gain in dB (negative while ducked, a little positive in a swell) for the beds.</summary>
    public float GainDb => (float)(DuckDb * _duck + SwellDb * _swell);

    /// <summary>One-shots are ducked half as far: a cheer should still land while a host talks.</summary>
    public float OneShotGainDb => (float)(DuckDb * 0.5 * _duck + SwellDb * _swell);

    public void Update(double dt, float speechDb)
    {
        _clock += dt;
        if (speechDb > SpeechThresholdDb) _heard = _clock;
        Speaking = _clock - _heard < Hold;
        if (Speaking)
        {
            _gapStart = double.NaN;
            _duck += (1 - _duck) * (1 - Math.Exp(-dt / AttackSeconds));
            _swell = Math.Max(0, _swell - dt / 0.3);
            return;
        }
        if (double.IsNaN(_gapStart)) _gapStart = _clock;
        _duck += (0 - _duck) * (1 - Math.Exp(-dt / ReleaseSeconds));
        double inGap = _clock - _gapStart;
        bool swelling = inGap >= SwellAfter && inGap < SwellAfter + SwellFor && _heard > double.NegativeInfinity;
        _swell = swelling ? Math.Min(1, _swell + dt / SwellRise) : Math.Max(0, _swell - dt / SwellFall);
    }

    public void Reset() { _heard = double.NegativeInfinity; _duck = _swell = 0; _gapStart = double.NaN; Speaking = false; }
}

/// <summary>When the crowd exists at all, and in which phases the bed plays.</summary>
public static class CrowdGate
{
    /// <summary>Switched off by <c>commentaryOn</c> or a crowd volume of 0, and silent while the window is unfocused: then nothing is loaded or played.</summary>
    public static bool Enabled(bool commentaryOn, double crowdVolume) => commentaryOn && crowdVolume > 0.001;

    /// <summary>The crowd (bed and reactions) is heard while a round is counted down or played, at the podium and in the gift game; the ranking between
    /// minigames (RoundResults) is quiet.</summary>
    public static bool BedPhase(PartyElephant.Core.Phase p) =>
        p is PartyElephant.Core.Phase.Countdown or PartyElephant.Core.Phase.Playing
            or PartyElephant.Core.Phase.Podium or PartyElephant.Core.Phase.WhiteElephant;
}

/// <summary>A laugh tag the writer adds after a joke line: <c>"laugh": true</c> in the JSON, or a trailing [laugh] in the text.</summary>
public static class CrowdTag
{
    public static string Strip(string text, out bool laugh)
    {
        laugh = false;
        string t = text.TrimEnd();
        foreach (var tag in new[] { "[laugh]", "(laugh)", "[笑]", "（笑）", "(笑)" })
            if (t.EndsWith(tag, StringComparison.OrdinalIgnoreCase)) { laugh = true; t = t[..^tag.Length].TrimEnd(); }
        return t;
    }
}
