using System.Text.Json;
using Godot;
using PartyElephant.Core;

namespace PartyElephant.Game;

/// <summary>
/// Optional base class for screens (any <see cref="Control"/> can be registered; deriving from this gives the
/// router callbacks). The router adds the screen full-rect to its layer, then calls <see cref="OnEnter"/>, then
/// <see cref="OnSession"/> with the current view, then <see cref="OnSession"/> on every change, <see cref="OnGameEvent"/>
/// for every server event, and <see cref="OnExit"/> right before the screen is freed. All on the main thread.
/// </summary>
public partial class ScreenBase : Control
{
    /// <summary>The registry key this instance was created for (a screen class may serve several keys).</summary>
    public string ScreenKey { get; internal set; } = "";

    protected static GameClient Client => GameClient.Instance;
    protected static SessionView? Session => GameClient.Instance?.Session;

    /// <summary>Added to the tree and about to be shown. <paramref name="session"/> may be null (connecting).</summary>
    public virtual void OnEnter(SessionView? session) { }

    /// <summary>A new SessionView (also right after <see cref="OnEnter"/> when one exists).</summary>
    public virtual void OnSession(SessionView session) { }

    /// <summary>A server event (PROTOCOL §3 "Events"), e.g. "steal", "playerJoined", "settingsChanged".</summary>
    public virtual void OnGameEvent(string name, JsonElement data) { }

    /// <summary>The language changed (relabel).</summary>
    public virtual void OnLanguageChanged() { }

    /// <summary>
    /// Esc / back while this is the top-most screen. Return true when handled (e.g. a sub-panel closed); false lets
    /// the router continue (close this overlay, or toggle the host menu).
    /// </summary>
    public virtual bool OnBack() => false;

    /// <summary>About to be removed and freed.</summary>
    public virtual void OnExit() { }
}
