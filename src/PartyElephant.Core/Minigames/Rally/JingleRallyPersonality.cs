using PartyElephant.Core.Contracts;

namespace PartyElephant.Core.Minigames;

/// <summary>
/// A Jingle Rally bot's personality: fixed for a race, drawn from the match seed and the player id (so the same seed gives the same race).
/// All values are 0..1 unless noted. The skill level still sets the overall standard; these shift a bot around it.
/// </summary>
/// <param name="Pace">Top speed it dares, around the level's (0 = a little slower, 1 = a little faster).</param>
/// <param name="Corner">Share of the grip it uses in corners (0 = careful, 1 = on the limit).</param>
/// <param name="Brake">How late it brakes (0 = early, 1 = late).</param>
/// <param name="Line">Its lane on the road, -1..1: left of the racing line .. right of it (a fraction of <see cref="JingleRally.BotLaneSpan"/>).</param>
/// <param name="Apex">How tightly it clips the inside of a corner and how strictly it returns to the racing line in corners (0 = wide and loose, 1 = tight).</param>
/// <param name="Wander">How much its lane drifts over time (0 = steady, 1 = about a metre each way).</param>
/// <param name="Aggression">Overtaking, leaning on a kart alongside, covering the line against a kart behind.</param>
/// <param name="Risk">Appetite for shortcuts, boost strips and hazards.</param>
/// <param name="Draft">Patience behind another kart before it pulls out (0 = pulls out at once, 1 = sits behind a couple of seconds).</param>
/// <param name="Consistency">Steadiness (0 = shaky steering and the odd mistake, 1 = clean).</param>
/// <param name="PassSide">Preferred side to pass, -1 left or +1 right.</param>
/// <param name="WanderPeriod">Seconds of one lane drift (12..30).</param>
/// <param name="Phase">Phase of the lane drift (radians).</param>
public readonly record struct RallyBotTraits(float Pace, float Corner, float Brake, float Line, float Apex, float Wander, float Aggression, float Risk,
    float Draft, float Consistency, int PassSide, float WanderPeriod, float Phase);

// Bot personalities and the line each bot drives. Every bot has its own lane (left or right of the racing line, a slow drift on top), its own way into a
// corner (tighter or wider), and reacts to traffic: it pulls out to pass a kart it is sitting behind (sooner the more aggressive and the less patient it is),
// the aggressive ones cover their line against a kart close behind and lean on a kart alongside. The lane is kept inside the racing line's band (clear of
// walls and open edges) and fades out where the line must be driven exactly (jumps, pads, rings, timed ground) and at the mouths of shortcuts it skips.
// Mistakes (running wide, braking late, lifting) come with low consistency and lower levels; all of them are recoverable.
public partial class JingleRally
{
    /// <summary>The widest a bot's own lane strays from the racing line (m), before the road's band clips it.</summary>
    public const float BotLaneSpan = 2.6f;

    private RallyBotTraits MakeTraits(int i)
    {
        float T(uint salt) => Trait(i, salt);
        // the lane: spread evenly-ish across the field (a stratified draw on the grid slot would leak the grid; the hash is fine for 2..36 karts)
        float line = T(0xB0A1) * 2f - 1f;
        line = MathF.Sign(line) * MathF.Pow(MathF.Abs(line), 0.8f);
        return new RallyBotTraits(T(0xB0A2), T(0xB0A3), T(0xB0A4), line, T(0xB0A5), T(0xB0A6), T(0xB0A7), T(0xB0A8), T(0xB0A9), T(0xB0AA),
            T(0xB0AB) < 0.5f ? -1 : 1, 12f + 18f * T(0xB0AC), MathF.Tau * T(0xB0AD));
    }

    /// <summary>The personality of a kart's bot (tests, tools, the TV's debug overlay).</summary>
    public RallyBotTraits BotTraits(int playerId) => _k[Index[playerId]].Pers;

