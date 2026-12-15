using System;
using System.Collections.Generic;
using System.Numerics;

// Plain logic of the Jingle Rally broadcast director (which shot to show). No Godot types in this folder: the unit tests
// compile these files too (tests\PartyElephant.Tests links game\src\Minigames\Rally\Logic\*.cs).
namespace PartyElephant.Game.Rally;

public enum ShotKind { Grid, Leader, Battle, Overview, Crash, FinishLine, Winner, Celebrate }

/// <summary>One kart as the director sees it. <paramref name="Progress"/> is the distance driven in metres (laps included).
/// <paramref name="State"/> is the frame state (0 racing, 1 drifting, 2 airborne, 3 falling, 4 carried, 5 finished, 6 gone).</summary>
public readonly record struct DirKart(int Id, Vector3 Pos, float Heading, float Speed, int Place, int State, float Progress, bool Finished);

/// <summary>Facts about the track the director needs.</summary>
public readonly record struct DirTrack(float Length, int Laps, Vector3 FinishPos);

/// <summary>Which karts carry a name tag on the broadcast, live and in a replay: every kart still in the race within <see cref="Range"/> of
/// the lens, and a replay's own karts (the event's actor and other kart) wherever they are. Before, a replay tagged only those two, so a third
/// kart in the shot, or the one ahead in a tunnel, drove without a name.</summary>
public static class RallyTagRule
{
    public const float Range = 78f;
    /// <summary>The tag's anchor over the kart's floor point (the cars are 0.7 to 1.2 m tall); the overlay lifts it a few pixels more.</summary>
    public const float Anchor = 1.3f;

    public static bool Shows(int state, float camDist, bool eventKart = false, float range = Range) => state != 6 && (eventKart || camDist < range);
}

/// <summary>
/// Chooses the shot of the broadcast camera (docs/KART_BROADCAST_PLAN 2.2: start-grid sweep, leader cam, battle cam on the
/// closest fight, helicopter view, crash cam, finish-line camera). It only decides what to film and when to cut; the camera
/// node does the smoothing. Every shot lasts at least <see cref="MinDwell"/> seconds and at most its own limit; a shot that
/// ran its course is out of favour for a while, so the picture rotates instead of sticking to the leader.
/// </summary>
public sealed class RallyShotDirector
{
    public const double MinDwell = 3.5;

    public ShotKind Kind { get; private set; } = ShotKind.Grid;
    public int Target { get; private set; } = -1;
    public int Target2 { get; private set; } = -1;
    /// <summary>World point of a static shot (crash place, finish line) or the middle of a fight.</summary>
    public Vector3 Anchor { get; private set; }
    public double ShotAge { get; private set; }
    /// <summary>Number of the current shot (rises on every cut).</summary>
    public int ShotNo { get; private set; }
    /// <summary>True during the update that changed the shot.</summary>
    public bool Cut { get; private set; }

    private readonly Dictionary<ShotKind, double> _restUntil = new();
    private double _now, _lastOverview = -100, _incidentShownAt = -100, _goAt = -1;
    private (int Player, Vector3 Pos, double At)? _incident;

    private readonly record struct Cand(ShotKind Kind, double Score, int T1, int T2, Vector3 Anchor);

    private static double MaxDwell(ShotKind k) => k switch
    {
        ShotKind.Leader => 9, ShotKind.Battle => 9, ShotKind.Overview => 8, ShotKind.Crash => 3.2, ShotKind.FinishLine => 6,
        ShotKind.Celebrate => PartyElephant.Game.Highlights.CamRigs.CelebrateSeconds, _ => 1e9,
    };

    /// <summary>A crash or a fall at <paramref name="pos"/> (world) of <paramref name="player"/>; shown if it is worth it.</summary>
    public void Incident(int player, Vector3 pos) => _incident = (player, pos, _now);

    /// <summary>The race was won by <paramref name="player"/>: a <see cref="ShotKind.Celebrate"/> shot of the winner cuts in at once and runs its course
    /// (<see cref="PartyElephant.Game.Highlights.CamRigs.CelebrateSeconds"/>); afterwards the director films the rest of the race again.</summary>
    public void Celebrate(int player) => _celeb = (player, _now);
    private (int Id, double At)? _celeb;
    /// <summary>True while a celebration shot is wanted (it may still be waiting for its kart).</summary>
    public bool Celebrating => _celeb is { } c && _now - c.At < PartyElephant.Game.Highlights.CamRigs.CelebrateSeconds;

