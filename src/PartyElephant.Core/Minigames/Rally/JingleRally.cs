using System.Numerics;
using PartyElephant.Core.Contracts;

namespace PartyElephant.Core.Minigames;

/// <summary>Settings of one race, set on <see cref="JingleRally.Options"/> before <c>Start</c>.</summary>
public sealed record RallyOptions
{
    /// <summary>Laps 1..5 (setting <c>rallyLaps</c>).</summary>
    public int Laps { get; init; } = 3;
    /// <summary>Seconds the others get after the first kart finishes (0 = the race ends at once).</summary>
    public float FinishCountdownSeconds { get; init; } = 30f;
    /// <summary>Seconds the last kart still racing gets once every other kart of the race (two or more) has finished or left: the countdown is
    /// cut to this (never lengthened), and the race ends with that kart placed by its distance, as the countdown places every unfinished kart.</summary>
    public float LastKartSeconds { get; init; } = 10f;
    /// <summary>Karts pass through each other this long at the start (race only).</summary>
    public float GhostSeconds { get; init; } = 5f;
    /// <summary>Hard time limit of a race in seconds.</summary>
    public float RaceCapSeconds { get; init; } = 900f;
    /// <summary>The track; null = <see cref="TrackId"/>, or the Toyland Circuit (grey box) when that is null too.</summary>
    public RallyTrack? Track { get; init; }
    /// <summary>Id of a built-in track (<see cref="RallyTracks"/>); the session sets it from the setting <c>rallyTrack</c>.</summary>
    public string? TrackId { get; init; }
    /// <summary>Mirror the track left to right.</summary>
    public bool Mirrored { get; init; }
    /// <summary>Night variant (a flag in the frame for the renderers; no effect on physics).</summary>
    public bool Night { get; init; }
    /// <summary>Pick <see cref="Mirrored"/> from the seed (50/50), and the time of day when <see cref="TimeOfDay"/> is Random (Day, Sunset run, Night with equal odds).</summary>
    public bool RandomVariant { get; init; }
    /// <summary>Light of the race (setting <c>rallyTimeOfDay</c>). Random: picked from the seed with <see cref="RandomVariant"/>, else <see cref="Night"/> decides.
    /// Sunset: the light follows the leader's progress (afternoon, golden hour, the final lap at night; <see cref="JingleRally.Dusk"/>).</summary>
    public RallyTimeOfDay TimeOfDay { get; init; } = RallyTimeOfDay.Random;
    /// <summary>Player ids, pole position first. Missing players follow in a seeded order. Null = seeded order.</summary>
    public IReadOnlyList<int>? GridOrder { get; init; }
    /// <summary>Car id per player id (default: Dasher for people, a seeded car for bots).</summary>
    public IReadOnlyDictionary<int, string>? Cars { get; init; }
    /// <summary>Talent id (<see cref="KartTalents"/>) per player id; default: seeded (the same rule as Jingle Pop).</summary>
    public IReadOnlyDictionary<int, string>? Talents { get; init; }
    /// <summary>Kart paint (<see cref="KartPaints"/>, an index into the 36 player colours) per player id; default: the player's slot. Only drawn.</summary>
    public IReadOnlyDictionary<int, int>? Paints { get; init; }
    /// <summary>Tests and tools: the talent button does nothing and the bots never press it.</summary>
    public bool NoTalents { get; init; }
    /// <summary>Santa's flyover in a race (never in practice).</summary>
    public bool Santa { get; init; } = true;
    /// <summary>Tests and tools: start Santa's passes at these seconds (in practice too) instead of the seeded schedule.</summary>
    public IReadOnlyList<float>? SantaAt { get; init; }
    /// <summary>Tests and tools: no solid roadside props (<see cref="RallyObstacles"/>).</summary>
    public bool NoObstacles { get; init; }
    /// <summary>Victory lap: once the race is decided every kart cruises on autopilot this long before the results (0 = the race ends at once).</summary>
    public float CelebrateSeconds { get; init; } = JingleRally.DefaultCelebrateSeconds;
    /// <summary>Item boxes and items (JingleRally.Items.cs); tests and tools may turn them off.</summary>
    public bool Items { get; init; } = true;
    /// <summary>Tests and tools: no loose props (<see cref="RallyLooseProps"/>: logs, stones, presents; <see cref="NoObstacles"/> leaves them out too).</summary>
    public bool NoLooseProps { get; init; }
}

/// <summary>Public read-out of one kart (tests, TV, hooks for items and talents).</summary>
public readonly record struct RallyKartInfo(
    int PlayerId, float X, float Y, float Z, float Heading, float Vx, float Vz, float Vy, float Speed, float Forward, float Lateral,
    float S, float D, float Progress, int LapsDone, int Place, bool Grounded, bool Drifting, int DriftTier, bool Boosting,
    bool Ghost, bool Finished, float FinishSeconds, string State, string Car, RallySurface Surface, string Route = "");

/// <summary>TV frame of Jingle Rally. World: X right, Z down (top view, north = -Z), Y up.</summary>
/// <param name="T">Tick.</param><param name="Tm">Seconds.</param><param name="Laps">Race laps.</param>
/// <param name="Trk">Track id (the TV builds its meshes from the track JSON).</param>
/// <param name="Fc">Seconds left of the finish countdown, -1 while nobody has finished.</param>
/// <param name="K">Karts, in the order given to Start.</param>
/// <param name="Ev">Recent events: "lap" (V = laps done), "lastLap", "finish" (V = place), "overtake" (V = new place),
/// "crash" (wall, V = impact m/s), "bump" (V = closing m/s), "boost" (V = drift tier 1..3, 0 = pad or landing),
/// "fell", "respawn", "jump" (V = air time s, on landing), "landHard" (V = impact m/s), "lastCall" (V = seconds), "lastKart" (P = the one kart still racing, V = seconds: the countdown was cut to that), "quit", "end",
/// "hit" (V = element kind code: a blade, arm, snowball or icicle spun the kart out), "pad" (a launch pad), "ring" (a boost ring), "trick" (V = trick seconds, landed with a trick),
/// "gift" (V = 1 boost, 2 spin, 3 sticky: a gift box opened), "roof" (a jump bumped the tunnel ceiling), "route" (V = route index 1.. entered, 0 = back on the main road),
/// "santaStart" (V = pass), "giftDrop" (V = gift id), "santaEnd" (V = pass), "santaGift" (P = the kart that took it, V = gift id), "lightsOn" (sunset run: the lamps come on, P = the leader, V = the lap).</param>
/// <param name="Sa">Santa's flyover: the sleigh's path and the gifts falling or on the road (null when the sky and the road are empty).</param>
/// <param name="W">The winner's player id once someone has finished first (-1 before). Cel: seconds left of the victory lap after the race was decided
/// (every kart on autopilot, the results are fixed; "win" event at its start), -1 while racing.</param>
/// <param name="Dk">Sunset run only (null otherwise, every frame): the light 0..255 (0 afternoon, about 128 golden hour, 255 night), from the leader's
/// progress, never going back (<see cref="JingleRally.Dusk"/>). Event "lightsOn" (P = the leader, V = the lap) when the lamps come on.</param>
/// <param name="Ri">Ice rinks on the road (the Ice Rink talent), null when there are none.</param>
/// <param name="Lp">The loose props away from their spots (<see cref="RallyLooseProps"/>, in its order): six integers each, [index, dx cm, dz cm, dy cm,
/// art yaw change mrad, log roll crad], the collider centre's offset from its spot and the turn of the art about +Y (Godot yaw); null = every prop on
/// its spot. A prop that leaves the list is back on its spot.</param>
public sealed record RallyFrame(int T, float Tm, int Laps, string Trk, bool Night, bool Mir, float Fc, RallyKart[] K, FrameEvent[] Ev, SantaWire? Sa = null, int W = -1, float Cel = -1f, int? Dk = null,
    RallyRink[]? Ri = null, int[]? Ib = null, RallyProj[]? Pj = null, int[]? Lp = null, RallyCritKnock[]? Cr = null);

/// <summary>An ice patch dropped by the Ice Rink talent: O owner id (it does not slide on its own ice), centre X Y Z, radius R (m), A age 0..1 of its life.</summary>
public readonly record struct RallyRink(int O, float X, float Y, float Z, float R, float A);

/// <param name="H">Heading in radians (0 = north/-Z, + clockwise); Pt body pitch (nose up +); Sp speed; Sl slip (heading minus travel direction).
/// Rl: body roll (right side down +, null = 0); the pose is Ry(-H) Rx(Pt) Rz(-Rl) about the kart's floor centre (X, Y, Z). Tb: 1 while tumbling (rolled over).</param>
/// <param name="S">0 racing, 1 drifting, 2 airborne, 3 falling, 4 carried back, 5 finished, 6 gone.</param>
/// <param name="Dt">Drift tier 0..3, negative when drifting left. Bo: 1 while boosting. Lp: current lap (1-based, capped).</param>
/// <param name="St">Speed strip under the kart: 0 none, 1 boost strip, 2 slow strip (afterglow included; SpeedStrips.Code*).</param>
/// <param name="Pl">Place now. Ft: finish time in seconds (0 = not finished). Car: index into RallyCars.All. Gh: 1 = ghost (passes through karts).
/// Rt: the road piece the kart is on (0 = main loop, 1.. = the shortcuts in file order). Tk: trick charge 0..1 while airborne.
/// Fx: talent status bits (KartTalents.Fx*: 4 group hug, 8 soot, 16 towing, 128 ramming: a Sugar Rush shove, 4096 held by a Tow Hook), null = none.
/// Pa: kart paint (KartPaints index 0..35: the slot colour by default, or the colour picked before practice).
/// Tw: while towing (Tow Hook), the player id of the kart on the other end of the tether; null otherwise.
/// Tal: talent index (KartTalents.Ids), Tc: talent recharge seconds left (0 = ready; ready fraction = 1 - Tc / KartTalents.CooldownSeconds), as in the phone view.
/// Ix: item status bits (RallyItems.Fx*: shield, bell, star, frost, splat, tow, immune, dizzy, orbiting snowballs; kept apart from the talent bits in Fx),
/// It: the item in slot 1 (RallyItems ids), Tg: the Mistletoe Magnet's target id while towing (null = none).</param>
public readonly record struct RallyKart(int Id, float X, float Y, float Z, float H, float Pt, float Sp, float Sl, int S, int Dt, int Bo,
    int Lp, int Pl, float Ft, int Car, int Gh, int Rt = 0, float Tk = 0f, int St = 0, float? Rl = null, int? Tb = null, int? Fx = null, int Pa = 0, int? Tw = null, int Tal = 0, float Tc = 0f, int? Ix = null, int? It = null, int? Tg = null);

/// <summary>Phone view (PROTOCOL "Phone views"): own kart in full, the 12 nearest at the call rate, the rest at 1/12 of it.</summary>
/// <remarks>Sd: the match seed (full messages only): the phone predicts the deterministic gift box surprise from it.
/// Sa: Santa's flyover (the sleigh's path and the gifts within 140 m), null when there is none.
/// W: the winner's player id once someone finished first (null before); Cel: seconds left of the victory lap (null while racing). During the victory lap the
/// winner is always in <c>Near</c>, so every phone can follow the winner's kart.
/// Dk: the sunset run's light 0..255 as in <see cref="RallyFrame.Dk"/>; in every full message of a sunset run (its presence there marks the run), else only
/// while it changes (within 20 ticks of a change of at least 2) and once a second as a refresher; absent = unchanged.
/// Ri: the ice rinks on the road (Ice Rink talent; every message, null = none).
/// Lp: the loose props away from their spots, as <see cref="RallyFrame.Lp"/> (every message; null = all on their spots).
/// </remarks>
public sealed record RallyView(RallyOwn Me, RallyNear[] Near, RallyFar[]? Far, string? Trk, int? Laps, bool? Night, bool? Mir, int? Sd = null, SantaWire? Sa = null, int? W = null, float? Cel = null, int? Dk = null,
    RallyRink[]? Ri = null, RallyProj[]? Pj = null, int[]? Ib = null, int[]? Lp = null, RallyCritKnock[]? Cr = null);

