using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace PartyElephant.Game;

/// <summary>
/// Makes PrtSc usable as the host's "copy the TV picture" key (PLAN §7). Windows never sends a key-down for PrtSc
/// to applications, and Windows 11 may bind it to the Snipping Tool overlay, which would steal focus from the
/// fullscreen game (and pause it). A low-level keyboard hook, on its own thread with its own message loop (so a slow
/// game frame can never delay system keyboard input), watches for PrtSc while our window is in the foreground,
/// swallows it and raises a flag polled by <see cref="Screenshot"/>. When the game is not focused the key is left
/// alone. A GetAsyncKeyState poll is the fallback when the hook is missing or was dropped by Windows.
/// Pattern proven in Ashen Abyss (WinKeys.cs): the hook is re-installed every 3 s because Windows silently removes
/// low-level hooks whose callback answered late, and a PrtSc that still reached Windows is overwritten on the
/// clipboard 350 ms later (see <see cref="ScreenClipboard"/>).
/// </summary>
public static class WinKeys
{
    private const int WH_KEYBOARD_LL = 13, WM_KEYUP = 0x0101, WM_SYSKEYUP = 0x0105, VK_SNAPSHOT = 0x2C, WM_QUIT = 0x0012;
    private const uint WM_TIMER = 0x0113;

    private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int ptX, ptY; }

    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hhk);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern int GetMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);
    [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint idThread, uint Msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);
    [DllImport("user32.dll")] private static extern UIntPtr SetTimer(IntPtr hWnd, UIntPtr nIDEvent, uint uElapse, IntPtr lpTimerFunc);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? lpModuleName);

    private static HookProc? _proc;           // keep the delegate alive
    private static IntPtr _hook;
    private static Thread? _thread;
    private static uint _threadId;
    private static volatile bool _pending;
    private static volatile int _seenKeys, _seenPrtSc;
    private static bool _pollWasDown, _focusedLastFrame;
    private static readonly uint Pid = (uint)Process.GetCurrentProcess().Id;

    public static bool HookInstalled => _hook != IntPtr.Zero;

    /// <summary>True when the foreground window belongs to this process.</summary>
    public static bool IsOurWindowFocused()
    {
        if (!OperatingSystem.IsWindows()) return true;
        var fg = GetForegroundWindow();
        if (fg == IntPtr.Zero) return false;
        GetWindowThreadProcessId(fg, out var pid);
        return pid == Pid;
    }

    public static void Start()
    {
        if (!OperatingSystem.IsWindows() || _thread != null) return;
        _thread = new Thread(() =>
        {
            try
            {
                _threadId = GetCurrentThreadId();
                _proc = Callback;
                _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
                if (_hook == IntPtr.Zero) { Log.Warn("input", $"PrtSc hook not installed (error {Marshal.GetLastWin32Error()}); using polling fallback"); return; }
                Log.Info("input", "PrtSc keyboard hook installed");
                SetTimer(IntPtr.Zero, UIntPtr.Zero, 3000, IntPtr.Zero);
                while (GetMessage(out var m, IntPtr.Zero, 0, 0) > 0)
                {
                    if (m.message != WM_TIMER) continue;
                    var fresh = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
                    if (fresh == IntPtr.Zero) continue;
                    var old = _hook;
                    _hook = fresh;
                    if (old != IntPtr.Zero) UnhookWindowsHookEx(old);
                }
            }
            catch (Exception e) { Log.Error("input", "keyboard hook thread failed", e); }
            finally
            {
                if (_hook != IntPtr.Zero) { UnhookWindowsHookEx(_hook); _hook = IntPtr.Zero; }
            }
        }) { IsBackground = true, Name = "PrtScHook" };
        _thread.Start();
    }

    private static IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var k = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
            _seenKeys++;
            if (k.vkCode == VK_SNAPSHOT)
            {
                _seenPrtSc++;
                if (IsOurWindowFocused())
                {
                    int msg = wParam.ToInt32();
                    if (msg == WM_KEYUP || msg == WM_SYSKEYUP) _pending = true;
                    return (IntPtr)1; // swallow: keeps the Snipping Tool overlay from opening over the game
                }
            }
        }
        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    /// <summary>Call once per frame. True when PrtSc was pressed since the last call.</summary>
    public static bool ConsumeScreenshotRequest()
    {
        if (!OperatingSystem.IsWindows()) return false;
        // Poll as well as hook. A key the hook swallowed never reaches the key state, so one press cannot fire both
        // paths; when Windows has dropped the hook, the poll still sees the key. Focus is remembered from the
        // previous frame because the system's capture overlay may take the foreground at the moment of release.
        short st = GetAsyncKeyState(VK_SNAPSHOT);
        bool down = (st & 0x8000) != 0;
        bool tapped = (st & 1) != 0 && !down && !_pollWasDown;
        bool focused = IsOurWindowFocused();
        bool poll = ((_pollWasDown && !down) || tapped) && (focused || _focusedLastFrame);
        _pollWasDown = down;
        _focusedLastFrame = focused;
        if (_pending) { _pending = false; Log.Info("input", "PrtSc received (keyboard hook)"); return true; }
        if (poll) { Log.Info("input", "PrtSc received (key-state poll; the hook did not see it)"); return true; }
        return false;
    }

    /// <summary>Test harness (<c>--prtsc-at</c>): raises the request flag (a synthetic key never reaches our own hook).</summary>
    public static void SimulatePrtSc() => _pending = true;

    public static void Stop()
    {
        if (_thread is null) return;
        Log.Info("input", $"keyboard hook saw {_seenKeys} key events, {_seenPrtSc} of them PrtSc");
        if (_threadId != 0) PostThreadMessage(_threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
    }
}
