using System;
using System.Collections.Generic;
using System.Numerics;

namespace PartyElephant.Game.Highlights;

/// <summary>One kart in a recorded frame: the fields of the sim snapshot that the TV needs to draw it again (position, heading, pitch,
/// speed, slip as the steering/drift read-out, state, drift tier, boost, car, ghost, place; <paramref name="Aux"/> is free for a game's
/// own number such as balloons left or the item held).</summary>
public struct HlKartState
{
    public int Id, S, Dt, Bo, Car, Gh, Pl;
    public float X, Y, Z, H, Pt, Sp, Sl, Aux;
    /// <summary>Roll (rad, Rally: the sim's RallyKart.Rl; 0 where a game does not record it).</summary>
    public float Rl;

    public Vector3 Pos => new(X, Y, Z);
}

/// <summary>All karts at one instant of sim time (seconds).</summary>
public sealed class ReplayFrame
{
    public double T;
    public HlKartState[] K = [];
}

/// <summary>
/// A ring buffer of kart states (default 20 s, at most 30 frames per second kept), recorded from the sim snapshots the TV already gets. It is
/// plain data with no clock of its own: the caller says at which sim time a frame belongs, so recording is deterministic and the live
/// race never waits for it. <see cref="Sample"/> interpolates between the two neighbouring frames (a jump of more than
/// <see cref="TeleportDistance"/> metres, a respawn, is not slid across).
/// </summary>
public sealed class ReplayBuffer
{
    public const float TeleportDistance = 22f;
    public const double MinStep = 1.0 / 31.0;

    private readonly List<ReplayFrame> _frames = new();
    private readonly Stack<ReplayFrame> _pool = new();
    public double Seconds { get; }

    public ReplayBuffer(double seconds = 20) { Seconds = seconds; }

    public int Count => _frames.Count;
    public double Newest => _frames.Count == 0 ? double.NegativeInfinity : _frames[^1].T;
    public double Oldest => _frames.Count == 0 ? double.PositiveInfinity : _frames[0].T;
    public bool Has(double t) => _frames.Count > 1 && t >= Oldest && t <= Newest;

    public void Clear() { foreach (var f in _frames) _pool.Push(f); _frames.Clear(); }

    /// <summary>Records one frame at sim time <paramref name="t"/>. A time not newer than the last frame is ignored; frames closer than
    /// 1/31 s to the last are skipped (the buffer holds 30 frames per second at most).</summary>
    public bool Record(double t, ReadOnlySpan<HlKartState> karts)
    {
        if (_frames.Count > 0)
        {
            if (t < Newest - 1) Clear();                      // the sim restarted
            else if (t - Newest < MinStep) return false;
        }
        var f = _pool.Count > 0 ? _pool.Pop() : new ReplayFrame();
        f.T = t;
        if (f.K.Length != karts.Length) f.K = new HlKartState[karts.Length];
        karts.CopyTo(f.K);
        _frames.Add(f);
        int drop = 0;
        while (drop < _frames.Count - 2 && _frames[drop].T < t - Seconds) drop++;
        if (drop > 0) { for (int i = 0; i < drop; i++) _pool.Push(_frames[i]); _frames.RemoveRange(0, drop); }
        return true;
    }

    private int Find(double t)
    {
        int lo = 0, hi = _frames.Count - 1;
        while (lo < hi) { int mid = (lo + hi + 1) / 2; if (_frames[mid].T <= t) lo = mid; else hi = mid - 1; }
        return lo;
    }

    /// <summary>The karts at sim time <paramref name="t"/> (clamped to the buffer), written to <paramref name="dst"/> (same length and order as recorded).</summary>
    public bool Sample(double t, HlKartState[] dst) => Sample(_frames, t, dst);

