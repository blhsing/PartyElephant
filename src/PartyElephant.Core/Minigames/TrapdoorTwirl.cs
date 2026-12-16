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
/// <param name="Do">Doors open 0..1 (1 wide open, 0 shut). The open quarters are holes while Do is above 0: from the freeze
/// to the end of the drop phase; the doors swing shut over its last 0.3 s and are shut exactly when "rest" begins.</param>
/// <param name="Fa">Flap open angle (rad): 0 shut … π/2 hanging down. See PROTOCOL for the flap geometry.</param>
/// <param name="Ev">"count", "brake" (slow-down starts), "freeze" (flaps start opening), "fell", "flung" (thrown up by a
/// closing flap), "land", "spawn", "quit", "end".</param>
public sealed record TrapdoorFrame(int T, float Ri, float Ro, int W, int Wn, string Ph, float Cd, float A, float Av,
    float Aa, int K, float Sw, float Do, float Fa, TrapPlayer[] Pl, FrameEvent[] Ev);

/// <param name="R">Facing yaw, atan2(vz, vx).</param>
/// <param name="S">0 standing, 1 walking, 2 falling, 3 out (hide), 4 on a tilted flap (sliding; Y below 0),
/// 5 airborne (flung by a closing flap; Y above 0).</param>
public readonly record struct TrapPlayer(int Id, float X, float Y, float Z, float R, int S);

/// <summary>
/// Phone view of Trapdoor Twirl (PROTOCOL "Phone views", message `view`): the whole stage, the same for every phone and for the
/// browser TV view (spectators), so a phone can redraw the TV screen. Sampled about 10–15 times a second (see
/// <see cref="TrapdoorTwirl.ViewEveryTicks"/>), integers to keep it small (≈ 0.25 KB + 5 numbers per player).
/// </summary>
/// <param name="N">Sim tick of this sample (the message's `k` may be a few ticks later: interpolate on N).</param>
/// <param name="W">Current wave, 1-based.</param>
/// <param name="Ph">Phase: 0 sweep, 1 count, 2 drop, 3 rest.</param>
/// <param name="Cd">Countdown left in centiseconds during the count, else 0.</param>
/// <param name="A">Angle of the first danger sector's centre (mrad, 0..2π·1000).</param>
/// <param name="Av">Sector angular velocity (mrad/s, signed).</param>
/// <param name="Aa">Angular acceleration (mrad/s², signed; non-zero while braking).</param>
/// <param name="Sk">Number of sectors (1 or 2).</param>
/// <param name="Sw">Sector width (mrad).</param>
/// <param name="Fa">Flap open angle (mrad, 0 shut … 1571 hanging down).</param>
/// <param name="P">Five integers per player, in <paramref name="Ids"/> order: x, z, y (cm, sim axes: the ring in x/z, y up), facing yaw
/// atan2(vz, vx) (mrad), state (TrapPlayer.S: 0 stand, 1 walk, 2 fall, 3 out, 4 on a tilted flap, 5 airborne).</param>
/// <param name="Ev">Recent events (TrapdoorFrame's kinds plus shove / shoved; each stays 20 ticks, dedupe by t + k + p); null when none.</param>
/// <param name="Win">Once the round is over: the winners' player ids.</param>
/// <param name="Ids">Full messages only: the player ids, the order of <paramref name="P"/>.</param>
/// <param name="Sl">Full messages only: the players' slots (MinigamePlayer.Slot), same order.</param>
/// <param name="Ri">Full only: pillar radius (m).</param>
/// <param name="Ro">Full only: outer floor radius (m).</param>
/// <param name="Wn">Full only: wave cap.</param>
/// <param name="Pr">Full only: 1 in practice.</param>
/// <param name="Ak">Own-avatar prediction (PROTOCOL "Own-avatar prediction"; only in the view of a player in the round): the <c>seq</c> of
/// this player's <c>in</c> packet that tick <paramref name="N"/> ran on (0 = none yet).</param>
/// <param name="An">How many ticks in a row, up to and including <paramref name="N"/>, the sim ran on that packet.</param>
/// <param name="Mx">This player's movement state at <paramref name="N"/>: [vx, vz, kbx, kbz] (cm/s: walking and knock-back velocity),
/// lunge ticks left, lunge direction [x, z] (thousandths), shove cooldown ticks, stagger ticks, buttons of the packet tick N ran on.</param>
public sealed record TrapdoorView(int N, int W, int Ph, int Cd, int A, int Av, int Aa, int Sk, int Sw, int Fa, int[] P,
    FrameEvent[]? Ev = null, int[]? Win = null, int[]? Ids = null, int[]? Sl = null, float? Ri = null, float? Ro = null, int? Wn = null,
    int? Pr = null, int? Ak = null, int? An = null, int[]? Mx = null);

