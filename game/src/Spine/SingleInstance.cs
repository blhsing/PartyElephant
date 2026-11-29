using System;
using System.Threading;

namespace PartyElephant.Game;

/// <summary>One game per Windows session: a named mutex held for the life of the process.</summary>
public static class SingleInstance
{
    private static Mutex? _mutex;

    /// <summary>True when this is the only running game (the mutex is now ours).</summary>
    public static bool Acquire()
    {
        try
        {
            _mutex = new Mutex(true, @"Local\PartyElephant.Game", out bool created);
            if (created) return true;
            try { if (_mutex.WaitOne(0)) return true; } catch (AbandonedMutexException) { return true; }
            _mutex.Dispose();
            _mutex = null;
            return false;
        }
        catch (Exception e)
        {
            Log.Warn("boot", "single-instance check failed: " + e.Message);
            return true;
        }
    }

    public static void Release()
    {
        try { _mutex?.ReleaseMutex(); } catch { }
        _mutex?.Dispose();
        _mutex = null;
    }
}
