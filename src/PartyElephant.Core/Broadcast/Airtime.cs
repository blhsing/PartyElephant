namespace PartyElephant.Core.Broadcast;

/// <summary>
/// Who talked when, for the pacing of every game and the party framing between them (shared by all minigames): the share
/// of the last <see cref="Window"/> seconds that was speech (the talk budget), how long it has been quiet, and each host's
/// airtime and line count so turns stay even (<see cref="Lead"/>). Times are the director's clock (a pause stops it).
/// </summary>
public sealed class Airtime
{
    /// <summary>The talk-budget window in seconds.</summary>
    public const double Window = 45;
    /// <summary>A line counts like this many seconds of airtime in the balance besides its length, so many short calls by one host and a few long lines by the other come out even.</summary>
    public const double LineWeight = 1.0;

    private readonly List<(double Start, double End)> _recent = [];
    private readonly double[] _seconds = new double[2];
    private readonly int[] _lines = new int[2];
    private HostSeat? _lastSeat;

    /// <summary>Lines closer than this belong to one burst of talk (<see cref="LastBurst"/>).</summary>
    public const double BurstGap = 1.6;

    /// <summary>Seconds of speech in the last burst (an exchange, or a call with its answer): the rest after it grows with it.</summary>
    public double LastBurst { get; private set; }

    /// <summary>When the last heard line ended (negative infinity before the first).</summary>
    public double LastEnd { get; private set; } = double.NegativeInfinity;
    public HostSeat? LastSeat => _lastSeat;
    public double Seconds(HostSeat seat) => _seconds[(int)seat];
    public int Lines(HostSeat seat) => _lines[(int)seat];

    /// <summary>A line was heard from <paramref name="start"/> for <paramref name="duration"/> seconds.</summary>
    public void Spoken(double start, double duration, HostSeat seat)
    {
        if (duration <= 0) return;
        double end = start + duration;
        // a burst: lines with less than BurstGap s between them (an exchange, a call and its answer)
        LastBurst = start - LastEnd < BurstGap ? LastBurst + duration : duration;
        _recent.Add((start, end));
        _recent.RemoveAll(s => s.End < end - Window * 2);
        _seconds[(int)seat] += duration;
        _lines[(int)seat]++;
        _lastSeat = seat;
        LastEnd = Math.Max(LastEnd, end);
    }

    /// <summary>A line starts now (it counts as the last speaker at once, so the next line goes to the other host even before this one ends).</summary>
    public void Starting(HostSeat seat) => _lastSeat = seat;

    /// <summary>Fraction of the last <see cref="Window"/> seconds that was speech.</summary>
    public double Share(double now)
    {
        double lo = now - Window, used = 0;
        foreach (var (s, e) in _recent) used += Math.Max(0, Math.Min(e, now) - Math.Max(s, lo));
        return used / Window;
    }

    /// <summary>Seconds of silence since the last line ended (infinite before the first).</summary>
    public double Silence(double now) => now - LastEnd;

    /// <summary>
    /// The host who should speak next when either could: the one with less airtime (seconds plus <see cref="LineWeight"/> per
    /// line); within <paramref name="slack"/> seconds of each other, the one who did not speak last, so leads alternate.
    /// </summary>
    public HostSeat Lead(double slack = 1.5)
    {
        double p = _seconds[0] + LineWeight * _lines[0], c = _seconds[1] + LineWeight * _lines[1];
        if (Math.Abs(p - c) > slack) return p < c ? HostSeat.PlayByPlay : HostSeat.Colour;
        return _lastSeat is { } last ? Other(last) : HostSeat.PlayByPlay;
    }

    public static HostSeat Other(HostSeat s) => s == HostSeat.PlayByPlay ? HostSeat.Colour : HostSeat.PlayByPlay;
}
