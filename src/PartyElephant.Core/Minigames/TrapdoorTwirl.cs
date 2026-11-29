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
/// <param name="Av">Sector angular velocity (rad/s, + = counter-clockwise; 0 while frozen).</param>
/// <param name="K">Number of sectors, evenly spaced (1 or 2).</param>
/// <param name="Sw">Width of each sector (rad).</param>
/// <param name="Ev">"count", "freeze", "fell", "spawn", "quit", "end".</param>
public sealed record TrapdoorFrame(int T, float Ri, float Ro, int W, int Wn, string Ph, float Cd, float A, float Av,
    int K, float Sw, TrapPlayer[] Pl, FrameEvent[] Ev);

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
    public const int WaveCap = 8;
    public const float SweepMin = 2f, SweepMax = 5f;   // unpredictable wait before the countdown
    public const float CountdownSeconds = 5f;
    public const float DropSeconds = 1.5f, RestSeconds = 1.5f;
    public const float BaseSpin = 0.7f, SpinPerWave = 0.3f;   // rad/s
    public const int FallTicks = 60;

    public static float OuterRadius(int n) => PillarRadius + 3f + 0.9f * MathF.Sqrt(Math.Max(1, n));

    public static (int K, float Width) Coverage(int wave0) =>
        wave0 < 2 ? (1, MathF.PI / 2) : wave0 < 5 ? (2, MathF.PI / 2) : (1, MathF.PI);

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
    private float _angle, _spin;
    private readonly SpatialHash _hash = new(PlayerRadius * 2.5f);
    private readonly List<(int A, int B)> _pairs = new();
    // bot memory
    private int[] _botWave = [];
    private float[] _botErr = [], _botReact = [], _botHome = [], _botCommit = [], _botPred = [];
    private bool[] _botPredSet = [];

    public int Wave => _wave;

    protected override void OnStart()
    {
        _pos = new Vector2[N]; _vel = new Vector2[N]; _yaw = new float[N]; _y = new float[N]; _vy = new float[N];
        _st = new St[N]; _stTicks = new int[N];
        _botWave = Enumerable.Repeat(-1, N).ToArray(); _botErr = new float[N]; _botReact = new float[N]; _botHome = new float[N];
        _botCommit = new float[N]; _botPred = new float[N]; _botPredSet = new bool[N];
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
        _spin = (BaseSpin + SpinPerWave * w) * (Rng.Next(2) == 0 ? 1 : -1);
        SetPhase(Phase.Sweep, (int)((SweepMin + Rng.NextDouble() * (SweepMax - SweepMin)) * Hz));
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
        if (_phase is Phase.Sweep or Phase.Count) _angle = WrapAngle(_angle + _spin * Dt);
        _phaseTicks++;
        if (_phaseTicks >= _phaseLen) AdvancePhase();
        else if (_phase == Phase.Count)
        {
            int left = _phaseLen - _phaseTicks;
            if (left is 3 * Hz or 2 * Hz or 1 * Hz)
                for (int i = 0; i < N; i++)
                    if (OnFloor(i) && InSector(MathF.Atan2(_pos[i].Y, _pos[i].X), _angle))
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
                SetPhase(Phase.Count, (int)(CountdownSeconds * Hz));
                Emit("count");
                for (int i = 0; i < N; i++) if (OnFloor(i)) Haptic(i, Haptics.Tap, 0.6f);
                break;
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
        bool moving = _phase is Phase.Sweep or Phase.Count;
        return new TrapdoorFrame(TickNo, PillarRadius, R2(_ro), _wave + 1, WaveCap, ph, cd, R3(_angle),
            moving ? R3(_spin) : 0, k, R3(w), pl, RecentEvents());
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

        if (_phase != Phase.Count)
        {
            // idle: drift toward a home radius, small random shuffle
            float dr = _botHome[i] - myR;
            Vector2 radial = myR > 1e-3f ? p / myR : Vector2.UnitX;
            Vector2 tang = new(-radial.Y, radial.X);
            return Stick(radial * Math.Clamp(dr, -1, 1) * 0.6f + tang * Gauss(rng) * 0.3f);
        }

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
        }
        float elapsed = _phaseTicks * Dt;
        if (elapsed < _botReact[i]) return Stick(Vector2.Zero);

        float remaining = (_phaseLen - _phaseTicks) * Dt;
        float predicted;
        if (remaining <= _botCommit[i] && _botPredSet[i]) predicted = _botPred[i];
        else
        {
            float sigma = (0.2f + (1 - skill) * 0.9f) * (0.5f + 0.5f * MathF.Abs(_spin)) * (0.5f + remaining / CountdownSeconds);
            if (level == BotSkill.Expert) sigma *= 1.1f;   // sharp reads, but still fallible
            predicted = _angle + _spin * remaining + _botErr[i] * sigma;
            _botPred[i] = predicted; _botPredSet[i] = true;
        }

        var (k, w) = CurrentCoverage();
        float margin = 0.12f + 0.25f * skill + PlayerRadius / MathF.Max(myR, 1f);
        // pick the closest angle that is at least `margin` outside every predicted sector
        float bestA = myA, bestCost = float.MaxValue;
        for (int s = 0; s < 72; s++)
        {
            float a = s * MathF.Tau / 72;
            float clear = float.MaxValue;
            for (int m = 0; m < k; m++)
                clear = MathF.Min(clear, MathF.Abs(WrapAngle(a - predicted - m * MathF.Tau / k)) - w / 2);
            if (clear < margin) continue;
            float cost = MathF.Abs(WrapAngle(a - myA)) - 0.05f * MathF.Min(clear, 0.6f);
            if (cost < bestCost) { bestCost = cost; bestA = a; }
        }
        float da = WrapAngle(bestA - myA);
        Vector2 rad = myR > 1e-3f ? p / myR : Vector2.UnitX;
        Vector2 tan = new(-rad.Y, rad.X);
        float arc = da * myR;
        Vector2 dir = tan * Math.Clamp(arc * 1.5f, -1, 1) + rad * Math.Clamp((mid + 0.6f - myR) * 0.8f, -1, 1) * 0.5f;
        if (MathF.Abs(arc) < 0.15f && MathF.Abs(mid - myR) < 1.5f) dir *= 0.3f;
        return Stick(dir);
    }
}
