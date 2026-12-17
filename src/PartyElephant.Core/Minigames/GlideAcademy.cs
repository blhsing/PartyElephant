using System.Numerics;
using PartyElephant.Core.Contracts;

namespace PartyElephant.Core.Minigames;

/// <summary>TV frame for Glide Academy. The flock flies along +Z at z = 0; the tunnel is a circle of radius R in
/// the XY cross-section (Y up); swarms approach from +Z and pass z = 0, where they hit or miss.</summary>
/// <param name="Tm">Seconds since start.</param>
/// <param name="R">Tunnel radius now (m).</param>
/// <param name="V">Forward speed of new swarms (m/s).</param>
/// <param name="Dz">Distance flown (m), for scrolling the tunnel texture.</param>
/// <param name="G">Gliders.</param>
/// <param name="Sw">Swarms between z = -6 and the spawn distance.</param>
/// <param name="Ev">"hit" (lost a life), "out" (last life), "bump", "swarm" (new swarm spawned), "spawn", "quit", "end".</param>
public sealed record GlideFrame(int T, float Tm, float R, float V, float Dz, GlideBird[] G, GlideSwarm[] Sw, FrameEvent[] Ev);

/// <param name="Rl">Bank angle (rad, + = rolling right).</param>
/// <param name="Pt">Pitch (rad, + = nose up).</param>
/// <param name="L">Lives left (0..3).</param>
/// <param name="S">0 flying, 1 blinking (hit, invulnerable), 2 falling, 3 out (hide).</param>
public readonly record struct GlideBird(int Id, float X, float Y, float Z, float Rl, float Pt, int L, int S);

/// <param name="K">0 wall (everything blocked except the gaps), 1 scatter (balls), 2 giant (ball 0 is huge).</param>
/// <param name="Z">Distance ahead of the flock (m); passes the flock at 0.</param>
/// <param name="Ag">Swarm age τ (s).</param>
/// <param name="Ta">Age (s) at which it reaches the flock.</param>
/// <param name="G">Gaps now, flat [x, y, r, ...]; empty for K ≠ 0.</param>
/// <param name="B">Balls now, flat [x, y, r, ...].</param>
/// <param name="M">Motions applied in order (empty = static).</param>
/// <param name="G0">Unmoved gap positions (only when M is not empty) so the renderer can evaluate paths.</param>
/// <param name="B0">Unmoved ball positions (only when M is not empty).</param>
public readonly record struct GlideSwarm(int Id, int K, float Z, float Ag, float Ta, float[] G, float[] B,
    GlideMove[] M, float[] G0, float[] B0);

/// <summary>Motion descriptor; formulas in PROTOCOL "Minigame frames" (glide).</summary>
public readonly record struct GlideMove(string P, float Ph, float W, float A, float B, float D, float Cx, float Cy);

/// <summary>
/// Phone view of Glide Academy (PROTOCOL "Phone views", sent as <c>view</c>): the whole TV scene, compact, for the online
/// landscape view that redraws the TV screen on the phone (web/play/js/glide3d.js) and for the browser TV view (spectator).
/// Refreshed every <see cref="GlideAcademy.ViewEveryTicks"/> ticks (~12 Hz): between refreshes the body is identical, so the
/// server's unchanged-view skip sends it only that often. Integers: centimetres (positions, radii, speed in cm/s), hundredths
/// (angles in centiradians, ages in centiseconds).
/// </summary>
/// <param name="Tk">Sim tick of this sample (the message's own <c>k</c> is the tick it was sent at; not <c>t</c>, the message type).</param>
/// <param name="Me">This phone's player id, or -1 for a spectator view.</param>
/// <param name="R">Tunnel radius (cm).</param>
/// <param name="V">Forward speed (cm/s).</param>
/// <param name="Dz">Distance flown (cm), for scrolling the tunnel.</param>
/// <param name="G">Gliders, 8 ints each: id, x, y, z (cm; z drifts back while falling), roll, pitch (centiradians), lives (0..3),
/// state (0 flying, 1 blinking, 2 falling, 3 out).</param>
/// <param name="Sw">Swarms in the tunnel (<see cref="GlideViewSwarm"/>).</param>
/// <param name="Cam">Camera hint [cx, cy, spread] (cm): centre and spread of the flying flock, as the TV frames it (spread
/// = farthest flying glider from the centre + 1.2 m, at least 1.6 m, at most R + 0.6 m).</param>
/// <param name="Al">Gliders still flying.</param>
/// <param name="Ev">Recent events of the whole flock (each stays 20 ticks, as in the TV frame), null when none.</param>
/// <param name="Ro">Roster (full views only): the participants in the order of <paramref name="G"/>.</param>
/// <param name="R0">Starting tunnel radius (cm), full views only.</param>
/// <param name="Ak">Own-avatar prediction (PROTOCOL "Own-avatar prediction"; null for a spectator): the <c>seq</c> of this player's
/// <c>in</c> packet that tick <paramref name="Tk"/> ran on (0 = none yet).</param>
/// <param name="An">How many ticks in a row, up to and including <paramref name="Tk"/>, the sim ran on that packet.</param>
/// <param name="Mv">This player's glider velocity at <paramref name="Tk"/>: [vx, vy] in cm/s (exact; roll / pitch in
/// <paramref name="G"/> are rounded).</param>
public sealed record GlidePhoneView(int Tk, int Me, int R, int V, int Dz, int[] G, GlideViewSwarm[] Sw, int[] Cam, int Al,
    FrameEvent[]? Ev, GlideViewPlayer[]? Ro = null, int? R0 = null, int? Ak = null, int? An = null, int[]? Mv = null);

/// <summary>A swarm in the phone view: as <see cref="GlideSwarm"/> with integers (cm, centiseconds). <paramref name="G"/> /
/// <paramref name="B"/> are flat [x, y, r, ...]; <paramref name="M"/>, <paramref name="G0"/>, <paramref name="B0"/> only for
/// moving swarms (path telegraphs), null otherwise.</summary>
public sealed record GlideViewSwarm(int Id, int K, int Z, int Ag, int Ta, int[] G, int[] B, GlideMove[]? M = null,
    int[]? G0 = null, int[]? B0 = null);

/// <summary>A participant of the view's roster: player id, slot (colour seat 0..35), name, avatar id, bot.</summary>
public readonly record struct GlideViewPlayer(int Id, int Sl, string N, string A, bool B);