public sealed class TrapdoorTwirl : SimBase
{
    public const string Id = "trapdoor";
    public override MinigameInfo Info { get; } =
        new(Id, "陷阱轉轉樂", "Trapdoor Twirl", ScreenLayout.Shared, ControlScheme.StickDash, false, 1, 36);

    // ---- tuning ----
    public const float PillarRadius = 2.2f;
    public const float PlayerRadius = 0.45f;
    public const float MoveSpeed = 4.5f;
    public const float MoveResponse = 12f;     // 1/s velocity smoothing
    public const float PushShare = 0.5f;       // fraction of overlap resolved per tick (soft push)
    public const int WaveCap = 6;              // a round is exactly six goes
    public const float SweepMin = 2f, SweepMax = 5f;   // unpredictable wait before the countdown
    public const float CountdownSeconds = 5f;
    public const float DropSeconds = 1.5f, RestSeconds = 1.5f;   // doors open (holes) for the whole drop phase
    // hinged flaps: each open quarter = two flaps, hinged at the inner and outer edge, meeting at mid-radius,
    // opening downward. Open fast at the freeze, stay open through "drop", close more slowly at the start of "rest".
    public const float FlapOpenSeconds = 0.25f, FlapCloseSeconds = 0.7f;
    public const float FlapFallAngle = 70f * MathF.PI / 180f;   // steeper than this: nobody can stay on
    public const float FlapFriction = 0.35f;     // slides once the slope beats it (≈ 19°)
    public const float FlapControl = 0.35f;      // how much the stick still works on a slope
    public const float LiftFling = 2.5f;         // m/s upward surface speed under a player that throws them into a hop
    public const float FlingMax = 5f;            // the hop is capped (wide outer wedges would throw people sky-high)
    // shove (button A): short lunge; whoever it hits staggers (little control) and is knocked back ≈ 1.9 m
    public const float LungeSpeed = 3f;          // m/s extra while lunging
    public const int LungeTicks = 12;            // 0.2 s
    public const int ShoveCooldownTicks = 120;   // 2 s
    public const float ShoveKnock = 6.0f;        // m/s knockback for a square hit (scaled by alignment)
    public const int StaggerTicks = 24;          // 0.4 s of weak control after being shoved, so the victim cannot just walk it off
    public const float StaggerControl = 0.2f;
    public const float ShoveRecoil = 0.8f;       // m/s back onto the shover
    public const float KnockFriction = 3.2f;     // 1/s decay: a 6 m/s knock carries ≈ 1.9 m
    public const float Gravity = 9.8f;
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

    private enum St { Stand, Fall, Out, Air }
    private enum Phase { Sweep, Count, Drop, Rest }

    private Vector2[] _pos = [], _vel = [];
    private float[] _yaw = [], _y = [], _vy = [];
    private St[] _st = [];
    private int[] _stTicks = [];
    // shove: lunge timer/direction, cooldown, decaying knockback velocity
    private Vector2[] _kb = [], _lungeDir = [];
    private int[] _lunge = [], _shoveCd = [], _stagger = [];
    private bool[] _lungeHit = [];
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
    private int[] _botHoleWave = [];
    private bool[] _botBlunder = [];

    public int Wave => _wave;
    /// <summary>Goes 1–2: one quarter open; 3–4: two opposite quarters; 5–6: three quarters (one safe quarter, centred at a + π).</summary>
    public static int Goes => WaveCap;

