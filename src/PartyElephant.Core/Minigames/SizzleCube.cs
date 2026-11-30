using System.Numerics;
using PartyElephant.Core.Contracts;

namespace PartyElephant.Core.Minigames;

/// <summary>TV frame for Sizzle Cube (split screen, one pan per player).</summary>
/// <param name="Tm">Seconds since start.</param>
/// <param name="Cap">Safety time limit in seconds (0 in practice).</param>
/// <param name="Pn">Pans, in slot order.</param>
/// <param name="Ev">"flip" (a toss started; V = flick in g), "hop" (a weak toss), "hit" (the cube struck the pan;
/// V = impact speed in units/s), "land" (the cube settled on a face after a toss; V = impact speed), "cooked" (a face
/// just finished: sizzle cue), "lost" (the cube left the pan), "newcube" (a fresh cube drops in), "done" (all six
/// faces), "quit", "end".</param>
/// <param name="Geo">Pan and cube geometry (constant): [cube edge, floor radius, wall fillet radius, wall angle in
/// degrees, rim radius, rim height above the floor], in units (1 ≈ 30 cm). See <see cref="SizzlePhysics"/>.</param>
public sealed record SizzleFrame(int T, float Tm, float Cap, SizzlePan[] Pn, FrameEvent[] Ev, float[] Geo);

/// <summary>One player's pan. Space: the stall frame (units ≈ 30 cm), origin = centre of the pan floor when the pan
/// rests on the hob, Y up, +Z toward the player (the handle), +X to the player's right.</summary>
/// <param name="Sl">Slot (grid cell).</param>
/// <param name="S">0 cooking, 1 face done ("flip now"), 2 moving / in the air (no face flat on the pan), 3 lost (flying
/// off), 4 all done, 5 quit.</param>
/// <param name="F">Face facing the pan floor (local face index, see C).</param>
/// <param name="Q">Cube orientation quaternion [x, y, z, w] × 1000 (integers), cube-local to stall frame.</param>
/// <param name="P">Cube centre [x, y, z] in milli-units (integers; resting flat on a level pan: y = half the cube edge).</param>
/// <param name="Pa">Pan pose [ax, az, x, y, z] × 1000 (integers): rotation vector (ax, 0, az) in radians (axis·angle; pan tilt plus
/// the toss snap) about the floor centre, then the floor centre's position (x, z: sideways toss motion, y: lift).</param>
/// <param name="C">Cook level per local face in % (100 = cooked, up to 200 = burnt). Faces: 0 +X, 1 −X, 2 +Y,
/// 3 −Y, 4 +Z, 5 −Z.</param>
/// <param name="Nd">Faces fully cooked.</param>
/// <param name="Oi">Oil agitation 0..1 (impacts, tosses; decays in about half a second).</param>
/// <param name="Fp">Finishing place (1 = first; same-tick finishers share it), 0 = not finished yet.</param>
/// <param name="Ft">Seconds into the round when this player finished, 0 = not finished.</param>
public readonly record struct SizzlePan(int Id, int Sl, int S, int F, int[] Q, int[] P, int[] Pa, int[] C,
    int Nd, float Oi, int Fp, float Ft);

/// <summary>Phone view of ONE player's own pan (PROTOCOL "Phone views", sent as <c>sz</c> to that phone only). Same
/// fields and units as <see cref="SizzlePan"/>, except <paramref name="Oi"/> in percent (integer).</summary>
/// <param name="Ev">This player's recent events (each stays 20 ticks, like the TV frame's), null when none.</param>
/// <param name="Geo">The constant geometry (<see cref="SizzleFrame.Geo"/>), only in a "full" view.</param>
public sealed record SizzleView(int S, int F, int[] Q, int[] P, int[] Pa, int[] C, int Nd, int Oi,
    SizzleViewEvent[]? Ev, float[]? Geo);

/// <summary>A frame event of one player: tick, kind, optional strength.</summary>
public readonly record struct SizzleViewEvent(int T, string K, float? V);


public sealed class SizzleCube : SimBase
{
    public const string Id = "sizzle";
    public override MinigameInfo Info { get; } =
        new(Id, "滋滋骰子牛", "Sizzle Cube", ScreenLayout.Split, ControlScheme.PanFlick, true, 1, 36);