/// <summary>Per-swarm record kept for tests and tuning.</summary>
public sealed record GlideSwarmLog(int Id, int SpawnTick, float DifficultyTime, int Kind, string[] Patterns,
    int Attempts, bool Fallback);

public sealed class GlideAcademy : SimBase
{
    public const string Id = "glide";
    public override MinigameInfo Info { get; } =
        new(Id, "滑翔學園", "Glide Academy", ScreenLayout.Shared, ControlScheme.Tilt, true, 1, 36);

    // ---- tuning ----
    public const int StartLives = 3;
    public const float HitRadius = 0.4f;          // glider hitbox
    public const float BodyRadius = 0.5f;         // glider-glider bump radius
    public const float LatSpeed = 7f;             // m/s at full tilt
    public const float LatResponse = 6f;          // 1/s
    public const float TiltFull = 0.6f;           // |tilt| that already means full steering
    public const int InvulnTicks = 90;            // 1.5 s blink after a hit
    public const float SpeedStart = 16f, SpeedPerSec = 0.25f;
    public const float SpawnZ = 80f;
    public const float IntervalStart = 2.6f, IntervalPerSec = 0.012f, IntervalMin = 1.0f;
    public const float TunnelMin = 2.2f, TunnelTau = 90f;     // R = min + (R0 - min)·e^(−t/τ)
    public const float GapStart = 2.2f, GapPerMin = 0.55f, GapMin = 0.5f;
    public const float GapForgive = 0.2f;         // centre must be this far inside a gap's rim
    public const float CapSeconds = 300f;         // safety: survivors tie
    public const float PracticeDifficultySeconds = 40f;
    public const int FallTicks = 60;
    public const float WarnSeconds = 0.3f;        // "warning" haptic lead time
    // reachability guarantee
    public const float ReachLag = 0.3f;           // s lost to reaction/steering response
    public const float ReachEfficiency = 0.85f;   // fraction of LatSpeed assumed usable
    public const float SafeMargin = 0.15f;        // m of clearance the guaranteed spot keeps
    public const int MaxSpawnAttempts = 5;        // attempts 3+ are static; then a fix-up guarantees a spot

    public static float StartTunnelRadius(int n) => 4f + 0.9f * MathF.Sqrt(Math.Max(1, n));

    /// <summary>Dev/test only: gliders never lose lives (to exercise long runs of the pattern library).</summary>
    public bool Invincible { get; set; }

    public IReadOnlyList<GlideSwarmLog> SwarmLog => _log;

    /// <summary>Dev/test only: a glider's exact position and velocity (the phone's prediction parity test).</summary>
    public (Vector2 Pos, Vector2 Vel) DebugGlider(int playerId) { int i = Index[playerId]; return (_pos[i], _vel[i]); }

    private enum St { Fly, Fall, Out }

    private sealed class Swarm
    {
        public int Id, Kind, SpawnTick, ArriveAge, Age;
        public float V, Z;
        public readonly List<Vector3> BaseGaps = new();   // x, y, r
        public readonly List<Vector3> BaseBalls = new();
        public Vector3[] Gaps = [], Balls = [];           // current
        public readonly List<GlideMotionSpec> Motions = new();
        public bool Resolved;

    }

    private Vector2[] _pos = [], _vel = [];
    private int[] _lives = [], _invuln = [], _stTicks = [];
    private St[] _st = [];
    private float[] _fallY = [], _fallZ = [];
    private readonly List<Swarm> _swarms = new();
    private readonly List<GlideSwarmLog> _log = new();
    private int _nextSwarmId = 1;
    private float _nextSwarmIn;
    private float _r0, _radius, _speed, _dist;
    private readonly SpatialHash _hash = new(BodyRadius * 2.5f);
    private readonly List<(int A, int B)> _pairs = new();
    // bot memory
    private int[] _botSwarm = [];
    private Vector2[] _botErr = [], _botHome = [];
    private int[] _botPick = [];
    private Vector2[] _botTarget = [];
    private int[] _botTargetTick = [];
    private int[] _warnedSwarm = [];
    private bool[] _botDaze = [];

    // ---------- judged on the phone's own picture (online own-glider prediction) ----------
    // The online phone flies its own glider at once on its tilt and draws the swarms on that glider's clock; the sim runs the player's
    // packets a round trip later, with jitter, and not at all while the link stalls, so the two positions differ (tens of cm, metres
    // in a stall). A phone that reports what it draws (ReportView: the drawn swarm tick and its drawn glider, with every `in`) is
    // judged on that picture: a hit only when the phone showed contact. Docs: PROTOCOL "Own-avatar prediction", Glide.
    /// <summary>A player whose phone reported within this many ticks (10 s: through a stall) is judged on its picture (else at once on the sim's position).</summary>
    public const int ReportFreshTicks = 600;
    /// <summary>Longest wait for the picture of a judged tick (a stalled link): then the sim's own position decides.</summary>
    public const int ReportWaitTicks = 240;
    /// <summary>A drawn position further out than the tunnel wall plus this (m) is not believed (garbage): the sim's position decides.</summary>
    public const float ReportWallSlack = 0.5f;

    private sealed class PendingHit { public int T, SwarmId, Kind; public Vector3[] Gaps = [], Balls = []; public Vector2 Srv; }
    private List<(float T, Vector2 P)>[] _reports = [];
    private List<PendingHit>[] _pending = [];
    private int[] _reportAt = [], _invulnUntil = [];

    /// <summary>
    /// What a player's phone drew: its own glider at (<paramref name="x"/>, <paramref name="y"/>) (m, sim axes) while it drew the swarms
    /// at sim tick <paramref name="tick"/> (fractional). Ignored for bots and unknown ids; older ticks than the last report are dropped.
    /// </summary>
    public void ReportView(int playerId, float tick, float x, float y)
    {
        if (!Index.TryGetValue(playerId, out int i) || P[i].IsBot || !float.IsFinite(tick) || !float.IsFinite(x) || !float.IsFinite(y)) return;
        var l = _reports[i];
        if (l.Count > 0 && tick <= l[^1].T)
        {
            if (tick > l[^1].T - 600) return;               // out of order, or the clock eased back a little
            l.Clear();                                       // the phone's clock started over
        }
        l.Add((tick, new Vector2(x, y)));
        if (l.Count > 400) l.RemoveRange(0, l.Count - 400);
        _reportAt[i] = TickNo;
    }

    private bool Reporting(int i) => TickNo - _reportAt[i] <= ReportFreshTicks;

