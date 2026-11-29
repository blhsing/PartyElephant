using System.Numerics;
using PartyElephant.Core.Contracts;

namespace PartyElephant.Core.Minigames;

/// <summary>TV frame for Glide Academy. The flock flies along +Z at z = 0; the tunnel is a circle of radius R in
/// the XY cross-section (Y up); swarms approach from +Z and pass z = 0, where they hit or miss.</summary>
/// <param name="Tm">Seconds since start.</param>
/// <param name="R">Tunnel radius now (m).</param>
/// <param name="V">Forward speed (m/s).</param>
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

/// <param name="K">0 wall (everything blocked except the gaps), 1 scatter (balls), 2 giant (one huge ball + balls).</param>
/// <param name="Z">Distance ahead of the flock (m); passes the flock at 0.</param>
/// <param name="G">Gaps in a wall, flat [x, y, r, x, y, r, ...]; empty for K ≠ 0.</param>
/// <param name="B">Balls, flat [x, y, r, ...].</param>
public readonly record struct GlideSwarm(int Id, int K, float Z, float[] G, float[] B);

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

    public static float StartTunnelRadius(int n) => 4f + 0.9f * MathF.Sqrt(Math.Max(1, n));

    private enum St { Fly, Fall, Out }

    private sealed class Swarm
    {
        public int Id, Kind;
        public float Z;
        public readonly List<Vector3> Gaps = new();   // x, y, r
        public readonly List<Vector3> Balls = new();  // x, y, r
        public bool Resolved;
    }

    private Vector2[] _pos = [], _vel = [];
    private int[] _lives = [], _invuln = [], _stTicks = [];
    private St[] _st = [];
    private float[] _fallY = [], _fallZ = [];
    private readonly List<Swarm> _swarms = new();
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

    public int AliveCount { get { int a = 0; for (int i = 0; i < N; i++) if (Flying(i)) a++; return a; } }

    protected override void OnStart()
    {
        _pos = new Vector2[N]; _vel = new Vector2[N];
        _lives = Enumerable.Repeat(StartLives, N).ToArray();
        _invuln = new int[N]; _stTicks = new int[N]; _st = new St[N]; _fallY = new float[N]; _fallZ = new float[N];
        _botSwarm = new int[N]; _botErr = new Vector2[N]; _botHome = new Vector2[N]; _botPick = new int[N];
        _botTarget = new Vector2[N]; _botTargetTick = new int[N];
        _warnedSwarm = new int[N];
        _swarms.Clear();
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

    private float DifficultyTime => Practice ? MathF.Min(TickNo * Dt, PracticeDifficultySeconds) : TickNo * Dt;

    protected override void OnTick(PlayerInput[] inputs)
    {
        float t = DifficultyTime;
        _radius = TunnelMin + (_r0 - TunnelMin) * MathF.Exp(-t / TunnelTau);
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
            float before = s.Z;
            s.Z -= _speed * Dt;
            if (!s.Resolved && before > 0 && s.Z <= 0) { s.Resolved = true; Resolve(s); }
        }
        _swarms.RemoveAll(s => s.Z < -6f);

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
                _st[i] = St.Fly; _stTicks[i] = 0; _lives[i] = StartLives; _invuln[i] = InvulnTicks;
                _pos[i] = _botHome[i]; _vel[i] = Vector2.Zero; _fallY[i] = 0; _fallZ[i] = 0;
                Emit("spawn", i);
            }
        }

        // "warning" haptic ~0.3 s before a swarm would hit a glider where it is now
        foreach (var s in _swarms)
        {
            if (s.Resolved || s.Z <= 0 || s.Z / _speed > WarnSeconds) continue;
            for (int i = 0; i < N; i++)
            {
                if (!Flying(i) || _invuln[i] > 0 || _warnedSwarm[i] == s.Id) continue;
                if (HitBy(s, _pos[i]) >= 0) { _warnedSwarm[i] = s.Id; Haptic(i, Haptics.Warning, 0.7f, buzz: false); }
            }
        }

        if (!Practice) CheckEnd();
    }

    private void SpawnSwarm(float t)
    {
        float d = t / 60f;
        int alive = Math.Max(1, AliveCount);
        var s = new Swarm { Id = _nextSwarmId++, Z = SpawnZ };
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
                        foreach (var o in s.Gaps) sep = MathF.Min(sep, Vector2.Distance(c, new Vector2(o.X, o.Y)) - o.Z - g);
                        if (sep > bestSep) { bestSep = sep; best = c; }
                        if (sep > 0.3f) break;
                    }
                    s.Gaps.Add(new Vector3(best, g));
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
                    s.Balls.Add(new Vector3(RandomInDisk(R), r));
                }
                break;
            }
            default:
            {
                float gr = R * (0.45f + 0.15f * (float)Rng.NextDouble());
                s.Balls.Add(new Vector3(RandomInDisk(MathF.Max(0, R - gr * 0.6f)), gr));
                int m = Math.Min(14, (int)MathF.Round(2 + 4 * d + alive * 0.08f));
                for (int k = 0; k < m; k++) s.Balls.Add(new Vector3(RandomInDisk(R), 0.6f + 0.3f * (float)Rng.NextDouble()));
                break;
            }
        }
        _swarms.Add(s);
        Emit("swarm");
    }

    private Vector2 RandomInDisk(float r)
    {
        float a = (float)(Rng.NextDouble() * MathF.Tau), d = r * MathF.Sqrt((float)Rng.NextDouble());
        return new Vector2(MathF.Cos(a), MathF.Sin(a)) * d;
    }

    /// <summary>Obstacle hitting a glider at this position, or -1. Ids: wall = swarm·100, ball k = swarm·100 + 1 + k.</summary>
    private static long HitBy(Swarm s, Vector2 p)
    {
        if (s.Kind == 0)
        {
            bool inGap = false;
            foreach (var g in s.Gaps)
                if (Vector2.Distance(p, new Vector2(g.X, g.Y)) <= g.Z - GapForgive) { inGap = true; break; }
            if (!inGap) return s.Id * 100L;
        }
        for (int k = 0; k < s.Balls.Count; k++)
        {
            var b = s.Balls[k];
            if (Vector2.Distance(p, new Vector2(b.X, b.Y)) < b.Z + HitRadius) return s.Id * 100L + 1 + k;
        }
        return -1;
    }

    private void Resolve(Swarm s)
    {
        for (int i = 0; i < N; i++)
        {
            if (!Flying(i) || _invuln[i] > 0) continue;
            long ob = HitBy(s, _pos[i]);
            if (ob < 0) continue;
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
            sw[k] = new GlideSwarm(s.Id, s.Kind, R2(s.Z), Flat(s.Gaps), Flat(s.Balls));
        }
        return new GlideFrame(TickNo, R2(TickNo * Dt), R2(_radius), R2(_speed), MathF.Round(_dist), g, sw, RecentEvents());
    }

    private static float[] Flat(List<Vector3> l)
    {
        var a = new float[l.Count * 3];
        for (int k = 0; k < l.Count; k++) { a[k * 3] = R2(l[k].X); a[k * 3 + 1] = R2(l[k].Y); a[k * 3 + 2] = R2(l[k].Z); }
        return a;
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

    public override PlayerInput BotInput(int playerId, Random rng)
    {
        if (!Index.TryGetValue(playerId, out int i) || !Flying(i)) return PlayerInput.Idle;
        float skill = Skill(i);
        Vector2 p = _pos[i];
        float react = 0.9f + 2.4f * skill;            // seconds of warning the bot uses
        Swarm? next = null;
        foreach (var s in _swarms)
            if (!s.Resolved && s.Z > 0 && (next == null || s.Z < next.Z)) next = s;

        Vector2 target = _botHome[i] * MathF.Min(1, _radius / _r0);
        if (next != null && next.Z / _speed <= react)
        {
            if (_botSwarm[i] != next.Id)
            {
                _botSwarm[i] = next.Id;
                _botErr[i] = new Vector2(Gauss(rng), Gauss(rng)) * (0.08f + 0.55f * (1 - skill));
                _botPick[i] = rng.Next(1000);
                _botTargetTick[i] = int.MinValue / 2;
            }
            if (TickNo - _botTargetTick[i] >= 6)   // re-plan ~10x per second (keeps 36 bots cheap)
            {
                _botTarget[i] = PickSpot(next, p, i);
                _botTargetTick[i] = TickNo;
            }
            target = _botTarget[i] + _botErr[i];
        }
        Vector2 want = (target - p) / (LatSpeed * 0.18f) - _vel[i] * 0.02f;
        want = ClampLen(want, 1f) * TiltFull;
        // hand wobble
        want += new Vector2(Gauss(rng), Gauss(rng)) * 0.03f * (1.2f - skill);
        return new PlayerInput(0, 0, Buttons.None, want.X, want.Y, 0, TickNo + 1);
    }

    private Vector2 PickSpot(Swarm s, Vector2 p, int i)
    {
        float lim = MathF.Max(0.1f, _radius - BodyRadius);
        if (s.Kind == 0 && s.Gaps.Count > 0)
        {
            // nearest gap, with a per-bot nudge so the flock spreads over gaps
            int best = 0; float bestCost = float.MaxValue;
            for (int k = 0; k < s.Gaps.Count; k++)
            {
                var g = s.Gaps[k];
                float cost = Vector2.Distance(p, new Vector2(g.X, g.Y)) + ((_botPick[i] + k * 7919) % 100) / 100f * 1.5f;
                if (cost < bestCost) { bestCost = cost; best = k; }
            }
            var gg = s.Gaps[best];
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
                foreach (var b in s.Balls) clear = MathF.Min(clear, Vector2.Distance(c, new Vector2(b.X, b.Y)) - b.Z - HitRadius);
                float score = rr - MathF.Min(clear, 0.6f) * 2f + (clear < 0.15f ? 100f - clear * 10f : 0);
                if (score < bestScore) { bestScore = score; bestP = c; }
            }
        }
        return bestP;
    }
}
