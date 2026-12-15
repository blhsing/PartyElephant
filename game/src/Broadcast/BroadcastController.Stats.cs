using System.Linq;
using PartyElephant.Core;
using PartyElephant.Core.Broadcast;

namespace PartyElephant.Game.Commentary;

/// <summary>
/// Airtime stats of the live hosts (<c>--commentary-stats</c>, dev): each phase of the party logs its talk time, silence
/// share and longest silence, canned lines against banter and moments, each host's time and line count, and what became of
/// the events (<see cref="CommentaryStats"/>): a minigame round (<c>rally round 2 8p</c>), its ranking screen
/// (<c>ranking after rally round 2</c>), the podium, the gift exchange and the framing before a round. Times are the
/// director's clock, so a pause does not count.
/// </summary>
public partial class BroadcastController
{
    private static readonly bool StatsOn = Args.Has("commentary-stats");
    private readonly CommentaryStats _stats = new();
    private string _statsKey = "";

    /// <summary>A new phase (or a new round of it): the stretch so far is logged and a new one begins.</summary>
    private void StatsPhase(SessionView s)
    {
        if (!StatsOn) return;
        int n = s.Players.Count(p => !p.Left && !p.Hidden);
        string label = s.Phase switch
        {
            Phase.Playing => $"{s.Minigame?.Id ?? "?"} round {s.Round} {n}p",
            Phase.RoundResults => $"ranking after {s.LastResults?.MinigameId ?? "?"} round {s.Round}",
            Phase.Podium => "podium",
            Phase.WhiteElephant => "gift exchange",
            Phase.Finished => "finished",
            Phase.Lobby => "lobby",
            _ => $"before round {s.Round + (s.Phase == Phase.Pick ? 1 : 0)} ({s.Phase})",
        };
        // pick, practice and countdown are one stretch of framing before a round
        string key = s.Phase is Phase.Pick or Phase.Practice or Phase.Countdown ? $"pre|{s.GameId}|{s.Round}|{s.RoundsPlayed}" : $"{s.Phase}|{s.GameId}|{s.Round}";
        if (key == _statsKey) return;
        _statsKey = key;
        StatsLog();
        _stats.Begin(label, _clock.Now);
    }

    private void StatsLog()
    {
        if (!_stats.Open) return;
        _stats.End(_clock.Now);
        Log.Info("commentary", "stats " + _stats.Format(_clock.Now));
    }

    private void StatsLine(double start, double duration, HostSeat seat, LineKind kind)
    {
        if (StatsOn) _stats.Line(start, duration, seat, kind);
    }

    private void StatsEvent(string outcome, int count = 1)
    {
        if (StatsOn && _stats.Open) _stats.Event(outcome, count);
    }

    private void StatsQuit()
    {
        if (StatsOn) StatsLog();
    }
}