    // ---- tuning ----
    public const float CookMin = 1.2f, CookMax = 1.8f;   // seconds per face
    public const float NoiseFlick = 0.6f;                // g; below: ignored
    public const float FlipMin = 1.2f;                   // g; below: reported as a "hop" (rarely turns the cube)
    public const float GoodFlick = 1.9f;                 // g; a deliberate flick: about a quarter turn
    public const float TiltOut = 0.6f;                   // |tilt| at a toss above this: a loss is blamed on the tilt
    public const int LostTicks = 66;                     // flying-off animation before a new cube
    public const float CapSeconds = 180f;                // the round runs until everyone is done, or this
    public const float LastCookSeconds = 10f;            // once only one cook is left (last place either way): this long at most
    public const int PracticeResetTicks = 120;
    public const int CookingHapticTicks = 24;            // soft "cooking" rumble every 0.4 s
    public const float FlatDot = 0.94f;                  // a face is "on the pan" within ~20° of the floor
    public const float RestSpeed = 0.35f, RestSpin = 2.5f;
    public const float HitSpeed = 1.2f;                  // impacts above this are reported ("hit"), at most every 10 ticks
    public const float DropHeight = 0.3f;                // a new cube drops in from this high

    private static readonly Vector3[] FaceNormals =
        [Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ];

    private static readonly float[] Geometry =
        [SizzlePhysics.Cube, SizzlePhysics.FloorR, SizzlePhysics.ArcR, SizzlePhysics.WallDeg, R3(SizzlePhysics.RimR), SizzlePhysics.Depth];

    private enum St { Play, Lost, Done }

    private sealed class Pan
    {
        public SizzlePhysics Ph = new();
        public float[] Cook = new float[6];
        public float[] Need = new float[6];
        public int Down = 3;
        public bool Resting;
        public St St;
        public int StTicks, RestTicks, CookTicks;
        public bool Airborne, Dropping;            // left the pan since the last rest; the new cube's drop
        public int TossDown = -1;                  // face down when the last toss began
        public bool TossTilted;
        public float LandImpact, Oil;
        public int HitTick = -1000;
        public int DoneTick = -1;
        public float Tx, Ty;
        public string? LastHint;
        public int HintTick = -1000;
        // bot
        public int BotFlickAt = -1, BotStuck;
        public float BotTiltX, BotTiltY, BotAimX, BotAimY, BotFlick;
    }

    private Pan[] _pans = [];

    protected override void OnStart()
    {
        _pans = new Pan[N];
        for (int i = 0; i < N; i++) { _pans[i] = new Pan(); NewCube(_pans[i], drop: false); }
    }

    private void NewCube(Pan p, bool drop)
    {
        for (int f = 0; f < 6; f++) { p.Cook[f] = 0; p.Need[f] = CookMin + (float)Rng.NextDouble() * (CookMax - CookMin); }
        p.Ph.Reset();
        if (drop)
        {
            // a fresh cube drops into the pan, a little turned
            p.Ph.Q = Quaternion.CreateFromAxisAngle(Vector3.UnitY, (float)(Rng.NextDouble() - 0.5) * 0.8f);
            p.Ph.X += new Vector3(0, DropHeight, 0);
            p.Ph.Touching = 0;
        }
        p.Down = 3; p.St = St.Play; p.StTicks = 0; p.RestTicks = 0; p.Resting = !drop;
        p.Airborne = false; p.Dropping = drop; p.TossDown = -1; p.BotFlickAt = -1; p.BotStuck = 0;
    }

    /// <summary>World directions as the phone shows the cube: down (pan), up, front (toward the player / handle,
    /// −Z), right (+X), back (+Z), left (−X).</summary>
    private static readonly Vector3[] ViewDirs =
        [-Vector3.UnitY, Vector3.UnitY, -Vector3.UnitZ, Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitX];

    /// <summary>Local face index facing each view direction [down, up, front, right, back, left] for orientation q
    /// (the face whose rotated normal points most along that direction).</summary>
    public static int[] ViewFaces(Quaternion q)
    {
        var res = new int[6];
        for (int v = 0; v < 6; v++) res[v] = FaceToward(q, ViewDirs[v], out _);
        return res;
    }

