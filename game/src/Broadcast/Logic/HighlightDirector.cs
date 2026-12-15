using System;
using System.Collections.Generic;
using System.Numerics;

namespace PartyElephant.Game.Highlights;

/// <summary>A highlight shot on the main picture. <paramref name="Blend"/>: the camera flies on from the shot before instead of cutting
/// (same subject), so there is no jump.</summary>
public sealed record HlShot(int No, CamRig Rig, HlEvent Cause, int Priority, int Subject, int Other, Vector3 Anchor, Vector3 Fwd0, int Side,
    double Start, double End, Rail? Rail, bool Blend);

/// <summary>A second action in the inset (picture-in-picture) while the main picture shows something else.</summary>
public sealed record HlPip(CamRig Rig, HlEvent Cause, int Subject, int Other, Vector3 Anchor, Vector3 Fwd0, int Side, double Start, double End, Rail? Rail);

/// <summary>
/// The event-driven part of the broadcast director. Games push <see cref="HlEvent"/>s; every step it decides whether one of them is worth
/// the main picture (a highlight shot over the normal shot director's pick), the inset, or nothing:
/// <list type="bullet">
/// <item>every kind has a priority (raised for the front of the field and big numbers, see <see cref="HlTable.Priority"/>); below
/// <see cref="MinPriority"/> it is not filmed at all;</item>
/// <item>a kind has a cooldown per kart (the same kart is not filmed for the same thing twice in a few seconds);</item>
/// <item>a shot on air is kept for at least <see cref="MinShot"/> seconds, and only an event that outranks it by <see cref="PreemptMargin"/>
/// cuts it short (a priority of 95 or more may do so after <see cref="UrgentMinShot"/>);</item>
/// <item>an event that is not enough to cut but is worth showing goes to the inset for <see cref="PipSeconds"/> (about a different kart);</item>
/// <item>a kind rotates through its cameras, a rail is never used twice in a row, and the camera side follows the side of the shot before
/// (<see cref="LastCamSide"/>, set by the caller from the camera it had) so a cut does not jump across the action;</item>
/// <item>a shot on the same kart as the one before is a <see cref="HlShot.Blend"/> (the camera flies on), not a cut.</item>
/// </list>
/// Deterministic: no clock of its own except the sum of the <c>dt</c>s given to <see cref="Update"/>.
/// </summary>
public sealed class HighlightDirector
{
    public const double MinShot = 1.5, UrgentMinShot = 0.8, CandidateLife = 2.0, PipSeconds = 3.6;
    public const int MinPriority = 36, PreemptMargin = 12, PipMinPriority = 46;

    private readonly List<(HlEvent E, int P, double At)> _cands = new();
    private readonly Dictionary<(HlKind, int), double> _lastKindActor = new();
    private readonly Dictionary<HlKind, int> _rot = new();
    private int _lastRail = -1;
    private HlShot? _prev;
    private readonly List<double> _starts = new();

    public double Now { get; private set; }
    public RailSet? Rails { get; set; }
    public HlShot? Current { get; private set; }
    public HlPip? Pip { get; private set; }
    public int ShotNo { get; private set; }
    /// <summary>True in the step that started a shot with a hard cut (false for a blend or while nothing changed).</summary>
    public bool Cut { get; private set; }
    /// <summary>+1 / -1: the side of the action the last camera was on (right or left of the travel direction); new shots keep it.</summary>
    public int LastCamSide { get; set; } = 1;
    public int Dropped { get; private set; }
    /// <summary>Highlights are only shown while this is true (not on the grid, not after the end, not in split screen).</summary>
    public bool Enabled { get; set; } = true;
    /// <summary>The main picture is busy with something the director must not cut (a replay): pushes are remembered but no shot starts.</summary>
    public bool Hold { get; set; }
    /// <summary>Minimum seconds a shot stays on air before a higher-priority event may take over (an urgent one, priority 95 or more, uses the second value). Games with a slower broadcast pace raise them.</summary>
    public double MinShotSeconds { get; set; } = MinShot;
    public double UrgentMinShotSeconds { get; set; } = UrgentMinShot;
    /// <summary>Seconds after a highlight shot ends before the next one below priority 80 may start: the director's own (wide) shots get the picture in
    /// between, so a busy stretch is not one close shot after another. 0: back to back.</summary>
    public double RestSeconds { get; set; }
    /// <summary>Scales every kind's shot length (a game whose highlights come thick and fast shortens them, so its own wide shots keep the picture).</summary>
    public double ShotScale { get; set; } = 1.0;
    /// <summary>The busy bar (<see cref="Push"/>): the least priority with no shot in the last 15 s, what each shot there adds, and its ceiling (priority 80 or
    /// more always passes). A game whose events come thick and fast raises them, so its own wide shots keep most of the picture.</summary>
    public int BarBase { get; set; } = MinPriority;
    public int BarPerShot { get; set; } = 7;
    public int BarMax { get; set; } = 68;