/// <param name="Vx">World velocity; Om yaw rate; Gr 1 on the ground; Dr signed drift tier (0 none; the sign is the direction);
/// Bo boost seconds left; Sf surface (0 road, 1 snow, 2 deepSnow, 3 ice, 4 icing, 5 boost); D lateral offset from the centreline; Hf half road width.</param>
/// <param name="Pt">Body pitch (nose up +) and Rl roll (right side down +), radians; Pv / Rv their rates; Yk the yaw rate from contacts (KartBody); Tb 1 while
/// tumbling (the server owns the kart until it is back on its wheels). Null when zero (compact).
/// Tal: talent index (KartTalents.Ids: 0 sugarRush, 1 groupHug, 2 iceRink, 3 towHook, 4 sootCloud, 5 switcheroo), Tc: talent recharge seconds left (0 = ready;
/// the recharge is KartTalents.CooldownSeconds, so the ready fraction is 1 - Tc / 40). Lv: group hug seconds left, So: soot seconds left (null = 0).
/// Fx: status bits as RallyKart.Fx (null = none). The same names as Jingle Pop's PopOwn.
/// It: item slots [item, charges, roulette ticks] x 2 (item -1 = empty); Ix item status bits as RallyKart.Ix; Sx pudding splat seconds left;
/// Wn warnings (1 robin, 2 owl homing on you, 4 star or bell near); Tg Mistletoe target id.</param>
public readonly record struct RallyOwn(float X, float Y, float Z, float H, float Vx, float Vy, float Vz, float Om, int Gr, int Dr, float Bo,
    int Sf, int S, int Lp, int Pl, float S_, float D, float Hf, int Car, int Wr, int Gh = 0, int Rt = 0, float Ce = 0f, int St = 0, int Gc = 0,
    float? Pt = null, float? Rl = null, float? Pv = null, float? Rv = null, float? Yk = null, int? Tb = null,
    int Tal = 0, float Tc = 0f, float? Lv = null, float? So = null, int? Fx = null,
    int[]? It = null, int? Ix = null, float? Sx = null, int? Wn = null, int? Tg = null);
/// <param name="Car">Car index (RallyCars.All); Gh 1 while the kart is a ghost (no kart-against-kart contact). Pt / Rl body pitch and roll (null = 0). Fx: talent status bits as RallyKart.Fx (null = none).</param>
public readonly record struct RallyNear(int Id, float X, float Y, float Z, float H, float Sp, int S, int Car = 0, int Gh = 0, float? Pt = null, float? Rl = null, int? Fx = null, int? Ix = null, int? Tg = null);
public readonly record struct RallyFar(int Id, float X, float Z);

public partial class JingleRally : SimBase, IKartGround
{
    public const string Id = "rally";
    public override MinigameInfo Info { get; } =
        new(Id, "叮噹飆車", "Jingle Rally", ScreenLayout.Shared, ControlScheme.Drive, true, 1, 36);

    /// <summary>The TV plays the "top moments" slow-motion reel after the winner moment (docs/BROADCAST_HIGHLIGHTS.md); the ranking board waits for it.</summary>
    public double ExtraFinaleSeconds => Practice ? 0 : 11;

    // ---------------- tuning ----------------
    public const float Gravity = 22f;
    public const float TyreGrip = 18f;            // m/s² lateral on road for a grip-1 car
    public const float KartRadius = 0.85f;
    public const float BrakeDecel = 24f;
    public const float ReverseAccel = 10f, ReverseMax = 9f;
    public const float WalkSpeed = 3f;
    public const float YawResponse = 14f;
    public const float DriftMinSpeed = 10f;
    public const float DriftEndSpeed = 7f;
    public static readonly float[] DriftTierSeconds = [0.8f, 1.6f, 2.6f];     // charge needed for blue, gold, red
    public static readonly float[] DriftBoostSeconds = [0.55f, 1.0f, 1.6f];
    public static readonly float[] DriftBoostStrength = [0.7f, 0.85f, 1.0f];
    public const float BoostTopFactor = 0.3f;     // +30 % top speed at strength 1
    public const float BoostAccel = 22f;
    public const int FallTicks = 50;              // visible fall, then the elf picks the kart up
    public const int CarryTicks = 100;            // 2.5 s in total
    public const int RespawnGhostTicks = 90;
    /// <summary>Kart against kart restitution (KartContact: rounded-box rigid bodies with yaw and friction).</summary>
    public const float BumpRestitution = KartContact.Restitution;
    /// <summary>Share of gravity that pulls a kart along the road slope (uphill slows, downhill speeds up). Measured in RallySlopeTests.</summary>
    public const float SlopePull = 0.6f;
    /// <summary>The tallest step a kart takes when it changes road piece (a fork or rejoin mouth, landing on another piece): a road more than this above
    /// the kart is not driven onto (the kart stays on its own road) and a flying kart lower than this under it does not land on it. The validator keeps
    /// the mouths flush within it. Jingle Pop's <see cref="PopArenaModel.StepUp"/>.</summary>
    public const float StepUp = PopArenaModel.StepUp;
    /// <summary>How much more than the plain grip the tyres hold in a steered turn. The nose turns at up to this times what the grip allows
    /// (<c>yawMax</c>), so with the plain grip alone every full-lock corner slid 12 to 16 degrees and the kart went on turning for a third of a
    /// second after the wheel was straight ("the driving still doesn't feel natural"). Now the path follows the nose on ordinary ground.</summary>
    public const float TurnGrip = 1.3f;
    /// <summary>The surface grip from which <see cref="TurnGrip"/> applies in full; below it fades, so ice, oil and icing stay slippery.</summary>
    public const float TurnGripSurface = 0.55f;

    /// <summary>Lateral grip (m/s²) for a kart turning with lateral acceleration <paramref name="need"/> (yaw rate x speed): the plain grip
    /// (what a knocked kart recovers with), up to <see cref="TurnGrip"/> times it as far as its own steering needs (none while it spins out: it slides). Jingle Pop uses it too.</summary>
    public static float CornerGrip(float aGrip, float gripS, float need)
    {
        float s = MathF.Min(1f, gripS / TurnGripSurface);
        return Math.Clamp(MathF.Abs(need) * 1.05f, aGrip, aGrip * (1f + (TurnGrip - 1f) * s * s));
    }

    /// <summary>Speed (m/s) lost this tick to a hard corner: from nothing at the plain grip's worth of lateral pull (<paramref name="plain"/>) to
    /// 12 % of it at full lock, what the slide used to cost, so corners are not faster than they were.</summary>
    public static float CornerScrub(float lateral, float plain) =>
        plain <= 0f ? 0f : 0.12f * plain * Math.Clamp((lateral / plain - 0.95f) / 0.05f, 0f, 1f);

    /// <summary>Banked bend: extra lateral grip share per unit of tan(bank) when turning into the raised outside (a little; "banks matter a bit").</summary>
    public const float BankGrip = 1.1f;
    /// <summary>Seconds of "trick" (brake held in the air) that earn the landing boost, and the trick boost.</summary>
    public const float TrickMinSeconds = 0.35f;
    public const int HazardCooldownTicks = 75;
    /// <summary>Seconds of the victory lap between the decided race and the results (RallyOptions.CelebrateSeconds).</summary>
    public const float DefaultCelebrateSeconds = 6f;
    /// <summary>Cool-down cruise after the flag: the autopilot holds about this speed (m/s) for 10 s, then eases to <see cref="CruiseSlow"/>.</summary>
    public const float CruiseFast = 13f, CruiseSlow = 10f;

    public RallyOptions Options { get; set; } = new();

    private enum KS { Racing, Falling, Carried, Finished, Gone }

    private sealed class Kart
    {
        public float X, Y, Z, Vx, Vz, Vy, Psi, Om;
        public RallyCar Car = RallyCars.Dasher;
        public int CarIndex;
        public int Seg;
        public TrackPos Tp;
        public bool Grounded = true;
        public float VyG;
        public int AirTicks;
        public KS State;
        public int StateTicks;
        public float Steer;
        public bool Accel, Brake;
        public bool Drifting; public int DriftDir; public float DriftCharge; public int DriftTier;
        public int BoostTicks; public float BoostStr;
        public int SpinTicks; public float SpinRate;
        public int OnBank, OnTrunk;          // substeps left since the last touch of the snow bank / of a trunk (PinTicks)
        public int GhostTicks;
        public float Tot, PrevS;
        public int LapsDone, NextCp;
        public long FinishMs = -1;
        public int Place, GridSlot;
        public int StablePlace, CandPlace, CandSince, PassCd;
        public float FromX, FromY, FromZ, ToX, ToZ, ToPsi, ToY;
        public int CrashCd, ScrapeCd;
        public int StuckTicks; public float StuckRef;
        public int WrongWay;
        public RallySurface Surface;
        /// <summary>The road piece the kart is on (the main loop or a shortcut); <see cref="Seg"/>, <see cref="Tp"/> and <see cref="PrevS"/> belong to it.</summary>
        public RallyTrackModel M = null!, ToM = null!;
        public int HazardCd, StickyTicks, PadCd, RingCd, GiftCount, GiftCd;
        public SpeedStrips.Effect Strip;
        public float TrickCharge;
        public bool RoofBumped;
        public float LastCpRel;
        // bots
        public int BotMode, BotStuck, BotLapse, BotDriftCd, BotStripMem; public bool BotDrifting, BotAware;
        public RallyTrackModel? BotLastM; public float BotExitS = -1e6f, BotExitD;      // where it came off a shortcut onto the main road, and how far right of its centre
        /// <summary>The obstacle a bot is steering round (-1 none) and the side it chose (kept while that obstacle is in the way).</summary>
        public int BotAvoid = -1; public float BotAvoidSide;
        public int BotSeed; public float BotSkillNow;
        public float BotNoise;
        public int[] BumpCd = [];
        public sbyte[] BotChoice = [];      // per shortcut: 0 undecided, 1 take it, -1 skip it (decided once per pass)
        public int[] BotChoiceLap = [];
        public int BotWait;
        public RallyBotTraits Pers;
        public float BotLat, BotMistakeOff, BotCommit = 0.8f; public bool BotDodge, BotYield; public float BotTailGap = 99f, BotTailV;     // BotCommit: share of the way from the racing line to its own lane
        public int BotBehind, BotPassTicks, BotPassWho, BotPassSide, BotMistake, BotMistakeKind;
        /// <summary>The item box row a bot with a free slot is lining up for (piece, arc length; null when none) and its sideways shift there.</summary>
        public RallyTrackModel? BotBoxM; public float BotBoxS, BotBoxShift;
        /// <summary>Roll, pitch, contact yaw and tumbling (shared with Jingle Pop).</summary>
        // talents (JingleRally.Talents.cs)
        public int Talent, TalentCd, Paint, RamTicks, Love, HugBy = -1, Wobble, HugKnockCd, Soot, ShoveCd, TowTicks, TowTarget = -1, TowedBy = -1;
        public int TalentQueue;     // a press kept while the kart could not use it for a moment (TalentQueueTicks)
        public float HugPrevD;      // last tick's lateral offset (Group Hug edge guard)
        public float TowCap;
        public readonly KartBody B = new();
    }

    private RallyTrackModel _m = null!;
    private RallyObstacles _obs = RallyObstacles.Empty;
    /// <summary>The solid roadside props of this race (trunks, posts, snowmen, present piles).</summary>
    public RallyObstacles Obstacles => _obs;
    private RallyTunnelRock _rock = RallyTunnelRock.Empty;
    /// <summary>The solid rock and masonry of the tunnels (bore walls, mouths, hill flanks).</summary>
    public RallyTunnelRock Rock => _rock;
    private RallyTrackModel[] _pieces = [];
    private int[] _giftReady = [];
    private float _t;
    private Kart[] _k = [];
    private int[] _order = [];
    private int _laps;
    private int _endTick = -1;
    private int _finishCount;
    private int _firstId = -1, _celebEnd = -1;
    private List<Placement>? _pending;
    private int _capTick;
    private bool _night, _mirrored, _sunset;
    private readonly SpatialHash _hash = new(KartContact.BroadCell);
    private readonly List<(int A, int B)> _pairs = new();
    private readonly List<(int A, int B)> _cand = new();
    private readonly List<KartContact.Contact> _contacts = new();
    private KartContact.Body[] _cb = [];
    private float[] _cbW = [];
    private float[] _cpRel = [];

    public RallyTrackModel Model => _m;
    public int Laps => _laps;
    public bool Night => _night;
    public bool Mirrored => _mirrored;

    // baked default tracks (building the racing line takes a few ms; do it once)
    private static readonly Lazy<RallyTrackModel> DefaultModel = new(() => new RallyTrackModel(ToylandCircuit.Create()));
    private static readonly Lazy<RallyTrackModel> DefaultMirror = new(() => new RallyTrackModel(ToylandCircuit.Create().Mirrored()));

