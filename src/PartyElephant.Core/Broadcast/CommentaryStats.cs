using System.Globalization;

namespace PartyElephant.Core.Broadcast;

/// <summary>What a spoken line was, for the airtime budget and the stats.</summary>
public enum LineKind
{
    /// <summary>A canned event call (a template with the player's name: an overtake, a pop, the winner, a replay call).</summary>
    Call,
    /// <summary>A canned answer to an event by the other host (a reaction, a replay or play review, a tease).</summary>
    Reaction,
    /// <summary>A canned summary of a busy stretch (the routine events that were not called one by one).</summary>
    Summary,
    /// <summary>Banter: a writer exchange or a fallback exchange (tips, jokes, chat about the race in general).</summary>
    Banter,
    /// <summary>The party's framing: greeting, welcome, before a game, round result, gifts, podium, sign-off.</summary>
    Moment,
}

public static class LineKinds
{
    /// <summary>Canned event lines: the calls, the reactions to them and the summaries.</summary>
    public static bool IsCanned(LineKind k) => k is LineKind.Call or LineKind.Reaction or LineKind.Summary;
}

/// <summary>
/// Airtime numbers of one stretch of the show (a minigame round, or the party framing between rounds): how much of the
/// time the hosts talked, the longest silence, canned lines against banter, and each host's share. Pure bookkeeping on the
/// caller's clock; the TV logs <see cref="Format"/> under <c>--commentary-stats</c>.
/// </summary>
public sealed class CommentaryStats
{
    private readonly List<(double Start, double Duration, HostSeat Seat, LineKind Kind)> _lines = [];
    private readonly Dictionary<string, int> _events = new(StringComparer.Ordinal);
    private double _start, _end = double.NaN;

    public string Label { get; private set; } = "";
    public bool Open => !double.IsNaN(_start) && double.IsNaN(_end) && Label.Length > 0;
    public int LineCount => _lines.Count;

    public CommentaryStats() { _start = double.NaN; }

    /// <summary>Starts a new stretch at <paramref name="now"/> (forgets the last one).</summary>
    public void Begin(string label, double now)
    {
        Label = label; _start = now; _end = double.NaN;
        _lines.Clear(); _events.Clear();
    }

    public void End(double now) { if (Open) _end = Math.Max(now, _start); }

    /// <summary>A line was heard: it started at <paramref name="start"/> and sounded <paramref name="duration"/> seconds.</summary>
    public void Line(double start, double duration, HostSeat seat, LineKind kind)
    {
        if (double.IsNaN(_start) || duration <= 0) return;
        _lines.Add((start, duration, seat, kind));
    }

    /// <summary>Counts what happened to an event (offered, called, dropped:stale, dropped:cooldown ...).</summary>
    public void Event(string outcome, int count = 1)
    {
        if (count <= 0) return;
        _events[outcome] = _events.GetValueOrDefault(outcome) + count;
    }

    public IReadOnlyDictionary<string, int> Events => _events;

    public sealed record Summary(
        string Label, double Elapsed, double Speech, double SilenceShare, double LongestSilence,
        int CannedLines, double CannedSeconds, int BanterLines, double BanterSeconds, int MomentLines, double MomentSeconds,
        int PbpLines, double PbpSeconds, int ColLines, double ColSeconds, int Lines)
    {
        /// <summary>How far apart the two hosts' airtime is, relative to their mean: |a - b| / ((a + b) / 2); 0.1 = within 10 %.</summary>
        public double SecondsImbalance => PbpSeconds + ColSeconds <= 0 ? 0 : Math.Abs(PbpSeconds - ColSeconds) / ((PbpSeconds + ColSeconds) / 2);
        public double LinesImbalance => PbpLines + ColLines <= 0 ? 0 : Math.Abs(PbpLines - ColLines) / ((PbpLines + ColLines) / 2.0);
        public double BanterShareOfSpeech => Speech <= 0 ? 0 : BanterSeconds / Speech;
    }

    /// <summary>The numbers so far (up to <paramref name="now"/> while open).</summary>
    public Summary Summarize(double now)
    {
        double start = double.IsNaN(_start) ? now : _start;
        double end = double.IsNaN(_end) ? Math.Max(now, start) : _end;
        double elapsed = Math.Max(0, end - start);
        // the union of the spoken stretches (two lines never overlap in practice, but a cut line may)
        var spans = _lines.Select(l => (S: Math.Max(start, l.Start), E: Math.Min(end, l.Start + l.Duration))).Where(s => s.E > s.S).OrderBy(s => s.S).ToList();
        double speech = 0, longest = 0, cursor = start;
        foreach (var (s, e) in spans)
        {
            if (s > cursor) { longest = Math.Max(longest, s - cursor); }
            if (e > cursor) { speech += e - Math.Max(s, cursor); cursor = e; }
        }
        longest = Math.Max(longest, end - cursor);
        int Count(Func<LineKind, bool> f) => _lines.Count(l => f(l.Kind));
        double Secs(Func<LineKind, bool> f) => _lines.Where(l => f(l.Kind)).Sum(l => l.Duration);
        return new Summary(Label, elapsed, speech, elapsed <= 0 ? 1 : 1 - speech / elapsed, longest,
            Count(LineKinds.IsCanned), Secs(LineKinds.IsCanned),
            Count(k => k == LineKind.Banter), Secs(k => k == LineKind.Banter),
            Count(k => k == LineKind.Moment), Secs(k => k == LineKind.Moment),
            _lines.Count(l => l.Seat == HostSeat.PlayByPlay), _lines.Where(l => l.Seat == HostSeat.PlayByPlay).Sum(l => l.Duration),
            _lines.Count(l => l.Seat == HostSeat.Colour), _lines.Where(l => l.Seat == HostSeat.Colour).Sum(l => l.Duration),
            _lines.Count);
    }

    /// <summary>One log line: <c>rally: 182.0 s, speech 74.1 s (41 %), silence 59 %, longest silence 12.3 s, canned 14 / 31.0 s, banter 10 / 38.2 s, moments 2 / 5.0 s, pbp 13 / 37.9 s, colour 13 / 36.2 s (time gap 5 %, lines gap 0 %); events ...</c></summary>
    public string Format(double now)
    {
        var s = Summarize(now);
        var c = CultureInfo.InvariantCulture;
        string P(double v) => (v * 100).ToString("0", c) + "%";
        string F(double v) => v.ToString("0.0", c);
        string ev = _events.Count == 0 ? "" : "; events " + string.Join(", ", _events.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => $"{k.Key}={k.Value}"));
        return $"{s.Label}: {F(s.Elapsed)} s, speech {F(s.Speech)} s ({P(s.Elapsed <= 0 ? 0 : s.Speech / s.Elapsed)}), silence {P(s.SilenceShare)}, longest silence {F(s.LongestSilence)} s, "
            + $"canned {s.CannedLines} / {F(s.CannedSeconds)} s, banter {s.BanterLines} / {F(s.BanterSeconds)} s ({P(s.BanterShareOfSpeech)} of speech), moments {s.MomentLines} / {F(s.MomentSeconds)} s, "
            + $"pbp {s.PbpLines} / {F(s.PbpSeconds)} s, colour {s.ColLines} / {F(s.ColSeconds)} s (time gap {P(s.SecondsImbalance)}, lines gap {P(s.LinesImbalance)}){ev}";
    }
}
