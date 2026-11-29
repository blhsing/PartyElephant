using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace PartyElephant.Game;

/// <summary>
/// One game per machine (all Windows sessions, e.g. a Remote Desktop login too): a named mutex in the Global
/// namespace held for the life of the process. Two games would fight over the hotspot and the server's ports.
/// A second launch brings the running game's window to the front instead.
/// </summary>
public static class SingleInstance
{
    private const string Name = "PartyElephant.Game";
    private static Mutex? _mutex;

    /// <summary>True when this is the only running game (the mutex is now ours).</summary>
    public static bool Acquire()
    {
        _mutex = TryOpen(@"Global\" + Name) ?? TryOpen(@"Local\" + Name);   // Local only if Global is refused
        if (_mutex is null) return true;   // cannot check at all: let it run rather than block the party
        try
        {
            if (_mutex.WaitOne(0)) return true;
        }
        catch (AbandonedMutexException) { return true; }   // a previous game crashed while holding it
        _mutex.Dispose();
        _mutex = null;
        return false;
    }

    private static Mutex? TryOpen(string name)
    {
        try { return new Mutex(false, name); }
        catch (UnauthorizedAccessException e) { Log.Warn("boot", $"single-instance mutex {name}: {e.Message}"); return null; }
        catch (Exception e) { Log.Warn("boot", $"single-instance check failed ({name}): {e.Message}"); return null; }
    }

    /// <summary>Brings the other running game's window to the front (same session only). True if one was found.</summary>
    public static bool ActivateOther()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            var me = Process.GetCurrentProcess();
            foreach (var p in Process.GetProcessesByName(me.ProcessName))
            {
                using (p)
                {
                    if (p.Id == me.Id || p.SessionId != me.SessionId) continue;
                    IntPtr h = p.MainWindowHandle;
                    if (h == IntPtr.Zero) continue;
                    if (IsIconic(h)) ShowWindow(h, 9 /* SW_RESTORE */);
                    SetForegroundWindow(h);
                    return true;
                }
            }
        }
        catch (Exception e) { Log.Warn("boot", "could not activate the running game: " + e.Message); }
        return false;
    }

    public static void Release()
    {
        try { _mutex?.ReleaseMutex(); } catch { }
        _mutex?.Dispose();
        _mutex = null;
    }

    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
}
