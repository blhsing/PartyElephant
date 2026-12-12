using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PartyElephant.Core;
using PartyElephant.Core.Broadcast;

namespace PartyElephant.Game.Commentary;

/// <summary>
/// Layer C of the broadcast (plan 4.4 and 4.7 item 5), the research sheet: a background run of search and verification for the host's city,
/// started from the lobby minutes before the hosts need it, cached for eight hours, never blocking. The writer gets the season, the days
/// to Christmas and one or two short facts (live ones when the sheet has them, else shipped evergreen trivia) in the facts sheet of the
/// greeting and of the quiet-moment banter. Nothing is requested while the commentary switch is off, the research slot is off, no city is
/// set, or the game is a demo; and the request carries only the city, the date and the topics (<see cref="ResearchGuard"/>).
/// </summary>
public partial class BroadcastController
{
    private readonly ResearchPicker _picker = new();
    private double _nextResearchCheck;
    private int _researchBanterCount;

    public ResearchService Research => EndpointService.Research;

    /// <summary>The research slot is switched on and complete (address and model).</summary>
    public static bool ResearchSlotReady() => EndpointService.Store.Config.ResearchWriter() is not null;

    /// <summary>The hosts can speak at all (a speech server address is set and its slot is on): without that nothing needs a sheet.</summary>
    private static bool HostsConfigured(GameSettings st) => EndpointService.SpeechUrl(st) is not null;

    private void ResearchTick(SessionView s)
    {
        double now = Log.Now;
        if (now < _nextResearchCheck) return;
        _nextResearchCheck = now + 2;
        var st = s.Settings;
        if (!st.CommentaryOn || s.Demo) return;
        if (Research.Due(HostsConfigured(st), ResearchSlotReady(), Lang, PartySetup.From(st), s.Demo)) StartResearch(s, force: false);
    }

    /// <summary>Starts a research run in the background. False when nothing can run (commentary off, slot off, no city, hosts not configured).</summary>
    public bool StartResearch(SessionView? s, bool force)
    {
        s ??= _s;
        if (s is null) return false;
        var st = s.Settings;
        var setup = PartySetup.From(st);
        if (!st.CommentaryOn || s.Demo || !HostsConfigured(st) || setup.City is null) return false;
        var store = EndpointService.Store;
        if (store.Config.ResearchWriter() is not { } slot || TextModels.CreateSearch(store, slot, EndpointService.Http) is not { } model) return false;
        var names = s.Players.Select(p => p.Name).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct().ToList();
        string lang = Lang;
        var svc = Research;
        _ = RunResearch(svc, model, lang, setup, names, force);
        return true;
    }

    private static async System.Threading.Tasks.Task RunResearch(ResearchService svc, ISearchModel model, string lang, PartySetup setup, List<string> names, bool force)
    {
        Log.Info("broadcast", $"research started ({lang}{(force ? ", forced" : "")}), slot {model.SlotId}");
        var r = await svc.RefreshAsync(model, lang, setup, names, force, CancellationToken.None);
        Log.Info("broadcast", r.State == ResearchState.Ready
            ? $"research ready: {r.Facts} facts of {r.Candidates} candidates, {r.Millis / 1000.0:0.0} s, about ${r.CostUsd:0.000}{(r.FromCache ? " (cache)" : "")}"
            : $"research gave nothing ({r.State}/{r.Failure}/{r.Model}): evergreen trivia only");
    }

    /// <summary>Short sheet facts for the writer (or the greeting's template): live first, evergreen trivia to fill in, never a repeat in a party.</summary>
    private List<ResearchFact> ResearchNotes(int count, params string[] prefer)
    {
        if (_s is not { } s || !s.Settings.CommentaryOn) return [];
        var sheet = Research.Sheet(Lang, PartySetup.From(s.Settings));
        return _picker.Next(sheet, BroadcastData.Evergreen, DateTimeOffset.Now, count, _rng, prefer);
    }

    /// <summary>Banter in the lobby and in quiet stretches of a game mentions a note every other time, so the sheet flavours the talk without taking it over.</summary>
    private IReadOnlyList<string>? BanterNotes(SessionView s)
    {
        if (s.Phase == Phase.RoundResults) return null;
        if (_researchBanterCount++ % 2 != 0) return null;
        var notes = ResearchNotes(1, ResearchTopics.Local, ResearchTopics.Christmas, ResearchTopics.Weather);
        return notes.Count == 0 ? null : notes.Select(n => n.Text).ToList();
    }
}
