using System;
using System.Collections.Generic;
using System.Numerics;

// Plain logic of the Jingle Pop broadcast director (which shot to show). No Godot types in this folder: the unit tests compile these files too
// (tests\PartyElephant.Tests links game\src\Minigames\Pop\Logic\*.cs).
namespace PartyElephant.Game.Pop;

public enum PopShot { Intro, Overview, Hunt, Duel, ItemCam, PopCam, LastStand, Gremlin, KnockOut, Closing, Shake, Winner, Celebrate }

/// <summary>One kart as the director sees it. State follows PopFrame (0 drive, 1 drift, 2 air, 3 falling, 4 carried back, 5 knocked out, 6 gone, 7 gremlin, 8 gremlin out, 9 gremlin wound).</summary>
public readonly record struct PopDirKart(int Id, Vector3 Pos, float Heading, float Speed, int Balloons, int State, bool Invuln, bool Ghost, int Place)
{
    /// <summary>Alive in the match: has balloons and is on the field.</summary>
    public bool Living => Balloons > 0 && State is 0 or 1 or 2 or 3 or 4;
    public bool IsGremlin => State is 7 or 9;
    public Vector3 Fwd => new(MathF.Sin(Heading), 0, -MathF.Cos(Heading));
}

/// <summary>Arena facts: full radius, the radius that is open now (Zr), the centre.</summary>
public readonly record struct PopArenaInfo(float Radius, float OpenRadius, Vector3 Centre);

public enum PopIncidentKind { Pop, Steal, ItemUse, ItemHit, KnockOut, GremlinBurst, Fall, ZoneWarn, Zone, Shake }

/// <summary>Something that just happened: <paramref name="Player"/> is the main kart (the victim of a pop/knock-out, the thief of a steal, the user of an item), <paramref name="Other"/> the second one or -1.</summary>
public readonly record struct PopIncident(PopIncidentKind Kind, int Player, int Other, Vector3 Pos, float Value = 0);

/// <summary>
/// Chooses the shot of the Jingle Pop broadcast camera: opening sweep, overview of the biggest cluster, hunt (a kart chasing a victim), duel (two karts close),
/// item cam, pop cam, last stand (final 2 to 3), gremlin cam, knock-out, the closing cocoa, the Shake and the winner. It only decides what to film and when to
/// cut; the camera node does the smoothing. A shot lasts at least <see cref="MinDwell"/> seconds (urgent ones cut in after <see cref="UrgentDwell"/>) and at most
/// its own limit; a shot that ran its course rests for a while so the picture rotates instead of sticking to one kart. Deterministic: no random numbers.
/// </summary>
public sealed class PopShotDirector
{
    public const double MinDwell = 3.0, UrgentDwell = 1.5, IncidentTtl = 2.6;

    public PopShot Kind { get; private set; } = PopShot.Intro;
    public int Target { get; private set; } = -1;
    public int Target2 { get; private set; } = -1;
    public Vector3 Anchor { get; private set; }
    public double ShotAge { get; private set; }
    public int ShotNo { get; private set; }
    public bool Cut { get; private set; }
    /// <summary>0..1: how exciting the match is right now (incidents fade out over a few seconds); for the crowd and the music.</summary>
    public double Excitement { get; private set; }
    /// <summary>Number of living karts at the last update.</summary>
    public int Alive { get; private set; }
    /// <summary>False while the broadcast has just cut (less than a second ago): the director waits, except for the celebration. Set by the view before each Update.</summary>
    public bool GateOpen { get; set; } = true;
    /// <summary>Set by the view: the shot on air cannot see its subject (the centre tree is in the way and the camera found no way round it). The shot
    /// then counts as spent: once its minimum length is up, the best other shot takes over without the usual challenge hold.</summary>
    public bool ViewBlocked { get; set; }

    private readonly Dictionary<PopShot, double> _restUntil = new();
    private readonly List<(PopIncident Inc, double At, int Seq)> _incidents = new();
    private readonly HashSet<int> _shown = new();
    private double _now, _lastOverview = -100, _lastKnock = -100, _lastPop = -100;
    private int _seq;
    private double _heat, _lastUrgent = -100, _chT;
    private PopShot? _chKind; private int _chT1;
    private readonly Dictionary<int, double> _subjCool = new();
    public const double ChallengeHold = 0.8, SubjectCooldown = 4.0;