    /// <summary>Ids of the karts the picture is about (for the standings tower highlight).</summary>
    public IEnumerable<int> Involved()
    {
        if (Current is { } c) { yield return c.Subject; if (c.Other >= 0) yield return c.Other; }
        if (Pip is { } p) { yield return p.Subject; if (p.Other >= 0) yield return p.Other; }
    }

    public bool Push(in HlEvent e, IReadOnlyDictionary<int, HlKart> field)
    {
        if (!Enabled) return false;
        if (!field.TryGetValue(e.Actor, out var a) || a.State == 6) return false;
        int p = HlTable.Priority(e);
        // a busy stretch raises the bar so the picture is not all highlights: each shot of the last 15 s adds 7, the very big ones always get through
        _starts.RemoveAll(x => Now - x > 15);
        int bar = Math.Min(BarBase + BarPerShot * _starts.Count, BarMax);
        if (p < bar && p < 80) { Dropped++; return false; }
        var prof = HlTable.Of(e.Kind);
        if (_lastKindActor.TryGetValue((e.Kind, e.Actor), out double last) && Now - last < prof.Cooldown) { Dropped++; return false; }
        _lastKindActor[(e.Kind, e.Actor)] = Now;
        _cands.Add((e, p, Now));
        return true;
    }

    public void Clear() { _cands.Clear(); Current = null; Pip = null; }

    public void Update(double dt, IReadOnlyDictionary<int, HlKart> field)
    {
        Now += dt;
        Cut = false;
        if (!Enabled) { Current = null; Pip = null; _cands.Clear(); return; }
        if (Current is { } c && (Now >= c.End || !field.TryGetValue(c.Subject, out var sk) || sk.State == 6)) { _prev = c; Current = null; }
        if (Pip is { } pp && (Now >= pp.End || !field.ContainsKey(pp.Subject))) Pip = null;
        _cands.RemoveAll(x => Now - x.At > CandidateLife || !field.ContainsKey(x.E.Actor));
        if (_cands.Count == 0 || Hold) return;

        int bi = 0;
        for (int i = 1; i < _cands.Count; i++)
            if (_cands[i].P > _cands[bi].P || (_cands[i].P == _cands[bi].P && _cands[i].At > _cands[bi].At)) bi = i;
        var best = _cands[bi];

        if (Current is null)
        {
            if (best.P < 80 && _prev is { } pv && Now - pv.End < RestSeconds) return;
            if (Start(best.E, best.P, field)) _cands.RemoveAt(bi);
            return;
        }
        double age = Now - Current.Start;
        if (best.P >= Current.Priority + PreemptMargin)
        {
            // it outranks the shot on air: it gets the main picture, but only once that shot has had its minimum length (no jarring double cut)
            if (age >= (best.P >= 95 ? UrgentMinShotSeconds : MinShotSeconds) && Start(best.E, best.P, field)) _cands.RemoveAt(bi);
            return;
        }
        if (best.P >= PipMinPriority && Pip is null && best.E.Actor != Current.Subject && best.E.Actor != Current.Other
            && best.E.Kind is not (HlKind.Finish or HlKind.PhotoFinish) && StartPip(best.E, field)) _cands.RemoveAt(bi);
    }

