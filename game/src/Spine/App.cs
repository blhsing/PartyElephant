using System;
using System.Linq;
using Godot;
using PartyElephant.Core;

namespace PartyElephant.Game;

/// <summary>
/// Autoload <c>/root/App</c>, the first thing that runs: log, single instance, window mode, language, audio,
/// screenshot hook, host input, test harness, and the server child process (<see cref="Server"/>). Quit through
/// <see cref="Quit"/> so the server is stopped and the log closed (closing the window does the same).
/// </summary>
public partial class App : Node
{
    public static App Instance { get; private set; } = null!;
    public ServerProcess Server { get; } = new();
    public bool Quitting { get; private set; }

    private bool _displayPrefsApplied, _quitDone;

    public override void _EnterTree()
    {
        Instance = this;
        ProcessMode = ProcessModeEnum.Always;
        Log.Verbose = Args.Has("verbose");
        Log.Init(Args.Value("data") is { } d ? System.IO.Path.GetFullPath(d) : null);
        GetTree().AutoAcceptQuit = false;

        if (!SingleInstance.Acquire())
        {
            Log.Warn("boot", "another Party Elephant is already running; quitting");
            // only one language on screen: --lang if given, else the OS language (the server's setting is unknown here)
            I18n.Init();
            // bring the running game forward; only if it lives elsewhere (another Windows session) say so
            if (!Args.Autoplay && !SingleInstance.ActivateOther())
                OS.Alert(I18n.T("common.alreadyRunning"), I18n.T("common.appName"));
            Quitting = true;
            Callable.From(() => GetTree().Quit(3)).CallDeferred();
            return;
        }

        ApplyWindowMode(!Args.Windowed);
        WinIcon.Apply();   // sharp title-bar / taskbar icon at the window's DPI (Godot stretches the 16 px one)
        I18n.Init();
        // window title in the current language only; follows the language setting once the server's arrives
        DisplayServer.WindowSetTitle(I18n.T("common.appName"));
        I18n.LanguageChanged += () => DisplayServer.WindowSetTitle(I18n.T("common.appName"));
        AddChild(new AudioService { Name = "Audio" });
        AddChild(new Screenshot { Name = "Screenshot" });
        AddChild(new HostInput { Name = "HostInput" });
        AddChild(new Harness { Name = "Harness" });
        if (Args.Autoplay) AddChild(new Autoplay { Name = "Autoplay" });
        AddChild(new PipelineWarmup { Name = "PipelineWarmup" });   // lobby (or --warmup) pipeline warm-up
        WinKeys.Start();
    }

    /// <summary>Hard frame cap: vsync alone lets a high-refresh screen, a hidden window or a driver without vsync render far past 60, and the GPU
    /// (a shared iGPU at parties) has crashed under that load. The broadcast is designed for 60.</summary>
    public const int MaxFps = 60;

    public override void _Ready()
    {
        Engine.MaxFps = MaxFps;
        RenderScale.Attach(GetTree().Root);
        if (Quitting) return;
        // GameClient is the next autoload: it exists after this frame's tree setup.
        Callable.From(LateInit).CallDeferred();
        if (PipelineWarmup.CliMode) { Log.Info("boot", "--warmup: no server; warming the pipelines, then quitting"); return; }
        _ = Server.StartAsync();
    }

    private void LateInit()
    {
        var c = GameClient.Instance;
        c.LinkChanged += l => { if (l == LinkState.Connected) Server.MarkConnected(); };
        c.SessionChanged += OnSession;
    }

    public override void _Process(double delta)
    {
        WinIcon.Tick(delta);
        if (_quitDeadline > 0)
        {
            if (Server.HasExited || Log.Now > _quitDeadline) FinishQuit();
            return;
        }
        if (!Quitting && !PipelineWarmup.CliMode && GameClient.Instance is { IsConnected: false }) Server.CheckTimeout();
    }

    private void OnSession(SessionView s)
    {
        I18n.FromSettings(s.Settings);
        AudioService.Instance?.Apply(s.Settings);
        if (!_displayPrefsApplied)
        {
            _displayPrefsApplied = true;
            if (s.Settings.Display.TryGetValue("resolution", out var res) && ParseResolution(res) is not null) Resolution = res;
            if (!Args.Windowed && s.Settings.Display.TryGetValue("fullscreen", out var fs) && fs == "false") ApplyWindowMode(false);
            else ApplyResolution();
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest) Quit();
    }

    public bool IsFullscreen => DisplayServer.WindowGetMode() is DisplayServer.WindowMode.Fullscreen or DisplayServer.WindowMode.ExclusiveFullscreen;

    /// <summary>Borderless fullscreen (default) or a 1600×900 window (<c>--win</c>, F11).</summary>
    public void ApplyWindowMode(bool fullscreen)
    {
        if (fullscreen)
        {
            if (!IsFullscreen) DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
        }
        else if (IsFullscreen || DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Maximized)
        {
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
            var screen = DisplayServer.ScreenGetUsableRect();
            var size = new Vector2I(Math.Min(1600, screen.Size.X), Math.Min(900, screen.Size.Y));
            DisplayServer.WindowSetSize(size);
            DisplayServer.WindowSetPosition(screen.Position + (screen.Size - size) / 2);
        }
        ApplyResolution();
    }

