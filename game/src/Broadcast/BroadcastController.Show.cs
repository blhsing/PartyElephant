using System;
using System.Collections.Generic;
using System.Linq;
using PartyElephant.Core;
using PartyElephant.Core.Broadcast;

namespace PartyElephant.Game.Commentary;

/// <summary>
/// The hosts on the screens between the games: the ranking screen after each minigame (a quick exchange that fits its
/// countdown: <see cref="RankingLines"/>) and the final podium (build-up, reveal, reaction with a stat, banter, celebration:
/// <see cref="PodiumShow"/>; the PodiumScreen holds each reveal until its build-up has been said).
/// </summary>
public partial class BroadcastController
{
    private Phase _showPhase = Phase.Finished;
    private double _phaseDeadline = double.NaN;
    private Dictionary<int, int>? _ranksBefore, _ranksLast;
    private PodiumShow? _podium;

    /// <summary>Every session view: phase changes (the screen changed under the hosts) and the end time of a timed phase.</summary>
    private void ShowOnSession(SessionView s)
    {
        _phaseDeadline = s.PhaseEndsIn is { } left ? Log.Now + left : double.NaN;
        if (s.Phase == _showPhase) return;
        var was = _showPhase;
        _showPhase = s.Phase;
        StatsPhase(s);
        if (s.Phase is Phase.RoundResults or Phase.Podium && was != s.Phase)
        {
            // a new screen: the race talk is over (the last line may finish its sentence while the results come in)
            _director?.Hush();
            _queue.Interrupted();
            if (_current is { Active: true }) _current.Cancel();          // a scene cut: the ranking or podium lines start at once
        }
        if (s.Phase == Phase.RoundResults)
        {
            _ranksBefore = _ranksLast;
            _ranksLast = s.Players.Where(p => p.Rank > 0).ToDictionary(p => p.Id, p => p.Rank);
        }
        if (s.Phase != Phase.Podium) _podium = null;
        if (s.Phase is Phase.Lobby) { _ranksBefore = _ranksLast = null; }
    }

    /// <summary>The ranking screen's lines: the round's winner by one host, the standings by the other, as much as fits before the countdown ends.</summary>
    private MomentPlan RankingPlan(SessionView s, Moment m)
    {
        double left = double.IsNaN(_phaseDeadline) ? 9 : _phaseDeadline - Log.Now;
        var rows = s.Players.Where(p => !p.Left && !p.Hidden && p.Rank > 0).Select(p => new StandingRow(p.Id, p.Name, p.Rank, p.Points)).ToList();
        var lead = _director?.Air.Lead() ?? HostSeat.PlayByPlay;
        var lines = RankingLines.Plan(Lang, m.Who, m.GameName, rows, _ranksBefore, left, lead, _rng);
        Log.Info("broadcast", $"ranking screen: {lines.Count} lines for {left:0.0} s");
        return new MomentPlan(MomentKind.RoundResult, lines, [], false, 0, Math.Max(1, left), "round result", new Dictionary<string, object?>());
    }

    /// <summary>A queued line on a timed screen must end before the screen does (estimated): otherwise it is left out, never cut off.</summary>
    private bool FitsPhase(string text)
    {
        if (_s is not { Phase: Phase.RoundResults } || double.IsNaN(_phaseDeadline)) return true;
        double end = Log.Now + RankingLines.Latency + SpeechCacheMath.EstimateSeconds(Lang == "en" ? "en" : "zh", text);
        return end <= _phaseDeadline - RankingLines.Margin * 0.5;
    }

    // ------------------------------------------------------------------ podium

    /// <summary>The podium screen asks before revealing <paramref name="place"/>: true while the hosts are still building up to it.</summary>
    public bool PodiumHoldsReveal(int place) => _podium is { } p && AllowedShow() && p.HoldsReveal(place, _clock.Now);

    /// <summary>The podium screen revealed <paramref name="place"/>.</summary>
    public void PodiumRevealed(int place) => _podium?.Revealed(place, _clock.Now);

    private void PodiumTick(SessionView s, bool speaking)
    {
        if (s.Phase != Phase.Podium) return;
        if (_podium is null)
        {
            var top = s.Players.Where(p => p.Rank is >= 1 and <= 3).OrderBy(p => p.Rank).ToList();
            if (top.Count == 0) return;
            int field = s.Players.Count(p => !p.Hidden);
            var entries = top.Select(p => new PodiumEntry(p.Rank, p.Name,
                PodiumShow.Stat(Lang, _story.ResultsOf(p.Id), field, _story.BestMoment(p.Id, Lang), p.Points, GameName))).ToList();
            _podium = new PodiumShow(Lang, entries, _director?.Air.Lead() ?? HostSeat.PlayByPlay, _rng);
            Log.Info("broadcast", $"podium show: {string.Join(" | ", entries.Select(e => $"{e.Place} {e.Name}: {e.Stat}"))}");
        }
        if (_podium.Next(_clock.Now, speaking) is { } line) SayShowLine(line);
    }

    private void SayShowLine(BanterLine line)
    {
        if (_validator is null || !_validator.Check(line.Text, playByPlay: false).Ok) { Log.Info("broadcast", "a show line failed the check and was skipped: " + line.Text); return; }
        _director?.Remember(line.Text);
        Say(new SpeechRequest(line.Seat, line.Text, line.Delivery ?? Delivery.Lively, false) { CreatedAt = _clock.Now, Kind = LineKind.Moment });
    }
}