    /// <summary>The drawn glider at tick <paramref name="t"/> (interpolated between reports); null and <paramref name="waiting"/>
    /// while no report at or after it has come; null when the reports start after it.</summary>
    private Vector2? Drawn(int i, int t, out bool waiting)
    {
        var l = _reports[i];
        waiting = l.Count == 0 || l[^1].T < t;
        if (waiting || l[0].T > t) return null;
        int k = l.Count - 1;
        while (k > 0 && l[k - 1].T >= t) k--;
        if (k == 0) return l[0].P;
        var (ta, pa) = l[k - 1]; var (tb, pb) = l[k];
        if (tb - ta > 6) return pb;                          // the picture jumped past t (a clock re-sync): the first frame after it
        float u = tb > ta ? (t - ta) / (tb - ta) : 1f;
        return Vector2.Lerp(pa, pb, Math.Clamp(u, 0f, 1f));
    }

    /// <summary>Judges the waiting hits whose picture has come (or waited long enough), in order.</summary>
    private void JudgePending()
    {
        for (int i = 0; i < N; i++)
        {
            var pl = _pending[i];
            while (pl.Count > 0)
            {
                if (!Flying(i)) { pl.Clear(); break; }
                var p = pl[0];
                Vector2? d = Drawn(i, p.T, out bool waiting);
                if (waiting && TickNo - p.T < ReportWaitTicks) break;
                pl.RemoveAt(0);
                if (p.T < _invulnUntil[i]) continue;
                Vector2 at = d is { } v && v.Length() <= RadiusAtTick(p.T) - BodyRadius + ReportWallSlack ? v : p.Srv;
                long ob = HitBy(p.Kind, p.SwarmId, p.Gaps, p.Balls, at);
                if (ob >= 0) ApplyHit(i, ob);
            }
        }
    }

    public int AliveCount { get { int a = 0; for (int i = 0; i < N; i++) if (Flying(i)) a++; return a; } }

    protected override void OnStart()
    {
        _pos = new Vector2[N]; _vel = new Vector2[N];
        _lives = Enumerable.Repeat(StartLives, N).ToArray();
        _invuln = new int[N]; _stTicks = new int[N]; _st = new St[N]; _fallY = new float[N]; _fallZ = new float[N];
        _botSwarm = new int[N]; _botErr = new Vector2[N]; _botHome = new Vector2[N]; _botPick = new int[N];
        _botTarget = new Vector2[N]; _botTargetTick = new int[N];
        _warnedSwarm = new int[N];
        _botDaze = new bool[N];
        _reports = Enumerable.Range(0, N).Select(_ => new List<(float, Vector2)>()).ToArray();
        _pending = Enumerable.Range(0, N).Select(_ => new List<PendingHit>()).ToArray();
        _reportAt = Enumerable.Repeat(int.MinValue / 2, N).ToArray();
        _invulnUntil = new int[N];
        _swarms.Clear();
        _log.Clear();
        _nextSwarmId = 1;
        _r0 = StartTunnelRadius(N);
        _radius = _r0;
        _speed = SpeedStart;
        _dist = 0;
        _nextSwarmIn = 2.5f;
        float golden = MathF.PI * (3 - MathF.Sqrt(5));
        for (int i = 0; i < N; i++)
        {
            float r = N == 1 ? 0 : MathF.Sqrt((i + 0.5f) / N) * _r0 * 0.7f;
            _pos[i] = new Vector2(MathF.Cos(i * golden), MathF.Sin(i * golden)) * r;
            _botHome[i] = _pos[i] * 0.6f;
        }
    }

    private bool Flying(int i) => !Gone[i] && _st[i] == St.Fly;

    private float DifficultyAt(int tick) => Practice ? MathF.Min(tick * Dt, PracticeDifficultySeconds) : tick * Dt;
    private float RadiusAtTick(int tick) => TunnelMin + (_r0 - TunnelMin) * MathF.Exp(-DifficultyAt(tick) / TunnelTau);

    protected override void OnTick(PlayerInput[] inputs)
    {
        float t = DifficultyAt(TickNo);
        _radius = RadiusAtTick(TickNo);
        _speed = SpeedStart + SpeedPerSec * t;
        _dist += _speed * Dt;

        // steering
        float k = 1 - MathF.Exp(-LatResponse * Dt);
        for (int i = 0; i < N; i++)
        {
            if (_invuln[i] > 0) _invuln[i]--;
            if (!Flying(i)) continue;
            var tilt = new Vector2(inputs[i].TiltX, inputs[i].TiltY) / TiltFull;
            tilt = ClampLen(tilt, 1f);
            _vel[i] += (tilt * LatSpeed - _vel[i]) * k;
            _pos[i] += _vel[i] * Dt;
        }

        // soft bumps between gliders
        _hash.Clear();
        for (int i = 0; i < N; i++) if (Flying(i)) _hash.Insert(i, _pos[i]);
        _hash.Pairs(_pairs);
        foreach (var (a, b) in _pairs)
        {
            Vector2 d = _pos[b] - _pos[a];
            float dist = d.Length(), min = BodyRadius * 2;
            if (dist >= min) continue;
            Vector2 n = dist > 1e-5f ? d / dist : Vector2.UnitX;
            Vector2 push = n * (min - dist) * 0.5f;
            _pos[a] -= push; _pos[b] += push;
            float vn = Vector2.Dot(_vel[a] - _vel[b], n);
            if (vn > 0) { _vel[a] -= n * vn * 0.5f; _vel[b] += n * vn * 0.5f; if (vn > 3f) Emit("bump", a); }
        }

        // tunnel wall
        for (int i = 0; i < N; i++)
        {
            if (!Flying(i)) continue;
            float lim = MathF.Max(0.1f, _radius - BodyRadius);
            float l = _pos[i].Length();
            if (l > lim)
            {
                _pos[i] *= lim / l;
                Vector2 n = _pos[i] / lim;
                float vn = Vector2.Dot(_vel[i], n);
                if (vn > 0) _vel[i] -= n * vn;
            }
        }

        // swarms
        _nextSwarmIn -= Dt;
        if (_nextSwarmIn <= 0)
        {
            SpawnSwarm(t);
            _nextSwarmIn += MathF.Max(IntervalMin, IntervalStart - IntervalPerSec * t);
        }
        foreach (var s in _swarms)
        {
            s.Age = TickNo - s.SpawnTick;
            s.Z = SpawnZ - s.Age * s.V * Dt;
            Eval(s, s.Age, _radius, s.Gaps, s.Balls);
            if (!s.Resolved && s.Age >= s.ArriveAge) { s.Resolved = true; Resolve(s); }
        }
        _swarms.RemoveAll(s => s.Z < -6f);
        JudgePending();

        // falling / respawn
        for (int i = 0; i < N; i++)
        {
            if (Gone[i] || _st[i] == St.Fly) continue;
            _stTicks[i]++;
            if (_st[i] == St.Fall)
            {
                _fallY[i] -= (2f + 12f * _stTicks[i] * Dt) * Dt;
                _fallZ[i] -= _speed * 0.5f * Dt;
                if (_stTicks[i] >= FallTicks) _st[i] = St.Out;
            }
            if (Practice && _stTicks[i] >= RespawnTicks)
            {
                _st[i] = St.Fly; _stTicks[i] = 0; _lives[i] = StartLives; _invuln[i] = InvulnTicks; _invulnUntil[i] = TickNo + InvulnTicks;
                _pos[i] = _botHome[i]; _vel[i] = Vector2.Zero; _fallY[i] = 0; _fallZ[i] = 0;
                Emit("spawn", i);
            }
        }

        // "warning" haptic ~0.3 s before a swarm would hit a glider where it is now
        foreach (var s in _swarms)
        {
            if (s.Resolved || (s.ArriveAge - s.Age) * Dt > WarnSeconds) continue;
            var (ag, ab) = ArrivalElements(s);
            for (int i = 0; i < N; i++)
            {
                if (!Flying(i) || _invuln[i] > 0 || _warnedSwarm[i] == s.Id) continue;
                if (HitBy(s, ag, ab, _pos[i]) >= 0) { _warnedSwarm[i] = s.Id; Haptic(i, Haptics.Warning, 0.7f, buzz: false); }
            }
        }

        if (!Practice) CheckEnd();
    }