    protected override void OnStart()
    {
        var o = Options;
        _laps = Math.Clamp(o.Laps, 1, 9);
        var (mir, tod) = PickVariant(o, Seed);
        _mirrored = mir; _night = tod == RallyTimeOfDay.Night; _sunset = tod == RallyTimeOfDay.Sunset;
        DuskReset();
        var chosen = o.Track ?? (o.TrackId is { } tid ? RallyTracks.Get(tid) : null);
        _m = chosen is { } t ? RallyTracks.Model(t, mir) : mir ? DefaultMirror.Value : DefaultModel.Value;
        _pieces = _m.Pieces;
        _obs = o.NoObstacles ? RallyObstacles.Empty : RallyObstacles.Of(_m);
        _rock = RallyTunnelRock.Of(_m);
        _giftReady = new int[_m.Data.Elements.Length];
        _capTick = (int)(o.RaceCapSeconds * Hz);
        _endTick = -1; _finishCount = 0; _firstId = -1; _celebEnd = -1; _pending = null;
        _cpRel = _m.CheckpointRel;

        // grid order: requested ids first, then the rest in a seeded shuffle
        var order = new List<int>();
        if (o.GridOrder != null) foreach (int id in o.GridOrder) if (Index.TryGetValue(id, out int ix) && !order.Contains(ix)) order.Add(ix);
        var rest = Enumerable.Range(0, N).Where(i => !order.Contains(i)).OrderBy(i => Trait(i, 0x51ED)).ToList();
        order.AddRange(rest);

        _k = new Kart[N];
        for (int i = 0; i < N; i++)
        {
            var car = o.Cars != null && o.Cars.TryGetValue(P[i].PlayerId, out var cid) ? RallyCars.Get(cid)
                : P[i].IsBot ? RallyCars.All[(int)(Trait(i, 0xCA2) * RallyCars.All.Count) % RallyCars.All.Count] : RallyCars.Dasher;
            var k = new Kart { Car = car, CarIndex = IndexOf(car), GridSlot = order.IndexOf(i), BumpCd = new int[N], M = _m,
                BotChoice = new sbyte[_pieces.Length], BotChoiceLap = new int[_pieces.Length] };
            var (gs, gd) = _m.GridSlot(k.GridSlot);
            var pl = _m.PositionAt(gs, gd);
            k.X = pl.X; k.Z = pl.Z; k.Y = pl.Y;
            k.Psi = MathF.Atan2(pl.Tx, -pl.Tz);
            float relBack = _m.WrapS(_m.StartS - gs);
            k.Tot = -relBack;
            k.PrevS = gs;
            k.Seg = -1;
            k.Tp = _m.Project(k.X, k.Z, -1); k.Seg = k.Tp.Seg;
            k.Place = k.StablePlace = k.CandPlace = k.GridSlot + 1;
            k.GhostTicks = Practice ? 0 : (int)(o.GhostSeconds * Hz);
            k.StuckRef = k.Tot;
            k.B.Shape = KartShapes.For(k.CarIndex);
            k.Pers = MakeTraits(i);
            _k[i] = k;
        }
        PropsInit();         // also sizes the contact bodies (karts, then the loose props)
        TalentInit();
        _order = Enumerable.Range(0, N).OrderBy(i => _k[i].GridSlot).ToArray();
        SantaInit();
        ItemsInit();
    }

    /// <summary>Surface code on the phone wire (RallyOwn.Sf): the verge is reported as deep snow (2) so older phone views keep working.</summary>
    private static int SurfaceCode(RallySurface s) => s == RallySurface.Verge ? (int)RallySurface.DeepSnow : (int)s;   // 0 road, 1 snow, 2 deepSnow, 3 ice, 4 icing, 5 boost, 7 mud, 8 slush, 9 oil, 10 jelly, 11 trail

    private static int IndexOf(RallyCar c) { for (int i = 0; i < RallyCars.All.Count; i++) if (RallyCars.All[i].Id == c.Id) return i; return 0; }

    // ---------------- public helpers ----------------

