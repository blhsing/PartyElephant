using System;

namespace PartyElephant.Game.Minigames;

/// <summary>
/// Maps simulation ticks (60 per second) onto the local clock so a view can interpolate between frames whatever
/// the rate of the stream (30–60 Hz) and of the display.
/// <para>
/// Frames do not arrive evenly: the server, the network and a busy TV machine bunch them up. The clock therefore
/// tracks the earliest arrival (the base latency) and how late frames typically come after it (the jitter), and
/// renders far enough behind the newest frame that a frame is nearly always there to interpolate towards. The
/// render tick never steps backwards: it runs at the local clock and drifts by at most ±8% towards its target, so
/// a late frame slows the picture a little instead of snapping karts back and forth. When frames stop (pause, game
/// over) the render tick stops just past the newest frame.
/// </para>
/// <para>
/// <see cref="Buffered"/> = false (views that keep only the two latest frames) keeps the delay at about one frame
/// interval; views that keep a history (<see cref="MgTrack{T}"/>) set it to true and get the jitter margin too.
/// </para>
/// </summary>
public sealed class MgClock
{
    private double _base;            // local seconds − tick/60 of the earliest recent arrival
    private double _jitter;          // smoothed lateness after _base (s)
    private bool _has;
    private int _lastTick = -1;
    private double _step = 1;        // smoothed ticks between frames
    private double _lastArrival;
    private double _render = double.NaN, _renderAt;
    private readonly Func<double> _now;

    /// <param name="now">The local clock in seconds (the game passes Log.Now; tests pass a simulated clock).</param>
    public MgClock(Func<double> now) { _now = now; }

    /// <summary>The view keeps a frame history: render behind by the jitter margin too.</summary>
    public bool Buffered { get; set; }
    public int LastTick => _lastTick;
    /// <summary>Seconds since the newest frame arrived.</summary>
    public double Silence => _now() - _lastArrival;
    /// <summary>The current render delay behind the newest frame's nominal arrival (ticks), for diagnostics.</summary>
    public double DelayTicks => _step + 0.5 + (Buffered ? Math.Clamp(_jitter * 60.0 * 2.5 + 1.0, 1.0, 9.0) : Math.Min(_jitter * 60.0, 4.0));

    /// <summary>Call for every frame; returns false when the tick is not newer (duplicate).</summary>
    public bool OnFrame(int tick) => OnFrame(tick, _now());

    public bool OnFrame(int tick, double now)
    {
        if (tick < _lastTick - 30) { _has = false; _lastTick = -1; _render = double.NaN; }   // the sim restarted
        if (tick <= _lastTick) return false;
        double sample = now - tick / 60.0;
        if (!_has || Math.Abs(sample - _base) > 0.5) { _base = sample; _jitter = 0; _has = true; _render = double.NaN; }
        else
        {
            double late = sample - _base;
            if (late < 0) { _base = sample; late = 0; }                 // an earlier arrival than any recent one
            else _base += late * 0.004;                                 // creep up slowly so an old early outlier fades
            _jitter += (late - _jitter) * (late > _jitter ? 0.2 : 0.02);  // rise fast, fall slowly
        }
        if (_lastTick >= 0) _step += (Math.Clamp(tick - _lastTick, 1, 6) - _step) * 0.1;
        _lastTick = tick;
        _lastArrival = now;
        return true;
    }

    /// <summary>The (fractional) tick to draw now.</summary>
    public double RenderTick => RenderTickAt(_now());

    public double RenderTickAt(double now)
    {
        if (!_has) return 0;
        double target = (now - _base) * 60.0 - DelayTicks;
        double cap = _lastTick + 1.5;
        if (double.IsNaN(_render) || Math.Abs(target - _render) > 30) { _render = Math.Min(target, cap); _renderAt = now; return _render; }
        double el = now - _renderAt;
        if (el > 0)
        {
            double nominal = _render + el * 60.0;
            double drift = Math.Clamp(target - nominal, -0.08 * el * 60.0, 0.08 * el * 60.0);
            _render = Math.Max(_render, Math.Min(nominal + drift, cap));
            _renderAt = now;
        }
        return _render;
    }

    /// <summary>Interpolation factor between frames at ticks <paramref name="t0"/> and <paramref name="t1"/>.</summary>
    public float Alpha(int t0, int t1)
    {
        if (t1 <= t0) return 1f;
        return (float)Math.Clamp((RenderTick - t0) / (t1 - t0), 0.0, 1.2);
    }
}

/// <summary>
/// A short history of timed states for one object (a kart), so a view can interpolate at the clock's render tick
/// between the two states around it instead of only the two newest ones.
/// </summary>
public sealed class MgTrack<T>
{
    private readonly int[] _ticks;
    private readonly T[] _states;
    private int _head, _count;

    public MgTrack(int capacity = 16) { _ticks = new int[capacity]; _states = new T[capacity]; }

    public int Count => _count;
    public void Clear() { _count = 0; _head = 0; }

    public void Push(int tick, T state)
    {
        if (_count > 0 && tick <= TickAt(_count - 1)) { if (tick < TickAt(_count - 1) - 30) Clear(); else return; }
        _ticks[_head] = tick; _states[_head] = state;
        _head = (_head + 1) % _ticks.Length;
        if (_count < _ticks.Length) _count++;
    }

    private int Slot(int i) => (_head - _count + i + _ticks.Length * 2) % _ticks.Length;   // i = 0 oldest
    private int TickAt(int i) => _ticks[Slot(i)];

    /// <summary>The two states around <paramref name="renderTick"/> and the factor between them (0..1; up to
    /// <paramref name="maxExtra"/> past the newest when the stream runs dry).</summary>
    public bool Sample(double renderTick, out T a, out T b, out float alpha, float maxExtra = 0.15f)
    {
        a = default!; b = default!; alpha = 0;
        if (_count == 0) return false;
        if (_count == 1) { a = b = _states[Slot(0)]; alpha = 1; return true; }
        for (int i = _count - 1; i >= 1; i--)
        {
            int t0 = TickAt(i - 1);
            if (renderTick >= t0)
            {
                int t1 = TickAt(i);
                a = _states[Slot(i - 1)]; b = _states[Slot(i)];
                alpha = (float)Math.Clamp((renderTick - t0) / Math.Max(1, t1 - t0), 0.0, i == _count - 1 ? 1.0 + maxExtra : 1.0);
                return true;
            }
        }
        a = _states[Slot(0)]; b = _states[Slot(1)]; alpha = 0;
        return true;
    }
}