    /// <summary>Test only: turn the personalities off (every bot drives the racing line with the level's standard settings), to compare.</summary>
    public bool DebugPlainBots { get; set; }

    private static float Sq(float v) => v * v;

    /// <summary>Top speed share and grip share for this bot: the level's numbers, shifted by its pace and corner traits.</summary>
    private (float TopFrac, float GripUse) PersonalPace(Kart k, BotSkill level, float topFrac, float gripUse)
    {
        if (DebugPlainBots) return (topFrac, gripUse);
        var pr = k.Pers;
        float range = level switch { BotSkill.Easy => 0.08f, BotSkill.Normal => 0.06f, BotSkill.Hard => 0.05f, _ => 0.04f };
        topFrac = MathF.Min(1f, topFrac * (1f + range * (pr.Pace - 0.5f)));
        gripUse = Math.Clamp(gripUse + (pr.Corner - 0.5f) * 0.08f, 0.6f, 0.99f);
        return (topFrac, gripUse);
    }

    /// <summary>
    /// Once per tick: where the bot wants to be sideways (relative to its planned line, see <see cref="PersonalShift"/>), from its lane, its drift,
    /// traffic (pass, cover, lean) and a mistake if it is making one. Also counts down mistakes. Returns a speed factor for the pass and the lift.
    /// </summary>
    private void PlanLane(int i, Kart k, BotSkill level, float skill, Random rng)
    {
        if (DebugPlainBots) { k.BotLat = 0f; return; }
        var pr = k.Pers;
        var m = k.M;
        float s = k.Tp.S, t = TickNo / (float)Hz;
        float want = pr.Line * BotLaneSpan + (0.2f + 0.9f * pr.Wander) * MathF.Sin(MathF.Tau * t / pr.WanderPeriod + pr.Phase)
            + 0.35f * pr.Wander * MathF.Sin(MathF.Tau * t / (pr.WanderPeriod * 0.37f) + 2.1f * pr.Phase);
        float myD = k.Tp.D;

        // traffic: the nearest kart ahead on my line, one behind me, one alongside
        int ahead = -1; float aheadDs = 99f;
        int behind = -1; float behindDs = 99f;
        int side = -1; float sideDd = 99f;
        float look = 8f + 12f * pr.Aggression;
        for (int j = 0; j < N; j++)
        {
            if (j == i) continue;
            var o = _k[j];
            if (o.M != m || o.State != KS.Racing || o.GhostTicks > 0 || Gone[j]) continue;
            float ds = o.Tp.S - s;
            if (!m.IsOpen) ds -= MathF.Round(ds / m.Length) * m.Length;
            float dd = o.Tp.D - myD;
            if (ds > 0.5f && ds < look && MathF.Abs(dd) < 1.9f && ds < aheadDs) { aheadDs = ds; ahead = j; }
            else if (ds < -0.5f && ds > -10f && MathF.Abs(dd) < 3.2f && -ds < behindDs) { behindDs = -ds; behind = j; }
            else if (MathF.Abs(ds) <= 2.5f && MathF.Abs(dd) is > 1.5f and < 3.4f && MathF.Abs(dd) < sideDd) { sideDd = MathF.Abs(dd); side = j; }
        }

        if (ahead >= 0) k.BotBehind++; else k.BotBehind = Math.Max(0, k.BotBehind - 3);
        int patience = (int)(10 + 80 * pr.Draft * (1f - 0.6f * pr.Aggression));
        if (k.BotPassTicks > 0)
        {
            k.BotPassTicks--;
            int j = k.BotPassWho;
            var o = _k[j];
            float ds = o.Tp.S - s;
            if (!m.IsOpen) ds -= MathF.Round(ds / m.Length) * m.Length;
            if (o.M != m || ds < -4f || ds > 30f) k.BotPassTicks = 0;
            else want = o.Tp.D + k.BotPassSide * 2.7f - m.LineOffset(s);
        }
        else if (ahead >= 0 && (k.BotBehind > patience || Speed(_k[ahead]) < Speed(k) - 2f))
        {
            var o = _k[ahead];
            var (lo, hi, _) = m.LineBand(o.Tp.S);
            float roomL = (o.Tp.D - 2.7f) - lo, roomR = hi - (o.Tp.D + 2.7f);
            float inside = Math.Clamp(m.LineCurvature(o.Tp.S + 25f) * 80f, -1f, 1f);     // + = the next corner turns right: the inside is right
            float score = (roomR - roomL) * 0.5f + pr.PassSide * 0.5f + inside * pr.Aggression * 1.5f;
            k.BotPassSide = score >= 0f ? 1 : -1;
            k.BotPassWho = ahead;
            k.BotPassTicks = (int)(70 + 90 * pr.Aggression);
            k.BotBehind = 0;
            want = o.Tp.D + k.BotPassSide * 2.7f - m.LineOffset(s);
        }
        else if (level != BotSkill.Easy && pr.Aggression > 0.6f && behind >= 0 && MathF.Abs(m.LineCurvature(s + 10f)) < 1f / 120f)
        {
            // cover the line: drift toward the kart behind, a little
            float dd = _k[behind].Tp.D - myD;
            want += Math.Clamp(dd, -1.2f, 1.2f) * (pr.Aggression - 0.6f) * 2.5f;
        }
        if (side >= 0 && pr.Aggression > 0.72f && level != BotSkill.Easy && k.BotPassTicks == 0)
            want += MathF.Sign(_k[side].Tp.D - myD) * 0.9f * (pr.Aggression - 0.72f) / 0.28f;      // lean on the kart alongside

        // mistakes: run wide, brake late, lift (low consistency, lower levels)
        if (k.BotMistake > 0) k.BotMistake--;
        else
        {
            double rate = level switch { BotSkill.Easy => 1.0 / 700, BotSkill.Normal => (1.25 - skill) / 1800, BotSkill.Hard => 1.0 / 4500, _ => 1.0 / 9000 };
            if (rng.NextDouble() < rate * (1.3 - pr.Consistency) && TickNo > 6 * Hz)
            {
                int kind = rng.Next(3);
                float kap = m.LineCurvature(s + 20f);
                if (kind == 1 && MathF.Abs(kap) < 1f / 150f) kind = 0;
                k.BotMistakeKind = kind;
                k.BotMistake = kind == 2 ? 18 + rng.Next(20) : 45 + rng.Next(50);
                float outward = MathF.Abs(kap) > 1f / 300f ? -MathF.Sign(kap) : (rng.Next(2) == 0 ? -1f : 1f);
                k.BotMistakeOff = outward * (1.2f + 1.2f * (float)rng.NextDouble());
            }
        }
        if (k.BotMistake > 0 && k.BotMistakeKind == 0) want += k.BotMistakeOff;

        // ease toward it (faster when a pass is on)
        float rate2 = k.BotPassTicks > 0 ? 0.07f : 0.04f;
        k.BotLat += Math.Clamp(want - k.BotLat, -rate2, rate2);
    }

