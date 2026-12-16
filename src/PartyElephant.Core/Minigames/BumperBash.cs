using System.Numerics;
using PartyElephant.Core.Contracts;

namespace PartyElephant.Core.Minigames;

/// <summary>TV frame for Bumper Bash. Platform in the XZ plane (Y up), centred on the origin.</summary>
/// <param name="T">Tick.</param>
/// <param name="R">Current platform radius (m).</param>
/// <param name="Tm">Seconds since start.</param>
/// <param name="B">Balls.</param>
/// <param name="Ev">Recent events: "hit" (P = the harder-hit player), "dash", "pop" (P popped up, V = apex height m),
/// "land" (V = impact speed m/s), "fell", "spawn", "quit", "end".</param>
public sealed record BumperFrame(int T, float R, float Tm, BumperBall[] B, FrameEvent[] Ev);

/// <param name="Y">Height of the ball centre above its resting height: positive while airborne, negative while falling.</param>
/// <param name="S">0 rolling, 1 dashing, 2 falling, 3 out (hide), 4 airborne (popped up).</param>
/// <param name="D">Dash readiness 0..1 (1 = ready; cooldown 1.0–2.2 s grows with the last dash's charge).</param>
/// <param name="C">Dash charge 0..1 while A is held (0 otherwise), for the charge glow.</param>
/// <param name="Wx">Angular velocity (rad/s, world axes, right-handed) so the TV can spin the ball.</param>
public readonly record struct BumperBall(int Id, float X, float Y, float Z, float Vx, float Vz, int S, float D, float C,
    float Wx, float Wy, float Wz);

/// <summary>
/// The phone's live view of the whole rink (PROTOCOL "Phone views", `view` for bumper): every ball, the ice radius, the knock-out
/// order and the recent events, the same for every player (and for a spectator). Compact: each ball is a flat int array.
/// </summary>
/// <param name="R">Current ice radius (m).</param>
/// <param name="Tm">Seconds since start.</param>
/// <param name="Al">Balls still rolling (not fallen, out or quit).</param>
/// <param name="B">Balls: <c>[id, s, x, y, z, vx, vz, d, c]</c> with positions in cm, velocities in cm/s, dash readiness and charge in
/// percent; a ball that is out (s = 3) is just <c>[id, 3]</c>. States as <see cref="BumperBall.S"/>.</param>
/// <param name="Ko">Knocked-out player ids, first out first (not in practice); null when nobody is out.</param>
/// <param name="Ev">Recent events as in <see cref="BumperFrame.Ev"/> (each stays 20 ticks: dedupe by t + k + p); null when none.</param>
/// <param name="R0">Full messages only: the start radius (m) the rink was built for.</param>
/// <param name="Pr">Full messages only: 1 in practice (balls respawn, the ice does not shrink).</param>
/// <param name="Tk">Own-avatar prediction (PROTOCOL "Own-avatar prediction"; only in a player's own view, not the spectator's): the sim
/// tick of this sample.</param>
/// <param name="Ak">The <c>seq</c> of this player's <c>in</c> packet that tick <paramref name="Tk"/> ran on (0 = none yet).</param>
/// <param name="An">How many ticks in a row, up to and including <paramref name="Tk"/>, the sim ran on that packet.</param>
/// <param name="Mx">This player's ball state at <paramref name="Tk"/>: exact position [x, z] and velocity [vx, vz] (mm, mm/s), spin [wx, wy,
/// wz] (crad/s), dash cooldown ticks, cooldown length, heavy (dashing) ticks, charge ticks, A held (0/1), ticks since the last new packet.</param>
public sealed record BumperView(float R, float Tm, int Al, int[][] B,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] int[]? Ko,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] FrameEvent[]? Ev,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] float? R0,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] int? Pr,
    int? Tk = null, int? Ak = null, int? An = null, int[]? Mx = null);

public sealed class BumperBash : SimBase
{
    public const string Id = "bumper";
    public override MinigameInfo Info { get; } =
        new(Id, "碰碰大亂鬥", "Bumper Bash", ScreenLayout.Shared, ControlScheme.StickDash, false, 1, 36);

    // ---- tuning ----
    public const float BallRadius = 0.6f;
    public const float Accel = 11f;              // m/s² at full stick
    public const float Drag = 1.4f;              // 1/s  (top speed ≈ Accel/Drag ≈ 7.9 m/s)
    // charge-up dash: hold A to charge (ease-in to full in ChargeTicks), release to dash
    public const int ChargeTicks = 60;           // 1.0 s to full
    public const float DashMin = 5f, DashMax = 13f;          // m/s added: tap .. full charge
    public const float CooldownMin = 1.0f, CooldownMax = 2.2f;   // s, scales with charge
    public const float HeavyMin = 0.2f, HeavyMax = 0.5f;     // s of heavy "dashing" mass, scales with charge
    public const float ChargeMoveFactor = 0.4f;  // acceleration and top speed while charging
    public const int HoldTimeoutTicks = 30;      // no new packet for 0.5 s while holding: charge is cancelled
    public const float DashMass = 2.2f;
    public const float Restitution = 0.9f;
    public const float MinBounce = 3f;           // m/s minimum separation speed when two balls meet
    public const float GraceSeconds = 5f;
    public const float ShrinkEndSeconds = 65f;   // reaches MidRadius
    public const float MidRadius = 2.4f;
    public const float FinalSeconds = 95f;       // reaches FinalRadius
    public const float FinalRadius = 0.7f;
    public const float VanishSeconds = 110f;     // platform gone: the cap is only reached by a genuine tie
    public const float CapSeconds = 120f;        // survivors tie
    public const int FallTicks = 60;
    public const float EdgeWarnMargin = 1.0f;    // m from the rim, moving outward → "warning" haptic
    public const int EdgeWarnEveryTicks = 30;
    // ---- spin & pop-ups (hollow rubber balls: I = 2/3·m·r²) ----
    public const float InertiaFactor = 2f / 3f;  // hollow sphere
    public const float Gravity = 9.8f;
    public const float IceFriction = 0.05f;      // kinetic μ ball–ice: slow catch-up, so dashes skid
    public const float LandFriction = 0.4f;      // μ for the landing impact (spin ↔ slide transfer)
    public const float LandRestitution = 0.35f;  // vertical bounce on landing
    public const float LandSettle = 1.0f;        // m/s: slower bounces just settle
    public const float PopThreshold = 1.0f;      // m/s upward after a hit → airborne
    public const float AirGravity = 9.0f;        // a touch floaty while popped
    /// <summary>
    /// Arcade lift: physical launch speed (m/s, from contact friction) → game launch speed. Piecewise linear through
    /// these points, flat above the last (bounded). Below <see cref="PopThreshold"/> nothing changes.
    /// </summary>
    public static readonly (float Phys, float Game)[] LiftCurve =
        [(1.0f, 1.0f), (1.25f, 3.0f), (1.6f, 4.2f), (2.3f, 6.6f), (3.5f, 7.5f)];

