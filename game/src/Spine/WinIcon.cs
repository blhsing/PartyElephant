using System;
using System.Runtime.InteropServices;
using Godot;

namespace PartyElephant.Game;

/// <summary>
/// Sharp window / taskbar icon on Windows at any display scaling. Godot's own <c>windows_native_icon</c> loader
/// always takes the 16 px entry of app.ico as the small icon and the 256 px entry as the big one, and lets Windows
/// stretch them to the system sizes: at 250 % the title bar and taskbar showed a 16 px icon blown up to 40 px.
/// This re-sets both icons from app.ico at the exact sizes Windows asks for at the window's DPI (SM_CXSMICON /
/// SM_CXICON), picking the matching hand-hinted entry (16-96 px are made by assets-src/branding/icon_small.py), and
/// again when the window moves to a monitor with another DPI.
/// </summary>
public static class WinIcon
{
    private const int SM_CXICON = 11, SM_CXSMICON = 49;
    private const uint WM_SETICON = 0x0080;

    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int GetSystemMetricsForDpi(int nIndex, uint dpi);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr CreateIconFromResourceEx(byte[] presbits, uint dwResSize, bool fIcon, uint dwVer, int cxDesired, int cyDesired, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr hIcon);

    private static byte[]? _ico;
    private static uint _dpi;
    private static IntPtr _small, _big;
    private static double _check;

    public static void Apply()
    {
        if (!OperatingSystem.IsWindows() || DisplayServer.GetName() != "Windows") return;
        try
        {
            var hwnd = (IntPtr)DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle);
            if (hwnd == IntPtr.Zero) return;
            uint dpi = GetDpiForWindow(hwnd);
            if (dpi == 0) dpi = 96;
            if (dpi == _dpi) return;
            if (_ico == null)
            {
                var path = ProjectSettings.GetSetting("application/config/windows_native_icon").AsString();
                if (string.IsNullOrEmpty(path)) return;
                _ico = Godot.FileAccess.GetFileAsBytes(path);
                if (_ico.Length < 6) { Log.Warn("window", $"icon file '{path}' missing or empty"); _ico = null; return; }
            }
            int cs = GetSystemMetricsForDpi(SM_CXSMICON, dpi), cb = GetSystemMetricsForDpi(SM_CXICON, dpi);
            IntPtr small = Load(cs, out int es), big = Load(cb, out int eb);
            if (small == IntPtr.Zero || big == IntPtr.Zero) { Log.Warn("window", "icon: CreateIconFromResourceEx failed"); return; }
            SendMessage(hwnd, WM_SETICON, (IntPtr)0, small);   // ICON_SMALL first (the usual order)
            SendMessage(hwnd, WM_SETICON, (IntPtr)1, big);     // ICON_BIG
            if (_small != IntPtr.Zero) DestroyIcon(_small);
            if (_big != IntPtr.Zero) DestroyIcon(_big);
            _small = small; _big = big; _dpi = dpi;
            Log.Info("window", $"icon dpi {dpi}: small {cs}px (entry {es}), big {cb}px (entry {eb})");
        }
        catch (Exception e) { Log.Warn("window", "icon: " + e.Message); }
    }

    /// <summary>Call every frame; re-applies at most once a second when the window's DPI changed.</summary>
    public static void Tick(double delta)
    {
        if (_dpi == 0 || (_check += delta) < 1.0) return;
        _check = 0;
        Apply();
    }

    /// <summary>Icon from the smallest entry at least <paramref name="px"/> wide (else the largest), created at px.</summary>
    private static IntPtr Load(int px, out int entry)
    {
        var b = _ico!;
        int count = BitConverter.ToUInt16(b, 4), best = -1, bestW = 0, largest = -1, largestW = 0;
        for (int i = 0; i < count; i++)
        {
            int e = 6 + 16 * i, w = b[e] == 0 ? 256 : b[e];
            if (w >= px && (best < 0 || w < bestW)) { best = i; bestW = w; }
            if (w > largestW) { largest = i; largestW = w; }
        }
        if (best < 0) { best = largest; bestW = largestW; }
        entry = bestW;
        int o = 6 + 16 * best, len = BitConverter.ToInt32(b, o + 8), off = BitConverter.ToInt32(b, o + 12);
        var data = new byte[len];
        Array.Copy(b, off, data, 0, len);
        return CreateIconFromResourceEx(data, (uint)len, true, 0x00030000, px, px, 0);
    }
}