    private readonly record struct Cand(PopShot Kind, double Score, int T1, int T2, Vector3 Anchor, int Seq = -1);

    private static double MaxDwell(PopShot k) => k switch
    {
        PopShot.Hunt => 8, PopShot.Duel => 8, PopShot.Overview => 6.5, PopShot.ItemCam => 3.2, PopShot.PopCam => 3.2, PopShot.LastStand => 9, PopShot.Gremlin => 4,
        PopShot.KnockOut => 3.6, PopShot.Closing => 5, PopShot.Shake => 5.5, PopShot.Intro => 4.5, PopShot.Celebrate => PartyElephant.Game.Highlights.CamRigs.CelebrateSeconds, _ => 1e9,
    };

    private int _featId = -1;
    private double _featUntil;

    /// <summary>Test hook (the item play-test): film this kart with the item cam for the next <paramref name="seconds"/>, cutting at once.</summary>
    public void Feature(int id, double seconds) { _featId = id; _featUntil = _now + seconds; }

    /// <summary>Report something that happened (the view maps sim events to this).</summary>
    public void Incident(in PopIncident inc)
    {
        _incidents.Add((inc, _now, ++_seq));
        _heat = Math.Min(1.0, _heat + inc.Kind switch
        {
            PopIncidentKind.KnockOut => 0.5, PopIncidentKind.GremlinBurst => 0.35, PopIncidentKind.Steal => 0.3, PopIncidentKind.ItemHit => 0.28, PopIncidentKind.Pop => 0.22,
            PopIncidentKind.Fall => 0.15, PopIncidentKind.Shake or PopIncidentKind.Zone => 0.35, _ => 0.1,
        });
        if (_incidents.Count > 24) _incidents.RemoveAt(0);
    }

    private double Rest(PopShot k) => _restUntil.TryGetValue(k, out double u) && u > _now ? 0.45 : 1.0;

    /// <summary>The match was won by <paramref name="player"/>: a <see cref="PopShot.Celebrate"/> shot of the winner cuts in at once and runs its course
    /// (<see cref="PartyElephant.Game.Highlights.CamRigs.CelebrateSeconds"/>); afterwards the director films whatever is still going on.</summary>
    public void Celebrate(int player) => _celeb = (player, _now);
    private (int Id, double At)? _celeb;
    /// <summary>True while a celebration shot is wanted.</summary>
    public bool Celebrating => _celeb is { } c && _now - c.At < PartyElephant.Game.Highlights.CamRigs.CelebrateSeconds;