    public static float GameLift(float vy)
    {
        if (vy <= LiftCurve[0].Phys) return vy;
        for (int k = 1; k < LiftCurve.Length; k++)
            if (vy <= LiftCurve[k].Phys)
            {
                var (p0, g0) = LiftCurve[k - 1]; var (p1, g1) = LiftCurve[k];
                return g0 + (g1 - g0) * (vy - p0) / (p1 - p0);
            }
        return LiftCurve[^1].Game;
    }

    /// <summary>Highest launch speed the lift can give (bounds the energy it adds per pop).</summary>
    public static float MaxLift => LiftCurve[^1].Game;
    public const float AirDrag = 0.2f;           // 1/s horizontal drag in the air

    /// <summary>Coulomb friction ball–ball (rubber on rubber), capped at μ·Jn.</summary>
    public float BallFriction { get; set; } = 0.5f;
    /// <summary>Tangential restitution of the rubber (0 = slip just stops, 1 = fully reversed, "superball").</summary>
    public float TangentialRestitution { get; set; } = 0.7f;

    public static float StartRadius(int n) => 5f + 1.5f * MathF.Sqrt(Math.Max(1, n));

    private enum St { Roll, Fall, Out }

    private Vector2[] _pos = [], _vel = [];
    private float[] _y = [], _vy = [];
    private Vector3[] _w = [];        // angular velocity (world axes: x, y up, z)
    private bool[] _air = [];         // popped up, ballistic
    private St[] _st = [];
    private int[] _dashCd = [], _dashCdLen = [], _dashAct = [], _stateTicks = [];
    // charge input: A counts as held from a packet with A until a packet without A arrives (or timeout)
    private bool[] _held = [];
    private int[] _seqSeen = [], _pktTick = [], _charge = [];
    private bool[] _botHold = [];
    private float[] _botTarget = [];
    private int[] _botFeint = [], _botFeintSide = [];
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
        _w = new Vector3[N]; _air = new bool[N];
        _st = new St[N]; _dashCd = new int[N]; _dashAct = new int[N]; _stateTicks = new int[N];
        _botWander = new float[N];
        _dashCdLen = Enumerable.Repeat(1, N).ToArray();
        _held = new bool[N]; _seqSeen = Enumerable.Repeat(int.MinValue, N).ToArray(); _pktTick = new int[N]; _charge = new int[N];
        _botHold = new bool[N]; _botTarget = new float[N]; _botFeint = new int[N]; _botFeintSide = new int[N];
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

    /// <summary>Charge 0..1 (ease-in: the last part of the hold adds the most).</summary>
    public float ChargeLevel(int i) => ChargeLevel01(_charge[i]);

    /// <summary>Charge 0..1 after holding A for this many ticks.</summary>
    public static float ChargeLevel01(int heldTicks)
    {
        float h = Math.Min(heldTicks, ChargeTicks) / (float)ChargeTicks;
        return h * h;
    }

    public static float DashSpeed(float charge) => DashMin + (DashMax - DashMin) * charge;
    public static int CooldownTicks(float charge) => (int)MathF.Round((CooldownMin + (CooldownMax - CooldownMin) * charge) * Hz);
    public static int HeavyTicks(float charge) => (int)MathF.Round((HeavyMin + (HeavyMax - HeavyMin) * charge) * Hz);

    /// <summary>
    /// A is held from the first packet that has it until a packet without it arrives. Ticks with no new packet
    /// (same Seq repeated, or Idle because nothing is known) keep the last state; silence for
    /// <see cref="HoldTimeoutTicks"/> while holding cancels the charge.
    /// </summary>
    private void UpdateHeld(int i, in PlayerInput inp)
    {
        bool unknown = inp.Seq == 0 && inp.Buttons == Buttons.None && inp.StickX == 0 && inp.StickY == 0;
        if (!unknown && inp.Seq != _seqSeen[i])
        {
            _seqSeen[i] = inp.Seq;
            _pktTick[i] = TickNo;
            _held[i] = inp.Has(Buttons.A);
        }
        else if (_held[i] && TickNo - _pktTick[i] > HoldTimeoutTicks)
        {
            _held[i] = false;
            _charge[i] = 0;   // cancelled, no dash
        }
    }

