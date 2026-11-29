using System;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Maps simulation ticks (60 per second) onto the local clock so a view can interpolate between the two latest
/// frames whatever the rate of the stream (30–60 Hz) and of the display. Rendering runs about one frame interval
/// behind the newest frame; when frames stop (pause, game over) the render tick stops at the newest frame.
/// </summary>
public sealed class MgClock
{
    private double _offset;          // local seconds − tick/60
    private bool _has;
    private int _lastTick = -1;
    private double _step = 1;        // smoothed ticks between frames
    private double _lastArrival;

    public int LastTick => _lastTick;
    /// <summary>Seconds since the newest frame arrived.</summary>
    public double Silence => Log.Now - _lastArrival;

    /// <summary>Call for every frame; returns false when the tick is not newer (duplicate).</summary>
    public bool OnFrame(int tick)
    {
        double now = Log.Now;
        if (tick < _lastTick - 30) { _has = false; _lastTick = -1; }   // the sim restarted
        if (tick <= _lastTick) return false;
        double sample = now - tick / 60.0;
        if (!_has || Math.Abs(sample - _offset) > 0.25) { _offset = sample; _has = true; }
        else _offset += (sample - _offset) * 0.08;
        if (_lastTick >= 0) _step += (Math.Clamp(tick - _lastTick, 1, 6) - _step) * 0.1;
        _lastTick = tick;
        _lastArrival = now;
        return true;
    }

    /// <summary>The (fractional) tick to draw now.</summary>
    public double RenderTick => _has ? Math.Min((Log.Now - _offset) * 60.0 - (_step + 0.5), _lastTick + 1.5) : 0;

    /// <summary>Interpolation factor between frames at ticks <paramref name="t0"/> and <paramref name="t1"/>.</summary>
    public float Alpha(int t0, int t1)
    {
        if (t1 <= t0) return 1f;
        return (float)Math.Clamp((RenderTick - t0) / (t1 - t0), 0.0, 1.2);
    }
}
