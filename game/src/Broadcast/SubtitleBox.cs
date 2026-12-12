using Godot;
using PartyElephant.Game.Ui;

namespace PartyElephant.Game.Commentary;

/// <summary>
/// The subtitle of a spoken line: the host's name in gold and the line in white on a dark pill; it fades out some time
/// after the line ended. Used as the strip at the bottom of the TV and inline in the settings' Hosts section.
/// </summary>
public partial class SubtitleBox : PanelBox
{
    private readonly SubtitleState _state = new();
    private readonly Label _who, _text;
    private readonly bool _permanent;
    private readonly int _size;
    private float _fitWidth;

    /// <summary>Widest text in pixels before it wraps (strip mode); can change while shown (the results screen leaves less room).</summary>
    public float FitWidth { get => _fitWidth; set => _fitWidth = value; }

    /// <param name="permanent">Stays visible (empty) instead of hiding, so a layout around it does not jump.</param>
    /// <param name="fitWidth">
    /// &gt; 0: the pill is as wide as the line (up to this many pixels for the text, then it wraps); use it in a centring
    /// container. 0: the text fills the width the parent gives and wraps there.
    /// </param>
    public SubtitleBox(int size = 38, bool permanent = false, float fitWidth = 0)
    {
        _permanent = permanent;
        _size = size;
        _fitWidth = fitWidth;
        Fill(new Color(Pal.Night3, 0.9f), new Color(Pal.Midnight, 0.9f)).Radius(34).Border(4, new Color(Pal.Gold, 0.9f)).Ring(0).Shadow(10, 5, 0.35f);
        SetPad(26, 10, 30, 14);
        MouseFilter = MouseFilterEnum.Ignore;
        _who = Kit.Text("", size, Pal.Gold, true, 5, Pal.Ink);
        _who.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _text = Kit.Wrap("", size, Pal.Snow, true);
        _text.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        Kit.Style(_text, size, Pal.Snow, true, 5, Pal.Ink);
        if (fitWidth > 0) _text.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        AddChild(Kit.H(16, _who, _text));
        Visible = permanent;
        if (permanent) Modulate = new Color(1, 1, 1, 0);
    }

    public SubtitleBox() : this(38) { }

    public string Speaker => _who.Text;
    public string Line => _text.Text;

    public void Show(string speaker, string text)
    {
        _who.Text = speaker.Length == 0 ? "" : speaker + (I18n.Language == I18n.En ? ":" : "：");
        _text.Text = text;
        if (_fitWidth > 0)
        {
            var font = _text.GetThemeFont("font");
            float w = font.GetStringSize(text, HorizontalAlignment.Left, -1, _size).X + 12;
            _text.CustomMinimumSize = new Vector2(Mathf.Min(w, _fitWidth), 0);
        }
        _state.Show(speaker, text);
        Visible = true;
        Modulate = Colors.White;
    }

    /// <summary>The line stopped sounding: hold a moment, then fade.</summary>
    public void Ended() => _state.Ended(Log.Now);

    public void Clear()
    {
        _state.Clear();
        Modulate = new Color(1, 1, 1, 0);
        if (!_permanent) Visible = false;
    }

    public override void _Process(double delta)
    {
        float a = (float)_state.Alpha(Log.Now);
        if (a <= 0.001f && !_permanent) { if (Visible) Visible = false; return; }
        Modulate = new Color(1, 1, 1, a);
    }
}