    /// <summary>The local face whose normal points most along <paramref name="dir"/>, and that dot product.</summary>
    public static int FaceToward(Quaternion q, Vector3 dir, out float dot)
    {
        int best = 0; dot = float.MinValue;
        for (int f = 0; f < 6; f++)
        {
            float d = Vector3.Dot(Vector3.Transform(FaceNormals[f], q), dir);
            if (d > dot) { dot = d; best = f; }
        }
        return best;
    }

    private static bool Cooked(Pan p, int f) => p.Cook[f] >= p.Need[f];
    private static int FacesDone(Pan p) { int n = 0; for (int f = 0; f < 6; f++) if (Cooked(p, f)) n++; return n; }

    protected override void OnTick(PlayerInput[] inputs)
    {
        for (int i = 0; i < N; i++)
        {
            if (Gone[i]) continue;
            var p = _pans[i];
            var inp = inputs[i];
            p.Tx = Math.Clamp(float.IsFinite(inp.TiltX) ? inp.TiltX : 0, -1, 1);
            p.Ty = Math.Clamp(float.IsFinite(inp.TiltY) ? inp.TiltY : 0, -1, 1);
            p.StTicks++;
            var ph = p.Ph;
            ph.SetTilt(p.Tx, p.Ty);
            if (p.St == St.Play && IsNewPacket(i, inp) && float.IsFinite(inp.Flick) && inp.Flick >= NoiseFlick
                && ph.Toss(inp.Flick, p.Tx, p.Ty))
            {
                bool weak = inp.Flick < FlipMin;
                Emit(weak ? "hop" : "flip", i, R2(MathF.Min(inp.Flick, SizzlePhysics.FlickMax)));
                if (p.Resting) p.TossDown = p.Down;
                p.TossTilted = MathF.Sqrt(p.Tx * p.Tx + p.Ty * p.Ty) > TiltOut;
                p.Oil = MathF.Min(1, p.Oil + 0.25f);
                p.BotFlickAt = -1;
            }
            ph.Impact = 0;
            ph.Step(Dt);
            p.Oil = MathF.Max(0, p.Oil - 2f * Dt);
            if (p.St != St.Lost && ph.Impact > HitSpeed)
            {
                p.Oil = MathF.Min(1, p.Oil + ph.Impact / 4f);
                p.LandImpact = MathF.Max(p.LandImpact, ph.Impact);
                if (TickNo - p.HitTick >= 10) { p.HitTick = TickNo; Emit("hit", i, R2(ph.Impact)); }
            }
            switch (p.St)
            {
                case St.Play:
                    if (ph.Lost) { Lose(i, p); break; }
                    UpdateRest(i, p);
                    if (p.Resting) Cook(i, p);
                    break;
                case St.Lost:
                    if (p.StTicks >= LostTicks) { NewCube(p, drop: true); Emit("newcube", i); }
                    break;
                case St.Done:
                    if (Practice && p.StTicks >= PracticeResetTicks) { NewCube(p, drop: true); Emit("newcube", i); }
                    break;
            }
        }
        if (!Practice) CheckEnd();
    }

    /// <summary>Which face is on the pan, and is the cube resting flat on it (only then does that face cook).</summary>
    private void UpdateRest(int i, Pan p)
    {
        var ph = p.Ph;
        p.Down = FaceToward(ph.Q, -ph.PanUp, out float dot);
        if (ph.AirSubSteps >= 8) p.Airborne = true;
        bool rest = dot >= FlatDot && ph.AirSubSteps < 8 && ph.Touching >= 2 && ph.RelSpeed < RestSpeed && ph.RelSpin < RestSpin;
        p.RestTicks = rest ? p.RestTicks + 1 : 0;
        bool was = p.Resting;
        p.Resting = rest && (was || p.RestTicks >= 3);
        if (p.Resting && !was && p.Airborne)
        {
            p.Airborne = false;
            if (p.Dropping) p.Dropping = false;
            else
            {
                Emit("land", i, R2(p.LandImpact));
                Haptic(i, Haptics.Land, Math.Clamp(0.3f + p.LandImpact / 6f, 0.3f, 1f), buzz: false);
                if (p.TossDown == p.Down) SetHint(p, "mg.sizzle.hintWeak");
            }
            p.TossDown = -1;
            p.LandImpact = 0;
        }
        if (p.Resting && p.Dropping) p.Dropping = false;
    }

