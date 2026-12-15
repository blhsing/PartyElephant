using System;
using System.Collections.Generic;
using System.Numerics;

// Plain logic of the TV broadcast highlight layer (docs/KART_BROADCAST_PLAN.md 4.5, docs/BROADCAST_HIGHLIGHTS.md). No Godot types:
// the unit tests compile these files too (tests\PartyElephant.Tests links game\src\Broadcast\Logic\*.cs). Shared by Jingle Rally and
// (later) Jingle Pop: a game only has to turn its sim events into <see cref="HlEvent"/>s and its kart frames into <see cref="HlKartState"/>s.
namespace PartyElephant.Game.Highlights;

/// <summary>What happened. The list is the vocabulary of the highlight layer; a game maps its own event kinds onto it.</summary>
public enum HlKind
{
    Overtake, LeadChange, Crash, BigHit, Jump, Shortcut, ItemPickup, ItemUse, ItemHit, Fall, Respawn, BoostChain, LastLapLead,
    Finish, PhotoFinish, BalloonPop, Elimination, Steal,
}

/// <summary>The camera types of the broadcast. Chase: behind the kart; Battle: side by side of two karts; Orbit: circling; Heli: high;
/// Rail: fixed trackside camera that pans; Onboard: hood camera; Crane: rising arc; LongLens: far and zoomed (hang time);
/// LowTight: low and close in front of an impact; ItemLaunch: shoulder camera of the kart that uses an item; Finish: the line;
/// Celebrate: the winner's moment (in front of the kart at the driver's eye height, then an eased swing round one side while it drives through).</summary>
public enum CamRig { Chase, Battle, Orbit, Heli, Rail, Onboard, Crane, LongLens, LowTight, ItemLaunch, Finish, Celebrate }

/// <summary>One thing worth a camera. <paramref name="Time"/> is sim seconds (the clock of the replay buffer), <paramref name="Place"/> the
/// place of <paramref name="Actor"/> at that moment (1 = leader; 0 = unknown), <paramref name="Value"/> a size (impact m/s, air seconds,
/// the place taken...). <paramref name="Other"/> is the second kart (the one passed, hit, robbed), -1 for none.</summary>
public readonly record struct HlEvent(HlKind Kind, double Time, int Actor, int Other, Vector3 Pos, float Value = 0, int Place = 0);

/// <summary>A kart as the highlight layer's cameras see it. <paramref name="State"/> follows the Rally frame (0 racing, 1 drifting, 2 airborne,
/// 3 falling, 4 carried, 5 finished, 6 gone); a game with other states only needs 6 to mean "not on screen".</summary>
public readonly record struct HlKart(int Id, Vector3 Pos, float Heading, float Speed, int State, int Place)
{
    public Vector3 Fwd => new(MathF.Sin(Heading), 0, -MathF.Cos(Heading));
}

/// <summary>
/// How much each kind matters: base priority 0..100, per-actor cooldown, how long its shot lasts, which cameras suit it (first is preferred,
/// the director rotates so the same kind is not filmed the same way twice in a row), whether it earns an instant replay (and how long
/// before and after the peak), and which review line the colour host gives afterwards.
/// </summary>
public sealed record HlProfile(HlKind Kind, int Priority, double Cooldown, double ShotSeconds, CamRig[] Rigs, int ReplayMin, double LeadIn, double Tail, string Review);

