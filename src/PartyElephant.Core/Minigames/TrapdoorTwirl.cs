using System.Numerics;
using PartyElephant.Core.Contracts;

namespace PartyElephant.Core.Minigames;

/// <summary>TV frame for Trapdoor Twirl. Ring floor in the XZ plane around a pillar at the origin; angles are
/// atan2(z, x) in radians.</summary>
/// <param name="Ri">Pillar radius = inner edge of the floor.</param>
/// <param name="Ro">Outer edge of the floor.</param>
/// <param name="W">Current wave, 1-based.</param>
/// <param name="Wn">Wave cap (survivors after this wave tie for first; practice loops).</param>
/// <param name="Ph">"sweep" (no countdown yet), "count" (countdown running), "drop" (frozen, doors open), "rest".</param>
/// <param name="Cd">Countdown seconds left (5..0) during "count", else 0.</param>
/// <param name="A">Angle of the first danger sector's centre.</param>
/// <param name="Av">Sector angular velocity this frame (rad/s, + = counter-clockwise; 0 once stopped).</param>
/// <param name="Aa">Angular acceleration (rad/s²): 0 while spinning steadily, opposite to Av while slowing down.
/// While slowing, the sector comes to rest at A + Av²/(2|Aa|)·sign(Av), exactly when the countdown hits 0.</param>
/// <param name="K">Number of sectors, evenly spaced (1 or 2).</param>
/// <param name="Sw">Width of each sector (rad).</param>
/// <param name="Ev">"count", "brake" (slow-down starts), "freeze", "fell", "spawn", "quit", "end".</param>
public sealed record TrapdoorFrame(int T, float Ri, float Ro, int W, int Wn, string Ph, float Cd, float A, float Av,
    float Aa, int K, float Sw, TrapPlayer[] Pl, FrameEvent[] Ev);

/// <param name="R">Facing yaw, atan2(vz, vx).</param>
/// <param name="S">0 standing, 1 walking, 2 falling, 3 out (hide).</param>
public readonly record struct TrapPlayer(int Id, float X, float Y, float Z, float R, int S);

public sealed class TrapdoorTwirl : SimBase
{
    public const string Id = "trapdoor";
    public override MinigameInfo Info { get; } =
        new(Id, "陷阱轉轉樂", "Trapdoor Twirl", ScreenLayout.Shared, ControlScheme.Stick, false, 1, 36);

    // ---- tuning ----
    public const float PillarRadius = 2.2f;
    public const float PlayerRadius = 0.45f;
    public const float MoveSpeed = 4.5f;
    public const float MoveResponse = 12f;     // 1/s velocity smoothing
    public const float PushShare = 0.5f;       // fraction of overlap resolved per tick (soft push)
    public const int WaveCap = 6;              // a round is exactly six goes
    public const float SweepMin = 2f, SweepMax = 5f;   // unpredictable wait before the countdown
    public const float CountdownSeconds = 5f;
    public const float DropSeconds = 1.5f, RestSeconds = 1.5f;
    // roulette spin: fast from the wave start; at the (random) countdown start it may coast a little longer, then
    // brakes at a constant rate to rest exactly at 0
    public const float SpinStart = 5.0f, SpinPerWave = 0.8f;   // rad/s at the start of go 1..6: 5.0, 5.8, ... 9.0
    public const float CoastPerWave = 0.08f, CoastMax = 0.5f;  // fraction of the countdown spent coasting before braking
    public const float ReactSeconds = 1.0f;     // fairness: time a player may take to read the stop
    public const float EscapeSlack = 1.15f;     // fairness: path length / MoveSpeed safety factor (+ 0.15 s response)
    public const int FallTicks = 60;

    public static float OuterRadius(int n) => PillarRadius + 3f + 0.9f * MathF.Sqrt(Math.Max(1, n));

    public static (int K, float Width) Coverage(int wave0) =>
        wave0 < 2 ? (1, MathF.PI / 2) : wave0 < 4 ? (2, MathF.PI / 2) : (1, 3 * MathF.PI / 2);

    private enum St { Stand, Fall, Out }
    private enum Phase { Sweep, Count, Drop, Rest }