    private void Dash(int i, Vector2 stick, float c)
    {
        Vector2 dir = stick.LengthSquared() > 0.04f ? Vector2.Normalize(stick)
            : _vel[i].LengthSquared() > 0.01f ? Vector2.Normalize(_vel[i]) : Vector2.UnitX;
        _vel[i] += dir * DashSpeed(c);
        _dashCd[i] = _dashCdLen[i] = CooldownTicks(c);
        _dashAct[i] = HeavyTicks(c);
        Emit("dash", i);
        Haptic(i, Haptics.Dash, 0.4f + 0.6f * c, buzz: false);
    }

    private static float R1(float v) => MathF.Round(v * 10f) / 10f;

    /// <summary>Dev/test only: place a ball. <paramref name="pos"/> = (x, height, z); a height &gt; 0 makes it airborne.</summary>
    public void DebugSetBall(int playerId, Vector3 pos, Vector3 vel, Vector3 spin, int heavyTicks = 0)
    {
        int i = Index[playerId];
        _pos[i] = new Vector2(pos.X, pos.Z); _y[i] = MathF.Max(0, pos.Y);
        _vel[i] = new Vector2(vel.X, vel.Z); _w[i] = spin;
        _air[i] = pos.Y > 0 || vel.Y > PopThreshold;
        _dashAct[i] = heavyTicks;
        _vy[i] = _air[i] ? vel.Y : 0;
        _st[i] = St.Roll;
    }

    /// <summary>Dev/test only: a ball's state (position = (x, height, z)).</summary>
    public (Vector3 Pos, Vector3 Vel, Vector3 Spin, bool Airborne, bool InPlay) DebugBall(int playerId)
    {
        int i = Index[playerId];
        return (P3(i), new Vector3(_vel[i].X, _air[i] || _st[i] == St.Fall ? _vy[i] : 0, _vel[i].Y), _w[i], _air[i], Active(i));
    }

    /// <summary>Energy of a ball, for tests: ½mv² + ½Iω² + mgy (m = current mass, heavy while dashing).</summary>
    public float DebugEnergy(int playerId)
    {
        var (p, v, w, _, _) = DebugBall(playerId);
        float m = Mass(Index[playerId]);   // heavy while dashing
        return 0.5f * m * v.LengthSquared() + 0.5f * Inertia(m) * w.LengthSquared() + m * AirGravity * MathF.Max(0, p.Y);
    }

    private float Readiness(int i) => 1f - _dashCd[i] / (float)Math.Max(1, _dashCdLen[i]);

    private float RadiusAt(float t)
    {
        if (Practice) return _r0 * 0.85f;
        if (t <= GraceSeconds) return _r0;
        if (t <= ShrinkEndSeconds) return Lerp(_r0, MidRadius, (t - GraceSeconds) / (ShrinkEndSeconds - GraceSeconds));
        if (t <= FinalSeconds) return Lerp(MidRadius, FinalRadius, (t - ShrinkEndSeconds) / (FinalSeconds - ShrinkEndSeconds));
        // sudden death: the last ice cracks away to nothing, so a standoff can't reach the cap
        if (t <= VanishSeconds) return Lerp(FinalRadius, 0f, (t - FinalSeconds) / (VanishSeconds - FinalSeconds));
        return 0f;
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
            var inp = inputs[i];
            UpdateHeld(i, inp);
            if (!Active(i)) { _charge[i] = 0; continue; }
            if (_air[i])
            {
                // popped: no steering, no charging; letting go in the air wastes the charge
                if (!_held[i]) _charge[i] = 0;
                continue;
            }
            var stick = ClampLen(new Vector2(inp.StickX, inp.StickY), 1f);
            bool charging = _charge[i] > 0;
            // the player rolls the ball from inside: ground contact turns it into rolling (no slip)
            Vector2 dv = stick * Accel * (charging ? ChargeMoveFactor : 1f) * Dt;
            _vel[i] += dv;
            _w[i] += Vector3.Cross(Vector3.UnitY, new Vector3(dv.X, 0, dv.Y)) / BallRadius;
            if (charging)
            {
                // top speed drops too: bleed off anything above the reduced top speed
                float top = Accel / Drag * ChargeMoveFactor, sp = _vel[i].Length();
                if (sp > top) { float k = MathF.Max(top / sp, MathF.Exp(-3f * Dt)); _vel[i] *= k; _w[i] *= k; }
            }
            if (_held[i] && _dashCd[i] == 0)
            {
                if (_charge[i] < ChargeTicks)
                {
                    _charge[i]++;
                    if (_charge[i] == ChargeTicks) Haptic(i, Haptics.Tick, 0.8f, buzz: false);   // fully charged
                }
            }
            else if (!_held[i] && _charge[i] > 0)
            {
                Dash(i, stick, ChargeLevel(i));
                _charge[i] = 0;
            }
        }

        // 2. integrate
        float damp = MathF.Exp(-Drag * Dt), airDamp = MathF.Exp(-AirDrag * Dt);
        for (int i = 0; i < N; i++)
        {
            if (Gone[i] || _st[i] == St.Out) continue;
            if (_st[i] == St.Roll && !_air[i])
            {
                _vel[i] *= damp;          // rolling resistance: slows travel and spin alike
                _w[i] *= damp;
                IceFriction1(i);
            }
            else if (_st[i] == St.Roll)
            {
                _vel[i] *= airDamp;
                _vy[i] -= AirGravity * Dt;
                _y[i] += _vy[i] * Dt;
            }
            _pos[i] += _vel[i] * Dt;
        }

        // 3. collisions
        Collide();