    private Vector2 Centroid()
    {
        Vector2 c = Vector2.Zero; int n = 0;
        for (int i = 0; i < N; i++) if (Flying(i)) { c += _pos[i]; n++; }
        return n > 0 ? c / n : Vector2.Zero;
    }

    // ---------- swarm positions ----------

    /// <summary>Element positions at swarm age <paramref name="ageTicks"/> in a tunnel of radius R.</summary>
    private static void Eval(Swarm s, float ageTicks, float R, Vector3[] gaps, Vector3[] balls)
    {
        float tau = ageTicks * Dt, arrive = s.ArriveAge * Dt;
        for (int k = 0; k < s.BaseGaps.Count; k++)
        {
            var b = s.BaseGaps[k];
            Vector2 bp = new(b.X, b.Y), p = bp; float r = b.Z;
            foreach (var m in s.Motions)
                if (!GlideMotion.IsGiantOnly(m.P)) p = GlideMotion.Apply(m, k, bp, p, ref r, tau, arrive);
            p = ClampLen(p, MathF.Max(0, R - 0.6f * r));
            gaps[k] = new Vector3(p, r);
        }
        for (int k = 0; k < s.BaseBalls.Count; k++)
        {
            var b = s.BaseBalls[k];
            Vector2 bp = new(b.X, b.Y), p = bp; float r = b.Z;
            bool giant = s.Kind == 2 && k == 0;
            foreach (var m in s.Motions)
            {
                if (s.Kind == 2 && GlideMotion.IsGiantOnly(m.P) != giant) continue;

                p = GlideMotion.Apply(m, k, bp, p, ref r, tau, arrive);
            }
            p = ClampLen(p, R);
            balls[k] = new Vector3(p, r);
        }
    }

    /// <summary>Positions at the moment the swarm reaches the flock.</summary>
    private (Vector3[] Gaps, Vector3[] Balls) ArrivalElements(Swarm s)
    {
        var g = new Vector3[s.BaseGaps.Count]; var b = new Vector3[s.BaseBalls.Count];
        Eval(s, s.ArriveAge, RadiusAtTick(s.SpawnTick + s.ArriveAge), g, b);
        return (g, b);
    }

    // ---------- spawning ----------

    private void SpawnSwarm(float t)
    {
        Swarm s = null!;
        List<int> failing = new();
        int attempt;
        for (attempt = 0; attempt < MaxSpawnAttempts; attempt++)
        {
            s = Generate(t, withMotion: attempt < 3);
            if (Reachable(s, failing)) break;
        }
        bool fallback = attempt >= MaxSpawnAttempts;
        if (fallback) FixUp(s, failing);
        _nextSwarmId++;
        s.Gaps = new Vector3[s.BaseGaps.Count];
        s.Balls = new Vector3[s.BaseBalls.Count];
        Eval(s, 0, _radius, s.Gaps, s.Balls);
        _swarms.Add(s);
        _log.Add(new GlideSwarmLog(s.Id, s.SpawnTick, t, s.Kind,
            s.Motions.Select(m => GlideMotion.Name(m.P)).ToArray(), Math.Min(attempt + 1, MaxSpawnAttempts), fallback));
        Emit("swarm");
    }