public static class HlTable
{
    private static readonly Dictionary<HlKind, HlProfile> Map = new()
    {
        [HlKind.Finish] = new(HlKind.Finish, 90, 4, 6.0, [CamRig.Finish], 80, 2.2, 1.5, "finish"),
        [HlKind.PhotoFinish] = new(HlKind.PhotoFinish, 100, 6, 6.0, [CamRig.Finish], 0, 2.4, 1.2, "finish"),
        [HlKind.LeadChange] = new(HlKind.LeadChange, 82, 4, 4.2, [CamRig.Battle, CamRig.Chase, CamRig.Rail], 76, 3.0, 1.6, "overtake"),
        [HlKind.LastLapLead] = new(HlKind.LastLapLead, 84, 5, 4.2, [CamRig.Battle, CamRig.Orbit], 76, 3.0, 1.6, "overtake"),
        [HlKind.Crash] = new(HlKind.Crash, 62, 3, 3.2, [CamRig.LowTight, CamRig.Rail, CamRig.Crane], 74, 2.4, 1.6, "crash"),
        [HlKind.BigHit] = new(HlKind.BigHit, 66, 3, 3.2, [CamRig.Rail, CamRig.LowTight], 74, 2.4, 1.6, "crash"),
        [HlKind.Overtake] = new(HlKind.Overtake, 50, 3, 3.8, [CamRig.Chase, CamRig.Battle, CamRig.Rail], 74, 2.6, 1.4, "overtake"),
        [HlKind.Jump] = new(HlKind.Jump, 38, 4, 3.4, [CamRig.LongLens, CamRig.Rail, CamRig.Chase], 74, 2.0, 1.6, "jump"),
        [HlKind.Shortcut] = new(HlKind.Shortcut, 52, 6, 3.6, [CamRig.Crane, CamRig.Heli], 999, 2.0, 1.5, "jump"),
        [HlKind.ItemPickup] = new(HlKind.ItemPickup, 34, 5, 2.2, [CamRig.Chase], 999, 1.5, 1.0, "item"),
        [HlKind.ItemUse] = new(HlKind.ItemUse, 50, 3, 2.6, [CamRig.ItemLaunch, CamRig.Chase], 999, 1.5, 1.2, "item"),
        [HlKind.ItemHit] = new(HlKind.ItemHit, 68, 3, 3.0, [CamRig.Chase, CamRig.LowTight], 74, 2.2, 1.6, "crash"),
        [HlKind.Fall] = new(HlKind.Fall, 58, 4, 3.4, [CamRig.Crane, CamRig.Orbit], 72, 2.4, 1.8, "fell"),
        [HlKind.Respawn] = new(HlKind.Respawn, 20, 8, 1.8, [CamRig.Chase], 999, 1.0, 1.0, "fell"),
        [HlKind.BoostChain] = new(HlKind.BoostChain, 46, 6, 3.0, [CamRig.Onboard, CamRig.Chase], 999, 2.0, 1.0, "boost"),
        [HlKind.BalloonPop] = new(HlKind.BalloonPop, 60, 2, 3.0, [CamRig.LowTight, CamRig.Orbit], 72, 2.2, 1.4, "pop"),
        [HlKind.Elimination] = new(HlKind.Elimination, 76, 3, 3.6, [CamRig.Orbit, CamRig.LowTight], 74, 2.6, 1.6, "pop"),
        [HlKind.Steal] = new(HlKind.Steal, 64, 3, 3.2, [CamRig.Battle, CamRig.Chase], 72, 2.4, 1.4, "steal"),
    };

    public static HlProfile Of(HlKind k) => Map[k];

    /// <summary>
    /// True for the few moments that earn a close-up (<see cref="RigIn.Close"/>), briefly: a crash, a fall, the eliminating pop and a photo finish.
    /// </summary>
    public static bool CloseUp(HlKind k) => k is HlKind.Crash or HlKind.Fall or HlKind.Elimination or HlKind.PhotoFinish;

    /// <summary>
    /// True for the moments framed medium (<see cref="RigIn.Medium"/>: the kart about a sixth to a quarter of the frame height): a hit or an item impact, a
    /// balloon pop, a steal, a jump's landing, the finish line. Every other shot (an overtake, a lead change, a shortcut, an item pickup or use, a boost) is
    /// framed wide: the subject small in the picture with the road, the karts round it and the scenery.
    /// </summary>
    public static bool MediumUp(HlKind k) => k is HlKind.BigHit or HlKind.ItemHit or HlKind.BalloonPop or HlKind.Steal or HlKind.Jump or HlKind.Finish;

    /// <summary>The priority of one event: the base of its kind, raised for the front of the field and for big numbers, lowered far back.</summary>
    public static int Priority(in HlEvent e)
    {
        int p = Of(e.Kind).Priority;
        if (e.Place is >= 1 and <= 3) p += 10; else if (e.Place is >= 4 and <= 8) p += 4; else if (e.Place >= 20) p -= 10; else if (e.Place >= 11) p -= 5;
        switch (e.Kind)
        {
            case HlKind.Crash or HlKind.BigHit or HlKind.ItemHit: p += (int)Math.Clamp((e.Value - 9f) * 1.2f, 0, 12); break;
            case HlKind.Jump: p += e.Value >= 1.6f ? 14 : e.Value >= 1.2f ? 8 : e.Value >= 0.9f ? 2 : -12; break;
            case HlKind.Overtake: p += e.Value <= 1 ? 22 : e.Value <= 3 ? 8 : 0; break;
        }
        return Math.Clamp(p, 0, 100);
    }
}

