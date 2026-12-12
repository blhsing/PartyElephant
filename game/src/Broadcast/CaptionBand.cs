using Godot;
using PartyElephant.Game.Ui;

namespace PartyElephant.Game.Commentary;

/// <summary>
/// The caption of a spoken line for split-screen games (a 6 x 6 grid fills the whole screen): a band at the bottom of the
/// screen that the grid does NOT use (<see cref="BroadcastController"/> shrinks <c>MinigameHost.Hud</c> by <see cref="Height"/>
/// while the band is reserved). One line only: the font gets smaller for a long line, then the text is trimmed.
/// </summary>
public partial class CaptionBand : Control
{
    public const float Height = 64;
    private const int MaxSize = 38, MinSize = 22;
    private const float MaxWidth = 1780;

    private readonly SubtitleState _state = new();
    private readonly Label _who, _text;
    private readonly HBoxContainer _row;

    public CaptionBand()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        this.Anchor(0, 1, 1, 1, 0, -Height, 0, 0);
        var bg = new ColorRect { Color = Pal.Night3, MouseFilter = MouseFilterEnum.Ignore }.Full();
        AddChild(bg);
        var rule = new ColorRect { Color = new Color(Pal.Gold, 0.9f), MouseFilter = MouseFilterEnum.Ignore };
        rule.Anchor(0, 0, 1, 0, 0, 0, 0, 3);
        AddChild(rule);
        _who = Kit.Text("", MaxSize, Pal.Gold, true, 4, Pal.Ink);
        _text = Kit.Text("", MaxSize, Pal.Snow, true, 4, Pal.Ink);
        _text.ClipText = true;
        _text.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _row = Kit.H(14, _who, _text);
        _row.Alignment = BoxContainer.AlignmentMode.Center;
        _row.MouseFilter = MouseFilterEnum.Ignore;
        _row.Anchor(0, 0, 1, 1, 20, 2, -20, 0);
        _row.Modulate = new Color(1, 1, 1, 0);
        AddChild(_row);
        Visible = false;
    }

    public string Line => _text.Text;

    public void Show(string speaker, string text)
    {
        string who = speaker.Length == 0 ? "" : speaker + (I18n.Language == I18n.En ? ":" : "：");
        int size = MaxSize;
        var font = Fonts.Bold;
        while (size > MinSize && font.GetStringSize(who + "  " + text, HorizontalAlignment.Left, -1, size).X + 12 > MaxWidth) size -= 2;
        foreach (var l in new[] { _who, _text }) l.AddThemeFontSizeOverride("font_size", size);
        _who.Text = who;
        _text.Text = text;
        float w = font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X + 12;
        _text.CustomMinimumSize = new Vector2(Mathf.Min(w, MaxWidth - _who.GetMinimumSize().X), 0);
        _state.Show(speaker, text);
        _row.Modulate = Colors.White;
    }

    public void Ended() => _state.Ended(Log.Now);

    public void Clear()
    {
        _state.Clear();
        _row.Modulate = new Color(1, 1, 1, 0);
    }

    public override void _Process(double delta) => _row.Modulate = new Color(1, 1, 1, (float)_state.Alpha(Log.Now));
}
