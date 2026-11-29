using System.Text.Json;
using Godot;

namespace PartyElephant.Game.Debug;

/// <summary>Fallback renderer ("*") for a minigame without any view: shows the frame size and tick.</summary>
[MinigameView("*", Priority = ScreenRegistry.DebugPriority)]
public partial class DebugGenericView : MinigameViewBase
{
    private Label _label = null!;

    protected override void OnBegin()
    {
        _label = DebugUi.Label($"{Info.Id}: no renderer", 28);
        _label.Position = new Vector2(40, 200);
        Hud.AddChild(_label);
    }

    protected override void OnFrame(JsonElement frame) =>
        _label.Text = $"{Info.Id} ({(Practice ? "practice" : "play")}): tick {GameClient.Instance.FrameTick}, {frame.GetRawText().Length} bytes";
}