/// <summary>A fixed trackside camera spot.</summary>
public readonly record struct Rail(int Index, float S, Vector3 Pos);

/// <summary>
/// Trackside cameras placed from the track data: one every <c>spacing</c> metres along the lap on the outside of the bend (alternating on a
/// straight), a few metres off the road edge and a few metres up. <see cref="Pick"/> returns the one a kart is about to pass.
/// <paramref name="at"/> gives, for a distance along the lap and a lateral offset (+ = right of the direction of travel), the world position
/// and the unit tangent in X/Z, and the half road width (RallyTrackModel.PositionAt does this).
/// </summary>
public sealed class RailSet
{
    public delegate (Vector3 Pos, float Tx, float Tz, float Half) TrackAt(float s, float lateral);

    private readonly List<Rail> _rails = new();
    public IReadOnlyList<Rail> Rails => _rails;
    public float Length { get; }

    /// <summary>Fixed camera spots given directly (an arena game such as Jingle Pop: no track, the scene lists good camera positions).</summary>
    public RailSet(IReadOnlyList<Vector3> spots)
    {
        Length = spots.Count;
        for (int i = 0; i < spots.Count; i++) _rails.Add(new Rail(i, i, spots[i]));
    }

    public RailSet(float length, IEnumerable<Rail> rails)
    {
        Length = length;
        _rails.AddRange(rails);
    }

    public RailSet(float length, TrackAt at, float spacing = 64f, float offsetFromEdge = 9f, float height = 3.4f)
    {
        Length = length;
        int n = Math.Max(1, (int)(length / spacing));
        float step = length / n;
        int side = 1;
        for (int i = 0; i < n; i++)
        {
            float s = (i + 0.5f) * step;
            var a = at(s - 14, 0); var b = at(s + 14, 0);
            float cross = a.Tx * b.Tz - a.Tz * b.Tx;       // > 0: the road bends to the right (clockwise seen from above)
            side = MathF.Abs(cross) > 0.12f ? (cross > 0 ? -1 : 1) : -side;       // outside of the bend; alternate on a straight
            var p = at(s, side * (a.Half + offsetFromEdge));
            _rails.Add(new Rail(i, s, p.Pos + new Vector3(0, height, 0)));
        }
    }

    /// <summary>Optional (set by a game): true when something big stands between a camera spot and a kart position (Jingle Pop's centre tree). Such
    /// spots are not picked for the kart, neither for where it is nor for where it will be a moment later.</summary>
    public Func<Vector3, Vector3, bool>? Blocked { get; set; }

    /// <summary>The rail ahead of a kart (in its direction of travel) at a good filming distance, or null.</summary>
    public Rail? Pick(Vector3 pos, Vector3 fwd, float minDist = 24, float maxDist = 85, int avoid = -1)
    {
        Rail? best = null; float bestScore = float.MinValue;
        foreach (var r in _rails)
        {
            var d = r.Pos - pos; d.Y = 0;
            float dist = d.Length();
            if (dist < minDist || dist > maxDist || r.Index == avoid) continue;
            if (Blocked is { } bl && (bl(r.Pos, pos) || bl(r.Pos, pos + fwd * 10f))) continue;
            float ahead = Vector3.Dot(Vector3.Normalize(d), fwd);
            if (ahead < 0.55f) continue;
            float score = ahead * 2 - MathF.Abs(dist - 45f) / 45f;
            if (score > bestScore) { bestScore = score; best = r; }
        }
        return best;
    }
}

/// <summary>Where a camera is and what it looks at. Rates are the smoothing speeds of the node (0 = hold position, 40 or more = snap).</summary>
public readonly record struct CamPose(Vector3 Pos, Vector3 Look, float Fov, float PosRate, float LookRate);

