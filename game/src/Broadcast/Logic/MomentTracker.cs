using System;
using System.Collections.Generic;
using System.Linq;
using PartyElephant.Core;
using PartyElephant.Core.Broadcast;

namespace PartyElephant.Game.Commentary;

/// <summary>
/// Reads the stream of session views and says when a moment of plan 4.6 happens: the TV opens with nobody in the lobby (greeting),
/// a player joins (welcome by name, joiners within a moment are welcomed together), a minigame is about to start (practice),
/// a round result shows, a gift is to be picked or stolen, the podium is revealed (third, second, first) and the game ends
/// (sign-off). No Godot types: the unit tests drive it with plain views. Demo games and bots never cause a moment.
/// </summary>
public sealed class MomentTracker
{
    public const double JoinSettle = 1.5, WelcomeGap = 6.0;
    // the podium screen reveals third at 1.0 s, second at 2.3 s and first at 3.9 s after it opens
    public const double ThirdAt = 1.2, SecondAt = 2.5, FirstAt = 4.1;

    private readonly Func<string, string> _gameName;
    private bool _primed, _greeted, _signedOff;
    private Phase _phase = Phase.Finished;
    private string? _gameId;
    private readonly HashSet<int> _known = [];
    private readonly List<string> _joinPending = [];
    private double _joinSince = double.NaN, _lastWelcome = double.NegativeInfinity;
    private string? _practiceKey, _resultKey;
    private int? _pickerId;
    private int _logSeen;
    private double _podiumAt = double.NaN;
    private int _podiumStep;

    public MomentTracker(Func<string, string> gameName) => _gameName = gameName;

