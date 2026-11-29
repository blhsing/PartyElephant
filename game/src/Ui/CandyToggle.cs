using System;
using Godot;

namespace PartyElephant.Game.Ui;

/// <summary>On/off switch: pill track (pine when on) with a round cream knob that slides.</summary>
public partial class CandyToggle : BaseButton
{
    private float _k;
    private Tween? _tween;
    private bool _quiet;
    public event Action<bool>? Changed;

    public CandyToggle(bool on = false, Action<bool>? changed = null)
    {
        ToggleMode = true;
        ButtonPressed = on;
        _k = on ? 1 : 0;
        CustomMinimumSize = new Vector2(108, 56);
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        FocusMode = FocusModeEnum.All;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        if (changed is not null) Changed += changed;
        Toggled += on2 =>
        {
            Animate(on2);
            if (_quiet) return;
            AudioService.Sfx(on2 ? "ui_toggle_on" : "ui_toggle_off");
            Changed?.Invoke(on2);
        };
        FocusEntered += QueueRedraw;
        FocusExited += QueueRedraw;
    }

    public CandyToggle() : this(false) { }

    /// <summary>Sets the state without raising <see cref="Changed"/> (for refreshing from the server).</summary>
    public void SetOn(bool on)
    {
        if (ButtonPressed == on) return;
        _quiet = true;
        ButtonPressed = on;
        _quiet = false;
    }

    private void Animate(bool on)
    {
        if (!IsInsideTree()) { _k = on ? 1 : 0; QueueRedraw(); return; }
        _tween?.Kill();
        _tween = CreateTween();
        _tween.TweenMethod(Callable.From<float>(v => { _k = v; QueueRedraw(); }), _k, on ? 1f : 0f, 0.16)
            .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
    }

    public override void _Draw()
    {
        float h = Size.Y - 6, w = Size.X;
        var track = new StyleBoxFlat
        {
            BgColor = new Color("B9AFCB").Lerp(Pal.Pine, Mathf.Clamp(_k, 0, 1)), BorderColor = HasFocus() ? Pal.Gold.Darker(0.05f) : Pal.Ink, AntiAliasing = true,
            ShadowColor = new Color(Pal.Ink, 0.25f), ShadowSize = 4, ShadowOffset = new Vector2(0, 3),
        };
        track.SetBorderWidthAll(5);
        track.SetCornerRadiusAll((int)(h / 2));
        DrawStyleBox(track, new Rect2(0, 3, w, h));
        float r = h / 2 - 3;
        var c = new Vector2(Mathf.Lerp(h / 2, w - h / 2, _k), 3 + h / 2);
        if (_k > 0.5f) Icon.Draw(this, "check", new Rect2(h * 0.35f, 3 + h * 0.25f, h * 0.5f, h * 0.5f), new Color(1, 1, 1, 0.9f));
        DrawCircle(c, r, Pal.Ink, true, -1, true);
        DrawCircle(c, r - 4.5f, Pal.Cream, true, -1, true);
        DrawCircle(c + new Vector2(-r * 0.25f, -r * 0.3f), r * 0.22f, Pal.Snow, true, -1, true);
        if (Disabled) DrawStyleBox(new StyleBoxFlat { BgColor = new Color(Pal.Midnight, 0.45f), CornerRadiusBottomLeft = (int)(h / 2), CornerRadiusBottomRight = (int)(h / 2), CornerRadiusTopLeft = (int)(h / 2), CornerRadiusTopRight = (int)(h / 2) }, new Rect2(0, 3, w, h));
    }
}