        // 4. landings and edges
        for (int i = 0; i < N; i++)
        {
            if (!Active(i)) continue;
            if (_air[i])
            {
                if (_y[i] > 0 || _vy[i] >= 0) continue;
                if (_pos[i].Length() > _radius) { FallOff(i); continue; }   // came down over the void
                Land(i);
                continue;
            }
            if (_pos[i].Length() > _radius)
            {
                FallOff(i);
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

    private static float Inertia(float m) => InertiaFactor * m * BallRadius * BallRadius;
    private Vector3 P3(int i) => new(_pos[i].X, _y[i], _pos[i].Y);
    private Vector3 V3(int i) => new(_vel[i].X, _air[i] ? _vy[i] : 0, _vel[i].Y);
    private float Mass(int i) => _dashAct[i] > 0 ? DashMass : 1f;

    /// <summary>Kinetic friction with the ice: drives the contact-point slip toward zero (rolling without slipping).</summary>
    private void IceFriction1(int i) => SlipImpulse(i, IceFriction * Gravity * Dt);

    /// <summary>Friction impulse (per unit mass, ≤ <paramref name="maxJ"/>) at the bottom contact against the slip.</summary>
    private void SlipImpulse(int i, float maxJ)
    {
        var rc = new Vector3(0, -BallRadius, 0);
        Vector3 v = new(_vel[i].X, 0, _vel[i].Y);
        Vector3 u = v + Vector3.Cross(_w[i], rc);
        u.Y = 0;
        float slip = u.Length();
        if (slip < 1e-4f) return;
        float k = 1 + BallRadius * BallRadius / Inertia(1);          // m = 1 for ground contact
        float j = MathF.Min(maxJ, slip / k);
        Vector3 imp = -u / slip * j;
        _vel[i] += new Vector2(imp.X, imp.Z);
        _w[i] += Vector3.Cross(rc, imp) / Inertia(1);
    }

    private void Land(int i)
    {
        float impact = -_vy[i];
        _y[i] = 0;
        // the impact's normal impulse lets friction trade slide for spin (a spinning ball kicks on landing)
        SlipImpulse(i, LandFriction * (1 + LandRestitution) * impact);
        float bounce = LandRestitution * impact;
        if (bounce >= LandSettle) _vy[i] = bounce;
        else { _vy[i] = 0; _air[i] = false; }
        Emit("land", i, R2(impact));
        Haptic(i, Haptics.Land, Math.Clamp(impact / 6f, 0.2f, 1f), buzz: false);
    }

    private void FallOff(int i)
    {
        _st[i] = St.Fall;
        _stateTicks[i] = 0;
        if (!_air[i]) _vy[i] = 0;
        _air[i] = false;
        MarkOut(i, 0);
        Emit("fell", i);
        Haptic(i, Haptics.Out);
    }

    /// <summary>
    /// Rigid spheres: normal impulse with restitution (+ the minimum "bumper" kick on a fresh contact) and Coulomb
    /// friction at the contact from the relative surface velocity, capped at μ·Jn, with rubber tangential
    /// restitution. Both act on linear and angular velocity; an upward result on a grounded ball pops it up.
    /// </summary>
    private void Collide()
    {
        _hash.Clear();
        for (int i = 0; i < N; i++) if (Active(i)) _hash.Insert(i, _pos[i]);
        _hash.Pairs(_pairs);
        var nowTouching = new HashSet<int>();
        float r = BallRadius;
        foreach (var (a, b) in _pairs)
        {
            Vector3 d = P3(b) - P3(a);
            float dist = d.Length();
            float min = r * 2;
            int key = a * N + b;
            if (dist < min + 0.1f) nowTouching.Add(key);   // hysteresis: resting contact is not a new bump
            if (dist >= min) continue;
            Vector3 n = dist > 1e-5f ? d / dist : Vector3.UnitX;
            float ma = Mass(a), mb = Mass(b), ia = Inertia(ma), ib = Inertia(mb);
            // separate (grounded balls only sideways)
            float pen = min - dist;
            Vector3 corr = n * pen;
            if (!_air[a] && !_air[b])
            {
                var h = new Vector2(n.X, n.Z);
                h = h.LengthSquared() > 1e-6f ? Vector2.Normalize(h) : Vector2.UnitX;
                corr = new Vector3(h.X, 0, h.Y) * pen;
            }
            Vector3 ca = -corr * (mb / (ma + mb)), cb = corr * (ma / (ma + mb));
            _pos[a] += new Vector2(ca.X, ca.Z); _pos[b] += new Vector2(cb.X, cb.Z);
            if (_air[a]) _y[a] = MathF.Max(0, _y[a] + ca.Y);
            if (_air[b]) _y[b] = MathF.Max(0, _y[b] + cb.Y);

            Vector3 va = V3(a), vb = V3(b), wa = _w[a], wb = _w[b];
            Vector3 ra = n * r, rb = -n * r;
            Vector3 vrel = (vb + Vector3.Cross(wb, rb)) - (va + Vector3.Cross(wa, ra));
            float vn = Vector3.Dot(vrel, n);   // < 0 approaching
            float jn = vn < 0 ? -(1 + Restitution) * vn / (1 / ma + 1 / mb) : 0;
            bool fresh = !_touching[key];
            if (fresh)
            {
                float sep = vn + jn * (1 / ma + 1 / mb);
                if (sep < MinBounce) jn += (MinBounce - sep) / (1 / ma + 1 / mb);
            }
            if (jn <= 0) continue;
            va -= n * (jn / ma);
            vb += n * (jn / mb);
            // friction at the contact
            Vector3 vt = vrel - n * vn;
            float vtl = vt.Length();
            if (vtl > 1e-4f && BallFriction > 0)
            {
                Vector3 t = vt / vtl;
                float kt = 1 / ma + 1 / mb + r * r / ia + r * r / ib;
                float jt = MathF.Min((1 + TangentialRestitution) * vtl / kt, BallFriction * jn);
                Vector3 jb = -t * jt;                    // on b, against its slide relative to a
                vb += jb / mb; wb += Vector3.Cross(rb, jb) / ib;
                va -= jb / ma; wa += Vector3.Cross(ra, -jb) / ia;
            }
            Apply(a, va, wa);
            Apply(b, vb, wb);
            if (fresh)
            {
                float strength = Math.Clamp(jn / 9f, 0.2f, 1f);
                Haptic(a, Haptics.Bump, strength, buzz: jn > 5f);
                Haptic(b, Haptics.Bump, strength, buzz: jn > 5f);
                if (jn > 2.5f) Emit("hit", ma >= mb ? b : a);
            }
        }
        Array.Clear(_touching);
        foreach (int k in nowTouching) _touching[k] = true;
    }

    /// <summary>Write back a collision result; the ice holds grounded balls up, a big enough upward kick pops them.</summary>
    private void Apply(int i, Vector3 v, Vector3 w)
    {
        _vel[i] = new Vector2(v.X, v.Z);
        _w[i] = w;
        if (_air[i]) { _vy[i] = v.Y; return; }
        if (v.Y > PopThreshold)
        {
            _air[i] = true;
            _vy[i] = GameLift(v.Y);   // physics decides that it pops; the arcade lift decides how high
            _y[i] = 0;
            float apex = _vy[i] * _vy[i] / (2 * AirGravity);
            Emit("pop", i, R2(apex));
            Haptic(i, Haptics.Bump, 1f);
        }
        else _vy[i] = 0;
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
        _pos[i] = best; _vel[i] = Vector2.Zero; _y[i] = 0; _vy[i] = 0; _w[i] = Vector3.Zero; _air[i] = false;
        _st[i] = St.Roll; _stateTicks[i] = 0; _dashCd[i] = 0; _charge[i] = 0; _held[i] = false; _botHold[i] = false;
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
                St.Roll => _air[i] ? 4 : _dashAct[i] > 0 ? 1 : 0,
                St.Fall => 2,
                _ => 3,
            };
            balls[i] = new BumperBall(P[i].PlayerId, R2(_pos[i].X), R2(_y[i]), R2(_pos[i].Y),
                R2(_vel[i].X), R2(_vel[i].Y), s, R2(Readiness(i)), R2(ChargeLevel(i)),
                R1(_w[i].X), R1(_w[i].Y), R1(_w[i].Z));
        }
        return new BumperFrame(TickNo, R2(_radius), R2(TickNo * Dt), balls, RecentEvents());
    }