    internal static bool Sample(IReadOnlyList<ReplayFrame> frames, double t, HlKartState[] dst)
    {
        if (frames.Count == 0) return false;
        t = Math.Clamp(t, frames[0].T, frames[^1].T);
        int lo = 0, hi = frames.Count - 1;
        while (lo < hi) { int mid = (lo + hi + 1) / 2; if (frames[mid].T <= t) lo = mid; else hi = mid - 1; }
        var a = frames[lo]; var b = frames[Math.Min(lo + 1, frames.Count - 1)];
        if (dst.Length != a.K.Length) return false;
        double span = b.T - a.T;
        float u = span <= 1e-9 ? 0 : (float)((t - a.T) / span);
        for (int i = 0; i < a.K.Length; i++)
        {
            var ka = a.K[i]; var kb = i < b.K.Length ? b.K[i] : ka;
            var o = u < 0.5f ? ka : kb;           // discrete fields come from the nearer frame
            float dx = kb.X - ka.X, dz = kb.Z - ka.Z, dy = kb.Y - ka.Y;
            if (dx * dx + dy * dy + dz * dz > TeleportDistance * TeleportDistance) { dst[i] = o; continue; }
            o.X = ka.X + dx * u; o.Y = ka.Y + dy * u; o.Z = ka.Z + dz * u;
            o.H = CamRigs.LerpAngle(ka.H, kb.H, u);
            o.Pt = ka.Pt + (kb.Pt - ka.Pt) * u; o.Sp = ka.Sp + (kb.Sp - ka.Sp) * u; o.Sl = ka.Sl + (kb.Sl - ka.Sl) * u;
            o.Rl = ka.Rl + (kb.Rl - ka.Rl) * u;
            dst[i] = o;
        }
        return true;
    }

    /// <summary>Copies the part from <paramref name="t0"/> to <paramref name="t1"/> out of the ring (the ring keeps recording and forgets).</summary>
    public ReplayClip? Extract(double t0, double t1, HlEvent ev, int priority)
    {
        if (_frames.Count < 2) return null;
        t0 = Math.Max(t0, Oldest); t1 = Math.Min(t1, Newest);
        if (t1 - t0 < 0.3) return null;
        int i0 = Find(t0), i1 = Math.Min(Find(t1) + 1, _frames.Count - 1);
        var list = new List<ReplayFrame>(i1 - i0 + 1);
        for (int i = i0; i <= i1; i++)
        {
            var src = _frames[i];
            list.Add(new ReplayFrame { T = src.T, K = (HlKartState[])src.K.Clone() });
        }
        return new ReplayClip(ev, priority, list);
    }
}

/// <summary>A copied stretch of the buffer around one event (so it survives the ring forgetting it): what a replay and the end-of-race reel play.</summary>
public sealed class ReplayClip
{
    public HlEvent Event { get; }
    public int Priority { get; }
    public IReadOnlyList<ReplayFrame> Frames { get; }
    public double T0 => Frames[0].T;
    public double T1 => Frames[^1].T;
    public int Id { get; internal set; }

    public ReplayClip(HlEvent ev, int priority, IReadOnlyList<ReplayFrame> frames) { Event = ev; Priority = priority; Frames = frames; }

    public bool Sample(double t, HlKartState[] dst) => ReplayBuffer.Sample(Frames, t, dst);
}

/// <summary>How a segment's playback speed changes: normal speed outside the peak, <paramref name="Slow"/> within <paramref name="Half"/> seconds of it,
/// eased over <paramref name="Ramp"/> seconds at the edges. <c>Const</c> plays the whole segment at <paramref name="Slow"/>.</summary>
public readonly record struct SpeedModel(double Slow, double Half, double Ramp, bool Const)
{
    public double At(double clipT, double peak)
    {
        if (Const) return Slow;
        double d = Math.Abs(clipT - peak);
        if (d <= Half) return Slow;
        if (d >= Half + Ramp) return 1.0;
        double u = (d - Half) / Ramp;
        return Slow + (1 - Slow) * (u * u * (3 - 2 * u));
    }
}

/// <summary>One part of a replay: a camera angle over a stretch of the clip.</summary>
public sealed record ReplaySegment(ReplayClip Clip, double T0, double T1, CamRig Rig, int Side, SpeedModel Speed, Rail? Rail, string Label);

public enum ReplayPhase { Idle, CoverIn, Play, CoverOut, Reveal }