    private Swarm Generate(float t, bool withMotion)
    {
        float d = t / 60f;
        int alive = Math.Max(1, AliveCount);
        var s = new Swarm { Id = _nextSwarmId, SpawnTick = TickNo, V = _speed, Z = SpawnZ };
        s.ArriveAge = (int)MathF.Ceiling(SpawnZ / (s.V * Dt));
        double roll = Rng.NextDouble();
        s.Kind = t < 6f ? 1 : roll < 0.45 ? 0 : roll < 0.8 ? 1 : 2;
        float R = _radius;
        switch (s.Kind)
        {
            case 0:
            {
                float g = MathF.Max(GapMin, MathF.Min(GapStart - GapPerMin * d, R * 0.6f));
                int capacity = Math.Max(1, (int)(0.7f * (g / BodyRadius) * (g / BodyRadius)));
                int count = Math.Clamp((alive + capacity - 1) / capacity + Rng.Next(2), 1, 7);
                if (d > 1.5f && count > 1 && Rng.NextDouble() < 0.4) count--;
                for (int k = 0; k < count; k++)
                {
                    Vector2 best = Vector2.Zero; float bestSep = -1;
                    for (int tries = 0; tries < 10; tries++)
                    {
                        Vector2 c = RandomInDisk(MathF.Max(0, R - g));
                        float sep = float.MaxValue;
                        foreach (var o in s.BaseGaps) sep = MathF.Min(sep, Vector2.Distance(c, new Vector2(o.X, o.Y)) - o.Z - g);
                        if (sep > bestSep) { bestSep = sep; best = c; }
                        if (sep > 0.3f) break;
                    }
                    s.BaseGaps.Add(new Vector3(best, g));
                }
                break;
            }
            case 1:
            {
                int m = Math.Min(28, (int)MathF.Round(6 + 8 * d + alive * 0.2f));
                float rMin = 0.55f + 0.1f * MathF.Min(d, 2), rMax = 0.95f + 0.15f * MathF.Min(d, 2);
                for (int k = 0; k < m; k++)
                {
                    float r = rMin + (float)Rng.NextDouble() * (rMax - rMin);
                    s.BaseBalls.Add(new Vector3(RandomInDisk(R), r));
                }
                break;
            }
            default:
            {
                float gr = R * (0.45f + 0.15f * (float)Rng.NextDouble());
                s.BaseBalls.Add(new Vector3(RandomInDisk(MathF.Max(0, R - gr * 0.6f)), gr));
                int m = Math.Min(14, (int)MathF.Round(2 + 4 * d + alive * 0.08f));
                for (int k = 0; k < m; k++) s.BaseBalls.Add(new Vector3(RandomInDisk(R), 0.6f + 0.3f * (float)Rng.NextDouble()));
                break;
            }
        }
        if (withMotion && t >= GlideMotion.FirstMotionSeconds) AddMotions(s, t, R);

        return s;
    }

    private void AddMotions(Swarm s, float t, float R)
    {
        float pMove = Math.Clamp(0.35f + (t - GlideMotion.FirstMotionSeconds) / 50f, 0, 0.95f);
        float pCombo = t < GlideMotion.ComboSeconds ? 0 : Math.Clamp((t - GlideMotion.ComboSeconds) / 70f, 0, 0.6f);
        float scale = 1 + Math.Clamp((t - GlideMotion.FirstMotionSeconds) / 80f, 0, 1.5f);
        float cap = LatSpeed * GlideMotion.SpeedCapFraction;
        var pool = (s.Kind == 0 ? GlideMotion.ForWall : GlideMotion.ForBalls).Where(p => GlideMotion.Unlock[p] <= t).ToList();
        if (s.Kind == 2)
        {
            var giant = GlideMotion.GiantOnly.Where(p => GlideMotion.Unlock[p] <= t).ToList();
            if (giant.Count > 0 && Rng.NextDouble() < pMove)
            {
                var gm = GlideMotion.Make(Pick(giant, t), Rng, R, scale, cap);
                if (gm.P == GlidePattern.Seek) gm = gm with { C = Centroid() };   // chase the flock's centre (slowly)
                s.Motions.Add(gm);
            }
            if (pool.Count > 0 && Rng.NextDouble() < pMove * 0.5f) s.Motions.Add(GlideMotion.Make(Pick(pool, t), Rng, R, scale, cap));
            return;
        }
        if (pool.Count == 0 || Rng.NextDouble() >= pMove) return;
        bool combo = Rng.NextDouble() < pCombo;
        var first = Pick(pool, t);
        s.Motions.Add(GlideMotion.Make(first, Rng, R, scale, combo ? cap * 0.6f : cap));
        if (combo)
        {
            pool.Remove(first);
            if (pool.Count > 0) s.Motions.Add(GlideMotion.Make(Pick(pool, t), Rng, R, scale, cap * 0.6f));
        }
    }

    /// <summary>Weighted pick that favours patterns unlocked in the last 15 s (so each stage shows off its new ones).</summary>
    private GlidePattern Pick(List<GlidePattern> pool, float t)
    {
        float total = 0;
        foreach (var p in pool) total += GlideMotion.Unlock[p] >= t - 15 ? 2.5f : 1f;
        double r = Rng.NextDouble() * total;
        foreach (var p in pool)
        {
            r -= GlideMotion.Unlock[p] >= t - 15 ? 2.5f : 1f;
            if (r <= 0) return p;
        }
        return pool[^1];
    }

    private Vector2 RandomInDisk(float r)
    {
        float a = (float)(Rng.NextDouble() * MathF.Tau), d = r * MathF.Sqrt((float)Rng.NextDouble());
        return new Vector2(MathF.Cos(a), MathF.Sin(a)) * d;
    }

    /// <summary>How far a glider can travel before the swarm arrives (lag and efficiency included).</summary>
    public static float ReachDistance(float arriveSeconds) =>
        LatSpeed * MathF.Max(0, arriveSeconds - ReachLag) * ReachEfficiency;

    /// <summary>
    /// True when every flying glider can reach, from where it is now and within <see cref="ReachDistance"/>, a spot
    /// that is clear at the arrival tick (with <see cref="SafeMargin"/>). All patterns are analytic in swarm age, so
    /// this is exact (seek giants head for the flock centroid measured at spawn).
    /// </summary>
    private bool Reachable(Swarm s, List<int> failing)
    {
        failing.Clear();
        float rArr = RadiusAtTick(s.SpawnTick + s.ArriveAge);
        float lim = MathF.Max(0.1f, rArr - BodyRadius);
        float reach = ReachDistance(s.ArriveAge * Dt);
        var gaps = new Vector3[s.BaseGaps.Count]; var balls = new Vector3[s.BaseBalls.Count];
        Eval(s, s.ArriveAge, rArr, gaps, balls);



        List<Vector2>? grid = null;
        if (s.Kind != 0)
        {
            grid = new List<Vector2>();
            const float step = 0.4f;
            for (float x = -lim; x <= lim; x += step)
                for (float y = -lim; y <= lim; y += step)
                {
                    var q = new Vector2(x, y);
                    if (q.Length() <= lim && ClearOfBalls(balls, q)) grid.Add(q);
                }
        }
        for (int i = 0; i < N; i++)
        {
            if (!Flying(i)) continue;
            Vector2 p = ClampLen(_pos[i], lim);
            bool ok = false;

            if (s.Kind == 0)
            {
                foreach (var g in gaps)
                {
                    float inner = g.Z - GapForgive - SafeMargin;
                    if (inner <= 0) continue;
                    Vector2 c = new(g.X, g.Y);
                    Vector2 q = c + ClampLen(p - c, inner);
                    if (q.Length() > lim) q = ClampLen(q, lim);
                    if (Vector2.Distance(q, c) > inner) continue;
                    if (Vector2.Distance(q, p) <= reach) { ok = true; break; }
                }
            }
            else
            {
                if (ClearOfBalls(balls, p)) ok = true;
                else
                    foreach (var q in grid!)
                        if (Vector2.DistanceSquared(q, p) <= reach * reach) { ok = true; break; }
            }
            if (!ok) failing.Add(i);
        }
        return failing.Count == 0;
    }