    /// <summary>The phone view is sampled on every <see cref="ViewEveryTicks"/>-th tick (15 Hz): between samples PhoneView is null, so
    /// a host polling it every 33–50 ms sends about 15 views a second (the phone interpolates between them).</summary>
    public const int ViewEveryTicks = 4;
    /// <summary>Process default for <see cref="PhoneViews"/>: off, so the party laptop's phones get no `view` stream (they keep the
    /// portrait pad); the online service turns it on at startup.</summary>
    public static bool DefaultPhoneViews { get; set; }
    /// <summary>Whether <see cref="PhoneView"/> answers (the online landscape view); <see cref="SpectatorView"/> always does.</summary>
    public bool PhoneViews { get; set; } = DefaultPhoneViews;

    private int BallState(int i) => Gone[i] && _st[i] != St.Fall ? 3 : _st[i] switch
    {
        St.Roll => _air[i] ? 4 : _dashAct[i] > 0 ? 1 : 0,
        St.Fall => 2,
        _ => 3,
    };

    private static int Cm(float v) => (int)MathF.Round(v * 100f);
    private static int Pct(float v) => (int)MathF.Round(Math.Clamp(v, 0f, 1f) * 100f);

    /// <summary>Every ball for a player's phone (the same picture for everyone: the phone redraws the TV's shared rink). Null for an
    /// unknown player and between the 15 Hz samples (<see cref="ViewEveryTicks"/>); <paramref name="full"/> is never throttled.</summary>
    public override object? PhoneView(int playerId, bool full)
    {
        if (!PhoneViews || !Index.ContainsKey(playerId)) return null;
        if (!full && TickNo % ViewEveryTicks != 0) return null;
        int i = Index[playerId];
        static int Mm(float v) => (int)MathF.Round(v * 1000f);
        return SpectatorView(full) with
        {
            Tk = TickNo, Ak = AppliedSeq(i), An = AppliedRun(i),
            Mx = [Mm(_pos[i].X), Mm(_pos[i].Y), Mm(_vel[i].X), Mm(_vel[i].Y), Cm(_w[i].X), Cm(_w[i].Y), Cm(_w[i].Z),
                _dashCd[i], _dashCdLen[i], _dashAct[i], _charge[i], _held[i] ? 1 : 0, Math.Min(9999, TickNo - _pktTick[i])],
        };
    }

    /// <summary>The same view for a watcher who is not playing (the browser TV view); never throttled.</summary>
    public BumperView SpectatorView(bool full)
    {
        var b = new int[N][];
        int alive = 0;
        for (int i = 0; i < N; i++)
        {
            int s = BallState(i);
            if (s == 3) { b[i] = [P[i].PlayerId, 3]; continue; }
            if (Active(i)) alive++;
            b[i] = [P[i].PlayerId, s, Cm(_pos[i].X), Cm(_y[i]), Cm(_pos[i].Y), Cm(_vel[i].X), Cm(_vel[i].Y), Pct(Readiness(i)), Pct(ChargeLevel(i))];
        }
        int[]? ko = null;
        if (!Practice)
        {
            var outs = Enumerable.Range(0, N).Where(i => OutSeq[i] != 0).OrderBy(i => OutSeq[i]).ThenBy(i => i).ToArray();
            if (outs.Length > 0) ko = outs.Select(i => P[i].PlayerId).ToArray();
        }
        var ev = RecentEvents();
        return new BumperView(R2(_radius), R2(TickNo * Dt), alive, b, ko, ev.Length > 0 ? ev : null,
            full ? R2(_r0) : null, full ? (Practice ? 1 : 0) : null);
    }