/// <summary>What a rig needs to know. <paramref name="Anchor"/> and <paramref name="Fwd0"/> are the event position and the heading of the
/// subject when the shot began (fixed cameras are pure functions of those, so a replay of the shot looks the same as the live shot).
/// <paramref name="Close"/>: the moment earns a close-up (<see cref="HlTable.CloseUp"/>); otherwise the rig frames wide, the kart about a tenth to a sixth of
/// the frame height.</summary>
public readonly record struct RigIn(
    CamRig Rig, double Age, HlKart Subject, HlKart? Other, Vector3 Anchor, Vector3 Fwd0, int Side, Vector3? RailPos,
    Vector3 FinishPos, Vector3 FinishFwd, float FinishHalf, float GroundY, bool Close = false, bool Medium = false);

/// <summary>Camera maths of every rig (also used by the replay and the picture-in-picture, which each own an instance for the smoothed heading).</summary>
public sealed class CamRigs
{
    /// <summary>Smoothed heading of the chase-type cameras (NaN = take the subject's next time).</summary>
    public float Yaw = float.NaN;
    /// <summary>Smoothed height of a followed kart (NaN = take the next one): the follow cameras ride along rigidly on the ground plane
    /// but ease over bumps, so the kart stays pinned at a fixed distance without the picture jolting up and down.</summary>
    public float BaseY = float.NaN;
    /// <summary>False when the caller smooths the camera height itself (the Rally live picture).</summary>
    public bool SmoothHeight = true;

    public readonly HeadingFollower Head = new();
    public void Reset() { Yaw = float.NaN; BaseY = float.NaN; Head.Reset(); }

    /// <summary>The followed point with a smoothed height (never more than 1.2 m off the kart's own).</summary>
    private Vector3 Mount(Vector3 p, double dt)
    {
        if (!SmoothHeight) return p;
        BaseY = float.IsNaN(BaseY) ? p.Y : BaseY + (p.Y - BaseY) * Damp(7f, dt);
        BaseY = Math.Clamp(BaseY, p.Y - 1.2f, p.Y + 1.2f);
        return new Vector3(p.X, BaseY, p.Z);
    }

    private static Vector3 Right(Vector3 f) => new(-f.Z, 0, f.X);
    private static Vector3 Fwd(float yaw) => new(MathF.Sin(yaw), 0, -MathF.Cos(yaw));
    /// <summary>Keeps a fixed camera from sitting inside or on top of the kart it films: at least <paramref name="min"/> metres away on the ground plane.</summary>
    /// <summary>The other way round: a fixed camera whose kart has rolled on beyond <paramref name="max"/> metres backs off with it, so it is never filming a speck.</summary>
    private static Vector3 Leash(Vector3 p, Vector3 subject, float max)
    {
        var d = new Vector3(p.X - subject.X, 0, p.Z - subject.Z);
        float l = d.Length();
        if (l <= max || l < 0.01f) return p;
        d /= l;
        return new Vector3(subject.X + d.X * max, p.Y, subject.Z + d.Z * max);
    }

    /// <summary>
    /// <see cref="KeepOff"/> for a camera beside the road: the lens slides out sideways (along <paramref name="side"/>, keeping the side it is on) instead of
    /// being pushed away from the kart, so a kart driving close past slides it out and back; the radial push swung it round the kart as it passed (a whip
    /// pan of 30 to 50 degrees a frame).
    /// </summary>
    private static Vector3 KeepOffSide(Vector3 p, Vector3 subject, Vector3 side, float min)
    {
        var d = new Vector3(p.X - subject.X, 0, p.Z - subject.Z);
        float b = Vector3.Dot(d, side);
        var along = d - side * b;
        // the clearance it needs is a smooth bump over the kart's distance along the road (full at the kart, none 2 x min ahead or behind): a hard
        // circle would fling the lens sideways at several times the kart's speed where the kart enters it
        float u = MathF.Sqrt(along.LengthSquared()) / (2f * min);
        if (u >= 1f) return p;
        float need = min * (1f - u * u) * (1f - u * u);
        if (MathF.Abs(b) >= need) return p;
        float nb = (b < 0 ? -1f : 1f) * need;
        return p + side * (nb - b);
    }

    private static Vector3 KeepOff(Vector3 p, Vector3 subject, float min)
    {
        var d = new Vector3(p.X - subject.X, 0, p.Z - subject.Z);
        float l = d.Length();
        if (l >= min) return p;
        d = l < 0.01f ? new Vector3(0, 0, 1) : d / l;
        return new Vector3(subject.X + d.X * min, p.Y, subject.Z + d.Z * min);
    }

    private static float Damp(float rate, double dt) => 1f - MathF.Exp(-rate * (float)dt);

