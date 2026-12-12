using System.Numerics;
using PartyElephant.Core.Contracts;

namespace PartyElephant.Core.Minigames;

/// <summary>Settings of one race, set on <see cref="JingleRally.Options"/> before <c>Start</c>.</summary>
public sealed record RallyOptions
{
    /// <summary>Laps 2..5 (setting <c>rallyLaps</c>).</summary>
    public int Laps { get; init; } = 3;
    /// <summary>Seconds the others get after the first kart finishes (0 = the race ends at once).</summary>
    public float FinishCountdownSeconds { get; init; } = 30f;
    /// <summary>Karts pass through each other this long at the start (race only).</summary>
    public float GhostSeconds { get; init; } = 5f;
    /// <summary>Hard time limit of a race in seconds.</summary>
    public float RaceCapSeconds { get; init; } = 900f;
    /// <summary>The track; null = the Toyland Circuit.</summary>
    public RallyTrack? Track { get; init; }
    /// <summary>Mirror the track left to right.</summary>
    public bool Mirrored { get; init; }
    /// <summary>Night variant (a flag in the frame for the renderers; no effect on physics).</summary>
    public bool Night { get; init; }
    /// <summary>Pick <see cref="Mirrored"/> and <see cref="Night"/> from the seed (the plan's random variants).</summary>
    public bool RandomVariant { get; init; }
    /// <summary>Player ids, pole position first. Missing players follow in a seeded order. Null = seeded order.</summary>
    public IReadOnlyList<int>? GridOrder { get; init; }
    /// <summary>Car id per player id (default: Dasher for people, a seeded car for bots).</summary>
    public IReadOnlyDictionary<int, string>? Cars { get; init; }
}

/// <summary>Public read-out of one kart (tests, TV, hooks for items and talents).</summary>
public readonly record struct RallyKartInfo(
    int PlayerId, float X, float Y, float Z, float Heading, float Vx, float Vz, float Vy, float Speed, float Forward, float Lateral,
    float S, float D, float Progress, int LapsDone, int Place, bool Grounded, bool Drifting, int DriftTier, bool Boosting,
    bool Ghost, bool Finished, float FinishSeconds, string State, string Car, RallySurface Surface);

/// <summary>TV frame of Jingle Rally. World: X right, Z down (top view, north = -Z), Y up.</summary>
/// <param name="T">Tick.</param><param name="Tm">Seconds.</param><param name="Laps">Race laps.</param>
/// <param name="Trk">Track id (the TV builds its meshes from the track JSON).</param>
/// <param name="Fc">Seconds left of the finish countdown, -1 while nobody has finished.</param>
/// <param name="K">Karts, in the order given to Start.</param>
/// <param name="Ev">Recent events: "lap" (V = laps done), "lastLap", "finish" (V = place), "overtake" (V = new place),
/// "crash" (wall, V = impact m/s), "bump" (V = closing m/s), "boost" (V = drift tier 1..3, 0 = pad or landing),
/// "fell", "respawn", "jump" (V = air time s, on landing), "landHard" (V = impact m/s), "lastCall" (V = seconds), "quit", "end".</param>
public sealed record RallyFrame(int T, float Tm, int Laps, string Trk, bool Night, bool Mir, float Fc, RallyKart[] K, FrameEvent[] Ev);

/// <param name="H">Heading in radians (0 = north/-Z, + clockwise); Pt pitch; Sp speed; Sl slip (heading minus travel direction).</param>
/// <param name="S">0 racing, 1 drifting, 2 airborne, 3 falling, 4 carried back, 5 finished, 6 gone.</param>
/// <param name="Dt">Drift tier 0..3, negative when drifting left. Bo: 1 while boosting. Lp: current lap (1-based, capped).</param>
/// <param name="Pl">Place now. Ft: finish time in seconds (0 = not finished). Car: index into RallyCars.All. Gh: 1 = ghost (passes through karts).</param>
public readonly record struct RallyKart(int Id, float X, float Y, float Z, float H, float Pt, float Sp, float Sl, int S, int Dt, int Bo,
    int Lp, int Pl, float Ft, int Car, int Gh);

/// <summary>Phone view (PROTOCOL "Phone views"): own kart in full, the 12 nearest at the call rate, the rest at 1/12 of it.</summary>
public sealed record RallyView(RallyOwn Me, RallyNear[] Near, RallyFar[]? Far, string? Trk, int? Laps, bool? Night, bool? Mir);

