using System.Numerics;
using PartyElephant.Core.Contracts;

namespace PartyElephant.Core.Minigames;

/// <summary>TV frame for Sizzle Cube (split screen, one pan per player).</summary>
/// <param name="Tm">Seconds since start.</param>
/// <param name="Cap">Safety time limit in seconds (0 in practice).</param>
/// <param name="Pn">Pans, in slot order.</param>
/// <param name="Ev">"cooked" (a face just finished: sizzle cue), "flip", "hop", "land", "lost" (cube flew out),
/// "newcube", "done" (all six faces), "quit", "end".</param>
public sealed record SizzleFrame(int T, float Tm, float Cap, SizzlePan[] Pn, FrameEvent[] Ev);

/// <param name="Sl">Slot (grid cell).</param>
/// <param name="S">0 cooking, 1 face done ("flip now"), 2 in the air, 3 lost (flying off), 4 all done, 5 quit.</param>
/// <param name="F">Face resting on the pan (local face index, see C).</param>
/// <param name="Q">Cube orientation quaternion [x, y, z, w], cube-local to world (Y up, +Z away from camera).</param>
/// <param name="X">Cube offset from pan centre (m, pan radius ≈ 0.5), non-zero while flying off.</param>
/// <param name="H">Cube height above pan (m).</param>
/// <param name="C">Cook level per local face in % (100 = cooked, up to 200 = burnt). Faces: 0 +X, 1 −X, 2 +Y,
/// 3 −Y, 4 +Z, 5 −Z.</param>
/// <param name="Nd">Faces fully cooked.</param>
/// <param name="Tx">Pan tilt as the phone reports it (−1..1).</param>
/// <param name="Fp">Finishing place (1 = first; same-tick finishers share it), 0 = not finished yet.</param>
/// <param name="Ft">Seconds into the round when this player finished, 0 = not finished.</param>
public readonly record struct SizzlePan(int Id, int Sl, int S, int F, float[] Q, float X, float Z, float H, int[] C,
    int Nd, float Tx, float Ty, int Fp, float Ft);


public sealed class SizzleCube : SimBase
{
    public const string Id = "sizzle";
    public override MinigameInfo Info { get; } =
        new(Id, "滋滋骰子牛", "Sizzle Cube", ScreenLayout.Split, ControlScheme.PanFlick, true, 1, 36);

    // ---- tuning ----
    public const float CookMin = 1.2f, CookMax = 1.8f;   // seconds per face
    public const float NoiseFlick = 0.6f;                // g; below: ignored
    public const float FlipMin = 1.1f;                   // g; below: small hop, no flip
    public const float FlipMax = 2.8f;                   // g; above: cube flies out
    public const float TiltOut = 0.6f;                   // |tilt| while airborne above this: cube flies out
    public const float TiltBias = 2.0f;                  // how much tilt steers the landing face
    public const float HopSeconds = 0.25f;
    public const float FlipBaseSeconds = 0.42f, FlipPerG = 0.12f;
    public const int LostTicks = 66;                     // flying-off animation before a new cube
    public const float CapSeconds = 180f;                // the round runs until everyone is done, or this
    public const int PracticeResetTicks = 120;
    public const int CookingHapticTicks = 24;            // soft "cooking" rumble every 0.4 s

    private static readonly Vector3[] FaceNormals =
        [Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ];

    private enum St { Cook, Air, Lost, Done }

    private sealed class Pan
    {
        public float[] Cook = new float[6];
        public float[] Need = new float[6];
        public int Down = 3;
        public Quaternion Q = Quaternion.Identity, From, To;
        public St St;
        public int StTicks, AirLen, Target;
        public bool Hop;
        public float Peak;
        public Vector2 Off, OffVel;
        public float H, HVel;
        public int DoneTick = -1;
        public float Tx, Ty;
        public string? LastHint;
        public int HintTick = -1000;
        // bot
        public int BotFlickAt = -1;
        public float BotTiltX, BotTiltY;
    }