    private static bool ClearOfBalls(Vector3[] balls, Vector2 q)
    {
        foreach (var b in balls)
            if (Vector2.Distance(q, new Vector2(b.X, b.Y)) < b.Z + HitRadius + SafeMargin) return false;
        return true;
    }

    /// <summary>Last resort (static swarm): open a gap at / clear the balls around every glider that had no spot.</summary>
    private void FixUp(Swarm s, List<int> failing)
    {
        s.Motions.Clear();
        float rArr = RadiusAtTick(s.SpawnTick + s.ArriveAge);
        float lim = MathF.Max(0.1f, rArr - BodyRadius);
        if (s.Kind == 0)
        {
            float g = MathF.Max(GapMin, GapForgive + SafeMargin + 0.35f);
            foreach (int i in failing)
                s.BaseGaps.Add(new Vector3(ClampLen(ClampLen(_pos[i], lim), MathF.Max(0, rArr - 0.6f * g)), g));
        }
        else
        {
            // judge by where the (now static) balls will be at arrival, after clamping into the narrower tunnel
            var gaps = new Vector3[s.BaseGaps.Count]; var balls = new Vector3[s.BaseBalls.Count];
            Eval(s, s.ArriveAge, rArr, gaps, balls);
            var drop = new HashSet<int>();
            foreach (int i in failing)
            {
                Vector2 p = ClampLen(_pos[i], lim);
                for (int k = 0; k < balls.Length; k++)
                    if (Vector2.Distance(p, new Vector2(balls[k].X, balls[k].Y)) < balls[k].Z + HitRadius + SafeMargin + 0.05f)
                        drop.Add(k);
            }
            for (int k = s.BaseBalls.Count - 1; k >= 0; k--) if (drop.Contains(k)) s.BaseBalls.RemoveAt(k);
        }
        if (s.Kind == 2 && (s.BaseBalls.Count == 0 || s.BaseBalls[0].Z < 1.5f)) s.Kind = 1;   // giant was removed
    }

    // ---------- hits ----------

    /// <summary>Obstacle hitting a glider at this position, or -1. Ids: wall = swarm·100, ball k = swarm·100 + 1 + k.</summary>
    private static long HitBy(Swarm s, Vector3[] gaps, Vector3[] balls, Vector2 p) => HitBy(s.Kind, s.Id, gaps, balls, p);

    private static long HitBy(int kind, int id, Vector3[] gaps, Vector3[] balls, Vector2 p)
    {
        if (kind == 0)
        {
            bool inGap = false;
            foreach (var g in gaps)
                if (Vector2.Distance(p, new Vector2(g.X, g.Y)) <= g.Z - GapForgive) { inGap = true; break; }
            if (!inGap) return id * 100L;
        }
        for (int k = 0; k < balls.Length; k++)
        {
            var b = balls[k];
            if (Vector2.Distance(p, new Vector2(b.X, b.Y)) < b.Z + HitRadius) return id * 100L + 1 + k;
        }
        return -1;
    }

    private void Resolve(Swarm s)
    {
        for (int i = 0; i < N; i++)
        {
            if (!Flying(i) || _invuln[i] > 0) continue;
            if (Reporting(i))
            {
                // judged on the phone's picture of this tick (JudgePending, this tick or once it has come)
                _pending[i].Add(new PendingHit { T = TickNo, SwarmId = s.Id, Kind = s.Kind, Gaps = (Vector3[])s.Gaps.Clone(), Balls = (Vector3[])s.Balls.Clone(), Srv = _pos[i] });
                continue;
            }
            long ob = HitBy(s, s.Gaps, s.Balls, _pos[i]);
            if (ob >= 0) ApplyHit(i, ob);
        }
    }

    private void ApplyHit(int i, long ob)
    {
        _invulnUntil[i] = TickNo + InvulnTicks;
        if (Invincible) { _invuln[i] = InvulnTicks; Emit("hit", i); return; }
        _lives[i]--;
        if (_lives[i] <= 0)
        {
            _st[i] = St.Fall; _stTicks[i] = 0; _fallY[i] = 0; _fallZ[i] = 0;
            MarkOut(i, ob);
            Emit("out", i);
            Haptic(i, Haptics.Out);
        }
        else
        {
            _invuln[i] = InvulnTicks;
            Emit("hit", i);
            Haptic(i, Haptics.Hit);
        }
    }

    protected override void OnQuit(int i)
    {
        if (_st[i] == St.Fly) _st[i] = St.Out;
    }

    protected override void CheckEnd()
    {
        if (Practice) return;
        int alive = AliveCount;
        if (alive == 0 || (N >= 2 && alive <= 1) || TickNo * Dt >= CapSeconds) FinishByElimination();
    }

    // ---------- display / phone ----------

    public override object Snapshot()
    {
        var g = new GlideBird[N];
        for (int i = 0; i < N; i++)
        {
            int s = _st[i] == St.Fall ? 2 : Gone[i] || _st[i] == St.Out ? 3 : _invuln[i] > 0 ? 1 : 0;
            float roll = Math.Clamp(_vel[i].X / LatSpeed, -1, 1) * 0.7f, pitch = Math.Clamp(_vel[i].Y / LatSpeed, -1, 1) * 0.5f;
            g[i] = new GlideBird(P[i].PlayerId, R2(_pos[i].X), R2(_pos[i].Y + _fallY[i]), R2(_fallZ[i]), R2(roll), R2(pitch),
                Math.Max(0, _lives[i]), s);
        }
        var sw = new GlideSwarm[_swarms.Count];
        for (int k = 0; k < _swarms.Count; k++)
        {
            var s = _swarms[k];
            bool moving = s.Motions.Count > 0;
            var m = s.Motions.Select(x => new GlideMove(GlideMotion.Name(x.P), R3(x.Ph), R3(x.W), R3(x.A), R3(x.B), R3(x.D),
                R2(x.C.X), R2(x.C.Y))).ToArray();
            sw[k] = new GlideSwarm(s.Id, s.Kind, R2(s.Z), R2(s.Age * Dt), R2(s.ArriveAge * Dt), Flat(s.Gaps), Flat(s.Balls), m,
                moving ? Flat(s.BaseGaps) : [], moving ? Flat(s.BaseBalls) : []);
        }
        return new GlideFrame(TickNo, R2(TickNo * Dt), R2(_radius), R2(_speed), MathF.Round(_dist), g, sw, RecentEvents());
    }