    // ---------------- resolution (settings.display["resolution"]: "native" or "WxH"; this computer's preference)

    private static readonly Vector2I[] StandardResolutions =
        [new(3840, 2160), new(3200, 1800), new(2560, 1440), new(1920, 1080), new(1600, 900), new(1280, 720), new(960, 540)];

    /// <summary>The chosen resolution: "native" (default, the screen's own size) or "WxH".</summary>
    public string Resolution { get; private set; } = "native";

    /// <summary>The size of the screen the window is on.</summary>
    public static Vector2I NativeSize => DisplayServer.ScreenGetSize(DisplayServer.WindowGetCurrentScreen());

    /// <summary>"native" first, then the standard 16:9 sizes smaller than the screen.</summary>
    public static string[] ResolutionChoices()
    {
        var n = NativeSize;
        return ["native", .. StandardResolutions.Where(r => r.X <= n.X && r.Y <= n.Y && r != n).Select(r => $"{r.X}x{r.Y}")];
    }

    public static Vector2I? ParseResolution(string? id)
    {
        if (id is null) return null;
        var p = id.Split('x');
        return p.Length == 2 && int.TryParse(p[0], out int w) && int.TryParse(p[1], out int h) && w >= 320 && h >= 240 ? new Vector2I(w, h) : null;
    }

    /// <summary>
    /// Full screen: the window always covers the whole screen (borderless), and the 3D picture is rendered at the
    /// chosen resolution and scaled up to fill it, while text and the 2D overlays stay sharp at the screen's own
    /// size. Windowed: the window takes the chosen size (fitted to the screen).
    /// </summary>
    public void ApplyResolution()
    {
        var native = NativeSize;
        var target = ParseResolution(Resolution);
        if (IsFullscreen)
        {
            RenderScale.SetTarget(target);   // 3D at the chosen size, FSR 1 up to the screen (RenderScale)
            Log.Info("boot", $"resolution {Resolution} on a {native.X}x{native.Y} screen");
        }
        else
        {
            RenderScale.SetTarget(target);   // the window takes that size below, so the 3D renders 1:1
            if (target is { } t && !Args.Windowed)
            {
                var screen = DisplayServer.ScreenGetUsableRect();
                var size = new Vector2I(Math.Min(t.X, screen.Size.X), Math.Min(t.Y, screen.Size.Y));
                DisplayServer.WindowSetSize(size);
                DisplayServer.WindowSetPosition(screen.Position + (screen.Size - size) / 2);
                Log.Info("boot", $"resolution {Resolution}: window {size.X}x{size.Y}");
            }
        }
    }

    /// <summary>Settings page: applies and remembers the resolution in settings.display["resolution"].</summary>
    public void SetResolution(string id)
    {
        if (id != "native" && ParseResolution(id) is null) return;
        Resolution = id;
        ApplyResolution();
        GameClient.Instance?.ChangeSettings(s =>
        {
            var d = new System.Collections.Generic.Dictionary<string, string>(s.Display) { ["resolution"] = id };
            return s with { Display = d };
        });
    }

    /// <summary>F11: toggles and remembers the choice in settings.display["fullscreen"].</summary>
    public void ToggleFullscreen()
    {
        bool full = !IsFullscreen;
        ApplyWindowMode(full);
        Log.Info("boot", $"fullscreen={full}");
        GameClient.Instance?.ChangeSettings(s =>
        {
            var d = new System.Collections.Generic.Dictionary<string, string>(s.Display) { ["fullscreen"] = full ? "true" : "false" };
            return s with { Display = d };
        });
    }

    /// <summary>Seconds the game waits for the server's clean exit (hotspot restore) before killing it.</summary>
    public const double ServerStopSeconds = 12;
    private double _quitDeadline = -1;
    private int _exitCode;

    /// <summary>
    /// Quits without any confirmation (also on WM_CLOSE / window close, which the installer and uninstaller rely
    /// on): asks the server to shut down cleanly (Ctrl+C on its console, so it restores the user's hotspot settings),
    /// waits up to <see cref="ServerStopSeconds"/> while the game keeps drawing, kills it if needed, then exits.
    /// </summary>
    public void Quit(int code = 0)
    {
        if (_quitDone) return;
        _quitDone = true;
        Quitting = true;
        _exitCode = code;
        Log.Info("boot", "quitting");
        Screenshot.Instance?.Flush();
        GameClient.Instance?.Close();   // an open display socket would hold up the server's shutdown
        if (Server.BeginGracefulStop()) { _quitDeadline = Log.Now + ServerStopSeconds; return; }
        FinishQuit();
    }

    private void FinishQuit()
    {
        _quitDeadline = -1;
        Server.Stop();
        WinKeys.Stop();
        SingleInstance.Release();
        Log.Close();
        GetTree().Quit(_exitCode);
    }
}