    private double Rest(ShotKind k) => _restUntil.TryGetValue(k, out double u) && u > _now ? 0.45 : 1.0;

    /// <summary>One director step. <paramref name="raceTime"/> is the sim's clock (0 on the grid), <paramref name="started"/> turns
    /// true at GO, <paramref name="ended"/> once the race is over.</summary>
    public void Update(double dt, double raceTime, bool started, bool ended, IReadOnlyList<DirKart> karts, in DirTrack track, int winner = -1)
    {
        _now += dt;
        ShotAge += dt;
        Cut = false;
        if (karts.Count == 0) return;
        if (!started) { Switch(new Cand(ShotKind.Grid, 1, -1, -1, track.FinishPos)); return; }
        if (_goAt < 0) _goAt = _now;

        DirKart? leader = null;
        foreach (var k in karts) if (k.State != 6 && (leader is null || k.Place < leader.Value.Place)) leader = k;
        if (leader is null) return;
        var lead = leader.Value;
        if (ended)
        {
            var wk = lead;
            foreach (var k in karts) if (k.Id == winner && k.State != 6) wk = k;
            Switch(new Cand(ShotKind.Winner, 1, wk.Id, -1, wk.Pos));
            return;
        }

        // ---- candidates
        var cands = new List<Cand> { new(ShotKind.Leader, 1.0 * Rest(ShotKind.Leader), lead.Id, -1, lead.Pos) };
        // the helicopter films a chase: a pack of at least two karts still racing close together (never a lone kart, never the finishers on
        // their victory lap). Target = the pack's front kart, Target2 = its last kart; the camera frames them all from a high oblique angle.
        // A crowd on the grid reads best from above; later a look from the helicopter now and then, while there is a pack to show.
        if (Pack(karts) is { } pack)
        {
            if (karts.Count > 10 && raceTime < 12) cands.Add(new(ShotKind.Overview, 1.7, pack.Front, pack.Rear, pack.Centre));
            else if (Kind == ShotKind.Overview && ShotAge < MaxDwell(ShotKind.Overview)) cands.Add(new(ShotKind.Overview, 1.15, pack.Front, pack.Rear, pack.Centre));
            // the pack from the helicopter every 12 s (20 s before, and only in a field over 6): the broadcast is mostly wide
            else if (karts.Count > 3 && _now - _lastOverview > 12 && _now - _goAt > 6) cands.Add(new(ShotKind.Overview, 1.15 * Rest(ShotKind.Overview), pack.Front, pack.Rear, pack.Centre));
        }

        // the closest fight among neighbours in the standings (the front of the field counts more)
        var byPlace = new List<DirKart>(karts);
        byPlace.Sort((a, b) => a.Place.CompareTo(b.Place));
        Cand? fight = null;
        for (int i = 0; i + 1 < byPlace.Count && i < 12; i++)
        {
            var a = byPlace[i]; var b = byPlace[i + 1];
            if (a.State > 2 || b.State > 2 || a.Finished || b.Finished || a.Speed < 7 || b.Speed < 7) continue;
            float gap = Math.Abs(a.Progress - b.Progress);
            if (gap > 16) continue;
            double score = (1.5 - gap / 16.0 * 0.75) * (1.25 - 0.06 * i) * Rest(ShotKind.Battle);
            if (fight is null || score > fight.Value.Score) fight = new Cand(ShotKind.Battle, score, a.Id, b.Id, (a.Pos + b.Pos) / 2);
        }
        if (fight is { } f) cands.Add(f);

        // a crash or a fall near the front (any in a small field), only just after it happened
        if (_incident is { } inc && _now - inc.At < 2.5 && _now - _incidentShownAt > 6)
        {
            foreach (var k in karts)
                if (k.Id == inc.Player && (karts.Count <= 8 || k.Place <= 8)) cands.Add(new(ShotKind.Crash, 2.0, inc.Player, -1, inc.Pos));
        }

        // a kart about to cross the line (on the last lap), or the run-in of the rest after the first finisher
        double nearest = double.MaxValue;
        int nearestId = -1;
        foreach (var k in karts)
        {
            if (k.Finished || k.State >= 5) continue;
            double remaining = track.Length * track.Laps - k.Progress;
            if (remaining < nearest) { nearest = remaining; nearestId = k.Id; }
        }
        if (nearestId >= 0 && nearest is < 130 and > -5) cands.Add(new(ShotKind.FinishLine, 2.3 * Rest(ShotKind.FinishLine), nearestId, -1, track.FinishPos));

        // the winner's celebration (in front of the kart, then round it as it drives through): first in line while it lasts, then the race goes on
        if (_celeb is { } cb && _now - cb.At < PartyElephant.Game.Highlights.CamRigs.CelebrateSeconds)
            foreach (var k in karts) if (k.Id == cb.Id && k.State != 6) cands.Add(new(ShotKind.Celebrate, 3.0, k.Id, -1, k.Pos));

        Cand best = cands[0];
        foreach (var c in cands) if (c.Score > best.Score) best = c;

        // ---- stay or cut
        if (Kind == ShotKind.Grid || Kind == ShotKind.Winner) { Switch(best); return; }
        Cand? current = null;
        foreach (var c in cands)
            if (c.Kind == Kind && (Kind is ShotKind.Overview or ShotKind.FinishLine or ShotKind.Crash || c.T1 == Target)) current = c;
        if (current is { } cur)
        {
            // follow the shot's own targets (the fight's pair can swap, the camera keeps filming them)
            if (Kind is ShotKind.Battle or ShotKind.Leader) { Target = cur.T1; Target2 = cur.T2; }
            Anchor = cur.Anchor;
        }
        bool expired = ShotAge >= MaxDwell(Kind);
        if (expired) _restUntil[Kind] = _now + 9;
        double curScore = current is { } c2 ? c2.Score * (expired ? 0.3 : 1.15) : 0;     // a bit of loyalty to the shot on air
        if (Kind == ShotKind.Overview && current is null) curScore = 0;
        bool urgent = Kind != best.Kind && (best.Kind is ShotKind.FinishLine or ShotKind.Crash && ShotAge > 1.5 || best.Kind == ShotKind.Celebrate
            || Kind == ShotKind.Overview && current is null);      // the pack broke up: the helicopter never stays on a lone kart
        if (ShotAge < MinDwell && !urgent) return;
        if (best.Score > curScore) Switch(best);
    }