    private static float[] Flat(IReadOnlyList<Vector3> l)
    {
        var a = new float[l.Count * 3];
        for (int k = 0; k < l.Count; k++) { a[k * 3] = R2(l[k].X); a[k * 3 + 1] = R2(l[k].Y); a[k * 3 + 2] = R2(l[k].Z); }
        return a;
    }

    // ---------- phone view (online landscape view, browser TV view) ----------

    /// <summary>
    /// Whether <see cref="PhoneView"/> sends anything (process-wide, default off): only the online service turns it on, so the party
    /// laptop keeps its Glide phones as they are (the plain tilt controller, no 3D stream on the hotspot Wi-Fi).
    /// </summary>
    public static bool PhoneViewEnabled { get; set; }
    /// <summary>Per-instance override of <see cref="PhoneViewEnabled"/> (tests, tools); null = follow the process-wide switch.</summary>
    public bool? PhoneViews { get; set; }

    /// <summary>The phone view is recomputed this often (5 ticks: 12 Hz); in between the same body is returned.</summary>
    public const int ViewEveryTicks = 5;
    private int _viewTick = -1, _viewR, _viewV, _viewDz;
    private int[] _viewG = [];
    private GlideViewSwarm[] _viewSw = [];
    private int[] _viewCam = [];
    private int _viewAl;
    private FrameEvent[]? _viewEv;
    private int[] _viewAk = [], _viewAn = [], _viewMv = [];   // per player: applied input seq / run, velocity (cm/s) at _viewTick

    private static int Cm(float v) => (int)MathF.Round(v * 100f);
    private static int[] CmFlat(IReadOnlyList<Vector3> l)
    {
        var a = new int[l.Count * 3];
        for (int k = 0; k < l.Count; k++) { a[k * 3] = Cm(l[k].X); a[k * 3 + 1] = Cm(l[k].Y); a[k * 3 + 2] = Cm(l[k].Z); }
        return a;
    }

    /// <summary>Recomputes the shared part of the phone view at most once per <see cref="ViewEveryTicks"/> ticks.</summary>
    private void RefreshView()
    {
        if (_viewTick >= 0 && TickNo >= _viewTick && TickNo - _viewTick < ViewEveryTicks && _viewG.Length == N * 8) return;
        _viewTick = TickNo;
        _viewR = Cm(_radius); _viewV = Cm(_speed); _viewDz = (int)MathF.Round(_dist * 100f);
        var g = new int[N * 8];
        int alive = 0;
        Vector2 c = Vector2.Zero;
        if (_viewAk.Length != N) { _viewAk = new int[N]; _viewAn = new int[N]; _viewMv = new int[N * 2]; }
        for (int i = 0; i < N; i++)
        {
            _viewAk[i] = AppliedSeq(i); _viewAn[i] = AppliedRun(i);
            _viewMv[i * 2] = Cm(_vel[i].X); _viewMv[i * 2 + 1] = Cm(_vel[i].Y);
            int s = _st[i] == St.Fall ? 2 : Gone[i] || _st[i] == St.Out ? 3 : _invuln[i] > 0 ? 1 : 0;
            float roll = Math.Clamp(_vel[i].X / LatSpeed, -1, 1) * 0.7f, pitch = Math.Clamp(_vel[i].Y / LatSpeed, -1, 1) * 0.5f;
            int o = i * 8;
            g[o] = P[i].PlayerId; g[o + 1] = Cm(_pos[i].X); g[o + 2] = Cm(_pos[i].Y + _fallY[i]); g[o + 3] = Cm(_fallZ[i]);
            g[o + 4] = Cm(roll); g[o + 5] = Cm(pitch); g[o + 6] = Math.Max(0, _lives[i]); g[o + 7] = s;
            if (Flying(i)) { alive++; c += _pos[i]; }
        }
        if (alive > 0) c /= alive;
        float spread = 1.6f;
        for (int i = 0; i < N; i++) if (Flying(i)) spread = MathF.Max(spread, Vector2.Distance(_pos[i], c) + 1.2f);
        spread = MathF.Min(spread, _radius + 0.6f);
        var sw = new GlideViewSwarm[_swarms.Count];
        for (int k = 0; k < _swarms.Count; k++)
        {
            var s = _swarms[k];
            bool moving = s.Motions.Count > 0;
            sw[k] = new GlideViewSwarm(s.Id, s.Kind, Cm(s.Z), Cm(s.Age * Dt), Cm(s.ArriveAge * Dt), CmFlat(s.Gaps), CmFlat(s.Balls),
                moving ? s.Motions.Select(x => new GlideMove(GlideMotion.Name(x.P), R3(x.Ph), R3(x.W), R3(x.A), R3(x.B), R3(x.D),
                    R2(x.C.X), R2(x.C.Y))).ToArray() : null,
                moving && s.Kind == 0 ? CmFlat(s.BaseGaps) : null, moving && s.Kind != 0 ? CmFlat(s.BaseBalls) : null);
        }
        _viewG = g;
        _viewSw = sw;
        _viewCam = [Cm(c.X), Cm(c.Y), Cm(spread)];
        _viewAl = alive;
        var ev = RecentEvents();
        _viewEv = ev.Length > 0 ? ev : null;
    }

    /// <summary>
    /// The whole scene for the phone's landscape Glide view (<see cref="GlidePhoneView"/>; the TV frame, compact). A player id that is not
    /// in this round (or -1) gets the spectator view (<c>Me</c> = -1) for the browser TV view. <paramref name="full"/> adds the roster.
    /// Null unless the view is switched on (<see cref="PhoneViewEnabled"/>, <see cref="PhoneViews"/>).
    /// </summary>
    public override object? PhoneView(int playerId, bool full)
    {
        if (N == 0 || !(PhoneViews ?? PhoneViewEnabled)) return null;
        RefreshView();
        int me = Index.TryGetValue(playerId, out int mi) ? playerId : -1;
        GlideViewPlayer[]? ro = full ? P.Select(p => new GlideViewPlayer(p.PlayerId, p.Slot, p.Name, p.AvatarId, p.IsBot)).ToArray() : null;
        return new GlidePhoneView(_viewTick, me, _viewR, _viewV, _viewDz, _viewG, _viewSw, _viewCam,
            _viewAl, _viewEv, ro, full ? Cm(_r0) : null,
            me >= 0 ? _viewAk[mi] : null, me >= 0 ? _viewAn[mi] : null, me >= 0 ? [_viewMv[mi * 2], _viewMv[mi * 2 + 1]] : null);
    }