    private Vector2[] _pos = [], _vel = [];
    private float[] _yaw = [], _y = [], _vy = [];
    private St[] _st = [];
    private int[] _stTicks = [];
    private float _ro;
    private int _wave;            // 0-based
    private Phase _phase;
    private int _phaseTicks, _phaseLen;
    private float _angle, _spin;          // _spin = signed spin speed at wave start
    private float _countA0, _coast, _brake, _alpha;   // count phase: start angle, coast s, brake s, |decel|
    private static readonly Dictionary<(int K, float W, float Ro), float> WorstCache = new();
    private readonly SpatialHash _hash = new(PlayerRadius * 2.5f);
    private readonly List<(int A, int B)> _pairs = new();
    // bot memory
    private int[] _botWave = [];
    private float[] _botErr = [], _botReact = [], _botHome = [], _botCommit = [], _botPred = [];
    private bool[] _botPredSet = [];
    private int[] _botMode = [], _botModeTicks = [], _botDir = [], _botLateSide = [];
    private float[] _botRad = [], _botLateAt = [];

    public int Wave => _wave;
    /// <summary>Goes 1–2: one quarter open; 3–4: two opposite quarters; 5–6: three quarters (one safe quarter, centred at a + π).</summary>
    public static int Goes => WaveCap;

    protected override void OnStart()
    {
        _pos = new Vector2[N]; _vel = new Vector2[N]; _yaw = new float[N]; _y = new float[N]; _vy = new float[N];
        _st = new St[N]; _stTicks = new int[N];
        _botWave = Enumerable.Repeat(-1, N).ToArray(); _botErr = new float[N]; _botReact = new float[N]; _botHome = new float[N];
        _botCommit = new float[N]; _botPred = new float[N]; _botPredSet = new bool[N];
        _botMode = new int[N]; _botModeTicks = new int[N]; _botDir = new int[N]; _botLateSide = new int[N];
        _botRad = new float[N]; _botLateAt = Enumerable.Repeat(-1f, N).ToArray();
        for (int i = 0; i < N; i++) _botDir[i] = Trait(i, 2) < 0.5f ? 1 : -1;   // each bot's usual jogging direction
        _ro = OuterRadius(N);
        float mid = (PillarRadius + _ro) / 2;
        for (int i = 0; i < N; i++)
        {
            float a = MathF.Tau * i / N;
            float r = N > 12 && i % 2 == 1 ? mid + 1.2f : N > 12 ? mid - 0.8f : mid;
            _pos[i] = new Vector2(MathF.Cos(a), MathF.Sin(a)) * r;
            _yaw[i] = a + MathF.PI / 2;
            _botHome[i] = r;
        }
        _wave = 0;
        _angle = (float)(Rng.NextDouble() * MathF.Tau);
        StartWave();
    }

    private void StartWave()
    {
        int w = Practice ? _wave % WaveCap : _wave;
        _spin = (SpinStart + SpinPerWave * w) * (Rng.Next(2) == 0 ? 1 : -1);
        SetPhase(Phase.Sweep, (int)((SweepMin + Rng.NextDouble() * (SweepMax - SweepMin)) * Hz));
    }

    /// <summary>Seconds the brake must last so the stop is reachable from anywhere after <see cref="ReactSeconds"/>.</summary>
    public float RequiredBrakeSeconds(int k, float w) =>
        ReactSeconds + 0.15f + WorstEscape(k, w, _ro) / MoveSpeed * EscapeSlack;

    /// <summary>Coast seconds for this wave: later waves brake later and harder, but never shorter than fair.</summary>
    public float CoastSeconds(int wave0, int k, float w) =>
        MathF.Max(0, MathF.Min(MathF.Min(CoastPerWave * wave0, CoastMax) * CountdownSeconds,
            CountdownSeconds - RequiredBrakeSeconds(k, w)));

    /// <summary>
    /// Longest shortest path (m) from any spot under a sector to the nearest safe spot (pillar is walked around).
    /// Sectors: k evenly spaced, each w wide; floor from the pillar to <paramref name="ro"/>.
    /// </summary>
    public static float WorstEscape(int k, float w, float ro)
    {
        lock (WorstCache)
            if (WorstCache.TryGetValue((k, w, ro), out float c)) return c;
        float rc = PillarRadius + PlayerRadius, rMax = ro - PlayerRadius;
        var safe = new List<Vector2>();
        for (float r = rc + 0.05f; r <= rMax + 1e-3f; r += 0.25f)
        {
            float m = SafeAngleMargin(r);
            float lo = w / 2 + m, hi = MathF.Tau / k - w / 2 - m;
            for (float a = lo; a <= hi + 1e-4f; a += 0.02f)
            {
                safe.Add(new Vector2(MathF.Cos(a), MathF.Sin(a)) * r);
                safe.Add(new Vector2(MathF.Cos(-a), MathF.Sin(-a)) * r);
            }
        }
        float worst = 0;
        for (float r = rc + 0.05f; r <= rMax + 1e-3f; r += 0.5f)
            for (float a = 0; a <= w / 2 + 1e-4f; a += 0.05f)
            {
                var p = new Vector2(MathF.Cos(a), MathF.Sin(a)) * r;
                float best = float.MaxValue;
                foreach (var q in safe) best = MathF.Min(best, PathLength(p, q, rc));
                worst = MathF.Max(worst, best);
            }
        lock (WorstCache) WorstCache[(k, w, ro)] = worst;
        return worst;
    }