    public RallyKartInfo GetKart(int playerId)
    {
        int i = Index[playerId]; var k = _k[i];
        float fx = MathF.Sin(k.Psi), fz = -MathF.Cos(k.Psi);
        float fwd = k.Vx * fx + k.Vz * fz, lat = k.Vx * -fz + k.Vz * fx;
        bool fin = k.FinishMs >= 0;
        return new RallyKartInfo(playerId, k.X, k.Y, k.Z, k.Psi, k.Vx, k.Vz, k.Vy, MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz), fwd, lat,
            k.M.MasterS(k.Tp.S), k.Tp.D, k.Tot, k.LapsDone, k.Place, k.Grounded, k.Drifting, k.DriftTier, k.BoostTicks > 0, k.GhostTicks > 0, fin,
            fin ? k.FinishMs / 1000f : 0f, StateName(k), k.Car.Id, k.Surface, k.M.RouteId);
    }

    /// <summary>Test only: the pieces of the road (index 0 = main loop).</summary>
    public IReadOnlyList<RallyTrackModel> Pieces => _pieces;

    /// <summary>Current simulation clock of the elements (seconds).</summary>
    public float ElementClock => _t;

    /// <summary>Dev/test only: put a kart on shortcut <paramref name="routeId"/> at arc length <paramref name="s"/> (on that road), <paramref name="d"/> m right of its centre.</summary>
    public void DebugPlaceOnRoute(int playerId, string routeId, float s, float d, float speed, float headingOffset = 0f)
    {
        int i = Index[playerId]; var k = _k[i];
        var m = _pieces.First(p => p.RouteId == routeId);
        var pl = m.PositionAt(s, d);
        k.M = m;
        k.X = pl.X; k.Z = pl.Z; k.Y = pl.Y;
        k.Psi = MathF.Atan2(pl.Tx, -pl.Tz) + headingOffset;
        k.Vx = MathF.Sin(k.Psi) * speed; k.Vz = -MathF.Cos(k.Psi) * speed; k.Vy = 0; k.Om = 0; k.B.Reset();
        k.Grounded = true; k.VyG = 0; k.State = KS.Racing; k.Drifting = false;
        k.Tp = m.Project(k.X, k.Z, -1, k.Y); k.Seg = k.Tp.Seg; k.PrevS = m.MasterS(k.Tp.S);
        float rel = m.MasterRel(k.Tp.S);
        k.Tot = k.LapsDone * _m.Length + rel;
        k.NextCp = 0; while (k.NextCp < _cpRel.Length && _cpRel[k.NextCp] <= rel) k.NextCp++;
        k.StuckRef = k.Tot; k.StuckTicks = 0;
    }

    /// <summary>Dev/test only: put a kart airborne at a position (it falls or lands by the normal rules).</summary>
    public void DebugLaunch(int playerId, float x, float y, float z, float vx, float vy, float vz)
    {
        int i = Index[playerId]; var k = _k[i];
        k.X = x; k.Y = y; k.Z = z; k.Vx = vx; k.Vz = vz; k.Vy = vy; k.Grounded = false; k.State = KS.Racing; k.AirTicks = 0;
        k.Psi = MathF.Atan2(vx, -vz);
    }

    /// <summary>Hook for items and boosts (step 4): boost the kart for <paramref name="seconds"/> at strength 0..1.</summary>
    public void ApplyBoost(int playerId, float seconds, float strength)
    {
        if (Index.TryGetValue(playerId, out int i)) Boost(_k[i], seconds, strength);
    }

    /// <summary>Hook for items (step 4): spin the kart out; it cannot steer or accelerate for <paramref name="seconds"/>.</summary>
    public void ApplySpin(int playerId, float seconds)
    {
        if (!Index.TryGetValue(playerId, out int i)) return;
        var k = _k[i];
        if (k.State != KS.Racing) return;
        k.SpinTicks = (int)(seconds * Hz); k.SpinRate = k.Om >= 0 ? 9f : -9f;
        if (k.Drifting) EndDrift(i, false);
        Haptic(i, Haptics.Hit, 0.8f);
    }

    /// <summary>Item slot `slot` (0 = button C, 1 = button E) pressed (JingleRally.Items.cs).</summary>
    protected virtual void OnItemPressed(int i, int slot) => UseItemSlot(i, slot);
    /// <summary>Talent button (D) pressed: JingleRally.Talents.cs.</summary>
    protected virtual void OnTalentPressed(int i) => UseTalent(i);

    /// <summary>Dev/test only: put a kart <paramref name="rel"/> metres past the start line, <paramref name="d"/> m right of the centre, going forward at <paramref name="speed"/>.</summary>
    public void DebugPlace(int playerId, float rel, float d, float speed, float headingOffset = 0f, bool markCheckpoints = true)
    {
        int i = Index[playerId]; var k = _k[i];
        float s = _m.WrapS(_m.StartS + rel);
        var pl = _m.PositionAt(s, d);
        k.X = pl.X; k.Z = pl.Z; k.Y = pl.Y;
        k.Psi = MathF.Atan2(pl.Tx, -pl.Tz) + headingOffset;
        k.Vx = MathF.Sin(k.Psi) * speed; k.Vz = -MathF.Cos(k.Psi) * speed; k.Vy = 0; k.Om = 0; k.B.Reset();
        k.Grounded = true; k.VyG = 0; k.State = KS.Racing; k.Drifting = false; k.M = _m;
        k.Tp = _m.Project(k.X, k.Z, -1, k.Y); k.Seg = k.Tp.Seg; k.PrevS = k.Tp.S;
        float lapBase = k.LapsDone * _m.Length;
        k.Tot = lapBase + rel;
        k.NextCp = 0; while (markCheckpoints && k.NextCp < _cpRel.Length && _cpRel[k.NextCp] <= rel) k.NextCp++;
        k.StuckRef = k.Tot; k.StuckTicks = 0;
    }

    /// <summary>Dev/test only: set a kart's ground velocity (a slide: the velocity need not follow the nose).</summary>
    public void DebugVelocity(int playerId, float vx, float vz) { var k = _k[Index[playerId]]; k.Vx = vx; k.Vz = vz; }

    /// <summary>Dev/test only: make a kart a ghost for <paramref name="ticks"/>, or solid (0).</summary>
    public void DebugGhost(int playerId, int ticks) => _k[Index[playerId]].GhostTicks = ticks;

    private string StateName(Kart k) => k.State switch
    {
        KS.Gone => "gone", KS.Falling => "falling", KS.Carried => "carried", KS.Finished => "finished",
        _ => !k.Grounded ? "air" : k.Drifting ? "drift" : "drive",
    };

    // ---------------- tick ----------------

    protected override void OnTick(PlayerInput[] inputs)
    {
        _t = TickNo * Dt;
        PropShowcase(inputs);          // dev only (RALLY_PROP_SHOW): a kart driven into the log for screenshots
        CritShowcase(inputs);          // dev only (RALLY_CRIT_SHOW): a kart driven into the snowman for screenshots
        ItemsBeforeInput(inputs);
        for (int i = 0; i < N; i++) ReadInput(i, inputs[i]);

        const int sub = 2;
        float dt = Dt / sub;
        for (int s = 0; s < sub; s++)
        {
            for (int i = 0; i < N; i++) StepKart(i, dt);
            PropsStep(dt);
            Collide();
        }
        TalentsAfterStep();
        for (int i = 0; i < N; i++) PostKart(i);
        PropsTick();
        CritterTick();
        SantaTick();
        Rank();
        ItemsTick();
        DuskTick();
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
        if (k.State == KS.Gone) { k.Steer = 0; k.Accel = false; k.Brake = k.Vx * MathF.Sin(k.Psi) - k.Vz * MathF.Cos(k.Psi) > 0.5f; return; }
        if (k.State != KS.Finished && _celebEnd < 0)
        {
            if (Pressed(i, inp, Buttons.C)) OnItemPressed(i, 0);
            if (Pressed(i, inp, Buttons.E)) OnItemPressed(i, 1);
            if (Pressed(i, inp, Buttons.D)) OnTalentPressed(i);
            else if (k.TalentQueue > 0 && --k.TalentQueue > 0 && TalentFree(k)) UseTalent(i);     // a press kept through a tumble or a fall
        }
        if (k.GhostTicks > 0) k.GhostTicks--;
        if (k.CrashCd > 0) k.CrashCd--;
        if (k.ScrapeCd > 0) k.ScrapeCd--;
        for (int j = 0; j < N; j++) if (k.BumpCd[j] > 0) k.BumpCd[j]--;
        if (k.BoostTicks > 0) { k.BoostTicks--; if (k.BoostTicks == 0) k.BoostStr = 0; }
        if (k.SpinTicks > 0) k.SpinTicks--;
        if (k.HazardCd > 0) k.HazardCd--;
        if (k.GiftCd > 0) k.GiftCd--;
        if (k.PadCd > 0) k.PadCd--;
        if (k.RingCd > 0) k.RingCd--;
        if (k.StickyTicks > 0) k.StickyTicks--;
        k.Strip.Tick();
        TalentTimers(k);

        if (k.State == KS.Finished)
        {
            // autopilot after the flag: a cool-down lap on the racing line, easing off from race pace to a relaxed cruise (it never stops: the
            // winner celebrates on the move until the results). Gas only below the cruise speed, else it rolls: no braking jolts.
            var (tx, tz) = AimOnPlan(k, 14f);
            float err = RallyTrackModel.Wrap(MathF.Atan2(tx - k.X, -(tz - k.Z)) - k.Psi);
            k.Steer = Math.Clamp(err * 1.8f, -1f, 1f);
            float v = MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz);
            k.Accel = v < (k.StateTicks < 10 * Hz ? CruiseFast : CruiseSlow); k.Brake = false;
            k.Drifting = false;
            k.StateTicks++;
            return;
        }
        if (k.State != KS.Racing) return;

        if (k.SpinTicks > 0 || k.B.Tumbling) { k.Steer = 0; k.Accel = false; k.Brake = false; }
        HugSteer(i, k);

        // drift state (decided once per tick)
        float speed = MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz);
        if (!k.Drifting)
        {
            if (k.Accel && k.Brake && MathF.Abs(k.Steer) > 0.25f && k.Grounded && speed >= DriftMinSpeed && k.SpinTicks == 0)
            {
                k.Drifting = true; k.DriftDir = k.Steer > 0 ? 1 : -1; k.DriftCharge = 0; k.DriftTier = 0;
                Haptic(i, Haptics.Tick, 0.3f, buzz: false);
            }
        }
        else
        {
            if (!k.Accel || !k.Brake) EndDrift(i, true);
            else if (speed < DriftEndSpeed || !k.Grounded) EndDrift(i, false);
            else
            {
                float sIn = k.Steer * k.DriftDir;
                k.DriftCharge += Dt * k.Car.DriftCharge * (0.6f + 0.4f * (0.5f + 0.5f * sIn));
                int tier = k.DriftCharge >= DriftTierSeconds[2] ? 3 : k.DriftCharge >= DriftTierSeconds[1] ? 2 : k.DriftCharge >= DriftTierSeconds[0] ? 1 : 0;
                if (tier > k.DriftTier) { k.DriftTier = tier; Haptic(i, Haptics.Drift, 0.25f + 0.25f * tier); }
            }
        }
    }

    private void EndDrift(int i, bool boost)
    {
        var k = _k[i];
        if (!k.Drifting) return;
        int tier = k.DriftTier;
        k.Drifting = false; k.DriftCharge = 0; k.DriftTier = 0;
        // straighten: the velocity swings round to the nose
        float sp = MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz);
        if (k.Grounded) { k.Vx = MathF.Sin(k.Psi) * sp * 0.985f; k.Vz = -MathF.Cos(k.Psi) * sp * 0.985f; }
        if (boost && tier > 0)
        {
            Boost(k, DriftBoostSeconds[tier - 1], DriftBoostStrength[tier - 1]);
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

    private void StepKart(int i, float dt)
    {
        var k = _k[i];
        switch (k.State)
        {
            case KS.Racing:
            case KS.Finished:
            case KS.Gone:
                if (k.B.Tumbling) StepTumble(i, k, dt);
                else StepDriving(i, k, dt);
                break;
            case KS.Falling:
                k.Vy -= Gravity * dt; k.Y += k.Vy * dt;
                // a kart that hits the far wall of a gap below its lip drops down the wall: it never slides on under the road beyond (the user
                // saw a fallen kart "drive underground")
                if (UnderARoad(k, k.X + k.Vx * dt, k.Z + k.Vz * dt)) { k.Vx = 0f; k.Vz = 0f; }
                k.X += k.Vx * dt; k.Z += k.Vz * dt;
                k.Vx *= 1f - 0.5f * dt; k.Vz *= 1f - 0.5f * dt;
                if (k.B.Tumbling) { k.B.EndTumble(); }
                k.B.AirStep(this, i, k.X, k.Y, k.Z, k.Psi, 0f, k.Vy, dt, false);
                break;
            case KS.Carried:
                k.B.Settle(0.2f);           // the elf holds the kart level at once (not nose down from the fall for half the trip)
                break;
        }
    }

    private void StepDriving(int i, Kart k, float dt)
    {
        var car = k.Car;
        var m = k.M;
        var tp = m.Project(k.X, k.Z, k.Seg);
        k.Seg = tp.Seg; k.Tp = tp;
        float vx0 = k.Vx, vz0 = k.Vz, vyG0 = k.VyG;
        bool wasGrounded = k.Grounded;

        float fx = MathF.Sin(k.Psi), fz = -MathF.Cos(k.Psi), rx = -fz, rz = fx;
        float vf = k.Vx * fx + k.Vz * fz, vl = k.Vx * rx + k.Vz * rz;
        float speed = MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz);

        var surf = k.Grounded ? m.SurfaceAt(tp) : k.Surface;
        k.Surface = surf;
        float ignore = car.Ignore;
        float capMul = RallyTrackModel.SurfaceCap(surf);
        float gripS = RallyTrackModel.SurfaceGrip(surf);
        if (surf is RallySurface.Snow or RallySurface.DeepSnow) { capMul = 1f - (1f - capMul) * (1f - ignore); gripS = 1f - (1f - gripS) * (1f - 0.5f * ignore); }
        if (surf == RallySurface.Verge) { capMul = 1f - (1f - capMul) * (1f - 0.5f * ignore); gripS = 1f - (1f - gripS) * (1f - 0.25f * ignore); }
        if (surf is RallySurface.Mud or RallySurface.Slush or RallySurface.Jelly or RallySurface.Trail) { capMul = 1f - (1f - capMul) * (1f - 0.5f * ignore); gripS = 1f - (1f - gripS) * (1f - 0.25f * ignore); }
        if (surf is RallySurface.Ice or RallySurface.Icing or RallySurface.Oil) gripS *= car.RallyIceGrip;
        if (k.StickyTicks > 0) capMul *= 0.55f;
        gripS *= RinkGripAt(i, k);         // an ice rink (talent) under the kart
        if (surf == RallySurface.Boost && k.Grounded && k.BoostTicks < 20)
        {
            if (k.BoostTicks == 0 && k.State == KS.Racing) { Emit("boost", i, 0); Haptic(i, Haptics.Boost, 0.5f); }
            Boost(k, 0.9f, 0.8f);
        }

        bool boosting = k.BoostTicks > 0;
        float topBase = car.RallyTop * capMul * (boosting ? 1f + BoostTopFactor * k.BoostStr : 1f);
        float topNow = topBase * k.Strip.Cap;
        bool stripBoost = k.Strip.Boosting && !k.Brake;
        bool acc = k.Accel, br = k.Brake;
        float slope = k.Grounded ? m.RoadSlope(tp) : 0f;
        float pull = Gravity * SlopePull * slope;

        if (k.Grounded)
        {
            if (k.Drifting)
            {
                DriftStep(k, car, dt, gripS, topNow, acc, boosting || stripBoost, pull, topBase);
            }
            else
            {
                // longitudinal: braking (without the throttle) holds a boost back, so a boosted kart can still slow for a corner
                if ((acc || boosting || stripBoost) && !(br && !acc))
                {
                    float r = Math.Clamp(vf / topNow, 0f, 1f);
                    float a = vf < 0 ? car.RallyAcc * 1.2f : (car.RallyAcc + (boosting ? BoostAccel * k.BoostStr : 0f)) * (1f - r * r);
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
                // gravity along the road: uphill slows, downhill speeds up (a kart at rest does not roll away)
                if (pull != 0f) vf -= pull * dt * Math.Clamp(MathF.Abs(vf) / 2f + (acc ? 1f : 0f), 0f, 1f);
                vf = SpeedStrips.StepSpeed(k.Strip, vf, topBase, dt);
                if (vf > topNow) vf -= (vf - topNow) * MathF.Min(1f, (slope < -0.03f ? 1.3f : 2.4f) * dt);

                // yaw
                float ramp = Math.Clamp(MathF.Abs(vf) / 5f, 0f, 1f);
                float aGrip = gripS * TyreGrip * car.RallyGrip * BankFactor(k, tp);
                float yawMax = MathF.Min(car.Yaw * ramp, TurnGrip * aGrip / MathF.Max(MathF.Abs(vf), 5f));
                yawMax = MathF.Max(yawMax, 0.3f * car.Yaw * ramp);
                float target = k.SpinTicks > 0 ? k.SpinRate : k.Steer * yawMax * (vf < -0.5f ? -1f : 1f);
                k.Om += (target - k.Om) * MathF.Min(1f, YawResponse * dt);
                k.Psi += k.Om * dt;

                // lateral grip: the velocity is pulled round to the nose, no faster than the tyres allow
                float nfx = MathF.Sin(k.Psi), nfz = -MathF.Cos(k.Psi), nrx = -nfz, nrz = nfx;
                float wx = vf * fx + vl * rx, wz = vf * fz + vl * rz;       // velocity before turning (world, with updated vf)
                float nvf = wx * nfx + wz * nfz, nvl = wx * nrx + wz * nrz;
                float maxD = CornerGrip(aGrip, gripS, k.SpinTicks > 0 ? 0f : k.Om * vf) * dt;
                float dl = Math.Clamp(-nvl, -maxD, maxD);
                nvl += dl;
                nvf -= MathF.Sign(nvf) * MathF.Min(MathF.Abs(nvf), CornerScrub(MathF.Abs(dl), aGrip * dt));
                k.Vx = nfx * nvf + nrx * nvl; k.Vz = nfz * nvf + nrz * nvl;
            }
            // little drag on rough ground
            if (surf == RallySurface.DeepSnow) { float dr = 1f - 0.4f * dt; k.Vx *= dr; k.Vz *= dr; }
            else if (surf == RallySurface.Verge) { float dr = 1f - RallyVerge.Drag * (1f - 0.5f * ignore) * dt; k.Vx *= dr; k.Vz *= dr; }
            else if (RallyTrackModel.SurfaceDrag(surf) is var sd and > 0f) { float dr = 1f - sd * (1f - 0.5f * ignore) * dt; k.Vx *= dr; k.Vz *= dr; }
        }
        else
        {
            // in the air: a little steering, no grip, the nose pitches with the flight; holding the brake is a trick
            float target = k.Steer * 0.55f * car.Yaw;
            k.Om += (target - k.Om) * MathF.Min(1f, 3f * dt);
            k.Psi += k.Om * dt;
            float ad = 1f - 0.08f * dt; k.Vx *= ad; k.Vz *= ad;
            if (br && k.AirTicks > 6) k.TrickCharge = MathF.Min(1.5f, k.TrickCharge + dt);
        }
        // yaw from kart contacts (the tyres take it out)
        k.Psi += k.B.YawStep(dt, gripS * TyreGrip * car.RallyGrip, k.Grounded);

        // move
        k.X += k.Vx * dt; k.Z += k.Vz * dt;

        // walls
        var tp2 = m.Project(k.X, k.Z, k.Seg);
        k.Seg = tp2.Seg;
        if (k.Grounded || k.Y < m.GroundHeight(tp2) + 1.5f) WallCollide(i, k, m, ref tp2);
        TrunkCollide(i, k, ref tp2);
        RockCollide(i, k, ref tp2);
        ArmCollide(i, k, ref tp2);

        // ground, take-off, landing, falling
        bool hasG = m.HasGroundAt(tp2, _t);
        float gy = hasG ? m.GroundHeight(tp2) : float.NegativeInfinity;
        if (k.Grounded)
        {
            if (hasG)
            {
                float predicted = k.Y + k.VyG * dt - 0.5f * Gravity * dt * dt;
                if (gy < predicted - 0.04f && gy < k.Y - 0.02f)
                {
                    k.Grounded = false; k.Vy = k.VyG * (car.JumpLift); k.Y = predicted; k.AirTicks = 0; k.TrickCharge = 0;
                    if (k.Drifting) EndDrift(i, false);
                }
                else { k.VyG = (gy - k.Y) / dt; k.Y = gy; }
            }
            else
            {
                // driven past the land beside the verge: out of bounds, picked up and put back on the road (no fall through the snow)
                if (m.OutOfBounds(tp2) && !OtherGroundNear(k, m) && !AnotherPieceBelow(k, m)) { OutOfBoundsReset(i, k); return; }
                k.Grounded = false; k.Vy = k.VyG * car.JumpLift; k.AirTicks = 0; k.TrickCharge = 0;
                if (k.Drifting) EndDrift(i, false);
            }
        }
        if (!k.Grounded)
        {
            k.Vy -= Gravity * dt; k.Y += k.Vy * dt; k.AirTicks++;
            bool landed = false, groundBelow = false;
            if (hasG && k.Y <= gy && k.Vy <= 0.5f)
            {
                if (k.Y >= gy - 1.2f) { Land(i, k, m, tp2, gy); landed = true; }
                else if (!(groundBelow = AnotherPieceBelow(k, m))) { StartFall(i, k, tp2); return; }
            }
            if (!landed && k.Vy <= 0.5f && TryLandOnOtherPiece(i, k, ref m, ref tp2, out float gy2, out groundBelow)) { Land(i, k, m, tp2, gy2); gy = gy2; hasG = true; landed = true; }
            if (!landed)
            {
                // came down beyond the land beside the verge: out of bounds (the snow there is not the sim's ground)
                if (!hasG && k.Vy <= 0f && !groundBelow && m.OutOfBounds(tp2) && k.Y <= m.GroundHeight(tp2) && !AnotherPieceBelow(k, m)) { OutOfBoundsReset(i, k); return; }
                if (k.Y < m.BaseHeight(tp2) - 5f && !groundBelow && !AnotherPieceBelow(k, m) || k.AirTicks > 6 * Hz) { StartFall(i, k, tp2); return; }
            }
            // tunnel roof: a jump under a ceiling bumps the roof
            float roof = m.CeilingAt(tp2);
            if (roof > 0f && !landed)
            {
                float baseY = hasG ? gy : m.BaseHeight(tp2);
                float lim = baseY + roof - 1.3f;
                if (k.Y > lim) { k.Y = lim; if (k.Vy > 0f) { k.Vy = -0.25f * k.Vy; if (!k.RoofBumped) { k.RoofBumped = true; Emit("roof", i); Haptic(i, Haptics.Bump, 0.5f); } } }
            }
        }
        k.Tp = tp2;
        if (k.B.Tumbling) return;      // landed badly
        float ex = k.X, ez = k.Z;
        ApplyElements(i, k, m, tp2, dt);
        // a conveyor (or a disc, a platform) carries the kart after the collisions: it may not carry it into the tunnel rock
        if ((k.X != ex || k.Z != ez) && _rock.Near(k.X, k.Z).Length > 0)
        {
            var tp3 = m.Project(k.X, k.Z, k.Seg);
            float cx = k.X, cz = k.Z;
            RockCollide(i, k, ref tp3);
            if (k.X != cx || k.Z != cz) { k.Seg = tp3.Seg; k.Tp = tp3; }
        }
        BodyStep(i, k, wasGrounded, vx0, vz0, vyG0, dt);
    }

    /// <summary>The body after the planar step: suspension pose from the four wheels, step lips, two-wheel lift, tipping over; the flying attitude in the air.</summary>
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
                k.Grounded = false; k.Vy = MathF.Min(k.VyG, vyG0) + hop; k.AirTicks = 0; k.TrickCharge = 0; b.TakeOff();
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
        var k = _k[i];
        var tp = k.M.Project(x, z, k.Seg);
        if (!k.M.HasGroundAt(tp, _t)) { y = 0f; return false; }
        y = k.M.GroundHeight(tp);
        return true;
    }

    /// <summary>The kart rolls over: from here a 3D rigid body until it is back on its wheels (KartBody).</summary>
    private void StartTumble(int i, Kart k, float groundY)
    {
        if (k.Drifting) EndDrift(i, false);
        k.B.StartTumble(k.X, groundY, k.Z, k.Psi, k.Om, k.Vx, k.Grounded ? 0f : k.Vy, k.Vz);
        if (k.Grounded) k.Vy = 0f;
        k.Grounded = false; k.AirTicks = 0; k.SpinTicks = 0; k.TrickCharge = 0; k.Om = 0f;
        k.B.Origin(out k.X, out k.Y, out k.Z);
        if (k.State == KS.Racing) { Emit("flip", i); Haptic(i, Haptics.Hit, 0.9f); }
    }

    private void StepTumble(int i, Kart k, float dt)
    {
        var b = k.B;
        int r = b.TumbleStep(this, i, ref k.Vx, ref k.Vy, ref k.Vz, dt, out bool righting);
        b.Origin(out k.X, out k.Y, out k.Z);
        k.Psi = b.TPsi;
        var m = k.M;
        var tp = m.Project(k.X, k.Z, k.Seg);
        k.Seg = tp.Seg; k.Tp = tp;
        if (righting && k.State == KS.Racing) Emit("righting", i);
        bool hasG = m.HasGroundAt(tp, _t);
        if (!hasG && k.State == KS.Racing && m.OutOfBounds(tp) && k.Y <= m.GroundHeight(tp) + 0.3f && !OtherGroundNear(k, m)) { b.Tumbling = false; OutOfBoundsReset(i, k); return; }
        if (r == 2 || !hasG && k.Y < m.BaseHeight(tp) - 4f)
        {
            if (k.State == KS.Racing) { b.Tumbling = false; StartFall(i, k, tp); return; }
        }
        // walls (an old walled track): keep the body inside, the centre of mass moves with the kart
        if (hasG && k.Y < m.GroundHeight(tp) + 1.5f)
        {
            float ox = k.X, oz = k.Z, opsi = k.Psi;
            WallCollide(i, k, m, ref tp);
            b.Cx += k.X - ox; b.Cz += k.Z - oz; k.Psi = opsi;
        }
        {
            float ox = k.X, oz = k.Z, opsi = k.Psi;
            TrunkCollide(i, k, ref tp);
            RockCollide(i, k, ref tp);
            ArmCollide(i, k, ref tp);
            b.Cx += k.X - ox; b.Cz += k.Z - oz; k.Psi = opsi;
        }
        if (r == 1)
        {
            // back on its wheels: drive on
            b.EndTumble();
            k.Grounded = true; k.Vy = 0f; k.VyG = 0f; k.AirTicks = 0; k.Om = 0f;
            if (hasG) k.Y = m.GroundHeight(tp);
            if (k.State == KS.Racing) Emit("upright", i);
        }
    }

    /// <summary>Banked bends matter a little: turning into a road that rises on the outside gives more lateral grip, turning the other way less.</summary>
    private static float BankFactor(Kart k, in TrackPos tp)
    {
        if (MathF.Abs(k.Steer) < 0.1f && MathF.Abs(k.Om) < 0.2f) return 1f;
        float turn = MathF.Abs(k.Steer) >= 0.1f ? MathF.Sign(k.Steer) : MathF.Sign(k.Om);
        return 1f + Math.Clamp(-turn * tp.Bank * BankGrip, -0.2f, 0.25f);
    }

    /// <summary>True when some other road piece has ground under the kart (so a drop below the road it left is no fall yet).</summary>
    private bool AnotherPieceBelow(Kart k, RallyTrackModel cur)
    {
        if (_pieces.Length < 2) return false;
        foreach (var p in _pieces)
        {
            if (p == cur) continue;
            var tp = p.Project(k.X, k.Z, -1, k.Y);
            if (tp.Dist > p.MaxVerge + 2f || !p.HasGroundAt(tp, _t)) continue;
            if (p.GroundHeight(tp) < k.Y) return true;
        }
        return false;
    }

    /// <summary>A kart in the air may come down on another piece of the road: a shortcut, the main road, the road below. Karts stay on the piece they were on unless they jump or fall.</summary>
    private bool TryLandOnOtherPiece(int i, Kart k, ref RallyTrackModel m, ref TrackPos tp, out float gy, out bool groundBelow)
    {
        gy = 0; groundBelow = false;
        if (_pieces.Length < 2) return false;
        foreach (var p in _pieces)
        {
            if (p == m) continue;
            var tpo = p.Project(k.X, k.Z, -1, k.Y);
            if (tpo.Dist > p.MaxVerge + 2f || !p.HasGroundAt(tpo, _t)) continue;
            float g = p.GroundHeight(tpo);
            if (g < k.Y) groundBelow = true;
            if (k.Y <= g && k.Y >= g - StepUp && k.Vy <= 0.5f)
            {
                SwitchPiece(i, k, p, tpo, false);
                m = p; tp = tpo; gy = g;
                return true;
            }
        }
        return false;
    }

    /// <summary>Moves the kart onto another road piece: its projection, segment hint and progress anchor now belong to the new piece.</summary>
    private void SwitchPiece(int i, Kart k, RallyTrackModel to, in TrackPos tp, bool keepAnchor)
    {
        k.M = to; k.Seg = tp.Seg; k.Tp = tp; k.B.GroundChanged();
        k.PrevS = to.MasterS(tp.S);
        if (k.State == KS.Racing) Emit("route", i, to.PieceIndex);
    }

    private void Land(int i, Kart k, RallyTrackModel m, in TrackPos tp, float gy)
    {
        float impact = -k.Vy;
        float airS = k.AirTicks * Dt / 2f;       // AirTicks counts substeps
        k.Y = gy; k.Grounded = true;
        float slope = m.Slope(tp);
        float v = MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz);
        k.VyG = slope * v;
        k.Vy = 0;
        if (airS > 0.3f)
        {
            Emit("jump", i, R2(airS));
            float flightAngle = MathF.Atan2(-impact, MathF.Max(v, 1f));
            bool flat = MathF.Abs(MathF.Atan(slope) - flightAngle) < 0.3f && impact < 12f;
            if (flat && airS > 0.45f && k.TrickCharge >= TrickMinSeconds)
            {
                Boost(k, 1.1f, 0.85f);
                Emit("trick", i, R2(k.TrickCharge));
                Emit("boost", i, 0);
                Haptic(i, Haptics.Boost, 0.7f);
            }
            else if (flat && airS > 0.45f)
            {
                Boost(k, 0.7f, 0.5f);
                Emit("boost", i, 0);
                Haptic(i, Haptics.Land, 0.6f);
            }
            else Haptic(i, Haptics.Land, Math.Clamp(impact / 14f, 0.3f, 1f));
            if (impact > 18f)
            {
                Emit("landHard", i, R2(impact));
                float lose = Math.Clamp((impact - 18f) * 0.02f, 0f, 0.3f);
                k.Vx *= 1f - lose; k.Vz *= 1f - lose;
            }
        }
        k.AirTicks = 0; k.TrickCharge = 0; k.RoofBumped = false;
        if (k.B.Land(this, i, k.X, k.Y, k.Z, k.Psi, MathF.Max(0f, impact + k.VyG))) StartTumble(i, k, gy);     // came down on its side or roof
    }

    /// <summary>True when (x, z) lies under the drivable ground of a road piece, less than 8 m below it (inside the road's slab or the embankment
    /// under it; deeper is open air under a bridge): a falling kart may not move there.</summary>
    private bool UnderARoad(Kart k, float x, float z)
    {
        foreach (var p in _pieces)
        {
            var tp = p == k.M ? p.Project(x, z, k.Seg) : p.Project(x, z, -1, k.Y);
            if (tp.Dist > MathF.Abs(tp.D) + 0.5f || !p.HasGroundAt(tp, _t)) continue;      // past the end of an open road
            float gy = p.GroundHeight(tp);
            if (k.Y < gy - 0.2f && k.Y > gy - 8f) return true;
        }
        return false;
    }

    /// <summary>True when another road piece has ground under the kart at about its height (a kart leaving one piece's ground beside another's drives on).</summary>
    private bool OtherGroundNear(Kart k, RallyTrackModel cur)
    {
        if (_pieces.Length < 2) return false;
        foreach (var p in _pieces)
        {
            if (p == cur) continue;
            var tp = p.Project(k.X, k.Z, -1, k.Y);
            if (tp.Dist > p.MaxVerge + 2f || !p.HasGroundAt(tp, _t)) continue;
            if (MathF.Abs(p.GroundHeight(tp) - k.Y) <= StepUp + 0.3f) return true;
        }
        return false;
    }

    /// <summary>Out of bounds (past the land beside a verge, <see cref="RallyTrackModel.OutOfBounds"/>): an elf picks the kart up where it is and
    /// carries it back to the road at once (the "fell" event with V = 1); no fall through the snow first.</summary>
    private void OutOfBoundsReset(int i, Kart k)
    {
        StartFall(i, k, k.Tp, outOfBounds: true);
        StartCarry(i, k);
    }

    private void StartFall(int i, Kart k, in TrackPos tp, bool outOfBounds = false)
    {
        k.State = KS.Falling; k.StateTicks = 0;
        k.Drifting = false; k.DriftCharge = 0; k.DriftTier = 0;
        k.Grounded = false; k.BoostTicks = 0; k.BoostStr = 0; k.SpinTicks = 0; k.TrickCharge = 0; k.Strip.Clear();
        k.FromX = k.X; k.FromY = k.Y; k.FromZ = k.Z;
        Emit("fell", i, outOfBounds ? 1f : null);
        Haptic(i, Haptics.Hit, 0.6f);
        if (k.Vy > 0) k.Vy = 0;
    }

    private void StartCarry(int i, Kart k)
    {
        float L = _m.Length, newTot;
        float s, d;
        var target = _m;
        if (k.Tot < 0)
        {
            (s, d) = _m.GridSlot(k.GridSlot);
            newTot = -_m.WrapS(_m.StartS - s);
        }
        else
        {
            float relLap = MathF.Max(0f, k.Tot - k.LapsDone * L);
            if (k.M != _m && k.M.RespawnOrNull(relLap) is { } own)
            {
                target = k.M; (s, d) = own;
                newTot = k.LapsDone * L + k.M.RespawnRelFor(relLap);
            }
            else
            {
                // a shortcut kart that fell before the first respawn of its road goes back to the last one before the fork
                float lim = k.M != _m ? MathF.Min(relLap, k.M.FromRel - 0.01f) : relLap;
                (s, d) = _m.RespawnFor(lim);
                newTot = k.LapsDone * L + _m.RespawnRelFor(lim);
            }
        }
        var pl = target.PositionAt(s, d);
        k.ToM = target;
        k.ToX = pl.X; k.ToZ = pl.Z; k.ToY = pl.Y; k.ToPsi = MathF.Atan2(pl.Tx, -pl.Tz);
        k.Tot = newTot; k.PrevS = target.MasterS(s);
        k.State = KS.Carried; k.StateTicks = 0;
        k.Vx = k.Vz = k.Vy = 0; k.Om = 0;
    }

    private void FinishCarry(int i, Kart k)
    {
        // a kart that had finished (or any kart once the race is decided) goes back to its cool-down cruise, not to racing
        k.State = k.FinishMs >= 0 || _celebEnd >= 0 ? KS.Finished : KS.Racing; k.StateTicks = 0;
        k.X = k.ToX; k.Z = k.ToZ; k.Y = k.ToY; k.Psi = k.ToPsi;
        k.Vx = k.Vz = k.Vy = 0; k.Om = 0; k.Grounded = true; k.VyG = 0; k.AirTicks = 0; k.B.Reset();
        k.M = k.ToM ?? _m;
        k.Tp = k.M.Project(k.X, k.Z, -1, k.Y); k.Seg = k.Tp.Seg; k.PrevS = k.M.MasterS(k.Tp.S);
        k.GhostTicks = Math.Max(k.GhostTicks, RespawnGhostTicks);
        k.StuckTicks = 0; k.StuckRef = k.Tot; k.HazardCd = 0; k.StickyTicks = 0; k.Strip.Clear();
        Emit("respawn", i);
        Haptic(i, Haptics.Tap, 0.5f);
    }

    private void DriftStep(Kart k, RallyCar car, float dt, float gripS, float topNow, bool acc, bool boosting, float pull, float topBase)
    {
        float vx = k.Vx, vz = k.Vz;
        float v = MathF.Sqrt(vx * vx + vz * vz);
        float psiV = v > 1f ? MathF.Atan2(vx, -vz) : k.Psi;
        int dir = k.DriftDir;
        float sIn = k.Steer * dir;
        float kf = 0.75f + 0.45f * sIn;                              // 0.3 (wide) .. 1.2 (tight)
        float aDrift = (0.5f + 0.5f * gripS) * TyreGrip * car.RallyGrip;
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
            v += MathF.Max(0f, (car.RallyAcc + (boosting ? BoostAccel * k.BoostStr : 0f)) * 0.8f * (1f - r * r)) * dt;
        }
        v -= 1.2f * dt + pull * dt;
        v = SpeedStrips.StepSpeed(k.Strip, v, topBase * 0.97f, dt);
        if (v > topD) v -= (v - topD) * MathF.Min(1f, 2.4f * dt);
        v = MathF.Max(v, 0f);
        k.Vx = MathF.Sin(psiV) * v; k.Vz = -MathF.Cos(psiV) * v;
    }

    private void WallCollide(int i, Kart k, RallyTrackModel m, ref TrackPos tp)
    {
        if (k.OnBank > 0) k.OnBank--;
        if (k.OnTrunk > 0) k.OnTrunk--;
        var (lo, hi) = m.WallLimits(tp);
        float r = KartRadius;
        // a tunnel: the bore's lining stands at the road edge, a wall from both sides (a kart that was outside it, beside a mouth or on a
        // shortcut that leaves through the side of one, is kept out)
        if (_rock.Bores.Length > 0 && MathF.Abs(tp.D) < tp.Half + RallyTunnelRock.BoreReach && _rock.InBore(m.PieceIndex, tp.S))
        {
            if (k.M != m || MathF.Abs(k.Tp.D) <= k.Tp.Half) { lo = MathF.Max(lo, -tp.Half); hi = MathF.Min(hi, tp.Half); }
            else if (MathF.Abs(tp.D) < tp.Half + r)
            {
                float sg = MathF.Sign(k.Tp.D), want = sg * (tp.Half + r), push = want - tp.D;
                if (push * sg > 0f)
                {
                    float px = tp.Nx * sg, pz = tp.Nz * sg;
                    k.X += tp.Nx * push; k.Z += tp.Nz * push; tp.D = want;
                    WallResponse(i, k, px, pz);
                }
                return;
            }
        }
        float pen = 0, nx = 0, nz = 0;
        if (tp.D > hi - r) { pen = tp.D - (hi - r); nx = -tp.Nx; nz = -tp.Nz; }          // pushed back to the left
        else if (tp.D < lo + r) { pen = (lo + r) - tp.D; nx = tp.Nx; nz = tp.Nz; }       // pushed back to the right
        if (pen <= 0) return;
        k.X += nx * pen; k.Z += nz * pen;
        tp.D += (nx * tp.Nx + nz * tp.Nz) * pen;
        WallResponse(i, k, nx, nz);
        bool bank = MathF.Abs(tp.D) > tp.Half && m.EdgeAt(tp, tp.D > 0) == RallyEdge.Verge && m.BankAt(tp.Seg, tp.D > 0 ? 1 : -1);
        if (bank) k.OnBank = PinTicks;
        if (k.Grounded && k.Accel && !k.Brake && (bank || Pressed(k)) && !(k.OnTrunk > 0 && Pressed(k))) LeadAlong(k, tp, nx, nz, false);
    }

    /// <summary>How fast (rad per contact, 120 a second) a snow bank, or the rock beside a tunnel's mouth, turns the nose of a kart that drives into it.</summary>
    public const float BankTurnStep = 0.016f;

    /// <summary>The snow bank at the end of the land beside the road (<see cref="RallyLand"/>) leads a kart along itself: while it is driven into, the nose
    /// is turned toward the way along the bank it already points to (the way of the race when it is square on). Without it a kart held against the
    /// bank on the gas ground to a stop, and at no speed it cannot steer out. The rock beside a tunnel's mouth (<paramref name="rock"/>), square to the
    /// land that runs up to it, leads toward the road the same way.</summary>
    private static void LeadAlong(Kart k, in TrackPos tp, float nx, float nz, bool rock)
    {
        float fx = MathF.Sin(k.Psi), fz = -MathF.Cos(k.Psi);
        if (fx * nx + fz * nz > -0.03f) return;                    // already along it (or away from it)
        float sg = fx * tp.Tx + fz * tp.Tz < -0.1f ? -1f : 1f, wx = tp.Tx * sg, wz = tp.Tz * sg;
        if (rock)
        {
            // along the face: toward the road where it runs across the land, else the way the nose points
            float ax = -nz, az = nx, inward = -(ax * tp.Nx + az * tp.Nz) * MathF.Sign(tp.D);
            float side = MathF.Abs(tp.D) > tp.Half && MathF.Abs(inward) > 0.3f ? inward : ax * wx + az * wz;
            wx = side < 0f ? -ax : ax; wz = side < 0f ? -az : az;
        }
        float da = RallyTrackModel.Wrap(MathF.Atan2(wx, -wz) - k.Psi);
        k.Psi += Math.Clamp(da, -BankTurnStep, BankTurnStep);
    }

    /// <summary>A kart pushed out of a wall or a trunk along (nx, nz): bounce off it (restitution 0.2), scrub the speed along it, swing the nose,
    /// end a drift on a hard hit; a crash (event, hit haptic) from 9 m/s into it, a bump haptic from 2.5 m/s.</summary>
    private void WallResponse(int i, Kart k, float nx, float nz)
    {
        float vn = k.Vx * nx + k.Vz * nz;          // negative = moving into the wall
        if (vn >= 0) return;
        float into = -vn;
        k.Vx -= nx * vn * (1f + 0.2f); k.Vz -= nz * vn * (1f + 0.2f);
        // scrub the along-wall speed
        float tx = -nz, tz = nx;
        float vt = k.Vx * tx + k.Vz * tz;
        float loss = MathF.Min(0.4f, 0.02f * into + 0.004f);
        k.Vx -= tx * vt * loss; k.Vz -= tz * vt * loss;
        // swing the nose along the wall, towards the way the kart now moves (a quarter of the angle for a glancing hit); smooth in the angle and
        // none for a square hit either way (bounced straight back: sin 2a is 0 at 0, 90 and 180 degrees), so no hit is a knife edge
        float heading = MathF.Atan2(k.Vx, -k.Vz);
        if (into > 1.5f && !k.Drifting)
            k.Psi += 0.125f * MathF.Sin(2f * RallyTrackModel.Wrap(heading - k.Psi));
        if (into > 5f && k.Drifting) EndDrift(i, false);
        if (into >= 9f && k.CrashCd == 0 && k.State == KS.Racing)
        {
            k.CrashCd = 40;
            Emit("crash", i, R2(into));
            Haptic(i, Haptics.Hit, Math.Clamp(into / 16f, 0.4f, 1f));
        }
        else if (into >= 2.5f && k.ScrapeCd == 0)
        {
            k.ScrapeCd = 14;
            Haptic(i, Haptics.Bump, Math.Clamp(into / 12f, 0.15f, 0.6f));
        }
    }

    /// <summary>The kart's footprint (a rounded box) against the trunks and posts around it (<see cref="RallyObstacles"/>): pushed out along the
    /// contact normal and bounced like off a wall (<see cref="WallResponse"/>). A kart above a collider's top (a jump over a canopy) passes.</summary>
    private void TrunkCollide(int i, Kart k, ref TrackPos tp)
    {
        var near = _obs.Near(k.X, k.Z);
        if (near.Length == 0) return;
        var items = _obs.Items;
        foreach (int n in near)
        {
            ref readonly var o = ref items[n];
            if (k.Y < o.Y - RallyObstacles.BelowReach || k.Y > o.Top) continue;
            float dx = k.X - o.X, dz = k.Z - o.Z, br = o.R + k.B.Shape.Bound;
            if (dx * dx + dz * dz >= br * br) continue;
            var kb = KartContact.Body.Kart(k.B.Shape, 1f, k.X, k.Z, k.Psi, 0f, 0f, 0f);
            var ob = KartContact.Body.Circle(o.R, 1f, o.X, o.Z, 0f, 0f);
            if (!KartContact.Manifold(kb, ob, out float nx, out float nz, out float depth, out _, out _)) continue;
            k.X += nx * depth; k.Z += nz * depth;
            tp.D += (nx * tp.Nx + nz * tp.Nz) * depth;
            WallResponse(i, k, nx, nz);
            LeadAround(k, tp, nx, nz);
        }
    }

    /// <summary>How fast (rad per contact, 120 a second) a trunk turns the nose of a kart pressed against it, and the speed (m/s) it does so below.</summary>
    public const float TrunkTurnStep = 0.03f, TrunkTurnSpeed = 4f;
    /// <summary>For how many substeps (120 a second) a touch of the bank or of a trunk counts: a kart wedged between the two touches them in turn, and
    /// the trunk decides there (toward the road).</summary>
    public const int PinTicks = 30;

    /// <summary>Slow enough that a kart in contact is held there, not glancing off.</summary>
    private static bool Pressed(Kart k) => k.Vx * k.Vx + k.Vz * k.Vz < TrunkTurnSpeed * TrunkTurnSpeed;

    /// <summary>A kart pressed against a trunk on the gas turns its nose around it: toward the road where the tree stands against the snow bank, else to the side it is steered to, else the side the nose already
    /// points to, else toward the road. Without it a kart that met a tree square on stood there until it was reversed, because at no speed it cannot
    /// steer. The hit itself (above <see cref="TrunkTurnSpeed"/>) is unchanged.</summary>
    private static void LeadAround(Kart k, in TrackPos tp, float nx, float nz)
    {
        if (!k.Grounded || !k.Accel || k.Brake || !Pressed(k)) return;
        float fx = MathF.Sin(k.Psi), fz = -MathF.Cos(k.Psi);
        if (fx * nx + fz * nz > 0.3f) return;       // the trunk is behind it
        k.OnTrunk = PinTicks;
        if (k.OnBank == 0 && fx * nx + fz * nz > -0.03f) return;      // already past it (in the corner with the bank: along it may still be into the bank)
        float ax = nz, az = -nx, side = fx * ax + fz * az;         // (ax, az) is to the kart's right when it faces the trunk
        float sg = k.OnBank > 0 ? ((ax * tp.Nx + az * tp.Nz) * tp.D > 0f ? -1f : 1f) : MathF.Abs(k.Steer) > 0.15f ? MathF.Sign(k.Steer) : MathF.Abs(side) > 0.05f ? MathF.Sign(side) : (ax * tp.Nx + az * tp.Nz) * tp.D > 0f ? -1f : 1f;
        float da = RallyTrackModel.Wrap(MathF.Atan2(ax * sg, -az * sg) - k.Psi);
        if (MathF.Abs(da) > 2.4f) da = fx * nz - fz * nx > 0f ? 1f : -1f;    // the nose points the wrong way: round by the free side, never a toss-up at 180 degrees
        k.Psi += Math.Clamp(da, -TrunkTurnStep, TrunkTurnStep);
    }

    /// <summary>The kart's footprint against the tunnel rock around it (<see cref="RallyTunnelRock"/>: headwalls, wing walls, rock faces and
    /// skirts, hill flanks): pushed out along the contact normal and bounced like off a wall (<see cref="WallResponse"/>).</summary>
    private void RockCollide(int i, Kart k, ref TrackPos tp)
    {
        var near = _rock.Near(k.X, k.Z);
        if (near.Length == 0) return;
        var items = _rock.Items;
        // a few passes: in a corner (two faces, a face and the bore's edge) one push can leave the kart in the other block
        for (int pass = 0; pass < RallyTunnelRock.Passes; pass++)
        {
            bool any = false;
            foreach (int n in near)
            {
                ref readonly var o = ref items[n];
                if (k.Y < o.Y0 - RallyTunnelRock.BelowReach || k.Y > o.Top) continue;
                float dx = k.X - o.X, dz = k.Z - o.Z, br = RallyTunnelRock.Bound(o) + k.B.Shape.Bound;
                if (dx * dx + dz * dz >= br * br) continue;
                var kb = KartContact.Body.Kart(k.B.Shape, 1f, k.X, k.Z, k.Psi, 0f, 0f, 0f);
                var ob = RallyTunnelRock.Body(o);
                if (!KartContact.Manifold(kb, ob, out float nx, out float nz, out float depth, out _, out _)) continue;
                k.X += nx * depth; k.Z += nz * depth;
                tp.D += (nx * tp.Nx + nz * tp.Nz) * depth;
                WallResponse(i, k, nx, nz);
                if (k.Grounded && k.Accel && !k.Brake && (MathF.Abs(tp.D) > tp.Half || Pressed(k))) LeadAlong(k, tp, nx, nz, true);
                any = true;
            }
            if (!any) break;
        }
    }

    // ---------------- kart against kart ----------------

    private void Collide()
    {
        _hash.Clear();
        for (int i = 0; i < N; i++)
        {
            var k = _k[i];
            if (k.State is KS.Racing or KS.Finished) _hash.Insert(i, new Vector2(k.X, k.Z));
        }
        _hash.Pairs(_pairs);
        _cand.Clear();
        foreach (var (a, b) in _pairs)
        {
            var ka = _k[a]; var kb = _k[b];
            if (ka.GhostTicks > 0 || kb.GhostTicks > 0 || ka.State != KS.Racing || kb.State != KS.Racing) continue;
            if (MathF.Abs(ka.Y - kb.Y) > 1.5f) continue;
            _cand.Add((a, b));
        }
        PropPairs();         // karts against the loose props, awake props against the others (bodies N..)
        if (_cand.Count == 0 && _propCand.Count == 0) return;
        _allPairs.Clear(); _allPairs.AddRange(_cand); _allPairs.AddRange(_propCand);
        // rigid bodies in the ground plane (rounded boxes of the car footprints), solved together
        for (int i = 0; i < N; i++)
        {
            var k = _k[i];
            float w = k.B.Tumbling ? -k.B.Wy : k.Om + k.B.Yk;
            _cbW[i] = w;
            _cb[i] = KartContact.Body.Kart(k.B.Shape, k.Car.Weight_, k.X, k.Z, k.Psi, k.Vx, k.Vz, w);
        }
        var cb = _cb.AsSpan(0, N + _slots);
        KartContact.Solve(cb, _allPairs, _contacts);
        for (int it = 0; it < KartContact.PositionIterations; it++)
            if (KartContact.Project(cb, _allPairs) < KartContact.PositionTarget) break;
        PropsAfterSolve(cb);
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
            else
            {
                k.Om = k.B.AddContactYaw(k.Om, b.W - _cbW[i]);
                if (b.Jx != 0f || b.Jz != 0f) k.B.Kick(dvx, dvz, k.Psi, k.Grounded);
            }
            // the push may not carry a kart through a wall: clamp again
            if ((dx != 0f || dz != 0f) && !k.B.Tumbling)
            {
                var tp = k.M.Project(k.X, k.Z, k.Seg);
                k.Seg = tp.Seg;
                if (k.Grounded || k.Y < k.M.GroundHeight(tp) + 1.5f) WallCollide(i, k, k.M, ref tp);
                TrunkCollide(i, k, ref tp);
                RockCollide(i, k, ref tp);
                ArmCollide(i, k, ref tp);
                k.Tp = tp;
            }
        }
        foreach (var c in _contacts)
        {
            if (c.A >= N || c.B >= N) { PropContact(c); continue; }
            float closing = c.Closing;
            TalentContact(c);
            if (R2(closing) <= 3.5f) continue;     // "bump" V = closing speed, more than 3.5 m/s
            int ia = c.A, ib = c.B;
            var ka = _k[ia]; var kb = _k[ib];
            float ma = ka.Car.Weight_, mb = kb.Car.Weight_, inv = 1f / (ma + mb);
            if (ka.BumpCd[ib] == 0)
            {
                ka.BumpCd[ib] = kb.BumpCd[ia] = 30;
                // the call is about the kart that got the worst of it: the lighter one
                int hit = ma <= mb ? ia : ib;
                Emit("bump", hit, R2(closing));
                float str = Math.Clamp(closing / 14f, 0.2f, 1f);
                Haptic(ia, Haptics.Bump, str * (mb * inv) * 1.4f);
                Haptic(ib, Haptics.Bump, str * (ma * inv) * 1.4f);
            }
            if (ka.Drifting && closing > 8f) EndDrift(ia, false);
            if (kb.Drifting && closing > 8f) EndDrift(ib, false);
            // a violent hit: the lighter kart rides up over the other's wheel and leaves the ground
            if (closing > KartBody.RideUpSpeed)
            {
                var lk = ma <= mb ? ka : kb;
                if (lk.Grounded && !lk.B.Tumbling)
                {
                    lk.Grounded = false; lk.Vy = MathF.Min(KartBody.RideUpMax, KartBody.RideUpGain * (closing - KartBody.RideUpSpeed)); lk.AirTicks = 0; lk.TrickCharge = 0;
                    lk.B.TakeOff();
                }
            }
        }
    }

    // ---------------- progress, laps, positions ----------------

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
                    k.Y = k.FromY + (k.ToY - k.FromY) * e + 3.5f * MathF.Sin(MathF.PI * t) + 1.2f * (1 - e) * 0;
                    k.Psi += RallyTrackModel.Wrap(k.ToPsi - k.Psi) * 0.1f;
                    if (k.StateTicks >= CarryTicks) FinishCarry(i, k);
                    return;
                }
            case KS.Gone:
                break;
        }

        UpdatePiece(i, k);
        var tp = k.M.Project(k.X, k.Z, k.Seg);
        k.Seg = tp.Seg; k.Tp = tp;
        float L = _m.Length;
        float sMaster = k.M.MasterS(tp.S);
        float ds = sMaster - k.PrevS;
        if (ds > L * 0.5f) ds -= L; else if (ds < -L * 0.5f) ds += L;
        // ground truth for progress: the projection may never jump along the track (a kart cannot hop to another stretch of road across a verge)
        float maxStep = 3f * MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz) * Dt + 3f;
        if (MathF.Abs(ds) > maxStep) ds = 0f;
        float prevTot = k.Tot;
        k.Tot += ds; k.PrevS = sMaster;

        float vx = k.Vx, vz = k.Vz, sp = MathF.Sqrt(vx * vx + vz * vz);
        if (sp > 4f && vx * tp.Tx + vz * tp.Tz < -0.3f * sp && k.State == KS.Racing) k.WrongWay++; else k.WrongWay = Math.Max(0, k.WrongWay - 2);

        if (k.State == KS.Racing || k.State == KS.Finished)
        {
            while (k.NextCp < _cpRel.Length && k.Tot >= k.LapsDone * L + _cpRel[k.NextCp]) k.NextCp++;
            if (k.State == KS.Racing && k.Tot >= (k.LapsDone + 1) * L && k.NextCp >= _cpRel.Length)
            {
                k.LapsDone++; k.NextCp = 0;
                Emit("lap", i, k.LapsDone);
                if (!Practice && k.LapsDone >= _laps)
                {
                    float frac = (L * _laps - prevTot) / MathF.Max(1e-4f, k.Tot - prevTot);
                    frac = Math.Clamp(frac, 0f, 1f);
                    k.FinishMs = (long)MathF.Round(((TickNo - 1 + frac) * Dt) * 1000f);
                    k.State = KS.Finished; k.StateTicks = 0; k.GhostTicks = int.MaxValue / 2;
                    k.Drifting = false; k.DriftCharge = 0; k.DriftTier = 0;
                    Emit("finish", i, ++_finishCount);
                    Haptic(i, Haptics.Bell, 0.8f);
                    if (_firstId < 0 || k.FinishMs < _k[_firstId].FinishMs) _firstId = i;     // two over the line in one tick: the earlier sub-tick time wins, as in the results
                    if (_endTick < 0)
                    {
                        _endTick = TickNo + (int)(Options.FinishCountdownSeconds * Hz);
                        Emit("lastCall", -1, Options.FinishCountdownSeconds);
                    }
                }
                else if (!Practice && k.LapsDone == _laps - 1)
                {
                    Emit("lastLap", i, k.LapsDone + 1);
                    Haptic(i, Haptics.Bell, 0.7f);
                }
            }
            // an elf collects bots that are truly wedged
            if (P[i].IsBot && k.State == KS.Racing && TickNo > 300)
            {
                if (k.Tot > k.StuckRef + 4f) { k.StuckRef = k.Tot; k.StuckTicks = 0; }
                else if (++k.StuckTicks > 12 * Hz) { k.StuckTicks = 0; StartFall(i, k, tp); }
            }
        }
        // gentle grid hold: practice lets a kart that rolled backwards past the line keep counting laps naturally
    }

    private void Rank()
    {
        // order: finished by time, then by distance (gone last)
        int n = N;
        var ord = _order;
        // insertion sort: the order changes little from tick to tick
        for (int a = 1; a < n; a++)
        {
            int x = ord[a]; int b = a - 1;
            while (b >= 0 && Better(x, ord[b])) { ord[b + 1] = ord[b]; b--; }
            ord[b + 1] = x;
        }
        for (int p = 0; p < n; p++) _k[ord[p]].Place = p + 1;

        if (Practice) return;
        // overtakes: a place gained and held for 0.75 s
        for (int i = 0; i < n; i++)
        {
            var k = _k[i];
            if (k.PassCd > 0) k.PassCd--;
            if (k.State == KS.Gone || k.State == KS.Finished) continue;
            if (k.Place != k.CandPlace) { k.CandPlace = k.Place; k.CandSince = TickNo; }
            if (TickNo - k.CandSince >= 45 && k.CandPlace != k.StablePlace)
            {
                if (k.CandPlace < k.StablePlace && TickNo > 6 * Hz && k.PassCd == 0 && k.State == KS.Racing)
                {
                    Emit("overtake", i, k.CandPlace);
                    k.PassCd = 3 * Hz;
                }
                k.StablePlace = k.CandPlace;
            }
        }
        // fill in finish places for events emitted this tick
    }

    private bool Better(int a, int b)
    {
        var ka = _k[a]; var kb = _k[b];
        int ca = Class(ka), cb = Class(kb);
        if (ca != cb) return ca < cb;
        if (ca == 0) return ka.FinishMs != kb.FinishMs ? ka.FinishMs < kb.FinishMs : a < b;
        return ka.Tot != kb.Tot ? ka.Tot > kb.Tot : a < b;
    }

    private static int Class(Kart k) => k.State == KS.Gone ? 2 : k.FinishMs >= 0 ? 0 : 1;

    // ---------------- end of the race ----------------

    protected override void CheckEnd()
    {
        if (Practice || IsFinished) return;
        if (_celebEnd >= 0) { if (TickNo >= _celebEnd) Finish(_pending!); return; }       // the victory lap is on: the results wait for it
        bool anyActive = false, allDone = true;
        int racers = 0, left = 0, last = -1;
        for (int i = 0; i < N; i++)
        {
            var k = _k[i];
            if (k.FinishMs >= 0 || k.State != KS.Gone) racers++;      // finished, or still in the race (a kart that quit before the line does not count)
            if (k.State == KS.Gone) continue;
            anyActive = true;
            if (k.FinishMs < 0) { allDone = false; left++; last = i; }
        }
        // the last one keeps everybody waiting: once every other kart (two or more in the race) is over the line, it gets LastKartSeconds
        if (racers >= 2 && left == 1 && Options.LastKartSeconds > 0f)
        {
            int cut = TickNo + (int)(Options.LastKartSeconds * Hz);
            if (_endTick < 0 || cut < _endTick)
            {
                _endTick = cut;
                Emit("lastKart", last, Options.LastKartSeconds);
            }
        }
        if (!anyActive || allDone || (_endTick >= 0 && TickNo >= _endTick) || TickNo >= _capTick) EndRace();
    }

    protected override void OnQuit(int i)
    {
        var k = _k[i];
        k.State = KS.Gone; k.Drifting = false; k.GhostTicks = int.MaxValue / 2; k.BoostTicks = 0;
        k.Steer = 0; k.Accel = false; k.Brake = true;
    }

    /// <summary>Sort key (higher is better) for the final standings: finishers by time, then by distance, quitters last.</summary>
    public static long ResultKey(bool gone, long finishMs, float distance)
    {
        long cm = (long)MathF.Round(distance * 100f);
        if (gone) return -(1L << 50) + cm;
        if (finishMs >= 0) return (1L << 50) - finishMs;
        return cm;
    }

    private void EndRace()
    {
        var keys = new long[N];
        for (int i = 0; i < N; i++) keys[i] = ResultKey(_k[i].State == KS.Gone, _k[i].FinishMs, _k[i].Tot);
        var results = Ranking.FromKeys(P, keys);
        int celeb = (int)MathF.Round(Options.CelebrateSeconds * Hz);
        bool anyone = false;
        for (int i = 0; i < N; i++) anyone |= _k[i].State != KS.Gone;
        if (celeb <= 0 || !anyone) { Finish(results); return; }
        // the race is decided: the results are fixed now, and every kart rolls into a cool-down cruise (autopilot, ghost) for the victory lap
        _pending = results; _celebEnd = TickNo + celeb;
        int w = -1;
        foreach (var r in results) if (r.Place == 1 && Index.TryGetValue(r.PlayerId, out int wi) && _k[wi].State != KS.Gone) { w = wi; break; }
        if (w >= 0 && _firstId < 0) _firstId = w;
        for (int i = 0; i < N; i++)
        {
            var k = _k[i];
            if (k.State != KS.Racing) continue;
            k.State = KS.Finished; k.StateTicks = 0; k.GhostTicks = int.MaxValue / 2;
            k.Drifting = false; k.DriftCharge = 0; k.DriftTier = 0; k.SpinTicks = 0;
        }
        Emit("win", w, Options.CelebrateSeconds);
        if (w >= 0) Haptic(w, Haptics.Win);
    }

    /// <summary>True while the victory lap runs (the race is decided, the results are not out yet).</summary>
    public bool Celebrating => _celebEnd >= 0 && !IsFinished;

    /// <summary>Place 1 of the decided race (during the victory lap or after it).</summary>
    private bool Won(int playerId) =>
        (IsFinished ? Results : _pending as IReadOnlyList<Placement>)?.Any(r => r.PlayerId == playerId && r.Place == 1) == true;

    // ---------------- snapshots ----------------

    /// <summary>Body pitch (KartBody: the suspension pose from the four wheels, the lift, the flying or tumbling attitude).</summary>
    private static float Pitch(Kart k) => k.B.Pitch;
    private static float? Opt(float v) => MathF.Abs(v) < 0.005f ? null : v;

    private int StateCode(Kart k) => k.State switch
    {
        KS.Gone => 6, KS.Finished => 5, KS.Carried => 4, KS.Falling => 3,
        _ => !k.Grounded ? 2 : k.Drifting ? 1 : 0,
    };

    public override object Snapshot()
    {
        var ks = new RallyKart[N];
        for (int i = 0; i < N; i++)
        {
            var k = _k[i];
            float sp = MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz);
            float slip = sp > 2f ? RallyTrackModel.Wrap(k.Psi - MathF.Atan2(k.Vx, -k.Vz)) : 0f;
            ks[i] = new RallyKart(P[i].PlayerId, R2(k.X), R2(k.Y), R2(k.Z), R3(k.Psi), R2(Pitch(k)), R2(sp), R2(slip), StateCode(k),
                k.Drifting ? k.DriftTier * k.DriftDir : 0, k.BoostTicks > 0 ? 1 : 0, Math.Min(k.LapsDone + 1, _laps), k.Place,
                k.FinishMs >= 0 ? R3(k.FinishMs / 1000f) : 0f, k.CarIndex, k.GhostTicks > 0 ? 1 : 0, k.M.PieceIndex, R2(k.Grounded ? 0f : k.TrickCharge), k.Strip.Code,
                Opt(R2(k.B.Roll)), k.B.Tumbling ? 1 : null, TalentFx(k), k.Paint, k.TowTicks > 0 && k.TowTarget >= 0 ? P[k.TowTarget].PlayerId : null, k.Talent, R2(k.TalentCd * Dt));
        }
        float fc = _endTick >= 0 && !IsFinished && _celebEnd < 0 ? R2(MathF.Max(0, (_endTick - TickNo) * Dt)) : -1f;
        return WithItems(new RallyFrame(TickNo, R2(TickNo * Dt), _laps, _m.Data.Id, _night, _mirrored, fc, ks, RecentEvents(), SantaFrameWire(), WinnerId, CelebLeft, DuskFrameWire(), RinkWire()) with { Lp = LooseWire(), Cr = CritKnockWire() });
    }

    /// <summary>Player id of the winner (the first kart home; -1 before anyone finished).</summary>
    public int WinnerId => _firstId >= 0 ? P[_firstId].PlayerId : -1;
    /// <summary>Seconds left of the victory lap, -1 while racing (0 once the results are out).</summary>
    private float CelebLeft => _celebEnd < 0 ? -1f : R2(MathF.Max(0, (_celebEnd - TickNo) * Dt));

    public override object? PhoneView(int playerId, bool full)
    {
        if (!Index.TryGetValue(playerId, out int i)) return null;
        var k = _k[i];
        var me = new RallyOwn(R2(k.X), R2(k.Y), R2(k.Z), R3(k.Psi), R2(k.Vx), R2(k.Vy), R2(k.Vz), R2(k.Om), k.Grounded ? 1 : 0,
            k.Drifting ? k.DriftTier * k.DriftDir : 0, R2(k.BoostTicks * Dt), SurfaceCode(k.Surface), StateCode(k), Math.Min(k.LapsDone + 1, _laps),
            k.Place, R2(k.M.MasterS(k.Tp.S)), R2(k.Tp.D), R2(k.Tp.Half), k.CarIndex, k.WrongWay > 45 ? 1 : 0, k.GhostTicks > 0 ? 1 : 0, k.M.PieceIndex, R2(k.M.Data.Sections[k.Tp.Section].Ceiling), k.Strip.Code, k.GiftCount,
            Opt(R3(k.B.Pitch)), Opt(R3(k.B.Roll)), Opt(R2(k.B.SPitchV + k.B.LPitchV)), Opt(R2(k.B.SRollV + k.B.LRollV)), Opt(R2(k.B.Yk)), k.B.Tumbling ? 1 : null,
            k.Talent, R2(k.TalentCd * Dt), k.Love > 0 ? R2(k.Love * Dt) : null, k.Soot > 0 ? R2(k.Soot * Dt) : null, TalentFx(k));
        // 12 nearest
        var cand = new List<(float D, int J)>(N);
        for (int j = 0; j < N; j++)
        {
            if (j == i) continue;
            float dx = _k[j].X - k.X, dz = _k[j].Z - k.Z;
            cand.Add((dx * dx + dz * dz, j));
        }
        cand.Sort((a, b) => a.D != b.D ? a.D.CompareTo(b.D) : a.J.CompareTo(b.J));
        int nn = Math.Min(12, cand.Count);
        // the victory lap: every phone follows the winner, so the winner's kart is always in the near list
        if (_celebEnd >= 0 && _firstId >= 0 && _firstId != i)
        {
            int at = cand.FindIndex(c => c.J == _firstId);
            if (at >= nn) { var wc = cand[at]; cand.RemoveAt(at); cand.Insert(nn - 1, wc); }
        }
        var near = new RallyNear[nn];
        for (int c = 0; c < nn; c++)
        {
            var o = _k[cand[c].J];
            near[c] = new RallyNear(P[cand[c].J].PlayerId, R2(o.X), R2(o.Y), R2(o.Z), R3(o.Psi),
                R2(MathF.Sqrt(o.Vx * o.Vx + o.Vz * o.Vz)), StateCode(o), o.CarIndex, o.GhostTicks > 0 ? 1 : 0, Opt(R2(o.B.Pitch)), Opt(R2(o.B.Roll)), TalentFx(o));
        }
        RallyFar[]? far = null;
        if (full || TickNo % 12 == 0)
        {
            far = new RallyFar[cand.Count - nn];
            for (int c = nn; c < cand.Count; c++) { var o = _k[cand[c].J]; far[c - nn] = new RallyFar(P[cand[c].J].PlayerId, R2(o.X), R2(o.Z)); }
        }
        return WithItems(i, new RallyView(me, near, far, full ? _m.Data.Id : null, full ? _laps : null, full ? _night : null, full ? _mirrored : null, full ? Seed : null, SantaPhoneWire(full, k.X, k.Z),
            _firstId >= 0 ? P[_firstId].PlayerId : null, _celebEnd >= 0 ? CelebLeft : null, DuskPhoneWire(full), RinkWire()) with { Lp = LooseWire(), Cr = CritKnockWire(k.X, k.Z, 160f) });
    }

    public override PhoneFeedback PhoneFeedback(int playerId)
    {
        if (!Index.TryGetValue(playerId, out int i)) return new PhoneFeedback("spectate");
        var k = _k[i];
        if (k.State == KS.Gone) return new PhoneFeedback("out");
        bool won = Won(playerId);
        string state = won ? "won" : k.State switch
        {
            KS.Finished => "finished",
            KS.Falling => "fell",
            KS.Carried => "respawn",
            _ => !k.Grounded ? "air" : k.Drifting ? "drift" : "drive",
        };
        float progress = Math.Clamp(k.Tot / (_laps * _m.Length), 0f, 1f);
        string hint = k.State is KS.Falling or KS.Carried ? "mg.common.respawning"
            : k.State == KS.Finished ? "mg.common.watch"
            : k.WrongWay > 45 ? "mg.rally.wrongWay" : "mg.rally.hint";
        var fb = Feedback(i, state, R2(progress), null, hint);
        float sp = MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz);
        return fb with
        {
            Level = Math.Clamp(sp / k.Car.RallyTop, 0f, 1.6f),
            Detail = [k.Place, Math.Min(k.LapsDone + 1, _laps), _laps, k.Drifting ? k.DriftTier * k.DriftDir : 0, k.BoostTicks > 0 ? 1 : 0, k.WrongWay > 45 ? 1 : 0],
        };
    }
}