    public override PhoneFeedback PhoneFeedback(int playerId)
    {
        if (!Index.TryGetValue(playerId, out int i)) return new PhoneFeedback("spectate");
        if (Gone[i]) return new PhoneFeedback("out");
        bool won = IsFinished && Results.Any(r => r.PlayerId == playerId && r.Place == 1);
        string state = won ? "won" : _st[i] switch
        {
            St.Roll => _air[i] ? "airborne" : _charge[i] > 0 ? "charging" : _dashCd[i] == 0 ? "dashReady" : "rolling",
            _ => Practice ? "respawn" : "out",
        };
        // Progress: charge level 0..1 while "charging", otherwise dash readiness 0..1 (cooldown ring)
        return Feedback(i, state, R2(_charge[i] > 0 ? ChargeLevel(i) : Readiness(i)), null,
            _st[i] == St.Roll ? "mg.bumper.hint" : Practice ? "mg.common.respawning" : "mg.common.watch");
    }

    public override PlayerInput BotInput(int playerId, Random rng, BotSkill level)
    {
        if (!Index.TryGetValue(playerId, out int i) || !Active(i)) return PlayerInput.Idle;
        if (_air[i]) return Stick(Vector2.Zero, _botHold[i] ? Buttons.A : Buttons.None);   // popped: nothing to steer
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

        // Normal bots partly notice a charging rival ahead; Easy bots ignore it
        if (level != BotSkill.Easy && skill > 0.5f) dir += AvoidChargers(i, v) * (skill - 0.5f) * 2f;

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

        bool start = false, releaseNow = false;
        float target = 0;
        if (tgt >= 0)
        {
            Vector2 to = _pos[tgt] - p;
            float d = to.Length();
            // Hard/Expert only dash when the hit would push the target outward, toward the rim
            Vector2 op = _pos[tgt];
            bool outward = level < BotSkill.Hard || op.LengthSquared() < 1e-4f
                || Vector2.Dot(to / MathF.Max(d, 1e-3f), Vector2.Normalize(op)) > 0.3f;
            bool aligned = d > 0.01f && Vector2.Dot(to / d, dir.LengthSquared() > 0 ? Vector2.Normalize(dir) : to / d) > 0.75f;
            // start charging a bit further out; better bots charge longer
            if (_dashCd[i] == 0 && d < 3.6f && aligned && margin > 1f + 2f * skill && outward
                && rng.NextDouble() < 0.05 + 0.1 * skill)
            {
                start = true;
                target = Math.Clamp(0.15f + 0.6f * skill * (float)rng.NextDouble() + 0.2f * skill, 0, 1);
            }
            releaseNow = d < 1.6f || margin < 1f;   // in contact range or getting risky: let go
        }
        // Easy bots sometimes tap a dash off in a random direction (occasionally straight off the edge)
        if (level == BotSkill.Easy && _dashCd[i] == 0 && !_botHold[i] && rng.NextDouble() < 0.004)
        {
            float a = (float)(rng.NextDouble() * MathF.Tau);
            return BotOut(i, new Vector2(MathF.Cos(a), MathF.Sin(a)), true, 0, false);
        }
        if (dir.LengthSquared() > 1e-4f) dir = Vector2.Normalize(dir);
        return BotOut(i, dir, start, target, releaseNow);
    }

    /// <summary>
    /// Steering correction away from rolling head-on into a charging rival (their charged hit would pop me):
    /// sidestep and back off. Zero when nobody nearby is charging or I'm not heading at them.
    /// </summary>
    private Vector2 AvoidChargers(int i, Vector2 v)
    {
        Vector2 p = _pos[i], acc = Vector2.Zero;
        for (int j = 0; j < N; j++)
        {
            if (j == i || !Active(j) || _charge[j] == 0 || ChargeLevel01(_charge[j]) < 0.15f) continue;
            Vector2 to = _pos[j] - p;
            float d = to.Length();
            if (d > 4.5f || d < 1e-3f) continue;
            to /= d;
            float toward = Vector2.Dot(v, to);
            if (toward < 0.8f) continue;
            Vector2 side = new(-to.Y, to.X);
            if (Vector2.Dot(side, -p) < 0) side = -side;   // sidestep toward the middle
            acc += (side - to * 0.6f) * ((4.5f - d) / 4.5f) * MathF.Min(1, toward / 3f);
        }
        return acc;
    }

    /// <summary>Hold A while charging toward <paramref name="target"/>, release when reached or told to.</summary>
    private PlayerInput BotOut(int i, Vector2 dir, bool start, float target, bool releaseNow)
    {
        if (_botHold[i])
        {
            if (releaseNow || ChargeLevel(i) >= _botTarget[i])
            {
                _botHold[i] = false;
                return Stick(dir);
            }
            return Stick(dir, Buttons.A);
        }
        if (start && _dashCd[i] == 0)
        {
            _botHold[i] = true;
            _botTarget[i] = target;
            return Stick(dir, Buttons.A);
        }
        return Stick(dir);
    }