    /// <summary>Angle beyond a sector edge that counts as safely out (player centre decides, plus slack).</summary>
    public static float SafeAngleMargin(float r) => 0.05f + 0.25f / MathF.Max(r, 1f);

    /// <summary>Walking distance from p to q around a solid circle of radius rc at the origin.</summary>
    public static float PathLength(Vector2 p, Vector2 q, float rc)
    {
        Vector2 d = q - p;
        float l2 = d.LengthSquared();
        if (l2 < 1e-10f) return 0;
        float t = Math.Clamp(-Vector2.Dot(p, d) / l2, 0, 1);
        if ((p + d * t).Length() >= rc) return MathF.Sqrt(l2);
        float rp = MathF.Max(p.Length(), rc), rq = MathF.Max(q.Length(), rc);
        float ang = MathF.Abs(WrapAngle(MathF.Atan2(p.Y, p.X) - MathF.Atan2(q.Y, q.X)))
                    - MathF.Acos(rc / rp) - MathF.Acos(rc / rq);
        return MathF.Sqrt(rp * rp - rc * rc) + MathF.Sqrt(rq * rq - rc * rc) + rc * MathF.Max(0, ang);
    }

    /// <summary>Count phase: angle travelled since the countdown started (unsigned).</summary>
    private float CountTravel(float tau)
    {
        float w0 = MathF.Abs(_spin);
        if (tau <= _coast) return w0 * tau;
        float s = MathF.Min(tau - _coast, _brake);
        return w0 * _coast + w0 * s - 0.5f * _alpha * s * s;
    }

    private float CountSpeed(float tau) =>
        tau <= _coast ? MathF.Abs(_spin) : MathF.Max(0, MathF.Abs(_spin) - _alpha * (tau - _coast));

    /// <summary>Where the sector will stop this wave (valid in the count phase).</summary>
    public float StopAngle => WrapAngle(_countA0 + MathF.Sign(_spin) * CountTravel(CountdownSeconds));

    private bool Braking => _phase == Phase.Count && _phaseTicks * Dt > _coast;

    /// <summary>Current angular velocity (signed) and acceleration, as sent in frames.</summary>
    public (float Av, float Aa) SpinState()
    {
        if (_phase == Phase.Sweep) return (_spin, 0);
        if (_phase != Phase.Count) return (0, 0);
        float tau = _phaseTicks * Dt;
        float sp = CountSpeed(tau);
        return (MathF.Sign(_spin) * sp, Braking && sp > 0 ? -MathF.Sign(_spin) * _alpha : 0);
    }

    private (int K, float Width) CurrentCoverage() => Coverage(Practice ? _wave % WaveCap : _wave);

    private void SetPhase(Phase p, int len) { _phase = p; _phaseTicks = 0; _phaseLen = len; }

    private bool OnFloor(int i) => !Gone[i] && _st[i] == St.Stand;

    public bool InSector(float angle, float sectorAngle)
    {
        var (k, w) = CurrentCoverage();
        for (int m = 0; m < k; m++)
            if (MathF.Abs(WrapAngle(angle - sectorAngle - m * MathF.Tau / k)) <= w / 2) return true;
        return false;
    }

