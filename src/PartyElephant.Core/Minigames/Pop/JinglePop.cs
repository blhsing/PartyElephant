using System.Numerics;
using PartyElephant.Core.Contracts;

namespace PartyElephant.Core.Minigames;

/// <summary>Settings of one match, set on <see cref="JinglePop.Options"/> before <c>Start</c>.</summary>
public sealed record PopOptions
{
    /// <summary>Time limit in seconds; 0 = the arena's own (210). The setting <c>popMinutes</c> (2..5) gives 120..300.</summary>
    public float TimeLimitSeconds { get; init; }
    /// <summary>Id of a built-in arena (<see cref="PopArenas"/>); null = the Snow Globe.</summary>
    public string? ArenaId { get; init; }
    public PopArena? Arena { get; init; }
    /// <summary>Car id per player id (default: Dasher for people, a seeded car for bots).</summary>
    public IReadOnlyDictionary<int, string>? Cars { get; init; }
    /// <summary>Talent id (see <see cref="PopTalents"/>) per player id; default: seeded.</summary>
    public IReadOnlyDictionary<int, string>? Talents { get; init; }
    /// <summary>Karts pass through each other and cannot be hit this long at the start (plan: 4 s).</summary>
    public float StartGraceSeconds { get; init; } = 4f;
    /// <summary>Hard cap on a match in seconds (safety).</summary>
    public float CapSeconds { get; init; } = 900f;
    public int StartBalloons { get; init; } = 3;
    /// <summary>Santa's flyover in a match (never in practice).</summary>
    public bool Santa { get; init; } = true;
    /// <summary>Tests and tools: start Santa's passes at these seconds (in practice too) instead of the seeded schedule.</summary>
    public IReadOnlyList<float>? SantaAt { get; init; }
}

/// <summary>Public read-out of one kart (tests, TV, bots).</summary>
public readonly record struct PopKartInfo(int PlayerId, float X, float Y, float Z, float Heading, float Vx, float Vz, float Vy, float Speed, bool Grounded,
    int Balloons, int Popped, string State, bool Invulnerable, bool Ghost, bool Boosting, bool Ram, string Item0, string Item1, int Charges0, int Place, float ShieldSeconds);

/// <summary>TV frame of Jingle Pop. World as Rally: X right, Z down (top view, north = -Z), Y up.</summary>
/// <param name="T">Tick.</param><param name="Tm">Seconds.</param><param name="Arena">Arena id.</param><param name="Left">Seconds left of the match.</param>
/// <param name="Zr">Radius of the open zone now (everything farther away is closed). Zn: radius of the next stage (0 = none), Zt: seconds until it closes (-1 = none planned).</param>
/// <param name="Sk">Seconds left of the Shake (0 = none). Al: karts alive (with balloons). Ck: element clock (seconds) for the moving parts.</param>
/// <param name="K">Karts and gremlins, in the order given to Start.</param><param name="Bx">Item boxes up (1) or down (0), in the arena file order filtered by player count.</param>
/// <param name="Pj">Things in play (snowballs, birds, bombs, puddles ...).</param><param name="Br">Indices (into Elements of the arena model) of broken ice plates.</param>
/// <param name="Sg">Indices of smashed solids. Gs: indices of shut gates (PopArenaModel.Gates).</param><param name="Ev">Recent events.</param>
/// <param name="Sa">Santa's flyover: the sleigh's path and the gifts falling or on the floor (null when the sky and the floor are empty).</param>
public sealed record PopFrame(int T, float Tm, string Arena, float Left, float Zr, float Zn, float Zt, float Sk, int Al, float Ck, PopKart[] K, byte[] Bx, PopProj[] Pj,
    int[] Br, int[] Sg, int[] Gs, FrameEvent[] Ev, SantaWire? Sa = null);

/// <param name="S">0 driving, 1 drifting, 2 airborne, 3 falling, 4 carried back, 5 knocked out (waiting to come back), 6 gone, 7 gremlin, 8 gremlin out (waiting), 9 gremlin wound.</param>
/// <param name="B">Balloons. Iv: 1 while invulnerable (blinking). Gh: 1 ghost. Bo: 1 boosting. Rm: 1 ramming (a hit steals). Sh/Mi/Ho: shield, mirror star, holly wreath active. Or: orbiting snowballs.
/// It0, It1: item ids (-1 none; see docs/POP.md), Dt: drift tier signed. Pl: place now. Car: car index.</param>
public readonly record struct PopKart(int Id, float X, float Y, float Z, float H, float Sp, int S, int B, int Car, int Iv, int Gh, int Bo, int Rm, int Sh, int Mi, int Ho, int Or,
    int It0, int It1, int Dt, int Pl);
/// <param name="Ty">Kind: 1 snowball, 2 robin, 3 bomb, 4 slick, 5 fruitcake, 6 firecrackers, 7 cannon ball, 8 frost, 9 rink. O: owner id. A: age 0..1 of its life. X2, Z2: the far end of a firecracker string.</param>
public readonly record struct PopProj(int Ty, int O, float X, float Y, float Z, float A, float X2, float Z2);

/// <summary>Phone view: own kart in full, the 12 nearest at the call rate, everyone else at 1/12 of it.</summary>
/// <remarks>All trailing fields are additive. <c>Sd</c> match seed and <c>Pc</c> player count (full messages only: the phone bakes the arena for that count and predicts gift boxes from the seed).
/// The world state the TV frame carries, in compact form, in every message (null = none): <c>Bd</c> item boxes that are down, as 30-bit words (box n is bit n % 30 of word n / 30, in arena order
/// for the player count), <c>Br</c> broken ice plates (indices into the baked elements), <c>Sg</c> smashed solids, <c>Gs</c> shut gates. The element clock is the message tick / 60.
/// <c>Sa</c> Santa's flyover (SantaSky.PhoneWire: absent = unchanged).</remarks>
public sealed record PopView(PopOwn Me, PopNear[] Near, PopFar[]? Far, PopProj[] Pj, string? Arena, float? Tl, int? Sd = null, int? Pc = null, int[]? Bd = null, int[]? Br = null, int[]? Sg = null, int[]? Gs = null,
    SantaWire? Sa = null);
/// <param name="It">[item0, charges0, roulette0 seconds left, item1, charges1, roulette1].</param>
/// <param name="Zr">Closed-zone radius now. Zt: seconds to the next closing (-1 none). Zw: seconds until your next zone pop (-1 not in a closed zone). Sk: Shake seconds left.
/// Tg: player id of the ringed target (-1 none). Tal: talent index, Tc: talent cooldown seconds left (0 = ready). Sh/Mi/Ho: seconds left. Lv love-struck seconds, So soot seconds.
/// Wn: warning bits 1 incoming robin, 2 gremlin within 14 m, 4 a rival ramming at you, 8 you are in a closing zone. Inf: spare balloon inflate progress 0..1. St: strip code 0 none 1 boost 2 slow.
/// Gc: gift boxes this kart has opened (the phone predicts the next surprise from it and the match seed).</param>
public readonly record struct PopOwn(float X, float Y, float Z, float H, float Vx, float Vy, float Vz, float Om, int Gr, int Dr, float Bo, int Sf, int S, int B, float Iv, int Gh,
    float[] It, float Zr, float Zt, float Zw, float Sk, int Tg, int Tal, float Tc, float Sh, float Mi, float Ho, float Lv, float So, int Wn, float Inf, int Pl, int Al, float Left, int Or, int St, int Gc = 0);
public readonly record struct PopNear(int Id, float X, float Y, float Z, float H, float Sp, int S, int B, int Car, int Gh, int Iv, int Sh, int Ho);
public readonly record struct PopFar(int Id, float X, float Z, int B, int S);

public partial class JinglePop : SimBase
{
    public const string Id = "pop";
    public override MinigameInfo Info { get; } = new(Id, "叮噹爆爆樂", "Jingle Pop", ScreenLayout.Shared, ControlScheme.Drive, true, 1, 36);
    /// <summary>The TV plays the slow-motion reel before the results (same hook as Jingle Rally).</summary>
    public double ExtraFinaleSeconds => Practice ? 0 : 8;