    /// <summary>
    /// Each skilled bot's own patrol orbit (personality from the seed): a circle of radius 20–55 % of the platform,
    /// turning one way or the other at its own pace. Keeps them moving and spread out instead of parked in the middle.
    /// </summary>
    private Vector2 PatrolPoint(int i, BotSkill level)
    {
        float rho = _radius * (level == BotSkill.Expert ? 0.12f + 0.2f * Trait(i, 24)   // calm Experts circle close in
                             : level == BotSkill.Hard ? 0.2f + 0.3f * Trait(i, 24) : 0.2f + 0.35f * Trait(i, 24));
        float th = Trait(i, 21) * MathF.Tau + PatrolOmega(i) * TickNo * Dt;
        return new Vector2(MathF.Cos(th), MathF.Sin(th)) * rho;
    }

    private float PatrolOmega(int i) => (0.35f + 0.5f * Trait(i, 22)) * (Trait(i, 23) < 0.5f ? 1 : -1);

    private Vector2 PatrolVelocity(int i, BotSkill level)
    {
        Vector2 t = PatrolPoint(i, level);
        return new Vector2(-t.Y, t.X) * PatrolOmega(i);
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
            if (op.Length() > dist + 0.3f && op.Length() > _radius - 2.5f && d < 4.5f && d < bestD) { bestD = d; victim = j; }
            // rivals closer to the middle and closing in can shove me out: step aside
            Vector2 rel = _vel[j] - v, away = p - op;
            if (d < 3f && d > 1e-3f && op.Length() < dist && Vector2.Dot(rel, away / d) > 1f)
                threat += new Vector2(-away.Y, away.X) / d * MathF.Sign(Vector2.Dot(new Vector2(-away.Y, away.X), -p) + 1e-3f) * (3f - d);
            float closing = d > 1e-3f ? Vector2.Dot(rel, away / d) : 0;
            if (d < 2.2f && closing > 2f && closing > bestClosing) { bestClosing = closing; rusher = j; }
        }

        // endgame: with few left (or little ice) nobody waits — go after the nearest rival, wherever they are
        int aliveN = 0;
        for (int j = 0; j < N; j++) if (Active(j)) aliveN++;
        bool endgame = aliveN <= 3 || _radius < 3f;
        if (endgame && victim < 0)
            for (int j = 0; j < N; j++)
            {
                if (j == i || !Active(j)) continue;
                float d = Vector2.Distance(p, _pos[j]);
                if (d < bestD) { bestD = d; victim = j; }
            }

        // counter-dash into a rusher: the dashing ball is heavier and wins the exchange
        if (rusher >= 0 && (_dashCd[i] == 0 || _botHold[i]) && rng.NextDouble() < 0.35 * skill)
        {
            Vector2 toR = _pos[rusher] - p;
            if (toR.LengthSquared() > 1e-4f)
            {
                // release a charge into it, or tap a quick dash
                if (_botHold[i]) { _botHold[i] = false; return Stick(Vector2.Normalize(toR)); }
                return BotOut(i, Vector2.Normalize(toR), true, 0, false);
            }
        }

        // break up a clump: crowded and slow → burst out with a quick dash (or at least shove off)
        Vector2 crowd = Vector2.Zero; int crowdN = 0;
        for (int j = 0; j < N; j++)
        {
            if (j == i || !Active(j)) continue;
            float d = Vector2.Distance(p, _pos[j]);
            if (d < 1.8f) { crowd += _pos[j]; crowdN++; }
        }
        Vector2 patrol = PatrolPoint(i, level);
        if (crowdN >= 2 && v.Length() < 1.5f && !_botHold[i])
        {
            Vector2 outOf = p - crowd / crowdN;
            Vector2 go = outOf.LengthSquared() > 1e-4f ? Vector2.Normalize(outOf) : Vector2.Normalize(patrol - p + new Vector2(1e-3f, 0));
            if (dist > _radius * 0.6f) go = Vector2.Normalize(go - outN);   // near the rim: burst back inward
            if (_dashCd[i] == 0 && rng.NextDouble() < 0.15 + 0.2 * skill) return BotOut(i, go, true, 0.1f, false);
            return Stick(go);
        }

        Vector2 desV;
        bool attack = victim >= 0;
        int prey = -1; float pd = 3.5f + 4f * Trait(i, 25);   // aggressive bots hunt from further away
        if (attack)
        {
            Vector2 op = _pos[victim];
            Vector2 behind = op.LengthSquared() > 1e-4f ? op - Vector2.Normalize(op) * 0.9f : op;
            desV = ClampLen((behind - p) * 3f, 7.5f);
            if (endgame)
            {
                // duel: hold ~3 m off and circle the rival (inside the ice) while winding up, then strike at range
                Vector2 to = (op - p) / MathF.Max(bestD, 1e-3f);
                float keep = MathF.Min(3.2f, MathF.Max(1.4f, _radius * 0.9f));
                float turn = Trait(i, 31) < 0.5f ? 0.5f : -0.5f;
                Vector2 fromV = -to, around = new(fromV.X * MathF.Cos(turn) - fromV.Y * MathF.Sin(turn),
                                                   fromV.X * MathF.Sin(turn) + fromV.Y * MathF.Cos(turn));
                Vector2 spot = ClampLen(op + around * keep, MathF.Max(0, _radius - 1.2f));
                desV = ClampLen((spot - p) * 2.5f, 5f);
            }

        }
        else
        {
            // patrol my own orbit (not the exact centre) and hunt rivals who are further out than me
            desV = ClampLen((patrol - p) * 1.5f, 4f) + PatrolVelocity(i, level);
            for (int j = 0; j < N; j++)
            {
                float lead = level == BotSkill.Expert ? 1.2f : 0.5f;   // Experts only hunt rivals clearly further out
                if (j == i || !Active(j) || _pos[j].Length() < dist + lead) continue;
                if (level == BotSkill.Expert && dist > _radius - 2.5f) continue;   // and never from near the rim
                float d = Vector2.Distance(p, _pos[j]);
                if (d < pd) { pd = d; prey = j; }
            }
            if (prey >= 0)
            {
                Vector2 op = _pos[prey];
                Vector2 inside = op - Vector2.Normalize(op) * 2.5f;   // line up a run from the inside
                desV = ClampLen((inside - p) * 1.8f, 5f);
            }
        }
        // feints: a short sidestep while lining up, so the run is harder to read
        if ((attack || prey >= 0) && _botFeint[i] <= 0 && rng.NextDouble() < 0.006 + 0.01 * skill)
        {
            _botFeint[i] = 12 + rng.Next(14);
            _botFeintSide[i] = rng.Next(2) == 0 ? 1 : -1;
        }
        if (_botFeint[i] > 0)
        {
            _botFeint[i]--;
            Vector2 toT = attack ? _pos[victim] - p : prey >= 0 ? _pos[prey] - p : Vector2.UnitX;
            if (toT.LengthSquared() > 1e-4f) { toT = Vector2.Normalize(toT); desV += new Vector2(-toT.Y, toT.X) * _botFeintSide[i] * 3f; }
        }
        // keep some spacing from everyone I'm not going after
        for (int j = 0; j < N; j++)
        {
            if (j == i || j == victim || j == prey || !Active(j)) continue;
            Vector2 away = p - _pos[j];
            float d = away.Length();
            if (d < 2.4f && d > 1e-3f) desV += away / d * (2.4f - d) * 1.6f;
        }
        desV += threat * 2.5f * skill;
        desV += AvoidChargers(i, v) * 4f * skill;