    /// <summary>One director step. <paramref name="started"/> turns true at GO, <paramref name="ended"/> once the match is over, <paramref name="shaking"/> while the Shake runs.</summary>
    public void Update(double dt, bool started, bool ended, IReadOnlyList<PopDirKart> karts, in PopArenaInfo arena, double secondsLeft, bool shaking)
    {
        _now += dt;
        ShotAge += dt;
        Cut = false;
        _heat = Math.Max(0, _heat - dt * 0.18);
        _incidents.RemoveAll(i => _now - i.At > 8);
        if (karts.Count == 0) return;

        int alive = 0;
        foreach (var k in karts) if (k.Living) alive++;
        Alive = alive;
        double baseExcite = (alive <= 3 ? 0.35 : alive <= 6 ? 0.18 : 0.05) + (secondsLeft < 25 ? 0.15 : 0);
        Excitement = Math.Clamp(baseExcite + _heat, 0, 1);

        if (!started) { Switch(new Cand(PopShot.Intro, 1, -1, -1, arena.Centre)); return; }
        PopDirKart? best1 = null;
        foreach (var k in karts)
            if (k.Living && (best1 is null || Better(k, best1.Value))) best1 = k;
        if (ended)
        {
            var w = best1 ?? karts[0];
            Switch(new Cand(PopShot.Winner, 1, w.Id, -1, w.Pos));
            return;
        }

        if (_featId >= 0 && _now < _featUntil)
        {
            foreach (var k in karts)
                if (k.Id == _featId)
                {
                    if (Kind != PopShot.ItemCam || Target != _featId) Switch(new Cand(PopShot.ItemCam, 9, _featId, -1, k.Pos));
                    else Anchor = k.Pos;
                    return;
                }
        }
        else _featId = -1;

        var cands = new List<Cand>();
        var living = new List<PopDirKart>();
        foreach (var k in karts) if (k.Living) living.Add(k);
        var lead = best1 ?? karts[0];

        // overview of the biggest cluster (the centre of the densest 22 m neighbourhood)
        {
            var (cid, cpos, cnt) = DensestCluster(living, 24f);
            double s = 1.0 * Rest(PopShot.Overview);
            if (Kind == PopShot.Overview && ShotAge < MaxDwell(PopShot.Overview)) s = 1.3;
            // the arena is mostly seen wide: an overview every 10 s at least (14 s before, and only in a field over 10), close-ups are for the pops and hits
            if (_now - _lastOverview > (living.Count > 10 ? 8 : 10)) s = Math.Max(s, 1.6 * Rest(PopShot.Overview));
            cands.Add(new Cand(PopShot.Overview, s, cid >= 0 ? cid : lead.Id, -1, cnt > 1 ? cpos : arena.Centre));
        }

        // hunts and duels, with a bonus for the dense fights of a big field
        Cand? duel = null, hunt = null;
        for (int i = 0; i < living.Count; i++)
        {
            var a = living[i];
            if (a.Ghost) continue;
            int near = 0;
            foreach (var o in living) if (o.Id != a.Id && Dist2D(a.Pos, o.Pos) < 22f) near++;
            double dens = Math.Min(0.6, 0.12 * near);
            for (int j = i + 1; j < living.Count; j++)
            {
                var b = living[j];
                if (b.Ghost) continue;
                float d = Dist2D(a.Pos, b.Pos);
                if (d > 16f) continue;
                double stakes = 1.0 / Math.Max(1, Math.Min(a.Balloons, b.Balloons));      // a pop that would end a kart counts more
                double front = (a.Place <= 5 || b.Place <= 5 || living.Count <= 8) ? 0.25 : 0;
                double sc = (1.15 + 0.3 * stakes + front + dens - d / 16.0 * 0.4) * Rest(PopShot.Duel);
                if (Kind == PopShot.Duel && (Target == a.Id && Target2 == b.Id || Target == b.Id && Target2 == a.Id)) sc += 0.2;
                if (duel is null || sc > duel.Value.Score) duel = new Cand(PopShot.Duel, sc, a.Id, b.Id, (a.Pos + b.Pos) / 2);
            }
            // hunter: moving fast toward a rival ahead
            if (a.Speed > 9f)
            {
                foreach (var v in living)
                {
                    if (v.Id == a.Id || v.Ghost) continue;
                    var to = v.Pos - a.Pos; to.Y = 0;
                    float d = to.Length();
                    if (d < 4f || d > 30f) continue;
                    if (Vector3.Dot(Vector3.Normalize(to), a.Fwd) < 0.85f) continue;
                    double sc = (1.05 + dens * 0.8 + (v.Balloons == 1 ? 0.25 : 0) - d / 30.0 * 0.3) * Rest(PopShot.Hunt);
                    if (Kind == PopShot.Hunt && Target == a.Id) sc += 0.2;
                    if (hunt is null || sc > hunt.Value.Score) hunt = new Cand(PopShot.Hunt, sc, a.Id, v.Id, (a.Pos + v.Pos) / 2);
                }
            }
        }
        if (duel is { } dl) cands.Add(dl);
        if (hunt is { } ht) cands.Add(ht);

        // last stand: the final two or three
        if (alive is >= 2 and <= 3)
        {
            var second = living[0].Id == lead.Id && living.Count > 1 ? living[1] : living[0];
            cands.Add(new Cand(PopShot.LastStand, 2.1 * Rest(PopShot.LastStand), lead.Id, second.Id, (lead.Pos + second.Pos) / 2));
        }

        // fresh incidents
        foreach (var (inc, at, seq) in _incidents)
        {
            double age = _now - at;
            if (age > IncidentTtl || _shown.Contains(seq)) continue;
            switch (inc.Kind)
            {
                case PopIncidentKind.KnockOut when _now - _lastKnock > 4.5:
                    cands.Add(new Cand(PopShot.KnockOut, 2.7, inc.Player, inc.Other, inc.Pos, seq)); break;
                case PopIncidentKind.GremlinBurst:
                    cands.Add(new Cand(PopShot.Gremlin, 2.2, inc.Other >= 0 ? inc.Other : inc.Player, inc.Player, inc.Pos, seq)); break;
                case PopIncidentKind.Pop or PopIncidentKind.Steal when _now - _lastPop > 3.5 && Interesting(karts, inc, living.Count):
                    cands.Add(new Cand(PopShot.PopCam, inc.Kind == PopIncidentKind.Steal ? 2.0 : 1.85, inc.Player, inc.Other, inc.Pos, seq)); break;
                case PopIncidentKind.ItemUse or PopIncidentKind.ItemHit:
                    if (Interesting(karts, inc, living.Count)) cands.Add(new Cand(PopShot.ItemCam, inc.Kind == PopIncidentKind.ItemHit ? 1.8 : 1.55, inc.Player, inc.Other, inc.Pos, seq));
                    break;
                case PopIncidentKind.ZoneWarn or PopIncidentKind.Zone:
                    cands.Add(new Cand(PopShot.Closing, 1.75, -1, -1, arena.Centre + Vector3.Normalize(new Vector3(1, 0, 0.3f)) * arena.OpenRadius, seq)); break;
                case PopIncidentKind.Shake:
                    cands.Add(new Cand(PopShot.Shake, 2.0, lead.Id, -1, arena.Centre, seq)); break;
            }
        }
        if (shaking && Kind == PopShot.Shake && ShotAge < MaxDwell(PopShot.Shake)) cands.Add(new Cand(PopShot.Shake, 2.0, lead.Id, -1, arena.Centre));

        // a gremlin close to a living kart that is not guarded (about to burst)
        foreach (var g in karts)
        {
            if (g.State != 7) continue;
            foreach (var v in living)
            {
                if (v.Ghost || v.Invuln) continue;
                float d = Dist2D(g.Pos, v.Pos);
                if (d < 14f) cands.Add(new Cand(PopShot.Gremlin, (1.5 - d / 14 * 0.3) * Rest(PopShot.Gremlin), v.Id, g.Id, (g.Pos + v.Pos) / 2));
            }
        }

        // a kart the camera just left is not the next pick straight away (rotation instead of flicker between two karts that score alike)
        for (int i = 0; i < cands.Count; i++)
        {
            var c = cands[i];
            if (c.Kind is PopShot.Duel or PopShot.Hunt or PopShot.Overview or PopShot.LastStand && c.T1 >= 0 && _subjCool.TryGetValue(c.T1, out double cu) && cu > _now && !(Kind == c.Kind && Target == c.T1))
                cands[i] = c with { Score = c.Score * 0.75 };
        }
        // the winner's celebration: first in line while it lasts
        if (_celeb is { } cb && _now - cb.At < PartyElephant.Game.Highlights.CamRigs.CelebrateSeconds)
            foreach (var k in karts) if (k.Id == cb.Id) cands.Add(new Cand(PopShot.Celebrate, 3.0, k.Id, -1, k.Pos));

        Cand best = cands[0];
        foreach (var c in cands) if (c.Score > best.Score) best = c;
        if (ViewBlocked)
        {
            // the shot on air cannot see its subject: the best shot of something else
            Cand? other = null;
            foreach (var c in cands)
                if ((c.Kind != Kind || c.T1 != Target && c.T1 != Target2) && (other is null || c.Score > other.Value.Score)) other = c;
            if (other is { } ob) best = ob;
        }

        // ---- stay or cut
        if (Kind is PopShot.Intro or PopShot.Winner) { Switch(best); return; }
        Cand? current = null;
        foreach (var c in cands)
            if (c.Kind == Kind && (Kind is PopShot.Overview or PopShot.Closing or PopShot.Shake or PopShot.KnockOut or PopShot.PopCam or PopShot.ItemCam || c.T1 == Target || (Kind == PopShot.Duel && c.T1 == Target2))) { current = c; break; }
        if (current is { } cur)
        {
            if (Kind is PopShot.Duel or PopShot.Hunt or PopShot.LastStand or PopShot.Gremlin)
            {
                // the same pair in the other order is not a re-target (it would flip the camera to the other side of the duel)
                bool samePair = cur.T1 == Target && cur.T2 == Target2 || Kind == PopShot.Duel && cur.T1 == Target2 && cur.T2 == Target;
                if (!samePair) { Target = cur.T1; Target2 = cur.T2; }
            }
            Anchor = cur.Anchor;
        }
        bool expired = ShotAge >= MaxDwell(Kind);
        if (expired) _restUntil[Kind] = _now + 10;
        double curScore = current is { } c2 ? c2.Score * (expired ? 0.3 : ViewBlocked ? 0.5 : 1.15) : 0;
        // urgent shots (knock-out, gremlin, shake, closing) may cut in after 1.5 s, at most one per MinDwell; everything else waits out the 3 s and must keep winning for 0.8 s
        bool celebrate = best.Kind == PopShot.Celebrate && Kind != PopShot.Celebrate;      // the winner's celebration takes the picture at once, once
        bool urgent = celebrate || best.Kind is PopShot.KnockOut or PopShot.Gremlin or PopShot.Shake or PopShot.Closing && Kind != best.Kind && ShotAge > UrgentDwell && _now - _lastUrgent > MinDwell;
        if (ShotAge < MinDwell && !urgent) { _chKind = null; return; }
        if (!GateOpen && !celebrate) return;      // one cut per second for the whole broadcast: only the winner's celebration may cut inside the gate
        if (best.Score > curScore)
        {
            if (!urgent && !expired && !ViewBlocked && current is not null)
            {
                if (_chKind == best.Kind && _chT1 == best.T1) _chT += dt; else { _chKind = best.Kind; _chT1 = best.T1; _chT = 0; }
                if (_chT < ChallengeHold) return;
            }
            if (urgent) _lastUrgent = _now;
            _chKind = null;
            Switch(best);
        }
        else _chKind = null;
    }

