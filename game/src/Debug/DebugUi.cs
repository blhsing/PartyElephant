using System;
using System.Linq;
using Godot;
using PartyElephant.Core;

namespace PartyElephant.Game.Debug;

/// <summary>Tiny code-only UI kit for the debug screens (plain, readable at 1080p and on a TV).</summary>
public static class DebugUi
{
    private static Theme? _theme;

    public static readonly Color Bg = new(0.08f, 0.07f, 0.12f, 0.92f);
    public static readonly Color PanelBg = new(0.14f, 0.12f, 0.2f, 0.95f);
    public static readonly Color Accent = new(1f, 0.78f, 0.3f);
    public static readonly Color Dim = new(0.7f, 0.68f, 0.78f);
    public static readonly Color Good = new(0.5f, 0.9f, 0.55f);
    public static readonly Color Bad = new(1f, 0.45f, 0.45f);

    public static Theme Theme
    {
        get
        {
            if (_theme is not null) return _theme;
            var t = new Theme { DefaultFontSize = 24 };
            var normal = Box(new Color(0.25f, 0.22f, 0.36f));
            var hover = Box(new Color(0.34f, 0.3f, 0.5f));
            var pressed = Box(new Color(0.45f, 0.36f, 0.2f));
            var disabled = Box(new Color(0.18f, 0.17f, 0.22f));
            foreach (var type in new[] { "Button", "CheckButton", "OptionButton" })
            {
                t.SetStylebox("normal", type, normal);
                t.SetStylebox("hover", type, hover);
                t.SetStylebox("pressed", type, pressed);
                t.SetStylebox("disabled", type, disabled);
                t.SetStylebox("focus", type, new StyleBoxEmpty());
            }
            t.SetStylebox("panel", "PanelContainer", Box(PanelBg, 10));
            t.SetColor("font_color", "Label", new Color(0.95f, 0.94f, 1f));
            _theme = t;
            return t;
        }
    }

    public static StyleBoxFlat Box(Color c, int radius = 8, int pad = 10) => new()
    {
        BgColor = c,
        CornerRadiusTopLeft = radius, CornerRadiusTopRight = radius, CornerRadiusBottomLeft = radius, CornerRadiusBottomRight = radius,
        ContentMarginLeft = pad, ContentMarginRight = pad, ContentMarginTop = pad / 2f, ContentMarginBottom = pad / 2f,
    };

    public static string T(string en, string zh) => I18n.Pick(en, zh);

    public static Label Label(string text, int size = 24, Color? color = null)
    {
        var l = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.Off };
        l.AddThemeFontSizeOverride("font_size", size);
        if (color is { } c) l.AddThemeColorOverride("font_color", c);
        return l;
    }

    public static Label Wrap(string text, int size = 22, Color? color = null)
    {
        var l = Label(text, size, color);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        l.CustomMinimumSize = new Vector2(200, 0);
        return l;
    }

    public static Button Button(string text, Action onClick, bool enabled = true)
    {
        var b = new Button { Text = text, Disabled = !enabled, FocusMode = Control.FocusModeEnum.None };
        b.Pressed += () => { AudioService.Sfx("ui_click"); Log.Guard("debug", onClick); };
        return b;
    }

    public static VBoxContainer VBox(int sep = 8) { var v = new VBoxContainer(); v.AddThemeConstantOverride("separation", sep); return v; }
    public static HBoxContainer HBox(int sep = 10) { var h = new HBoxContainer(); h.AddThemeConstantOverride("separation", sep); return h; }

    public static PanelContainer Panel(Control content, Color? bg = null)
    {
        var p = new PanelContainer();
        if (bg is { } c) p.AddThemeStyleboxOverride("panel", Box(c, 10));
        var m = new MarginContainer();
        foreach (var side in new[] { "left", "right", "top", "bottom" }) m.AddThemeConstantOverride("margin_" + side, 14);
        m.AddChild(content);
        p.AddChild(m);
        return p;
    }

    public static Control Spacer(float h = 12) => new Control { CustomMinimumSize = new Vector2(0, h) };

    public static Control Expand(Control c) { c.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; return c; }

    public static ScrollContainer Scroll(Control content)
    {
        var s = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        content.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        s.AddChild(content);
        return s;
    }

    /// <summary>Stable colour per slot / player index (golden-angle hues).</summary>
    public static Color SlotColor(int slot) => Color.FromHsv((slot * 0.618034f) % 1f, 0.65f, 0.95f);

    public static string Name(SessionView s, int? id) =>
        id is null ? "-" : s.Players.FirstOrDefault(p => p.Id == id)?.Name ?? $"#{id}";

    public static string PlayerTags(PlayerView p)
    {
        var tags = new System.Collections.Generic.List<string>();
        if (p.IsBot) tags.Add(T("bot", "機器人"));
        if (!p.Connected) tags.Add(T("offline", "離線"));
        if (p.Hidden) tags.Add(T("away", "離開畫面"));
        if (p.Left) tags.Add(p.Kicked ? T("kicked", "已踢出") : T("left", "已離開"));
        if (p.Late) tags.Add(T("late", "等待下一輪"));
        if (p.IsProvider) tags.Add(T("internet", "提供網路"));
        return tags.Count == 0 ? "" : "(" + string.Join(", ", tags) + ")";
    }

    public static string PhaseName(Phase p) => p switch
    {
        Phase.Lobby => T("Lobby", "大廳"),
        Phase.Pick => T("Kart pick", "選車"),
        Phase.Practice => T("Practice", "練習"),
        Phase.Countdown => T("Countdown", "倒數"),
        Phase.Playing => T("Playing", "遊戲中"),
        Phase.RoundResults => T("Round results", "回合結果"),
        Phase.Podium => T("Podium", "頒獎台"),
        Phase.WhiteElephant => T("White elephant", "交換禮物"),
        Phase.Finished => T("Finished", "結束"),
        _ => p.ToString(),
    };

    public static string PauseReasonText(SessionView s, PauseInfo r) => r.Reason switch
    {
        PauseReason.PhoneDisconnected => T($"{Name(s, r.PlayerId)}'s phone disconnected", $"{Name(s, r.PlayerId)} 的手機斷線"),
        PauseReason.PhoneHidden => T($"{Name(s, r.PlayerId)} left the game page", $"{Name(s, r.PlayerId)} 離開了遊戲畫面"),
        PauseReason.HostUnfocused => T("The game window lost focus", "遊戲視窗失去焦點"),
        PauseReason.Manual => T("Paused by the host", "主持人暫停"),
        PauseReason.PhoneSettings => T($"{Name(s, r.PlayerId)} is adjusting settings ({r.SecondsLeft} s)", $"{Name(s, r.PlayerId)} 正在調整設定（{r.SecondsLeft} 秒）"),
        PauseReason.GraphicsAdjust => T($"{Name(s, r.PlayerId)} is adjusting graphics, not ready ({r.SecondsLeft} s)", $"{Name(s, r.PlayerId)} 正在調整畫質，還沒按準備好（{r.SecondsLeft} 秒）"),
        _ => r.Reason.ToString(),
    };

    public static void Clear(Node n)
    {
        foreach (var c in n.GetChildren()) { n.RemoveChild(c); c.QueueFree(); }
    }
}
