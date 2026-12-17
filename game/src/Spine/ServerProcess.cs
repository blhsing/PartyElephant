using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Godot;

namespace PartyElephant.Game;

public enum ServerState { NotStarted, Starting, Running, External, Failed, Stopped }

/// <summary>
/// Starts PartyElephant.Server as a child process and keeps it tied to the game (Job Object: it dies with the game,
/// even on a crash). Where the server comes from, first match wins:
/// <list type="number">
/// <item><c>--server=&lt;exe&gt;</c> or env <c>PE_SERVER_EXE</c> (value <c>none</c> = start nothing, connect to a running server)</item>
/// <item><c>&lt;game dir&gt;\server\PartyElephant.Server.exe</c> (installed layout)</item>
/// <item>dev: <c>dotnet run --project &lt;repo&gt;/src/PartyElephant.Server --</c></item>
/// </list>
/// <c>--attach</c> also starts nothing. If a server already answers <c>/health</c> on the display port, the game
/// attaches to it instead of starting a second one. Pass-through switches: <c>--dev --bots N --data DIR --fresh
/// --no-network</c>.
/// </summary>
public sealed class ServerProcess
{
    public ServerState State { get; private set; } = ServerState.NotStarted;
    /// <summary>Why the server is not running (shown on the error screen).</summary>
    public string? Error { get; private set; }
    public string? CommandLine { get; private set; }
    public int? Pid => _proc is { HasExited: false } ? _proc.Id : null;
    public event Action? StateChanged;

    private Process? _proc;
    private JobObject? _job;
    private readonly LinkedList<string> _tail = new();
    private readonly object _tailLock = new();
    private double _startedAt;
    private bool _devRun;

    public const int DisplayPort = 47800;

    /// <summary>Last lines the server printed (stdout + stderr), oldest first.</summary>
    public IReadOnlyList<string> Tail { get { lock (_tailLock) return _tail.ToList(); } }

    /// <summary>Seconds the game waits for the first display connection before calling the start a failure.</summary>
    public double StartTimeout => _devRun ? 180 : 40;
    public double SecondsSinceStart => Log.Now - _startedAt;

    public static List<string> PassThroughArgs()
    {
        var a = new List<string>();
        if (Args.Has("dev")) a.Add("--dev");
        if (Args.Int("bots") is { } n) { a.Add("--bots"); a.Add(n.ToString()); }
        if (Args.Value("data") is { } d) { a.Add("--data"); a.Add(Path.GetFullPath(d)); }
        if (Args.Has("fresh")) a.Add("--fresh");
        if (Args.Has("no-network")) a.Add("--no-network");
        if (Args.Has("pop-itemtest")) a.Add("--pop-itemtest");
        if (Args.Int("dev-port") is { } dp) { a.Add("--dev-port"); a.Add(dp.ToString()); } // dev phone port (another server holds 47801 on a shared render host)
        if (Args.Has("fake-prices")) a.Add("--fake-prices"); // gift prices: a fixed 3-item estimate, no Codex (autoplay screenshots)
        if (Args.Int("seed") is { } seed) { a.Add("--seed"); a.Add(seed.ToString()); }
        if (Args.Value("label-style") is { } ls) { a.Add("--label-style"); a.Add(ls); }
        if (Args.Value("rally-time") is { } rt) { a.Add("--rally-time"); a.Add(rt); }
        if (Args.Value("rally-propshots-at") is { } ps) { a.Add("--rally-propshow"); a.Add(ps); }
        if (Args.Value("rally-critshots-at") is { } cs) { a.Add("--rally-critshow"); a.Add(cs); }       // dev: the server drives a kart into the snowman then (--rally-knock-shots pictures it)       // dev: the server drives a kart into the log then (RallyView.Loose.cs)
        return a;
    }