    private static float Speed(Kart k) => MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz);

    /// <summary>
    /// The bot's own sideways shift from its planned line at <paramref name="s"/> on piece <paramref name="m"/>: its lane, faded in corners (by its apex trait),
    /// plus a tighter or wider apex, kept inside the racing line's band and faded to nothing where the line must be exact and next to the mouths of shortcuts
    /// it does not take. <paramref name="baseOff"/> is the planned offset there (the racing line, bent for speed strips): the shift fades while that bend is on.
    /// </summary>
    private float PersonalShift(Kart k, RallyTrackModel m, float s, float baseOff)
    {
        if (DebugPlainBots) return 0f;
        var pr = k.Pers;
        var (lo, hi, free) = m.LineBand(s);
        if (free <= 0f) return 0f;
        float line = m.LineOffset(s);
        float kap = m.LineCurvature(s);
        float hold = 1f / (1f + Sq(MathF.Abs(kap) * (35f + 90f * pr.Apex)));
        if (k.BotPassTicks > 0) hold = MathF.Max(hold, 0.65f);
        float lane = k.BotLat * hold;
        if (k.BotPassTicks == 0)
        {
            // a narrow road squeezes every lane in proportion (clipping them at the band's edge would stack them all in one lane there)
            float room = lane >= 0f ? hi - line : line - lo;
            lane *= Math.Clamp(room / (BotLaneSpan + 0.8f), 0f, 1f);
        }
        float shift = lane + (pr.Apex - 0.45f) * 1.5f * Math.Clamp(kap * 70f, -1f, 1f);
        bool wide = k.BotMistake > 0 && k.BotMistakeKind == 0;
        float lo2 = wide ? lo - 1.2f : lo, hi2 = wide ? hi + 1.2f : hi;
        shift = Math.Clamp(line + shift, MathF.Min(lo2, line), MathF.Max(hi2, line)) - line;
        float strip = 1f - Math.Clamp(MathF.Abs(baseOff - line) / 1.2f, 0f, 1f);
        return shift * free * strip * MouthFade(k, m, s);
    }

    /// <summary>1, or less within 30 m of the fork or merge of a shortcut that this bot is not taking (so it does not wander into its mouth).</summary>
    private float MouthFade(Kart k, RallyTrackModel m, float s)
    {
        if (m != _m || _pieces.Length < 2) return 1f;
        float f = 1f;
        for (int r = 1; r < _pieces.Length; r++)
        {
            if (k.BotChoice[r] == 1) continue;
            var p = _pieces[r];
            float d1 = MathF.Abs(RelAhead(m, p.FromS, s)), d2 = MathF.Abs(RelAhead(m, p.ToS, s));
            f = MathF.Min(f, Math.Clamp((MathF.Min(d1, d2) - 8f) / 22f, 0f, 1f));
        }
        return f;
    }

    /// <summary>The point at <paramref name="s"/> on the line this bot drives: the planned line (<see cref="StripLinePoint"/>: the racing line, bent for
    /// speed strips) moved sideways by its own shift.</summary>
    private (float X, float Z) BotLinePoint(Kart k, RallyTrackModel m, float s)
    {
        var (bx, bz) = StripLinePoint(k, m, s);
        if (DebugPlainBots) return (bx, bz);
        var c = m.PositionAt(s, 0f);
        float nx = -c.Tz, nz = c.Tx;                                 // unit normal, + right
        float baseOff = (bx - c.X) * nx + (bz - c.Z) * nz;
        float sh = PersonalShift(k, m, s, baseOff);
        return (bx + nx * sh, bz + nz * sh);
    }

    /// <summary>Probability (0..1) that this bot takes a shortcut it would take with probability <paramref name="p"/> by skill alone: risk appetite shifts it,
    /// and so does the kart just ahead: a bot right behind another one leans to the other way round.</summary>
    private float PersonalTake(int i, Kart k, int r, float p)
    {
        if (DebugPlainBots) return p;
        var pr = k.Pers;
        p = Math.Clamp(p * 0.85f + (pr.Risk - 0.5f) * 0.9f, 0.03f, 0.97f);
        float s = k.Tp.S;
        for (int j = 0; j < N; j++)
        {
            if (j == i) continue;
            var o = _k[j];
            if (o.M != _m || o.BotChoice.Length <= r || o.BotChoice[r] == 0) continue;
            float ds = RelAhead(_m, o.Tp.S, s);
            if (ds > 0f && ds < 25f) { p = Math.Clamp(p + (o.BotChoice[r] == 1 ? -0.2f : 0.2f), 0.03f, 0.97f); break; }
        }
        return p;
    }
}