    protected override void OnTick(PlayerInput[] inputs)
    {
        // sector + phases
        bool wasBraking = Braking;
        _phaseTicks++;
        if (_phase == Phase.Sweep) _angle = WrapAngle(_angle + _spin * Dt);
        else if (_phase == Phase.Count)   // analytic, so it lands exactly on StopAngle at the last tick
            _angle = WrapAngle(_countA0 + MathF.Sign(_spin) * CountTravel(_phaseTicks * Dt));
        if (_phaseTicks >= _phaseLen) AdvancePhase();
        else if (_phase == Phase.Count)
        {
            if (!wasBraking && Braking) Emit("brake");
            int left = _phaseLen - _phaseTicks;
            // ticks for the last 3 s while standing where the sector will stop (once the slow-down shows it)
            float danger = Braking ? StopAngle : _angle;
            if (left is 3 * Hz or 2 * Hz or 1 * Hz)
                for (int i = 0; i < N; i++)
                    if (OnFloor(i) && InSector(MathF.Atan2(_pos[i].Y, _pos[i].X), danger))
                        Haptic(i, Haptics.Tick, 0.5f + 0.25f * (3 - left / Hz), buzz: false);
        }

        // movement
        float k = 1 - MathF.Exp(-MoveResponse * Dt);
        for (int i = 0; i < N; i++)
        {
            if (!OnFloor(i)) continue;
            var stick = ClampLen(new Vector2(inputs[i].StickX, inputs[i].StickY), 1f);
            _vel[i] += (stick * MoveSpeed - _vel[i]) * k;
            _pos[i] += _vel[i] * Dt;
            if (_vel[i].LengthSquared() > 0.25f) _yaw[i] = MathF.Atan2(_vel[i].Y, _vel[i].X);
        }

        // light pushing
        _hash.Clear();
        for (int i = 0; i < N; i++) if (OnFloor(i)) _hash.Insert(i, _pos[i]);
        _hash.Pairs(_pairs);
        foreach (var (a, b) in _pairs)
        {
            Vector2 d = _pos[b] - _pos[a];
            float dist = d.Length(), min = PlayerRadius * 2;
            if (dist >= min) continue;
            Vector2 n = dist > 1e-5f ? d / dist : Vector2.UnitX;
            Vector2 push = n * (min - dist) * PushShare;
            _pos[a] -= push; _pos[b] += push;
            // a bit of momentum transfer so running into someone shoves them
            Vector2 rel = _vel[a] - _vel[b];
            float vn = Vector2.Dot(rel, n);
            if (vn > 0) { _vel[b] += n * vn * 0.35f; _vel[a] -= n * vn * 0.35f; }
        }

        // keep on the ring (pillar is solid, outer wall)
        for (int i = 0; i < N; i++)
        {
            if (!OnFloor(i)) continue;
            float r = _pos[i].Length();
            float rMin = PillarRadius + PlayerRadius, rMax = _ro - PlayerRadius;
            if (r < rMin) _pos[i] = r > 1e-4f ? _pos[i] / r * rMin : new Vector2(rMin, 0);
            else if (r > rMax) _pos[i] = _pos[i] / r * rMax;
        }

        // falling / respawn
        for (int i = 0; i < N; i++)
        {
            if (Gone[i] || _st[i] == St.Stand) continue;
            _stTicks[i]++;
            if (_st[i] == St.Fall)
            {
                _vy[i] -= 20f * Dt; _y[i] += _vy[i] * Dt;
                if (_stTicks[i] >= FallTicks) _st[i] = St.Out;
            }
            if (Practice && _stTicks[i] >= RespawnTicks) Respawn(i);
        }
    }

    private void AdvancePhase()
    {
        switch (_phase)
        {
            case Phase.Sweep:
            {
                SetPhase(Phase.Count, (int)(CountdownSeconds * Hz));
                var (k, w) = CurrentCoverage();
                _countA0 = _angle;
                _coast = MathF.Floor(CoastSeconds(Practice ? _wave % WaveCap : _wave, k, w) * Hz) / Hz;
                _brake = CountdownSeconds - _coast;
                _alpha = MathF.Abs(_spin) / _brake;
                Emit("count");
                for (int i = 0; i < N; i++) if (OnFloor(i)) Haptic(i, Haptics.Tap, 0.6f);
                break;
            }
            case Phase.Count:
                SetPhase(Phase.Drop, (int)(DropSeconds * Hz));
                Emit("freeze");
                for (int i = 0; i < N; i++)
                {
                    if (!OnFloor(i)) continue;
                    if (InSector(MathF.Atan2(_pos[i].Y, _pos[i].X), _angle))
                    {
                        _st[i] = St.Fall; _stTicks[i] = 0; _vy[i] = 0; _vel[i] = Vector2.Zero;
                        MarkOut(i, _wave);
                        Emit("fell", i);
                        Haptic(i, Haptics.Out);
                    }
                }
                CheckEnd();
                break;
            case Phase.Drop:
                // the round ends once the last go's fallers have dropped through
                if (!Practice && _wave >= WaveCap - 1) { FinishByElimination(); return; }
                SetPhase(Phase.Rest, (int)(RestSeconds * Hz));
                break;
            case Phase.Rest:
                _wave++;
                if (!Practice && _wave >= WaveCap) { FinishByElimination(); return; }
                StartWave();
                break;
        }
    }