    private void Cook(int i, Pan p)
    {
        bool was = Cooked(p, p.Down);
        p.Cook[p.Down] = MathF.Min(p.Cook[p.Down] + Dt, p.Need[p.Down] * 2);
        p.CookTicks++;
        if (!was && Cooked(p, p.Down))
        {
            Emit("cooked", i);
            if (FacesDone(p) == 6)
            {
                p.St = St.Done; p.StTicks = 0; p.DoneTick = TickNo;
                Emit("done", i);
                // first finisher: win; later finishers: a lighter "go" cue
                bool first = Practice || !_pans.Any(q => q.DoneTick >= 0 && q.DoneTick < TickNo);   // same-tick finishers tie
                Haptic(i, first ? Haptics.Win : Haptics.Go, first ? 1f : 0.6f);
                return;
            }
            Haptic(i, Haptics.FlipNow);
        }
        else if (!was && p.CookTicks % CookingHapticTicks == 1)
            Haptic(i, Haptics.Cooking, 0.4f, buzz: false);
    }

    private void Lose(int i, Pan p)
    {
        p.St = St.Lost; p.StTicks = 0; p.Resting = false;
        SetHint(p, p.TossTilted ? "mg.sizzle.hintTilt" : "mg.sizzle.hintStrong");
        Emit("lost", i);
        Haptic(i, Haptics.Out);
    }

    private void SetHint(Pan p, string key) { p.LastHint = key; p.HintTick = TickNo; }

    protected override void CheckEnd()
    {
        if (Practice || IsFinished) return;
        // the round runs until everyone still playing has cooked all six faces (or the cap)
        int cooking = 0, others = 0;
        for (int i = 0; i < N; i++)
        {
            if (Gone[i]) continue;
            if (_pans[i].St != St.Done) cooking++; else others++;
        }
        // the very last cook gets the same place (and points) whether they finish or not: give them LastCookSeconds
        // at most, then end the round
        if (cooking == 1 && others > 0) { if (_lastCookTick < 0) _lastCookTick = TickNo; }
        else _lastCookTick = -1;
        bool lastTimeUp = _lastCookTick >= 0 && (TickNo - _lastCookTick) * Dt >= LastCookSeconds;
        if (cooking == 0 || lastTimeUp || TickNo * Dt >= CapSeconds) Finish(Ranking.FromKeys(P, RankKeys()));
    }

    private int _lastCookTick = -1;

    /// <summary>
    /// Higher is better: finishers by finishing tick (same tick ties; a finisher who quits later keeps the place),
    /// then players still cooking by faces done, then by the cook (to 1 %) of the face on the pan; quitters last,
    /// later quit ranking higher.
    /// </summary>
    private long[] RankKeys()
    {
        var keys = new long[N];
        for (int i = 0; i < N; i++)
        {
            var p = _pans[i];
            keys[i] = p.DoneTick >= 0 ? 3_000_000_000L - p.DoneTick
                : Gone[i] ? OutSeq[i]
                : 1_000_000L + FacesDone(p) * 1000L + PanProgressPct(p);
        }
        return keys;
    }

    private static int PanProgressPct(Pan p) =>
        (int)MathF.Round(MathF.Min(1f, p.Cook[p.Down] / p.Need[p.Down]) * 100);

    /// <summary>Finishing place among finishers so far (1 = first; same tick ties), 0 = not finished.</summary>
    private int FinishPlace(int i)
    {
        int t = _pans[i].DoneTick;
        if (t < 0 || Practice) return 0;
        int earlier = 0;
        foreach (var q in _pans) if (q.DoneTick >= 0 && q.DoneTick < t) earlier++;
        return earlier + 1;
    }

    protected override bool WinHapticOnFinish => false;   // the first finisher already got it when they finished