    private (CamRig Rig, Rail? Rail)? ChooseRig(in HlEvent e, HlKart a, IReadOnlyDictionary<int, HlKart> field)
    {
        var prof = HlTable.Of(e.Kind);
        bool hasOther = e.Other >= 0 && field.ContainsKey(e.Other) && e.Other != e.Actor;
        _rot.TryGetValue(e.Kind, out int start);
        for (int i = 0; i < prof.Rigs.Length; i++)
        {
            var rig = prof.Rigs[(start + i) % prof.Rigs.Length];
            Rail? rail = null;
            if (rig == CamRig.Battle && !hasOther) continue;
            if (rig == CamRig.Heli && PackMate(e, a, field) < 0) continue;        // the helicopter films a chase, never one kart alone
            if (rig == CamRig.Rail)
            {
                rail = Rails?.Pick(a.Pos, a.Fwd, avoid: _lastRail);
                if (rail is null) continue;
            }
            _rot[e.Kind] = (start + i + 1) % prof.Rigs.Length;
            return (rig, rail);
        }
        // nothing fits (no rail near, no second kart): the plain chase camera always works
        return (CamRig.Chase, null);
    }

    /// <summary>Metres within which another kart makes a chase worth the helicopter (about 2.5 s at a slow 16 m/s).</summary>
    public const float HeliPackRange = 40f;

    /// <summary>The kart the helicopter frames with the actor: the event's other kart if it is close, else the nearest kart still racing
    /// within <see cref="HeliPackRange"/>; -1 = the actor drives alone.</summary>
    public static int PackMate(in HlEvent e, HlKart a, IReadOnlyDictionary<int, HlKart> field)
    {
        if (e.Other >= 0 && e.Other != e.Actor && field.TryGetValue(e.Other, out var eo) && (eo.Pos - a.Pos).Length() <= HeliPackRange) return e.Other;
        int best = -1; float bd = HeliPackRange;
        foreach (var (id, k) in field)
        {
            if (id == e.Actor || k.State >= 3) continue;
            float d = (k.Pos - a.Pos).Length();
            if (d <= bd) { bd = d; best = id; }
        }
        return best;
    }

    private bool Start(in HlEvent e, int priority, IReadOnlyDictionary<int, HlKart> field)
    {
        if (!field.TryGetValue(e.Actor, out var a)) return false;
        var (rig, rail) = ChooseRig(e, a, field)!.Value;
        var prof = HlTable.Of(e.Kind);
        int other = e.Other >= 0 && field.ContainsKey(e.Other) && e.Other != e.Actor ? e.Other : -1;
        if (rig == CamRig.Heli) other = PackMate(e, a, field);
        bool chaseLike = rig is CamRig.Chase or CamRig.Battle or CamRig.ItemLaunch or CamRig.Onboard or CamRig.Orbit;
        bool blend = chaseLike && _prev is { } pv && Now - pv.End < 0.6 && pv.Subject == e.Actor
                     && pv.Rig is CamRig.Chase or CamRig.Battle or CamRig.ItemLaunch or CamRig.Onboard or CamRig.Orbit && Current is null;
        if (rail is { } r) _lastRail = r.Index;
        _starts.Add(Now);
        ShotNo++;
        Current = new HlShot(ShotNo, rig, e, priority, e.Actor, other, e.Pos, a.Fwd, LastCamSide >= 0 ? 1 : -1, Now, Now + prof.ShotSeconds * ShotScale, rail, blend);
        Cut = !blend;
        return true;
    }

    private bool StartPip(in HlEvent e, IReadOnlyDictionary<int, HlKart> field)
    {
        if (!field.TryGetValue(e.Actor, out var a)) return false;
        var (rig, rail) = ChooseRig(e, a, field)!.Value;
        int other = e.Other >= 0 && field.ContainsKey(e.Other) && e.Other != e.Actor ? e.Other : -1;
        if (rig == CamRig.Finish) rig = CamRig.Chase;
        if (rig == CamRig.Heli) other = PackMate(e, a, field);
        Pip = new HlPip(rig, e, e.Actor, other, e.Pos, a.Fwd, -LastCamSide, Now, Now + PipSeconds, rail);
        return true;
    }
}
