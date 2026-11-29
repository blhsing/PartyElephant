using Godot;
using PartyElephant.Core;
using static PartyElephant.Game.Debug.DebugUi;

namespace PartyElephant.Game.Debug;

/// <summary>Debug "starting / connecting" screen.</summary>
[Screen(ScreenKeys.Connecting, Priority = ScreenRegistry.DebugPriority)]
public partial class DebugConnecting : DebugScreen
{
    private Label? _status;

    protected override void Build(SessionView? s, MarginContainer root)
    {
        var v = VBox(16);
        v.Alignment = BoxContainer.AlignmentMode.Center;
        root.AddChild(v);
        var t = Label(T("Party Elephant", "派對大象"), 64, Accent);
        t.HorizontalAlignment = HorizontalAlignment.Center;
        v.AddChild(t);
        _status = Label("", 28, Dim);
        _status.HorizontalAlignment = HorizontalAlignment.Center;
        v.AddChild(_status);
    }

    public override void _Process(double delta)
    {
        if (_status is null || !IsInstanceValid(_status)) return;
        var srv = App.Instance.Server;
        string dots = new('.', 1 + (int)(Log.Now * 2) % 3);
        _status.Text = srv.State == ServerState.Starting
            ? T($"Starting the game server{dots} ({srv.SecondsSinceStart:0} s)", $"正在啟動遊戲伺服器{dots}（{srv.SecondsSinceStart:0} 秒）")
            : T($"Connecting{dots}", $"連線中{dots}");
    }
}
