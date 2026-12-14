using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using PartyElephant.Core;

namespace PartyElephant.Game;

/// <summary>
/// Decides what is on the TV (docs/ARCHITECTURE.md §5). From bottom to top:
/// <list type="number">
/// <item>the 3D world with the running minigame view (<see cref="MinigameHost"/>; HUD CanvasLayer 1)</item>
/// <item>layer "phase" (CanvasLayer 10): one screen for the current phase key (<see cref="ScreenKeys"/>), or
///       <c>connecting</c> / <c>serverError</c></item>
/// <item>layer "overlay" (CanvasLayer 20): <c>pause</c> while paused or counting down to resume, then <c>hostMenu</c>
///       while open (Esc), then overlays pushed with <see cref="PushOverlay"/></item>
/// <item>layer "system" (CanvasLayer 30): always-on screens (<c>announcer</c>)</item>
/// </list>
/// Screens come from the <see cref="ScreenRegistry"/>; this class never names a concrete screen type.
/// </summary>
public partial class ScreenRouter : Node
{
    public static ScreenRouter Instance { get; private set; } = null!;

    /// <summary>Opening the host menu during a round, the podium or the white elephant pauses the game (manual pause),
    /// and closing it resumes when nothing else holds the game. Set false to leave pausing to the menu itself.</summary>
    public static bool PauseWithHostMenu { get; set; } = true;

    public bool HostMenuOpen { get; private set; }
    public string? PhaseKey => _phase?.key;
    /// <summary>Raised after the host menu opened or closed.</summary>
    public event Action<bool>? HostMenuChanged;
    /// <summary>Raised after the phase screen changed (new key).</summary>
    public event Action<string>? PhaseScreenChanged;

    private CanvasLayer _phaseLayer = null!, _overlayLayer = null!, _systemLayer = null!;
    private (string key, Control node)? _phase;
    private readonly List<(string key, Control node)> _overlays = new();
    private readonly List<string> _pushed = new();
    private readonly List<(string key, Control node)> _always = new();
    private bool _pausedByMenu;
    private double _linkDownSince = -1;

    public override void _EnterTree()
    {
        Instance = this;
        ProcessMode = ProcessModeEnum.Always;
        _phaseLayer = new CanvasLayer { Layer = 10, Name = "PhaseLayer" };
        _overlayLayer = new CanvasLayer { Layer = 20, Name = "OverlayLayer" };
        _systemLayer = new CanvasLayer { Layer = 30, Name = "SystemLayer" };
        AddChild(new MinigameHost { Name = "MinigameHost" });
        AddChild(new Commentary.BroadcastController { Name = "Broadcast" });   // the live hosts: drives itself from the session and the frames
        AddChild(_phaseLayer);
        AddChild(_overlayLayer);
        AddChild(_systemLayer);
    }

    public override void _Ready()
    {
        var c = GameClient.Instance;
        c.SessionChanged += OnSession;
        c.FrameReceived += (g, f) => MinigameHost.Instance.OnFrame(g, f);
        c.Event += OnEvent;
        c.LinkChanged += _ => Refresh();
        I18n.LanguageChanged += () => ForEachScreen(s => s.OnLanguageChanged());
        App.Instance.Server.StateChanged += Refresh;
        foreach (var key in new[] { ScreenKeys.Announcer })
        {
            var node = Build(key, _systemLayer);
            if (node is not null)
            {
                node.MouseFilter = Control.MouseFilterEnum.Ignore;
                _always.Add((key, node));
            }
        }
        Refresh();
    }

    public override void _ExitTree()
    {
        var c = GameClient.Instance;
        if (c is not null) { c.SessionChanged -= OnSession; c.Event -= OnEvent; }
    }

    public override void _Process(double delta)
    {
        // the connecting screen appears only when the link has been down for a moment (no flicker on reconnects)
        bool down = !GameClient.Instance.IsConnected;
        if (down && _linkDownSince < 0) _linkDownSince = Log.Now;
        if (!down) _linkDownSince = -1;
        if (down && Log.Now - _linkDownSince > 2 && _phase?.key is not (ScreenKeys.Connecting or ScreenKeys.ServerError)) Refresh();
    }