/// <summary>What the commentary needs to know about a replay.</summary>
public sealed record ReplayInfo(HlEvent Event, int Priority, bool TwoAngles, bool Reel, int ReelIndex, int ReelCount);

/// <summary>
/// The replay system, driven every frame by the view. It records the sim into a <see cref="ReplayBuffer"/>, turns offered events into clips (taken
/// once the event's tail has been recorded, so a replay always begins a moment after the live action), queues them by priority and plays them
/// with a wipe in and out. The sim never waits for it: it only reads recorded frames.
/// <list type="bullet">
/// <item><b>Offer</b>: events under the kind's replay threshold are not replayed (but a clip is kept for the end reel when
/// <see cref="ReelMin"/> is reached); the same kind and kart within <see cref="DuplicateWindow"/> seconds merges; at most
/// <see cref="MaxQueued"/> clips wait, the lowest priority loses.</item>
/// <item><b>Start</b>: when idle and <see cref="MinGap"/> seconds (8 for priority 85 or more, 1 for 95 or more) after the last replay, so the broadcast stays mostly live; a clip older than
/// <see cref="MaxWait"/> is dropped (no replay of something long past).</item>
/// <item><b>Skip</b>: a queued clip that outranks the playing one by <see cref="SkipMargin"/> (past 35 % of it), or any clip of priority 95 or
/// more, ends the playing one early.</item>
/// <item><b>Speed</b>: replays run at normal speed; only a close call (<see cref="IsCloseCall"/>: a photo finish, or a pass or a lead
/// change fought wheel to wheel) gets slow motion (0.35) around the peak. The biggest moments (<see cref="TwoAngleMin"/>) get a second
/// angle that replays the peak alone.</item>
/// </list>
/// </summary>
public sealed class ReplayDirector
{
    public const double MinGap = 22.0, MinGapUrgent = 8.0, MinGapCritical = 1.0, MaxWait = 12, DuplicateWindow = 4.0, CoverSeconds = 0.42, SlowFactor = 0.35;
    public const int MaxQueued = 3, SkipMargin = 20, TwoAngleMin = 80, ReelMin = 55, MaxClips = 8;
    public const double SlowHalf = 0.55, SlowRamp = 0.35;
    /// <summary>A pass is a close call when the two karts ran within <see cref="CloseMeters"/> of each other for at least
    /// <see cref="CloseSeconds"/> in the <see cref="CloseWindow"/> seconds either side of the peak.</summary>
    public const double CloseMeters = 3.0, CloseSeconds = 0.8, CloseWindow = 1.5;

    /// <summary>
    /// Slow motion is kept for close calls: a photo finish, or an overtake / lead change where the two karts fought side by side
    /// (within <see cref="CloseMeters"/> for <see cref="CloseSeconds"/> around the peak, from the recorded frames). Everything else
    /// (crashes, jumps, pops, items, a clean pass) replays at normal speed.
    /// </summary>
    public static bool IsCloseCall(ReplayClip c)
    {
        var e = c.Event;
        if (e.Kind == HlKind.PhotoFinish) return true;
        if (e.Kind is not (HlKind.Overtake or HlKind.LeadChange or HlKind.LastLapLead) || e.Other == e.Actor || c.Frames.Count == 0) return false;
        int ia = -1, ib = -1;
        var k0 = c.Frames[0].K;
        for (int i = 0; i < k0.Length; i++) { if (k0[i].Id == e.Actor) ia = i; else if (k0[i].Id == e.Other) ib = i; }
        if (ia < 0 || ib < 0) return false;
        double close = 0;
        for (int f = 1; f < c.Frames.Count; f++)
        {
            var fr = c.Frames[f];
            if (fr.T < e.Time - CloseWindow || fr.T > e.Time + CloseWindow || fr.K.Length <= Math.Max(ia, ib)) continue;
            var a = fr.K[ia]; var b = fr.K[ib];
            float dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
            if (dx * dx + dy * dy + dz * dz <= CloseMeters * CloseMeters) close += fr.T - c.Frames[f - 1].T;
        }
        return close >= CloseSeconds;
    }

