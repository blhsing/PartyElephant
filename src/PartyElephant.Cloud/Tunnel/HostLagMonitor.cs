using System.Diagnostics;

namespace PartyElephant.Cloud.Tunnel;

/// <summary>
/// Measures how late a dedicated thread wakes from a 50 ms sleep: the time the whole process (or the App Service instance
/// under it) was frozen, e.g. by a starved CPU or paging. Every request through the front stalls for that long, whatever
/// the tunnel does. Reported in <c>/_tunnel/status</c> (<see cref="Snapshot"/>).
/// </summary>
public sealed class HostLagMonitor
{
    private const int TickMs = 50;
    private const int ReportOverMs = 200;
    private readonly object _gate = new();
    private readonly Queue<(DateTime At, int Ms)> _events = new();     // lags over ReportOverMs, last 15 minutes
    private readonly int[] _maxPerMinute = new int[15];                 // worst lag in each of the last 15 minutes
    private long _minute = -1;

    public static HostLagMonitor Instance { get; } = new();

    private HostLagMonitor()
    {
        new Thread(Run) { IsBackground = true, Name = "host lag monitor", Priority = ThreadPriority.AboveNormal }.Start();
    }

    private void Run()
    {
        var sw = Stopwatch.StartNew();
        var last = sw.ElapsedMilliseconds;
        while (true)
        {
            Thread.Sleep(TickMs);
            var now = sw.ElapsedMilliseconds;
            var lag = (int)Math.Max(0, now - last - TickMs);
            last = now;
            lock (_gate)
            {
                var minute = now / 60_000;
                if (minute != _minute)
                {
                    for (var m = Math.Max(_minute + 1, minute - 14); m <= minute; m++) _maxPerMinute[m % 15] = 0;
                    _minute = minute;
                }
                ref var max = ref _maxPerMinute[minute % 15];
                if (lag > max) max = lag;
                if (lag > ReportOverMs)
                {
                    _events.Enqueue((DateTime.UtcNow, lag));
                    while (_events.Count > 0 && (_events.Count > 500 || DateTime.UtcNow - _events.Peek().At > TimeSpan.FromMinutes(15))) _events.Dequeue();
                }
            }
        }
    }

    /// <summary>Worst lag per minute (latest first), and the recent lags over 200 ms (UTC, latest last).</summary>
    public object Snapshot()
    {
        lock (_gate)
        {
            var perMinute = Enumerable.Range(0, 15).Select(i => _minute - i < 0 ? 0 : _maxPerMinute[(int)((_minute - i) % 15)]).ToArray();
            var cutoff = DateTime.UtcNow.AddMinutes(-5);
            return new
            {
                note = "how late a 50 ms sleep woke up: the whole instance was frozen that long",
                worstMsPerMinute = perMinute,
                over200msLast5Min = _events.Count(e => e.At >= cutoff),
                recent = _events.Reverse().Take(30).Reverse().Select(e => $"{e.At:HH:mm:ss.f}={e.Ms}").ToArray(),
            };
        }
    }
}
