using Godot;

namespace PartyElephant.Game;

/// <summary>Main scene root (res://src/Spine/Main.tscn): hosts the <see cref="ScreenRouter"/>.</summary>
public partial class Main : Node
{
    public override void _Ready()
    {
        if (App.Instance.Quitting) return;
        AddChild(new ScreenRouter { Name = "Router" });
    }
}