    private void Respawn(int i)
    {
        float mid = (PillarRadius + _ro) / 2;
        float a = (float)(Rng.NextDouble() * MathF.Tau);
        for (int tries = 0; tries < 8 && InSector(a, _angle); tries++) a = (float)(Rng.NextDouble() * MathF.Tau);
        _pos[i] = new Vector2(MathF.Cos(a), MathF.Sin(a)) * mid;
        _vel[i] = Vector2.Zero; _y[i] = 0; _vy[i] = 0;
        _st[i] = St.Stand; _stTicks[i] = 0;
        Emit("spawn", i);
    }

    protected override void OnQuit(int i)
    {
        if (_st[i] == St.Stand) _st[i] = St.Out;
    }

    protected override void CheckEnd()
    {
        if (Practice) return;
        int alive = 0;
        for (int i = 0; i < N; i++) if (OnFloor(i)) alive++;
        if (alive == 0 || (N >= 2 && alive <= 1)) FinishByElimination();
    }

    public override object Snapshot()
    {
        var pl = new TrapPlayer[N];
        for (int i = 0; i < N; i++)
        {
            int s = _st[i] == St.Fall ? 2 : Gone[i] || _st[i] == St.Out ? 3 : _vel[i].LengthSquared() > 0.25f ? 1 : 0;
            pl[i] = new TrapPlayer(P[i].PlayerId, R2(_pos[i].X), R2(_y[i]), R2(_pos[i].Y), R2(_yaw[i]), s);
        }
        var (k, w) = CurrentCoverage();
        float cd = _phase == Phase.Count ? R2((_phaseLen - _phaseTicks) * Dt) : 0;
        string ph = _phase switch { Phase.Sweep => "sweep", Phase.Count => "count", Phase.Drop => "drop", _ => "rest" };
        var (av, aa) = SpinState();
        return new TrapdoorFrame(TickNo, PillarRadius, R2(_ro), _wave + 1, WaveCap, ph, cd, R3(_angle),
            R3(av), R3(aa), k, R3(w), pl, RecentEvents());
    }

    public override PhoneFeedback PhoneFeedback(int playerId)
    {
        if (!Index.TryGetValue(playerId, out int i)) return new PhoneFeedback("spectate");
        if (Gone[i]) return new PhoneFeedback("out");
        bool won = IsFinished && Results.Any(r => r.PlayerId == playerId && r.Place == 1);
        string state = won ? "won" : _st[i] != St.Stand ? (Practice ? "respawn" : "out")
            : _phase == Phase.Count ? "countdown" : "move";
        string hint = _st[i] != St.Stand ? (Practice ? "mg.common.respawning" : "mg.common.watch")
            : _phase == Phase.Count ? "mg.trapdoor.hintCount" : "mg.trapdoor.hint";
        return Feedback(i, state, R2(Math.Min(1f, (_wave + 1) / (float)WaveCap)), null, hint);
    }