    private static bool Better(PopDirKart a, PopDirKart b) => a.Place < b.Place || (a.Place == b.Place && a.Balloons > b.Balloons);

    /// <summary>In a big field only events involving the front or a last balloon get a dedicated shot.</summary>
    private static bool Interesting(IReadOnlyList<PopDirKart> karts, in PopIncident inc, int living)
    {
        if (living <= 10) return true;
        foreach (var k in karts)
            if ((k.Id == inc.Player || k.Id == inc.Other) && (k.Place <= 8 || k.Balloons <= 1)) return true;
        return false;
    }

    private static float Dist2D(Vector3 a, Vector3 b) { float dx = a.X - b.X, dz = a.Z - b.Z; return MathF.Sqrt(dx * dx + dz * dz); }

    /// <summary>The kart with the most living neighbours within <paramref name="radius"/>, the mean position of that group and its size.</summary>
    public static (int Id, Vector3 Centre, int Count) DensestCluster(IReadOnlyList<PopDirKart> living, float radius)
    {
        int bestN = 0, bestId = -1; Vector3 bestC = default;
        for (int i = 0; i < living.Count; i++)
        {
            int n = 0; var c = Vector3.Zero;
            for (int j = 0; j < living.Count; j++)
                if (Dist2D(living[i].Pos, living[j].Pos) <= radius) { n++; c += living[j].Pos; }
            if (n > bestN || (n == bestN && bestId >= 0 && living[i].Id < bestId)) { bestN = n; bestId = living[i].Id; bestC = c / Math.Max(1, n); }
        }
        return (bestId, bestC, bestN);
    }

    private void Switch(Cand c)
    {
        if (c.Seq >= 0) _shown.Add(c.Seq);
        bool sameSubject = c.Kind == Kind && ShotNo > 0 && (c.Kind is PopShot.Overview or PopShot.Winner or PopShot.Intro or PopShot.Closing or PopShot.Shake || c.T1 == Target);
        Anchor = c.Anchor;
        if (!sameSubject && Target >= 0) _subjCool[Target] = _now + SubjectCooldown;
        if (sameSubject) { Target = c.T1; Target2 = c.T2; return; }
        Kind = c.Kind; Target = c.T1; Target2 = c.T2;
        ShotNo++; ShotAge = 0; Cut = true;
        if (c.Kind == PopShot.KnockOut) _lastKnock = _now;
        if (c.Kind == PopShot.PopCam) _lastPop = _now;
        if (c.Kind == PopShot.Overview) _lastOverview = _now;
    }
}
