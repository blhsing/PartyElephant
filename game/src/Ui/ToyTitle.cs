using System;
using Godot;

namespace PartyElephant.Game.Ui;

/// <summary>
/// "Toy letters" title (docs/DESIGN.md §3): each character tilts a few degrees and takes the next colour of
/// red / gold / pine / ice, with a plum ink outline, a white sticker edge and a soft shadow. Letters stamp in one
/// after another and bob gently.
/// </summary>
public partial class ToyTitle : Control
{
    private string _text;
    private int _base, _size;
    private float _maxWidth;
    private double _t;
    private double _age;
    public Color[] Colors { get; set; } = [Pal.Red, Pal.Gold, Pal.Pine, Pal.Ice];
    public bool Bob { get; set; } = true;
    public bool StampIn { get; set; } = true;
    public float Tilt { get; set; } = 5;
    public float Spacing { get; set; } = 0.04f;
    public Color? Single { get; set; }

    public ToyTitle(string text, int size = 96)
    {
        _text = text;
        _base = _size = size;
        MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
    }

    public ToyTitle() : this("") { }

    public string Text
    {
        get => _text;
        set { if (_text == value) return; _text = value; _age = 0; Fit(); }
    }

    public int FontSize { get => _base; set { _base = value; Fit(); } }

    /// <summary>Widest the title may get (0 = no limit): a longer text (e.g. a long minigame name in either language)
    /// is drawn at a smaller font size so it always fits.</summary>
    public float MaxWidth { get => _maxWidth; set { _maxWidth = value; Fit(); } }

    private void Fit()
    {
        _size = _base;
        if (_maxWidth > 0)
        {
            for (int i = 0; i < 4 && Width(_size) > _maxWidth; i++)
                _size = Math.Max(12, (int)(_size * _maxWidth / Width(_size)));
        }
        UpdateMinimumSize();
        QueueRedraw();
    }

    private float Width(int size)
    {
        float w = 0;
        foreach (var ch in _text.EnumerateRunes()) w += Advance(ch.ToString(), size);
        return w + size * 0.5f;
    }

    /// <summary>Replays the stamp-in animation.</summary>
    public void Restart() { _age = 0; QueueRedraw(); }

    public override Vector2 _GetMinimumSize() => new(Width(_size), _size * 1.5f);

    private float Advance(string ch) => Advance(ch, _size);
    private float Advance(string ch, int size) => ch == " " ? size * 0.3f : Fonts.Title.GetStringSize(ch, HorizontalAlignment.Left, -1, size).X + size * Spacing;

    public override void _Process(double delta)
    {
        _t += delta;
        _age += delta;
        if (Bob || _age < 2) QueueRedraw();
    }

    public override void _Draw()
    {
        var font = Fonts.Title;
        float total = 0;
        foreach (var ch in _text.EnumerateRunes()) total += Advance(ch.ToString());
        float x = (Size.X - total) / 2;
        float baseY = Size.Y / 2 + (font.GetAscent(_size) - font.GetDescent(_size)) / 2;
        int white = Math.Max(10, (int)(_size * 0.36f)), ink = Math.Max(6, (int)(_size * 0.2f));
        // Chinese characters have many close strokes: thinner ink/sticker edges keep their counters open
        int whiteCjk = Math.Max(6, (int)(_size * 0.2f)), inkCjk = Math.Max(3, (int)(_size * 0.09f));
        for (int pass = 0; pass < 4; pass++)
        {
            float cx = x;
            int i = 0;
            foreach (var rune in _text.EnumerateRunes())
            {
                string ch = rune.ToString();
                float adv = Advance(ch);
                if (ch != " ")
                {
                    float appear = StampIn ? Mathf.Clamp((float)(_age - i * 0.07) / 0.28f, 0, 1) : 1;
                    if (appear > 0)
                    {
                        // back-ease overshoot
                        float e = 1 + 2.2f * Mathf.Pow(appear - 1, 3) + 1.2f * Mathf.Pow(appear - 1, 2);
                        float sc = Mathf.Lerp(1.9f, 1f, e);
                        float bob = Bob ? Mathf.Sin((float)_t * 2.0f + i * 0.8f) * _size * 0.025f : 0;
                        float rot = Mathf.DegToRad((i % 2 == 0 ? -Tilt : Tilt) + (Bob ? Mathf.Sin((float)_t * 1.3f + i) * 1.2f : 0));
                        var center = new Vector2(cx + adv / 2, Size.Y / 2 + bob);
                        DrawSetTransform(center, rot, new Vector2(sc, sc));
                        var pos = new Vector2(-(adv - _size * Spacing) / 2, baseY - Size.Y / 2);
                        var col = Single ?? Colors[i % Colors.Length];
                        bool cjk = IsCjk(rune.Value);
                        int w = cjk ? whiteCjk : white, k = cjk ? inkCjk : ink;
                        float depth = cjk ? 0.02f : 0.035f;
                        switch (pass)
                        {
                            case 0: DrawStringOutline(font, pos + new Vector2(0, _size * 0.09f), ch, HorizontalAlignment.Left, -1, _size, w, new Color(Pal.Ink, 0.3f * appear)); break;
                            case 1: DrawStringOutline(font, pos, ch, HorizontalAlignment.Left, -1, _size, w, new Color(1, 1, 1, appear)); break;
                            case 2: DrawStringOutline(font, pos, ch, HorizontalAlignment.Left, -1, _size, k, new Color(Pal.Ink, appear)); break;
                            default:
                                DrawString(font, pos + new Vector2(0, _size * depth), ch, HorizontalAlignment.Left, -1, _size, new Color(col.Darker(0.22f), appear));
                                DrawString(font, pos, ch, HorizontalAlignment.Left, -1, _size, new Color(col, appear));
                                break;
                        }
                    }
                    i++;
                }
                cx += adv;
            }
        }
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }

    /// <summary>CJK ideographs, kana, full-width forms and CJK punctuation.</summary>
    private static bool IsCjk(int c) =>
        c is >= 0x2E80 and <= 0x9FFF or >= 0xAC00 and <= 0xD7AF or >= 0xF900 and <= 0xFAFF or >= 0xFE30 and <= 0xFE4F
          or >= 0xFF00 and <= 0xFFEF or >= 0x20000 and <= 0x2FA1F;
}
