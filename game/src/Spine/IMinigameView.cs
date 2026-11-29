using System.Text.Json;
using PartyElephant.Core;
using PartyElephant.Core.Contracts;

namespace PartyElephant.Game;

/// <summary>
/// A minigame renderer (docs/ARCHITECTURE.md §4). Implemented by a Godot Node (normally a Node3D deriving from
/// <see cref="MinigameViewBase"/>) and registered with <see cref="MinigameViewAttribute"/>. The
/// <see cref="MinigameHost"/> creates one instance per simulation run: one for the practice sandbox, a fresh one
/// for the real round (countdown + playing, and it stays during round results), adds it to the tree, then:
/// <c>Begin</c> → <c>ApplyFrame</c>… (≈60 Hz, latest frame per Godot frame) → <c>End</c> → QueueFree.
/// Deserialize frames with <c>frame.Deserialize&lt;BumperFrame&gt;(CoreJson.Options)</c> (types in
/// PartyElephant.Core.Minigames). Frames stop while the game is paused.
/// </summary>
public interface IMinigameView
{
    /// <summary>Set up for this minigame and these participants (<c>session.Players</c> where <c>Playing</c>).</summary>
    void Begin(MinigameInfo info, SessionView session);

    /// <summary>The latest frame (<c>IMinigame.Snapshot()</c> as JSON).</summary>
    void ApplyFrame(JsonElement frame);

    /// <summary>The run is over (practice ended, round results ended, game reset). Free resources; the node is freed next.</summary>
    void End();

    /// <summary>Optional: every SessionView while running (phase countdown → playing, pause, roster changes).</summary>
    void SessionChanged(SessionView session) { }

    /// <summary>Optional: a server event while running.</summary>
    void GameEvent(string name, JsonElement data) { }
}
