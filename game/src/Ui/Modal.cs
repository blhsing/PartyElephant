using System;
using Godot;

namespace PartyElephant.Game.Ui;

/// <summary>
/// Modal dialog on top of a screen: dimmed backdrop, a gift-box panel that pops in, buttons. Add with
/// <see cref="Confirm"/> / <see cref="Show"/>; a screen's <c>OnBack</c> calls <see cref="CloseTop"/> so Esc closes it.
/// </summary>
public partial class Modal : Control
{
    private readonly PanelBox _panel;
    public VBoxContainer Body { get; }
    public HBoxContainer Buttons { get; }
    public Action? Closed;

    public Modal(string title, Color? titleColor = null, float width = 900)
    {
        this.Full();
        MouseFilter = MouseFilterEnum.Stop;
        var dim = new ColorRect { Color = new Color(Pal.Night3, 0.72f), MouseFilter = MouseFilterEnum.Stop }.Full();
        AddChild(dim);
        _panel = PanelBox.Cream(Pattern.Dots);
        _panel.SetPad(44, 60, 44, 36);
        _panel.CustomMinimumSize = new Vector2(width, 0);
        _panel.Title(title, titleColor ?? Pal.Red, 38);
        _panel.Corner("holly", 1, 120, new Vector2(-30, 18), 14);
        Body = Kit.V(22);
        Buttons = Kit.H(22);
        Buttons.Alignment = BoxContainer.AlignmentMode.Center;
        var v = Kit.V(30, Body, Buttons);
        _panel.AddChild(v);
        var center = Kit.Center(_panel).Full();
        AddChild(center);
        Kit.Pop(_panel);
        dim.Modulate = new Color(1, 1, 1, 0);
        dim.Ready += () => dim.CreateTween().TweenProperty(dim, "modulate:a", 1f, 0.15);
    }

    public Modal() : this("") { }

    public void Close()
    {
        if (IsQueuedForDeletion()) return;
        Closed?.Invoke();
        _panel.PivotOffset = _panel.Size / 2;
        var tw = CreateTween().SetParallel();
        tw.TweenProperty(_panel, "scale", new Vector2(0.8f, 0.8f), 0.14).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.In);
        tw.TweenProperty(this, "modulate:a", 0f, 0.14);
        tw.Chain().TweenCallback(Callable.From(QueueFree));
        MouseFilter = MouseFilterEnum.Ignore;
    }

    /// <summary>Closes the top-most modal under <paramref name="host"/>; false when there is none.</summary>
    public static bool CloseTop(Node host)
    {
        for (int i = host.GetChildCount() - 1; i >= 0; i--)
            if (host.GetChild(i) is Modal { } m && !m.IsQueuedForDeletion() && m.MouseFilter == MouseFilterEnum.Stop)
            {
                AudioService.Sfx("ui_back");
                m.Close();
                return true;
            }
        return false;
    }

    public static Modal Show(Node host, string title, Color? titleColor = null, float width = 900)
    {
        var m = new Modal(title, titleColor, width) { Theme = PeTheme.Get() };
        host.AddChild(m);
        return m;
    }

    public static Modal Confirm(Node host, string title, string message, string okText, Action onOk, Candy okKind = Candy.Primary,
        string? cancelText = null, string okIcon = "check")
    {
        var m = Show(host, title, okKind == Candy.Danger ? Pal.Berry : Pal.Red);
        m.Body.AddChild(Kit.Wrap(message, 34, Pal.Ink, false, HorizontalAlignment.Center));
        var cancel = new CandyButton(cancelText ?? I18n.T("common.cancel"), Candy.Neutral, 34, "back", m.Close) { ClickSfx = "ui_back" };
        var ok = new CandyButton(okText, okKind, 34, okIcon, () => { m.Close(); onOk(); });
        m.Buttons.AddChild(cancel);
        m.Buttons.AddChild(ok);
        cancel.Ready += () => cancel.GrabFocus();
        return m;
    }
}
