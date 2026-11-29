using System;

namespace PartyElephant.Game;

/// <summary>
/// Registers a screen class for a <see cref="ScreenKeys"/> key, without touching any spine file:
/// <code>
/// [Screen(ScreenKeys.Lobby)]                                              // built in code: new LobbyScreen()
/// public partial class LobbyScreen : ScreenBase { … }
///
/// [Screen(ScreenKeys.Podium, Scene = "res://src/Screens/Podium.tscn")]   // instantiated from a scene
/// public partial class PodiumScreen : ScreenBase { … }
/// </code>
/// The highest <see cref="Priority"/> wins (debug screens use 0, the default is 100). The class must derive from
/// <see cref="Godot.Control"/> (normally <see cref="ScreenBase"/>); with <see cref="Scene"/> the scene's root is used.
/// Several attributes on one class register it for several keys.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class ScreenAttribute(string key) : Attribute
{
    public string Key { get; } = key;
    public int Priority { get; set; } = ScreenRegistry.DefaultPriority;
    /// <summary>Optional res:// path of a .tscn whose root is this screen.</summary>
    public string? Scene { get; set; }
}

/// <summary>
/// Registers a minigame renderer (an <see cref="IMinigameView"/> that is a Godot Node) for a minigame id
/// ("sizzle", "glide", "trapdoor", "bumper"). Highest priority wins; debug renderers use 0.
/// <code>
/// [MinigameView("bumper", Scene = "res://src/Minigames/Bumper/BumperView.tscn")]
/// public partial class BumperView : MinigameViewBase { … }
/// </code>
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class MinigameViewAttribute(string minigameId) : Attribute
{
    public string MinigameId { get; } = minigameId;
    public int Priority { get; set; } = ScreenRegistry.DefaultPriority;
    public string? Scene { get; set; }
}
