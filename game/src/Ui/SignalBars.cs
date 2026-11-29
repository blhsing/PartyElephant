using System;
using Godot;

namespace PartyElephant.Game.Ui;

/// <summary>Wi-Fi signal strength as four rising rounded bars (0–4 lit).</summary>
public partial class SignalBars : Control
{
    private int _bars;
    public Color On { get; set; } = Pal.Pine;

    public SignalBars(int bars, float size = 44)
    {
        _bars = Math.Clamp(bars, 0, 4);
        CustomMinimumSize = new Vector2(size, size);
        MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
    }

    public SignalBars() : this(0) { }

    public int Bars { get => _bars; set { _bars = Math.Clamp(value, 0, 4); QueueRedraw(); } }

    public override void _Draw()
    {
        float w = Size.X, h = Size.Y;
        float bw = w / 4 - 2;
        for (int i = 0; i < 4; i++)
        {
            float bh = h * (0.34f + 0.22f * i);
            var rect = new Rect2(i * (bw + 2) + 1, h - bh, bw, bh);
            var sb = new StyleBoxFlat
            {
                BgColor = i < _bars ? (_bars <= 1 ? Pal.Tangerine : On) : new Color("EFE6D6"), BorderColor = i < _bars ? Pal.Ink : new Color("B9AFCB"), AntiAliasing = true,
            };
            sb.SetBorderWidthAll(2);
            sb.SetCornerRadiusAll((int)(bw / 2.5f));
            DrawStyleBox(sb, rect);
        }
    }
}
