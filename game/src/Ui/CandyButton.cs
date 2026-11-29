using System;
using Godot;

namespace PartyElephant.Game.Ui;

public enum Candy { Primary, Confirm, Neutral, Danger, Steal, Gold, Ice, Ghost }

/// <summary>
/// The "candy button" of docs/DESIGN.md §4: pill with a gloss band, a darker underside (pressing moves the face down
/// onto it), ink outline and an outlined label. Hover grows it a little, keyboard focus gives a gold ring.
/// </summary>
public partial class CandyButton : BaseButton
{
    private readonly PanelBox _bg = new();
    private readonly HBoxContainer _row = new();
    private readonly Label _label;
    private Icon? _icon;
    private Candy _kind;
    private readonly int _fontSize;
    private bool _selected, _hover;
    private float _under = 7;
    private Tween? _tween;

    /// <summary>Sound when pressed (null = none).</summary>
    public string? ClickSfx { get; set; } = "ui_click";

    public CandyButton(string text, Candy kind = Candy.Neutral, int fontSize = 32, string? icon = null, Action? onPress = null)
    {
        _kind = kind;
        _fontSize = fontSize;
        _under = fontSize >= 30 ? 7 : 5;
        FocusMode = FocusModeEnum.All;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        _bg.Radius(fontSize * 0.75f + 8).Border(fontSize >= 30 ? 5 : 4).Ring(0).Gloss(0.28f).Shadow(8, 5, 0.3f);
        _bg.Pad = 0;
        AddChild(_bg);
        _row.MouseFilter = MouseFilterEnum.Ignore;
        _row.Alignment = BoxContainer.AlignmentMode.Center;
        _row.AddThemeConstantOverride("separation", Math.Max(8, fontSize / 3));
        AddChild(_row);
        _label = Kit.Text(text, fontSize, Pal.Snow, true);
        _label.Visible = text.Length > 0;
        if (icon is not null)
        {
            _icon = new Icon(icon, fontSize * 1.05f);
            _row.AddChild(_icon);
        }
        _row.AddChild(_label);
        if (onPress is not null) Pressed += onPress;
        Pressed += () => { if (ClickSfx is not null) AudioService.Sfx(ClickSfx); };
        MouseEntered += () => { _hover = true; if (!Disabled) AudioService.Sfx("ui_hover", -8); Refresh(true); };
        MouseExited += () => { _hover = false; Refresh(true); };
        ButtonDown += () => Refresh(false);
        ButtonUp += () => Refresh(false);
        FocusEntered += () => Refresh(false);
        FocusExited += () => Refresh(false);
        Refresh(false);
    }

    public CandyButton() : this("") { }

    public string Text
    {
        get => _label.Text;
        set { _label.Text = value; _label.Visible = value.Length > 0; UpdateMinimumSize(); }
    }

    public Candy Kind { get => _kind; set { _kind = value; Refresh(false); } }

    /// <summary>Highlighted state for segmented choices and toggles.</summary>
    public bool Selected { get => _selected; set { _selected = value; Refresh(false); } }

    public string? IconGlyph
    {
        set
        {
            if (value is null) { _icon?.QueueFree(); _icon = null; }
            else if (_icon is null) { _icon = new Icon(value, _fontSize * 1.05f); _row.AddChild(_icon); _row.MoveChild(_icon, 0); }
            else _icon.Glyph = value;
            Refresh(false);
            UpdateMinimumSize();
        }
    }

    public void SetDisabled(bool disabled)
    {
        if (Disabled == disabled) return;
        Disabled = disabled;
        MouseDefaultCursorShape = disabled ? CursorShape.Arrow : CursorShape.PointingHand;
        Refresh(false);
    }

    public override Vector2 _GetMinimumSize()
    {
        var m = _row.GetCombinedMinimumSize();
        float padX = _label.Visible ? _fontSize * 0.9f : _fontSize * 0.42f;
        return new Vector2(m.X + padX * 2, Math.Max(m.Y, _fontSize * 1.2f) + _fontSize * 0.5f + _under);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized || what == NotificationReady) Layout();
    }

    private void Layout()
    {
        bool down = !Disabled && (ButtonPressed || (IsPressed()));
        float press = down ? _under - 1 : 0;
        _bg.Position = Vector2.Zero;
        _bg.Size = new Vector2(Size.X, Size.Y - _under);
        _row.Position = new Vector2(0, press - 1);
        _row.Size = new Vector2(Size.X, Size.Y - _under);
        _bg.Set("press", press);
    }

    private static (Color top, Color bottom, Color under, Color text, int outline) Look(Candy k) => k switch
    {
        Candy.Primary => (Pal.Red.Lighter(0.14f), Pal.Red, Pal.Berry, Pal.Snow, 1),
        Candy.Confirm => (Pal.Pine.Lighter(0.16f), Pal.Pine, Pal.DeepPine, Pal.Snow, 1),
        Candy.Danger => (Pal.Berry.Lighter(0.1f), Pal.Berry, new Color("7E1228"), Pal.Snow, 1),
        Candy.Steal => (Pal.Grape.Lighter(0.14f), Pal.Grape, Pal.DeepGrape, Pal.Snow, 1),
        Candy.Gold => (Pal.Gold.Lighter(0.2f), Pal.Gold, Pal.Caramel, Pal.Ink, 0),
        Candy.Ice => (Pal.Ice.Lighter(0.16f), Pal.Ice, Pal.DeepIce, Pal.Snow, 1),
        Candy.Ghost => (new Color("6A5DB5"), new Color("54479C"), new Color("342A6B"), Pal.Snow, 1),
        _ => (Pal.Snow, Pal.Cream, new Color("D9C39C"), Pal.Ink, 0),
    };

    private void Refresh(bool animate)
    {
        var (top, bottom, under, text, outline) = Look(_selected ? Candy.Confirm : _kind);
        if (_hover && !Disabled) { top = top.Lighter(0.18f); bottom = bottom.Lighter(0.12f); }
        _bg.Fill(top, bottom);
        _bg.Candy(_under, under);
        _bg.Set("dim", Disabled ? 0.75f : 0f);
        _bg.Set("border_color", HasFocus() && !Disabled ? Pal.Gold.Darker(0.05f) : Pal.Ink);
        _bg.Set("sticker", HasFocus() && !Disabled ? 3f : 0f);
        _label.AddThemeColorOverride("font_color", Disabled ? text.Lerp(new Color("8E86A0"), 0.6f) : text);
        _label.AddThemeConstantOverride("outline_size", outline > 0 && !Disabled ? Math.Max(6, _fontSize / 4) : 0);
        _label.AddThemeColorOverride("font_outline_color", Pal.Ink);
        if (_icon is not null) _icon.Color = Disabled ? text.Lerp(new Color("8E86A0"), 0.6f) : text == Pal.Snow ? Pal.Snow : Pal.Ink;
        Layout();
        if (animate && IsInsideTree())
        {
            PivotOffset = Size / 2;
            _tween?.Kill();
            _tween = CreateTween();
            float sc = _hover && !Disabled ? 1.045f : 1f;
            _tween.TweenProperty(this, "scale", new Vector2(sc, sc), 0.09).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        }
    }
}
