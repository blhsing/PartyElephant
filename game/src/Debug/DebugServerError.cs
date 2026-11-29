using System.Linq;
using Godot;
using PartyElephant.Core;
using static PartyElephant.Game.Debug.DebugUi;

namespace PartyElephant.Game.Debug;

/// <summary>Debug "the server could not start" screen with Retry / Quit.</summary>
[Screen(ScreenKeys.ServerError, Priority = ScreenRegistry.DebugPriority)]
public partial class DebugServerError : DebugScreen
{
    protected override void Build(SessionView? s, MarginContainer root)
    {
        var srv = App.Instance.Server;
        var v = VBox(14);
        root.AddChild(v);
        v.AddChild(Label(T("The game server is not running", "遊戲伺服器沒有在執行"), 48, Bad));
        v.AddChild(Wrap(srv.Error ?? "", 26));
        v.AddChild(Label(T("Please try again. If it keeps failing, restart the computer or reinstall Party Elephant.",
                           "請再試一次。若持續失敗，請重新開機或重新安裝派對大象。"), 24));
        var row = HBox();
        row.AddChild(Button(T("Try again", "再試一次"), () => _ = srv.RestartAsync()));
        row.AddChild(Button(T("Quit", "離開"), () => App.Instance.Quit(1)));
        v.AddChild(row);
        v.AddChild(Label(T($"Log: {Log.FilePath}", $"記錄檔：{Log.FilePath}"), 18, Dim));
        if (srv.CommandLine is { } cmd) v.AddChild(Wrap(cmd, 16, Dim));
        v.AddChild(Wrap(string.Join("\n", srv.Tail.TakeLast(14)), 15, Dim));
    }
}