    // ---------------- tuning ----------------
    public const float Gravity = 22f, ShakeGravity = 0.35f, ShakeGrip = 0.5f, ShakePull = 2.5f;
    public const float TyreGrip = JingleRally.TyreGrip, KartRadius = 0.85f, GremlinRadius = 0.5f;
    public const float BrakeDecel = 24f, ReverseAccel = 10f, ReverseMax = 9f, YawResponse = 14f, WalkSpeed = 3f;
    public const float DriftMinSpeed = 10f, DriftEndSpeed = 7f;
    public const int InvulnTicks = 90, PopSpinTicks = 30, FallTicks = 50, CarryTicks = 90, KnockedTicks = 120, GremDeadTicks = 240, GremKilledTicks = 360;
    public const int ZoneDamageTicks = 180, TalentCooldownTicks = 40 * Hz, MaxBalloons = 4;
    public const float BumpRestitution = 0.35f;
    public const float GremlinTop = 27f, GremlinAcc = 17f, GremlinYaw = 3.3f;

    public PopOptions Options { get; set; } = new();

    private enum KS { Alive, Falling, Carried, Knocked, Gremlin, GremDead, Gone }

    private sealed class Kart
    {
        public float X, Y, Z, Vx, Vz, Vy, Psi, Om;
        public RallyCar Car = RallyCars.Dasher; public int CarIndex;
        public bool Grounded = true; public float VyG; public int AirTicks; public float AirStartY;
        public KS State; public int StateTicks;
        public float Steer; public bool Accel, Brake, Back;
        public bool Drifting; public int DriftDir; public float DriftCharge; public int DriftTier;
        public int BoostTicks; public float BoostStr; public int RamTicks;
        public int SpinTicks; public float SpinRate; public int NoSteerTicks, StickyTicks, GhostTicks, Invuln, TurnTicks;
        public SpeedStrips.Effect Strip; public int HazardCd, PadCd, GiftCount;
        public int Balloons, Popped, HopTicks, ZoneTicks, PlateIn = -1, PlateCd, GateCd;
        public int[] Item = [-1, -1], Charges = [0, 0], Roulette = [0, 0];
        public int Shield, Mirror, Holly, Magnet, Inflate, InflateProg, Love, Soot;
        public int Talent, TalentCd, TalentTicks, TalentTarget = -1, TowTicks;
        public int Wound, DashTicks, DashCd, GremTarget = -1, GremWait;
        public float FromX, FromY, FromZ, ToX, ToY, ToZ, ToPsi;
        public int Place;
        public RallySurface Surface;
        // bots
        public int BotMode, BotStuck, BotGoalTick = -9999, BotNode = -1, BotLapse, BotUseCd, BotTarget = -1, BotPhase, BotSlow;
        public float BotNoise; public int[]? BotDist; public int BotDistGoal = -1; public int BotDistTick = -9999;
        public bool IsGremlin => State is KS.Gremlin or KS.GremDead;
        public float Radius => State == KS.Gremlin ? GremlinRadius : KartRadius;
    }

    private PopArenaModel _m = null!;
    private PopDyn _dyn = new();
    private Kart[] _k = [];
    private int[] _order = [];
    private int _limitTicks, _capTick;
    private int[] _boxReady = [];
    private float _clock;
    private int _shakeTicks, _nextShake;
    private int[] _shakeAt = [];
    private (int At, float R, int Warn, string Kind)[] _closings = [];
    private readonly SpatialHash _hash = new(3f);
    private readonly List<(int A, int B)> _pairs = new();
    private int[] _plateCount = [];
    private int[] _gateUntil = [], _gateReadyAt = [];
    private int _aliveCount;
    private float[] _sx = [], _sz = [], _sh = [], _sbr = [];
    private int[] _sgate = [];

    public PopArenaModel Model => _m;
    public float TimeLimit => _limitTicks / (float)Hz;

    protected override void OnStart()
    {
        var o = Options;
        var arena = o.Arena ?? PopArenas.Get(o.ArenaId);
        _m = o.Arena != null ? new PopArenaModel(arena, Math.Max(1, N)) : PopArenas.Model(arena, Math.Max(1, N));
        float limit = o.TimeLimitSeconds > 0 ? o.TimeLimitSeconds : arena.TimeLimit;
        _limitTicks = (int)(limit * Hz);
        _capTick = (int)(o.CapSeconds * Hz);
        _dyn = new PopDyn
        {
            PlateBroken = new bool[_m.Elements.Length],
            SolidGone = new bool[_m.Solids.Length],
            GateShut = new bool[_m.Gates.Length],
        };
        _boxReady = new int[_m.Boxes.Length];
        int ns = _m.Solids.Length;
        _sx = new float[ns]; _sz = new float[ns]; _sh = new float[ns]; _sbr = new float[ns]; _sgate = new int[ns];
        for (int n = 0; n < ns; n++)
        {
            var s = _m.Solids[n];
            var (a0, b0, c0, d0) = PopGeom.Bounds(s);
            _sbr[n] = MathF.Sqrt(MathF.Pow((c0 - a0) * 0.5f, 2) + MathF.Pow((d0 - b0) * 0.5f, 2));
            _sgate[n] = s.Gate == "" ? -1 : Array.IndexOf(_m.Gates, s.Gate);
            _sx[n] = s.X; _sz[n] = s.Z; _sh[n] = s.Heading;
        }
        _plateCount = new int[_m.Elements.Length];
        _gateUntil = new int[_m.Gates.Length]; _gateReadyAt = new int[_m.Gates.Length];
        _giftReady = new int[_m.Elements.Length];
        _pressHit = new int[_m.Elements.Length];
        _projs.Clear(); _nextProjId = 1; _pickupSeq = 0;
        _closings = _m.Closings.Select(c => ((int)(c.At * _limitTicks), c.R, (int)(c.Warn * Hz), c.Kind)).ToArray();
        _shakeAt = Practice ? [] : arena.Shakes.Select(s => (int)(s * _limitTicks)).ToArray();
        _nextShake = 0; _shakeTicks = 0;

        // spawn: round the rim, facing inward, in a seeded order
        var slots = Enumerable.Range(0, N).OrderBy(i => Trait(i, 0x51ED)).ToArray();
        _k = new Kart[N];
        int ring = Math.Max(N, 8);
        for (int s = 0; s < N; s++)
        {
            int i = slots[s];
            var car = o.Cars != null && o.Cars.TryGetValue(P[i].PlayerId, out var cid) ? RallyCars.Get(cid)
                : P[i].IsBot ? RallyCars.All[(int)(Trait(i, 0xCA2) * RallyCars.All.Count) % RallyCars.All.Count] : RallyCars.Dasher;
            var k = new Kart { Car = car, CarIndex = IndexOf(car), Balloons = o.StartBalloons };
            var (x, z, h) = _m.Spawn(s, ring);
            k.X = x; k.Z = z; k.Psi = h; k.Y = arena.SpawnY;
            var g = _m.GroundAt(x, z, k.Y + 0.6f, _dyn); if (g.Has) k.Y = g.Y;
            k.GhostTicks = Practice ? 120 : (int)(o.StartGraceSeconds * Hz);
            k.Talent = TalentIndex(i, o);
            _k[i] = k;
        }
        _order = Enumerable.Range(0, N).ToArray();
        _aliveCount = N;
        Rank();
        SantaInit();
    }

    private static int IndexOf(RallyCar c) { for (int i = 0; i < RallyCars.All.Count; i++) if (RallyCars.All[i].Id == c.Id) return i; return 0; }
    private int TalentIndex(int i, PopOptions o)
    {
        if (o.Talents != null && o.Talents.TryGetValue(P[i].PlayerId, out var t)) { int ix = Array.IndexOf(PopTalents.Ids, t); if (ix >= 0) return ix; }
        return (int)(Trait(i, 0x7A1) * PopTalents.Ids.Length) % PopTalents.Ids.Length;
    }

    // ---------------- public read-out ----------------

