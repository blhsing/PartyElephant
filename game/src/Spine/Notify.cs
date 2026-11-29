using System;

namespace PartyElephant.Game;

public enum NotifyKind { Info, Success, Warning, Error }

/// <summary>
/// Short on-screen announcements ("settings changed", "copied to the clipboard"). Anyone posts; the registered
/// <see cref="ScreenKeys.Announcer"/> screen shows them. <c>Notify.Show(I18n.T("toast.saved"), NotifyKind.Success);</c>
/// </summary>
public static class Notify
{
    public static event Action<string, NotifyKind>? Posted;

    public static void Show(string text, NotifyKind kind = NotifyKind.Info)
    {
        Log.Info("notify", $"{kind}: {text}");
        Posted?.Invoke(text, kind);
    }
}
