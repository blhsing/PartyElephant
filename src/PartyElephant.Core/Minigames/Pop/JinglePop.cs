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
    /// <summary>Kart paint (KartPaints, an index into the 36 player colours) per player id; default: the player's slot. Only drawn: the TV and the phones paint the kart body with it.</summary>
    public IReadOnlyDictionary<int, int>? Paints { get; init; }
    /// <summary>Karts pass through each other and cannot be hit this long at the start (plan: 4 s).</summary>
    public float StartGraceSeconds { get; init; } = 4f;
    /// <summary>Hard cap on a match in seconds (safety).</summary>
    public float CapSeconds { get; init; } = 900f;
    public int StartBalloons { get; init; } = 3;
    /// <summary>Santa's flyover in a match (never in practice).</summary>
    public bool Santa { get; init; } = true;
    /// <summary>Tests and tools: start Santa's passes at these seconds (in practice too) instead of the seeded schedule.</summary>
    public IReadOnlyList<float>? SantaAt { get; init; }
    /// <summary>Victory cruise: once the match is decided the standing karts circle on autopilot this long before the results (0 = it ends at once).</summary>
    public float CelebrateSeconds { get; init; } = JinglePop.DefaultCelebrateSeconds;
    /// <summary>Tests and tools: the item play-test (JinglePop.ItemTest.cs): one kart after another uses every item and talent.</summary>
    public bool ItemTest { get; init; }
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
    int[] Br, int[] Sg, int[] Gs, FrameEvent[] Ev, SantaWire? Sa = null, int W = -1, float Cel = -1f);

/// <param name="S">0 driving, 1 drifting, 2 airborne, 3 falling, 4 carried back, 5 knocked out (waiting to come back), 6 gone, 7 gremlin, 8 gremlin out (waiting), 9 gremlin wound.</param>
/// <param name="B">Balloons. Iv: 1 while invulnerable (blinking). Gh: 1 ghost. Bo: 1 boosting. Rm: 1 ramming (a hit steals). Sh/Mi/Ho: shield, mirror star, holly wreath active. Or: orbiting snowballs.
/// It0, It1: item ids (-1 none; see docs/POP.md), Dt: drift tier signed. Pl: place now. Car: car index. Pt / Rl: body pitch (nose up) and roll (right side down), radians, null = 0; Tb: 1 while rolling over (KartBody).
/// Fx: more status bits (null = none): 1 mistletoe magnet, 2 spare balloon inflating, 4 love-struck (group hug), 8 sooty (soot cloud), 16 towing (tow hook). Pa: kart paint (KartPaints index 0..35: the slot colour by default, or the colour picked before practice). 4096 in Fx: held by a rival's Tow Hook. Tw: while towing, the player id of the hooked rival (null otherwise). Tal: talent index, Tc: talent recharge seconds left (as PopOwn).</param>
public readonly record struct PopKart(int Id, float X, float Y, float Z, float H, float Sp, int S, int B, int Car, int Iv, int Gh, int Bo, int Rm, int Sh, int Mi, int Ho, int Or,
    int It0, int It1, int Dt, int Pl, float? Pt = null, float? Rl = null, int? Tb = null, int? Fx = null, int Pa = 0, int? Tw = null, int Tal = 0, float Tc = 0f);
/// <param name="Ty">Kind: 1 snowball, 2 robin, 3 bomb, 4 slick, 5 fruitcake, 6 firecrackers, 7 cannon ball, 8 frost, 9 rink. O: owner id. A: age 0..1 of its life. X2, Z2: the far end of a firecracker string.</param>
/// <param name="Bx">Its loose body (JinglePop.Loose.cs, null when it has none): a slick's bottle as Bx, By, Bz (the collider centre), Ba (the art's yaw,
/// Godot) and Br (its roll about its length); an unarmed bomb or jack-in-the-box as Ba (its X, Z are where the body lies).</param>
public readonly record struct PopProj(int Ty, int O, float X, float Y, float Z, float A, float X2, float Z2,
    float? Bx = null, float? By = null, float? Bz = null, float? Ba = null, float? Br = null);

/// <summary>Phone view: own kart in full, the 12 nearest at the call rate, everyone else at 1/12 of it.</summary>
/// <remarks>All trailing fields are additive. <c>Sd</c> match seed and <c>Pc</c> player count (full messages only: the phone bakes the arena for that count and predicts gift boxes from the seed).
/// The world state the TV frame carries, in compact form, in every message (null = none): <c>Bd</c> item boxes that are down, as 30-bit words (box n is bit n % 30 of word n / 30, in arena order
/// for the player count), <c>Br</c> broken ice plates (indices into the baked elements), <c>Sg</c> smashed solids, <c>Gs</c> shut gates. The element clock is the message tick / 60.
/// <c>Sa</c> Santa's flyover (SantaSky.PhoneWire: absent = unchanged).</remarks>
public sealed record PopView(PopOwn Me, PopNear[] Near, PopFar[]? Far, PopProj[] Pj, string? Arena, float? Tl, int? Sd = null, int? Pc = null, int[]? Bd = null, int[]? Br = null, int[]? Sg = null, int[]? Gs = null,
    SantaWire? Sa = null, int? W = null, float? Cel = null);
/// <param name="It">[item0, charges0, roulette0 seconds left, item1, charges1, roulette1].</param>
/// <param name="Zr">Closed-zone radius now. Zt: seconds to the next closing (-1 none). Zw: seconds until your next zone pop (-1 not in a closed zone). Sk: Shake seconds left.
/// Tg: player id of the ringed target (-1 none). Tal: talent index, Tc: talent cooldown seconds left (0 = ready). Sh/Mi/Ho: seconds left. Lv love-struck seconds, So soot seconds.
/// Wn: warning bits 1 incoming robin, 2 gremlin within 14 m, 4 a rival ramming at you, 8 you are in a closing zone. Inf: spare balloon inflate progress 0..1. St: strip code 0 none 1 boost 2 slow.
/// Gc: gift boxes this kart has opened (the phone predicts the next surprise from it and the match seed).
/// Pt, Rl: body pitch and roll (rad), Pv, Rv: their rates, Yk: contact yaw rate, Tb: 1 while rolling over (the phone leaves a rolling kart to the server); null = 0.
/// Fx: status bits as PopNear.Fx (magnet, inflating, love, soot, tow, mirror, boost, ram, orbit count x 256), null = none.</param>
public readonly record struct PopOwn(float X, float Y, float Z, float H, float Vx, float Vy, float Vz, float Om, int Gr, int Dr, float Bo, int Sf, int S, int B, float Iv, int Gh,
    float[] It, float Zr, float Zt, float Zw, float Sk, int Tg, int Tal, float Tc, float Sh, float Mi, float Ho, float Lv, float So, int Wn, float Inf, int Pl, int Al, float Left, int Or, int St, int Gc = 0,
    float? Pt = null, float? Rl = null, float? Pv = null, float? Rv = null, float? Yk = null, int? Tb = null, int? Fx = null, int? Ap = null);
/// <summary>A rival near the phone's kart. Fx: status bits (null = none) as PopKart.Fx plus 32 mirror star, 64 boosting, 128 ramming, and the orbiting snowballs times 256.</summary>
public readonly record struct PopNear(int Id, float X, float Y, float Z, float H, float Sp, int S, int B, int Car, int Gh, int Iv, int Sh, int Ho, float? Pt = null, float? Rl = null, int? Fx = null);
public readonly record struct PopFar(int Id, float X, float Z, int B, int S);

