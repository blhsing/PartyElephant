using System.Linq;
using Godot;
using PartyElephant.Core;
using PartyElephant.Game.Ui;

namespace PartyElephant.Game.Screens;

/// <summary>
/// Shown until the first SessionView arrives (server starting / reconnecting), and — as <c>serverError</c> — when
/// the server could not start: logo, Pao bobbing, a status line, and Retry / Quit on errors.
/// </summary>
[Screen(ScreenKeys.Connecting)]
[Screen(ScreenKeys.ServerError)]
public partial class ConnectingScreen : PeScreen
{
    private TextureRect _logo = null!;
    private Label _status = null!;
    private double _t;
    private bool _error;

    public override void OnEnter(SessionView? session)
    {
        _error = ScreenKey == ScreenKeys.ServerError;
        var bg = new Backdrop();
        bg.Drift!.Props = [("tree", 0.08f, 260), ("gift_red", 0.16f, 130), ("snowman", 0.9f, 220), ("gift_blue", 0.82f, 120)];
        AddChild(bg);
        _logo = new TextureRect
        {
            Texture = Kit.Logo, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _logo.Anchor(0.5f, 0.5f, 0.5f, 0.5f, -560, _error ? -400 : -300, 560, _error ? -40 : 150);
        AddChild(_logo);
        if (!_error)
        {
            _status = Kit.Text("", 40, Pal.Snow, true, 10, Pal.Ink, HorizontalAlignment.Center);
            _status.Anchor(0, 0.5f, 1, 0.5f, 0, 190, 0, 250);
            AddChild(_status);
            return;
        }
        var srv = App.Instance.Server;
        var panel = PanelBox.Cream(Pattern.Dots);
        panel.SetPad(40, 54, 40, 30);
        panel.Title(T("serverError.title"), Pal.Berry, 36);
        panel.Anchor(0.5f, 0.5f, 0.5f, 0.5f, -640, -10, 640, 420);
        AddChild(panel);
        var retry = new CandyButton(T("serverError.retry"), Candy.Primary, 36, "refresh", () => _ = srv.RestartAsync());
        var quit = new CandyButton(T("serverError.quit"), Candy.Neutral, 32, "door", () => App.Instance.Quit(1));
        quit.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        var buttons = Kit.H(20, quit, retry);
        buttons.Alignment = BoxContainer.AlignmentMode.Center;
        var detail = Kit.Wrap(srv.Error ?? "", 28, Pal.Ink, true, HorizontalAlignment.Center);
        var tail = Kit.Wrap(string.Join("\n", srv.Tail.TakeLast(4)), 20, Pal.InkSoft);
        tail.ClipText = true;
        tail.MaxLinesVisible = 5;
        panel.AddChild(Kit.V(12, detail, Kit.Wrap(T("serverError.hint"), 28, Pal.Ink, false, HorizontalAlignment.Center), tail,
            Kit.Clip(T("serverError.log", ("path", Log.FilePath)), 22, Pal.InkSoft), Kit.Spacer(0, 0, true), buttons));
        retry.Ready += () => retry.GrabFocus();
    }

    public override void _Process(double delta)
    {
        _t += delta;
        _logo.PivotOffset = _logo.Size / 2;
        _logo.Rotation = Mathf.Sin((float)_t * 1.1f) * 0.02f;
        _logo.Scale = Vector2.One * (1 + Mathf.Sin((float)_t * 2.2f) * 0.015f);
        if (_error) return;
        var srv = App.Instance.Server;
        string dots = new('.', 1 + (int)(_t * 2) % 3);
        _status.Text = (srv.State == ServerState.Starting ? T("connecting.starting") : T("connecting.connecting")) + dots.PadRight(3, ' ');
    }
}
