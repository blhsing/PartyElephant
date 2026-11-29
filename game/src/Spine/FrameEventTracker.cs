using System.Collections.Generic;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Game;

/// <summary>
/// Plays each minigame frame event once (PROTOCOL "Minigame frames": an event stays in every frame for 20 ticks;
/// remember the highest tick handled). Usage: <c>foreach (var e in _events.Take(frame.Ev)) Play(e);</c>
/// </summary>
public sealed class FrameEventTracker
{
    public int LastTick { get; private set; } = -1;

    public List<FrameEvent> Take(FrameEvent[]? events)
    {
        var fresh = new List<FrameEvent>();
        if (events is null) return fresh;
        int max = LastTick;
        foreach (var e in events)
        {
            if (e.T > LastTick) fresh.Add(e);
            if (e.T > max) max = e.T;
        }
        LastTick = max;
        return fresh;
    }

    public void Reset() => LastTick = -1;
}