    private Pan[] _pans = [];

    protected override void OnStart()
    {
        _pans = new Pan[N];
        for (int i = 0; i < N; i++) { _pans[i] = new Pan(); NewCube(_pans[i]); }
    }

    private void NewCube(Pan p)
    {
        for (int f = 0; f < 6; f++) { p.Cook[f] = 0; p.Need[f] = CookMin + (float)Rng.NextDouble() * (CookMax - CookMin); }
        p.Down = 3; p.Q = Quaternion.Identity; p.St = St.Cook; p.StTicks = 0;
        p.Off = Vector2.Zero; p.OffVel = Vector2.Zero; p.H = 0; p.HVel = 0; p.BotFlickAt = -1;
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
        for (int v = 0; v < 6; v++)
        {
            int best = 0; float bestDot = float.MinValue;
            for (int f = 0; f < 6; f++)
            {
                float d = Vector3.Dot(Vector3.Transform(FaceNormals[f], q), ViewDirs[v]);
                if (d > bestDot) { bestDot = d; best = f; }
            }
            res[v] = best;
        }
        return res;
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
            p.Tx = Math.Clamp(inp.TiltX, -1, 1); p.Ty = Math.Clamp(inp.TiltY, -1, 1);
            p.StTicks++;
            switch (p.St)
            {
                case St.Cook:
                {
                    bool was = Cooked(p, p.Down);
                    p.Cook[p.Down] = MathF.Min(p.Cook[p.Down] + Dt, p.Need[p.Down] * 2);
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
                            break;
                        }
                        Haptic(i, Haptics.FlipNow);
                    }
                    else if (!was && p.StTicks % CookingHapticTicks == 1)
                        Haptic(i, Haptics.Cooking, 0.4f, buzz: false);
                    if (IsNewPacket(i, inp) && inp.Flick >= NoiseFlick) Launch(i, p, inp.Flick);
                    break;
                }
                case St.Air:
                {
                    float s = Math.Min(1f, p.StTicks / (float)p.AirLen);
                    float e = s * s * (3 - 2 * s);
                    p.Q = Quaternion.Normalize(Quaternion.Slerp(p.From, p.To, e));
                    p.H = 4 * p.Peak * s * (1 - s);
                    if (MathF.Sqrt(p.Tx * p.Tx + p.Ty * p.Ty) > TiltOut)
                    {
                        Lose(i, p, new Vector2(p.Tx, -p.Ty), "mg.sizzle.hintTilt");
                        break;
                    }
                    if (s >= 1f)
                    {
                        p.Q = p.To; p.H = 0; p.Down = p.Target; p.St = St.Cook; p.StTicks = 0;
                        Emit("land", i);
                        Haptic(i, Haptics.Land, p.Hop ? 0.3f : 0.7f, buzz: false);
                    }
                    break;
                }
                case St.Lost:
                    p.HVel -= 9f * Dt; p.H = MathF.Max(-3f, p.H + p.HVel * Dt);
                    p.Off += p.OffVel * Dt;
                    p.Q = Quaternion.Normalize(Quaternion.Concatenate(p.Q, Quaternion.CreateFromAxisAngle(Vector3.UnitX, 9f * Dt)));
                    if (p.StTicks >= LostTicks) { NewCube(p); Emit("newcube", i); }
                    break;
                case St.Done:
                    if (Practice && p.StTicks >= PracticeResetTicks) { NewCube(p); Emit("newcube", i); }
                    break;
            }
        }
        if (!Practice) CheckEnd();
    }

    private void Launch(int i, Pan p, float flick)
    {
        if (flick > FlipMax)
        {
            var dir = new Vector2(p.Tx, -p.Ty);
            if (dir.LengthSquared() < 0.01f) { float a = (float)(Rng.NextDouble() * MathF.Tau); dir = new Vector2(MathF.Cos(a), MathF.Sin(a)); }
            Lose(i, p, dir, "mg.sizzle.hintStrong");
            return;
        }
        p.From = p.Q;
        p.StTicks = 0;
        p.St = St.Air;
        p.BotFlickAt = -1;
        if (flick < FlipMin)
        {
            p.Hop = true; p.Target = p.Down; p.To = p.Q;
            p.AirLen = (int)(HopSeconds * Hz); p.Peak = 0.08f;
            SetHint(p, "mg.sizzle.hintWeak");
            Emit("hop", i);
            return;
        }
        p.Hop = false;
        p.AirLen = (int)((FlipBaseSeconds + FlipPerG * (flick - FlipMin)) * Hz);
        p.Peak = 0.25f + 0.2f * (flick - FlipMin);
        // choose the landing face: prefer uncooked faces, a little randomness, pan tilt nudges it
        var tilt = new Vector3(p.Tx, 0, -p.Ty);
        Span<float> w = stackalloc float[6];
        float total = 0;
        for (int f = 0; f < 6; f++)
        {
            if (f == p.Down) { w[f] = 0; continue; }
            Vector3 nw = Vector3.Transform(FaceNormals[f], p.Q);
            float wt = Cooked(p, f) ? 0.5f : 3f;
            if (nw.Y > 0.7f) wt *= 0.6f;                  // the top face: a full half-turn is less likely
            wt *= 1 + TiltBias * MathF.Max(0, Vector3.Dot(nw, tilt));
            w[f] = wt; total += wt;
        }
        double r = Rng.NextDouble() * total;
        int target = 0;
        for (int f = 0; f < 6; f++) { if (w[f] <= 0) continue; target = f; r -= w[f]; if (r <= 0) break; }
        p.Target = target;
        Vector3 n = Vector3.Normalize(Vector3.Transform(FaceNormals[target], p.Q));
        Quaternion turn;
        float dot = Vector3.Dot(n, -Vector3.UnitY);
        if (dot < -0.999f) turn = Quaternion.CreateFromAxisAngle(Rng.Next(2) == 0 ? Vector3.UnitX : Vector3.UnitZ, MathF.PI);
        else
        {
            Vector3 axis = Vector3.Cross(n, -Vector3.UnitY);
            turn = axis.LengthSquared() < 1e-6f ? Quaternion.Identity
                : Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.Acos(Math.Clamp(dot, -1, 1)));
        }
        var yaw = Quaternion.CreateFromAxisAngle(Vector3.UnitY, Rng.Next(4) * MathF.PI / 2);
        p.To = Quaternion.Normalize(Quaternion.Concatenate(Quaternion.Concatenate(p.Q, turn), yaw));
        Emit("flip", i);
    }

    private void Lose(int i, Pan p, Vector2 dir, string hint)
    {
        p.St = St.Lost; p.StTicks = 0;
        p.OffVel = Vector2.Normalize(dir) * 2.2f;
        p.HVel = 3.5f;
        SetHint(p, hint);
        Emit("lost", i);
        Haptic(i, Haptics.Out);
    }

    private void SetHint(Pan p, string key) { p.LastHint = key; p.HintTick = TickNo; }

    protected override void CheckEnd()
    {
        if (Practice || IsFinished) return;
        // the round runs until everyone still playing has cooked all six faces (or the cap)
        bool allDone = true;
        for (int i = 0; i < N; i++)
            if (!Gone[i] && _pans[i].St != St.Done) allDone = false;
        if (allDone || TickNo * Dt >= CapSeconds) Finish(Ranking.FromKeys(P, RankKeys()));
    }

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

    public override object Snapshot()
    {
        var pans = new SizzlePan[N];
        for (int i = 0; i < N; i++)
        {
            var p = _pans[i];
            int s = Gone[i] ? 5 : p.St switch
            {
                St.Cook => Cooked(p, p.Down) ? 1 : 0,
                St.Air => 2,
                St.Lost => 3,
                _ => 4,
            };
            var c = new int[6];
            for (int f = 0; f < 6; f++) c[f] = (int)MathF.Min(200, MathF.Round(p.Cook[f] / p.Need[f] * 100));
            pans[i] = new SizzlePan(P[i].PlayerId, P[i].Slot, s, p.Down,
                [R3(p.Q.X), R3(p.Q.Y), R3(p.Q.Z), R3(p.Q.W)], R2(p.Off.X), R2(p.Off.Y), R2(p.H), c, FacesDone(p),
                R2(p.Tx), R2(p.Ty), FinishPlace(i), p.DoneTick >= 0 && !Practice ? R2(p.DoneTick * Dt) : 0);
        }
        return new SizzleFrame(TickNo, R2(TickNo * Dt), Practice ? 0 : CapSeconds, pans, RecentEvents());
    }

    public override PhoneFeedback PhoneFeedback(int playerId)
    {
        if (!Index.TryGetValue(playerId, out int i)) return new PhoneFeedback("spectate");
        if (Gone[i]) return new PhoneFeedback("out");
        var p = _pans[i];
        float prog = 0;
        for (int f = 0; f < 6; f++) prog += MathF.Min(1, p.Cook[f] / p.Need[f]);
        string state = p.St switch
        {
            St.Cook => Cooked(p, p.Down) ? "flipNow" : "cooking",
            St.Air => "air",
            St.Lost => "lost",
            _ => "done",
        };
        string hint = TickNo - p.HintTick < 90 && p.LastHint != null ? p.LastHint
            : state == "flipNow" ? "mg.sizzle.hintFlip" : state == "done" ? "mg.sizzle.hintDone" : "mg.sizzle.hintWait";
        float? level = p.St == St.Cook ? R2(MathF.Min(2f, p.Cook[p.Down] / p.Need[p.Down])) : null;   // 0 raw, 1 done, 2 burnt
        float[]? detail = p.St is St.Cook or St.Air ? ViewFaces(p.Q).Select(f => R2(MathF.Min(2f, p.Cook[f] / p.Need[f]))).ToArray() : null;
        return Feedback(i, state, R2(prog / 6), null, hint) with { Level = level, Detail = detail };
    }

    public override PlayerInput BotInput(int playerId, Random rng, BotSkill level)
    {
        if (!Index.TryGetValue(playerId, out int i) || Gone[i]) return PlayerInput.Idle;
        var p = _pans[i];
        float skill = SkillFor(i, level);
        // hand wobble: a slow random walk pulled back to level
        float wob = 0.03f + 0.09f * (1 - MathF.Max(skill, 0.45f));   // a lost cube restarts all six faces: keep Easy beatable, not hopeless
        p.BotTiltX = p.BotTiltX * 0.9f + Gauss(rng) * wob;
        p.BotTiltY = p.BotTiltY * 0.9f + Gauss(rng) * wob;
        float flick = 0;
        if (p.St == St.Cook && Cooked(p, p.Down))
        {
            if (p.BotFlickAt < 0)
                p.BotFlickAt = TickNo + (int)((0.12f + (1 - skill) * 0.45f + rng.NextDouble() * 0.25f) * Hz);
            else if (TickNo >= p.BotFlickAt)
            {
                float sigma = 0.15f + 0.45f * (1 - skill);
                flick = MathF.Max(NoiseFlick, 1.9f + Gauss(rng) * sigma);
                // Easy bots now and then fling the cube right out of the pan
                if (level == BotSkill.Easy && rng.NextDouble() < 0.03) flick = FlipMax + 0.4f + (float)rng.NextDouble();
                p.BotFlickAt = -1;
            }
        }
        return new PlayerInput(0, 0, Buttons.None, p.BotTiltX, p.BotTiltY, flick, TickNo + 1);
    }
}