    public override PlayerInput BotInput(int playerId, Random rng, BotSkill level)
    {
        if (!Index.TryGetValue(playerId, out int i) || !OnFloor(i)) return PlayerInput.Idle;
        float skill = SkillFor(i, level);
        Vector2 p = _pos[i];
        float myA = MathF.Atan2(p.Y, p.X), myR = p.Length();
        float mid = (PillarRadius + _ro) / 2;

        if (_phase != Phase.Count) return Stick(Wander(i, level, rng));

        if (_botWave[i] != _wave)
        {
            _botWave[i] = _wave;
            _botErr[i] = Gauss(rng);                       // misjudgement this wave, scaled below
            _botReact[i] = 0.15f + (1 - skill) * 0.9f + (float)rng.NextDouble() * 0.3f;
            // the bot stops re-judging this many seconds before the freeze (humans commit too)
            _botCommit[i] = 0.6f + 2.2f * (1 - skill) + (float)rng.NextDouble() * 0.8f;
            if (level == BotSkill.Expert) _botCommit[i] = 0.5f + (float)rng.NextDouble() * 0.8f;   // reads it late
            // Easy bots sometimes completely misread the spin and run the wrong way
            if (level == BotSkill.Easy && rng.NextDouble() < 0.12) _botErr[i] *= 3f;
            _botPredSet[i] = false;
            // some bots make a late dash to another safe spot near the end (Easy most, Expert never)
            float lateP = level switch { BotSkill.Easy => 0.25f, BotSkill.Normal => 0.12f, BotSkill.Hard => 0.06f, _ => 0f };
            _botLateAt[i] = rng.NextDouble() < lateP ? 0.8f + (float)rng.NextDouble() * 0.7f : -1f;
            _botLateSide[i] = rng.Next(2) == 0 ? 1 : -1;
        }
        float elapsed = _phaseTicks * Dt;
        if (elapsed < _botReact[i]) return Stick(Wander(i, level, rng));   // keep milling about until it reacts

        float remaining = (_phaseLen - _phaseTicks) * Dt;
        float predicted;
        if (remaining <= _botCommit[i] && _botPredSet[i]) predicted = _botPred[i];
        else
        {
            // read the stop from what the wheel is doing: while it brakes, A + v²/(2a); while it still coasts, guess
            // that it starts braking now (an underestimate) and judge more loosely
            var (av, aa) = SpinState();
            bool seen = aa != 0 && elapsed - _coast >= 0.2f + (1 - skill) * 0.8f;   // takes a moment to notice
            float est = seen ? _angle + MathF.Sign(av) * av * av / (2 * MathF.Abs(aa))
                             : _angle + av * remaining / 2;
            float sigma = (0.3f + (1 - skill) * 1.2f) * (0.6f + 0.4f * remaining / CountdownSeconds) * (seen ? 1f : 1.6f);
            sigma *= 0.7f + 0.06f * MathF.Abs(_spin);      // a faster wheel is harder to read
            if (level == BotSkill.Expert) sigma *= 1.1f;   // sharp reads, but still fallible
            predicted = est + _botErr[i] * sigma;
            _botPred[i] = predicted; _botPredSet[i] = true;
        }

        var (k, w) = CurrentCoverage();
        float margin = 0.12f + 0.25f * skill + PlayerRadius / MathF.Max(myR, 1f);
        float spinDir = MathF.Sign(_spin);
        float trail = Trait(i, 3);   // how much this bot likes "trailing the zone" (standing just behind it)
        bool lateNow = _botLateAt[i] > 0 && remaining <= _botLateAt[i];
        float reachA = remaining * MoveSpeed * 0.8f / MathF.Max(myR, 1f);
        // pick the closest angle that is at least `margin` outside every predicted sector
        float bestA = myA, bestCost = float.MaxValue;
        for (int s = 0; s < 72; s++)
        {
            float a = s * MathF.Tau / 72;
            float clear = float.MaxValue;
            for (int m = 0; m < k; m++)
                clear = MathF.Min(clear, MathF.Abs(WrapAngle(a - predicted - m * MathF.Tau / k)) - w / 2);
            if (clear < margin) continue;
            float d = WrapAngle(a - myA);
            float cost = MathF.Abs(d) - 0.05f * MathF.Min(clear, 0.6f);
            // just behind the trailing edge of the stop (the wheel turns away from there)
            float behind = WrapAngle(a - (predicted - spinDir * w / 2));
            if (behind * spinDir < 0 && behind * spinDir > -0.7f) cost -= 0.12f * trail;
            if (lateNow)
            {
                // late dash: head for a safe spot off to one side, if it can still be reached
                if (d * _botLateSide[i] < 0.25f || MathF.Abs(d) > reachA) continue;
                cost = MathF.Abs(d - _botLateSide[i] * 0.5f);
            }
            if (cost < bestCost) { bestCost = cost; bestA = a; }
        }
        if (lateNow && bestCost == float.MaxValue) { _botLateAt[i] = -1; return BotInput(playerId, rng, level); }
        float da = WrapAngle(bestA - myA);
        Vector2 rad = myR > 1e-3f ? p / myR : Vector2.UnitX;
        Vector2 tan = new(-rad.Y, rad.X);
        float arc = da * myR;
        float wantR = mid + 0.6f + (Trait(i, 5) - 0.5f) * 1.6f;   // not everyone at the same radius
        Vector2 dir = tan * Math.Clamp(arc * 1.5f, -1, 1) + rad * Math.Clamp((wantR - myR) * 0.8f, -1, 1) * 0.5f;
        if (MathF.Abs(arc) < 0.15f && MathF.Abs(wantR - myR) < 1.5f)
        {
            // there: nervous shuffling, more as the countdown runs out (calm Experts barely)
            float restless = Restless(i, level);
            float amp = (0.15f + 0.35f * restless) * (level == BotSkill.Expert ? 0.5f : 1f) * (1.3f - remaining / CountdownSeconds);
            float wob = MathF.Sin(TickNo * Dt * (4f + 3f * Trait(i, 7)) + Trait(i, 8) * MathF.Tau);
            dir = dir * 0.3f + tan * wob * amp + rad * Gauss(rng) * 0.1f * restless;
        }
        return Stick(dir);
    }