        // edge braking
        float outSpeed = MathF.Max(0, Vector2.Dot(v, outN));
        float margin = _radius - dist - outSpeed * (0.3f + 0.5f * skill);
        float safe = MathF.Max(1.0f, _radius * 0.25f);
        if (margin < safe) desV += -outN * (8f * (safe - margin) / safe);

        Vector2 stick = ClampLen((desV - v) * 0.6f, 1f);
        stick += new Vector2(Gauss(rng), Gauss(rng)) * (1 - skill) * 0.4f;

        // charge on a rival near the rim while closing in; release when lined up and close (full charge for Expert)
        bool start = false, releaseNow = margin < safe;
        float target = level == BotSkill.Expert ? 0.7f : 0.45f + 0.5f * skill * (float)rng.NextDouble();   // Expert: strong but quick
        if (attack && endgame)
        {
            // duel: wind up whenever ready, strike straight at the rival once charged and within range
            Vector2 toV = (_pos[victim] - p) / MathF.Max(bestD, 1e-3f);
            float duelTarget = level == BotSkill.Expert ? 0.85f : 0.45f + 0.4f * skill;
            if (_dashCd[i] == 0 && !_botHold[i] && rng.NextDouble() < 0.15 + 0.2 * skill) { start = true; target = duelTarget; }
            bool inRange = bestD < MathF.Min(4.2f, MathF.Max(2.0f, _radius * 1.3f));
            if (_botHold[i] && ((ChargeLevel(i) >= _botTarget[i] && inRange) || bestD < 1.8f))
            {
                _botHold[i] = false;
                return Stick(toV);   // let go aimed at them
            }
            float comingAt = Vector2.Dot(_vel[victim], -toV);
            if (_botHold[i] && level >= BotSkill.Hard && comingAt > 1.5f && bestD < 2.6f && ChargeLevel(i) > 0.3f)
            {
                _botHold[i] = false;
                return Stick(toV);   // pop set-up: they roll into my charged hit
            }
            if (_botHold[i] && !releaseNow) return Stick(stick, Buttons.A);
        }
        else if (attack)
        {
            Vector2 toV = Vector2.Normalize(_pos[victim] - p);
            Vector2 vr = _pos[victim];
            bool lined = vr.LengthSquared() > 1e-4f && Vector2.Dot(toV, Vector2.Normalize(vr)) > 0.3f;
            if (_dashCd[i] == 0 && bestD < 4.5f && dist < _radius - 2f && lined && rng.NextDouble() < 0.1 + 0.15 * skill)
                start = true;
            if (_botHold[i] && bestD < 1.9f && lined) releaseNow = true;
            // pop set-up: a rival rolling toward me gets lifted by a charged hit (best near the rim)
            float comingAt = Vector2.Dot(_vel[victim], Vector2.Normalize(p - _pos[victim]));
            if (_botHold[i] && level >= BotSkill.Hard && comingAt > 1.5f && bestD < 2.4f && ChargeLevel(i) > 0.3f) releaseNow = true;
        }
        else if (prey >= 0)
        {
            // charged dash from a distance at a rival further out: wind up while closing, let fly at ~3 m
            Vector2 toP = _pos[prey] - p;
            float d = toP.Length();
            bool lined = d > 1e-3f && v.LengthSquared() > 0.25f && Vector2.Dot(toP / d, Vector2.Normalize(v)) > 0.8f;
            if (_dashCd[i] == 0 && !_botHold[i] && d < 5.5f && dist < _radius - 1.5f && rng.NextDouble() < 0.05 + 0.08 * skill)
                start = true;
            if (_botHold[i] && d < 3.2f && lined) releaseNow = true;
            if (_botHold[i] && d > 6f) releaseNow = true;
        }
        else if (_botHold[i]) releaseNow = true;   // the chance went away
        // let go only when the target charge is reached *and* we are close, unless told to release now
        if (_botHold[i] && !releaseNow && ChargeLevel(i) >= _botTarget[i] && attack && bestD > 2.6f)
            return Stick(stick, Buttons.A);   // keep holding at full until in range
        return BotOut(i, stick, start, target, releaseNow);
    }
}
