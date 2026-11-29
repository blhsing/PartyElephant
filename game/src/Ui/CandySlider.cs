using System;
using Godot;

namespace PartyElephant.Game.Ui;

/// <summary>Volume-style slider 0..1: candy-striped filled track with a round bauble knob; mouse drag, wheel and ←/→.</summary>
public partial class CandySlider : Control
{
    private float _value;
    private bool _drag;
    public Color Fill { get; set; } = Pal.Red;
    public float Step { get; set; } = 0.05f;
    /// <summary>Raised while dragging (every change).</summary>
    public event Action<float>? Changing;
    /// <summary>Raised when the change is finished (mouse released, key, wheel).</summary>
    public event Action<float>? Committed;

    public CandySlider(float value = 0.5f)
    {
        _value = value;
        CustomMinimumSize = new Vector2(280, 56);
        FocusMode = FocusModeEnum.All;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        FocusEntered += QueueRedraw;
        FocusExited += QueueRedraw;
    }

    public CandySlider() : this(0.5f) { }

    public float Value
    {
        get => _value;
        set { value = Mathf.Clamp(value, 0, 1); if (Mathf.IsEqualApprox(value, _value)) return; _value = value; QueueRedraw(); }
    }

    public bool Dragging => _drag;

    private void SetFromX(float x)
    {
        float pad = Size.Y / 2;
        float v = Mathf.Clamp((x - pad) / Math.Max(1, Size.X - pad * 2), 0, 1);
        v = Mathf.Round(v / Step) * Step;
        if (Mathf.IsEqualApprox(v, _value)) return;
        _value = v;
        QueueRedraw();
        Changing?.Invoke(_value);
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.Left)
            {
                if (mb.Pressed) { _drag = true; GrabFocus(); SetFromX(mb.Position.X); }
                else if (_drag) { _drag = false; Committed?.Invoke(_value); }
                AcceptEvent();
            }
            else if (mb.Pressed && mb.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
            {
                Nudge(mb.ButtonIndex == MouseButton.WheelUp ? Step : -Step);
                AcceptEvent();
            }
        }
        else if (e is InputEventMouseMotion mm && _drag) SetFromX(mm.Position.X);
        else if (e.IsActionPressed("ui_left", true)) { Nudge(-Step); AcceptEvent(); }
        else if (e.IsActionPressed("ui_right", true)) { Nudge(Step); AcceptEvent(); }
    }

    private void Nudge(float d)
    {
        float v = Mathf.Clamp(Mathf.Round((_value + d) / Step) * Step, 0, 1);
        if (Mathf.IsEqualApprox(v, _value)) return;
        _value = v;
        QueueRedraw();
        Changing?.Invoke(_value);
        Committed?.Invoke(_value);
    }

    public override void _Draw()
    {
        float h = Size.Y, th = 22, pad = h / 2;
        var rect = new Rect2(pad - th / 2, (h - th) / 2, Size.X - pad * 2 + th, th);
        var track = new StyleBoxFlat { BgColor = new Color("D9CDB8"), BorderColor = Pal.Ink, AntiAliasing = true };
        track.SetBorderWidthAll(4);
        track.SetCornerRadiusAll((int)(th / 2));
        DrawStyleBox(track, rect);
        float kx = Mathf.Lerp(pad, Size.X - pad, _value);
        if (_value > 0.01f)
        {
            var fill = new StyleBoxFlat { BgColor = Fill, BorderColor = Pal.Ink, AntiAliasing = true };
            fill.SetBorderWidthAll(4);
            fill.SetCornerRadiusAll((int)(th / 2));
            DrawStyleBox(fill, new Rect2(rect.Position, new Vector2(kx - rect.Position.X + th / 2, th)));
            for (float x = rect.Position.X + 14; x < kx - 6; x += 22)
                DrawLine(new Vector2(x + 5, rect.Position.Y + 5), new Vector2(x - 3, rect.End.Y - 5), new Color(1, 1, 1, 0.45f), 5, true);
        }
        float r = h / 2 - 5;
        var c = new Vector2(kx, h / 2);
        DrawCircle(c + new Vector2(0, 3), r, new Color(Pal.Ink, 0.3f), true, -1, true);
        DrawCircle(c, r, HasFocus() ? Pal.Gold.Darker(0.05f) : Pal.Ink, true, -1, true);
        DrawCircle(c, r - 4.5f, Pal.Cream, true, -1, true);
        DrawCircle(c, r * 0.36f, Fill, true, -1, true);
        DrawCircle(c + new Vector2(-r * 0.3f, -r * 0.34f), r * 0.16f, Pal.Snow, true, -1, true);
    }
}
