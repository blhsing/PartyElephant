using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Godot;

namespace PartyElephant.Game;

/// <summary>
/// Game log (docs/ARCHITECTURE.md §0). One file per run: <c>%LOCALAPPDATA%\PartyElephant\logs\game_yyyyMMdd_HHmmss.log</c>
/// (or <c>&lt;--data dir&gt;\logs</c> when the game was started with <c>--data</c>); the newest 20 are kept.
/// Every line: seconds since start, level (DBG/INF/WRN/ERR), [category], message. Thread-safe.
/// Use from anywhere: <c>Log.Info("lobby", "…")</c>. The engine's own log is <c>user://logs/engine.log</c>.
/// </summary>
public static class Log
{
    private static StreamWriter? _w;
    private static readonly object Lock = new();
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    public static string Dir { get; private set; } = "";
    public static string FilePath { get; private set; } = "";
    public static bool Verbose;
    public static int ErrorCount, WarnCount;

    /// <summary>Seconds since the game process started (same clock as the log lines).</summary>
    public static double Now => Clock.Elapsed.TotalSeconds;

    public static void Init(string? dataDir)
    {
        if (_w is not null) return;
        try
        {
            string root = dataDir ?? Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData), "PartyElephant");
            Dir = Path.Combine(root, "logs");
            Directory.CreateDirectory(Dir);
            foreach (var old in new DirectoryInfo(Dir).GetFiles("game_*.log").OrderByDescending(f => f.CreationTimeUtc).Skip(19))
            {
                try { old.Delete(); } catch { }
            }
            FilePath = Path.Combine(Dir, $"game_{DateTime.Now:yyyyMMdd_HHmmss}.log");
            _w = new StreamWriter(new FileStream(FilePath, FileMode.Create, System.IO.FileAccess.Write, FileShare.ReadWrite), new UTF8Encoding(false)) { AutoFlush = true };
        }
        catch (Exception e)
        {
            GD.PrintErr("[log] cannot open log file: " + e.Message);
        }

        AppDomain.CurrentDomain.UnhandledException += (_, a) => Error("crash", "Unhandled exception", a.ExceptionObject as Exception);
        System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, a) => { Error("crash", "Unobserved task exception", a.Exception); a.SetObserved(); };

        Info("boot", $"==== 派對大象 Party Elephant {ProjectSettings.GetSetting("application/config/version")} ====");
        Info("boot", $"time={DateTime.Now:yyyy-MM-dd HH:mm:ss zzz} os={OS.GetName()} {OS.GetVersion()} locale={OS.GetLocale()}");
        Info("boot", $"gpu={RenderingServer.GetVideoAdapterName()} api={RenderingServer.GetVideoAdapterApiVersion()} engine={Engine.GetVersionInfo()["string"]} dotnet={System.Environment.Version} debug={OS.IsDebugBuild()}");
        Info("boot", $"exe={OS.GetExecutablePath()} userdir={OS.GetUserDataDir()} log={FilePath}");
        Info("boot", $"args=[{string.Join(' ', OS.GetCmdlineArgs())}] userargs=[{string.Join(' ', OS.GetCmdlineUserArgs())}]");
    }

    private static void Write(string level, string cat, string msg)
    {
        var line = $"{Clock.Elapsed.TotalSeconds,9:F3} {level} [{cat}] {msg}";
        lock (Lock)
        {
            try { _w?.WriteLine(line); } catch { }
        }
        if (level == "ERR") GD.PrintErr(line); else GD.Print(line);
    }

    public static void Debug(string cat, string msg) { if (Verbose) Write("DBG", cat, msg); }
    public static void Info(string cat, string msg) => Write("INF", cat, msg);
    public static void Warn(string cat, string msg) { WarnCount++; Write("WRN", cat, msg); }

    public static void Error(string cat, string msg, Exception? e = null)
    {
        ErrorCount++;
        Write("ERR", cat, e == null ? msg : $"{msg}: {e.GetType().Name}: {e.Message}\n{e.StackTrace}");
    }

    /// <summary>Runs an action and logs (instead of propagating) any exception, so one bad frame can't kill the game.</summary>
    public static void Guard(string cat, Action a)
    {
        try { a(); } catch (Exception e) { Error(cat, "guarded call failed", e); }
    }

    public static void Close()
    {
        Info("boot", $"shutdown errors={ErrorCount} warnings={WarnCount} uptime={Clock.Elapsed.TotalSeconds:F0}s");
        lock (Lock) { try { _w?.Flush(); _w?.Dispose(); } catch { } _w = null; }
    }
}