    private sealed class Pending { public HlEvent E = default; public int P; public double ReadyAt, Created; public double LeadIn, Tail; public bool Replay; }
    private sealed class Ready { public ReplayClip Clip = null!; public double ReadyWall; public bool Replay; public bool Played; }

    private readonly List<Pending> _pending = new();
    private readonly List<Ready> _ready = new();
    private readonly List<ReplayClip> _clips = new();
    private ReplaySegment[] _segs = [];
    private int _seg;
    private double _wall, _lastEnd = -100, _segStartWall, _clipT, _segReal, _phaseT;
    private bool _peakFired;
    private int _nextClipId = 1;
    private Ready? _playing;

    public ReplayBuffer Buffer { get; }
    public ReplayPhase Phase { get; private set; } = ReplayPhase.Idle;
    public bool Enabled { get; set; } = true;
    public ReplayInfo? Info { get; private set; }
    public ReplaySegment? Segment => Phase == ReplayPhase.Idle || _seg >= _segs.Length ? null : _segs[_seg];
    public int SegmentIndex => _seg;
    public int SegmentCount => _segs.Length;
    /// <summary>Position in the clip (sim seconds) of the segment on screen.</summary>
    public double ClipTime => _clipT;
    /// <summary>Real seconds the segment on screen has been playing.</summary>
    public double SegmentReal => _segReal;
    public double Wall => _wall;
    public int Replayed { get; private set; }
    public int Skipped { get; private set; }
    public int Dropped { get; private set; }
    public IReadOnlyList<ReplayClip> Clips => _clips;

    /// <summary>Fired when a replay (or a reel) starts being shown, at the peak of its first angle, and when it ends.</summary>
    public event Action<ReplayInfo>? Started, Peak, Ended;

    public ReplayDirector(double bufferSeconds = 20) { Buffer = new ReplayBuffer(bufferSeconds); }

    /// <summary>True while the main picture shows recorded material (the wipe has covered the live picture and has not uncovered it again).</summary>
    public bool ShowingReplay => Phase is ReplayPhase.Play or ReplayPhase.CoverOut;
    public bool Busy => Phase != ReplayPhase.Idle;

    /// <summary>0..1 how much of the screen the wipe covers right now (1 at the moment of the switch between live and replay).</summary>
    public float Coverage => Phase switch
    {
        ReplayPhase.CoverIn => (float)Math.Clamp(_phaseT / CoverSeconds, 0, 1),
        ReplayPhase.Play => _seg == 0 && _segReal < CoverSeconds ? (float)Math.Clamp(1 - _segReal / CoverSeconds, 0, 1) : 0f,
        ReplayPhase.CoverOut => (float)Math.Clamp(_phaseT / CoverSeconds, 0, 1),
        ReplayPhase.Reveal => (float)Math.Clamp(1 - _phaseT / CoverSeconds, 0, 1),
        _ => 0f,
    };

    /// <summary>Progress of the whole replay 0..1 (by segments and their real length).</summary>
    public float Progress { get; private set; }

    public void Record(double simTime, ReadOnlySpan<HlKartState> karts) => Buffer.Record(simTime, karts);

    public void Reset()
    {
        _pending.Clear(); _ready.Clear(); _clips.Clear(); _segs = []; Phase = ReplayPhase.Idle; _playing = null; Info = null;
        Buffer.Clear(); Replayed = Skipped = Dropped = 0;
    }

    private static double Peak0(ReplayClip c) => c.Event.Time;

    /// <summary>
    /// Where the slow motion of a clip is centred. A jump is reported on landing (its value is the time in the air): its slow motion sits over the
    /// flight (just past the apex) and is back to normal speed for the drop into the landing, so the fall keeps its weight instead of floating down at 0.35.
    /// </summary>
    public static double SlowAt(ReplayClip c) => IsJump(c) ? c.Event.Time - 0.6 * c.Event.Value : c.Event.Time;

    private static bool IsJump(ReplayClip c) => c.Event.Kind == HlKind.Jump && c.Event.Value > 0.2f;