    // ================================================================ public API

    /// <summary>Opens/closes the host menu (Esc does this through <see cref="Back"/>).</summary>
    public void SetHostMenu(bool open)
    {
        if (open == HostMenuOpen) return;
        HostMenuOpen = open;
        Log.Info("router", open ? "host menu opened" : "host menu closed");
        var s = GameClient.Instance.Session;
        if (PauseWithHostMenu && s is not null)
        {
            bool pausable = s.Phase is not (Phase.Lobby or Phase.Finished);
            if (open && pausable && !s.Paused) { _pausedByMenu = true; GameClient.Instance.Pause(); }
            else if (!open && _pausedByMenu)
            {
                _pausedByMenu = false;
                // a graphics adjustment made meanwhile keeps holding the game on its own (it ends with Ready or after a minute)
                if (s.PauseReasons.All(r => r.Reason is PauseReason.Manual or PauseReason.GraphicsAdjust)) GameClient.Instance.Resume();
            }
        }
        AudioService.Sfx(open ? "ui_pause" : "ui_resume");
        Refresh();
        HostMenuChanged?.Invoke(open);
    }

    public void ToggleHostMenu() => SetHostMenu(!HostMenuOpen);

    /// <summary>Opens a registered screen as an overlay above the host menu (e.g. a confirmation or a gallery zoom).</summary>
    public void PushOverlay(string key)
    {
        _pushed.Add(key);
        Refresh();
    }

    /// <summary>Closes the top-most pushed overlay with this key (or the top-most one when key is null).</summary>
    public void PopOverlay(string? key = null)
    {
        int i = key is null ? _pushed.Count - 1 : _pushed.LastIndexOf(key);
        if (i < 0) return;
        _pushed.RemoveAt(i);
        Refresh();
    }

    /// <summary>
    /// Esc / back: asks the top-most screen first (<see cref="ScreenBase.OnBack"/>), then closes the top pushed
    /// overlay, then toggles the host menu.
    /// </summary>
    public void Back()
    {
        var top = _overlays.Count > 0 ? _overlays[^1].node : _phase?.node;
        if (top is ScreenBase sb && sb.OnBack()) return;
        if (_pushed.Count > 0) { PopOverlay(); return; }
        ToggleHostMenu();
    }

    /// <summary>The live screen instance for a key, if shown (phase, overlay or always-on).</summary>
    private readonly List<CanvasItem> _captureHidden = new();

    /// <summary>
    /// Screen capture (<see cref="Screenshot"/>): hides what is not "the game" for one picture — the host menu, the
    /// pause screen while the host menu holds the pause, and the system layer (toasts) — and restores it after.
    /// </summary>
    public void SetCaptureMode(bool on, bool hideMenu = true)
    {
        if (on)
        {
            _captureHidden.Clear();
            void Hide(CanvasItem? n) { if (n is not null && IsInstanceValid(n) && n.Visible) { n.Visible = false; _captureHidden.Add(n); } }
            if (hideMenu && HostMenuOpen)
            {
                Hide(Find(ScreenKeys.HostMenu));
                if (_pausedByMenu) Hide(Find(ScreenKeys.Pause));
            }
            foreach (var c in _systemLayer.GetChildren()) Hide(c as CanvasItem);
        }
        else
        {
            foreach (var n in _captureHidden) if (IsInstanceValid(n)) n.Visible = true;
            _captureHidden.Clear();
        }
    }

    public Control? Find(string key)
    {
        if (_phase?.key == key) return _phase.Value.node;
        foreach (var o in _overlays) if (o.key == key) return o.node;
        foreach (var a in _always) if (a.key == key) return a.node;
        return null;
    }

    /// <summary>Rebuilds a key's screen (e.g. after hot-reloading a scene).</summary>
    public void Rebuild(string key)
    {
        if (_phase?.key == key) { Remove(_phase.Value); _phase = null; }
        var i = _overlays.FindIndex(o => o.key == key);
        if (i >= 0) { Remove(_overlays[i]); _overlays.RemoveAt(i); }
        Refresh();
    }