    public static float LerpAngle(float a, float b, float t)
    {
        float d = (b - a) % (2 * MathF.PI);
        if (d > MathF.PI) d -= 2 * MathF.PI; else if (d < -MathF.PI) d += 2 * MathF.PI;
        return a + d * t;
    }

    /// <summary>The follow heading of <paramref name="s"/>: its direction of travel, never its spinning body (see <see cref="HeadingFollower"/>).</summary>
    private float Smooth(HlKart s, float rate, double dt) => Yaw = Head.Follow(s.Id, s.Pos, s.Heading, rate, s.State == 3, dt);

    /// <summary>Length of the winner's celebration shot (<see cref="CamRig.Celebrate"/>): the front beat, the swing round, a short trailing beat.</summary>
    public const double CelebrateSeconds = 6.5;
    /// <summary>Seconds of the front beat (the face) and of the swing round the side.</summary>
    public const float CelebrateFront = 1.9f, CelebrateSwing = 3.2f;

    /// <summary>
    /// The winner's moment, rigid to the kart (its heading from the travel direction, <see cref="HeadingFollower"/>): the lens opens in front of the kart at the
    /// driver's eye height, looking back at the face; after <see cref="CelebrateFront"/> s it swings round one side (<paramref name="side"/>) at a constant
    /// distance, eased in and out, so the kart drives through the frame, and ends behind it, a little higher, as it drives away.
    /// </summary>
    public CamPose Celebrate(HlKart s, double age, float side, double dt)
    {
        var up = Vector3.UnitY;
        float yaw = Smooth(s, 2.4f, dt);
        var sp = Mount(s.Pos, dt);
        float t = (float)age;
        float u = (t - CelebrateFront) / CelebrateSwing;
        u = u <= 0 ? 0 : u >= 1 ? 1 : u * u * (3 - 2 * u);              // eased swing 0 (in front) .. 1 (behind)
        float settle = MathF.Max(0f, 1f - t / CelebrateFront);           // a slow push-in during the front beat
        float ang = (side >= 0 ? 1f : -1f) * MathF.PI * u;
        float dist = 4.5f + 0.9f * settle * settle + 2.6f * u;           // close on the face, wider once behind
        float h = 1.45f + 1.15f * u;
        var fw = Fwd(yaw);
        var off = Fwd(yaw + ang);                                         // from the kart to the lens: ahead, then round the side, then behind
        var pos = sp + off * dist + up * h;
        var look = sp + up * (1.05f - 0.3f * u) + fw * (2.5f * u * u);  // the driver's face; once behind, a little ahead of the kart (the kart stays in frame while passing)
        return new CamPose(pos, look, 40f + 12f * u, 40f, 40f);
    }

    /// <summary>How long (s of the shot) a close framing holds before it eases out to the wide one over about a second (<see cref="RigIn.Close"/>; the
    /// live highlight and inset rigs: the close-up is for the moment, then the picture opens up again). Infinite: the whole shot (a replay, built round its peak).</summary>
    public double CloseHold = double.PositiveInfinity;
    /// <summary>How long the ease from the close (or medium) framing out to the wide one takes (s).</summary>
    public double EaseSeconds = 1.2;

    /// <summary>1 while the shot is on its close framing, easing to 0 (the wide framing) after <see cref="CloseHold"/>; 0 for a shot without a reason for one.</summary>
    public float CloseWeight(in RigIn r)
    {
        // a medium framing is a little under half way from the wide framing to the close one
        float peak = r.Close ? 1f : r.Medium ? MediumPeak : 0f;
        if (peak <= 0f) return 0f;
        float u = (float)Math.Clamp((r.Age - CloseHold) / Math.Max(EaseSeconds, 0.05), 0, 1);
        return peak * (1f - u * u * (3f - 2f * u));
    }

    private static float L(float wide, float close, float w) => wide + (close - wide) * w;

    /// <summary>Where a medium framing sits between the wide (0) and the close (1) one.</summary>
    public const float MediumWeight = 0.45f;
    /// <summary>This instance's medium framing (<see cref="MediumWeight"/> by default; Jingle Pop's small arena uses less).</summary>
    public float MediumPeak = MediumWeight;

    /// <summary>The farthest a second kart may be for a pair framing (m); further, the rig films its subject alone.</summary>
    public const float MaxPairGap = 30f;