    /// <summary>The slow-motion model of a clip at <paramref name="slow"/>: a jump's slow stretch is short and ends before the landing.</summary>
    public static SpeedModel SpeedFor(ReplayClip c, double slow) => IsJump(c)
        ? new SpeedModel(slow, Math.Clamp(0.6 * c.Event.Value - 0.3, 0.1, SlowHalf), 0.2, false)      // back to full speed 0.1 s before the landing at the latest
        : new SpeedModel(slow, SlowHalf, SlowRamp, false);

    /// <summary>Offers an event. Returns true when a clip is going to be made (for a replay or for the reel).</summary>
    public bool Offer(in HlEvent e, int priority, bool reelOnly = false)
    {
        if (!Enabled) return false;
        var prof = HlTable.Of(e.Kind);
        bool replay = !reelOnly && priority >= prof.ReplayMin;      // reelOnly: kept for the moments reel, never an instant replay
        if (!replay && priority < ReelMin) return false;
        if (Buffer.Count < 2 || e.Time < Buffer.Oldest + 0.5) return false;
        foreach (var p in _pending)
            if (p.E.Actor == e.Actor && p.E.Kind == e.Kind && Math.Abs(p.E.Time - e.Time) < DuplicateWindow) { p.P = Math.Max(p.P, priority); return true; }
        foreach (var r in _ready)
            if (r.Clip.Event.Actor == e.Actor && r.Clip.Event.Kind == e.Kind && Math.Abs(r.Clip.Event.Time - e.Time) < DuplicateWindow) return true;
        // one replay per moment: a crash and a fall of the same kart a second apart is one replay
        foreach (var p in _pending)
            if (p.Replay && replay && p.E.Actor == e.Actor && Math.Abs(p.E.Time - e.Time) < 2.0) { if (priority > p.P) { p.E = e; p.P = priority; } return true; }
        _pending.Add(new Pending { E = e, P = priority, Created = _wall, ReadyAt = e.Time + prof.Tail, LeadIn = prof.LeadIn, Tail = prof.Tail, Replay = replay });
        // a full queue loses its weakest entry
        int queued = 0;
        foreach (var p in _pending) if (p.Replay) queued++;
        foreach (var r in _ready) if (r.Replay && !r.Played) queued++;
        while (queued > MaxQueued)
        {
            Pending? wp = null; Ready? wr = null; int low = int.MaxValue;
            foreach (var p in _pending) if (p.Replay && p.P < low) { low = p.P; wp = p; wr = null; }
            foreach (var r in _ready) if (r.Replay && !r.Played && r.Clip.Priority < low) { low = r.Clip.Priority; wr = r; wp = null; }
            if (wp is not null) wp.Replay = false; else if (wr is not null) wr.Replay = false; else break;
            Dropped++; queued--;
        }
        return true;
    }

    /// <summary>Ends the replay on screen now (its wipe out follows).</summary>
    public void Skip()
    {
        if (Phase is ReplayPhase.Play or ReplayPhase.CoverIn) { Skipped++; Begin(ReplayPhase.CoverOut); }
    }

    /// <summary>Plays the given clips one after the other, slow, without the wipes between them (the reel before the results).</summary>
    public bool PlayReel(IReadOnlyList<ReplayClip> clips, double secondsEach, bool fromLiveToReel = true)
    {
        if (clips.Count == 0) return false;
        _pending.Clear(); _ready.Clear();
        var segs = new List<ReplaySegment>();
        for (int i = 0; i < clips.Count; i++)
        {
            var c = clips[i];
            double pk = Peak0(c);
            double half = secondsEach * 0.55 * 0.5;            // real seconds * speed 0.55 = clip seconds
            segs.Add(new ReplaySegment(c, Math.Max(c.T0, pk - half * 0.9), Math.Min(c.T1, pk + half * 1.1), RigFor(c, 0), 1, IsJump(c) ? SpeedFor(c, 0.55) : new SpeedModel(0.55, 0, 0, true), null, $"{i + 1}/{clips.Count}"));
        }
        _segs = segs.ToArray();
        Info = new ReplayInfo(clips[0].Event, clips[0].Priority, false, true, 0, clips.Count);
        Replayed++;
        StartPlayback(null, immediate: false);
        return true;
    }

