using Godot;
using PartyElephant.Core;
using PartyElephant.Game.Ui;

namespace PartyElephant.Game.Screens;

/// <summary>Base of the designed host screens: applies the UI theme and closes modals on Esc.</summary>
public partial class PeScreen : ScreenBase
{
    public PeScreen()
    {
        Theme = PeTheme.Get();
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override bool OnBack() => Modal.CloseTop(this);

    private static readonly System.Collections.Generic.HashSet<string> Shots = new();

    /// <summary>Harness runs with --shot-dir: saves hs_NAME.png once (moments the spine's autoplay does not capture).</summary>
    protected static void TestShot(string name)
    {
        if (Args.Value("shot-dir") is { } dir && Shots.Add(name)) Screenshot.Instance.SaveTo(System.IO.Path.Combine(dir, $"hs_{name}.png"));
    }

    protected static string T(string key) => I18n.T(key);
    protected static string T(string key, params (string name, object? value)[] args) => I18n.T(key, args);

    /// <summary>Active players in join order (not quit / kicked).</summary>
    protected static System.Collections.Generic.IEnumerable<PlayerView> Active(SessionView s)
    {
        foreach (var p in s.Players) if (!p.Left) yield return p;
    }
}
