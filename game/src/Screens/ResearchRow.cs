using System;
using Godot;
using PartyElephant.Core;
using PartyElephant.Core.Broadcast;
using PartyElephant.Game.Commentary;
using PartyElephant.Game.Ui;

namespace PartyElephant.Game.Screens;

/// <summary>
/// The research sheet in the host menu (plan 4.7 item 5): a "Refresh research" button and a visible "last updated" line that
/// says what the hosts are using right now (a live verified sheet and when it was fetched, shipped trivia, or why research is
/// not running). Shown under the party setup and under the model endpoints. The line follows the service by itself once a second.
/// </summary>
public partial class ResearchRow : VBoxContainer
{
    private readonly Label _line;
    private readonly CandyButton _button;
    private GameSettings? _cur;
    private double _next;

    private static string T(string k) => I18n.T(k);

    public ResearchRow()
    {
        AddThemeConstantOverride("separation", 4);
        _button = new CandyButton(T("research.refresh"), Candy.Ice, 26, "refresh", Press) { SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        _line = Kit.Wrap("", 24, Pal.InkSoft);
        _line.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddChild(Kit.H(14, _button, _line));
    }

    public void Refresh(GameSettings st)
    {
        _cur = st;
        Update();
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree() || Log.Now < _next) return;
        _next = Log.Now + 1;
        Update();
    }

    private void Press()
    {
        var c = BroadcastController.Instance;
        if (c is null || !c.StartResearch(null, true))
        {
            Notify.Show(Why(_cur) ?? T("common.failed"), NotifyKind.Warning);
            return;
        }
        Update();
    }

    /// <summary>Why nothing can run now (shown on the line and when the button is pressed), or null when research can run.</summary>
    private static string? Why(GameSettings? st)
    {
        if (st is null) return null;
        if (!st.CommentaryOn) return T("research.off.commentary");
        if (!BroadcastController.ResearchSlotReady()) return T("research.off.slot");
        if (PartySetup.From(st).City is null) return T("research.off.city");
        if (EndpointService.SpeechUrl(st) is null) return T("research.off.hosts");
        return null;
    }

    private static string FailureText(ResearchStatus s) => s.Failure switch
    {
        ResearchFailure.Model => s.Model switch
        {
            ModelFailure.Unauthorized => T("endpoints.t.unauthorized"),
            ModelFailure.NotFound => T("endpoints.t.notFound"),
            ModelFailure.RateLimited => T("endpoints.t.rateLimited"),
            ModelFailure.Timeout => T("endpoints.t.timeout"),
            ModelFailure.Network => T("endpoints.t.network"),
            _ => T("endpoints.t.server"),
        },
        ResearchFailure.TooFew => T("research.f.tooFew"),
        ResearchFailure.NotVerified => T("research.f.notVerified"),
        ResearchFailure.Unsafe => T("research.f.unsafe"),
        _ => T("research.f.badReply"),
    };

    private void Update()
    {
        var st = _cur;
        if (st is null) return;
        var svc = EndpointService.Research;
        var status = svc.StatusFor(I18n.Language == I18n.En ? "en" : "zh-TW", PartySetup.From(st));
        string? why = Why(st);
        bool running = status.State == ResearchState.Running;
        _button.SetDisabled(running);
        string text; Color color = Pal.InkSoft;
        if (running) text = T("research.running");
        else if (status.UpdatedAt is { } at)
        {
            int mins = Math.Max(0, (int)(DateTimeOffset.Now - at).TotalMinutes);
            string ago = mins < 1 ? T("research.justNow") : T("research.minAgo").Replace("{n}", mins.ToString());
            text = T("research.updated").Replace("{time}", at.ToLocalTime().ToString("HH:mm")).Replace("{ago}", ago).Replace("{n}", status.Facts.ToString());
            if (status.FromCache) text += " " + T("research.cached");
            color = Pal.DeepPine;
        }
        else if (why is not null) text = why + " " + T("research.useTrivia");
        else if (status.State == ResearchState.Failed) { text = T("research.failed").Replace("{why}", FailureText(status)) + " " + T("research.useTrivia"); color = Pal.Berry; }
        else text = T("research.never") + " " + T("research.useTrivia");
        _line.Text = text;
        _line.AddThemeColorOverride("font_color", color);
    }
}
