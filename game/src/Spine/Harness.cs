using System.Collections.Generic;
using System.IO;
using Godot;

namespace PartyElephant.Game;

/// <summary>
/// Test switches (tools/godot/run.ps1): <c>--shot=&lt;png&gt; --shot-at=S[,S…]</c> saves the window at those seconds
/// since start (several times: <c>name_&lt;S&gt;s.png</c>; default 6 s), <c>--quit-at=S</c> quits,
/// <c>--prtsc-at=S</c> simulates PrtSc, <c>--hostmenu-at=S</c> toggles the host menu.
/// </summary>
public partial class Harness : Node
{
    private string? _shot;
    private readonly List<double> _shotAt = new();
    private double? _quitAt, _prtscAt, _menuAt;
    private bool _many;

    public override void _EnterTree()
    {
        ProcessMode = ProcessModeEnum.Always;
        _shot = Args.Value("shot");
        _shotAt.AddRange(Args.SecondsList("shot-at"));
        if (_shot is not null && _shotAt.Count == 0) _shotAt.Add(6);
        _many = _shotAt.Count > 1;
        _quitAt = Args.Seconds("quit-at");
        _prtscAt = Args.Seconds("prtsc-at");
        _menuAt = Args.Seconds("hostmenu-at");
    }

    public override void _Process(double delta)
    {
        double now = Log.Now;
        if (_shot is not null && _shotAt.Count > 0 && now >= _shotAt[0])
        {
            double t = _shotAt[0];
            _shotAt.RemoveAt(0);
            string path = _shot;
            if (_many) path = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(_shot)) ?? ".", $"{Path.GetFileNameWithoutExtension(_shot)}_{t:0.#}s.png");
            Log.Info("test", $"--shot-at {t}: {path}");
            Screenshot.Instance.SaveTo(path);
        }
        if (_prtscAt is { } p && now >= p) { _prtscAt = null; Log.Info("test", "--prtsc-at: simulated PrtSc"); WinKeys.SimulatePrtSc(); }
        if (_menuAt is { } m && now >= m) { _menuAt = null; Log.Info("test", "--hostmenu-at"); ScreenRouter.Instance?.ToggleHostMenu(); }
        if (_quitAt is { } q && now >= q) { _quitAt = null; Log.Info("test", "--quit-at reached"); App.Instance.Quit(); }
    }
}
