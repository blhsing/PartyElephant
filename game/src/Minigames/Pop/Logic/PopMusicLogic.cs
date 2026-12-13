using System;
using System.Collections.Generic;

namespace PartyElephant.Game.Pop;

public enum PopMusic { Lobby, Battle, Final }

/// <summary>
/// Which music Jingle Pop plays and which sting an event gets. States only go forward (Lobby, Battle, Final): Final starts when the field is down to the last
/// few karts, or the last quarter of the clock, or the last closing stage is on, and has to hold for <see cref="HoldSeconds"/> so a blip never flaps it; it
/// never goes back within a match. Stings are rate limited (one per 2.5 s), a pop sting only follows a quiet spell, none plays during a replay (the win sting
/// excepted).
/// </summary>
public sealed class PopMusicLogic
{
    public const double HoldSeconds = 1.0, StingGap = 2.5, QuietSpell = 8.0;
    public PopMusic State { get; private set; } = PopMusic.Lobby;
    private double _finalSince = -1, _lastSting = -100, _lastPop = -100;

    public static string TrackId(PopMusic m) => m switch { PopMusic.Lobby => "pop_lobby", PopMusic.Battle => "pop", _ => "pop_final" };
    public string Track => TrackId(State);

    /// <summary>The alive count at or below which the field is "down to the last few".</summary>
    public static int FinalAlive(int players) => players >= 12 ? 2 : 3;

    /// <summary>Does the match want the final music right now (without hysteresis)?</summary>
    public static bool WantsFinal(int players, int alive, double secondsLeft, double timeLimit, bool lastZoneOn)
    {
        if (lastZoneOn) return true;
        if (timeLimit > 0 && secondsLeft <= timeLimit * 0.25) return true;
        return players >= 4 && alive <= FinalAlive(players);
    }

    /// <summary>Steps the state; returns true when it changed (switch the music then).</summary>
    public bool Update(double now, bool playing, bool ended, int players, int alive, double secondsLeft, double timeLimit, bool lastZoneOn)
    {
        var before = State;
        if (!playing && !ended) { if (State == PopMusic.Lobby) return false; }
        if (State == PopMusic.Lobby && playing) State = PopMusic.Battle;
        if (State == PopMusic.Battle && !ended)
        {
            if (WantsFinal(players, alive, secondsLeft, timeLimit, lastZoneOn))
            {
                if (_finalSince < 0) _finalSince = now;
                if (now - _finalSince >= HoldSeconds) State = PopMusic.Final;
            }
            else _finalSince = -1;
        }
        return State != before;
    }

    /// <summary>The sting for a sim event ("pop", "steal", "elim", "win"), or null. Call once per event.</summary>
    public string? StingFor(string kind, double now, bool replayRunning)
    {
        string? id = kind switch { "pop" => "pop_sting_pop", "steal" => "pop_sting_steal", "elim" => "pop_sting_out", "win" => "pop_sting_win", _ => null };
        if (id is null) return null;
        bool pop = kind == "pop";
        double lastPop = _lastPop;
        if (pop || kind == "steal") _lastPop = now;
        if (kind == "win") { _lastSting = now; return id; }
        if (replayRunning) return null;
        if (now - _lastSting < StingGap) return null;
        if (pop && now - lastPop < QuietSpell) return null;
        _lastSting = now;
        return id;
    }
}

/// <summary>Jingle Rally's music cues: a sting when the leader starts a new lap, the final-lap sting plus the switch to the final loop on the last lap, the win sting at the flag.</summary>
public sealed class RallyMusicLogic
{
    public bool FinalLap { get; private set; }
    private int _lapSeen;
    private bool _won;

    public const string LapSting = "rally_sting_lap", FinalLapSting = "rally_sting_final_lap", WinSting = "rally_sting_win";

    /// <summary>The leader is on lap <paramref name="lap"/> (1-based) of <paramref name="laps"/>. Returns the sting for a NEW lap (not for lap 1), and sets <see cref="FinalLap"/> on the last one.</summary>
    public string? OnLeaderLap(int lap, int laps)
    {
        if (lap <= _lapSeen || lap < 1) return null;
        _lapSeen = lap;
        if (lap <= 1) return null;
        if (lap >= laps) { FinalLap = true; return FinalLapSting; }
        return LapSting;
    }

    /// <summary>A kart finished in <paramref name="place"/>; the first one gets the win sting.</summary>
    public string? OnFinish(int place)
    {
        if (place != 1 || _won) return null;
        _won = true;
        return WinSting;
    }
}
