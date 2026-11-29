using System.Numerics;
using PartyElephant.Core.Contracts;

namespace PartyElephant.Core.Minigames;

/// <summary>TV frame for Bumper Bash. Platform in the XZ plane (Y up), centred on the origin.</summary>
/// <param name="T">Tick.</param>
/// <param name="R">Current platform radius (m).</param>
/// <param name="Tm">Seconds since start.</param>
/// <param name="B">Balls.</param>
/// <param name="Ev">Recent events: "hit" (P = the harder-hit player), "dash", "fell", "spawn", "quit", "end".</param>
public sealed record BumperFrame(int T, float R, float Tm, BumperBall[] B, FrameEvent[] Ev);

/// <param name="S">0 rolling, 1 dashing, 2 falling, 3 out (hide).</param>
/// <param name="D">Dash readiness 0..1 (1 = ready).</param>
public readonly record struct BumperBall(int Id, float X, float Y, float Z, float Vx, float Vz, int S, float D);

public sealed class BumperBash : SimBase
{
    public const string Id = "bumper";
    public override MinigameInfo Info { get; } =
        new(Id, "碰碰大亂鬥", "Bumper Bash", ScreenLayout.Shared, ControlScheme.StickDash, false, 1, 36);

    // ---- tuning ----
    public const float BallRadius = 0.6f;
    public const float Accel = 11f;              // m/s² at full stick
    public const float Drag = 1.4f;              // 1/s  (top speed ≈ Accel/Drag ≈ 7.9 m/s)
    public const float DashImpulse = 8f;         // m/s added
    public const int DashCooldownTicks = 90;     // 1.5 s
    public const int DashActiveTicks = 21;       // 0.35 s heavier + "dashing" state
    public const float DashMass = 2.2f;
    public const float Restitution = 0.9f;
    public const float MinBounce = 3f;           // m/s minimum separation speed when two balls meet
    public const float GraceSeconds = 5f;
    public const float ShrinkEndSeconds = 65f;   // reaches MidRadius
    public const float MidRadius = 2.4f;
    public const float FinalSeconds = 95f;       // reaches FinalRadius
    public const float FinalRadius = 0.7f;
    public const float CapSeconds = 120f;        // survivors tie
    public const int FallTicks = 60;
    public const float EdgeWarnMargin = 1.0f;    // m from the rim, moving outward → "warning" haptic
    public const int EdgeWarnEveryTicks = 30;

    public static float StartRadius(int n) => 5f + 1.5f * MathF.Sqrt(Math.Max(1, n));

    private enum St { Roll, Fall, Out }

    private Vector2[] _pos = [], _vel = [];
    private float[] _y = [], _vy = [];
    private St[] _st = [];
    private int[] _dashCd = [], _dashAct = [], _stateTicks = [];
    private float _r0, _radius;
    private readonly SpatialHash _hash = new(BallRadius * 2.2f);
    private readonly List<(int A, int B)> _pairs = new();
    private bool[] _touching = [];   // pair contact last tick, index a*N+b
    // bot memory
    private float[] _botWander = [];
    private int[] _warnTick = [];

    public float Radius => _radius;

    protected override void OnStart()
    {
        _pos = new Vector2[N]; _vel = new Vector2[N]; _y = new float[N]; _vy = new float[N];
        _st = new St[N]; _dashCd = new int[N]; _dashAct = new int[N]; _stateTicks = new int[N];
        _botWander = new float[N];
        _warnTick = Enumerable.Repeat(-1000, N).ToArray();
        _touching = new bool[N * N];
        _r0 = StartRadius(N);
        _radius = Practice ? _r0 * 0.85f : _r0;
        float ring = N == 1 ? 0 : _r0 * 0.6f;
        for (int i = 0; i < N; i++)
        {
            float a = MathF.Tau * i / N;
            _pos[i] = new Vector2(MathF.Cos(a), MathF.Sin(a)) * ring;
            _botWander[i] = (float)(Rng.NextDouble() * MathF.Tau);
        }
    }