    protected override void OnStart()
    {
        _pos = new Vector2[N]; _vel = new Vector2[N]; _yaw = new float[N]; _y = new float[N]; _vy = new float[N];
        _st = new St[N]; _stTicks = new int[N];
        _kb = new Vector2[N]; _lungeDir = new Vector2[N]; _lunge = new int[N]; _shoveCd = new int[N]; _stagger = new int[N]; _lungeHit = new bool[N];
        _botWave = Enumerable.Repeat(-1, N).ToArray(); _botErr = new float[N]; _botReact = new float[N]; _botHome = new float[N];
        _botCommit = new float[N]; _botPred = new float[N]; _botPredSet = new bool[N];
        _botMode = new int[N]; _botModeTicks = new int[N]; _botDir = new int[N]; _botLateSide = new int[N];
        _botRad = new float[N]; _botLateAt = Enumerable.Repeat(-1f, N).ToArray();
        _botHoleWave = Enumerable.Repeat(-1, N).ToArray(); _botBlunder = new bool[N];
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
            bool onSlope = OnTiltedFlap(i);
            if (_shoveCd[i] > 0) _shoveCd[i]--;
            _kb[i] *= MathF.Exp(-KnockFriction * Dt);
            if (Pressed(i, inputs[i], Buttons.A) && _shoveCd[i] == 0 && !onSlope)
            {
                // shove: lunge along the stick (or where I'm facing)
                _lungeDir[i] = stick.LengthSquared() > 0.04f ? Vector2.Normalize(stick)
                    : new Vector2(MathF.Cos(_yaw[i]), MathF.Sin(_yaw[i]));
                _lunge[i] = LungeTicks; _lungeHit[i] = false; _shoveCd[i] = ShoveCooldownTicks;
                Emit("shove", i);
            }
            float grip = (onSlope ? FlapControl : 1f) * (_stagger[i] > 0 ? StaggerControl : 1f);   // weak footing on a slope, or staggering
            if (_stagger[i] > 0) _stagger[i]--;
            _vel[i] += (stick * MoveSpeed - _vel[i]) * k * grip;
            _pos[i] += (_vel[i] + _kb[i]) * Dt;
            if (_lunge[i] > 0) { _lunge[i]--; _pos[i] += _lungeDir[i] * LungeSpeed * Dt; }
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
            if (dist < min + 0.08f)
            {
                Vector2 nn = dist > 1e-5f ? d / dist : Vector2.UnitX;
                ShoveHit(a, b, nn);
                ShoveHit(b, a, -nn);
            }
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

        // hinged flaps: sliding, falling through, being lifted or flung; and players in a hop
        if (!IsFinished) FlapPhysics();

        // falling / respawn
        for (int i = 0; i < N; i++)
        {
            if (Gone[i] || _st[i] is St.Stand or St.Air) continue;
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
                Emit("freeze");   // the flaps start to swing open now (see FlapPhysics)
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

    /// <summary>
    /// Open angle of every flap (rad, 0 shut … π/2 hanging straight down). Opens linearly over
    /// <see cref="FlapOpenSeconds"/> from the freeze, stays open through "drop", closes linearly over
    /// <see cref="FlapCloseSeconds"/> from the start of "rest"; shut otherwise.
    /// </summary>
    public float FlapAngle
    {
        get
        {
            float t = _phaseTicks * Dt;
            if (_phase == Phase.Drop) return MathF.PI / 2 * MathF.Min(1, t / FlapOpenSeconds);
            if (_phase == Phase.Rest) return MathF.PI / 2 * MathF.Max(0, 1 - t / FlapCloseSeconds);
            return 0;
        }
    }

    /// <summary>dθ/dt of the flaps (rad/s): + opening, − closing.</summary>
    private float FlapRate
    {
        get
        {
            float t = _phaseTicks * Dt;
            if (_phase == Phase.Drop && t < FlapOpenSeconds) return MathF.PI / 2 / FlapOpenSeconds;
            if (_phase == Phase.Rest && t < FlapCloseSeconds) return -MathF.PI / 2 / FlapCloseSeconds;
            return 0;
        }
    }

    /// <summary>Doors open 0..1 (= flap angle / 90°). The open quarters are live (tilting or gaping) while above 0.</summary>
    public float DoorsOpen => FlapAngle / (MathF.PI / 2);

    /// <summary>Dev/test only: a player's movement state (the phone's prediction parity test).</summary>
    public (Vector2 Pos, Vector2 Vel, float Yaw, Vector2 Kb, int Lunge, int ShoveCd, int Stagger) DebugMove(int playerId)
    {
        int i = Index[playerId];
        return (_pos[i], _vel[i], _yaw[i], _kb[i], _lunge[i], _shoveCd[i], _stagger[i]);
    }

    /// <summary>Dev/test only: put a player (back) on its feet at a floor position with a velocity.</summary>
    public void DebugSetPlayer(int playerId, Vector2 pos, Vector2 vel)
    {
        int i = Index[playerId];
        _pos[i] = pos; _vel[i] = vel; _y[i] = 0; _vy[i] = 0; _st[i] = St.Stand; _stTicks[i] = 0; _kb[i] = Vector2.Zero; _lunge[i] = 0;
    }

    /// <summary>
    /// Double doors: every open quarter is two wedge flaps, each half the quarter wide, hinged along the quarter's two
    /// radial side edges and swinging down to meet at the quarter's centre seam (a 270° trap = three quarter-doors =
    /// six flaps). For a point over an open quarter returns the flap's hinge angle, its width at this radius (hinge →
    /// seam, arc length), the arc distance from the hinge, and the tangential direction toward the seam.
    /// </summary>
    private bool OverFlap(Vector2 p, out float hinge, out float len, out float fromHinge, out Vector2 towardGap)
    {
        float r = p.Length();
        hinge = len = fromHinge = 0; towardGap = Vector2.Zero;
        if (r < 1e-4f) return false;
        float a = MathF.Atan2(p.Y, p.X);
        var (k, w) = CurrentCoverage();
        int q = Math.Max(1, (int)MathF.Round(w / (MathF.PI / 2)));
        float sub = w / q;
        for (int s = 0; s < k; s++)
        {
            float centre = _angle + s * MathF.Tau / k;
            float rel = WrapAngle(a - centre);
            if (MathF.Abs(rel) > w / 2) continue;
            int j = Math.Clamp((int)MathF.Floor((rel + w / 2) / sub), 0, q - 1);
            float seam = -w / 2 + (j + 0.5f) * sub;          // this quarter's centre line (relative angle)
            float d = rel - seam;                             // −sub/2 … +sub/2
            float side = d >= 0 ? 1 : -1;                     // which of the pair
            hinge = centre + seam + side * sub / 2;
            len = sub / 2 * r;
            fromHinge = (sub / 2 - MathF.Abs(d)) * r;
            Vector2 tan = new Vector2(-p.Y, p.X) / r;         // counter-clockwise tangent
            towardGap = tan * -side;
            return true;
        }
        return false;
    }

    /// <summary>Fraction of the body radius that must hang past an open quarter's edge to fall.</summary>
    public const float EdgeOverhang = 0.5f;

    /// <summary>True when the body (centre ± <see cref="EdgeOverhang"/> × radius) reaches into an open quarter.</summary>
    private bool BodyOverOpenSector(Vector2 p)
    {
        float r = p.Length();
        if (r < 1e-4f) return false;
        float a = MathF.Atan2(p.Y, p.X);
        var (k, w) = CurrentCoverage();
        float reach = w / 2 + EdgeOverhang * PlayerRadius / MathF.Max(r, 1f);   // sector half-width + overhang
        for (int s = 0; s < k; s++)
        {
            float centre = _angle + s * MathF.Tau / k;
            if (MathF.Abs(WrapAngle(a - centre)) <= reach) return true;
        }
        return false;
    }

    private bool OnTiltedFlap(int i) => FlapAngle > 0 && OverFlap(_pos[i], out _, out _, out _, out _);

    /// <summary>
    /// Players over an open quarter stand on a tilted flap: they slide toward the gap (gravity along the slope minus
    /// friction), are carried by a closing flap, and fall once past the flap's free edge or when it passes
    /// <see cref="FlapFallAngle"/>; a closing flap that rises fast under them throws them into a ballistic hop.
    /// Airborne players fly (no steering) and land on the floor, back on a flap, or fall through a gap.
    /// Everyone who drops in the same go ties.
    /// </summary>
    private void FlapPhysics()
    {
        float th = FlapAngle, rate = FlapRate;
        for (int i = 0; i < N; i++)
        {
            if (Gone[i]) continue;
            if (_st[i] == St.Air)
            {
                _vy[i] -= Gravity * Dt;
                _y[i] += _vy[i] * Dt;
                _pos[i] += _vel[i] * Dt;
                float r = _pos[i].Length(), rMax = _ro - PlayerRadius, rMin = PillarRadius + PlayerRadius;
                if (r > rMax) _pos[i] *= rMax / r; else if (r < rMin && r > 1e-4f) _pos[i] *= rMin / r;
                if (_vy[i] >= 0) continue;
                if (th > 0 && OverFlap(_pos[i], out _, out float l, out float h, out _))
                {
                    if (h > l * MathF.Cos(th)) { Drop(i); continue; }           // came down over the gap
                    float surf = -h * MathF.Tan(MathF.Min(th, 1.4f));
                    if (_y[i] <= surf) { _st[i] = St.Stand; _y[i] = surf; _vy[i] = 0; Emit("land", i); }
                }
                else if (_y[i] <= 0) { _st[i] = St.Stand; _y[i] = 0; _vy[i] = 0; Emit("land", i); }
                continue;
            }
            if (_st[i] != St.Stand) continue;
            if (th <= 0 || !OverFlap(_pos[i], out _, out float len, out float fromHinge, out Vector2 gap))
            {
                // Doors fully open: a body hanging over the edge of the hole falls too (centre point alone let a
                // player stand on the exact boundary between two open doors and win).
                if (th >= FlapFallAngle && BodyOverOpenSector(_pos[i])) { Drop(i); continue; }
                _y[i] = 0;
                continue;
            }
            if (th >= FlapFallAngle || fromHinge > len * MathF.Cos(th)) { Drop(i); continue; }
            // on the slope: slide toward the gap once gravity beats friction
            float slide = Gravity * (MathF.Sin(th) - FlapFriction * MathF.Cos(th));
            if (slide > 0) _vel[i] += gap * slide * Dt;
            _y[i] = -fromHinge * MathF.Tan(th);
            if (rate < 0)
            {
                // closing: the surface under me rises (and moves toward the gap); fast enough → I'm thrown up
                float up = fromHinge * -rate, along = fromHinge * -rate * MathF.Tan(th);
                if (up > LiftFling)
                {
                    _st[i] = St.Air;
                    _vy[i] = MathF.Min(up, FlingMax);
                    _vel[i] += gap * MathF.Min(along, FlingMax * 0.8f);
                    Emit("flung", i);
                    Haptic(i, Haptics.Bump, Math.Clamp(up / 6f, 0.3f, 1f));
                }
                else _pos[i] += gap * along * Dt;   // carried along by the rising flap
            }
        }
    }

    /// <summary>A lunging player touching another knocks them back along the contact normal (less for glancing hits);
    /// one hit per lunge, slight recoil for the shover.</summary>
    private void ShoveHit(int shover, int victim, Vector2 n)
    {
        if (_lunge[shover] <= 0 || _lungeHit[shover]) return;
        float square = Vector2.Dot(n, _lungeDir[shover]);
        if (square < 0.2f) return;
        float strength = ShoveKnock * square;
        _kb[victim] += n * strength;
        _stagger[victim] = (int)(StaggerTicks * square);
        _vel[victim] *= 0.3f;   // the hit stops whatever they were doing
        _kb[shover] -= n * ShoveRecoil * square;
        _lungeHit[shover] = true;
        _lunge[shover] = 0;
        Emit("shoved", victim, R2(strength));
        Haptic(victim, Haptics.Bump, Math.Clamp(strength / ShoveKnock, 0.3f, 1f));
    }

    /// <summary>Shove readiness 0..1 (1 = ready).</summary>
    public float ShoveReadiness(int i) => 1f - _shoveCd[i] / (float)ShoveCooldownTicks;

    private void Drop(int i)
    {
        _st[i] = St.Fall; _stTicks[i] = 0;
        if (_vy[i] > 0) _vy[i] = 0;
        MarkOutGroup(i, _wave);   // everyone who drops in this go ties
        Emit("fell", i);
        Haptic(i, Haptics.Out);
        CheckEnd();
    }

    private void Respawn(int i)
    {
        float mid = (PillarRadius + _ro) / 2;
        float a = (float)(Rng.NextDouble() * MathF.Tau);
        for (int tries = 0; tries < 8 && InSector(a, _angle); tries++) a = (float)(Rng.NextDouble() * MathF.Tau);
        _pos[i] = new Vector2(MathF.Cos(a), MathF.Sin(a)) * mid;
        _vel[i] = Vector2.Zero; _y[i] = 0; _vy[i] = 0;
        _st[i] = St.Stand; _stTicks[i] = 0; _kb[i] = Vector2.Zero; _lunge[i] = 0;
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
        for (int i = 0; i < N; i++) if (!Gone[i] && _st[i] is St.Stand or St.Air) alive++;
        if (alive == 0 || (N >= 2 && alive <= 1)) FinishByElimination();
    }

    public override object Snapshot()
    {
        var pl = new TrapPlayer[N];
        for (int i = 0; i < N; i++)
        {
            int s = _st[i] == St.Fall ? 2 : Gone[i] || _st[i] == St.Out ? 3 : _st[i] == St.Air ? 5
                : OnTiltedFlap(i) ? 4 : _vel[i].LengthSquared() > 0.25f ? 1 : 0;
            pl[i] = new TrapPlayer(P[i].PlayerId, R2(_pos[i].X), R2(_y[i]), R2(_pos[i].Y), R2(_yaw[i]), s);
        }
        var (k, w) = CurrentCoverage();
        float cd = _phase == Phase.Count ? R2((_phaseLen - _phaseTicks) * Dt) : 0;
        string ph = _phase switch { Phase.Sweep => "sweep", Phase.Count => "count", Phase.Drop => "drop", _ => "rest" };
        var (av, aa) = SpinState();
        return new TrapdoorFrame(TickNo, PillarRadius, R2(_ro), _wave + 1, WaveCap, ph, cd, R3(_angle),
            R3(av), R3(aa), k, R3(w), R2(DoorsOpen), R3(FlapAngle), pl, RecentEvents());
    }

    /// <summary>A new phone view sample is taken at most this often (ticks): 4 → 15 a second at the direct channel's 33 ms polls,
    /// 10 a second at the relay's 50 ms. Between samples the same object is returned, so the host skips the unchanged body.</summary>
    public const int ViewEveryTicks = 4;
    /// <summary>Process default for <see cref="PhoneViews"/>: off, so the party laptop's phones get no `view` stream (they show the
    /// portrait controller); the online service turns it on at startup.</summary>
    public static bool DefaultPhoneViews { get; set; }
    /// <summary>Whether <see cref="PhoneView"/> answers (the online landscape view and the browser TV view); null otherwise.</summary>
    public bool PhoneViews { get; set; } = DefaultPhoneViews;
    private TrapdoorView? _view;
    private int[][] _viewMe = [];   // per player at the view's tick: [ak, an, Mx...]
    private TrapdoorView?[] _viewFor = [];
    private Phase _viewPhase;
    private bool _viewFinished;

    /// <summary>
    /// The whole stage for a phone or the TV view (<see cref="TrapdoorView"/>); the same for every caller, also for an id that is not
    /// playing (a spectator). A new sample at most every <see cref="ViewEveryTicks"/> ticks, at once when the phase changes or the round ends.
    /// </summary>
    public override object? PhoneView(int playerId, bool full)
    {
        if (N == 0 || !PhoneViews) return null;
        if (_view is null || TickNo - _view.N >= ViewEveryTicks || TickNo < _view.N || _phase != _viewPhase || IsFinished != _viewFinished)
        {
            _view = BuildView();
            _viewPhase = _phase;
            _viewFinished = IsFinished;
        }
        var v = _view;
        if (Index.TryGetValue(playerId, out int me) && me < _viewMe.Length)
        {
            // the player's own copy (the input acknowledgement and movement state), made once per sample
            if (_viewFor.Length != N) _viewFor = new TrapdoorView?[N];
            if (_viewFor[me] is not { } mine || mine.N != v.N || !ReferenceEquals(mine.P, v.P))
            {
                var m = _viewMe[me];
                _viewFor[me] = mine = v with { Ak = m[0], An = m[1], Mx = m[2..] };
            }
            v = mine;
        }
        if (!full) return v;
        var ids = new int[N]; var sl = new int[N];
        for (int i = 0; i < N; i++) { ids[i] = P[i].PlayerId; sl[i] = P[i].Slot; }
        return v with { Ids = ids, Sl = sl, Ri = PillarRadius, Ro = R2(_ro), Wn = WaveCap, Pr = Practice ? 1 : 0 };
    }

    private TrapdoorView BuildView()
    {
        var p = new int[N * 5];
        if (_viewMe.Length != N) _viewMe = new int[N][];
        for (int i = 0; i < N; i++)
        {
            _viewMe[i] = [AppliedSeq(i), AppliedRun(i), Cm(_vel[i].X), Cm(_vel[i].Y), Cm(_kb[i].X), Cm(_kb[i].Y), _lunge[i],
                Mil(_lungeDir[i].X), Mil(_lungeDir[i].Y), _shoveCd[i], _stagger[i], (int)AppliedButtons(i)];
            int s = _st[i] == St.Fall ? 2 : Gone[i] || _st[i] == St.Out ? 3 : _st[i] == St.Air ? 5
                : OnTiltedFlap(i) ? 4 : _vel[i].LengthSquared() > 0.25f ? 1 : 0;
            p[i * 5] = Cm(_pos[i].X); p[i * 5 + 1] = Cm(_pos[i].Y); p[i * 5 + 2] = Cm(_y[i]);
            p[i * 5 + 3] = Mil(WrapAngle(_yaw[i])); p[i * 5 + 4] = s;
        }
        var (k, w) = CurrentCoverage();
        var (av, aa) = SpinState();
        int ph = _phase switch { Phase.Sweep => 0, Phase.Count => 1, Phase.Drop => 2, _ => 3 };
        int cd = _phase == Phase.Count ? (int)MathF.Round((_phaseLen - _phaseTicks) * Dt * 100) : 0;
        float a = _angle % MathF.Tau; if (a < 0) a += MathF.Tau;
        var ev = RecentEvents();
        int[]? win = IsFinished ? Results.Where(r => r.Place == 1).Select(r => r.PlayerId).ToArray() : null;
        return new TrapdoorView(TickNo, _wave + 1, ph, cd, Mil(a), Mil(av), Mil(aa), k, Mil(w), Mil(FlapAngle), p,
            ev.Length > 0 ? ev : null, win);
    }

    private static int Cm(float v) => (int)MathF.Round(v * 100f);
    private static int Mil(float v) => (int)MathF.Round(v * 1000f);

    public override PhoneFeedback PhoneFeedback(int playerId)
    {
        if (!Index.TryGetValue(playerId, out int i)) return new PhoneFeedback("spectate");
        if (Gone[i]) return new PhoneFeedback("out");
        bool won = IsFinished && Results.Any(r => r.PlayerId == playerId && r.Place == 1);
        string state = won ? "won" : _st[i] != St.Stand ? (Practice ? "respawn" : "out")
            : _phase == Phase.Count ? "countdown" : "move";
        string hint = _st[i] != St.Stand ? (Practice ? "mg.common.respawning" : "mg.common.watch")
            : _phase == Phase.Count ? "mg.trapdoor.hintCount" : "mg.trapdoor.hint";
        // progress = shove readiness 0..1 (the phone's cooldown ring around the action button)
        return Feedback(i, state, R2(ShoveReadiness(i)), null, hint);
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
            Vector2 wdir = Wander(i, level, rng);
            if (FlapAngle > 0)
            {
                wdir = AvoidHoles(i, wdir, skill, level, rng);
                if (TryShove(i, skill, level, rng, _angle) is Vector2 sv) return Stick(sv, Buttons.A);   // onto an open door
            }
            return Stick(wdir);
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
            // don't loiter right next to a rival at the edge of safety (they could shove me in)
            for (int j = 0; j < N; j++)
            {
                if (j == i || !OnFloor(j)) continue;
                Vector2 away = p - _pos[j];
                float dj = away.Length();
                if (dj < 1.3f && dj > 1e-3f) dir += away / dj * (1.3f - dj) * skill;
            }
        }
        // late in the countdown: shove a neighbour into where it will stop (or randomly, for Easy bots)
        if (remaining < 1.3f || level == BotSkill.Easy)
            if (TryShove(i, skill, level, rng, predicted) is Vector2 sv) return Stick(sv, Buttons.A);
        return Stick(dir);
    }

    /// <summary>
    /// While the doors are open, don't walk into a hole: look ahead (further with skill) and turn away from the open
    /// quarter. Easy bots sometimes don't look (a blunder for that whole drop), Normal ones rarely.
    /// </summary>
    private Vector2 AvoidHoles(int i, Vector2 want, float skill, BotSkill level, Random rng)
    {
        if (_botHoleWave[i] != _wave)
        {
            _botHoleWave[i] = _wave;
            _botBlunder[i] = rng.NextDouble() < level switch { BotSkill.Easy => 0.15, BotSkill.Normal => 0.03, _ => 0 };
        }
        if (_botBlunder[i]) return want;
        Vector2 p = _pos[i];
        // already on a tilting flap: scramble uphill toward its hinge (better bots react at once)
        if (OverFlap(p, out _, out _, out _, out Vector2 gapDir) && rng.NextDouble() < 0.3 + 0.7 * skill)
            return -gapDir;
        float look = 0.25f + 0.45f * skill;
        Vector2 future = p + ClampLen(want, 1f) * MoveSpeed * look + _vel[i] * 0.15f;
        float r = MathF.Max(future.Length(), 1f);
        float a = MathF.Atan2(future.Y, future.X), m = 0.12f + PlayerRadius / r;
        var (k, w) = CurrentCoverage();
        for (int s = 0; s < k; s++)
        {
            float d = WrapAngle(a - _angle - s * MathF.Tau / k);
            if (MathF.Abs(d) > w / 2 + m) continue;
            // heading into this hole: back off along the ring, away from its middle
            float myR = MathF.Max(p.Length(), 1e-3f);
            Vector2 rad = p / myR, tan = new(-rad.Y, rad.X);
            float away = MathF.Sign(WrapAngle(MathF.Atan2(p.Y, p.X) - _angle - s * MathF.Tau / k) + 1e-4f);
            return tan * away * 0.6f;
        }
        return want;
    }

    /// <summary>
    /// Tactical shove: knock a neighbour (≈ 1 m) toward where the sector will stop (late in the countdown) or onto an
    /// open door. Better bots look for it more often; Easy bots also shove at random. Returns the lunge direction.
    /// </summary>
    private Vector2? TryShove(int i, float skill, BotSkill level, Random rng, float dangerAngle)
    {
        if (_shoveCd[i] > 0 || !OnFloor(i) || OnTiltedFlap(i)) return null;
        Vector2 p = _pos[i];
        for (int j = 0; j < N; j++)
        {
            if (j == i || !OnFloor(j)) continue;
            Vector2 to = _pos[j] - p;
            float d = to.Length();
            if (d > 1.4f || d < 1e-3f) continue;
            Vector2 n = to / d;
            if (level == BotSkill.Easy && rng.NextDouble() < 0.004) return n;   // just because
            Vector2 lands = _pos[j] + n * 1.0f;
            bool nowSafe = !InSector(MathF.Atan2(_pos[j].Y, _pos[j].X), dangerAngle);
            bool thenOut = InSector(MathF.Atan2(lands.Y, lands.X), dangerAngle);
            if (nowSafe && thenOut && rng.NextDouble() < 0.04 + 0.16 * skill) return n;
        }
        return null;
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