    public CamPose Compute(in RigIn r, double dt)
    {
        var s = r.Subject; var up = Vector3.UnitY;
        var side = r.Side >= 0 ? 1f : -1f;
        // wide by default (the kart about a tenth to a sixth of the frame height, the road, the karts round it and the scenery in the picture); the close
        // framings only for a moment that earns one (RigIn.Close: a hit, a crash, a fall, a pop, a landing, the finish)
        float w = CloseWeight(r);       // 1 on the close framing, 0 on the wide one (eased out after CloseHold)
        // the second kart counts only when it is near: a hit from far away (a homing item) put the middle of the pair, and the lens, 100 to 250 m from
        // the kart the shot is about
        HlKart? other = r.Other is { } ro && (ro.Pos - s.Pos).Length() <= MaxPairGap ? ro : null;
        switch (r.Rig)
        {
            case CamRig.Chase:
            {
                float yaw = Smooth(s, 3.6f, dt);
                var fw = Fwd(yaw);
                if (other is { } o)
                {
                    // the pass in frame: pull back and aim between the two karts
                    var mid = (s.Pos + o.Pos) / 2;
                    float gap = (s.Pos - o.Pos).Length();
                    mid = Mount(mid, dt);
                    float d = L(13f, 8f, w) + Math.Min(gap, 14f) * 0.45f;
                    return new CamPose(mid - fw * d + Right(fw) * side * (0.8f + gap * 0.08f) + up * (L(4.2f, 3.2f, w) + gap * 0.1f), mid + fw * L(8, 4, w) + up * 0.8f, L(58, 52, w), 40f, 40f);
                }
                // rigidly mounted at a fixed distance behind the kart (a smoothed follow lets the kart surge and drop back in the frame)
                var sp = Mount(s.Pos, dt);
                return new CamPose(sp - fw * L(14f, 8f, w) + up * L(4.4f, 3.0f, w), sp + fw * L(10, 6, w) + up * L(1.0f, 0.8f, w), L(62, 55, w), 40f, 40f);
            }
            case CamRig.Battle:
            {
                var o = other ?? s;
                var lead = other is not null && Vector3.Dot(s.Pos - o.Pos, s.Fwd) < 0 ? o : s;
                float yaw = Yaw = Head.Follow(Math.Min(s.Id, o.Id), (s.Pos + o.Pos) / 2, lead.Heading, 2.8f, s.State == 3 || o.State == 3, dt);
                var fw = Fwd(yaw);
                var mid = Mount((s.Pos + o.Pos) / 2, dt);
                float gap = (s.Pos - o.Pos).Length();
                return new CamPose(mid - fw * (L(13f, 8f, w) + gap * 0.45f) + Right(fw) * side * (L(6f, 5f, w) + gap * 0.3f) + up * L(4.4f, 3.0f, w), mid + fw * L(3f, 1.5f, w) + up * 0.7f, L(56, 50, w), 40f, 40f);
            }
            case CamRig.Orbit:
            {
                float ang = s.Heading + (side > 0 ? 2.2f : -2.2f) + (float)r.Age * 0.7f * side;
                float rad = L(13f, 7f, w);
                return new CamPose(s.Pos + new Vector3(MathF.Sin(ang) * rad, L(3.6f, 2.6f, w), -MathF.Cos(ang) * rad), s.Pos + up * 1.0f, L(56, 54, w), 4f, 7f);
            }
            case CamRig.Heli:
            {
                // a chase from the helicopter (the director only picks it with a second kart close by, HighlightDirector.PackMate): a high oblique
                // view, about 36 degrees down to the pair, from behind and beside it, looking well ahead so the road ahead, the scenery and a
                // strip of horizon fill the upper part of the frame (before: 20 m up, 11 m back, straight down on one kart)
                float yaw = Smooth(s, 1.4f, dt);
                var fw = Fwd(yaw);
                var o = other ?? s;
                var mid = (s.Pos + o.Pos) / 2;
                float gap = (s.Pos - o.Pos).Length();
                float h = Math.Clamp(12f + gap * 0.4f, 12f, 30f), back = h / 0.75f;
                return new CamPose(mid - fw * back + Right(fw) * side * back * 0.32f + up * h, mid + fw * (16f + gap * 0.5f) + up * 0.5f, 56, 2.6f, 3.4f);
            }
            case CamRig.Rail:
            {
                var rp = r.RailPos ?? (s.Pos + Right(s.Fwd) * 14 + up * 3.4f);
                float dist = (s.Pos - rp).Length();
                // the frame is 11 m high at the kart (close: a fifth of it), else 18 m (a tenth to an eighth)
                float fov = Math.Clamp(2f * MathF.Atan(L(9f, 5.5f, w) / Math.Max(dist, 8f)) * 180f / MathF.PI, L(18f, 14f, w), L(62f, 48f, w));
                return new CamPose(rp, s.Pos + s.Fwd * 2 + up * 0.7f, fov, 0, 14f);
            }
            case CamRig.Onboard:
            {
                float yaw = Smooth(s, 9f, dt);
                var fw = Fwd(yaw);
                return new CamPose(s.Pos + fw * 0.2f + up * 1.3f, s.Pos + fw * 14 + up * 0.9f, 82, 40f, 40f);
            }
            case CamRig.Crane:
            {
                // low behind the event, rising and swinging round it; never steeper than 38 degrees over the kart (it rose to 18 m, 53 degrees onto the roof)
                float t = (float)Math.Min(r.Age, 6);
                var f0 = r.Fwd0;
                var p = r.Anchor - f0 * (11 - t * 1.2f) + Right(f0) * side * (8 + t * 0.8f) + up * (2.6f + t * 1.5f);
                p = Leash(KeepOffSide(p, s.Pos, Right(f0) * side, 7f), s.Pos, 26f);
                float hz = MathF.Sqrt((p.X - s.Pos.X) * (p.X - s.Pos.X) + (p.Z - s.Pos.Z) * (p.Z - s.Pos.Z));
                p.Y = MathF.Min(p.Y, s.Pos.Y + 0.8f + hz * MathF.Tan(38f * MathF.PI / 180f));
                return new CamPose(p, s.Pos + up * 0.6f, L(60, 52, w), 0, 8f);
            }
            case CamRig.LongLens:
            {
                // far to the side, zoomed in: a kart in the air stays in frame for its whole hang time
                var f0 = r.Fwd0;
                var p = r.Anchor + Right(f0) * side * 32 - f0 * 10 + up * 5;
                float dist = (s.Pos - p).Length();
                float fov = Math.Clamp(2f * MathF.Atan(L(9f, 5f, w) / Math.Max(dist, 10f)) * 180f / MathF.PI, 10f, L(50f, 36f, w));
                return new CamPose(Leash(p, s.Pos, 55f), s.Pos + up * 0.7f, fov, 0, 12f);
            }
            case CamRig.LowTight:
            {
                var f0 = r.Fwd0;
                // close: low and tight beside the road 13 m ahead of the impact; wide: further ahead and out to the side, so the kart stays small as it comes
                var p = r.Anchor + f0 * L(22f, 13f, w) + Right(f0) * side * L(7f, 3.2f, w) + up * L(3.0f, 1.7f, w);
                p = Leash(KeepOffSide(p, s.Pos, Right(f0) * side, L(10f, 6f, w)), s.Pos, L(26f, 22f, w));
                return new CamPose(p, s.Pos + up * 0.9f, L(62, 44, w), 0, 10f);
            }
            case CamRig.ItemLaunch:
            {
                float yaw = Smooth(s, 5f, dt);
                var fw = Fwd(yaw);
                float push = (float)Math.Min(r.Age, 1.0) * 1.4f;
                var sp = Mount(s.Pos, dt);
                return new CamPose(sp - fw * (L(13f, 7.5f, w) - push) + Right(fw) * side * L(2.5f, 1.7f, w) + up * L(4.2f, 2.6f, w), sp + fw * 16 + up * 1.2f, L(72, 64, w), 40f, 40f);
            }
            case CamRig.Celebrate:
                return Celebrate(s, r.Age, side, dt);
            case CamRig.Finish:
            {
                var sf = r.FinishFwd; var sr = Right(sf);
                var p = r.FinishPos + sf * 24 + sr * (r.FinishHalf + 11f) + up * 7.5f;
                var look = (s.Pos - r.FinishPos).Length() < 110 ? s.Pos + up * 0.7f : r.FinishPos - sf * 22;
                return new CamPose(p, look, 46, 0, 5f);
            }
        }
        return new CamPose(s.Pos + new Vector3(0, 12, 20), s.Pos, 55, 3, 4);
    }
}