    public static CamRig RigFor(ReplayClip c, int angle)
    {
        var rigs = HlTable.Of(c.Event.Kind).Rigs;
        CamRig first = CamRig.Chase;
        foreach (var g in rigs) if (g != CamRig.Rail) { first = g; break; }
        if (angle == 0) return first;
        foreach (var g in rigs) if (g != CamRig.Rail && g != first) return g;
        return first == CamRig.Orbit ? CamRig.Chase : CamRig.Orbit;
    }

    private void Begin(ReplayPhase p) { Phase = p; _phaseT = 0; }

    private void StartPlayback(Ready? r, bool immediate)
    {
        Measure();
        _playing = r; _seg = 0; _peakFired = false; Progress = 0;
        EnterSegment();
        Begin(immediate ? ReplayPhase.Play : ReplayPhase.CoverIn);
        if (immediate) _segReal = 0;
        if (Info is { } info) Started?.Invoke(info);
    }

    private void EnterSegment()
    {
        _segReal = 0; _clipT = _segs[_seg].T0; _segStartWall = _wall;
    }

    private double _total;
    private double[] _segLen = [];

    private void Measure()
    {
        _segLen = new double[_segs.Length]; _total = 0;
        for (int i = 0; i < _segs.Length; i++) _total += _segLen[i] = RealLength(_segs[i]);
    }

    /// <summary>Real seconds a segment takes at its speed model (what the player will need).</summary>
    public static double RealLength(ReplaySegment s)
    {
        double t = s.T0, real = 0, peak = SlowAt(s.Clip);
        while (t < s.T1) { double sp = Math.Max(0.1, s.Speed.At(t, peak)); real += 0.02; t += 0.02 * sp; }
        return real;
    }

    public void Update(double dt, double simNow, bool canStart)
    {
        _wall += dt;
        // turn pending events into clips once their tail is recorded
        for (int i = _pending.Count - 1; i >= 0; i--)
        {
            var p = _pending[i];
            if (Buffer.Newest < p.ReadyAt) { if (_wall - p.Created > 12) _pending.RemoveAt(i); continue; }
            _pending.RemoveAt(i);
            var clip = Buffer.Extract(p.E.Time - p.LeadIn - 1.0, p.E.Time + p.Tail, p.E, p.P);
            if (clip is null) { Dropped++; continue; }
            clip.Id = _nextClipId++;
            Keep(clip);
            _ready.Add(new Ready { Clip = clip, ReadyWall = _wall, Replay = p.Replay });
        }
        _ready.RemoveAll(r => (r.Played || !r.Replay) || _wall - r.ReadyWall > MaxWait);

        switch (Phase)
        {
            case ReplayPhase.Idle:
                if (!Enabled || !canStart || _ready.Count == 0) break;
                var next = Best();
                if (next is null) break;
                double gap = next.Clip.Priority >= 95 ? MinGapCritical : next.Clip.Priority >= 85 ? MinGapUrgent : MinGap;   // mostly live: a replay at most every ~22 s
                if (_wall - _lastEnd < gap) break;
                BuildSegments(next.Clip);
                next.Played = true;
                Info = new ReplayInfo(next.Clip.Event, next.Clip.Priority, _segs.Length > 1, false, 0, 1);
                Replayed++;
                StartPlayback(next, immediate: false);
                break;
            case ReplayPhase.CoverIn:
                _phaseT += dt;
                if (_phaseT >= CoverSeconds) { Begin(ReplayPhase.Play); _segReal = 0; }
                break;
            case ReplayPhase.Play:
                PlayStep(dt);
                CheckSkip();
                break;
            case ReplayPhase.CoverOut:
                _phaseT += dt;
                if (_phaseT >= CoverSeconds) Begin(ReplayPhase.Reveal);
                break;
            case ReplayPhase.Reveal:
                _phaseT += dt;
                if (_phaseT >= CoverSeconds) { Phase = ReplayPhase.Idle; _lastEnd = _wall; var done = Info; _playing = null; if (done is not null) Ended?.Invoke(done); Info = null; }
                break;
        }
    }