    // ================================================================ routing

    private void OnSession(SessionView s)
    {
        if (HostMenuOpen && _pausedByMenu && !s.Paused) _pausedByMenu = false; // someone resumed from the menu
        Refresh();
        MinigameHost.Instance.Update(s);
        ForEachScreen(x => x.OnSession(s));
    }

    private void OnEvent(string name, JsonElement data)
    {
        ForEachScreen(x => x.OnGameEvent(name, data));
        MinigameHost.Instance.OnGameEvent(name, data);
    }

    private string WantedPhaseKey()
    {
        var c = GameClient.Instance;
        var server = App.Instance.Server;
        if (server.State == ServerState.Failed && !c.IsConnected) return ScreenKeys.ServerError;
        if (c.Session is null) return ScreenKeys.Connecting;
        if (!c.IsConnected && _linkDownSince >= 0 && Log.Now - _linkDownSince > 2) return ScreenKeys.Connecting;
        return ScreenKeys.ForPhase(c.Session.Phase);
    }

    private List<string> WantedOverlays()
    {
        var list = new List<string>();
        var s = GameClient.Instance.Session;
        bool connected = GameClient.Instance.IsConnected;
        if (s is not null && connected && (s.Paused || s.ResumeIn is > 0)) list.Add(ScreenKeys.Pause);
        if (HostMenuOpen && s is not null) list.Add(ScreenKeys.HostMenu);
        list.AddRange(_pushed);
        return list;
    }

    /// <summary>Re-evaluates which screens should be shown (cheap when nothing changes).</summary>
    public void Refresh()
    {
        string want = WantedPhaseKey();
        if (_phase?.key != want)
        {
            if (_phase is { } old) Remove(old);
            _phase = null;
            var node = Build(want, _phaseLayer);
            if (node is not null) _phase = (want, node);
            Log.Info("router", $"phase screen → {want} ({ScreenRegistry.SourceOf(want) ?? "none"})");
            PhaseScreenChanged?.Invoke(want);
        }

        var wanted = WantedOverlays();
        // keep the longest common prefix, rebuild the rest (overlays are few and ordered)
        int keep = 0;
        while (keep < _overlays.Count && keep < wanted.Count && _overlays[keep].key == wanted[keep]) keep++;
        for (int i = _overlays.Count - 1; i >= keep; i--) { Remove(_overlays[i]); _overlays.RemoveAt(i); }
        for (int i = keep; i < wanted.Count; i++)
        {
            var node = Build(wanted[i], _overlayLayer);
            if (node is not null) _overlays.Add((wanted[i], node));
            else if (wanted[i] == ScreenKeys.HostMenu) { HostMenuOpen = false; }
        }
    }

    private Control? Build(string key, CanvasLayer layer)
    {
        var node = ScreenRegistry.CreateScreen(key);
        if (node is null)
        {
            Log.Warn("router", $"no screen registered for '{key}'");
            if (key == ScreenKeys.Announcer) return null;
            node = new Label { Text = $"[{key}]", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        }
        node.Name = "Screen_" + key;
        if (node is ScreenBase sb) sb.ScreenKey = key;
        layer.AddChild(node);
        node.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        if (node is ScreenBase b)
        {
            var s = GameClient.Instance.Session;
            Log.Guard("router", () => b.OnEnter(s));
            if (s is not null) Log.Guard("router", () => b.OnSession(s));
        }
        return node;
    }

    private static void Remove((string key, Control node) e)
    {
        if (e.node is ScreenBase sb) Log.Guard("router", sb.OnExit);
        e.node.QueueFree();
    }

    private void ForEachScreen(Action<ScreenBase> a)
    {
        var all = new List<Control>();
        if (_phase is { } p) all.Add(p.node);
        all.AddRange(_overlays.Select(o => o.node));
        all.AddRange(_always.Select(o => o.node));
        foreach (var n in all)
            if (n is ScreenBase sb && GodotObject.IsInstanceValid(sb)) Log.Guard("router", () => a(sb));
    }
}
