using System.Linq;
using PartyElephant.Core.Broadcast;

namespace PartyElephant.Game.Commentary;

// The link between the TV highlight layer (instant replays, docs/BROADCAST_HIGHLIGHTS.md) and the hosts: a game view tells the controller that
// a replay started, reached its slow-motion peak and ended. The hosts then call the replay (play-by-play), the colour host reviews it, live calls
// that are not big are held back while it runs, and the crowd reacts on the peak.
public partial class BroadcastController
{
    /// <summary>A replay starts. <paramref name="reviewKind"/>: what the colour host reviews afterwards (see <see cref="Director.ReviewKinds"/>), null for none.</summary>
    public void ReplayStarted(string? reviewKind, int playerId)
    {
        if (AudioService.IsQuiet) return;   // a hidden warm-up view (PipelineWarmup), not the game on screen
        if (_director is null || _runKey is null || _runGame is null || _s is not { } s || !s.Settings.CommentaryOn) return;
        string? name = s.Players.FirstOrDefault(p => p.Id == playerId)?.Name;
        var ev = new BroadcastEvent(_runGame, "replay", 0, playerId, name, null, 0.6f);
        if (CrowdOn(s)) Crowd.Event(ev);
        if (Allowed()) _director.ReplayStarted(reviewKind, playerId, name, _clock.Now);
        else _director.Observe(ev, _clock.Now);
    }

    /// <summary>The peak of the slow motion: the crowd gasps or oohs (<paramref name="significance"/> 0..1).</summary>
    public void ReplayPeak(float significance)
    {
        if (AudioService.IsQuiet) return;   // a hidden warm-up view (PipelineWarmup), not the game on screen
        if (_director is null || _runKey is null || _runGame is null || _s is not { } s || !s.Settings.CommentaryOn) return;
        var ev = new BroadcastEvent(_runGame, "replaypeak", 0, -1, null, null, significance);
        if (CrowdOn(s)) Crowd.Event(ev);
    }

    /// <summary>A kart game was just won on the track (the winner's celebration starts): the crowd cheers now, before the results.</summary>
    public void WinnerMoment(int playerId)
    {
        if (AudioService.IsQuiet) return;   // a hidden warm-up view (PipelineWarmup), not the game on screen
        if (_runGame is null || _s is not { } s || !CrowdOn(s)) return;
        Crowd.Event(EventFeed.Winner(_runGame, (int)GameClient.Instance.FrameTick, playerId, s.Players.FirstOrDefault(p => p.Id == playerId)?.Name));
    }

    public void ReplayEnded()
    {
        if (AudioService.IsQuiet) return;   // a hidden warm-up view (PipelineWarmup), not the game on screen
        if (_director is null) return;
        _director.ReplayEnded(_clock.Now);
    }
}