    public override PhoneFeedback PhoneFeedback(int playerId)
    {
        if (!Index.TryGetValue(playerId, out int i)) return new PhoneFeedback("spectate");
        if (Gone[i]) return new PhoneFeedback("out");
        bool won = IsFinished && Results.Any(r => r.PlayerId == playerId && r.Place == 1);
        string state = won ? "won" : _st[i] != St.Fly ? (Practice ? "respawn" : "out") : _invuln[i] > 0 ? "hit" : "flying";
        string hint = _st[i] != St.Fly ? (Practice ? "mg.common.respawning" : "mg.common.watch") : "mg.glide.hint";
        return Feedback(i, state, null, Math.Max(0, _lives[i]), hint);
    }

    // ---------- bots ----------

    private const float EasyK = 0.15f, NormalK = 0.2f, HardK = 0.52f;   // evenly spaced average game lengths (~35 / 60 / 84 / 109 s with 8 same-level bots)
    private static float GlideSkillScale(BotSkill level) => level switch { BotSkill.Easy => EasyK, BotSkill.Normal => NormalK, BotSkill.Hard => HardK, _ => 1f };

    public override PlayerInput BotInput(int playerId, Random rng, BotSkill level)
    {
        if (!Index.TryGetValue(playerId, out int i) || !Flying(i)) return PlayerInput.Idle;
        // Glide bots fly too well at the lower levels: scale their skill down (Expert unchanged)
        float skill = SkillFor(i, level) * GlideSkillScale(level);
        Vector2 p = _pos[i];
        float react = (level == BotSkill.Easy ? 0.5f : 0.9f) + 2.4f * skill;            // seconds of warning the bot uses
        Swarm? next = null;
        foreach (var s in _swarms)
            if (!s.Resolved && s.Age < s.ArriveAge && (next == null || s.ArriveAge - s.Age < next.ArriveAge - next.Age)) next = s;

        Vector2 target = _botHome[i] * MathF.Min(1, _radius / _r0);
        if (next != null && (next.ArriveAge - next.Age) * Dt <= react)
        {
            if (_botSwarm[i] != next.Id)
            {
                _botSwarm[i] = next.Id;
                _botErr[i] = new Vector2(Gauss(rng), Gauss(rng)) * ((level == BotSkill.Expert ? 0.04f : 0.08f) + 0.55f * (1 - skill)) * (level == BotSkill.Easy ? 1.6f : 1f);
                _botPick[i] = rng.Next(1000);
                _botTargetTick[i] = int.MinValue / 2;
                // Easy bots now and then simply don't notice a swarm coming
                _botDaze[i] = level == BotSkill.Easy && rng.NextDouble() < 0.3;
            }
            if (_botDaze[i]) { /* keeps cruising toward home */ }
            else if (TickNo - _botTargetTick[i] >= (level == BotSkill.Expert ? 3 : 6))   // re-plan 10–20x per second
            {
                // good bots read moving patterns ahead to the arrival moment; weak bots partly trust what they see now
                float w = Math.Clamp(0.25f + skill, 0, 1);
                float evalAge = next.Age + w * (next.ArriveAge - next.Age);
                var gaps = new Vector3[next.BaseGaps.Count]; var balls = new Vector3[next.BaseBalls.Count];
                Eval(next, evalAge, RadiusAtTick(next.SpawnTick + (int)evalAge), gaps, balls);
                _botTarget[i] = PickSpot(next.Kind, gaps, balls, p, i);
                _botTargetTick[i] = TickNo;
            }
            if (!_botDaze[i]) target = _botTarget[i] + _botErr[i];
        }
        Vector2 want = (target - p) / (LatSpeed * 0.18f) - _vel[i] * 0.02f;
        want = ClampLen(want, 1f) * TiltFull;
        // hand wobble
        want += new Vector2(Gauss(rng), Gauss(rng)) * 0.03f * (1.2f - skill);
        return new PlayerInput(0, 0, Buttons.None, want.X, want.Y, 0, TickNo + 1);
    }

    private Vector2 PickSpot(int kind, Vector3[] gaps, Vector3[] balls, Vector2 p, int i)
    {
        float lim = MathF.Max(0.1f, _radius - BodyRadius);
        if (kind == 0 && gaps.Length > 0)
        {
            // nearest gap, with a per-bot nudge so the flock spreads over gaps
            int best = 0; float bestCost = float.MaxValue;
            for (int k = 0; k < gaps.Length; k++)
            {
                var g = gaps[k];
                float cost = Vector2.Distance(p, new Vector2(g.X, g.Y)) + ((_botPick[i] + k * 7919) % 100) / 100f * 1.5f;
                if (cost < bestCost) { bestCost = cost; best = k; }
            }
            var gg = gaps[best];
            Vector2 c = new(gg.X, gg.Y);
            // aim a little off-centre (spread inside the gap) but stay well inside
            float spread = MathF.Max(0, gg.Z - GapForgive - HitRadius) * 0.5f;
            float a = (_botPick[i] % 360) * MathF.PI / 180f;
            return c + new Vector2(MathF.Cos(a), MathF.Sin(a)) * spread;
        }
        // balls: closest clear spot
        Vector2 bestP = p; float bestScore = float.MaxValue;
        for (int ring = 0; ring <= 6; ring++)
        {
            int count = ring == 0 ? 1 : 8 + ring * 4;
            float rr = ring * 0.8f;
            for (int k = 0; k < count; k++)
            {
                float a = MathF.Tau * k / count + ring * 0.37f;
                Vector2 c = p + new Vector2(MathF.Cos(a), MathF.Sin(a)) * rr;
                if (c.Length() > lim) continue;
                float clear = float.MaxValue;
                foreach (var b in balls) clear = MathF.Min(clear, Vector2.Distance(c, new Vector2(b.X, b.Y)) - b.Z - HitRadius);
                float score = rr - MathF.Min(clear, 0.6f) * 2f + (clear < 0.15f ? 100f - clear * 10f : 0);
                if (score < bestScore) { bestScore = score; bestP = c; }
            }
        }
        return bestP;
    }
}