    private static string StateOf(Pan p) => p.St switch
    {
        St.Play => !p.Resting ? "air" : Cooked(p, p.Down) ? "flipNow" : "cooking",
        St.Lost => "lost",
        _ => "done",
    };

    public override object Snapshot()
    {
        var pans = new SizzlePan[N];
        for (int i = 0; i < N; i++) pans[i] = PanSnapshot(i);
        return new SizzleFrame(TickNo, R2(TickNo * Dt), Practice ? 0 : CapSeconds, pans, RecentEvents(), Geometry);
    }

    private SizzlePan PanSnapshot(int i)
    {
        var p = _pans[i];
        var ph = p.Ph;
        int s = Gone[i] ? 5 : StateOf(p) switch { "cooking" => 0, "flipNow" => 1, "air" => 2, "lost" => 3, _ => 4 };
        var c = new int[6];
        for (int f = 0; f < 6; f++) c[f] = (int)MathF.Min(200, MathF.Round(p.Cook[f] / p.Need[f] * 100));
        var a = ph.Tilt + ph.Snap;
        return new SizzlePan(P[i].PlayerId, P[i].Slot, s, p.Down,
            [M(ph.Q.X), M(ph.Q.Y), M(ph.Q.Z), M(ph.Q.W)], [M(ph.X.X), M(ph.X.Y), M(ph.X.Z)],
            [M(a.X), M(a.Y), M(ph.PanPos.X), M(ph.PanPos.Y), M(ph.PanPos.Z)], c, FacesDone(p),
            R2(p.Oil), FinishPlace(i), p.DoneTick >= 0 && !Practice ? R2(p.DoneTick * Dt) : 0);
    }

    private static int M(float v) => (int)MathF.Round(v * 1000f);

    /// <summary>The player's own pan for their phone's 3D view: the pan of <see cref="Snapshot"/> plus that player's
    /// recent events (null for an unknown player).</summary>
    public override object? PhoneView(int playerId, bool full)
    {
        if (!Index.TryGetValue(playerId, out int i)) return null;
        var pan = PanSnapshot(i);
        SizzleViewEvent[]? ev = null;
        var all = RecentEvents();
        if (all.Length > 0)
        {
            var mine = all.Where(e => e.P == playerId).Select(e => new SizzleViewEvent(e.T, e.K, e.V)).ToArray();
            if (mine.Length > 0) ev = mine;
        }
        return new SizzleView(pan.S, pan.F, pan.Q, pan.P, pan.Pa, pan.C, pan.Nd, (int)MathF.Round(pan.Oi * 100), ev,
            full ? Geometry : null);
    }

    public override PhoneFeedback PhoneFeedback(int playerId)
    {
        if (!Index.TryGetValue(playerId, out int i)) return new PhoneFeedback("spectate");
        if (Gone[i]) return new PhoneFeedback("out");
        var p = _pans[i];
        float prog = 0;
        for (int f = 0; f < 6; f++) prog += MathF.Min(1, p.Cook[f] / p.Need[f]);
        string state = StateOf(p);
        string hint = TickNo - p.HintTick < 90 && p.LastHint != null ? p.LastHint
            : state == "flipNow" ? "mg.sizzle.hintFlip" : state == "done" ? "mg.sizzle.hintDone" : "mg.sizzle.hintWait";
        float? level = state is "cooking" or "flipNow" ? R2(MathF.Min(2f, p.Cook[p.Down] / p.Need[p.Down])) : null;   // 0 raw, 1 done, 2 burnt
        float[]? detail = p.St == St.Play ? ViewFaces(p.Ph.Q).Select(f => R2(MathF.Min(2f, p.Cook[f] / p.Need[f]))).ToArray() : null;
        return Feedback(i, state, R2(prog / 6), null, hint) with { Level = level, Detail = detail };
    }

    // ---- bots ----
    // A bot holds the pan nearly level (hand wobble by skill). When the face on the pan is done it picks the side face
    // to roll onto (uncooked first, toward the middle of the pan), tilts the pan slightly so the far side of the cube is
    // the lifted edge (SizzlePhysics.LiftedEdge: the cube rolls away from it), waits a reaction time and flicks about
    // GoodFlick (≈ a quarter turn), with a strength error by skill; Easy bots sometimes fling it right out.
    public const float BotTilt = 0.3f;              // phone tilt used to aim (pan ≈ 5°, below the slide angle)

