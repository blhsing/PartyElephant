using PartyElephant.Core.Broadcast;

namespace PartyElephant.Game.Commentary;

/// <summary>
/// Airtime stats of the live hosts (<c>--commentary-stats</c>, dev): each minigame round and each stretch of the party
/// framing between rounds logs its talk time, silence share and longest silence, canned lines against banter, and each host's
/// time and line count (<see cref="CommentaryStats"/>). Times are the director's clock, so a pause does not count.
/// </summary>
public partial class BroadcastController
{
    private static readonly bool StatsOn = Args.Has("commentary-stats");
    private readonly CommentaryStats _runStats = new(), _showStats = new();
    private int _showStretch;

    private CommentaryStats ActiveStats => _runKey is not null ? _runStats : _showStats;

    private void StatsShowBegin(string label)
    {
        if (!StatsOn) return;
        StatsLog(_showStats);
        _showStats.Begin($"party#{++_showStretch} {label}", _clock.Now);
    }

    private void StatsRunBegin(string label)
    {
        if (!StatsOn) return;
        StatsLog(_showStats);
        _runStats.Begin(label, _clock.Now);
    }

    private void StatsRunEnd()
    {
        if (!StatsOn) return;
        StatsLog(_runStats);
        StatsShowBegin("between rounds");
    }

    private void StatsLog(CommentaryStats st)
    {
        if (!st.Open) return;
        st.End(_clock.Now);
        Log.Info("commentary", "stats " + st.Format(_clock.Now));
    }

    private void StatsLine(double start, double duration, HostSeat seat, LineKind kind)
    {
        if (!StatsOn) return;
        if (!_showStats.Open && _runKey is null) _showStats.Begin($"party#{++_showStretch} lobby", start);
        ActiveStats.Line(start, duration, seat, kind);
    }

    private void StatsEvent(string outcome, int count = 1)
    {
        if (StatsOn && _runKey is not null) _runStats.Event(outcome, count);
    }

    private void StatsQuit()
    {
        if (!StatsOn) return;
        StatsLog(_runKey is not null ? _runStats : _showStats);
    }
}