/// <param name="Vx">World velocity; Om yaw rate; Gr 1 on the ground; Dr signed drift tier (0 none; the sign is the direction);
/// Bo boost seconds left; Sf surface (0 road, 1 snow, 2 deepSnow, 3 ice, 4 icing, 5 boost); D lateral offset from the centreline; Hf half road width.</param>
public readonly record struct RallyOwn(float X, float Y, float Z, float H, float Vx, float Vy, float Vz, float Om, int Gr, int Dr, float Bo,
    int Sf, int S, int Lp, int Pl, float S_, float D, float Hf, int Car, int Wr, int Gh = 0);
/// <param name="Car">Car index (RallyCars.All); Gh 1 while the kart is a ghost (no kart-against-kart contact).</param>
public readonly record struct RallyNear(int Id, float X, float Y, float Z, float H, float Sp, int S, int Car = 0, int Gh = 0);
public readonly record struct RallyFar(int Id, float X, float Z);

public partial class JingleRally : SimBase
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
    public const float BumpRestitution = 0.35f;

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
        // bots
        public int BotMode, BotStuck, BotLapse, BotDriftCd; public bool BotDrifting;
        public float BotNoise;
        public int[] BumpCd = [];
    }

    private RallyTrackModel _m = null!;
    private Kart[] _k = [];
    private int[] _order = [];
    private int _laps;
    private int _endTick = -1;
    private int _finishCount;
    private int _capTick;
    private bool _night, _mirrored;
    private readonly SpatialHash _hash = new(3f);
    private readonly List<(int A, int B)> _pairs = new();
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
        bool mir = o.Mirrored, night = o.Night;
        if (o.RandomVariant) { var vr = new Random(Seed ^ 0x5DEECE6); mir = vr.Next(2) == 1; night = vr.Next(2) == 1; }
        _mirrored = mir; _night = night;
        _m = o.Track is { } t ? new RallyTrackModel(mir ? t.Mirrored() : t) : mir ? DefaultMirror.Value : DefaultModel.Value;
        _capTick = (int)(o.RaceCapSeconds * Hz);
        _endTick = -1; _finishCount = 0;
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
            var k = new Kart { Car = car, CarIndex = IndexOf(car), GridSlot = order.IndexOf(i), BumpCd = new int[N] };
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
            _k[i] = k;
        }
        _order = Enumerable.Range(0, N).OrderBy(i => _k[i].GridSlot).ToArray();
    }

    /// <summary>Surface code on the phone wire (RallyOwn.Sf): the verge is reported as deep snow (2) so older phone views keep working.</summary>
    private static int SurfaceCode(RallySurface s) => s == RallySurface.Verge ? (int)RallySurface.DeepSnow : (int)s;

    private static int IndexOf(RallyCar c) { for (int i = 0; i < RallyCars.All.Count; i++) if (RallyCars.All[i].Id == c.Id) return i; return 0; }

    // ---------------- public helpers ----------------

    public RallyKartInfo GetKart(int playerId)
    {
        int i = Index[playerId]; var k = _k[i];
        float fx = MathF.Sin(k.Psi), fz = -MathF.Cos(k.Psi);
        float fwd = k.Vx * fx + k.Vz * fz, lat = k.Vx * -fz + k.Vz * fx;
        bool fin = k.FinishMs >= 0;
        return new RallyKartInfo(playerId, k.X, k.Y, k.Z, k.Psi, k.Vx, k.Vz, k.Vy, MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz), fwd, lat,
            k.Tp.S, k.Tp.D, k.Tot, k.LapsDone, k.Place, k.Grounded, k.Drifting, k.DriftTier, k.BoostTicks > 0, k.GhostTicks > 0, fin,
            fin ? k.FinishMs / 1000f : 0f, StateName(k), k.Car.Id, k.Surface);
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

    /// <summary>Called once per tick for a new press of the item (C) / talent (D) button. Overridden in step 4.</summary>
    protected virtual void OnItemPressed(int i) { }
    protected virtual void OnTalentPressed(int i) { }

    /// <summary>Dev/test only: put a kart <paramref name="rel"/> metres past the start line, <paramref name="d"/> m right of the centre, going forward at <paramref name="speed"/>.</summary>
    public void DebugPlace(int playerId, float rel, float d, float speed, float headingOffset = 0f, bool markCheckpoints = true)
    {
        int i = Index[playerId]; var k = _k[i];
        float s = _m.WrapS(_m.StartS + rel);
        var pl = _m.PositionAt(s, d);
        k.X = pl.X; k.Z = pl.Z; k.Y = pl.Y;
        k.Psi = MathF.Atan2(pl.Tx, -pl.Tz) + headingOffset;
        k.Vx = MathF.Sin(k.Psi) * speed; k.Vz = -MathF.Cos(k.Psi) * speed; k.Vy = 0; k.Om = 0;
        k.Grounded = true; k.VyG = 0; k.State = KS.Racing; k.Drifting = false;
        k.Tp = _m.Project(k.X, k.Z, -1); k.Seg = k.Tp.Seg; k.PrevS = k.Tp.S;
        float lapBase = k.LapsDone * _m.Length;
        k.Tot = lapBase + rel;
        k.NextCp = 0; while (markCheckpoints && k.NextCp < _cpRel.Length && _cpRel[k.NextCp] <= rel) k.NextCp++;
        k.StuckRef = k.Tot; k.StuckTicks = 0;
    }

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
        for (int i = 0; i < N; i++) ReadInput(i, inputs[i]);

        const int sub = 2;
        float dt = Dt / sub;
        for (int s = 0; s < sub; s++)
        {
            for (int i = 0; i < N; i++) StepKart(i, dt);
            Collide();
        }
        for (int i = 0; i < N; i++) PostKart(i);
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
        if (k.State == KS.Gone) { k.Steer = 0; k.Accel = false; k.Brake = k.Vx * MathF.Sin(k.Psi) - k.Vz * MathF.Cos(k.Psi) > 0.5f; return; }
        if (Pressed(i, inp, Buttons.C)) OnItemPressed(i);
        if (Pressed(i, inp, Buttons.D)) OnTalentPressed(i);
        if (k.GhostTicks > 0) k.GhostTicks--;
        if (k.CrashCd > 0) k.CrashCd--;
        if (k.ScrapeCd > 0) k.ScrapeCd--;
        for (int j = 0; j < N; j++) if (k.BumpCd[j] > 0) k.BumpCd[j]--;
        if (k.BoostTicks > 0) { k.BoostTicks--; if (k.BoostTicks == 0) k.BoostStr = 0; }
        if (k.SpinTicks > 0) k.SpinTicks--;

        if (k.State == KS.Finished)
        {
            // autopilot after the flag: follow the racing line, ease off, coast to a stop
            var (tx, tz) = _m.LinePoint(k.Tp.S + 14f);
            float err = RallyTrackModel.Wrap(MathF.Atan2(tx - k.X, -(tz - k.Z)) - k.Psi);
            k.Steer = Math.Clamp(err * 1.8f, -1f, 1f);
            float v = MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz);
            k.Accel = v < 14f; k.Brake = false;
            if (k.StateTicks > 360) { k.Accel = false; k.Brake = true; }
            k.StateTicks++;
            return;
        }
        if (k.State != KS.Racing) return;

        if (k.SpinTicks > 0) { k.Steer = 0; k.Accel = false; k.Brake = false; }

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
                StepDriving(i, k, dt);
                break;
            case KS.Falling:
                k.Vy -= Gravity * dt; k.Y += k.Vy * dt;
                k.X += k.Vx * dt; k.Z += k.Vz * dt;
                k.Vx *= 1f - 0.5f * dt; k.Vz *= 1f - 0.5f * dt;
                break;
            case KS.Carried:
                break;
        }
    }

    private void StepDriving(int i, Kart k, float dt)
    {
        var car = k.Car;
        var tp = _m.Project(k.X, k.Z, k.Seg);
        k.Seg = tp.Seg; k.Tp = tp;

        float fx = MathF.Sin(k.Psi), fz = -MathF.Cos(k.Psi), rx = -fz, rz = fx;
        float vf = k.Vx * fx + k.Vz * fz, vl = k.Vx * rx + k.Vz * rz;
        float speed = MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz);

        var surf = k.Grounded ? _m.SurfaceAt(tp) : k.Surface;
        k.Surface = surf;
        float ignore = car.Ignore;
        float capMul = RallyTrackModel.SurfaceCap(surf);
        float gripS = RallyTrackModel.SurfaceGrip(surf);
        if (surf is RallySurface.Snow or RallySurface.DeepSnow) { capMul = 1f - (1f - capMul) * (1f - ignore); gripS = 1f - (1f - gripS) * (1f - 0.5f * ignore); }
        if (surf == RallySurface.Verge) { capMul = 1f - (1f - capMul) * (1f - 0.5f * ignore); gripS = 1f - (1f - gripS) * (1f - 0.25f * ignore); }
        if (surf is RallySurface.Ice or RallySurface.Icing) gripS *= car.IceGrip;
        if (surf == RallySurface.Boost && k.Grounded && k.BoostTicks < 20)
        {
            if (k.BoostTicks == 0 && k.State == KS.Racing) { Emit("boost", i, 0); Haptic(i, Haptics.Boost, 0.5f); }
            Boost(k, 0.9f, 0.8f);
        }

        bool boosting = k.BoostTicks > 0;
        float topNow = car.Top * capMul * (boosting ? 1f + BoostTopFactor * k.BoostStr : 1f);
        bool acc = k.Accel, br = k.Brake;

        if (k.Grounded)
        {
            if (k.Drifting)
            {
                DriftStep(k, car, dt, gripS, topNow, acc, boosting);
            }
            else
            {
                // longitudinal
                if (acc || boosting)
                {
                    float r = Math.Clamp(vf / topNow, 0f, 1f);
                    float a = vf < 0 ? car.Acc * 1.2f : (car.Acc + (boosting ? BoostAccel * k.BoostStr : 0f)) * (1f - r * r);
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

                // yaw
                float ramp = Math.Clamp(MathF.Abs(vf) / 5f, 0f, 1f);
                float aGrip = gripS * TyreGrip * car.Grip;
                float yawMax = MathF.Min(car.Yaw * ramp, 1.3f * aGrip / MathF.Max(MathF.Abs(vf), 5f));
                yawMax = MathF.Max(yawMax, 0.3f * car.Yaw * ramp);
                float target = k.SpinTicks > 0 ? k.SpinRate : k.Steer * yawMax * (vf < -0.5f ? -1f : 1f);
                k.Om += (target - k.Om) * MathF.Min(1f, YawResponse * dt);
                k.Psi += k.Om * dt;

                // lateral grip: the velocity is pulled round to the nose, no faster than the tyres allow
                float nfx = MathF.Sin(k.Psi), nfz = -MathF.Cos(k.Psi), nrx = -nfz, nrz = nfx;
                float wx = vf * fx + vl * rx, wz = vf * fz + vl * rz;       // velocity before turning (world, with updated vf)
                float nvf = wx * nfx + wz * nfz, nvl = wx * nrx + wz * nrz;
                float maxD = aGrip * dt;
                float dl = Math.Clamp(-nvl, -maxD, maxD);
                nvl += dl;
                if (MathF.Abs(dl) >= maxD * 0.999f) nvf -= MathF.Sign(nvf) * MathF.Min(MathF.Abs(nvf), 0.12f * maxD);  // scrub when sliding
                k.Vx = nfx * nvf + nrx * nvl; k.Vz = nfz * nvf + nrz * nvl;
            }
            // little drag on rough ground
            if (surf == RallySurface.DeepSnow) { float dr = 1f - 0.4f * dt; k.Vx *= dr; k.Vz *= dr; }
            else if (surf == RallySurface.Verge) { float dr = 1f - RallyVerge.Drag * (1f - 0.5f * ignore) * dt; k.Vx *= dr; k.Vz *= dr; }
        }
        else
        {
            // in the air: a little steering, no grip, the nose pitches with the flight
            float target = k.Steer * 0.55f * car.Yaw;
            k.Om += (target - k.Om) * MathF.Min(1f, 3f * dt);
            k.Psi += k.Om * dt;
            float ad = 1f - 0.08f * dt; k.Vx *= ad; k.Vz *= ad;
        }

        // move
        k.X += k.Vx * dt; k.Z += k.Vz * dt;

        // walls
        var tp2 = _m.Project(k.X, k.Z, k.Seg);
        k.Seg = tp2.Seg;
        if (k.Grounded || k.Y < _m.GroundHeight(tp2) + 1.5f) WallCollide(i, k, ref tp2);

        // ground, take-off, landing, falling
        bool hasG = _m.HasGround(tp2);
        float gy = hasG ? _m.GroundHeight(tp2) : float.NegativeInfinity;
        if (k.Grounded)
        {
            if (hasG)
            {
                float predicted = k.Y + k.VyG * dt - 0.5f * Gravity * dt * dt;
                if (gy < predicted - 0.04f && gy < k.Y - 0.02f)
                {
                    k.Grounded = false; k.Vy = k.VyG * (car.JumpLift); k.Y = predicted; k.AirTicks = 0;
                    if (k.Drifting) EndDrift(i, false);
                }
                else { k.VyG = (gy - k.Y) / dt; k.Y = gy; }
            }
            else
            {
                k.Grounded = false; k.Vy = k.VyG * car.JumpLift; k.AirTicks = 0;
                if (k.Drifting) EndDrift(i, false);
            }
        }
        if (!k.Grounded)
        {
            k.Vy -= Gravity * dt; k.Y += k.Vy * dt; k.AirTicks++;
            if (hasG && k.Y <= gy && k.Vy <= 0.5f)
            {
                if (k.Y >= gy - 1.2f) Land(i, k, tp2, gy);
                else { StartFall(i, k, tp2); return; }
            }
            else if (k.Y < _m.BaseHeight(tp2) - 5f || k.AirTicks > 6 * Hz) { StartFall(i, k, tp2); return; }
        }
        k.Tp = tp2;
    }

    private void Land(int i, Kart k, in TrackPos tp, float gy)
    {
        float impact = -k.Vy;
        float airS = k.AirTicks * Dt / 2f;       // AirTicks counts substeps
        k.Y = gy; k.Grounded = true;
        float slope = _m.Slope(tp);
        float v = MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz);
        k.VyG = slope * v;
        k.Vy = 0;
        if (airS > 0.3f)
        {
            Emit("jump", i, R2(airS));
            float flightAngle = MathF.Atan2(-impact, MathF.Max(v, 1f));
            bool flat = MathF.Abs(MathF.Atan(slope) - flightAngle) < 0.3f && impact < 12f;
            if (flat && airS > 0.45f)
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
        k.AirTicks = 0;
    }

    private void StartFall(int i, Kart k, in TrackPos tp)
    {
        k.State = KS.Falling; k.StateTicks = 0;
        k.Drifting = false; k.DriftCharge = 0; k.DriftTier = 0;
        k.Grounded = false; k.BoostTicks = 0; k.BoostStr = 0; k.SpinTicks = 0;
        k.FromX = k.X; k.FromY = k.Y; k.FromZ = k.Z;
        Emit("fell", i);
        Haptic(i, Haptics.Hit, 0.6f);
        if (k.Vy > 0) k.Vy = 0;
    }

    private void StartCarry(int i, Kart k)
    {
        float L = _m.Length, newTot;
        float s, d;
        if (k.Tot < 0)
        {
            (s, d) = _m.GridSlot(k.GridSlot);
            newTot = -_m.WrapS(_m.StartS - s);
        }
        else
        {
            float relLap = MathF.Max(0f, k.Tot - k.LapsDone * L);
            (s, d) = _m.RespawnFor(relLap);
            newTot = k.LapsDone * L + _m.RespawnRelFor(relLap);
        }
        var pl = _m.PositionAt(s, d);
        k.ToX = pl.X; k.ToZ = pl.Z; k.ToY = pl.Y; k.ToPsi = MathF.Atan2(pl.Tx, -pl.Tz);
        k.Tot = newTot; k.PrevS = s;
        k.State = KS.Carried; k.StateTicks = 0;
        k.Vx = k.Vz = k.Vy = 0; k.Om = 0;
    }

    private void FinishCarry(int i, Kart k)
    {
        k.State = KS.Racing; k.StateTicks = 0;
        k.X = k.ToX; k.Z = k.ToZ; k.Y = k.ToY; k.Psi = k.ToPsi;
        k.Vx = k.Vz = k.Vy = 0; k.Om = 0; k.Grounded = true; k.VyG = 0; k.AirTicks = 0;
        k.Tp = _m.Project(k.X, k.Z, -1); k.Seg = k.Tp.Seg; k.PrevS = k.Tp.S;
        k.GhostTicks = Math.Max(k.GhostTicks, RespawnGhostTicks);
        k.StuckTicks = 0; k.StuckRef = k.Tot;
        Emit("respawn", i);
        Haptic(i, Haptics.Tap, 0.5f);
    }

    private void DriftStep(Kart k, RallyCar car, float dt, float gripS, float topNow, bool acc, bool boosting)
    {
        float vx = k.Vx, vz = k.Vz;
        float v = MathF.Sqrt(vx * vx + vz * vz);
        float psiV = v > 1f ? MathF.Atan2(vx, -vz) : k.Psi;
        int dir = k.DriftDir;
        float sIn = k.Steer * dir;
        float kf = 0.75f + 0.45f * sIn;                              // 0.3 (wide) .. 1.2 (tight)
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
            v += MathF.Max(0f, (car.Acc + (boosting ? BoostAccel * k.BoostStr : 0f)) * 0.8f * (1f - r * r)) * dt;
        }
        v -= 1.2f * dt;
        if (v > topD) v -= (v - topD) * MathF.Min(1f, 2.4f * dt);
        v = MathF.Max(v, 0f);
        k.Vx = MathF.Sin(psiV) * v; k.Vz = -MathF.Cos(psiV) * v;
    }

    private void WallCollide(int i, Kart k, ref TrackPos tp)
    {
        var (lo, hi) = _m.WallLimits(tp);
        float r = KartRadius;
        float pen = 0, nx = 0, nz = 0;
        if (tp.D > hi - r) { pen = tp.D - (hi - r); nx = -tp.Nx; nz = -tp.Nz; }          // pushed back to the left
        else if (tp.D < lo + r) { pen = (lo + r) - tp.D; nx = tp.Nx; nz = tp.Nz; }       // pushed back to the right
        if (pen <= 0) return;
        k.X += nx * pen; k.Z += nz * pen;
        tp.D += (nx * tp.Nx + nz * tp.Nz) * pen;
        float vn = k.Vx * nx + k.Vz * nz;          // negative = moving into the wall
        if (vn >= 0) return;
        float into = -vn;
        k.Vx -= nx * vn * (1f + 0.2f); k.Vz -= nz * vn * (1f + 0.2f);
        // scrub the along-wall speed
        float tx = -nz, tz = nx;
        float vt = k.Vx * tx + k.Vz * tz;
        float loss = MathF.Min(0.4f, 0.02f * into + 0.004f);
        k.Vx -= tx * vt * loss; k.Vz -= tz * vt * loss;
        // swing the nose along the wall
        float heading = MathF.Atan2(k.Vx, -k.Vz);
        if (into > 1.5f && !k.Drifting)
            k.Psi += RallyTrackModel.Wrap(heading - k.Psi) * 0.25f;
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
        float rr = 2f * KartRadius;
        foreach (var (a, b) in _pairs)
        {
            var ka = _k[a]; var kb = _k[b];
            if (ka.GhostTicks > 0 || kb.GhostTicks > 0 || ka.State != KS.Racing || kb.State != KS.Racing) continue;
            if (MathF.Abs(ka.Y - kb.Y) > 1.5f) continue;
            float dx = ka.X - kb.X, dz = ka.Z - kb.Z;
            float d2 = dx * dx + dz * dz;
            if (d2 >= rr * rr) continue;
            float d = MathF.Sqrt(d2);
            float nx, nz;
            if (d < 1e-4f) { nx = 1; nz = 0; d = 0; } else { nx = dx / d; nz = dz / d; }
            float ma = ka.Car.Weight_, mb = kb.Car.Weight_;
            float inv = 1f / (ma + mb);
            float pen = rr - d;
            // positional correction by weight (the heavy one moves less)
            ka.X += nx * pen * (mb * inv); ka.Z += nz * pen * (mb * inv);
            kb.X -= nx * pen * (ma * inv); kb.Z -= nz * pen * (ma * inv);
            float rvx = ka.Vx - kb.Vx, rvz = ka.Vz - kb.Vz;
            float vn = rvx * nx + rvz * nz;
            if (vn >= 0) continue;
            float j = -(1f + BumpRestitution) * vn / (1f / ma + 1f / mb);
            ka.Vx += nx * j / ma; ka.Vz += nz * j / ma;
            kb.Vx -= nx * j / mb; kb.Vz -= nz * j / mb;
            float closing = -vn;
            if (closing > 3.5f)
            {
                int ia = a, ib = b;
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
                if (ka.Drifting && closing > 8f) EndDrift(a, false);
                if (kb.Drifting && closing > 8f) EndDrift(b, false);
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

        var tp = _m.Project(k.X, k.Z, k.Seg);
        k.Seg = tp.Seg; k.Tp = tp;
        float L = _m.Length;
        float ds = tp.S - k.PrevS;
        if (ds > L * 0.5f) ds -= L; else if (ds < -L * 0.5f) ds += L;
        // ground truth for progress: the projection may never jump along the track (a kart cannot hop to another stretch of road across a verge)
        float maxStep = 3f * MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz) * Dt + 3f;
        if (MathF.Abs(ds) > maxStep) ds = 0f;
        float prevTot = k.Tot;
        k.Tot += ds; k.PrevS = tp.S;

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
        bool anyActive = false, allDone = true;
        for (int i = 0; i < N; i++)
        {
            var k = _k[i];
            if (k.State == KS.Gone) continue;
            anyActive = true;
            if (k.FinishMs < 0) allDone = false;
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
        Finish(Ranking.FromKeys(P, keys));
    }

    // ---------------- snapshots ----------------

    private float Pitch(Kart k)
    {
        float v = MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz);
        if (!k.Grounded) return MathF.Atan2(k.Vy, MathF.Max(v, 1f));
        return MathF.Atan(_m.Slope(k.Tp));
    }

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
                k.FinishMs >= 0 ? R3(k.FinishMs / 1000f) : 0f, k.CarIndex, k.GhostTicks > 0 ? 1 : 0);
        }
        float fc = _endTick >= 0 && !IsFinished ? R2(MathF.Max(0, (_endTick - TickNo) * Dt)) : -1f;
        return new RallyFrame(TickNo, R2(TickNo * Dt), _laps, _m.Data.Id, _night, _mirrored, fc, ks, RecentEvents());
    }

    public override object? PhoneView(int playerId, bool full)
    {
        if (!Index.TryGetValue(playerId, out int i)) return null;
        var k = _k[i];
        var me = new RallyOwn(R2(k.X), R2(k.Y), R2(k.Z), R3(k.Psi), R2(k.Vx), R2(k.Vy), R2(k.Vz), R2(k.Om), k.Grounded ? 1 : 0,
            k.Drifting ? k.DriftTier * k.DriftDir : 0, R2(k.BoostTicks * Dt), SurfaceCode(k.Surface), StateCode(k), Math.Min(k.LapsDone + 1, _laps),
            k.Place, R2(k.Tp.S), R2(k.Tp.D), R2(k.Tp.Half), k.CarIndex, k.WrongWay > 45 ? 1 : 0, k.GhostTicks > 0 ? 1 : 0);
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
        var near = new RallyNear[nn];
        for (int c = 0; c < nn; c++)
        {
            var o = _k[cand[c].J];
            near[c] = new RallyNear(P[cand[c].J].PlayerId, R2(o.X), R2(o.Y), R2(o.Z), R3(o.Psi),
                R2(MathF.Sqrt(o.Vx * o.Vx + o.Vz * o.Vz)), StateCode(o), o.CarIndex, o.GhostTicks > 0 ? 1 : 0);
        }
        RallyFar[]? far = null;
        if (full || TickNo % 12 == 0)
        {
            far = new RallyFar[cand.Count - nn];
            for (int c = nn; c < cand.Count; c++) { var o = _k[cand[c].J]; far[c - nn] = new RallyFar(P[cand[c].J].PlayerId, R2(o.X), R2(o.Z)); }
        }
        return new RallyView(me, near, far, full ? _m.Data.Id : null, full ? _laps : null, full ? _night : null, full ? _mirrored : null);
    }

    public override PhoneFeedback PhoneFeedback(int playerId)
    {
        if (!Index.TryGetValue(playerId, out int i)) return new PhoneFeedback("spectate");
        var k = _k[i];
        if (k.State == KS.Gone) return new PhoneFeedback("out");
        bool won = IsFinished && Results.Any(r => r.PlayerId == playerId && r.Place == 1);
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
            Level = Math.Clamp(sp / k.Car.Top, 0f, 1.6f),
            Detail = [k.Place, Math.Min(k.LapsDone + 1, _laps), _laps, k.Drifting ? k.DriftTier * k.DriftDir : 0, k.BoostTicks > 0 ? 1 : 0, k.WrongWay > 45 ? 1 : 0],
        };
    }
}