    public override PlayerInput BotInput(int playerId, Random rng, BotSkill level)
    {
        if (!Index.TryGetValue(playerId, out int i) || Gone[i]) return PlayerInput.Idle;
        var p = _pans[i];
        float skill = SkillFor(i, level);
        // hand wobble: a slow random walk pulled back to level
        float wob = 0.02f + 0.06f * (1 - MathF.Max(skill, 0.45f));   // a lost cube restarts all six faces: keep Easy beatable
        p.BotTiltX = p.BotTiltX * 0.9f + Gauss(rng) * wob;
        p.BotTiltY = p.BotTiltY * 0.9f + Gauss(rng) * wob;
        float flick = 0;
        var ph = p.Ph;
        bool stuck = p.St == St.Play && !p.Resting && !ph.Tossing && ph.RelSpeed < 0.2f && ph.RelSpin < 1f;
        p.BotStuck = stuck ? p.BotStuck + 1 : 0;
        bool wantFlip = p.St == St.Play && !ph.Tossing && (p.Resting && Cooked(p, p.Down) || p.BotStuck > 40);
        if (!wantFlip) { p.BotFlickAt = -1; p.BotAimX = p.BotAimY = 0; }
        else if (p.BotFlickAt < 0)
        {
            // aim: roll toward the best side face; a cube stuck leaning is nudged back toward the middle
            var pos = ph.LocalPos;
            Vector2 roll;
            if (!p.Resting) roll = new Vector2(pos.X, pos.Z).LengthSquared() > 1e-4f ? -Vector2.Normalize(new Vector2(pos.X, pos.Z)) : new Vector2(0, 1);
            else roll = BestRoll(p, new Vector2(pos.X, pos.Z), rng, skill);
            // lifted edge k = −roll; LiftedEdge(tx, ty) ∝ (tx, ty − FarBias)
            p.BotAimX = -roll.X * BotTilt;
            p.BotAimY = -roll.Y * BotTilt + SizzlePhysics.FarBias;
            float sigma = 0.12f + 0.4f * (1 - skill);
            p.BotFlick = Math.Clamp(GoodFlick + Gauss(rng) * sigma, NoiseFlick, SizzlePhysics.FlickMax);
            if (!p.Resting) p.BotFlick = 1.6f;
            // Easy bots now and then fling the cube right out of the pan
            if (level == BotSkill.Easy && rng.NextDouble() < 0.03) p.BotFlick = 3.2f + (float)rng.NextDouble();
            p.BotFlickAt = TickNo + (int)((0.2f + (1 - skill) * 0.45f + rng.NextDouble() * 0.25f) * Hz);
        }
        else if (TickNo >= p.BotFlickAt)
        {
            flick = p.BotFlick;
            p.BotFlickAt = -1;
            p.BotStuck = 0;
        }
        return new PlayerInput(0, 0, Buttons.None, p.BotTiltX + p.BotAimX, p.BotTiltY + p.BotAimY, flick, TickNo + 1);
    }

    /// <summary>Horizontal direction to roll the cube: toward the side face that is least cooked (ties: toward the
    /// middle of the pan, then random).</summary>
    private static Vector2 BestRoll(Pan p, Vector2 pos, Random rng, float skill)
    {
        Vector2 best = new(0, 1);
        float bestScore = float.MinValue;
        for (int f = 0; f < 6; f++)
        {
            var n = Vector3.Transform(FaceNormals[f], p.Ph.Q);
            if (MathF.Abs(n.Y) > 0.5f) continue;              // top / bottom
            var u = Vector2.Normalize(new Vector2(n.X, n.Z));
            float score = (Cooked(p, f) ? 0 : 2) + (1 - MathF.Min(1, p.Cook[f] / p.Need[f]))
                - 2.5f * MathF.Max(0, Vector2.Dot(u, pos)) + (float)rng.NextDouble() * (0.3f + (1 - skill));
            if (score > bestScore) { bestScore = score; best = u; }
        }
        return best;
    }
}
