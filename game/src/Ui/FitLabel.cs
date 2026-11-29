using System;
using Godot;

namespace PartyElephant.Game.Ui;

/// <summary>
/// A label that shrinks its font until the text fits (PLAN §3 "Name length": names shrink rather than being cut off).
/// Measures with its own font at layout time and re-fits whenever the text, the size or the theme changes; goes down
/// to <see cref="MinFrac"/> (60 %) of <see cref="BaseSize"/> and only clips with an ellipsis below that floor.
/// Two modes: fill the width the parent gives it (<see cref="MaxWidth"/> = 0), or size itself to its text up to
/// <see cref="MaxWidth"/> (for chips in box containers).
/// </summary>
public partial class FitLabel : Label
{
    private int _base = 28;
    private float _maxWidth;
    private string? _fitText;
    private float _fitAvail = -1;
    private int _fitBase = -1;

    /// <summary>Font size when the text fits.</summary>
    public int BaseSize { get => _base; set { if (_base != value) { _base = value; Refit(); } } }
    /// <summary>Lowest font size as a fraction of <see cref="BaseSize"/>.</summary>
    public float MinFrac { get; set; } = Kit.NameMinFrac;
    /// <summary>&gt; 0: the label is as wide as its text, but at most this wide (it shrinks the text to stay inside).</summary>
    public float MaxWidth { get => _maxWidth; set { if (_maxWidth != value) { _maxWidth = value; Refit(); } } }
    /// <summary>Font size in use after the last fit.</summary>
    public int FittedSize { get; private set; }

    public FitLabel()
    {
        ClipText = true;
        TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        MouseFilter = MouseFilterEnum.Ignore;
        VerticalAlignment = VerticalAlignment.Center;
    }

    public override void _Notification(int what)
    {
        if (what is (int)NotificationResized or (int)NotificationThemeChanged or (int)NotificationReady) Refit();
    }

    // Label has no text-changed signal: compare once per frame (cheap: a reference compare in the common case).
    public override void _Process(double delta)
    {
        if (!ReferenceEquals(_fitText, Text) && _fitText != Text) Refit();
    }

    /// <summary>Fits now (also called automatically on text / size changes).</summary>
    public void Refit()
    {
        var font = GetThemeFont("font");
        if (font is null) return;
        string text = Text;
        float avail = _maxWidth > 0 ? _maxWidth : Size.X;
        if (text == _fitText && Math.Abs(avail - _fitAvail) < 0.5f && _fitBase == _base) return;
        _fitText = text;
        _fitAvail = avail;
        _fitBase = _base;
        int fs = avail > 1 ? Kit.FitSize(text, _base, avail - 2, font, MinFrac) : _base;
        FittedSize = fs;
        AddThemeFontSizeOverride("font_size", fs);
        if (_maxWidth > 0)
        {
            float w = font.GetStringSize(text, HorizontalAlignment.Left, -1, fs).X + 4;
            CustomMinimumSize = new Vector2(Math.Min(w, _maxWidth), CustomMinimumSize.Y);
        }
    }
}
