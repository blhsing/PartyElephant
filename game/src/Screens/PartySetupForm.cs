using System;
using Godot;
using PartyElephant.Core;
using PartyElephant.Game.Ui;

namespace PartyElephant.Game.Screens;

/// <summary>
/// The party-setup fields of the live broadcast (plan 4.7 item 6): city, group or company name, a spelling hint for the
/// speech model, and the "Hosts joke about names" switch. Shared by the settings panel and the first-time step.
/// A text is saved when it is submitted or the field loses focus; the switch saves at once. Nothing is defaulted.
/// </summary>
public partial class PartySetupForm : VBoxContainer
{
    private readonly LineEdit _city, _group, _spell;
    private readonly CandyToggle _jokes;
    private readonly Label _note;
    private readonly ResearchRow _research = new();
    private GameSettings? _cur;

    private static GameClient Client => GameClient.Instance;
    private static string T(string k) => I18n.T(k);

    public PartySetupForm()
    {
        AddThemeConstantOverride("separation", 6);
        _city = Field(T("setup.cityHint"));
        _group = Field(T("setup.groupHint"));
        _spell = Field(T("setup.spellingHint"));
        _jokes = new CandyToggle(true, on => Client.ChangeSettings(x => x with { NameJokes = on }));
        AddChild(Row(T("setup.city"), _city));
        AddChild(Row(T("setup.group"), _group));
        AddChild(Row(T("setup.spelling"), _spell));
        AddChild(Row(T("setup.nameJokes"), _jokes));
        _note = Kit.Wrap(T("setup.note"), 24, Pal.InkSoft);
        AddChild(_note);
        AddChild(_research);
        AddChild(Kit.Wrap(T("research.note"), 22, Pal.InkSoft));
    }

    private LineEdit Field(string hint)
    {
        var e = new LineEdit { MaxLength = GameSettings.MaxPartyText, SelectAllOnFocus = true, PlaceholderText = hint }.Expand();
        e.AddThemeFontSizeOverride("font_size", 26);
        e.TextSubmitted += _ => Commit();
        e.FocusExited += Commit;
        return e;
    }

    private static HBoxContainer Row(string label, Control ctl)
    {
        var row = Kit.H(12);
        row.CustomMinimumSize = new Vector2(0, 62);
        var l = Kit.Text(label, 30, Pal.Ink, true);
        l.CustomMinimumSize = new Vector2(236, 0);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        row.AddChild(l);
        ctl.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(ctl);
        return row;
    }

    /// <summary>Saves the three texts (empty = cleared). Safe to call often; nothing is sent when nothing changed.</summary>
    public void Commit()
    {
        if (_cur is null) return;
        string? city = GameSettings.CleanText(_city.Text), group = GameSettings.CleanText(_group.Text), spell = GameSettings.CleanText(_spell.Text);
        if (city == _cur.PartyCity && group == _cur.PartyGroup && spell == _cur.PartyGroupSpelling) return;
        _ = Client.ChangeSettings(x => x with { PartyCity = city, PartyGroup = group, PartyGroupSpelling = spell });
    }

    public void Refresh(GameSettings st)
    {
        _cur = st;
        if (!_city.HasFocus()) _city.Text = st.PartyCity ?? "";
        if (!_group.HasFocus()) _group.Text = st.PartyGroup ?? "";
        if (!_spell.HasFocus()) _spell.Text = st.PartyGroupSpelling ?? "";
        _jokes.SetOn(st.NameJokes);
        _research.Refresh(st);
    }

    public void FocusFirst() => _city.GrabFocus();
}

/// <summary>The first-time host-menu step shown when commentary is first on (and editable later in the settings).</summary>
public static class PartySetupModal
{
    private static bool _shownThisRun;

    /// <summary>True when the step is due: commentary on, something that can speak is configured, never answered.</summary>
    public static bool Due(GameSettings st, bool speechConfigured) => st.CommentaryOn && !st.PartySetupDone && speechConfigured && !_shownThisRun;

    public static void Open(Node host, GameSettings current)
    {
        _shownThisRun = true;
        var m = Modal.Show(host, T("setup.title"), Pal.Tangerine.Darker(0.08f), 1180);
        m.Body.AddChild(Kit.Wrap(T("setup.intro"), 30, Pal.Ink));
        var form = new PartySetupForm();
        m.Body.AddChild(form);
        form.Refresh(current);
        void Finish()
        {
            form.Commit();
            _ = GameClient.Instance.ChangeSettings(x => x with { PartySetupDone = true });
            m.Close();
        }
        var skip = new CandyButton(T("setup.skip"), Candy.Neutral, 30, "back", Finish) { ClickSfx = "ui_back" };
        var done = new CandyButton(T("setup.done"), Candy.Confirm, 32, "check", Finish);
        m.Buttons.AddChild(skip);
        m.Buttons.AddChild(done);
        m.Ready += () => form.FocusFirst();
    }

    private static string T(string k) => I18n.T(k);
}