    public PopKartInfo GetKart(int playerId)
    {
        int i = Index[playerId]; var k = _k[i];
        return new PopKartInfo(playerId, k.X, k.Y, k.Z, k.Psi, k.Vx, k.Vz, k.Vy, MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz), k.Grounded, k.Balloons, k.Popped, StateName(k),
            k.Invuln > 0, k.GhostTicks > 0, k.BoostTicks > 0, k.RamTicks > 0, ItemName(k.Item[0]), ItemName(k.Item[1]), k.Charges[0], k.Place, k.Shield * Dt);
    }

    public int Alive => _aliveCount;
    public float ClockSeconds => _clock;
    public bool ShakeActive => _shakeTicks > 0;
    public float ClosedRadiusNow => ClosedRadiusAt(TickNo);
    public int GremlinCount => _k.Count(k => k.State == KS.Gremlin);

    private string StateName(Kart k) => k.State switch
    {
        KS.Gone => "gone", KS.Falling => "falling", KS.Carried => "carried", KS.Knocked => "knocked", KS.Gremlin => k.Wound > 0 ? "wound" : "gremlin", KS.GremDead => "gremdead",
        _ => !k.Grounded ? "air" : k.Drifting ? "drift" : "drive",
    };

    // ---------------- debug / test hooks ----------------

    public void DebugPlace(int playerId, float x, float z, float heading, float speed = 0f, float? y = null)
    {
        var k = _k[Index[playerId]];
        k.X = x; k.Z = z; k.Psi = heading;
        var g = _m.GroundAt(x, z, (y ?? 0f) + 0.6f, _dyn);
        k.Y = y ?? (g.Has ? g.Y : 0f); k.Vx = MathF.Sin(heading) * speed; k.Vz = -MathF.Cos(heading) * speed; k.Vy = 0; k.Om = 0; k.Grounded = true; k.VyG = 0;
        k.Drifting = false;
    }
    public void DebugGhost(int playerId, int ticks) => _k[Index[playerId]].GhostTicks = ticks;
    public void DebugInvuln(int playerId, int ticks) => _k[Index[playerId]].Invuln = ticks;
    public void DebugSetBalloons(int playerId, int n) => _k[Index[playerId]].Balloons = n;
    public void DebugRam(int playerId, int ticks) { var k = _k[Index[playerId]]; k.RamTicks = ticks; }
    public void DebugBoost(int playerId, float seconds, float strength) => Boost(_k[Index[playerId]], seconds, strength);
    public void DebugLaunch(int playerId, float vy) { var k = _k[Index[playerId]]; k.Grounded = false; k.Vy = vy; k.AirTicks = 0; k.AirStartY = k.Y; }
    public void DebugGrant(int playerId, int slot, string item, int charges = 1) { var k = _k[Index[playerId]]; k.Item[slot] = ItemIndex(item); k.Charges[slot] = charges; k.Roulette[slot] = 0; }
    public void DebugTalentCooldown(int playerId, int ticks) => _k[Index[playerId]].TalentCd = ticks;
    public void DebugSetTalent(int playerId, string talent) => _k[Index[playerId]].Talent = Math.Max(0, Array.IndexOf(PopTalents.Ids, talent));
    public bool DebugHit(int victim, int attacker, int cause, bool reflectable = true) => Hit(Index[victim], attacker < 0 ? -1 : Index[attacker], cause, reflectable);
    public void DebugSteal(int attacker, int victim, int how) => Steal(Index[attacker], Index[victim], how);
    public void DebugMakeGremlin(int playerId, float x, float z)
    {
        int i = Index[playerId]; var k = _k[i];
        if (k.State is KS.Alive) { k.Balloons = 0; Knockout(i, -1, PopCause.Zone); }
        BecomeGremlin(i, k); k.X = x; k.Z = z; k.Y = _m.Data.SpawnY; k.StateTicks = 0;
    }
    public int DebugBoxCount => _m.Boxes.Length;
    public void DebugClock(int ticks) { }
    public int ProjectileCount => _projs.Count;
    public void DebugPopAt(int i) { }

    // ---------------- tick ----------------

    protected override void OnTick(PlayerInput[] inputs)
    {
        _clock = TickNo * Dt;
        _dyn.T = _clock;
        for (int i = 0; i < N; i++) ReadInput(i, inputs[i]);
        UpdateWorldPre();
        const int sub = 2;
        float dt = Dt / sub;
        for (int s = 0; s < sub; s++)
        {
            for (int i = 0; i < N; i++) StepKart(i, dt);
            Collide();
        }
        for (int i = 0; i < N; i++) PostKart(i);
        UpdateItems();
        UpdateWorldPost();
        Rank();
        if (!Practice) CheckEnd();
    }

    private void ReadInput(int i, in PlayerInput inp)
    {
        var k = _k[i];
        float steer = MathF.Abs(inp.StickX) > 1e-3f ? inp.StickX : inp.TiltX;
        steer = float.IsFinite(steer) ? Math.Clamp(steer, -1f, 1f) : 0f;
        if (MathF.Abs(steer) < 0.02f) steer = 0;
        k.Steer = steer;
        k.Accel = inp.Has(Buttons.A);
        k.Brake = inp.Has(Buttons.B);
        k.Back = inp.TiltY < -0.35f;
        if (k.GhostTicks > 0) k.GhostTicks--;
        if (k.Invuln > 0) k.Invuln--;
        if (k.SpinTicks > 0) k.SpinTicks--;
        if (k.NoSteerTicks > 0) k.NoSteerTicks--;
        if (k.StickyTicks > 0) k.StickyTicks--;
        if (k.HazardCd > 0) k.HazardCd--;
        if (k.PadCd > 0) k.PadCd--;
        if (k.PlateCd > 0) k.PlateCd--;
        if (k.GateCd > 0) k.GateCd--;
        if (k.BoostTicks > 0) { k.BoostTicks--; if (k.BoostTicks == 0) k.BoostStr = 0; }
        if (k.RamTicks > 0) k.RamTicks--;
        if (k.HopTicks > 0) k.HopTicks--;
        if (k.TalentCd > 0) k.TalentCd--;
        if (k.TalentTicks > 0) k.TalentTicks--;
        if (k.Love > 0) k.Love--;
        if (k.Soot > 0) k.Soot--;
        if (k.Shield > 0) k.Shield--;
        if (k.Mirror > 0) k.Mirror--;
        if (k.Holly > 0) k.Holly--;
        if (k.Magnet > 0) k.Magnet--;
        for (int s = 0; s < 2; s++) if (k.Roulette[s] > 0) k.Roulette[s]--;
        k.Strip.Tick();

        switch (k.State)
        {
            case KS.Gone: k.Steer = 0; k.Accel = false; k.Brake = true; return;
            case KS.Gremlin:
                k.Accel = true; k.Brake = false;
                if (k.Wound > 0) { k.Wound--; k.Steer = 0; }
                if (k.DashCd > 0) k.DashCd--;
                if (k.DashTicks > 0) k.DashTicks--;
                if (k.Wound == 0 && k.DashCd == 0 && (Pressed(i, inp, Buttons.A) || Pressed(i, inp, Buttons.B) || Pressed(i, inp, Buttons.C)))
                { k.DashTicks = 30; k.DashCd = 3 * Hz; Haptic(i, Haptics.Dash, 0.5f); }
                return;
            case KS.Alive: break;
            default: return;
        }
        if (Pressed(i, inp, Buttons.C)) OnItemPressed(i);
        if (Pressed(i, inp, Buttons.D)) OnTalentPressed(i);
        if (k.SpinTicks > 0) { k.Steer = 0; k.Accel = false; k.Brake = false; }
        else if (k.NoSteerTicks > 0) k.Steer = 0;
        if (k.Love > 0)
        {
            var (lx, lz) = LoveDir(i);
            float err = RallyTrackModel.Wrap(MathF.Atan2(lx, -lz) - k.Psi);
            k.Steer = Math.Clamp(k.Steer * 0.3f + err * 0.8f, -1f, 1f);
        }

        // quick reverse: brake from a standstill spins the kart round
        float speed = MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz);
        if (k.TurnTicks > 0) k.TurnTicks--;
        else if (Pressed(i, inp, Buttons.B) && !k.Accel && speed < 1.2f && k.Grounded && k.SpinTicks == 0) k.TurnTicks = 24;

        if (!k.Drifting)
        {
            if (k.Accel && k.Brake && MathF.Abs(k.Steer) > 0.25f && k.Grounded && speed >= DriftMinSpeed && k.SpinTicks == 0)
            { k.Drifting = true; k.DriftDir = k.Steer > 0 ? 1 : -1; k.DriftCharge = 0; k.DriftTier = 0; Haptic(i, Haptics.Tick, 0.3f, buzz: false); }
        }
        else
        {
            if (!k.Accel || !k.Brake) EndDrift(i, true);
            else if (speed < DriftEndSpeed || !k.Grounded) EndDrift(i, false);
            else
            {
                float sIn = k.Steer * k.DriftDir;
                k.DriftCharge += Dt * k.Car.DriftCharge * (0.6f + 0.4f * (0.5f + 0.5f * sIn));
                int tier = k.DriftCharge >= JingleRally.DriftTierSeconds[2] ? 3 : k.DriftCharge >= JingleRally.DriftTierSeconds[1] ? 2 : k.DriftCharge >= JingleRally.DriftTierSeconds[0] ? 1 : 0;
                if (tier > k.DriftTier) { k.DriftTier = tier; Haptic(i, Haptics.Drift, 0.25f + 0.25f * tier); }
            }
        }
    }

    private (float X, float Z) LoveDir(int i)
    {
        var k = _k[i];
        int src = k.TalentTarget;
        if (src < 0 || src >= N) return (MathF.Sin(k.Psi), -MathF.Cos(k.Psi));
        var o = _k[src];
        float dx = o.X - k.X, dz = o.Z - k.Z, l = MathF.Sqrt(dx * dx + dz * dz);
        return l < 1e-3f ? (MathF.Sin(k.Psi), -MathF.Cos(k.Psi)) : (dx / l, dz / l);
    }

    private void EndDrift(int i, bool boost)
    {
        var k = _k[i];
        if (!k.Drifting) return;
        int tier = k.DriftTier;
        k.Drifting = false; k.DriftCharge = 0; k.DriftTier = 0;
        float sp = MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz);
        if (k.Grounded) { k.Vx = MathF.Sin(k.Psi) * sp * 0.985f; k.Vz = -MathF.Cos(k.Psi) * sp * 0.985f; }
        if (boost && tier > 0)
        {
            Boost(k, JingleRally.DriftBoostSeconds[tier - 1], JingleRally.DriftBoostStrength[tier - 1]);
            if (tier == 3) k.RamTicks = Math.Max(k.RamTicks, (int)(JingleRally.DriftBoostSeconds[2] * Hz));    // the top-tier drift boost rams
            Emit("boost", i, tier);
            Haptic(i, Haptics.Boost, 0.4f + 0.2f * tier);
        }
    }

    private static void Boost(Kart k, float seconds, float strength)
    {
        int t = (int)(seconds * Hz);
        if (t >= k.BoostTicks) { k.BoostTicks = t; k.BoostStr = strength; }
        else if (strength > k.BoostStr) k.BoostStr = strength;
    }

    // ---------------- per-kart physics ----------------

    private float GravityNow => _shakeTicks > 0 ? Gravity * ShakeGravity : Gravity;

    private void StepKart(int i, float dt)
    {
        var k = _k[i];
        switch (k.State)
        {
            case KS.Alive:
            case KS.Gremlin:
            case KS.Gone:
                StepDriving(i, k, dt);
                break;
            case KS.Falling:
                k.Vy -= Gravity * dt; k.Y += k.Vy * dt;
                k.X += k.Vx * dt; k.Z += k.Vz * dt;
                k.Vx *= 1f - 0.5f * dt; k.Vz *= 1f - 0.5f * dt;
                break;
        }
    }

    private static readonly RallyCar GremlinCar = new("gremlin", "發條怪", "Gremlin", 5, 5, 4, 1, 3, 3);

    private void StepDriving(int i, Kart k, float dt)
    {
        bool grem = k.State == KS.Gremlin;
        var car = grem ? GremlinCar : k.Car;
        float fx = MathF.Sin(k.Psi), fz = -MathF.Cos(k.Psi), rx = -fz, rz = fx;
        float vf = k.Vx * fx + k.Vz * fz, vl = k.Vx * rx + k.Vz * rz;
        float yRef = k.Grounded ? k.Y + PopArenaModel.StepUp : k.Y + 0.3f;
        var g = _m.GroundAt(k.X, k.Z, yRef, _dyn);

        var surf = k.Grounded && g.Has ? _m.SurfaceAt(k.X, k.Z, g.Y, g) : k.Surface;
        k.Surface = surf;
        float ignore = car.Ignore;
        float capMul = RallyTrackModel.SurfaceCap(surf), gripS = RallyTrackModel.SurfaceGrip(surf);
        if (surf is RallySurface.Snow or RallySurface.DeepSnow) { capMul = 1f - (1f - capMul) * (1f - ignore); gripS = 1f - (1f - gripS) * (1f - 0.5f * ignore); }
        if (surf is RallySurface.Mud or RallySurface.Slush or RallySurface.Jelly) { capMul = 1f - (1f - capMul) * (1f - 0.5f * ignore); gripS = 1f - (1f - gripS) * (1f - 0.25f * ignore); }
        if (surf is RallySurface.Ice or RallySurface.Icing or RallySurface.Oil) gripS *= car.IceGrip;
        gripS *= ZoneGrip(i, k);
        if (_shakeTicks > 0) gripS *= ShakeGrip;
        if (k.StickyTicks > 0) capMul *= 0.55f;
        if (surf == RallySurface.Boost && k.Grounded && k.BoostTicks < 20) Boost(k, 0.9f, 0.8f);

        bool boosting = k.BoostTicks > 0 || k.DashTicks > 0;
        float boostStr = k.DashTicks > 0 ? MathF.Max(k.BoostStr, 0.9f) : k.BoostStr;
        float topBase = (grem ? GremlinTop : car.Top) * capMul * (boosting ? 1f + JingleRally.BoostTopFactor * boostStr : 1f);
        float topNow = topBase * k.Strip.Cap;
        bool acc = k.Accel, br = k.Brake;

        if (k.Grounded)
        {
            if (k.Drifting) DriftStep(k, car, dt, gripS, topNow, topBase, acc, boosting, boostStr);
            else
            {
                if (acc || boosting)
                {
                    float r = Math.Clamp(vf / topNow, 0f, 1f);
                    float a = vf < 0 ? car.Acc * 1.2f : (car.Acc + (boosting ? JingleRally.BoostAccel * boostStr : 0f)) * (1f - r * r);
                    vf += MathF.Max(0f, a) * dt;
                }
                else if (br)
                {
                    if (vf > 0.5f) vf = MathF.Max(0f, vf - BrakeDecel * dt);
                    else vf = MathF.Max(vf - ReverseAccel * dt, -ReverseMax);
                }
                else if (vf != 0)
                {
                    float c = (1.8f + 0.0025f * vf * vf) * dt;
                    vf = MathF.Abs(vf) <= c ? 0f : vf - MathF.Sign(vf) * c;
                }
                if (vf > topNow) vf -= (vf - topNow) * MathF.Min(1f, 2.4f * dt);
                vf = SpeedStrips.StepSpeed(k.Strip, vf, topBase, dt);

                float ramp = Math.Clamp(MathF.Abs(vf) / 5f, 0f, 1f);
                float aGrip = gripS * TyreGrip * car.Grip;
                float yawMax = MathF.Min(car.Yaw * ramp, 1.3f * aGrip / MathF.Max(MathF.Abs(vf), 5f));
                yawMax = MathF.Max(yawMax, 0.3f * car.Yaw * ramp);
                float target = k.TurnTicks > 0 ? MathF.PI / 0.4f : k.SpinTicks > 0 ? k.SpinRate : k.Steer * yawMax * (vf < -0.5f ? -1f : 1f);
                k.Om += (target - k.Om) * MathF.Min(1f, YawResponse * dt);
                k.Psi += k.Om * dt;

                float nfx = MathF.Sin(k.Psi), nfz = -MathF.Cos(k.Psi), nrx = -nfz, nrz = nfx;
                float wx = vf * fx + vl * rx, wz = vf * fz + vl * rz;
                float nvf = wx * nfx + wz * nfz, nvl = wx * nrx + wz * nrz;
                float maxD = aGrip * dt;
                float dl = Math.Clamp(-nvl, -maxD, maxD);
                nvl += dl;
                if (MathF.Abs(dl) >= maxD * 0.999f) nvf -= MathF.Sign(nvf) * MathF.Min(MathF.Abs(nvf), 0.12f * maxD);
                k.Vx = nfx * nvf + nrx * nvl; k.Vz = nfz * nvf + nrz * nvl;
            }
            if (surf == RallySurface.DeepSnow) { float dr = 1f - 0.4f * dt; k.Vx *= dr; k.Vz *= dr; }
            else if (RallyTrackModel.SurfaceDrag(surf) is var sd and > 0f) { float dr = 1f - sd * (1f - 0.5f * ignore) * dt; k.Vx *= dr; k.Vz *= dr; }
            if (_shakeTicks > 0) PullToCentre(k, dt);
        }
        else
        {
            float target = k.Steer * 0.55f * car.Yaw;
            k.Om += (target - k.Om) * MathF.Min(1f, 3f * dt);
            k.Psi += k.Om * dt;
            float ad = 1f - 0.08f * dt; k.Vx *= ad; k.Vz *= ad;
            if (_shakeTicks > 0) PullToCentre(k, dt * 0.5f);
        }

        // move (against the blocks, then solids and the glass rim)
        float ox = k.X, oz = k.Z;
        k.X += k.Vx * dt; k.Z += k.Vz * dt;
        if (k.State != KS.Gone && _m.BlockedBelow(k.X, k.Z, k.Y))
        {
            if (!_m.BlockedBelow(k.X, oz, k.Y)) { k.Z = oz; k.Vz *= -0.2f; }
            else if (!_m.BlockedBelow(ox, k.Z, k.Y)) { k.X = ox; k.Vx *= -0.2f; }
            else { k.X = ox; k.Z = oz; k.Vx *= -0.2f; k.Vz *= -0.2f; }
            k.Strip.Clear();
        }
        SolidsAndRim(i, k);

        // ground, take-off, landing
        var g2 = _m.GroundAt(k.X, k.Z, k.Grounded ? k.Y + PopArenaModel.StepUp : k.Y + 0.3f, _dyn);
        float gt = GravityNow;
        if (k.Grounded)
        {
            if (g2.Has)
            {
                float predicted = k.Y + k.VyG * dt - 0.5f * gt * dt * dt;
                if (g2.Y < predicted - 0.04f && g2.Y < k.Y - 0.35f)
                { k.Grounded = false; k.Vy = k.VyG; k.Y = predicted; k.AirTicks = 0; k.AirStartY = k.Y; if (k.Drifting) EndDrift(i, false); }
                else { k.VyG = (g2.Y - k.Y) / dt; k.Y = g2.Y; }
            }
            else { k.Grounded = false; k.Vy = k.VyG; k.AirTicks = 0; k.AirStartY = k.Y; if (k.Drifting) EndDrift(i, false); }
        }
        if (!k.Grounded)
        {
            k.Vy -= gt * dt; k.Y += k.Vy * dt; k.AirTicks++;
            if (g2.Has && k.Y <= g2.Y && k.Vy <= 0.5f) Land(i, k, g2.Y);
            else if (k.Y < _m.MinY - 7f)
            {
                if (k.State == KS.Alive) StartFall(i, k, PopCause.Fall);
                else if (k.State == KS.Gremlin) GremlinFell(i, k);
            }
        }
        if (k.State != KS.Gone) ApplyElements(i, k, dt);
    }

    private void PullToCentre(Kart k, float dt)
    {
        float l = MathF.Sqrt(k.X * k.X + k.Z * k.Z);
        if (l < 4f) return;
        k.Vx -= k.X / l * ShakePull * dt; k.Vz -= k.Z / l * ShakePull * dt;
    }

    private void DriftStep(Kart k, RallyCar car, float dt, float gripS, float topNow, float topBase, bool acc, bool boosting, float boostStr)
    {
        float vx = k.Vx, vz = k.Vz;
        float v = MathF.Sqrt(vx * vx + vz * vz);
        float psiV = v > 1f ? MathF.Atan2(vx, -vz) : k.Psi;
        int dir = k.DriftDir;
        float sIn = k.Steer * dir;
        float kf = 0.75f + 0.45f * sIn;
        float aDrift = (0.5f + 0.5f * gripS) * TyreGrip * car.Grip;
        float wv = dir * kf * MathF.Min(1.35f * aDrift / MathF.Max(v, 6f), car.Yaw * 1.1f);
        psiV += wv * dt;
        float beta = dir * (0.28f + 0.26f * (0.5f + 0.5f * sIn));
        float oldPsi = k.Psi;
        float want = psiV + beta;
        k.Psi += RallyTrackModel.Wrap(want - k.Psi) * MathF.Min(1f, 9f * dt);
        k.Om = RallyTrackModel.Wrap(k.Psi - oldPsi) / dt;
        float topD = topNow * 0.97f;
        if (acc || boosting)
        {
            float r = Math.Clamp(v / topD, 0f, 1f);
            v += MathF.Max(0f, (car.Acc + (boosting ? JingleRally.BoostAccel * boostStr : 0f)) * 0.8f * (1f - r * r)) * dt;
        }
        v -= 1.2f * dt;
        if (v > topD) v -= (v - topD) * MathF.Min(1f, 2.4f * dt);
        v = SpeedStrips.StepSpeed(k.Strip, v, topBase, dt);
        v = MathF.Max(v, 0f);
        k.Vx = MathF.Sin(psiV) * v; k.Vz = -MathF.Cos(psiV) * v;
    }

    private void Land(int i, Kart k, float gy)
    {
        float impact = -k.Vy;
        float airS = k.AirTicks * Dt / 2f;
        float drop = k.AirStartY - gy;
        k.Y = gy; k.Grounded = true; k.Vy = 0; k.VyG = 0;
        if (airS > 0.3f)
        {
            Emit("jump", i, R2(airS));
            if (impact > 18f)
            {
                Emit("landHard", i, R2(impact));
                float lose = Math.Clamp((impact - 18f) * 0.02f, 0f, 0.3f);
                k.Vx *= 1f - lose; k.Vz *= 1f - lose;
            }
            else if (airS > 0.45f && k.Brake) { Boost(k, 0.7f, 0.5f); Emit("boost", i, 0); }
            Haptic(i, Haptics.Land, Math.Clamp(impact / 14f, 0.3f, 1f));
        }
        k.AirTicks = 0;
        if (k.State == KS.Alive && drop > 3f) k.HopTicks = Math.Max(k.HopTicks, 20);
    }

    // ---------------- walls: solids and the glass rim ----------------

    private void SolidsAndRim(int i, Kart k)
    {
        if (k.State == KS.Gone) return;
        float r = k.Radius;
        var sols = _m.Solids;
        for (int n = 0; n < sols.Length; n++)
        {
            var s = sols[n];
            if (_dyn.SolidGone[n]) continue;
            if (k.Y + 1.1f < s.Y0 || k.Y > s.Y1 - 0.15f) continue;
            if (_sgate[n] >= 0 && !_dyn.GateShut[_sgate[n]]) continue;
            float px = _sx[n], pz = _sz[n], ph = _sh[n];
            { float bx = k.X - px, bz = k.Z - pz, br = _sbr[n] + r; if (bx * bx + bz * bz > br * br) continue; }
            float nx, nz, pen;
            if (s.Shape == "rect")
            {
                float sn = MathF.Sin(ph), cs = MathF.Cos(ph);
                float dx = k.X - px, dz = k.Z - pz;
                float u = dx * cs + dz * sn, v = dx * sn - dz * cs;
                float cu = Math.Clamp(u, -s.Hx, s.Hx), cv = Math.Clamp(v, -s.Hz, s.Hz);
                float ex = u - cu, ev = v - cv, d2 = ex * ex + ev * ev;
                if (d2 >= r * r) continue;
                float lx, lv;
                if (d2 < 1e-8f)
                {
                    float pu = s.Hx - MathF.Abs(u), pv = s.Hz - MathF.Abs(v);
                    if (pu < pv) { lx = u >= 0 ? 1 : -1; lv = 0; pen = pu + r; } else { lx = 0; lv = v >= 0 ? 1 : -1; pen = pv + r; }
                }
                else { float d = MathF.Sqrt(d2); lx = ex / d; lv = ev / d; pen = r - d; }
                nx = lx * cs + lv * sn; nz = lx * sn - lv * cs;
            }
            else
            {
                float dx = k.X - px, dz = k.Z - pz, rr = r + s.R, d2 = dx * dx + dz * dz;
                if (d2 >= rr * rr) continue;
                float d = MathF.Sqrt(d2);
                if (d < 1e-4f) { nx = 1; nz = 0; } else { nx = dx / d; nz = dz / d; }
                pen = rr - d;
            }
            if (s.Breakable && (k.RamTicks > 0 || k.BoostTicks > 0) && k.State == KS.Alive)
            {
                _dyn.SolidGone[n] = true; Emit("smash", i, n); Haptic(i, Haptics.Bump, 0.6f);
                continue;
            }
            k.X += nx * pen; k.Z += nz * pen;
            float vn = k.Vx * nx + k.Vz * nz;
            if (vn < 0f)
            {
                float into = -vn;
                k.Vx -= nx * vn * 1.2f; k.Vz -= nz * vn * 1.2f;
                float tx = -nz, tz = nx, vt = k.Vx * tx + k.Vz * tz, loss = MathF.Min(0.4f, 0.02f * into + 0.004f);
                k.Vx -= tx * vt * loss; k.Vz -= tz * vt * loss;
                if (into > 5f && k.Drifting) EndDrift(i, false);
                if (into > 2.5f && k.State == KS.Alive) Haptic(i, Haptics.Bump, Math.Clamp(into / 12f, 0.15f, 0.6f));
            }
        }
        if (_m.Data.Rim.Kind == "wall" && k.Y < 3.5f)
        {
            float rim = _m.RimRadius - r;
            float l2 = k.X * k.X + k.Z * k.Z;
            if (l2 > rim * rim)
            {
                float l = MathF.Sqrt(l2), nx = -k.X / l, nz = -k.Z / l;
                k.X = -nx * rim; k.Z = -nz * rim;
                float vn = k.Vx * nx + k.Vz * nz;
                if (vn < 0f)
                {
                    k.Vx -= nx * vn * 1.15f; k.Vz -= nz * vn * 1.15f;
                    float tx = -nz, tz = nx, vt = k.Vx * tx + k.Vz * tz, loss = MathF.Min(0.4f, 0.02f * -vn + 0.004f);
                    k.Vx -= tx * vt * loss; k.Vz -= tz * vt * loss;
                    if (-vn > 5f && k.Drifting) EndDrift(i, false);
                }
            }
        }
    }

    // ---------------- kart against kart ----------------

    private void Collide()
    {
        _hash.Clear();
        for (int i = 0; i < N; i++)
        {
            var k = _k[i];
            if (k.State is KS.Alive or KS.Gremlin) _hash.Insert(i, new Vector2(k.X, k.Z));
        }
        _hash.Pairs(_pairs);
        foreach (var (a, b) in _pairs)
        {
            var ka = _k[a]; var kb = _k[b];
            if (ka.State == KS.Gremlin && kb.State == KS.Gremlin) continue;
            if (ka.State == KS.Gremlin || kb.State == KS.Gremlin) { GremlinContact(a, b); continue; }
            float dx = ka.X - kb.X, dz = ka.Z - kb.Z;
            float d2 = dx * dx + dz * dz;
            if (d2 < 2.9f * 2.9f)
            {
                if (TryStomp(a, b, d2)) continue;
                if (TryStomp(b, a, d2)) continue;
            }
            if (ka.GhostTicks > 0 || kb.GhostTicks > 0) continue;
            if (MathF.Abs(ka.Y - kb.Y) > 1.5f) continue;
            float rr = 2f * KartRadius;
            if (d2 >= rr * rr) continue;
            float d = MathF.Sqrt(d2);
            float nx, nz;
            if (d < 1e-4f) { nx = 1; nz = 0; d = 0; } else { nx = dx / d; nz = dz / d; }
            float ma = ka.Car.Weight_, mb = kb.Car.Weight_;
            float inv = 1f / (ma + mb);
            float pen = rr - d;
            ka.X += nx * pen * (mb * inv); ka.Z += nz * pen * (mb * inv);
            kb.X -= nx * pen * (ma * inv); kb.Z -= nz * pen * (ma * inv);
            float rvx = ka.Vx - kb.Vx, rvz = ka.Vz - kb.Vz;
            float vn = rvx * nx + rvz * nz;
            if (vn >= 0) continue;
            float aInto = -(ka.Vx * nx + ka.Vz * nz), bInto = kb.Vx * nx + kb.Vz * nz;     // speed of each toward the other
            bool aRams = ka.RamTicks > 0 && aInto > 3.5f, bRams = kb.RamTicks > 0 && bInto > 3.5f;
            if (aRams && bRams) { if (aInto > bInto + 1f) bRams = false; else if (bInto > aInto + 1f) aRams = false; else aRams = bRams = false; }
            float j = -(1f + BumpRestitution) * vn / (1f / ma + 1f / mb);
            ka.Vx += nx * j / ma; ka.Vz += nz * j / ma;
            kb.Vx -= nx * j / mb; kb.Vz -= nz * j / mb;
            float closing = -vn;
            if (ka.Drifting && closing > 8f) EndDrift(a, false);
            if (kb.Drifting && closing > 8f) EndDrift(b, false);
            if (aRams) Steal(a, b, 1);
            else if (bRams) Steal(b, a, 1);
            if (ka.Holly > 0 && kb.Holly == 0) Hit(b, a, PopCause.Holly, reflectable: false);
            else if (kb.Holly > 0 && ka.Holly == 0) Hit(a, b, PopCause.Holly, reflectable: false);
            if (closing > 3.5f) { Haptic(a, Haptics.Bump, Math.Clamp(closing / 14f, 0.2f, 1f) * (mb * inv) * 1.4f); Haptic(b, Haptics.Bump, Math.Clamp(closing / 14f, 0.2f, 1f) * (ma * inv) * 1.4f); }
        }
    }

    private bool TryStomp(int a, int b, float d2)
    {
        var ka = _k[a]; var kb = _k[b];
        if (ka.Grounded || ka.Vy > -2f || ka.AirTicks < 14 || ka.GhostTicks > 0 || kb.GhostTicks > 0) return false;
        float dy = ka.Y - kb.Y;
        if (d2 > 1.9f * 1.9f || dy < 0.25f || dy > 3.4f) return false;
        if (ka.HopTicks == 0 && ka.AirStartY - kb.Y < 1.2f) return false;
        ka.Vy = 7f; ka.AirTicks = 0; ka.AirStartY = ka.Y;
        Steal(a, b, 2);
        return true;
    }

    // ---------------- hits ----------------

    /// <summary>A balloon pops. Returns true when the victim lost one. A Mirror Star, an orbiting snowball and the Bauble Shield answer attacks (<paramref name="reflectable"/>, <paramref name="ignoreGuards"/> skips
    /// them), the start grace and the invulnerability stop everything except falls and the closing zone (<paramref name="ignoreInvuln"/>).</summary>
    private bool Hit(int v, int attacker, int cause, bool reflectable = true, bool ignoreInvuln = false, bool ignoreGuards = false)
    {
        var k = _k[v];
        if (k.State != KS.Alive || k.Balloons <= 0) return false;
        if (k.GhostTicks > 0 && !(ignoreInvuln && cause == PopCause.Zone)) return false;
        if (k.Invuln > 0 && !ignoreInvuln) return false;
        if (!ignoreGuards)
        {
            if (k.Mirror > 0 && reflectable && attacker >= 0 && attacker != v)
            {
                Emit2("reflect", v, attacker, cause);
                Haptic(v, Haptics.Tap, 0.5f);
                return Hit(attacker, v, cause, reflectable: false);
            }
            if (OrbitCount(k) > 0 && cause is PopCause.Snowball or PopCause.Robin or PopCause.Cannon or PopCause.Bomb or PopCause.Gremlin or PopCause.Fruitcake or PopCause.Firecracker or PopCause.Holly)
            { ConsumeOrbit(k); k.Invuln = Math.Max(k.Invuln, 12); Emit2("block", v, attacker, cause); Haptic(v, Haptics.Tap, 0.6f); return false; }
            if (k.Shield > 0) { k.Shield = 0; k.Invuln = Math.Max(k.Invuln, 20); Emit2("shield", v, attacker, cause); Haptic(v, Haptics.Bump, 0.7f); return false; }
        }
        k.Balloons--;
        if (attacker >= 0 && attacker != v) _k[attacker].Popped++;
        k.Invuln = InvulnTicks;
        k.InflateProg = 0;
        if (cause != PopCause.Fall && cause != PopCause.Zone) { k.SpinTicks = Math.Max(k.SpinTicks, PopSpinTicks); k.SpinRate = k.Om >= 0 ? 9f : -9f; if (k.Drifting) EndDrift(v, false); }
        Emit2("pop", v, attacker, cause);
        Haptic(v, Haptics.Hit, 0.9f);
        if (k.Balloons <= 0) Knockout(v, attacker, cause);
        return true;
    }

    private void Knockout(int v, int attacker, int cause)
    {
        var k = _k[v];
        k.Balloons = 0;
        Emit2("elim", v, attacker, cause);
        Haptic(v, Haptics.Out, 1f);
        if (k.Drifting) EndDrift(v, false);
        k.BoostTicks = 0; k.RamTicks = 0; k.Strip.Clear(); k.Holly = 0; k.Shield = 0; k.Mirror = 0; k.Magnet = 0; k.Inflate = 0;
        ClearItems(k);
        k.State = KS.Knocked; k.StateTicks = 0;
        if (Practice) return;
        MarkOut(v, 0);
        _aliveCount--;
    }

    private void Steal(int attacker, int victim, int how)
    {
        var a = _k[attacker]; var v = _k[victim];
        if (a.State != KS.Alive || v.State != KS.Alive) return;
        if (a.Balloons <= 0 || a.GhostTicks > 0) return;
        if (v.GhostTicks > 0 || v.Invuln > 0 || v.Balloons <= 0) return;
        int cause = how == 1 ? PopCause.Ram : PopCause.Stomp;
        if (OrbitCount(v) > 0) { ConsumeOrbit(v); v.Invuln = Math.Max(v.Invuln, 12); Emit2("block", victim, attacker, cause); return; }
        if (v.Shield > 0) { v.Shield = 0; v.Invuln = Math.Max(v.Invuln, 20); Emit2("shield", victim, attacker, cause); return; }
        v.Balloons--;
        a.Popped++;
        v.Invuln = InvulnTicks; v.InflateProg = 0;
        v.SpinTicks = Math.Max(v.SpinTicks, PopSpinTicks); v.SpinRate = v.Om >= 0 ? 9f : -9f;
        if (v.Drifting) EndDrift(victim, false);
        if (a.Balloons < MaxBalloons) a.Balloons++;
        Emit2("steal", attacker, victim, how);
        Emit2("pop", victim, attacker, cause);
        Haptic(victim, Haptics.Hit, 0.9f); Haptic(attacker, Haptics.Boost, 0.7f);
        if (v.Balloons <= 0) Knockout(victim, attacker, cause);
    }

    private void StartFall(int i, Kart k, int cause)
    {
        if (k.State != KS.Alive) return;
        Emit2("fall", i, -1, cause);
        k.Drifting = false; k.DriftCharge = 0; k.DriftTier = 0; k.Grounded = false;
        k.BoostTicks = 0; k.RamTicks = 0; k.SpinTicks = 0; k.Strip.Clear(); k.Inflate = 0; k.HopTicks = 0;
        if (k.GhostTicks == 0) Hit(i, -1, PopCause.Fall, reflectable: false, ignoreInvuln: true, ignoreGuards: true);
        if (k.State == KS.Knocked) return;
        k.State = KS.Falling; k.StateTicks = 0;
        k.FromX = k.X; k.FromY = k.Y; k.FromZ = k.Z;
        if (k.Vy > 0) k.Vy = 0;
        Haptic(i, Haptics.Hit, 0.6f);
    }

    private void StartCarry(int i, Kart k)
    {
        float limit = MathF.Max(12f, MathF.Min(_m.Radius, ClosedRadiusAt(TickNo)) - 7f);
        float ang0 = MathF.Atan2(k.X, -k.Z);
        float r0 = Math.Clamp(MathF.Sqrt(k.X * k.X + k.Z * k.Z) * 0.9f, 10f, limit);
        float tx = 0, tz = 14f; bool found = false;
        for (int t = 0; t < 14 && !found; t++)
        {
            float ang = ang0 + (t % 2 == 0 ? 1 : -1) * (t / 2) * 0.35f;
            float r = Math.Clamp(r0 - (t / 4) * 4f, 8f, limit);
            float x = MathF.Sin(ang) * r, z = -MathF.Cos(ang) * r;
            var g = _m.GroundAt(x, z, _m.Data.SpawnY + 0.5f, _dyn);
            if (!g.Has || MathF.Abs(g.Y - _m.Data.SpawnY) > 0.7f || !PlaceFree(x, z, g.Y, 3.5f)) continue;
            tx = x; tz = z; found = true;
        }
        var gg = _m.GroundAt(tx, tz, _m.Data.SpawnY + 0.7f, _dyn);
        k.ToX = tx; k.ToZ = tz; k.ToY = gg.Has ? gg.Y : _m.Data.SpawnY; k.ToPsi = MathF.Atan2(-tx, tz);
        k.State = KS.Carried; k.StateTicks = 0; k.Vx = k.Vz = k.Vy = 0; k.Om = 0;
    }

    private bool PlaceFree(float x, float z, float y, float margin)
    {
        for (int n = 0; n < _m.Solids.Length; n++)
        {
            var s = _m.Solids[n];
            if (_dyn.SolidGone[n] || y + 1f < s.Y0 || y > s.Y1) continue;
            var (px, pz, ph) = _m.SolidPose(s, _clock);
            if (PopGeom.Contains(s with { X = px, Z = pz, Heading = ph }, x, z, margin)) return false;
        }
        foreach (var e in _m.Elements)
        {
            if (e.Kind is "spinBlade" or "swingArm" && (x - e.X) * (x - e.X) + (z - e.Z) * (z - e.Z) < MathF.Pow(e.Rt.Length + 3f, 2)) return false;
            if (e.Kind is "press" or "trapdoor" or "launchPad" or "drum" or "icePlate" && PopGeom.Contains(e.Data, x, z, 2f)) return false;
        }
        return true;
    }

    private void FinishCarry(int i, Kart k)
    {
        k.State = KS.Alive; k.StateTicks = 0;
        k.X = k.ToX; k.Z = k.ToZ; k.Y = k.ToY; k.Psi = k.ToPsi;
        k.Vx = k.Vz = k.Vy = 0; k.Om = 0; k.Grounded = true; k.VyG = 0; k.AirTicks = 0; k.AirStartY = k.Y;
        k.GhostTicks = Math.Max(k.GhostTicks, 90); k.Invuln = Math.Max(k.Invuln, InvulnTicks);
        Emit("respawn", i);
        Haptic(i, Haptics.Tap, 0.5f);
    }

    private void PostKart(int i)
    {
        var k = _k[i];
        switch (k.State)
        {
            case KS.Falling:
                k.StateTicks++;
                if (k.StateTicks >= FallTicks) StartCarry(i, k);
                return;
            case KS.Carried:
                {
                    k.StateTicks++;
                    float t = Math.Clamp(k.StateTicks / (float)CarryTicks, 0f, 1f);
                    float e = t * t * (3f - 2f * t);
                    k.X = k.FromX + (k.ToX - k.FromX) * e; k.Z = k.FromZ + (k.ToZ - k.FromZ) * e;
                    k.Y = k.FromY + (k.ToY - k.FromY) * e + 3.5f * MathF.Sin(MathF.PI * t);
                    k.Psi += RallyTrackModel.Wrap(k.ToPsi - k.Psi) * 0.1f;
                    if (k.StateTicks >= CarryTicks) FinishCarry(i, k);
                    return;
                }
            case KS.Knocked:
                k.StateTicks++;
                if (k.StateTicks >= KnockedTicks) { if (Practice) ReviveInPractice(i, k); else BecomeGremlin(i, k); }
                return;
            case KS.GremDead:
                k.StateTicks++;
                if (k.StateTicks >= k.GremWait) RespawnGremlin(i, k);
                return;
        }
    }

    private void ReviveInPractice(int i, Kart k)
    {
        k.Balloons = Options.StartBalloons; k.State = KS.Alive; k.StateTicks = 0; k.Invuln = 120; k.GhostTicks = 60;
        var (x, z, h) = _m.Spawn(i, Math.Max(N, 8));
        k.X = x; k.Z = z; k.Psi = h; k.Vx = k.Vz = k.Vy = 0; k.Grounded = true; k.Y = _m.Data.SpawnY;
    }

    protected override void OnQuit(int i)
    {
        var k = _k[i];
        if (!Practice && k.State is KS.Alive or KS.Falling or KS.Carried) _aliveCount--;
        k.State = KS.Gone; k.Drifting = false; k.GhostTicks = int.MaxValue / 2; k.BoostTicks = 0; k.RamTicks = 0; k.Balloons = 0;
        k.Steer = 0; k.Accel = false; k.Brake = true;
        ClearItems(k);
    }

    // ---------------- ranking and end ----------------

    private bool Standing(Kart k) => k.State is KS.Alive or KS.Falling or KS.Carried && k.Balloons > 0;

    private long LiveKey(int i)
    {
        var k = _k[i];
        return Standing(k) ? ResultKey(true, k.Balloons, k.Popped, 0) : OutSeq[i];
    }

    private void Rank()
    {
        var keys = new long[N];
        for (int i = 0; i < N; i++) keys[i] = LiveKey(i);
        var ord = _order;
        for (int a = 1; a < N; a++)
        {
            int x = ord[a]; int b = a - 1;
            while (b >= 0 && (keys[x] > keys[ord[b]] || (keys[x] == keys[ord[b]] && x < ord[b]))) { ord[b + 1] = ord[b]; b--; }
            ord[b + 1] = x;
        }
        for (int p = 0; p < N; p++) _k[ord[p]].Place = p + 1;
    }

    protected override void CheckEnd()
    {
        if (Practice || IsFinished) return;
        bool lone = N == 1;
        if ((!lone && _aliveCount <= 1) || (lone && _aliveCount <= 0) || TickNo >= _limitTicks || TickNo >= _capTick) EndMatch();
    }

    private void EndMatch()
    {
        var keys = new long[N];
        for (int i = 0; i < N; i++) keys[i] = LiveKey(i);
        Finish(Ranking.FromKeys(P, keys));
    }

    /// <summary>The final sort key (higher is better): standing karts by balloons then pops, the others by the order they were knocked out (<paramref name="outSeq"/>).</summary>
    public static long ResultKey(bool standing, int balloons, int popped, int outSeq) => standing ? 1_000_000_000_000L + balloons * 1_000_000L + popped : outSeq;

    // ---------------- snapshots ----------------

    private int StateCode(Kart k) => k.State switch
    {
        KS.Gone => 6, KS.Falling => 3, KS.Carried => 4, KS.Knocked => 5, KS.Gremlin => k.Wound > 0 ? 9 : 7, KS.GremDead => 8,
        _ => !k.Grounded ? 2 : k.Drifting ? 1 : 0,
    };

    public override object Snapshot()
    {
        var ks = new PopKart[N];
        for (int i = 0; i < N; i++)
        {
            var k = _k[i];
            ks[i] = new PopKart(P[i].PlayerId, R2(k.X), R2(k.Y), R2(k.Z), R3(k.Psi), R2(MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz)), StateCode(k), k.Balloons, k.CarIndex,
                k.Invuln > 0 ? 1 : 0, k.GhostTicks > 0 ? 1 : 0, k.BoostTicks > 0 || k.DashTicks > 0 ? 1 : 0, k.RamTicks > 0 ? 1 : 0, k.Shield > 0 ? 1 : 0, k.Mirror > 0 ? 1 : 0, k.Holly > 0 ? 1 : 0,
                OrbitCount(k), k.Item[0], k.Item[1], k.Drifting ? k.DriftTier * k.DriftDir : 0, k.Place);
        }
        float zt = NextCloseSeconds(out float zn);
        var bx = new byte[_m.Boxes.Length];
        for (int b = 0; b < bx.Length; b++) bx[b] = _boxReady[b] <= TickNo ? (byte)1 : (byte)0;
        var br = new List<int>(); for (int e = 0; e < _dyn.PlateBroken.Length; e++) if (_dyn.PlateBroken[e]) br.Add(e);
        var sg = new List<int>(); for (int s = 0; s < _dyn.SolidGone.Length; s++) if (_dyn.SolidGone[s]) sg.Add(s);
        var gs = new List<int>(); for (int s = 0; s < _dyn.GateShut.Length; s++) if (_dyn.GateShut[s]) gs.Add(s);
        return new PopFrame(TickNo, R2(TickNo * Dt), _m.Data.Id, R2(MathF.Max(0, (_limitTicks - TickNo) * Dt)), R2(ClosedRadiusAt(TickNo)), zn, zt, R2(_shakeTicks * Dt), _aliveCount, R2(_clock), ks, bx,
            ProjSnapshot(), br.ToArray(), sg.ToArray(), gs.ToArray(), RecentEvents(), _santa.Wire(TickNo));
    }

    public override PhoneFeedback PhoneFeedback(int playerId)
    {
        if (!Index.TryGetValue(playerId, out int i)) return new PhoneFeedback("spectate");
        var k = _k[i];
        if (k.State == KS.Gone) return new PhoneFeedback("out");
        bool won = IsFinished && Results.Any(r => r.PlayerId == playerId && r.Place == 1);
        string state = won ? "won" : k.State switch
        {
            KS.Falling => "fell", KS.Carried => "respawn", KS.Knocked => "knocked", KS.Gremlin => "gremlin", KS.GremDead => "gremdead",
            _ => !k.Grounded ? "air" : k.Drifting ? "drift" : "drive",
        };
        string hint = k.State == KS.Gremlin ? "mg.pop.gremlin" : k.State is KS.Knocked or KS.GremDead ? "mg.pop.knocked" : k.State is KS.Falling or KS.Carried ? "mg.common.respawning"
            : k.Balloons == 1 ? "mg.pop.lastBalloon" : "mg.pop.hint";
        var fb = Feedback(i, state, R2(Math.Clamp(TickNo / (float)_limitTicks, 0f, 1f)), k.Balloons, hint);
        float sp = MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz);
        return fb with { Level = Math.Clamp(sp / k.Car.Top, 0f, 1.6f), Detail = [k.Place, k.Balloons, _aliveCount, k.Drifting ? k.DriftTier * k.DriftDir : 0, k.BoostTicks > 0 ? 1 : 0, k.Invuln > 0 ? 1 : 0, k.Item[0], k.Item[1]] };
    }
}

/// <summary>Cause codes of a pop (the value of the <c>pop</c>, <c>elim</c> and <c>fall</c> events; docs/POP.md).</summary>
public static class PopCause
{
    public const int Snowball = 1, Robin = 2, Bomb = 3, Firecracker = 4, Holly = 5, Fruitcake = 6, Hazard = 7, Zone = 8, Fall = 9, Gremlin = 10, Ram = 11, Stomp = 12, Cannon = 13;
}