    private Ready? Best()
    {
        Ready? best = null;
        foreach (var r in _ready) if (r.Replay && !r.Played && (best is null || r.Clip.Priority > best.Clip.Priority)) best = r;
        return best;
    }

    private void Keep(ReplayClip c)
    {
        _clips.Add(c);
        while (_clips.Count > MaxClips)
        {
            int low = 0;
            for (int i = 1; i < _clips.Count; i++) if (_clips[i].Priority < _clips[low].Priority) low = i;
            _clips.RemoveAt(low);
        }
    }

    private void BuildSegments(ReplayClip c)
    {
        double pk = Peak0(c);
        var prof = HlTable.Of(c.Event.Kind);
        double slow = IsCloseCall(c) ? SlowFactor : 1.0;       // slow motion only for close calls
        var list = new List<ReplaySegment>
        {
            new(c, Math.Max(c.T0, pk - prof.LeadIn), Math.Min(c.T1, pk + prof.Tail), RigFor(c, 0), 1, SpeedFor(c, slow), null, "A"),
        };
        if (c.Priority >= TwoAngleMin)
            list.Add(IsJump(c)
                ? new(c, Math.Max(c.T0, SlowAt(c) - 0.9), Math.Min(c.T1, pk + 0.7), RigFor(c, 1), -1, SpeedFor(c, slow), null, "B")      // the second angle of a jump lands at full speed too
                : new(c, Math.Max(c.T0, pk - 0.9), Math.Min(c.T1, pk + 0.9), RigFor(c, 1), -1, new SpeedModel(slow, 0, 0, true), null, "B"));
        _segs = list.ToArray();
    }

    private void PlayStep(double dt)
    {
        var s = _segs[_seg];
        double pk = Peak0(s.Clip);
        double sp = s.Speed.At(_clipT, SlowAt(s.Clip));
        double before = _clipT;
        _clipT += dt * sp;
        _segReal += dt;
        if (!_peakFired && _seg == 0 && before < pk && _clipT >= pk && Info is { } pi) { _peakFired = true; Peak?.Invoke(pi); }
        double total = _total, done = 0;
        for (int i = 0; i < _seg; i++) done += _segLen[i];
        Progress = (float)Math.Clamp((done + _segReal) / Math.Max(0.1, total), 0, 1);
        if (_clipT >= s.T1)
        {
            if (_seg + 1 < _segs.Length) { _seg++; EnterSegment(); if (_seg > 0) _peakFired = true; }
            else Begin(ReplayPhase.CoverOut);
        }
    }

    /// <summary>A more important replay waits: the one playing is cut short (checked every step). Returns true when it was.</summary>
    public bool CheckSkip()
    {
        if (Phase != ReplayPhase.Play || _playing is null || Info is { Reel: true }) return false;
        var next = Best();
        if (next is null) return false;
        if (next.Clip.Priority >= 95 || (next.Clip.Priority >= _playing.Clip.Priority + SkipMargin && Progress >= 0.35f)) { Skip(); return true; }
        return false;
    }

    /// <summary>The up to <paramref name="n"/> best moments of the race, one per (kart, kind), at least 3 s apart, in the order to show them (best last).</summary>
    public List<ReplayClip> PickReel(int n = 3)
    {
        var sorted = new List<ReplayClip>(_clips);
        sorted.Sort((a, b) => ReelScore(b).CompareTo(ReelScore(a)));
        var pick = new List<ReplayClip>();
        foreach (var c in sorted)
        {
            bool clash = false;
            foreach (var p in pick)
                if (Math.Abs(p.Event.Time - c.Event.Time) < 3 || (p.Event.Actor == c.Event.Actor && p.Event.Kind == c.Event.Kind)) { clash = true; break; }
            if (clash) continue;
            pick.Add(c);
            if (pick.Count == n) break;
        }
        pick.Reverse();
        return pick;
    }

    public static double ReelScore(ReplayClip c) => c.Priority + (c.Event.Kind is HlKind.Finish or HlKind.PhotoFinish ? 6 : 0) + Math.Min(c.Event.Value, 20) * 0.2;
}