    /// <summary>Largest gap (m of progress) between two karts of one pack: about 2.5 s at a slow 16 m/s.</summary>
    public const float PackGap = 40f;

    /// <summary>The front-most pack: karts still racing (not finished, not falling or carried) whose neighbours in progress are at most
    /// <see cref="PackGap"/> apart, at least two of them (at most 8, the front of a longer queue). Null when every kart drives alone.</summary>
    public static (int Front, int Rear, int Count, Vector3 Centre)? Pack(IReadOnlyList<DirKart> karts)
    {
        var racing = new List<DirKart>();
        foreach (var k in karts) if (!k.Finished && k.State <= 2) racing.Add(k);
        racing.Sort((a, b) => b.Progress.CompareTo(a.Progress));
        for (int i = 0; i + 1 < racing.Count; i++)
        {
            int j = i;
            while (j + 1 < racing.Count && j - i < 7 && racing[j].Progress - racing[j + 1].Progress <= PackGap) j++;
            if (j == i) continue;
            var c = Vector3.Zero;
            for (int q = i; q <= j; q++) c += racing[q].Pos;
            return (racing[i].Id, racing[j].Id, j - i + 1, c / (j - i + 1));
        }
        return null;
    }

    private void Switch(Cand c)
    {
        bool sameSubject = c.Kind == Kind && ShotNo > 0 && (c.Kind is ShotKind.Overview or ShotKind.FinishLine or ShotKind.Winner or ShotKind.Grid or ShotKind.Crash || c.T1 == Target);
        Anchor = c.Anchor;
        if (sameSubject) { Target = c.T1; Target2 = c.T2; return; }
        Kind = c.Kind; Target = c.T1; Target2 = c.T2;
        ShotNo++; ShotAge = 0; Cut = true;
        if (c.Kind == ShotKind.Crash) _incidentShownAt = _now;
        if (c.Kind == ShotKind.Overview) _lastOverview = _now;
    }
}