    /// <summary>Moments that are due now. <paramref name="allowed"/> false: nothing is emitted (and nothing is owed later), but the state moves on.</summary>
    public List<Moment> Observe(SessionView s, double now, bool allowed)
    {
        var result = new List<Moment>();
        if (s.Demo) { _primed = false; _phase = s.Phase; return result; }

        bool newGame = s.GameId != _gameId;
        if (newGame || (_phase != Phase.Lobby && s.Phase == Phase.Lobby))
        {
            _greeted = false; _signedOff = false; _practiceKey = null; _resultKey = null; _pickerId = null; _logSeen = 0;
            _podiumAt = double.NaN; _podiumStep = 0; _joinPending.Clear(); _joinSince = double.NaN;
            if (newGame) { _known.Clear(); _primed = false; }
        }
        _gameId = s.GameId;

        var humans = s.Players.Where(p => !p.IsBot && !p.Left && !p.Hidden && !p.Kicked).ToList();
        string NameOf(int? id) => s.Players.FirstOrDefault(p => p.Id == id)?.Name ?? "";

        // ---- lobby: greeting, welcomes
        if (!_primed)
        {
            // players already there when the TV started are not welcomed again
            foreach (var p in humans) _known.Add(p.Id);
            _primed = true;
            if (s.Phase == Phase.Lobby && humans.Count == 0 && allowed && !_greeted) { _greeted = true; result.Add(new Moment(MomentKind.LobbyGreeting, [])); }
            else if (s.Phase == Phase.Lobby && humans.Count == 0 && !allowed) { /* the greeting is owed: try again when allowed */ }
            else _greeted = true;
        }
        else if (s.Phase == Phase.Lobby && !_greeted && humans.Count == 0 && allowed)
        {
            _greeted = true;
            result.Add(new Moment(MomentKind.LobbyGreeting, []));
        }
        else if (humans.Count > 0 && !_greeted) _greeted = true;

        foreach (var p in humans.Where(p => !_known.Contains(p.Id) && p.Connected))
        {
            _known.Add(p.Id);
            if (allowed && s.Phase is Phase.Lobby or Phase.Pick or Phase.Practice) { _joinPending.Add(p.Name); if (double.IsNaN(_joinSince)) _joinSince = now; }
        }
        if (_joinPending.Count > 0 && allowed && (now - _joinSince >= JoinSettle || _joinPending.Count >= 3) && now - _lastWelcome >= WelcomeGap)
        {
            result.Add(new Moment(MomentKind.Welcome, [.. _joinPending.Take(3)]));
            _joinPending.Clear(); _joinSince = double.NaN; _lastWelcome = now;
        }
        else if (_joinPending.Count > 0 && !allowed) { _joinPending.Clear(); _joinSince = double.NaN; }

        // ---- a minigame is about to start
        if (s.Phase == Phase.Practice && s.Minigame is { } mg)
        {
            string key = $"{s.GameId}|{s.Round}|{mg.Id}";
            if (key != _practiceKey)
            {
                _practiceKey = key;
                if (allowed) result.Add(new Moment(MomentKind.BeforeGame, humans.Select(p => p.Name).Take(8).ToList(), mg.Id, _gameName(mg.Id)));
            }
        }

        // ---- a round result
        if (s.Phase == Phase.RoundResults && s.LastResults is { } lr)
        {
            string key = $"{s.GameId}|{lr.Round}|{lr.MinigameId}";
            if (key != _resultKey)
            {
                _resultKey = key;
                var first = lr.Placements.FirstOrDefault(p => p.Place == 1);
                if (allowed && first is not null && NameOf(first.PlayerId) is { Length: > 0 } w)
                    result.Add(new Moment(MomentKind.RoundResult, [w], lr.MinigameId, _gameName(lr.MinigameId)));
            }
        }

        // ---- gift exchange
        if (s.Phase == Phase.WhiteElephant && s.WhiteElephant is { } we)
        {
            if (we.Turn == WeTurnState.Choosing && we.CurrentPlayerId is { } cur && cur != _pickerId)
            {
                _pickerId = cur;
                if (allowed && NameOf(cur) is { Length: > 0 } pn) result.Add(new Moment(MomentKind.GiftPicker, [pn]));
            }
            else if (we.Turn != WeTurnState.Choosing && we.CurrentPlayerId is null) _pickerId = null;
            for (; _logSeen < we.Log.Count; _logSeen++)
            {
                var e = we.Log[_logSeen];
                if (e.Act == "steal" && allowed && NameOf(e.PlayerId) is { Length: > 0 } thief && e.FromPlayerId is { } from && NameOf(from) is { Length: > 0 } victim)
                    result.Add(new Moment(MomentKind.GiftSteal, [thief], null, null, victim));
            }
        }
        else if (s.Phase != Phase.WhiteElephant) _logSeen = Math.Min(_logSeen, s.WhiteElephant?.Log.Count ?? 0);

        // ---- the podium: third, second, first as the screen reveals them
        if (s.Phase == Phase.Podium)
        {
            if (double.IsNaN(_podiumAt)) { _podiumAt = now; _podiumStep = 0; }
            var ranked = s.Players.Where(p => !p.Left || p.Rank > 0).OrderBy(p => p.Rank).Where(p => p.Rank > 0).ToList();
            double t = now - _podiumAt;
            MomentKind[] kinds = [MomentKind.PodiumThird, MomentKind.PodiumSecond, MomentKind.PodiumFirst];
            double[] at = [ThirdAt, SecondAt, FirstAt];
            int[] place = [3, 2, 1];
            while (_podiumStep < 3 && t >= at[_podiumStep])
            {
                int i = _podiumStep++;
                var p = ranked.FirstOrDefault(x => x.Rank == place[i]);
                if (allowed && p is not null && ranked.Count >= place[i]) result.Add(new Moment(kinds[i], [p.Name], null, null, null, place[i]));
            }
        }
        else _podiumAt = double.NaN;

        // ---- the end of the party
        if (s.Phase == Phase.Finished && !_signedOff && _phase != Phase.Finished && _phase != Phase.Lobby)
        {
            _signedOff = true;
            if (allowed) result.Add(new Moment(MomentKind.SignOff, humans.Select(p => p.Name).Take(8).ToList()));
        }
        _phase = s.Phase;
        return result;
    }
}
