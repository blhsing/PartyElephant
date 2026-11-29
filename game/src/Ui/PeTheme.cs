using Godot;

namespace PartyElephant.Game.Ui;

/// <summary>The Godot <see cref="Theme"/> of the host screens (fonts, text fields, scroll bars, tooltips).</summary>
public static class PeTheme
{
    private static Theme? _theme;

    private static StyleBoxFlat Box(Color bg, Color border, int bw, int radius, int mx = 0, int my = 0)
    {
        var s = new StyleBoxFlat { BgColor = bg, BorderColor = border, AntiAliasing = true };
        s.SetBorderWidthAll(bw);
        s.SetCornerRadiusAll(radius);
        s.ContentMarginLeft = s.ContentMarginRight = mx;
        s.ContentMarginTop = s.ContentMarginBottom = my;
        return s;
    }

    public static Theme Get()
    {
        if (_theme is not null) return _theme;
        var t = new Theme { DefaultFont = Fonts.Body, DefaultFontSize = 30 };
        t.SetColor("font_color", "Label", Pal.Ink);

        t.SetStylebox("normal", "LineEdit", Box(Pal.Snow, Pal.Ink, 4, 16, 18, 10));
        t.SetStylebox("focus", "LineEdit", Box(new Color(0, 0, 0, 0), Pal.Gold.Darker(0.05f), 5, 16, 18, 10));
        t.SetStylebox("read_only", "LineEdit", Box(new Color("E6DCCB"), Pal.InkSoft, 4, 16, 18, 10));
        t.SetColor("font_color", "LineEdit", Pal.Ink);
        t.SetColor("font_placeholder_color", "LineEdit", new Color(Pal.Ink, 0.4f));
        t.SetColor("caret_color", "LineEdit", Pal.Red);
        t.SetColor("selection_color", "LineEdit", new Color(Pal.Ice, 0.45f));
        t.SetFont("font", "LineEdit", Fonts.Bold);
        t.SetFontSize("font_size", "LineEdit", 32);
        t.SetConstant("minimum_character_width", "LineEdit", 6);

        foreach (var bar in new[] { "VScrollBar", "HScrollBar" })
        {
            var track = Box(new Color(Pal.Ink, 0.16f), new Color(0, 0, 0, 0), 0, 8, 8, 8);
            t.SetStylebox("scroll", bar, track);
            t.SetStylebox("scroll_focus", bar, track);
            t.SetStylebox("grabber", bar, Box(Pal.Caramel, Pal.Ink, 3, 8));
            t.SetStylebox("grabber_highlight", bar, Box(Pal.Gold, Pal.Ink, 3, 8));
            t.SetStylebox("grabber_pressed", bar, Box(Pal.Red, Pal.Ink, 3, 8));
        }
        t.SetConstant("separation", "HBoxContainer", 16);
        t.SetConstant("separation", "VBoxContainer", 16);
        t.SetConstant("h_separation", "HFlowContainer", 14);
        t.SetConstant("v_separation", "HFlowContainer", 14);
        t.SetConstant("h_separation", "GridContainer", 16);
        t.SetConstant("v_separation", "GridContainer", 14);

        var tip = Box(Pal.Midnight, Pal.Ink, 4, 14, 16, 10);
        t.SetStylebox("panel", "TooltipPanel", tip);
        t.SetColor("font_color", "TooltipLabel", Pal.Snow);
        t.SetFontSize("font_size", "TooltipLabel", 26);
        return _theme = t;
    }
}