    public async Task StartAsync()
    {
        if (State is ServerState.Starting or ServerState.Running) return;
        Error = null;
        _startedAt = Log.Now;
        Set(ServerState.Starting);

        string? explicitExe = Args.Value("server") ?? System.Environment.GetEnvironmentVariable("PE_SERVER_EXE");
        if (Args.Has("attach") || string.Equals(explicitExe, "none", StringComparison.OrdinalIgnoreCase))
        {
            Log.Info("server", "not starting a server (--attach / PE_SERVER_EXE=none); connecting to a running one");
            Set(ServerState.External);
            return;
        }
        if (await HealthAsync())
        {
            Log.Warn("server", $"a server already answers on 127.0.0.1:{DisplayPort}; attaching to it instead of starting another");
            Set(ServerState.External);
            return;
        }

        var psi = new ProcessStartInfo
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8,
        };
        var pass = PassThroughArgs();
        string? installed = Path.Combine(Path.GetDirectoryName(OS.GetExecutablePath()) ?? ".", "server", "PartyElephant.Server.exe");
        if (!string.IsNullOrEmpty(explicitExe))
        {
            if (!File.Exists(explicitExe)) { Fail($"server not found: {explicitExe} (PE_SERVER_EXE / --server)"); return; }
            psi.FileName = explicitExe;
            psi.WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(explicitExe))!;
            _devRun = false;
        }
        else if (File.Exists(installed))
        {
            psi.FileName = installed;
            psi.WorkingDirectory = Path.GetDirectoryName(installed)!;
            _devRun = false;
        }
        else if (FindDevProject() is { } csproj)
        {
            psi.FileName = "dotnet";
            psi.WorkingDirectory = Path.GetDirectoryName(csproj)!;
            foreach (var x in new[] { "run", "--project", csproj, "--no-launch-profile", "--" }) psi.ArgumentList.Add(x);
            _devRun = true;
        }
        else
        {
            Fail("server not found: no server\\PartyElephant.Server.exe next to the game, no PE_SERVER_EXE, no src/PartyElephant.Server");
            return;
        }
        foreach (var x in pass) psi.ArgumentList.Add(x);
        CommandLine = psi.FileName + " " + string.Join(' ', psi.ArgumentList.Select(q => q.Contains(' ') ? $"\"{q}\"" : q));
        Log.Info("server", $"starting: {CommandLine}");

        try
        {
            _job ??= new JobObject();
            var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
            p.OutputDataReceived += (_, e) => OnLine(e.Data, false);
            p.ErrorDataReceived += (_, e) => OnLine(e.Data, true);
            p.Exited += (_, _) => OnExited(p);
            // The "ignore Ctrl+C" console flag is inherited by child processes. A game started from a shell or
            // installer may carry it; then the server would ignore the Ctrl+C that asks it to shut down cleanly
            // (BeginGracefulStop, and the installer's close step). Re-enable Ctrl+C processing before the start.
            if (OperatingSystem.IsWindows()) SetConsoleCtrlHandler(IntPtr.Zero, false);
            _stopRequestedAt = -1;
            if (!p.Start()) { Fail("the server process did not start"); return; }
            _job.Assign(p);
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            _proc = p;
            Log.Info("server", $"server pid {p.Id} ({(_devRun ? "dotnet run, first start may build" : "exe")})");
        }
        catch (Exception e)
        {
            Fail("could not start the server: " + e.Message);
        }
    }

    /// <summary>Called by the game when the display socket connected (the server is up).</summary>
    public void MarkConnected()
    {
        if (State == ServerState.Starting) Set(ServerState.Running);
    }

    /// <summary>Called every frame while not connected: turns a too-long start into a failure.</summary>
    public void CheckTimeout()
    {
        if (State == ServerState.Starting && _proc is not null && SecondsSinceStart > StartTimeout)
        {
            Fail($"the server did not answer within {StartTimeout:F0} s");
            Stop();
        }
    }

    public void Stop()
    {
        var p = _proc;
        _proc = null;
        if (p is not null)
        {
            try
            {
                if (!p.HasExited)
                {
                    Log.Warn("server", $"killing server pid {p.Id}" + (_stopRequestedAt > 0 ? $" (no clean exit {Log.Now - _stopRequestedAt:0.0} s after Ctrl+C)" : ""));
                    p.Kill(entireProcessTree: true);
                    p.WaitForExit(3000);
                }
                else Log.Info("server", $"server pid {p.Id} exited (code {SafeExitCode(p)})" + (_stopRequestedAt > 0 ? $" {Log.Now - _stopRequestedAt:0.0} s after Ctrl+C" : ""));
            }
            catch (Exception e) { Log.Warn("server", "stop: " + e.Message); }
        }
        _job?.Dispose();   // anything left in the job dies here
        _job = null;
        if (State != ServerState.Failed) Set(ServerState.Stopped);
    }

    private static int SafeExitCode(Process p) { try { return p.ExitCode; } catch { return -1; } }

    // ---- graceful stop: Ctrl+C on the server's own console (ASP.NET Core shuts down cleanly: the network module
    //      stops the game hotspot and restores the user's hotspot settings). docs/INSTALL.md relies on this. ----
    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)] private static extern bool AttachConsole(uint pid);
    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)] private static extern bool FreeConsole();
    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetConsoleCtrlHandler(IntPtr handler, bool add);
    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)] private static extern bool GenerateConsoleCtrlEvent(uint ctrlEvent, uint processGroupId);

    private double _stopRequestedAt = -1;

    /// <summary>True when there is no server child running (never started, exited, or attached to an external one).</summary>
    public bool HasExited => _proc is null || _proc.HasExited;

    /// <summary>
    /// Asks the server to shut down cleanly: Ctrl+C on its console (the child runs on its own hidden console).
    /// Returns false when there is nothing to stop or the signal could not be sent (then <see cref="Stop"/> kills it).
    /// Poll <see cref="HasExited"/>, then call <see cref="Stop"/> (which kills only if it is still running).
    /// </summary>
    public bool BeginGracefulStop()
    {
        var p = _proc;
        if (p is null || p.HasExited || !OperatingSystem.IsWindows()) return false;
        _stopRequestedAt = Log.Now;
        try
        {
            FreeConsole();                                   // leave our own console (if any) to join the server's
            if (!AttachConsole((uint)p.Id))
            {
                Log.Warn("server", $"AttachConsole({p.Id}) failed ({System.Runtime.InteropServices.Marshal.GetLastWin32Error()})");
                return false;
            }
            SetConsoleCtrlHandler(IntPtr.Zero, true);        // this process ignores the Ctrl+C it is about to send
            bool sent = GenerateConsoleCtrlEvent(0 /* CTRL_C_EVENT */, 0);
            FreeConsole();
            Log.Info("server", sent ? $"Ctrl+C sent to server pid {p.Id}; waiting for a clean exit" : "GenerateConsoleCtrlEvent failed");
            return sent;
        }
        catch (Exception e)
        {
            Log.Warn("server", "graceful stop failed: " + e.Message);
            return false;
        }
    }

    public async Task RestartAsync()
    {
        Stop();
        State = ServerState.NotStarted;
        await StartAsync();
    }

    private void OnLine(string? line, bool err)
    {
        if (line is null) return;
        lock (_tailLock)
        {
            _tail.AddLast(line);
            while (_tail.Count > 60) _tail.RemoveFirst();
        }
        string t = line.TrimStart();
        if (err || t.StartsWith("fail:") || t.StartsWith("crit:") || t.Contains("Unhandled exception")) Log.Warn("server", line);
        else if (t.StartsWith("warn:") || line.Contains("error", StringComparison.OrdinalIgnoreCase)) Log.Info("server", line);
        else Log.Debug("server", line);
    }

    private void OnExited(Process p)
    {
        if (!ReferenceEquals(p, _proc) || _stopRequestedAt > 0) return;
        int code = -1;
        try { code = p.ExitCode; } catch { }
        Log.Warn("server", $"server process exited (code {code})");
        Godot.Callable.From(() => Fail(code == 4 ? I18n.T("common.serverAlreadyRunning") : $"the server stopped (exit code {code})")).CallDeferred();
    }

    private void Fail(string why)
    {
        Error = why;
        Log.Error("server", why);
        Set(ServerState.Failed);
    }

    private void Set(ServerState s)
    {
        if (State == s) return;
        State = s;
        StateChanged?.Invoke();
    }

    private static async Task<bool> HealthAsync()
    {
        try
        {
            using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromMilliseconds(700) };
            var r = await http.GetAsync($"http://127.0.0.1:{DisplayPort}/health");
            return r.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    private static string? FindDevProject()
    {
        foreach (var start in new[] { ProjectSettings.GlobalizePath("res://"), OS.GetExecutablePath(), System.IO.Directory.GetCurrentDirectory() })
        {
            if (string.IsNullOrEmpty(start)) continue;
            for (var d = new DirectoryInfo(start); d is not null; d = d.Parent)
            {
                var c = Path.Combine(d.FullName, "src", "PartyElephant.Server", "PartyElephant.Server.csproj");
                if (File.Exists(c)) return c;
            }
        }
        return null;
    }
}
