using Godot;

namespace PartyElephant.Game;

/// <summary>
/// Host keyboard and window focus (PLAN §7):
/// <list type="bullet">
/// <item>Esc → <see cref="ScreenRouter.Back"/> (closes the top overlay or toggles the host menu)</item>
/// <item>F11 → fullscreen ⇄ window (saved in settings.display["fullscreen"])</item>
/// <item>window focus lost (Alt-Tab, Win key, minimize) → host <c>focus{focused:false}</c>; the server pauses
///       (reason hostUnfocused). Focus back → <c>focus{focused:true}</c>: the server clears that reason and, when
///       nothing else holds the game, runs its 3-s resume countdown by itself.</item>
/// </list>
/// Harness runs (<c>--autoplay</c>, <c>--shot</c>, <c>--ignore-focus</c>) ignore real focus changes, because test
/// windows are rarely in front; <c>--blur-at=S</c> / <c>--focus-at=S</c> simulate them.
/// </summary>
public partial class HostInput : Node
{
    private bool _focused = true;
    private double _pollAt;
    private double? _blurAt, _focusAt;

    public override void _EnterTree()
    {
        ProcessMode = ProcessModeEnum.Always;
        _blurAt = Args.Seconds("blur-at");
        _focusAt = Args.Seconds("focus-at");
    }

    public override void _Input(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } k) return;
        if (k.Keycode == Key.Escape)
        {
            GetViewport().SetInputAsHandled();
            ScreenRouter.Instance?.Back();
        }
        else if (k.Keycode == Key.F11)
        {
            GetViewport().SetInputAsHandled();
            App.Instance.ToggleFullscreen();
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut) Changed(false, "window");
        else if (what == NotificationApplicationFocusIn) Changed(true, "window");
    }

    public override void _Process(double delta)
    {
        if (_blurAt is { } b && Log.Now >= b) { _blurAt = null; Changed(false, "--blur-at", force: true); }
        if (_focusAt is { } f && Log.Now >= f) { _focusAt = null; Changed(true, "--focus-at", force: true); }
        if (Log.Now < _pollAt) return;
        _pollAt = Log.Now + 0.25;
        // a minimized window does not always get a focus-out first
        if (_focused && DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Minimized) Changed(false, "minimized");
    }

    private void Changed(bool focused, string source, bool force = false)
    {
        if (Args.IgnoreFocus && !force) return;
        if (_focused == focused) return;
        _focused = focused;
        Log.Info("input", $"host window {(focused ? "focused" : "unfocused")} ({source})");
        AudioService.Instance?.SetSuspended(!focused);   // Alt-Tab pauses the music (and silences effects) too
        GameClient.Instance?.SetHostFocused(focused);
    }
}
