using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace PartyElephant.Online.Hosting;

/// <summary>
/// The game loop's sleep: waits until a deadline or until <c>wake</c> is set, whichever comes first, and never spins. On Windows
/// it uses a high-resolution waitable timer (<c>CREATE_WAITABLE_TIMER_HIGH_RESOLUTION</c>, Windows 10 1803 / Server 2019 and later,
/// as on App Service), so a 16.7 ms tick sleeps about 16.7 ms instead of the 15.6 ms timer quantum's 15.6 or 31.2 ms (fewer
/// catch-up bursts). Elsewhere, or when the timer cannot be made, it falls back to <see cref="WaitHandle.WaitOne(int)"/> rounded up to
/// whole milliseconds (at least 1 ms, so a deadline under a millisecond away is not busy-waited either).
/// </summary>
internal sealed class LoopTimer : IDisposable
{
    private readonly WaitHandle? _timer;
    private readonly WaitHandle[]? _both;

    public LoopTimer(WaitHandle wake, bool highResolution = true)
    {
        Wake = wake;
        if (!highResolution || !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17134)) return;
        try
        {
            var h = CreateWaitableTimerExW(IntPtr.Zero, null, CreateWaitableTimerHighResolution, TimerAllAccess);
            if (h.IsInvalid) { h.Dispose(); return; }
            _timer = new TimerHandle(h);
            _both = [wake, _timer];
        }
        catch (Exception) { _timer = null; _both = null; } // no kernel32 export (old Windows): the fallback
    }

    public WaitHandle Wake { get; }

    /// <summary>True when the high-resolution timer is in use.</summary>
    public bool HighResolution => _timer is not null;

    /// <summary>Sleeps until <paramref name="deadline"/> (a <see cref="Stopwatch"/> timestamp) or until the wake handle is set. True
    /// when woken.</summary>
    public bool WaitUntil(long deadline)
    {
        long left = deadline - Stopwatch.GetTimestamp();
        if (left <= 0) return false;
        if (_timer is not null)
        {
            long due = -Math.Max(1, left * 10_000_000 / Stopwatch.Frequency);   // relative, in 100 ns units
            if (SetWaitableTimer(_timer.SafeWaitHandle, ref due, 0, IntPtr.Zero, IntPtr.Zero, false))
                return WaitHandle.WaitAny(_both!, 1000) == 0;
        }
        long ms = (left * 1000 + Stopwatch.Frequency - 1) / Stopwatch.Frequency;
        return Wake.WaitOne((int)Math.Clamp(ms, 1, 1000));
    }

    /// <summary>Sleeps up to <paramref name="ms"/> or until the wake handle is set. True when woken.</summary>
    public bool WaitMs(int ms) => Wake.WaitOne(ms);

    public void Dispose() => _timer?.Dispose();

    private sealed class TimerHandle : WaitHandle
    {
        public TimerHandle(SafeWaitHandle h) => SafeWaitHandle = h;
    }

    private const uint CreateWaitableTimerHighResolution = 0x2, TimerAllAccess = 0x1F0003;

    /// <summary>CPU time the calling thread has used, in milliseconds (Windows; null elsewhere).</summary>
    public static double? CurrentThreadCpuMs()
    {
        if (!OperatingSystem.IsWindows()) return null;
        try { return GetThreadTimes(GetCurrentThread(), out _, out _, out long kernel, out long user) ? (kernel + user) / 10_000.0 : null; }
        catch (Exception) { return null; }
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentThread();

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetThreadTimes(IntPtr thread, out long creation, out long exit, out long kernel, out long user);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeWaitHandle CreateWaitableTimerExW(IntPtr attributes, string? name, uint flags, uint access);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWaitableTimer(SafeWaitHandle timer, ref long dueTime, int period, IntPtr completion, IntPtr arg,
        [MarshalAs(UnmanagedType.Bool)] bool resume);
}
