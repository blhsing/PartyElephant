using System;
using Godot;

namespace PartyElephant.Game.Ui;

/// <summary>Number stepper: [−] value [+] with the value on a little ticket. Holding a button repeats.</summary>
public partial class Stepper : HBoxContainer
{
    private readonly Label _value;
    private readonly CandyButton _minus, _plus;
    private int _dir;
    private double _hold;
    public event Action<int>? Step;

    public Stepper(string text, int fontSize = 32, float valueWidth = 130)
    {
        AddThemeConstantOverride("separation", 10);
        _minus = new CandyButton("", Candy.Neutral, fontSize, "minus");
        _plus = new CandyButton("", Candy.Neutral, fontSize, "plus");
        var chip = new PanelBox().Fill(Pal.Snow, Pal.Cream).Radius(16).Border(4).Ring(0).Shadow(4, 3, 0.2f);
        chip.SetPad(14, 2, 14, 4);
        chip.CustomMinimumSize = new Vector2(valueWidth, 0);
        _value = Kit.Text(text, fontSize + 4, Pal.Ink, true, 0, null, HorizontalAlignment.Center);
        chip.AddChild(_value);
        chip.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        AddChild(_minus);
        AddChild(chip);
        AddChild(_plus);
        foreach (var (b, d) in new[] { (_minus, -1), (_plus, 1) })
        {
            int dir = d;
            b.ButtonDown += () => { _dir = dir; _hold = 0; Step?.Invoke(dir); };
            b.ButtonUp += () => _dir = 0;
        }
    }

    public Stepper() : this("") { }

    public string Text
    {
        get => _value.Text;
        set { if (_value.Text == value) return; _value.Text = value; Kit.Punch(_value, 1.12f); }
    }

    public void SetLimits(bool canMinus, bool canPlus)
    {
        _minus.SetDisabled(!canMinus);
        _plus.SetDisabled(!canPlus);
    }

    public override void _Process(double delta)
    {
        if (_dir == 0) return;
        _hold += delta;
        if (_hold > 0.45) { _hold -= 0.09; Step?.Invoke(_dir); }
    }
}