    /// <summary>How fidgety a bot is (deterministic per bot): Easy bots more, Experts calmer.</summary>
    private float Restless(int i, BotSkill level)
    {
        float r = Trait(i, 1);
        return level switch { BotSkill.Easy => 0.5f + 0.5f * r, BotSkill.Expert => 0.6f * r, _ => r };
    }

    /// <summary>
    /// Life-like milling about while nothing needs doing (wheel sweeping, or before the bot reacts to the countdown):
    /// jogs in loops round the ring, pauses, changes direction, tags along behind a neighbour; Easy bots now and then
    /// sprint the wrong way. Modes and their timing come from the bot's rng, so nobody moves in sync.
    /// </summary>
    private Vector2 Wander(int i, BotSkill level, Random rng)
    {
        Vector2 p = _pos[i];
        float r = MathF.Max(p.Length(), 1e-3f);
        Vector2 rad = p / r, tan = new(-rad.Y, rad.X);
        float restless = Restless(i, level);
        float rIn = PillarRadius + PlayerRadius + 0.4f, rOut = _ro - PlayerRadius - 0.4f;
        if (--_botModeTicks[i] <= 0)
        {
            double roll = rng.NextDouble();
            double pPause = 0.12 + 0.3 * (1 - restless), pFollow = 0.2, pWrong = level == BotSkill.Easy ? 0.12 : 0;
            _botMode[i] = roll < pPause ? 1 : roll < pPause + pFollow ? 2 : roll < pPause + pFollow + pWrong ? 3 : 0;
            _botModeTicks[i] = (int)((0.6 + rng.NextDouble() * (2.5 - 1.2 * restless)) * Hz);
            if (rng.NextDouble() < 0.35) _botDir[i] = -_botDir[i];
            _botRad[i] = rIn + (float)rng.NextDouble() * (rOut - rIn);
        }
        float speed = 0.35f + 0.45f * restless;
        // loops: the target radius swings in and out while jogging
        float loopR = _botRad[i] + MathF.Sin(TickNo * Dt * (1.2f + Trait(i, 9)) + Trait(i, 10) * MathF.Tau) * 0.9f;
        loopR = Math.Clamp(loopR, rIn, rOut);
        Vector2 radial = rad * Math.Clamp((loopR - r) * 0.8f, -1, 1);
        switch (_botMode[i])
        {
            case 1:   // hesitate: shuffle on the spot
                return rad * Gauss(rng) * 0.08f + tan * Gauss(rng) * 0.12f * (0.5f + restless);
            case 2:   // tag along a little behind the nearest player
            {
                int near = -1; float best = 5f;
                for (int j = 0; j < N; j++)
                {
                    if (j == i || !OnFloor(j)) continue;
                    float d = Vector2.Distance(p, _pos[j]);
                    if (d < best) { best = d; near = j; }
                }
                if (near < 0) goto default;
                Vector2 behind = _pos[near] - _vel[near] * 0.25f;
                Vector2 to = behind - p;
                if (to.Length() < 0.9f) return tan * _botDir[i] * 0.2f + radial * 0.3f;
                return ClampLen(to, 1f) * speed + radial * 0.2f;
            }
            case 3:   // Easy: sudden wrong-way sprint
                return tan * -_botDir[i] * 0.95f + radial * 0.3f;
            default:  // jog round the ring
                return tan * _botDir[i] * speed + radial * 0.5f + tan * Gauss(rng) * 0.05f;
        }
    }
}