public partial class JinglePop : SimBase, IKartGround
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
    public const int ZoneDamageTicks = 180, TalentCooldownTicks = KartTalents.CooldownTicks, MaxBalloons = 4;
    /// <summary>Seconds of the victory cruise between the decided match and the results (PopOptions.CelebrateSeconds).</summary>
    public const float DefaultCelebrateSeconds = 7f;
    public const float BumpRestitution = KartContact.Restitution;
    public const float GremlinTop = 27f, GremlinAcc = 17f, GremlinYaw = 3.3f;
    /// <summary>Tow Hook: pull on the hooked rival toward the tower (m/s2).</summary>
    public const float TowReel = 45f, TowReelMax = 16f;

    public PopOptions Options { get; set; } = new();

    private enum KS { Alive, Falling, Carried, Knocked, Gremlin, GremDead, Gone }

    private sealed class Kart
    {
        public float X, Y, Z, Vx, Vz, Vy, Psi, Om;
        public RallyCar Car = RallyCars.Dasher; public int CarIndex, Paint;
        public bool Grounded = true; public float VyG; public int AirTicks; public float AirStartY;
        public KS State; public int StateTicks;
        public float Steer; public bool Accel, Brake, Back;
        public bool Drifting; public int DriftDir; public float DriftCharge; public int DriftTier;
        public int BoostTicks; public float BoostStr; public int RamTicks;
        public int SpinTicks; public float SpinRate; public int NoSteerTicks, StickyTicks, GhostTicks, Invuln, TurnTicks;
        public SpeedStrips.Effect Strip; public int HazardCd, PadCd, GiftCount, TrainCd;
        public int Balloons, Popped, HopTicks, ZoneTicks, PlateIn = -1, PlateCd, GateCd;
        public int[] Item = [-1, -1], Charges = [0, 0], Roulette = [0, 0];
        public int Shield, Mirror, Holly, Magnet, Inflate, InflateProg, Love, Soot;
        public int Talent, TalentCd, TalentTicks, TalentTarget = -1, TowTicks;
        public int TalentQueue;     // a press kept while the kart was off the floor for a moment (falling, carried back): fires on its return
        /// <summary>Group Hug: the caster of the hug this kart is caught in (-1 none), its wobble ticks and the knock cooldown.</summary>
        public int HugBy = -1, Wobble, HugKnockCd;
        /// <summary>Tow Hook: the kart reeling this one in (-1 none).</summary>
        public int TowedBy = -1;
        public int Wound, DashTicks, DashCd, GremTarget = -1, GremWait;
        /// <summary>Ticks a gremlin has been stalled against something (JinglePop.GremlinStall).</summary>
        public int StallTicks;
        /// <summary>The side (1 right, -1 left) a wall is turning the nose to, and the substeps left it is kept (JinglePop.LeadAround).</summary>
        public int LeadSide, LeadTicks;
        public float FromX, FromY, FromZ, ToX, ToY, ToZ, ToPsi;
        public int Place;
        public RallySurface Surface;
        // bots
        // victory cruise (autopilot once the match is decided): the circle it drives round
        public bool CelSet; public float CelX, CelZ, CelR; public int CelDir, CelSlow, CelPicks; public float CelAvoid = float.NaN;
        // a circle beyond a wall: the local grid's distance field (origin CelGx, CelGz) to the point where it joins the circle (CelEx, CelEz; CelGoal its
        // cell, -1 when the circle is in plain sight) and the heading it drives meanwhile
        public int[]? CelDist; public int CelGoal = -1; public float CelEx, CelEz, CelGx, CelGz, CelAim;
        public int BotMode, BotStuck, BotGoalTick = -9999, BotNode = -1, BotLapse, BotUseCd, BotTarget = -1, BotPhase, BotSlow;
        public float BotNoise; public int[]? BotDist; public int BotDistGoal = -1; public int BotDistTick = -9999;
        public string BotGoal = ""; public int BotBox = -1;
        public PopBotTraits Pers;
        public bool IsGremlin => State is KS.Gremlin or KS.GremDead;
        public float Radius => State == KS.Gremlin ? GremlinRadius : KartRadius;
        /// <summary>Body pose and the contact body (KartBody); gremlins keep a flat pose.</summary>
        public readonly KartBody B = new();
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
    private readonly SpatialHash _hash = new(KartContact.BroadCell);
    private readonly List<(int A, int B)> _cand = new();
    private readonly List<KartContact.Contact> _contacts = new();
    private KartContact.Body[] _cb = [];
    private float[] _cbW = [], _cbVx = [], _cbVz = [];
    private readonly List<int> _trainLead = new();
    private int _trainCars, _armCount;
    /// <summary>The element index of each arm body (in the order of <see cref="ArmBodies"/>).</summary>
    private int[] _armElem = Array.Empty<int>();
    private int[] _sceneBody = [], _sceneItem = [];
    private readonly List<(int A, int B)> _scenePairs = new();
    private readonly List<(int A, int B)> _wallPairs = new();
    private readonly List<(int A, int B)> _pairs = new();
    private int[] _plateCount = [];
    private int[] _gateUntil = [], _gateReadyAt = [];
    private int _aliveCount;
    private float[] _sx = [], _sz = [], _sh = [], _sbr = [];
    private int[] _sgate = [];
    private int _winner = -1, _celebEnd = -1;
    private List<Placement>? _pending;

    public PopArenaModel Model => _m;
    public float TimeLimit => _limitTicks / (float)Hz;

    protected override void OnStart()
    {
        var o = Options;
        _winner = -1; _celebEnd = -1; _pending = null;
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
            k.B.Shape = KartShapes.For(k.CarIndex);
            var (x, z, h) = SpawnSlot(s, ring);
            k.X = x; k.Z = z; k.Psi = h; k.Y = arena.SpawnY;
            var g = _m.GroundAt(x, z, k.Y + 0.6f, _dyn); if (g.Has) k.Y = g.Y;
            k.GhostTicks = Practice ? 120 : (int)(o.StartGraceSeconds * Hz);
            k.Talent = TalentIndex(i, o);
            k.Paint = o.Paints != null && o.Paints.TryGetValue(P[i].PlayerId, out int pa) && KartPaints.IsValid(pa) ? pa : ((P[i].Slot % KartPaints.Count) + KartPaints.Count) % KartPaints.Count;
            k.Pers = MakeTraits(i);
            _k[i] = k;
        }
        _order = Enumerable.Range(0, N).ToArray();
        _trainCars = 0;
        foreach (var e in _m.Elements) if (e.Code == PopEl.Train) _trainCars += (int)e.Data.V("cars", 6f);
        _armCount = 0;
        foreach (var e in _m.Elements) if (e.Code is PopEl.Blade or PopEl.Arm) _armCount += ArmCount(e.Rt);
        _armElem = new int[_armCount];
        _cb = new KartContact.Body[N + _trainCars + _armCount + _m.Scenery.Items.Length]; _cbW = new float[N]; _cbVx = new float[N]; _cbVz = new float[N];
        LooseInit();                 // the loose bodies' pool (and room for them in the solver)
        _sceneBody = new int[_m.Scenery.Items.Length]; _sceneItem = new int[_m.Scenery.Items.Length];
        _aliveCount = N;
        Rank();
        SantaInit();
        ItemTestInit();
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

    /// <summary>Test and tool read-out of a bot's last decision: what it was doing (hunt, box, flee, zone, roam, guard...) and the player id it was after (-1 = nobody).</summary>
    public (string Goal, int Target) BotDebug(int playerId)
    {
        var k = _k[Index[playerId]];
        return (k.BotGoal, k.BotGoal == "hunt" && k.BotTarget >= 0 ? P[k.BotTarget].PlayerId : -1);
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
        k.Drifting = false; k.B.Reset();
    }
    public void DebugGhost(int playerId, int ticks) => _k[Index[playerId]].GhostTicks = ticks;
    /// <summary>Dev/test only: the kart falls off the floor now (carried back after the fall, FallTicks + CarryTicks).</summary>
    public void DebugFall(int playerId) { int i = Index[playerId]; StartFall(i, _k[i], PopCause.Fall); }
    public void DebugInvuln(int playerId, int ticks) => _k[Index[playerId]].Invuln = ticks;
    public void DebugSetBalloons(int playerId, int n) => _k[Index[playerId]].Balloons = n;
    public void DebugRam(int playerId, int ticks) { var k = _k[Index[playerId]]; k.RamTicks = ticks; }
    public void DebugBoost(int playerId, float seconds, float strength) => Boost(_k[Index[playerId]], seconds, strength);
    public void DebugLaunch(int playerId, float vy) { var k = _k[Index[playerId]]; k.Grounded = false; k.Vy = vy; k.AirTicks = 0; k.AirStartY = k.Y; k.B.TakeOff(); }
    /// <summary>Body pose of a kart (pitch nose-up, roll right side down, radians) and whether it is rolling over (KartBody).</summary>
    public (float Pitch, float Roll, bool Tumbling) DebugBody(int playerId) { var b = _k[Index[playerId]].B; return (b.Pitch, b.Roll, b.Tumbling); }
    /// <summary>Velocity and yaw rate (steering plus contact yaw) of a kart.</summary>
    public (float Vx, float Vz, float W) DebugMotion(int playerId) { var k = _k[Index[playerId]]; return (k.Vx, k.Vz, k.B.Tumbling ? -k.B.Wy : k.Om + k.B.Yk); }
    public void DebugGrant(int playerId, int slot, string item, int charges = 1) { var k = _k[Index[playerId]]; k.Item[slot] = ItemIndex(item); k.Charges[slot] = charges; k.Roulette[slot] = 0; }
    public void DebugRoulette(int playerId, int slot, int ticks) => _k[Index[playerId]].Roulette[slot] = ticks;
    public bool DebugGremlinDashing(int playerId) => _k[Index[playerId]].DashTicks > 0;
    public void DebugTalentCooldown(int playerId, int ticks) => _k[Index[playerId]].TalentCd = ticks;
    public void DebugSetTalent(int playerId, string talent) => _k[Index[playerId]].Talent = Math.Max(0, Array.IndexOf(PopTalents.Ids, talent));
    /// <summary>Test only: the player id a Group Hug steers this kart toward (-1 none: free, or a lone rival that wobbles).</summary>
    public int DebugHugPartner(int playerId) { int i = Index[playerId]; if (_k[i].Love <= 0) return -1; int j = HugPartner(i); return j >= 0 ? P[j].PlayerId : -1; }
    /// <summary>Test only: the Group Hug on this kart (the caster's player id, -1 none) and whether a Tow Hook holds it.</summary>
    public (int HugBy, bool Towed) DebugTalentState(int playerId) { var k = _k[Index[playerId]]; return (k.Love > 0 && k.HugBy >= 0 ? P[k.HugBy].PlayerId : -1, k.TowedBy >= 0); }
    public bool DebugHit(int victim, int attacker, int cause, bool reflectable = true) => Hit(Index[victim], attacker < 0 ? -1 : Index[attacker], cause, reflectable);
    public void DebugSteal(int attacker, int victim, int how) => Steal(Index[attacker], Index[victim], how);
    public void DebugMakeGremlin(int playerId, float x, float z)
    {
        int i = Index[playerId]; var k = _k[i];
        if (k.State is KS.Alive) { k.Balloons = 0; Knockout(i, -1, PopCause.Zone); }
        BecomeGremlin(i, k); k.X = x; k.Z = z; k.Y = _m.Data.SpawnY; k.StateTicks = 0;
    }
    /// <summary>Test only: a gremlin (or a kart made one now) comes back at the rim as after its wait (RespawnGremlin).</summary>
    public void DebugRespawnGremlin(int playerId)
    {
        int i = Index[playerId]; var k = _k[i];
        if (k.State is KS.Alive) { k.Balloons = 0; Knockout(i, -1, PopCause.Zone); }
        RespawnGremlin(i, k);
    }
    /// <summary>Test only: how deep (m) the kart or gremlin is inside the deepest solid collider (the safety net's measure, <see cref="FreeEmbedded"/>).</summary>
    public float DebugSolidDepth(int playerId) { var k = _k[Index[playerId]]; return SolidDepth(k, RestBody(k, k.X, k.Z), out _, out _); }
    /// <summary>Test only: the safety net (<see cref="FreeEmbedded"/>) alone, outside a tick.</summary>
    public void DebugFreeEmbedded() => FreeEmbedded();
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
        ItemTestTick();
        UpdateWorldPre();
        const int sub = 2;
        float dt = Dt / sub;
        for (int s = 0; s < sub; s++)
        {
            for (int i = 0; i < N; i++) StepKart(i, dt);
            LooseStep(dt);
            Collide();
        }
        FreeEmbedded();
        for (int i = 0; i < N; i++) PostKart(i);
        UpdateItems();
        LooseTick();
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
        if (k.TrainCd > 0) k.TrainCd--;
        if (k.PadCd > 0) k.PadCd--;
        if (k.PlateCd > 0) k.PlateCd--;
        if (k.GateCd > 0) k.GateCd--;
        if (k.BoostTicks > 0) { k.BoostTicks--; if (k.BoostTicks == 0) k.BoostStr = 0; }
        if (k.RamTicks > 0) k.RamTicks--;
        if (k.HopTicks > 0) k.HopTicks--;
        if (k.TalentCd > 0) k.TalentCd--;
        if (k.TalentTicks > 0) k.TalentTicks--;
        if (k.Love > 0 && --k.Love == 0) k.HugBy = -1;
        if (k.Wobble > 0) k.Wobble--;
        if (k.HugKnockCd > 0) k.HugKnockCd--;
        if (k.Soot > 0) k.Soot--;
        if (k.Shield > 0) k.Shield--;
        if (k.Mirror > 0) k.Mirror--;
        if (k.Holly > 0) k.Holly--;
        if (k.Magnet > 0) k.Magnet--;
        for (int s = 0; s < 2; s++) if (k.Roulette[s] > 0) k.Roulette[s]--;
        k.Strip.Tick();
        // the talent pressed while the kart is off the floor for a moment (falling, carried back): kept, used once it is back
        if (k.TalentQueue > 0) k.TalentQueue--;
        if (k.State is KS.Falling or KS.Carried && k.TalentCd == 0 && _celebEnd < 0 && Pressed(i, inp, Buttons.D)) k.TalentQueue = TalentQueueTicks;

        switch (k.State)
        {
            case KS.Gone: k.Steer = 0; k.Accel = false; k.Brake = true; return;
            case KS.Gremlin when _celebEnd >= 0:
                k.Steer = 0; k.Accel = false; k.Brake = false; k.DashTicks = 0;       // the match is decided: the gremlins wind down
                return;
            case KS.Alive when _celebEnd >= 0:
                Cruise(i, k);
                return;
            case KS.Gremlin:
                k.Accel = true; k.Brake = false;
                if (k.Wound > 0) { k.Wound--; k.Steer = 0; }
                if (k.DashCd > 0) k.DashCd--;
                if (k.DashTicks > 0) k.DashTicks--;
                if (k.Wound == 0 && k.DashCd == 0 && (Pressed(i, inp, Buttons.A) || Pressed(i, inp, Buttons.B) || Pressed(i, inp, Buttons.C) || Pressed(i, inp, Buttons.E)))
                { k.DashTicks = 30; k.DashCd = 3 * Hz; Haptic(i, Haptics.Dash, 0.5f); }
                return;
            case KS.Alive: break;
            default: return;
        }
        if (Pressed(i, inp, Buttons.C)) OnItemPressed(i);
        if (Pressed(i, inp, Buttons.E)) OnItemPressed(i, 1);
        if (Pressed(i, inp, Buttons.D) || k.TalentQueue > 0) OnTalentPressed(i);
        if (k.SpinTicks > 0 || k.B.Tumbling) { k.Steer = 0; k.Accel = false; k.Brake = false; }
        else if (k.NoSteerTicks > 0) k.Steer = 0;
        if (k.Love > 0 && k.SpinTicks == 0)
        {
            // group hug: toward the nearest other kart caught in the same hug (never the caster); alone, or just knocked, it wobbles
            int pj = k.Wobble > 0 ? -1 : HugPartner(i);
            if (pj >= 0) k.Steer = KartTalents.HugSteer(k.Steer, k.Psi, _k[pj].X - k.X, _k[pj].Z - k.Z);
            else k.Steer = Math.Clamp(k.Steer * 0.4f + KartTalents.Wobble(TickNo, i), -1f, 1f);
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

    // ---------------- victory cruise ----------------

    /// <summary>Speed (m/s) of the victory cruise: a relaxed circle the TV camera can film from in front at driver height.</summary>
    public const float CruiseSpeed = 7.5f;

    /// <summary>Autopilot of a standing kart once the match is decided: it eases off and drives a wide, gentle circle in open ground (no walls,
    /// holes, hazards, props or closed zone on it; picked once, deterministically, from where the kart is). No items, no drifting, no braking jolts.</summary>
    private void Cruise(int i, Kart k)
    {
        if (!k.CelSet) PickCruiseCircle(i, k);
        k.Back = false;
        if (k.Drifting) EndDrift(i, false);
        float v = MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz);
        float vf = k.Vx * MathF.Sin(k.Psi) - k.Vz * MathF.Cos(k.Psi);
        if (k.TurnTicks > 0)
        {
            // nose against something: the quick turn spins it on the spot until it faces open ground (a full turn at most), then a fresh circle
            k.TurnTicks--; k.Steer = 0; k.Accel = false; k.Brake = false;
            if (!float.IsNaN(k.CelAvoid) && MathF.Abs(RallyTrackModel.Wrap(k.Psi - k.CelAvoid)) < 0.25f) k.TurnTicks = 0;
            if (k.TurnTicks == 0) { k.CelSet = false; k.CelSlow = 0; }
            return;
        }
        bool grounded = k.SpinTicks == 0 && k.Grounded && !k.B.Tumbling;
        k.CelSlow = v < 1.5f && grounded ? k.CelSlow + 1 : 0;
        // stalled: slow for long, or its nose against something (not merely a wall beside it as it pulls away from a turn)
        if (grounded && v < 1.2f && (k.CelSlow > 40 || (k.CelSlow > 6 && NoseBlocked(k))))
        {
            // the clearest way out (weighted toward where it wants to go), then turn to face it
            float want0 = k.CelGoal >= 0 ? k.CelAim : MathF.Atan2(k.CelX - k.X, -(k.CelZ - k.Z)), bestScore = float.MinValue; k.CelAvoid = float.NaN;
            for (int a = 0; a < 24; a++)
            {
                float h = k.Psi + (a + 1) * MathF.Tau / 25f;
                float score = CruiseRay(k.X, k.Z, k.Y, h, 10) - 0.8f * MathF.Abs(RallyTrackModel.Wrap(h - want0));
                if (score > bestScore) { bestScore = score; k.CelAvoid = h; }
            }
            k.CelSlow = 0; k.TurnTicks = 48; k.Steer = 0; k.Accel = false; k.Brake = false;
            return;
        }
        float desired;
        if (k.CelGoal >= 0 && (TickNo + i) % 6 == 0) CruiseNavAim(k);
        if (k.CelGoal >= 0) desired = k.CelAim;                       // the circle is beyond a wall: along the nav grid to where it joins it
        else
        {
            float dx = k.X - k.CelX, dz = k.Z - k.CelZ;
            float th = MathF.Atan2(dx, -dz) + k.CelDir * 0.75f;       // pure pursuit: a point a little further round the circle
            float tx = k.CelX + MathF.Sin(th) * k.CelR, tz = k.CelZ - MathF.Cos(th) * k.CelR;
            desired = MathF.Atan2(tx - k.X, -(tz - k.Z));
        }
        if (k.CelGoal >= 0) k.CelAvoid = float.NaN;
        else if ((TickNo + i) % 10 == 0)
        {
            // a prop, a carousel horse or a bank in the way: the clearest heading near the wanted one until the way is open
            k.CelAvoid = float.NaN;
            if (CruiseRay(k.X, k.Z, k.Y, desired, 6) < 6)
            {
                float bestScore = float.MinValue;
                for (int a = 0; a < 24; a++)
                {
                    float h = desired + a * MathF.Tau / 24f;
                    float score = CruiseRay(k.X, k.Z, k.Y, h, 10) - 2.2f * MathF.Abs(RallyTrackModel.Wrap(h - desired));
                    if (score > bestScore) { bestScore = score; k.CelAvoid = h; }
                }
            }
        }
        if (!float.IsNaN(k.CelAvoid)) desired = k.CelAvoid;
        float err = RallyTrackModel.Wrap(desired - k.Psi);
        k.Steer = k.SpinTicks > 0 || k.B.Tumbling ? 0f : Math.Clamp(err * 1.6f, -1f, 1f);
        // slower on a tight circle and while it swings round to it (the turn radius grows with the square of the speed; ice grips little)
        float want = MathF.Min(CruiseSpeed, 2.2f + k.CelR * 0.6f) * (MathF.Abs(err) > 0.6f ? 0.75f : 1f);
        k.Accel = v < want && k.SpinTicks == 0;
        k.Brake = vf > want + 3f;                                     // only to slow down, never into reverse
        if (k.Brake) k.Accel = false;
    }

    /// <summary>Chooses the cruise circle: the clear circle nearest to the kart (one through the kart first, turning the way it already turns), a relaxed
    /// test when nothing is clear, then a ring round the middle of the arena. After a stall the next pick skips the circle that failed.
    /// A circle the kart cannot drive to in a straight line (a wall of a maze pocket between them) counts only if the local grid
    /// (<see cref="CruiseGrid"/>) finds a way there round the solids, at the length of that way; the kart then follows it (<see cref="CruiseNavAim"/>).</summary>
    private void PickCruiseCircle(int i, Kart k)
    {
        k.CelSet = true; k.CelSlow = 0; k.CelAvoid = float.NaN; k.CelGoal = -1;
        float px = k.X, pz = k.Z, py = k.Y;
        int first = k.Om >= 0 ? 1 : -1;                               // keep turning the way it already turns
        float oldX = k.CelX, oldZ = k.CelZ; bool retry = k.CelPicks++ > 0;
        bool grid = false;
        for (int pass = 0; pass < 2; pass++)
        {
            float clear = pass == 0 ? 1.8f : 1.1f, dy = pass == 0 ? 0.6f : 1.1f;
            float best = float.MaxValue; float bx = 0, bz = 0, br = 0; int bd = first, bgoal = -1;
            foreach (float r in (ReadOnlySpan<float>)[9f, 7f, 5.5f, 4.5f])
                for (int ring = 0; ring < 12 && ring * 2f < best; ring++)
                {
                    float dist = r + ring * 2f;                       // ring 0: circles through the kart; further out, a short drive to reach it
                    for (int a = 0; a < 24; a++)
                    {
                        float an = k.Psi + MathF.PI / 2f * first + a * MathF.Tau / 24f;
                        float cx = px + MathF.Sin(an) * dist, cz = pz - MathF.Cos(an) * dist;
                        if (retry && (cx - oldX) * (cx - oldX) + (cz - oldZ) * (cz - oldZ) < 4f) continue;
                        float cost = (dist - r) + (a == 0 ? 0f : 0.6f) + (9f - r) * 0.3f;
                        if (cost >= best || !CircleClear(cx, cz, r, py, clear, dy)) continue;
                        // the way there: where the circle is nearest the kart, straight or round the solids
                        int goal = -1;
                        float ex = cx - MathF.Sin(an) * r, ez = cz + MathF.Cos(an) * r;
                        if (ring > 0 && !SegmentClear(px, pz, py, ex, ez))
                        {
                            if (!grid) { CruiseGrid(k); grid = true; }
                            goal = GridCell(k, ex, ez);
                            if (goal < 0 || _celFrom[goal] == int.MaxValue) continue;
                            cost += _celFrom[goal] * CelCell - (dist - r) + 2f;   // the length of the way round, and a little more
                            if (cost >= best) continue;
                        }
                        // which way round: the side the kart is already heading
                        float hx = MathF.Sin(k.Psi), hz = -MathF.Cos(k.Psi);
                        float cross = (px - cx) * hz - (pz - cz) * hx;
                        best = cost; bx = cx; bz = cz; br = r; bd = cross >= 0 ? 1 : -1; bgoal = goal;
                        if (goal >= 0) { k.CelEx = ex; k.CelEz = ez; }
                    }
                    if (best < float.MaxValue && ring == 0) break;
                }
            if (best < float.MaxValue)
            {
                k.CelX = bx; k.CelZ = bz; k.CelR = br; k.CelDir = bd;
                if (bgoal >= 0) StartCruiseNav(k, bgoal);
                return;
            }
        }
        // nothing clear near the kart: a ring round the middle of the arena, the clearest radius
        float lim = _m.Radius - 3f;                                    // the closing zone does not count: nothing pops during the celebration
        for (float r = MathF.Min(lim - 1f, MathF.Max(8f, MathF.Sqrt(px * px + pz * pz))); r >= 4f; r -= 1.5f)
            if (CircleClear(0, 0, r, py, 1.1f, 1.1f)) { k.CelX = 0; k.CelZ = 0; k.CelR = r; k.CelDir = first; return; }
        k.CelX = px; k.CelZ = pz; k.CelR = 0.01f; k.CelDir = first;   // nowhere to go: it eases to a stop where it is
    }

    // ---- the victory cruise's local grid: a way round the solids to a circle beyond a wall ----

    /// <summary>Cell size (m) and half extent (cells) of the cruise's local grid, centred on the kart when it picks a circle.</summary>
    public const float CelCell = 1f;
    public const int CelHalf = 24, CelSide = 2 * CelHalf + 1;
    /// <summary>Clearance (m) of a cell's centre from solids, props and raised ground for the kart to drive through it (a little over half its width: a 3 m gap between two walls stays open on the 1 m grid).</summary>
    public const float CelClear = 0.9f;
    private bool[] _celFree = [];
    private float[] _celY = [];
    private int[] _celFrom = [], _celQueue = [];

    /// <summary>The cell of the kart's grid at a point (-1 outside it).</summary>
    private static int GridCell(Kart k, float x, float z)
    {
        int cx = (int)MathF.Round((x - k.CelGx) / CelCell), cz = (int)MathF.Round((z - k.CelGz) / CelCell);
        return cx < 0 || cz < 0 || cx >= CelSide || cz >= CelSide ? -1 : cz * CelSide + cx;
    }

    /// <summary>Lays the local grid round the kart (each cell free when it has ground near the kart's height and is clear of what stops a kart,
    /// <see cref="PlaceFree"/>) and the drive distance in cells from the kart to every cell (<see cref="_celFrom"/>; int.MaxValue unreachable).</summary>
    private void CruiseGrid(Kart k)
    {
        const int n = CelSide * CelSide;
        if (_celFree.Length < n) { _celFree = new bool[n]; _celY = new float[n]; _celFrom = new int[n]; _celQueue = new int[n]; }
        k.CelGx = MathF.Round(k.X) - CelHalf * CelCell; k.CelGz = MathF.Round(k.Z) - CelHalf * CelCell;
        float lim = _m.Radius - 2f;
        for (int c = 0; c < n; c++)
        {
            float x = k.CelGx + c % CelSide * CelCell, z = k.CelGz + c / CelSide * CelCell;
            var g = _m.GroundAt(x, z, k.Y + 1.5f, _dyn);
            _celFree[c] = x * x + z * z < lim * lim && g.Has && MathF.Abs(g.Y - k.Y) < 1.5f && PlaceFree(x, z, g.Y, CelClear);
            _celY[c] = g.Has ? g.Y : k.Y;
        }
        int start = GridCell(k, k.X, k.Z);
        _celFree[start] = true; _celY[start] = k.Y;                  // (the kart may stand closer than the clearance to a wall)
        GridDistances(start, _celFrom);
    }

    /// <summary>Breadth-first drive distances (cells) from <paramref name="from"/> over the free cells: eight neighbours, a diagonal only past two free
    /// sides, and no step taller than a kart drives up or down.</summary>
    private void GridDistances(int from, int[] dist)
    {
        Array.Fill(dist, int.MaxValue, 0, CelSide * CelSide);
        int head = 0, tail = 0;
        dist[from] = 0; _celQueue[tail++] = from;
        while (head < tail)
        {
            int c = _celQueue[head++], cx = c % CelSide, cz = c / CelSide;
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = cx + dx, nz = cz + dz;
                    if ((dx == 0 && dz == 0) || nx < 0 || nz < 0 || nx >= CelSide || nz >= CelSide) continue;
                    int q = nz * CelSide + nx;
                    if (dist[q] != int.MaxValue || !_celFree[q] || MathF.Abs(_celY[q] - _celY[c]) > PopArenaModel.StepUp) continue;
                    if (dx != 0 && dz != 0 && (!_celFree[cz * CelSide + nx] || !_celFree[nz * CelSide + cx])) continue;
                    dist[q] = dist[c] + 1; _celQueue[tail++] = q;
                }
        }
    }

    /// <summary>The kart drives round a wall to its circle: the distance field to the cell where it joins the circle, and a first aim.</summary>
    private void StartCruiseNav(Kart k, int goal)
    {
        k.CelDist ??= new int[CelSide * CelSide];
        GridDistances(goal, k.CelDist);
        k.CelGoal = goal;
        CruiseNavAim(k);
    }

    /// <summary>The heading toward the circle beyond the wall: the furthest cell down the distance field (eight steps at most) the kart sees in a
    /// straight line; once the point where it joins the circle is in sight, back to pure pursuit (<see cref="Kart.CelGoal"/> -1).</summary>
    private void CruiseNavAim(Kart k)
    {
        if (SegmentClear(k.X, k.Z, k.Y, k.CelEx, k.CelEz)) { k.CelGoal = -1; return; }
        var dist = k.CelDist!;
        int c = GridCell(k, k.X, k.Z);
        float ax = k.CelEx, az = k.CelEz;
        if (c >= 0 && dist[c] == int.MaxValue)
        {
            // off the way (pushed, or it stands closer than the clearance to a wall): the nearest cell on it
            int bestC = -1, bd = int.MaxValue;
            for (int dz = -2; dz <= 2; dz++)
                for (int dx = -2; dx <= 2; dx++)
                {
                    int nx = c % CelSide + dx, nz = c / CelSide + dz;
                    if (nx < 0 || nz < 0 || nx >= CelSide || nz >= CelSide) continue;
                    int q = nz * CelSide + nx;
                    if (dist[q] < bd) { bd = dist[q]; bestC = q; }
                }
            c = bestC;
            if (c >= 0) { ax = k.CelGx + c % CelSide * CelCell; az = k.CelGz + c / CelSide * CelCell; }
        }
        if (c >= 0 && dist[c] != int.MaxValue)
        {
            for (int step = 0; step < 8 && dist[c] > 0; step++)
            {
                int cx = c % CelSide, cz = c / CelSide, next = -1, nd = dist[c];
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = cx + dx, nz = cz + dz;
                        if (nx < 0 || nz < 0 || nx >= CelSide || nz >= CelSide) continue;
                        int q = nz * CelSide + nx;
                        if (dist[q] < nd) { nd = dist[q]; next = q; }
                    }
                if (next < 0) break;
                float qx = k.CelGx + next % CelSide * CelCell, qz = k.CelGz + next / CelSide * CelCell;
                if (step > 0 && !SegmentClear(k.X, k.Z, k.Y, qx, qz)) break;
                c = next; ax = qx; az = qz;
            }
        }
        k.CelAim = MathF.Atan2(ax - k.X, -(az - k.Z));
    }

    /// <summary>True when a kart drives straight from (x0, z0) to (x1, z1): ground at about its height every half metre, clear of what stops a kart by
    /// <see cref="CelClear"/> (the same solids, props and raised ground as <see cref="PlaceFree"/>).</summary>
    private bool SegmentClear(float x0, float z0, float y, float x1, float z1)
    {
        float dx = x1 - x0, dz = z1 - z0;
        int n = Math.Max(1, (int)MathF.Ceiling(MathF.Sqrt(dx * dx + dz * dz) / 0.5f));
        for (int s = 1; s <= n; s++)
        {
            float x = x0 + dx * s / n, z = z0 + dz * s / n;
            var g = _m.GroundAt(x, z, y + 0.8f, _dyn);
            if (!g.Has || MathF.Abs(g.Y - y) > 0.7f || !PlaceFree(x, z, g.Y, CelClear)) return false;
            y = g.Y;
        }
        return true;
    }

    /// <summary>True when something stops the kart's nose: a solid, a prop or raised ground just ahead of its front corners or the middle of its front,
    /// or a step too tall to drive up (a wall merely beside the kart does not count).</summary>
    private bool NoseBlocked(Kart k)
    {
        float fx = MathF.Sin(k.Psi), fz = -MathF.Cos(k.Psi), rx = -fz, rz = fx;
        float ahead = k.B.Shape.HalfLength + 0.35f, side = k.B.Shape.HalfWidth * 0.8f;
        for (int s = -1; s <= 1; s++)
        {
            float x = k.X + fx * ahead + rx * side * s, z = k.Z + fz * ahead + rz * side * s;
            if (!PlaceFree(x, z, k.Y, 0.2f) || _m.Blocks(k.X, k.Z, k.Y, x, z, true, _dyn)) return true;
        }
        return false;
    }

    /// <summary>Metres (whole, up to <paramref name="max"/>) a kart can drive along heading <paramref name="h"/>: ground at about its height, free of props and solids.</summary>
    private int CruiseRay(float x, float z, float y, float h, int max)
    {
        float sx = MathF.Sin(h), sz = -MathF.Cos(h), lim = _m.Radius - 2f;
        for (int n = 1; n <= max; n++)
        {
            float px = x + sx * n, pz = z + sz * n;
            if (px * px + pz * pz > lim * lim) return n - 1;
            var g = _m.GroundAt(px, pz, y + 0.8f, _dyn);
            if (!g.Has || MathF.Abs(g.Y - y) > 0.7f || !PlaceFree(px, pz, g.Y, 1.1f)) return n - 1;
            y = g.Y;
        }
        return max;
    }

    /// <summary>True when a circle of radius <paramref name="r"/> (and a ring inside it) is drivable: inside the open zone and the rim, on ground at about
    /// the kart's height, and clear of solids, hazards, plates, trapdoors and props.</summary>
    private bool CircleClear(float cx, float cz, float r, float y, float clear = 1.8f, float dy = 0.6f)
    {
        float lim = _m.Radius - 3f;
        for (int n = 0; n < 24; n++)
        {
            float rr = n < 16 ? r : r * 0.7f;
            float a = MathF.Tau * (n < 16 ? n / 16f : (n - 16) / 8f + 1f / 16f);
            float x = cx + MathF.Sin(a) * rr, z = cz - MathF.Cos(a) * rr;
            if (x * x + z * z > lim * lim) return false;
            var g = _m.GroundAt(x, z, y + 0.8f, _dyn);
            if (!g.Has || MathF.Abs(g.Y - y) > dy) return false;
            if (!PlaceFree(x, z, g.Y, clear)) return false;
        }
        return true;
    }

    /// <summary>Group Hug: the nearest other standing kart caught in the same hug as kart <paramref name="i"/> (-1 none).</summary>
    private int HugPartner(int i)
    {
        var k = _k[i];
        int best = -1; float bd = float.MaxValue;
        for (int j = 0; j < N; j++)
        {
            var o = _k[j];
            if (j == i || o.Love <= 0 || o.HugBy != k.HugBy || o.State != KS.Alive) continue;
            float dx = o.X - k.X, dz = o.Z - k.Z, d = dx * dx + dz * dz;
            if (d < bd) { bd = d; best = j; }
        }
        return best;
    }

    /// <summary>Ends kart <paramref name="i"/>'s Tow Hook (time out, met, or one of the two went down).</summary>
    private void EndTow(int i)
    {
        var k = _k[i];
        int t = k.TalentTarget;
        if (t >= 0 && t < N && _k[t].TowedBy == i) _k[t].TowedBy = -1;
        k.TowTicks = 0;
    }

    /// <summary>Two karts of the same group hug touched: both are shoved apart a little and wobble off their line (a plain bump otherwise).</summary>
    private void HugKnock(int a, int b, float nx, float nz)
    {
        var ka = _k[a]; var kb = _k[b];
        if (ka.HugKnockCd > 0 || kb.HugKnockCd > 0) return;
        ka.HugKnockCd = kb.HugKnockCd = KartTalents.HugKnockCooldown;
        ka.Wobble = kb.Wobble = KartTalents.HugWobbleTicks;
        ka.Vx += nx * KartTalents.HugShove; ka.Vz += nz * KartTalents.HugShove;
        kb.Vx -= nx * KartTalents.HugShove; kb.Vz -= nz * KartTalents.HugShove;
        Emit2("hugBump", a, b);
        Haptic(a, Haptics.Bump, 0.5f); Haptic(b, Haptics.Bump, 0.5f);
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
                if (k.B.Tumbling) StepTumble(i, k, dt);
                else StepDriving(i, k, dt);
                break;
            case KS.Falling:
                if (k.B.Tumbling) k.B.EndTumble();
                k.B.AirStep(this, i, k.X, k.Y, k.Z, k.Psi, MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz), k.Vy, dt, false);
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
        if (k.LeadTicks > 0) k.LeadTicks--;
        var car = grem ? GremlinCar : k.Car;
        float fx = MathF.Sin(k.Psi), fz = -MathF.Cos(k.Psi), rx = -fz, rz = fx;
        float vf = k.Vx * fx + k.Vz * fz, vl = k.Vx * rx + k.Vz * rz;
        float vx0 = k.Vx, vz0 = k.Vz, vyG0 = k.VyG; bool wasGrounded = k.Grounded;
        float yRef = k.Grounded ? k.Y + PopArenaModel.StepUp : k.Y + 0.3f;
        var g = _m.GroundAt(k.X, k.Z, yRef, _dyn);

        var surf = k.Grounded && g.Has ? _m.SurfaceAt(k.X, k.Z, g.Y, g) : k.Surface;
        k.Surface = surf;
        float ignore = car.Ignore;
        float capMul = RallyTrackModel.SurfaceCap(surf), gripS = RallyTrackModel.SurfaceGrip(surf);
        if (surf is RallySurface.Snow or RallySurface.DeepSnow) { capMul = 1f - (1f - capMul) * (1f - ignore); gripS = 1f - (1f - gripS) * (1f - 0.5f * ignore); }
        if (surf is RallySurface.Mud or RallySurface.Slush or RallySurface.Jelly or RallySurface.Trail) { capMul = 1f - (1f - capMul) * (1f - 0.5f * ignore); gripS = 1f - (1f - gripS) * (1f - 0.25f * ignore); }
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
        float gt = GravityNow;
        // gravity along a ramp or the spiral (as Jingle Rally's road slope): uphill slows, downhill speeds up
        float pull = 0f;
        if (k.Grounded && g.Has && g.Kind != 0)
        {
            _m.GradeAt(g, k.X, k.Z, out float gx, out float gz);
            pull = gt * JingleRally.SlopePull * (gx * fx + gz * fz);
        }

        if (k.Grounded)
        {
            if (k.Drifting) DriftStep(k, car, dt, gripS, topNow, topBase, acc, boosting, boostStr, pull);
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
                // (a kart at rest does not roll away)
                if (pull != 0f) vf -= pull * dt * Math.Clamp(MathF.Abs(vf) / 2f + (acc ? 1f : 0f), 0f, 1f);
                if (vf > topNow) vf -= (vf - topNow) * MathF.Min(1f, 2.4f * dt);
                vf = SpeedStrips.StepSpeed(k.Strip, vf, topBase, dt);

                float ramp = Math.Clamp(MathF.Abs(vf) / 5f, 0f, 1f);
                float aGrip = gripS * TyreGrip * car.Grip;
                float yawMax = MathF.Min(car.Yaw * ramp, JingleRally.TurnGrip * aGrip / MathF.Max(MathF.Abs(vf), 5f));
                yawMax = MathF.Max(yawMax, 0.3f * car.Yaw * ramp);
                float target = k.TurnTicks > 0 ? MathF.PI / 0.4f : k.SpinTicks > 0 ? k.SpinRate : k.Steer * yawMax * (vf < -0.5f ? -1f : 1f);
                k.Om += (target - k.Om) * MathF.Min(1f, YawResponse * dt);
                k.Psi += k.Om * dt;

                float nfx = MathF.Sin(k.Psi), nfz = -MathF.Cos(k.Psi), nrx = -nfz, nrz = nfx;
                float wx = vf * fx + vl * rx, wz = vf * fz + vl * rz;
                float nvf = wx * nfx + wz * nfz, nvl = wx * nrx + wz * nrz;
                float maxD = JingleRally.CornerGrip(aGrip, gripS, k.SpinTicks > 0 || k.TurnTicks > 0 ? 0f : k.Om * vf) * dt;
                float dl = Math.Clamp(-nvl, -maxD, maxD);
                nvl += dl;
                nvf -= MathF.Sign(nvf) * MathF.Min(MathF.Abs(nvf), JingleRally.CornerScrub(MathF.Abs(dl), aGrip * dt));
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
        // yaw from kart contacts (the tyres take it out)
        if (!grem) k.Psi += k.B.YawStep(dt, gripS * TyreGrip * car.Grip, k.Grounded);

        // move: a step or a slope too steep to drive up is a wall (never lifted onto it), then the glass rim (the solids, the raised ground and the
        // landmarks are scenery bodies in Collide)
        float ox = k.X, oz = k.Z;
        k.X += k.Vx * dt; k.Z += k.Vz * dt;
        if (_m.Blocks(ox, oz, k.Y, k.X, k.Z, k.Grounded, _dyn)) WallStop(i, k, ox, oz);
        Rim(i, k);

        // ground, take-off, landing
        var g2 = _m.GroundAt(k.X, k.Z, k.Grounded ? k.Y + PopArenaModel.StepUp : k.Y + PopArenaModel.LandReach, _dyn);
        if (k.Grounded)
        {
            if (g2.Has)
            {
                float predicted = k.Y + k.VyG * dt - 0.5f * gt * dt * dt;
                if (g2.Y < predicted - 0.04f && g2.Y < k.Y - PopArenaModel.DropOff)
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
        if (k.B.Tumbling || k.State == KS.Falling) return;      // landed badly, or fell
        if (k.State != KS.Gone) ApplyElements(i, k, dt);
        if (!grem) BodyStep(i, k, wasGrounded, vx0, vz0, vyG0, dt);
    }

    /// <summary>The body after the planar step (as Jingle Rally): suspension pose from the four wheels, step lips, two-wheel lift, tipping over; the flying attitude in the air.</summary>
    private void BodyStep(int i, Kart k, bool wasGrounded, float vx0, float vz0, float vyG0, float dt)
    {
        var b = k.B;
        float sp = MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz);
        if (k.Grounded)
        {
            float ax = (k.Vx - vx0) / dt, az = (k.Vz - vz0) / dt;
            float fx = MathF.Sin(k.Psi), fz = -MathF.Cos(k.Psi);
            int r = b.GroundStep(this, i, k.X, k.Y, k.Z, k.Psi, sp, ax * -fz + az * fx, ax * fx + az * fz, dt, out float hop);
            if (r == 2) StartTumble(i, k, k.Y);
            else if (r == 1)
            {
                // a hop leaves with the ground's vertical speed of the last substep: a step in the ground (a piece seam, a lip) is the lip's job, not a launch
                k.Grounded = false; k.Vy = MathF.Min(k.VyG, vyG0) + hop; k.AirTicks = 0; k.AirStartY = k.Y; b.TakeOff();
                if (k.Drifting) EndDrift(i, false);
            }
        }
        else
        {
            if (wasGrounded) b.TakeOff();
            b.AirStep(this, i, k.X, k.Y, k.Z, k.Psi, sp, k.Vy, dt, true);
        }
    }

    bool IKartGround.KartGround(int i, float x, float z, float yRef, out float y)
    {
        var g = _m.GroundAt(x, z, yRef + PopArenaModel.StepUp, _dyn);
        y = g.Has ? g.Y : 0f;
        return g.Has;
    }

    /// <summary>The kart rolls over: from here a 3D rigid body until it is back on its wheels (KartBody).</summary>
    private void StartTumble(int i, Kart k, float groundY)
    {
        if (k.Drifting) EndDrift(i, false);
        k.B.StartTumble(k.X, groundY, k.Z, k.Psi, k.Om, k.Vx, k.Grounded ? 0f : k.Vy, k.Vz);
        if (k.Grounded) k.Vy = 0f;
        k.Grounded = false; k.AirTicks = 0; k.SpinTicks = 0; k.TurnTicks = 0; k.Om = 0f;
        k.B.Origin(out k.X, out k.Y, out k.Z);
        if (k.State == KS.Alive) { Emit("flip", i); Haptic(i, Haptics.Hit, 0.9f); }
    }

    private void StepTumble(int i, Kart k, float dt)
    {
        var b = k.B;
        int r = b.TumbleStep(this, i, ref k.Vx, ref k.Vy, ref k.Vz, dt, out bool righting);
        b.Origin(out k.X, out k.Y, out k.Z);
        k.Psi = b.TPsi;
        if (righting && k.State == KS.Alive) Emit("righting", i);
        if (k.Y < _m.MinY - 7f)
        {
            b.EndTumble();
            if (k.State == KS.Alive) StartFall(i, k, PopCause.Fall);
            return;
        }
        // solids and the glass rim: the centre of mass moves with the kart
        {
            float ox = k.X, oz = k.Z;
            Rim(i, k);
            b.Cx += k.X - ox; b.Cz += k.Z - oz;
        }
        if (r == 1)
        {
            // back on its wheels: drive on
            b.EndTumble();
            k.Grounded = true; k.Vy = 0f; k.VyG = 0f; k.AirTicks = 0; k.Om = 0f; k.AirStartY = k.Y;
            var g = _m.GroundAt(k.X, k.Z, k.Y + PopArenaModel.StepUp, _dyn);
            if (g.Has) k.Y = g.Y;
            if (k.State == KS.Alive) Emit("upright", i);
        }
    }

    private void PullToCentre(Kart k, float dt)
    {
        float l = MathF.Sqrt(k.X * k.X + k.Z * k.Z);
        if (l < 4f) return;
        k.Vx -= k.X / l * ShakePull * dt; k.Vz -= k.Z / l * ShakePull * dt;
    }

    private void DriftStep(Kart k, RallyCar car, float dt, float gripS, float topNow, float topBase, bool acc, bool boosting, float boostStr, float pull)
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
        v -= 1.2f * dt + pull * dt;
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
        if (k.State != KS.Gremlin && k.B.Land(this, i, k.X, k.Y, k.Z, k.Psi, MathF.Max(0f, impact))) StartTumble(i, k, gy);
    }

    // ---------------- walls of steps and steep slopes ----------------

    /// <summary>Probe radius (m) and directions for the normal of a step or slope wall, and the bounce off it (as the rim's).</summary>
    public const float WallProbe = 0.6f, WallBounce = 0.2f;
    public const int WallProbes = 8;

    /// <summary>
    /// The move from (<paramref name="ox"/>, <paramref name="oz"/>) ran into a step taller than <see cref="PopArenaModel.StepUp"/> or a slope too steep
    /// to drive up (<see cref="PopArenaModel.Blocks"/>): the kart stays below it. The wall's normal is the mean of the probe directions round the old spot
    /// that are blocked; the kart slides along the wall if it can, the speed into it bounces back a little and the speed along it is scrubbed (a bump).
    /// The phone has the same (popkart.js _wallStop).
    /// </summary>
    private void WallStop(int i, Kart k, float ox, float oz)
    {
        float mx = k.X - ox, mz = k.Z - oz, nx = 0f, nz = 0f;
        for (int d = 0; d < WallProbes; d++)
        {
            float a = MathF.Tau * d / WallProbes, sx = MathF.Sin(a), sz = -MathF.Cos(a);
            if (_m.Blocks(ox, oz, k.Y, ox + sx * WallProbe, oz + sz * WallProbe, k.Grounded, _dyn)) { nx -= sx; nz -= sz; }
        }
        float l = MathF.Sqrt(nx * nx + nz * nz);
        if (l < 1e-3f) { nx = -mx; nz = -mz; l = MathF.Sqrt(nx * nx + nz * nz); }
        if (l < 1e-6f) { k.X = ox; k.Z = oz; return; }
        nx /= l; nz /= l;
        LeadAround(k, nx, nz);
        k.X = ox; k.Z = oz;
        float mn = mx * nx + mz * nz;
        if (mn < 0f)
        {
            float sx = ox + mx - nx * mn, sz = oz + mz - nz * mn;
            if (!_m.Blocks(ox, oz, k.Y, sx, sz, k.Grounded, _dyn)) { k.X = sx; k.Z = sz; }
        }
        float vn = k.Vx * nx + k.Vz * nz;
        if (vn >= 0f) return;
        k.Vx -= nx * vn * (1f + WallBounce); k.Vz -= nz * vn * (1f + WallBounce);
        float tx = -nz, tz = nx, vt = k.Vx * tx + k.Vz * tz, loss = MathF.Min(0.4f, 0.02f * -vn + 0.004f);
        k.Vx -= tx * vt * loss; k.Vz -= tz * vt * loss;
        if (k.Drifting && -vn > 5f) EndDrift(i, false);
        if (-vn > 2.5f && k.State == KS.Alive) Haptic(i, Haptics.Bump, Math.Clamp(-vn / 12f, 0.15f, 0.6f));
    }

    /// <summary>How fast (rad per contact, 120 a second) something solid turns the nose of a kart pressed against it, the speed (m/s) it does so below,
    /// and for how many substeps the chosen side is kept (in a corner the two walls would turn it to and fro).</summary>
    public const float LeadStep = 0.03f, LeadSpeed = 4f;
    public const int LeadTicks = 30;

    /// <summary>A kart pressed against something solid (normal nx, nz) on the gas turns its nose along it: to the side it is steered to, else the side the
    /// nose already points to. Without it a kart square against the tree or a wall of the maze stood there until it was reversed, because at no speed it
    /// cannot steer (Jingle Rally's LeadAround). The phone has the same (popkart.js _leadAround).</summary>
    private static void LeadAround(Kart k, float nx, float nz)
    {
        if (k.State != KS.Alive || !k.Grounded || !k.Accel || k.Brake || k.SpinTicks > 0 || k.TurnTicks > 0 || k.Vx * k.Vx + k.Vz * k.Vz > LeadSpeed * LeadSpeed) return;
        float fx = MathF.Sin(k.Psi), fz = -MathF.Cos(k.Psi);
        if (fx * nx + fz * nz > -0.03f) return;
        float ax = nz, az = -nx, side = fx * ax + fz * az;         // (ax, az): to the kart's right when it faces the wall
        if (MathF.Abs(k.Steer) > 0.15f) k.LeadSide = MathF.Sign(k.Steer);
        else if (k.LeadTicks == 0) k.LeadSide = side < -0.05f ? -1 : 1;
        k.LeadTicks = LeadTicks;
        float da = RallyTrackModel.Wrap(MathF.Atan2(ax * k.LeadSide, -az * k.LeadSide) - k.Psi);
        k.Psi += Math.Clamp(da, -LeadStep, LeadStep);
    }

    // ---------------- the glass rim (the solids, raised ground and landmarks are PopScenery bodies in Collide) ----------------

    private void Rim(int i, Kart k)
    {
        if (k.State == KS.Gone) return;
        float r = k.Radius;
        if (_m.Data.Rim.Kind == "wall" && k.Y < 3.5f)
        {
            float rim = _m.RimRadius - r;
            float l2 = k.X * k.X + k.Z * k.Z;
            if (l2 > rim * rim)
            {
                float l = MathF.Sqrt(l2), nx = -k.X / l, nz = -k.Z / l;
                k.X = -nx * rim; k.Z = -nz * rim;
                LeadAround(k, nx, nz);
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

    private readonly List<(int A, int B)> _trainPairs = new(), _armPairs = new(), _moverPairs = new();

    /// <summary>
    /// Karts against karts, the train, the arms and the scenery, as rigid bodies in the ground plane (KartContact, shared with Jingle Rally): rounded
    /// boxes of the car footprints; each train car is a box that follows its track and is not pushed (infinite mass), so it shoves, spins and can roll
    /// a kart but never pops a balloon; each arm of a spinning blade or a swinging nutcracker is a capsule that sweeps on its own path the same way
    /// (a shove with the arm's speed at the touching point; the hazard penalty on top, once per cooldown). Gremlins are shoved by both too (no
    /// penalty). Gremlins keep their small circle and their own contact with karts (GremlinContact); stomps are checked first. A kart never stays
    /// inside a train car or an arm: they are projected last, and a kart pinched between one and the scenery goes to the nearest free spot.
    /// </summary>
    private void Collide()
    {
        _hash.Clear();
        for (int i = 0; i < N; i++)
        {
            var k = _k[i];
            if (k.State is KS.Alive or KS.Gremlin) _hash.Insert(i, new Vector2(k.X, k.Z));
        }
        _hash.Pairs(_pairs);
        _cand.Clear();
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
            _cand.Add((a, b));
        }
        for (int i = 0; i < N; i++)
        {
            var k = _k[i];
            float w = k.B.Tumbling ? -k.B.Wy : k.Om + k.B.Yk;
            _cbW[i] = w; _cbVx[i] = k.Vx; _cbVz[i] = k.Vz;
            _cb[i] = k.State == KS.Gremlin ? KartContact.Body.Circle(GremlinRadius, GremlinMass, k.X, k.Z, k.Vx, k.Vz)
                                           : KartContact.Body.Kart(k.B.Shape, k.Car.Weight_, k.X, k.Z, k.Psi, k.Vx, k.Vz, w);
        }
        int nb = TrainBodies();
        int na = ArmBodies(N + nb);
        int ns = SceneryBodies(N + nb + na);
        int nl = LoosePairs(N + nb + na + ns);       // the loose bodies (JinglePop.Loose.cs), after the scenery
        _moverPairs.Clear(); _moverPairs.AddRange(_trainPairs); _moverPairs.AddRange(_armPairs);
        if (_cand.Count == 0 && _moverPairs.Count == 0 && _scenePairs.Count == 0 && _plPairs.Count == 0) return;
        _cand.AddRange(_moverPairs);
        _cand.AddRange(_scenePairs);
        _cand.AddRange(_plPairs);
        var cb = _cb.AsSpan(0, N + nb + na + ns + nl);
        KartContact.Solve(cb, _cand, _contacts);
        for (int it = 0; it < KartContact.PositionIterations; it++)
            if (KartContact.Project(cb, _cand) < KartContact.PositionTarget) break;
        LooseAfterSolve(cb, N + nb + na + ns);
        bool moved = false;
        for (int i = 0; i < N; i++)
        {
            ref var b = ref cb[i];
            var k = _k[i];
            float dx = b.X - k.X, dz = b.Z - k.Z;
            if (dx == 0f && dz == 0f && b.Vx == k.Vx && b.Vz == k.Vz && b.W == _cbW[i]) continue;
            k.X = b.X; k.Z = b.Z;
            float dvx = b.Vx - k.Vx, dvz = b.Vz - k.Vz;
            k.Vx = b.Vx; k.Vz = b.Vz;
            if (k.B.Tumbling) { k.B.Cx += dx; k.B.Cz += dz; k.B.Wy -= b.W - _cbW[i]; }
            else if (k.State != KS.Gremlin)
            {
                k.Om = k.B.AddContactYaw(k.Om, b.W - _cbW[i]);
                if (b.Jx != 0f || b.Jz != 0f) k.B.Kick(dvx, dvz, k.Psi, k.Grounded);
            }
            // the push may not carry a kart through a solid or the rim: clamp again
            if (dx != 0f || dz != 0f)
            {
                float ox = k.X, oz = k.Z;
                Rim(i, k);
                if (k.B.Tumbling) { k.B.Cx += k.X - ox; k.B.Cz += k.Z - oz; }
                b.X = k.X; b.Z = k.Z; moved = true;
            }
        }
        // the rim may have pushed a kart back onto the scenery, the train or an arm: project against all together (a kart pinched between the train
        // and a tunnel jamb finds the way out along the track), then the train and the arms alone: they go where they go, a kart squeezed between
        // one and a wall ends up on the wall's side of it, never inside it
        if (moved && (_moverPairs.Count > 0 || _scenePairs.Count > 0))
        {
            _wallPairs.Clear(); _wallPairs.AddRange(_moverPairs); _wallPairs.AddRange(_scenePairs);
            for (int it = 0; it < KartContact.PositionIterations; it++)
                if (KartContact.Project(cb, _wallPairs) < KartContact.PositionTarget) break;
            for (int it = 0; it < 4 && _moverPairs.Count > 0; it++)
                if (KartContact.Project(cb, _moverPairs) < KartContact.PositionTarget) break;
            if (_moverPairs.Count > 0) CarryPinched(cb, N + nb);
            if (_scenePairs.Count > 0) Unwedge(cb);
            foreach (var (a, _) in _wallPairs)
            {
                var k = _k[a];
                float dx = cb[a].X - k.X, dz = cb[a].Z - k.Z;
                if (dx == 0f && dz == 0f) continue;
                k.X = cb[a].X; k.Z = cb[a].Z;
                if (k.B.Tumbling) { k.B.Cx += dx; k.B.Cz += dz; }
            }
        }
        foreach (var c in _contacts)
        {
            int a = c.A, bi = c.B;
            float closing = c.Closing;
            if (a >= N) continue;                                // a loose body against another
            if (bi >= N + nb + na + ns)
            {
                // a loose body (a bottle, a bomb, a jack-in-the-box): the solver shared the push by the masses; a knock to feel
                if (closing > 2.5f) Haptic(a, Haptics.Bump, Math.Clamp(closing / 14f, 0.15f, 0.5f));
                continue;
            }
            if (bi >= N + nb + na)
            {
                // scenery: a solid, the side of raised ground, a landmark (no damage)
                var ks = _k[a];
                if (ks.Drifting && c.AInto > 5f) EndDrift(a, false);
                if (c.AInto > 2.5f) { Haptic(a, Haptics.Bump, Math.Clamp(c.AInto / 12f, 0.15f, 0.6f)); }
                LeadAround(ks, c.Nx, c.Nz);
                continue;
            }
            if (bi >= N + nb)
            {
                // an arm: a shove every tick it touches (and a bump), the hazard penalty once per cooldown; a gremlin is only shoved
                var ka2 = _k[a];
                if (ka2.Drifting && closing > 8f) EndDrift(a, false);
                if (closing > 0.5f) Haptic(a, Haptics.Bump, Math.Clamp(closing / 12f, 0.25f, 0.8f));
                if (ka2.State == KS.Alive && ka2.HazardCd == 0) HazardHit(a, ka2, _armElem[bi - N - nb]);
                continue;
            }
            if (bi >= N)
            {
                // the train: a shove, no damage; the locomotive's cowcatcher throws a kart in front of it aside
                var kt = _k[a];
                if (_trainLead.Contains(bi) && kt.State is KS.Alive or KS.Gremlin)
                {
                    float vx0 = kt.Vx, vz0 = kt.Vz;
                    if (Cowcatcher(cb[bi], kt.X, kt.Z, _cbVx[a], _cbVz[a], ref kt.Vx, ref kt.Vz, out float lift) && !kt.B.Tumbling && kt.State == KS.Alive)
                    {
                        kt.B.Kick(kt.Vx - vx0, kt.Vz - vz0, kt.Psi, kt.Grounded);
                        // the raked plough scoops the kart up too: off its tyres, the sideways throw carries it clear (over a snow bank beside the rails)
                        if (lift > PlowLiftMin && kt.Grounded) { kt.Grounded = false; kt.Vy = lift; kt.AirTicks = 0; kt.AirStartY = kt.Y; kt.B.TakeOff(); if (kt.Drifting) EndDrift(a, false); }
                    }
                }
                if (kt.Drifting && closing > 8f) EndDrift(a, false);
                if (closing > 2.5f && kt.TrainCd == 0)
                {
                    kt.TrainCd = 30;
                    if (kt.State == KS.Alive) Emit2("train", a, -1, closing > 9f ? 2 : 1);
                    Haptic(a, Haptics.Bump, Math.Clamp(closing / 12f, 0.3f, 1f));
                }
                continue;
            }
            var ka = _k[a]; var kb = _k[bi];
            if (closing <= 0f) continue;
            // a tow hook that reeled its rival in: the meeting is a ram by the tower, whatever the closing speed (the steal rules decide)
            if (ka.TowTicks > 0 && ka.TalentTarget == bi && kb.TowedBy == a) { Steal(a, bi, 1); EndTow(a); }
            else if (kb.TowTicks > 0 && kb.TalentTarget == a && ka.TowedBy == bi) { Steal(bi, a, 1); EndTow(bi); }
            if (ka.Love > 0 && kb.Love > 0 && ka.HugBy == kb.HugBy && ka.HugBy >= 0 && ka.State == KS.Alive && kb.State == KS.Alive && closing > KartTalents.HugKnockMin)
                HugKnock(a, bi, c.Nx, c.Nz);
            float ma = ka.Car.Weight_, mb = kb.Car.Weight_, inv = 1f / (ma + mb);
            bool aRams = ka.RamTicks > 0 && c.AInto > 3.5f, bRams = kb.RamTicks > 0 && c.BInto > 3.5f;
            if (aRams && bRams) { if (c.AInto > c.BInto + 1f) bRams = false; else if (c.BInto > c.AInto + 1f) aRams = false; else aRams = bRams = false; }
            if (ka.Drifting && closing > 8f) EndDrift(a, false);
            if (kb.Drifting && closing > 8f) EndDrift(bi, false);
            if (aRams) Steal(a, bi, 1);
            else if (bRams) Steal(bi, a, 1);
            if (ka.Holly > 0 && kb.Holly == 0) Hit(bi, a, PopCause.Holly, reflectable: false);
            else if (kb.Holly > 0 && ka.Holly == 0) Hit(a, bi, PopCause.Holly, reflectable: false);
            if (closing > 3.5f) { Haptic(a, Haptics.Bump, Math.Clamp(closing / 14f, 0.2f, 1f) * (mb * inv) * 1.4f); Haptic(bi, Haptics.Bump, Math.Clamp(closing / 14f, 0.2f, 1f) * (ma * inv) * 1.4f); }
            // a violent hit: the lighter kart rides up over the other's wheel and leaves the ground
            if (closing > KartBody.RideUpSpeed)
            {
                var lk = ma <= mb ? ka : kb;
                if (lk.Grounded && !lk.B.Tumbling && lk.State == KS.Alive)
                {
                    lk.Grounded = false; lk.Vy = MathF.Min(KartBody.RideUpMax, KartBody.RideUpGain * (closing - KartBody.RideUpSpeed)); lk.AirTicks = 0; lk.AirStartY = lk.Y;
                    lk.B.TakeOff();
                }
            }
        }
    }

    /// <summary>Train cars as kinematic boxes after the karts in <see cref="_cb"/>, and the (kart, car) pairs that may touch. Returns the number of cars.</summary>
    private int TrainBodies()
    {
        _trainPairs.Clear(); _trainLead.Clear();
        if (_trainCars == 0) return 0;
        int nb = 0;
        foreach (var e in _m.Elements)
        {
            if (e.Code != PopEl.Train) continue;
            int first = N + nb;
            nb += TrainCars(e.Data, _clock, _cb.AsSpan(first));
            _trainLead.Add(first);      // car 0 is the locomotive
            for (int i = 0; i < N; i++)
            {
                var k = _k[i];
                if (k.State is not (KS.Alive or KS.Gremlin)) continue;
                float above = k.Y - e.Y;
                if (above >= TrainClear || above <= -1.6f) continue;
                for (int c = first; c < N + nb; c++)
                {
                    float dx = k.X - _cb[c].X, dz = k.Z - _cb[c].Z, br = _cb[c].Bound + _cb[i].Bound + TrainPairMargin;
                    if (dx * dx + dz * dz < br * br) _trainPairs.Add((i, c));
                }
            }
        }
        return nb;
    }

    /// <summary>The arms of the spinning blades and the swinging nutcrackers as kinematic capsules after the train cars in <see cref="_cb"/>, and the
    /// (kart or gremlin, arm) pairs that may touch (within the arm's height range: a kart <see cref="RallyElementRt.Clear"/> above it passes over).
    /// Returns the number of arms.</summary>
    private int ArmBodies(int first)
    {
        _armPairs.Clear();
        if (_armCount == 0) return 0;
        int nb = 0;
        var els = _m.Elements;
        for (int n = 0; n < els.Length; n++)
        {
            var e = els[n];
            if (e.Code is not (PopEl.Blade or PopEl.Arm)) continue;
            int f = first + nb, cnt = ArmCapsules(e.Rt, _clock, _cb.AsSpan(f));
            for (int a = 0; a < cnt; a++) _armElem[nb + a] = n;
            nb += cnt;
            for (int i = 0; i < N; i++)
            {
                var k = _k[i];
                if (k.State is not (KS.Alive or KS.Gremlin)) continue;
                float above = k.Y - e.Y;
                if (above >= e.Rt.Clear || above <= -1.5f) continue;
                for (int c = f; c < first + nb; c++)
                {
                    float dx = k.X - _cb[c].X, dz = k.Z - _cb[c].Z, br = _cb[c].Bound + _cb[i].Bound + ArmPairMargin;
                    if (dx * dx + dz * dz < br * br) _armPairs.Add((i, c));
                }
            }
        }
        return nb;
    }

    /// <summary>Arms this far (m) beyond touching are paired with a kart too (a push this step may carry it there).</summary>
    public const float ArmPairMargin = 2f;

    /// <summary>The number of arms of a blade (at least one, as drawn) or a swing arm (one).</summary>
    public static int ArmCount(RallyElementRt r) => Math.Max(1, r.Arms);

    /// <summary>The radius (m) of an arm's capsule from its thickness: the TV draws the arm as a cylinder of diameter <c>max(0.5, 1.4 thick)</c>
    /// (PopArenaModels.BladeArms, and the nutcracker's arm to the same size) and the phone the same width (pop3d.js).</summary>
    public static float ArmRadius(float thick) => MathF.Max(0.25f, 0.7f * thick);

    /// <summary>The arm's turning rate (rad/s) at time t: d ArmAngle / dt (a blade spins at Omega, a swing arm swings with the sine).</summary>
    public static float ArmRate(RallyElementRt r, float t)
    {
        if (r.Kind != RallyElementKind.SwingArm) return r.Omega;
        float p = MathF.Max(r.Period, 0.05f);
        return r.Amp * MathF.Tau / p * MathF.Cos(MathF.Tau * (t / p + r.Phase));
    }

    /// <summary>The arms of a blade or a swing arm at time t as kinematic contact bodies: capsules from the pivot to the arm's end (inner segment
    /// of half length Length/2 along the arm, radius <see cref="ArmRadius"/>: the round end reaches past the tip as the drawn knob does), with the
    /// velocity and the yaw rate of the turning arm. Shared with the tests; the phone has the same (popkart.js _arms).</summary>
    public static int ArmCapsules(RallyElementRt r, float t, Span<KartContact.Body> into)
    {
        int arms = ArmCount(r);
        float half = r.Length * 0.5f, rad = ArmRadius(r.Thick), w = ArmRate(r, t), a0 = r.Heading + r.ArmAngle(t);
        for (int a = 0; a < arms; a++)
        {
            float ang = a0 + a * MathF.Tau / arms, s = MathF.Sin(ang), c = MathF.Cos(ang);
            into[a] = new KartContact.Body
            {
                X = r.CenterX + s * half, Z = r.CenterZ - c * half, Vx = half * w * c, Vz = half * w * s, W = w, Fx = s, Fz = -c,
                InvM = 0f, InvI = 0f, Il = half, Iw = 0f, R = rad, Bound = half + rad,
            };
        }
        return arms;
    }

    /// <summary>
    /// A kart pinched between the train or an arm and the scenery (a tunnel jamb, the foot of a ramp beside the track) or between two of the train's cars has no
    /// room: the mover carries it to the nearest spot clear of everything (ahead along the mover's path, behind, or to a side, in steps of <see cref="CarryStep"/> m) at
    /// its speed (a train car's, or the arm's at the kart). The first mover the kart is paired with leads (<paramref name="firstArm"/>: the first arm body).
    /// </summary>
    private void CarryPinched(Span<KartContact.Body> cb, int firstArm)
    {
        for (int a = 0; a < N; a++)
        {
            int tb = -1;
            foreach (var (pa, pb) in _moverPairs) if (pa == a) { tb = pb; break; }
            if (tb < 0) continue;
            if (PairDepth(cb, _scenePairs, a) < CarryTolerance && PairDepth(cb, _moverPairs, a) < CarryTolerance) continue;
            float vx = cb[tb].Vx, vz = cb[tb].Vz;
            // an arm turns: its speed where the kart is (w x r)
            if (tb >= firstArm) { vx -= cb[tb].W * (cb[a].Z - cb[tb].Z); vz += cb[tb].W * (cb[a].X - cb[tb].X); }
            float sp = MathF.Sqrt(vx * vx + vz * vz);
            if (sp < 0.1f) continue;
            float ux = vx / sp, uz = vz / sp, x0 = cb[a].X, z0 = cb[a].Z;
            // the nearest free spot: along the path ahead of the mover first, then behind it, then to either side
            bool free = false;
            for (int s = 1; s <= CarrySteps && !free; s++)
                for (int d = 0; d < 4 && !free; d++)
                {
                    float dx = d switch { 0 => ux, 1 => -ux, 2 => -uz, _ => uz }, dz = d switch { 0 => uz, 1 => -uz, 2 => ux, _ => -ux };
                    cb[a].X = x0 + dx * CarryStep * s; cb[a].Z = z0 + dz * CarryStep * s;
                    free = PairDepth(cb, _scenePairs, a) < CarryTolerance && PairDepth(cb, _moverPairs, a) < CarryTolerance;
                }
            if (!free) { cb[a].X = x0; cb[a].Z = z0; continue; }
            var k = _k[a];
            k.Vx = vx; k.Vz = vz;
        }
    }

    /// <summary>
    /// A kart wedged between two pieces of scenery (turned across the gap between two tree trunks: the projection, translation only, pushes it from one
    /// to the other) goes to the nearest spot clear of the scenery and the movers, inside the rim: first out along the summed contact normals (back
    /// out of the wedge), then turned by 45 degree steps to either side, in steps of <see cref="CarryStep"/> m. Its velocity is kept.
    /// </summary>
    private void Unwedge(Span<KartContact.Body> cb)
    {
        int last = -1;
        foreach (var (a, _) in _scenePairs)
        {
            if (a == last) continue;
            last = a;
            if (PairDepth(cb, _scenePairs, a) < CarryTolerance) continue;
            float sx = 0f, sz = 0f;
            foreach (var (pa, pb) in _scenePairs)
                if (pa == a && KartContact.Manifold(cb[a], cb[pb], out float nx, out float nz, out float d, out _, out _)) { sx += nx * d; sz += nz * d; }
            float sl = MathF.Sqrt(sx * sx + sz * sz);
            if (sl < 1e-4f) { sl = MathF.Sqrt(cb[a].X * cb[a].X + cb[a].Z * cb[a].Z); sx = -cb[a].X; sz = -cb[a].Z; if (sl < 1e-4f) { sx = 0f; sz = 1f; sl = 1f; } }
            sx /= sl; sz /= sl;
            float x0 = cb[a].X, z0 = cb[a].Z, rim = _m.RimRadius - _k[a].Radius;
            bool walled = _m.Data.Rim.Kind == "wall" && _k[a].Y < 3.5f;     // (as Rim)
            bool free = false;
            for (int s = 1; s <= CarrySteps && !free; s++)
                for (int d = 0; d < 8 && !free; d++)
                {
                    // 0, +45, -45, +90, -90, +135, -135, 180 degrees from the way out
                    float ang = (d + 1) / 2 * (MathF.PI / 4f) * (d % 2 == 1 ? 1f : -1f), c = MathF.Cos(ang), sn = MathF.Sin(ang);
                    float ux = sx * c - sz * sn, uz = sx * sn + sz * c, x = x0 + ux * CarryStep * s, z = z0 + uz * CarryStep * s;
                    if (walled && x * x + z * z > rim * rim) continue;
                    cb[a].X = x; cb[a].Z = z;
                    free = PairDepth(cb, _scenePairs, a) < CarryTolerance && PairDepth(cb, _moverPairs, a) < CarryTolerance;
                }
            if (!free) { cb[a].X = x0; cb[a].Z = z0; }
        }
    }

    public const float CarryStep = 0.25f, CarryTolerance = 0.02f;
    public const int CarrySteps = 40;

    private static float PairDepth(Span<KartContact.Body> cb, List<(int A, int B)> pairs, int a)
    {
        float d = 0f;
        foreach (var (pa, pb) in pairs)
            if (pa == a && KartContact.Manifold(cb[a], cb[pb], out _, out _, out float dd, out _, out _) && dd > d) d = dd;
        return d;
    }

    /// <summary>How far (m) beyond touching a scenery item is taken into the solve (a push this step may carry the kart onto it).</summary>
    public const float SceneryMargin = 0.3f;

    /// <summary>
    /// Scenery items (PopScenery) near the driving karts as bodies after the train cars in <see cref="_cb"/> (static, or turning with a spinning
    /// solid), and the (kart, item) pairs: an item is taken where the kart would touch it and it stops the kart there (its top is above a step, or
    /// the kart is within a solid's height range). A ramming or boosting kart smashes a breakable solid instead. Returns the number of bodies.
    /// </summary>
    private int SceneryBodies(int first)
    {
        _scenePairs.Clear();
        var items = _m.Scenery.Items;
        Array.Fill(_sceneBody, -1);
        int nb = 0;
        for (int i = 0; i < N; i++)
        {
            var k = _k[i];
            if (k.State is not (KS.Alive or KS.Gremlin)) continue;
            var probe = _cb[i]; probe.R += SceneryMargin; probe.Bound += SceneryMargin;
            KartGrade(k, out float sgx, out float sgz);
            foreach (int n in _m.Scenery.Near(k.X, k.Z))     // (broad phase; same order as the full list)
            {
                ref readonly var it = ref items[n];
                float x = it.X, z = it.Z, psi = it.Psi, spin = 0f;
                if (it.Solid >= 0)
                {
                    int s = it.Solid;
                    if (_dyn.SolidGone[s] || (_sgate[s] >= 0 && !_dyn.GateShut[_sgate[s]])) continue;
                    x = _sx[s]; z = _sz[s]; psi = _sh[s]; spin = _m.Solids[s].Spin;
                }
                float dx = k.X - x, dz = k.Z - z, br = it.Bound + probe.Bound;
                if (dx * dx + dz * dz >= br * br) continue;
                var body = PopScenery.Body(it, x, z, psi, spin);
                if (!KartContact.Manifold(probe, body, out _, out _, out float depth, out float px, out float pz) || !_m.Scenery.Stops(it, it.Ground ? StepY(k, sgx, sgz, px, pz) : k.Y, px, pz, k.X, k.Z)) continue;
                if (it.Solid >= 0 && _m.Solids[it.Solid].Breakable && k.State == KS.Alive && (k.RamTicks > 0 || k.BoostTicks > 0) && depth > SceneryMargin)
                {
                    _dyn.SolidGone[it.Solid] = true; Emit("smash", i, it.Solid); Haptic(i, Haptics.Bump, 0.6f);
                    continue;
                }
                if (_sceneBody[n] < 0) { _sceneBody[n] = first + nb; _sceneItem[nb] = n; _cb[first + nb] = body; nb++; }
                _scenePairs.Add((i, _sceneBody[n]));
            }
        }
        return nb;
    }

    /// <summary>Rise per metre of the ramp or spiral a grounded kart is on (zero on a floor or in the air).</summary>
    private void KartGrade(Kart k, out float gx, out float gz)
    {
        gx = 0f; gz = 0f;
        if (k.Grounded) { var kg = _m.GroundAt(k.X, k.Z, k.Y + 0.05f, _dyn); if (kg.Has && kg.Kind != 0) _m.GradeAt(kg, k.X, k.Z, out gx, out gz); }
    }

    /// <summary>On a ramp or the spiral, raised ground is met where the kart's own slope has carried its nose higher (the top of a ramp onto a
    /// hill, a spiral's low end beside it): the kart's ground height under a point of its footprint for the step test (PopScenery.Stops).</summary>
    private static float StepY(Kart k, float gx, float gz, float px, float pz) => k.Y + MathF.Max(0f, gx * (px - k.X) + gz * (pz - k.Z));

    /// <summary>The ground height the scenery's step test takes for raised ground under the point (<paramref name="px"/>, <paramref name="pz"/>) of a
    /// kart's footprint (<see cref="StepY"/>; the tests measure overlaps with the sim's own rule).</summary>
    public float SceneryStepY(int playerId, float px, float pz) { var k = _k[Index[playerId]]; KartGrade(k, out float gx, out float gz); return StepY(k, gx, gz, px, pz); }

    /// <summary>Train cars this far (m) beyond touching are paired with a kart too: a push this step (out of the next car, off the scenery) may carry it there.</summary>
    public const float TrainPairMargin = 8f;
    /// <summary>A gremlin's mass against the scenery (a small, light body).</summary>
    public const float GremlinMass = 0.4f;

    /// <summary>A kart this far above the track (m) clears the train's roof.</summary>
    public const float TrainClear = 2.9f;

    /// <summary>The train's cars at time <paramref name="t"/> as kinematic contact bodies (box of the car length by the track width less 0.8 m, velocity
    /// and yaw rate from the circular path). Shared with the tests; the phone has the same (kartbody.js trainBodies).</summary>
    public static int TrainCars(PopElement d, float t, Span<KartContact.Body> into)
    {
        float R = d.V("radius", 50f), omega = d.V("omega", 0.16f), len = d.V("carLength", 7f), hw = (d.V("width", 5f) - 0.8f) * 0.5f;
        var ang = TrainCarAngles(d, t);
        for (int c = 0; c < ang.Length; c++)
        {
            float a = ang[c], s = MathF.Sin(a), co = MathF.Cos(a);
            // centre (sin a, -cos a) R; heading along the track (a + pi/2); velocity omega R (cos a, sin a); the car turns at omega
            into[c] = KartContact.Body.Kinematic(len * 0.5f, hw, s * R, -co * R, a + MathF.PI * 0.5f, omega * R * co, omega * R * s, omega);
        }
        return ang.Length;
    }

    /// <summary>Half angle (rad) of the locomotive's V-shaped cowcatcher against the track's normal plane, and the restitution of a kart off it.</summary>
    public const float PlowAngle = 0.7f, PlowBounce = 0.3f;
    /// <summary>Upward speed (m/s) the raked cowcatcher gives per m/s of speed it adds along its normal, at most <see cref="PlowLiftMax"/>; below <see cref="PlowLiftMin"/> the kart stays on its wheels.</summary>
    public const float PlowLift = 0.75f, PlowLiftMax = 7.5f, PlowLiftMin = 2f;

    /// <summary>
    /// The locomotive's cowcatcher: a kart at the front of the lead car (<paramref name="t"/>) meets a plough angled <see cref="PlowAngle"/> back from
    /// the train's nose on its side of the track, not a flat face, so it is thrown aside: its velocity before the contact (<paramref name="pvx"/>,
    /// <paramref name="pvz"/>) keeps its part along the plough (no friction) and takes at least the plough's own speed along the plough's normal, plus
    /// <see cref="PlowBounce"/> of the difference. Returns false when the kart is not at the front. The phone has the same (popkart.js cowcatcher).
    /// </summary>
    public static bool Cowcatcher(in KartContact.Body t, float kx, float kz, float pvx, float pvz, ref float vx, ref float vz, out float lift)
    {
        lift = 0f;
        float tv = t.Vx * t.Fx + t.Vz * t.Fz;
        if (MathF.Abs(tv) < 0.5f) return false;
        float dir = tv > 0f ? 1f : -1f, fx = t.Fx * dir, fz = t.Fz * dir, rx = -fz, rz = fx;
        float ox = kx - t.X, oz = kz - t.Z, along = ox * fx + oz * fz, lat = ox * rx + oz * rz;
        if (along < t.Il - 0.5f) return false;
        float side = lat < 0f ? -1f : 1f;
        float c = MathF.Cos(PlowAngle), s = MathF.Sin(PlowAngle);
        float nx = fx * c + rx * side * s, nz = fz * c + rz * side * s;      // the plough's outward normal on the kart's side
        float tx = -fx * s + rx * side * c, tz = -fz * s + rz * side * c;    // along the plough, outward and back
        float target = t.Vx * nx + t.Vz * nz, vn0 = pvx * nx + pvz * nz;
        if (vn0 >= target) return false;
        float vn = target + PlowBounce * (target - vn0), vt = pvx * tx + pvz * tz;
        vx = nx * vn + tx * vt; vz = nz * vn + tz * vt;
        lift = MathF.Min(PlowLiftMax, PlowLift * (vn - vn0));
        return true;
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
        if (k.State != KS.Alive || k.Balloons <= 0 || _celebEnd >= 0) return false;      // nothing pops once the match is decided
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
        if (a.State != KS.Alive || v.State != KS.Alive || _celebEnd >= 0) return;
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
        for (int t = 0; t < 72 && !found; t++)       // no luck: any open ground on a ring (never under a hill or inside a prop)
        {
            float ang = ang0 + MathF.Tau * t / 72f, r = Math.Clamp(r0, 8f, limit);
            float x = MathF.Sin(ang) * r, z = -MathF.Cos(ang) * r;
            var g = _m.GroundAt(x, z, _m.Data.SpawnY + 0.5f, _dyn);
            if (!g.Has || MathF.Abs(g.Y - _m.Data.SpawnY) > 0.7f || !SpotClear(x, z, g.Y, SpawnClear)) continue;
            tx = x; tz = z; found = true;
        }
        // still nothing (a ring covered end to end): the nearest clear spot to the ring point straight in from the fall
        if (!found && NearestClear(MathF.Sin(ang0) * Math.Clamp(r0, 8f, limit), -MathF.Cos(ang0) * Math.Clamp(r0, 8f, limit), _m.Data.SpawnY, SpawnClear, out float nx, out float nz)) { tx = nx; tz = nz; }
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
        return !_m.Scenery.Blocked(x, z, y, margin);    // not inside or against a hill, a block floor or a prop
    }

    private void FinishCarry(int i, Kart k)
    {
        k.State = KS.Alive; k.StateTicks = 0;
        // the spot was clear when the carry began; a spinning solid may have come round onto it since
        if (!SpotClear(k.ToX, k.ToZ, k.ToY, KartRadius + 0.1f) && NearestClear(k.ToX, k.ToZ, k.ToY, SpawnClear, out float cx, out float cz)) { k.ToX = cx; k.ToZ = cz; }
        k.X = k.ToX; k.Z = k.ToZ; k.Y = k.ToY; k.Psi = k.ToPsi;
        k.B.Reset();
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
                    k.B.Settle(0.05f);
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
            case KS.Gremlin:
                GremlinStall(k);
                return;
        }
    }

    /// <summary>Spawn slot <paramref name="s"/> of the ring (PopArenaModel.Spawn), slid along the ring off a hill, a block floor, a solid or a prop
    /// that covers it; failing that the nearest clear spot (<see cref="NearestClear"/>).</summary>
    private (float X, float Z, float H) SpawnSlot(int s, int ring)
    {
        var (x, z, h) = _m.Spawn(s, ring);
        float y = _m.Data.SpawnY;
        if (SpotClear(x, z, y, SpawnClear)) return (x, z, h);
        float r = MathF.Sqrt(x * x + z * z), a0 = MathF.Atan2(x, -z);
        for (int t = 1; t <= 60; t++)
        {
            float a = a0 + (t % 2 == 1 ? 1 : -1) * ((t + 1) / 2) * 0.02f;
            float nx = MathF.Sin(a) * r, nz = -MathF.Cos(a) * r;
            if (SpotClear(nx, nz, y, SpawnClear)) return (nx, nz, MathF.Atan2(-nx, nz));
        }
        if (NearestClear(x, z, y, SpawnClear, out float fx, out float fz)) return (fx, fz, MathF.Atan2(-fx, fz));
        return (x, z, h);
    }
    /// <summary>Clearance (m) of a start slot's centre from every collider: the kart's radius and a margin.</summary>
    public const float SpawnClear = KartRadius + SpawnMargin;
    /// <summary>The margin (m) beyond a kart's or gremlin's radius that every placement (starts, carries back, gremlins) keeps from the colliders.</summary>
    public const float SpawnMargin = 0.75f;

    /// <summary>True when a kart centred at (x, z) with its ground at <paramref name="y"/> keeps <paramref name="clear"/> from every solid (at its pose
    /// now; a gate that is open or a smashed solid is no obstacle) and from the scenery (<see cref="PopScenery.Blocked"/>: raised ground, landmarks,
    /// props). Elements are left to the callers that care (<see cref="PlaceFree"/>).</summary>
    private bool SpotClear(float x, float z, float y, float clear)
    {
        for (int n = 0; n < _m.Solids.Length; n++)
        {
            var s = _m.Solids[n];
            if (_dyn.SolidGone[n] || y + PopScenery.KartTop < s.Y0 || y > s.Y1) continue;
            if (_sgate[n] >= 0 && !_dyn.GateShut[_sgate[n]]) continue;
            if (PopGeom.Contains(s with { X = _sx[n], Z = _sz[n], Heading = _sh[n] }, x, z, clear)) return false;
        }
        return !_m.Scenery.Blocked(x, z, y, clear);
    }

    /// <summary>Ring steps (m), rings and directions per ring of the search for the nearest clear spot (<see cref="NearestClear"/>).</summary>
    public const float ClearStep = 0.5f;
    public const int ClearRings = 40, ClearDirs = 24;

    /// <summary>The nearest spot to (x0, z0) on open ground at about <paramref name="y"/>, inside the rim, that keeps <paramref name="clear"/> from
    /// every collider (<see cref="SpotClear"/>): rings of <see cref="ClearStep"/> m round it, nearest first. False when there is none within 20 m.</summary>
    private bool NearestClear(float x0, float z0, float y, float clear, out float x, out float z)
    {
        float rim = MathF.Min(_m.RimRadius, _m.Radius) - clear;
        for (int s = 0; s <= ClearRings; s++)
            for (int d = 0; d < (s == 0 ? 1 : ClearDirs); d++)
            {
                float a = MathF.Tau * d / ClearDirs;
                x = x0 + MathF.Sin(a) * ClearStep * s; z = z0 - MathF.Cos(a) * ClearStep * s;
                if (x * x + z * z > rim * rim) continue;
                var g = _m.GroundAt(x, z, y + 0.5f, _dyn);
                if (!g.Has || MathF.Abs(g.Y - y) > 0.7f) continue;
                if (SpotClear(x, z, g.Y, clear)) return true;
            }
        x = x0; z = z0;
        return false;
    }

    // ---------------- never inside a solid ----------------

    /// <summary>How deep (m) a kart or gremlin may be inside a solid collider (a solid, a prop, a landmark: the scenery that is not raised ground)
    /// before <see cref="FreeEmbedded"/> moves it out. The contact solve keeps them under 1 cm; this is the safety net.</summary>
    public const float EmbedDepth = 0.15f;
    /// <summary>Steps (m), rings and directions of the search for the nearest free spot of an embedded kart (<see cref="FreeEmbedded"/>).</summary>
    public const float EmbedStep = 0.25f;
    public const int EmbedRings = 48, EmbedDirs = 16;

    /// <summary>The contact body of a kart (or gremlin) at (x, z), at rest.</summary>
    private static KartContact.Body RestBody(Kart k, float x, float z)
        => k.State == KS.Gremlin ? KartContact.Body.Circle(GremlinRadius, GremlinMass, x, z, 0f, 0f) : KartContact.Body.Kart(k.B.Shape, k.Car.Weight_, x, z, k.Psi, 0f, 0f, 0f);

    /// <summary>How deep (m) the body <paramref name="b"/> of kart <paramref name="k"/> is inside the deepest solid collider that stops it at its
    /// height (solids at their pose, the props and the landmarks; raised ground is the wall test's), and that collider's centre.</summary>
    private float SolidDepth(Kart k, in KartContact.Body b, out float cx, out float cz)
    {
        float worst = 0f; cx = 0f; cz = 0f;
        var items = _m.Scenery.Items;
        foreach (int n in _m.Scenery.Near(b.X, b.Z))
        {
            ref readonly var it = ref items[n];
            if (it.Ground) continue;
            float x = it.X, z = it.Z, psi = it.Psi;
            if (it.Solid >= 0)
            {
                int s = it.Solid;
                if (_dyn.SolidGone[s] || (_sgate[s] >= 0 && !_dyn.GateShut[_sgate[s]])) continue;
                x = _sx[s]; z = _sz[s]; psi = _sh[s];
            }
            float dx = b.X - x, dz = b.Z - z, br = it.Bound + b.Bound;
            if (dx * dx + dz * dz >= br * br) continue;
            if (!KartContact.Manifold(b, PopScenery.Body(it, x, z, psi, 0f), out _, out _, out float d, out float px, out float pz) || d <= worst) continue;
            if (!_m.Scenery.Stops(it, k.Y, px, pz, b.X, b.Z)) continue;
            worst = d; cx = x; cz = z;
        }
        return worst;
    }

    /// <summary>
    /// The safety net after the contact solve: a kart or gremlin found more than <see cref="EmbedDepth"/> inside a solid collider (whatever put it
    /// there) goes to the nearest spot free of every solid collider: out from the collider's centre first, then turned by 22.5 degree steps to
    /// either side, in rings of <see cref="EmbedStep"/> m, inside the rim and on ground at its height. Its velocity is kept. The phone port is
    /// popkart.js _freeEmbedded.
    /// </summary>
    private void FreeEmbedded()
    {
        for (int i = 0; i < N; i++)
        {
            var k = _k[i];
            if (k.State is not (KS.Alive or KS.Gremlin) || k.B.Tumbling) continue;
            if (SolidDepth(k, RestBody(k, k.X, k.Z), out float cx, out float cz) < EmbedDepth) continue;
            if (!NearestFree(k, cx, cz, out float fx, out float fz)) continue;
            k.X = fx; k.Z = fz;
        }
    }

    private bool NearestFree(Kart k, float cx, float cz, out float x, out float z)
    {
        float sx = k.X - cx, sz = k.Z - cz, sl = MathF.Sqrt(sx * sx + sz * sz);
        if (sl < 1e-4f) { sx = -k.X; sz = -k.Z; sl = MathF.Sqrt(sx * sx + sz * sz); if (sl < 1e-4f) { sx = 0f; sz = 1f; sl = 1f; } }
        sx /= sl; sz /= sl;
        float rim = _m.RimRadius - k.Radius;
        bool walled = _m.Data.Rim.Kind == "wall" && k.Y < 3.5f;     // (as Rim)
        for (int s = 1; s <= EmbedRings; s++)
            for (int d = 0; d < EmbedDirs; d++)
            {
                float ang = (d + 1) / 2 * (MathF.Tau / EmbedDirs) * (d % 2 == 1 ? 1f : -1f), c = MathF.Cos(ang), sn = MathF.Sin(ang);
                x = k.X + (sx * c - sz * sn) * EmbedStep * s; z = k.Z + (sx * sn + sz * c) * EmbedStep * s;
                if (walled && x * x + z * z > rim * rim) continue;
                if (k.Grounded) { var g = _m.GroundAt(x, z, k.Y + PopArenaModel.StepUp, _dyn); if (!g.Has || MathF.Abs(g.Y - k.Y) > 0.7f) continue; }
                if (SolidDepth(k, RestBody(k, x, z), out _, out _) < CarryTolerance) return true;
            }
        x = k.X; z = k.Z;
        return false;
    }

    /// <summary>A gremlin always drives (no brake, no reverse), and at a standstill it cannot turn: one that ran head-on into a trunk, a pole or the
    /// glass stayed there (the carousel turned it about the tree with it, still facing the trunk). Like a wind-up toy that bumps into something, a
    /// gremlin that spends <see cref="GremlinStallTicks"/> ticks under <see cref="GremlinStallSpeed"/> forward, without getting back up to
    /// <see cref="GremlinStallClear"/> in between (a gremlin on full lock pressed against a carousel pole bobs between 0 and 2 m/s), turns round.
    /// The phone port is popkart.js _gremlinStall.</summary>
    public const float GremlinStallSpeed = 1.5f, GremlinStallClear = 5f;
    public const int GremlinStallTicks = 30;

    private void GremlinStall(Kart k)
    {
        float vf = k.Vx * MathF.Sin(k.Psi) - k.Vz * MathF.Cos(k.Psi);
        if (!k.Accel || !k.Grounded || vf >= GremlinStallClear) { k.StallTicks = 0; return; }
        if (vf >= GremlinStallSpeed || ++k.StallTicks < GremlinStallTicks) return;
        k.StallTicks = 0;
        k.Psi += MathF.PI; k.Om = 0f;
    }

    private void ReviveInPractice(int i, Kart k)
    {
        k.Balloons = Options.StartBalloons; k.State = KS.Alive; k.StateTicks = 0; k.Invuln = 120; k.GhostTicks = 60;
        var (x, z, h) = SpawnSlot(i, Math.Max(N, 8));
        k.X = x; k.Z = z; k.Psi = h; k.Vx = k.Vz = k.Vy = 0; k.Grounded = true; k.Y = _m.Data.SpawnY; k.B.Reset();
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
        if (_celebEnd >= 0) { if (TickNo >= _celebEnd) Finish(_pending!); return; }       // the victory cruise is on: the results wait for it
        bool lone = N == 1;
        if ((!lone && _aliveCount <= 1) || (lone && _aliveCount <= 0) || TickNo >= _limitTicks || TickNo >= _capTick) EndMatch();
    }

    private void EndMatch()
    {
        var keys = new long[N];
        for (int i = 0; i < N; i++) keys[i] = LiveKey(i);
        var results = Ranking.FromKeys(P, keys);
        int celeb = (int)MathF.Round(Options.CelebrateSeconds * Hz);
        if (celeb <= 0) { Finish(results); return; }
        // the match is decided: the results are fixed now; the standing karts cruise on autopilot (nothing pops any more) for the celebration
        _pending = results; _celebEnd = TickNo + celeb;
        _winner = -1;
        foreach (var r in results)
            if (r.Place == 1 && Index.TryGetValue(r.PlayerId, out int wi) && Standing(_k[wi])) { _winner = wi; break; }
        // the cruise is a calm lap: a boost still running from the match (a cocoa, a pad, a strip) ends here (a winner boosted to 25 m/s used to fly
        // off a raised edge at the start of its cruise and spend the celebration righting itself)
        foreach (var k in _k) { k.ZoneTicks = 0; k.BoostTicks = 0; k.BoostStr = 0f; k.Strip.Clear(); }
        Emit("win", _winner, Options.CelebrateSeconds);
        if (_winner >= 0) Haptic(_winner, Haptics.Win);
    }

    /// <summary>True while the victory cruise runs (the match is decided, the results are not out yet).</summary>
    public bool Celebrating => _celebEnd >= 0 && !IsFinished;
    /// <summary>Player id of the winner once the match is decided (-1 before, or when nobody is left standing).</summary>
    public int WinnerId => _winner >= 0 ? P[_winner].PlayerId : -1;
    private float CelebLeft => _celebEnd < 0 ? -1f : R2(MathF.Max(0, (_celebEnd - TickNo) * Dt));
    private bool Won(int playerId) =>
        (IsFinished ? Results : _pending as IReadOnlyList<Placement>)?.Any(r => r.PlayerId == playerId && r.Place == 1) == true;

    /// <summary>The final sort key (higher is better): standing karts by balloons then pops, the others by the order they were knocked out (<paramref name="outSeq"/>).</summary>
    public static long ResultKey(bool standing, int balloons, int popped, int outSeq) => standing ? 1_000_000_000_000L + balloons * 1_000_000L + popped : outSeq;

    // ---------------- snapshots ----------------

    private int StateCode(Kart k) => k.State switch
    {
        KS.Gone => 6, KS.Falling => 3, KS.Carried => 4, KS.Knocked => 5, KS.Gremlin => k.Wound > 0 ? 9 : 7, KS.GremDead => 8,
        _ => !k.Grounded ? 2 : k.Drifting ? 1 : 0,
    };

    /// <summary>The status bits of PopKart.Fx / PopNear.Fx (<paramref name="near"/>: with mirror, boost, ram and the orbit count). Null when none.</summary>
    private int? FxBits(Kart k, bool near)
    {
        int b = (k.Magnet > 0 ? 1 : 0) | (k.Inflate > 0 ? 2 : 0) | (k.Love > 0 ? 4 : 0) | (k.Soot > 0 ? 8 : 0) | (k.TowTicks > 0 ? KartTalents.FxTow : 0) | (k.TowedBy >= 0 ? KartTalents.FxTowed : 0);
        if (near) b |= (k.Mirror > 0 ? 32 : 0) | (k.BoostTicks > 0 || k.DashTicks > 0 ? 64 : 0) | (k.RamTicks > 0 ? 128 : 0) | (Math.Min(3, OrbitCount(k)) << 8);
        return b == 0 ? null : b;
    }

    private static float? Opt(float v) => MathF.Abs(v) < 0.005f ? null : v;

    public override object Snapshot()
    {
        var ks = new PopKart[N];
        for (int i = 0; i < N; i++)
        {
            var k = _k[i];
            ks[i] = new PopKart(P[i].PlayerId, R2(k.X), R2(k.Y), R2(k.Z), R3(k.Psi), R2(MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz)), StateCode(k), k.Balloons, k.CarIndex,
                k.Invuln > 0 ? 1 : 0, k.GhostTicks > 0 ? 1 : 0, k.BoostTicks > 0 || k.DashTicks > 0 ? 1 : 0, k.RamTicks > 0 ? 1 : 0, k.Shield > 0 ? 1 : 0, k.Mirror > 0 ? 1 : 0, k.Holly > 0 ? 1 : 0,
                OrbitCount(k), k.Item[0], k.Item[1], k.Drifting ? k.DriftTier * k.DriftDir : 0, k.Place, Opt(R2(k.B.Pitch)), Opt(R2(k.B.Roll)), k.B.Tumbling ? 1 : null, FxBits(k, false), k.Paint, k.TowTicks > 0 && k.TalentTarget >= 0 ? P[k.TalentTarget].PlayerId : null, k.Talent, R2(k.TalentCd * Dt));
        }
        float zt = NextCloseSeconds(out float zn);
        var bx = new byte[_m.Boxes.Length];
        for (int b = 0; b < bx.Length; b++) bx[b] = _boxReady[b] <= TickNo ? (byte)1 : (byte)0;
        var br = new List<int>(); for (int e = 0; e < _dyn.PlateBroken.Length; e++) if (_dyn.PlateBroken[e]) br.Add(e);
        var sg = new List<int>(); for (int s = 0; s < _dyn.SolidGone.Length; s++) if (_dyn.SolidGone[s]) sg.Add(s);
        var gs = new List<int>(); for (int s = 0; s < _dyn.GateShut.Length; s++) if (_dyn.GateShut[s]) gs.Add(s);
        return new PopFrame(TickNo, R2(TickNo * Dt), _m.Data.Id, R2(MathF.Max(0, (_limitTicks - TickNo) * Dt)), R2(ClosedRadiusAt(TickNo)), zn, zt, R2(_shakeTicks * Dt), _aliveCount, R2(_clock), ks, bx,
            ProjSnapshot(), br.ToArray(), sg.ToArray(), gs.ToArray(), RecentEvents(), _santa.Wire(TickNo), WinnerId, CelebLeft);
    }

    public override PhoneFeedback PhoneFeedback(int playerId)
    {
        if (!Index.TryGetValue(playerId, out int i)) return new PhoneFeedback("spectate");
        var k = _k[i];
        if (k.State == KS.Gone) return new PhoneFeedback("out");
        bool won = Won(playerId);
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