    private float RadiusAt(float t)
    {
        if (Practice) return _r0 * 0.85f;
        if (t <= GraceSeconds) return _r0;
        if (t <= ShrinkEndSeconds) return Lerp(_r0, MidRadius, (t - GraceSeconds) / (ShrinkEndSeconds - GraceSeconds));
        if (t <= FinalSeconds) return Lerp(MidRadius, FinalRadius, (t - ShrinkEndSeconds) / (FinalSeconds - ShrinkEndSeconds));
        return FinalRadius;
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * Math.Clamp(t, 0, 1);

    private bool Active(int i) => !Gone[i] && _st[i] == St.Roll;

    protected override void OnTick(PlayerInput[] inputs)
    {
        float t = TickNo * Dt;
        _radius = RadiusAt(t);

        // 1. controls
        for (int i = 0; i < N; i++)
        {
            if (_dashCd[i] > 0) _dashCd[i]--;
            if (_dashAct[i] > 0) _dashAct[i]--;
            if (!Active(i)) continue;
            var inp = inputs[i];
            var stick = ClampLen(new Vector2(inp.StickX, inp.StickY), 1f);
            _vel[i] += stick * Accel * Dt;
            if (Pressed(i, inp, Buttons.A) && _dashCd[i] == 0)
            {
                Vector2 dir = stick.LengthSquared() > 0.04f ? Vector2.Normalize(stick)
                    : _vel[i].LengthSquared() > 0.01f ? Vector2.Normalize(_vel[i]) : Vector2.UnitX;
                _vel[i] += dir * DashImpulse;
                _dashCd[i] = DashCooldownTicks;
                _dashAct[i] = DashActiveTicks;
                Emit("dash", i);
                Haptic(i, Haptics.Dash, 0.7f, buzz: false);
            }
        }

        // 2. integrate
        float damp = MathF.Exp(-Drag * Dt);
        for (int i = 0; i < N; i++)
        {
            if (Gone[i] || _st[i] == St.Out) continue;
            if (_st[i] == St.Roll) _vel[i] *= damp;
            _pos[i] += _vel[i] * Dt;
        }

        // 3. collisions
        Collide();

        // 4. edges
        for (int i = 0; i < N; i++)
        {
            if (!Active(i)) continue;
            if (_pos[i].Length() > _radius)
            {
                _st[i] = St.Fall;
                _stateTicks[i] = 0;
                _vy[i] = 0;
                MarkOut(i, 0);
                Emit("fell", i);
                Haptic(i, Haptics.Out);
            }
            else if (_radius - _pos[i].Length() < EdgeWarnMargin && TickNo - _warnTick[i] >= EdgeWarnEveryTicks
                     && Vector2.Dot(_vel[i], _pos[i]) > 0)
            {
                _warnTick[i] = TickNo;
                Haptic(i, Haptics.Warning, 0.6f, buzz: false);
            }
        }

        // 5. falling / respawn
        for (int i = 0; i < N; i++)
        {
            if (Gone[i] || _st[i] == St.Roll) continue;
            _stateTicks[i]++;
            if (_st[i] == St.Fall)
            {
                _vy[i] -= 20f * Dt;
                _y[i] += _vy[i] * Dt;
                if (_stateTicks[i] >= FallTicks) _st[i] = St.Out;
            }
            if (Practice && _stateTicks[i] >= RespawnTicks) Respawn(i);
        }

        if (!Practice) CheckEnd();
    }

    private void Collide()
    {
        _hash.Clear();
        for (int i = 0; i < N; i++) if (Active(i)) _hash.Insert(i, _pos[i]);
        _hash.Pairs(_pairs);
        var nowTouching = new HashSet<int>();
        foreach (var (a, b) in _pairs)
        {
            Vector2 d = _pos[b] - _pos[a];
            float dist = d.Length();
            float min = BallRadius * 2;
            int key = a * N + b;
            if (dist < min + 0.1f) nowTouching.Add(key);   // hysteresis: resting contact is not a new bump
            if (dist >= min) continue;
            Vector2 n = dist > 1e-5f ? d / dist : new Vector2(1, 0);
            float ma = _dashAct[a] > 0 ? DashMass : 1f, mb = _dashAct[b] > 0 ? DashMass : 1f;
            // separate
            float pen = min - dist;
            _pos[a] -= n * pen * (mb / (ma + mb));
            _pos[b] += n * pen * (ma / (ma + mb));
            float vn = Vector2.Dot(_vel[b] - _vel[a], n);   // < 0 approaching
            float j = 0;
            if (vn < 0) j = -(1 + Restitution) * vn / (1 / ma + 1 / mb);
            bool fresh = !_touching[key];
            if (fresh)
            {
                float sep = vn + j * (1 / ma + 1 / mb);
                if (sep < MinBounce) j += (MinBounce - sep) / (1 / ma + 1 / mb);
            }
            if (j <= 0) continue;
            _vel[a] -= n * (j / ma);
            _vel[b] += n * (j / mb);
            if (fresh)
            {
                float strength = Math.Clamp(j / 9f, 0.2f, 1f);
                Haptic(a, Haptics.Bump, strength, buzz: j > 5f);
                Haptic(b, Haptics.Bump, strength, buzz: j > 5f);
                if (j > 2.5f) Emit("hit", ma >= mb ? b : a);
            }
        }
        Array.Clear(_touching);
        foreach (int k in nowTouching) _touching[k] = true;
    }

    private void Respawn(int i)
    {
        float r = _radius * 0.5f;
        Vector2 best = Vector2.Zero; float bestClear = -1;
        for (int k = 0; k < 12; k++)
        {
            float a = (float)(Rng.NextDouble() * MathF.Tau), d = r * MathF.Sqrt((float)Rng.NextDouble());
            var c = new Vector2(MathF.Cos(a), MathF.Sin(a)) * d;
            float clear = float.MaxValue;
            for (int j = 0; j < N; j++) if (j != i && Active(j)) clear = MathF.Min(clear, Vector2.Distance(c, _pos[j]));
            if (clear > bestClear) { bestClear = clear; best = c; }
        }
        _pos[i] = best; _vel[i] = Vector2.Zero; _y[i] = 0; _vy[i] = 0;
        _st[i] = St.Roll; _stateTicks[i] = 0; _dashCd[i] = 0;
        Emit("spawn", i);
    }

    protected override void OnQuit(int i)
    {
        if (_st[i] == St.Roll) { _st[i] = St.Out; }
    }

    protected override void CheckEnd()
    {
        if (Practice) return;
        int alive = 0;
        for (int i = 0; i < N; i++) if (Active(i)) alive++;
        if (alive == 0 || (N >= 2 && alive <= 1) || TickNo * Dt >= CapSeconds) FinishByElimination();
    }

    public override object Snapshot()
    {
        var balls = new BumperBall[N];
        for (int i = 0; i < N; i++)
        {
            int s = Gone[i] && _st[i] != St.Fall ? 3 : _st[i] switch
            {
                St.Roll => _dashAct[i] > 0 ? 1 : 0,
                St.Fall => 2,
                _ => 3,
            };
            balls[i] = new BumperBall(P[i].PlayerId, R2(_pos[i].X), R2(_y[i]), R2(_pos[i].Y),
                R2(_vel[i].X), R2(_vel[i].Y), s, R2(1f - _dashCd[i] / (float)DashCooldownTicks));
        }
        return new BumperFrame(TickNo, R2(_radius), R2(TickNo * Dt), balls, RecentEvents());
    }

    public override PhoneFeedback PhoneFeedback(int playerId)
    {
        if (!Index.TryGetValue(playerId, out int i)) return new PhoneFeedback("spectate");
        if (Gone[i]) return new PhoneFeedback("out");
        bool won = IsFinished && Results.Any(r => r.PlayerId == playerId && r.Place == 1);
        string state = won ? "won" : _st[i] switch
        {
            St.Roll => _dashCd[i] == 0 ? "dashReady" : "rolling",
            _ => Practice ? "respawn" : "out",
        };
        return Feedback(i, state, R2(1f - _dashCd[i] / (float)DashCooldownTicks), null,
            _st[i] == St.Roll ? "mg.bumper.hint" : Practice ? "mg.common.respawning" : "mg.common.watch");
    }

    public override PlayerInput BotInput(int playerId, Random rng, BotSkill level)
    {
        if (!Index.TryGetValue(playerId, out int i) || !Active(i)) return PlayerInput.Idle;
        float skill = SkillFor(i, level);
        Vector2 p = _pos[i], v = _vel[i];
        float dist = p.Length();
        Vector2 toCenter = dist > 1e-3f ? -p / dist : Vector2.Zero;

        // wander (gives low-skill bots sloppy movement)
        _botWander[i] += Gauss(rng) * 0.25f;
        if (skill >= TacticianSkill) return Tactician(i, skill, level, rng);
        Vector2 wander = new(MathF.Cos(_botWander[i]), MathF.Sin(_botWander[i]));

        // nearest opponent
        int tgt = -1; float best = float.MaxValue;
        for (int j = 0; j < N; j++)
        {
            if (j == i || !Active(j)) continue;
            float d = Vector2.DistanceSquared(p, _pos[j]);
            if (d < best) { best = d; tgt = j; }
        }

        Vector2 dir = wander * (1.1f - skill) * 0.8f;
        if (tgt >= 0)
        {
            Vector2 op = _pos[tgt];
            // approach from the inside so the push goes outward
            float od = op.Length();
            Vector2 behind = od > 1e-3f ? op - op / od * 0.8f : op;
            Vector2 to = behind - p;
            // skilled bots only go after rivals who are further out than they are; otherwise they hold the
            // middle and sidestep rivals who could shove them outward
            bool worthIt = od > dist + 0.5f || skill < 0.6f;
            if (!worthIt)
            {
                to = -p * 0.3f;
                Vector2 away = p - op;
                float ad = away.Length();
                if (ad < 3f && ad > 1e-3f) to += away / ad * (3f - ad) * skill;
            }
            if (to.LengthSquared() > 1e-4f) dir += Vector2.Normalize(to) * 0.7f;
        }

        // edge safety: look ahead by velocity; good bots look further
        float look = 0.25f + 0.5f * skill;
        Vector2 future = p + v * look;
        float margin = _radius - future.Length();
        float safeZone = MathF.Max(1.2f, _radius * 0.3f);
        if (margin < safeZone)
        {
            float urgency = Math.Clamp((safeZone - margin) / safeZone, 0, 1.5f);
            Vector2 fdir = future.LengthSquared() > 1e-4f ? -Vector2.Normalize(future) : toCenter;
            dir += fdir * (1.5f * urgency * (0.4f + skill));
            if (v.LengthSquared() > 1e-3f && Vector2.Dot(v, fdir) < 0) dir -= Vector2.Normalize(v) * urgency * skill;
        }
        else if (dist > _radius * 0.5f)
        {
            dir += toCenter * 0.3f;
        }

        Buttons b = Buttons.None;
        if (tgt >= 0 && _dashCd[i] == 0)
        {
            Vector2 to = _pos[tgt] - p;
            float d = to.Length();
            // Hard/Expert only dash when the hit would push the target outward, toward the rim
            Vector2 op = _pos[tgt];
            bool outward = level < BotSkill.Hard || op.LengthSquared() < 1e-4f
                || Vector2.Dot(to / MathF.Max(d, 1e-3f), Vector2.Normalize(op)) > 0.3f;
            if (d < 2.6f && d > 0.01f && Vector2.Dot(to / d, dir.LengthSquared() > 0 ? Vector2.Normalize(dir) : to / d) > 0.75f
                && margin > 1f + 2f * skill && outward && rng.NextDouble() < 0.05 + 0.1 * skill)
                b = Buttons.A;
        }
        // Easy bots sometimes dash off in a random direction (occasionally straight off the edge)
        if (level == BotSkill.Easy && _dashCd[i] == 0 && rng.NextDouble() < 0.004)
        {
            float a = (float)(rng.NextDouble() * MathF.Tau);
            return Stick(new Vector2(MathF.Cos(a), MathF.Sin(a)), Buttons.A);
        }
        if (dir.LengthSquared() > 1e-4f) dir = Vector2.Normalize(dir);
        return Stick(dir, b);
    }

    /// <summary>Bots at or above this skill (Hard, Expert, the best Normal bots) play tactically.</summary>
    public const float TacticianSkill = 0.75f;

    /// <summary>
    /// Skilled bot: holds the middle with speed control, only attacks rivals who are further out (pushing them toward
    /// the rim), dashes when that shove lands outward, and brakes hard near the edge.
    /// </summary>
    private PlayerInput Tactician(int i, float skill, BotSkill level, Random rng)
    {
        Vector2 p = _pos[i], v = _vel[i];
        float dist = p.Length();
        Vector2 outN = dist > 1e-3f ? p / dist : Vector2.UnitX;

        int victim = -1; float bestD = float.MaxValue;
        Vector2 threat = Vector2.Zero;
        int rusher = -1; float bestClosing = 0;
        for (int j = 0; j < N; j++)
        {
            if (j == i || !Active(j)) continue;
            Vector2 op = _pos[j];
            float d = Vector2.Distance(p, op);
            if (op.Length() > dist + 0.3f && op.Length() > _radius - 2.5f && d < 3f && d < bestD) { bestD = d; victim = j; }
            // rivals closer to the middle and closing in can shove me out: step aside
            Vector2 rel = _vel[j] - v, away = p - op;
            if (d < 3f && d > 1e-3f && op.Length() < dist && Vector2.Dot(rel, away / d) > 1f)
                threat += new Vector2(-away.Y, away.X) / d * MathF.Sign(Vector2.Dot(new Vector2(-away.Y, away.X), -p) + 1e-3f) * (3f - d);
            float closing = d > 1e-3f ? Vector2.Dot(rel, away / d) : 0;
            if (d < 2.2f && closing > 2f && closing > bestClosing) { bestClosing = closing; rusher = j; }
        }

        // counter-dash into a rusher: the dashing ball is heavier and wins the exchange
        if (rusher >= 0 && _dashCd[i] == 0 && rng.NextDouble() < 0.35 * skill)
        {
            Vector2 toR = _pos[rusher] - p;
            if (toR.LengthSquared() > 1e-4f) return Stick(Vector2.Normalize(toR), Buttons.A);
        }

        Vector2 desV;
        bool attack = victim >= 0;
        if (attack)
        {
            Vector2 op = _pos[victim];
            Vector2 behind = op - Vector2.Normalize(op) * 0.9f;
            desV = ClampLen((behind - p) * 3f, 7.5f);
        }
        else desV = ClampLen(-p * 1.5f, 3.5f);
        desV += threat * 2.5f * skill;

        // edge braking
        float outSpeed = MathF.Max(0, Vector2.Dot(v, outN));
        float margin = _radius - dist - outSpeed * (0.3f + 0.5f * skill);
        float safe = MathF.Max(1.0f, _radius * 0.25f);
        if (margin < safe) desV += -outN * (8f * (safe - margin) / safe);

        Vector2 stick = ClampLen((desV - v) * 0.6f, 1f);
        stick += new Vector2(Gauss(rng), Gauss(rng)) * (1 - skill) * 0.4f;

        Buttons b = Buttons.None;
        if (attack && _dashCd[i] == 0 && bestD < 2.4f && v.LengthSquared() > 1f && dist < _radius - 2.5f)
        {
            Vector2 toV = Vector2.Normalize(_pos[victim] - p);
            if (Vector2.Dot(toV, Vector2.Normalize(v)) > 0.85f && Vector2.Dot(toV, Vector2.Normalize(_pos[victim])) > 0.3f
                && rng.NextDouble() < 0.1 + 0.15 * skill)
                b = Buttons.A;
        }
        _ = level;
        return Stick(stick, b);
    }
}
