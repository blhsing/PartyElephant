using PartyElephant.Core.Contracts;

namespace PartyElephant.Core.Minigames;

// Bots for Jingle Pop. They walk the arena's navigation grid (PopNav: BFS distance fields re-planned about every half second, staggered per bot, hazards and
// open edges avoided), hunt the weakest rival they can see, flee when they are down to one balloon, keep inside the closing zone, fetch item boxes while their
// hands are empty, use their items and talent by simple rules, and drive gremlins at the rivals with the fewest gremlins on them (at most three each).
// Skill changes the noise on the steering, the top speed they dare, how often they stall, and whether they use talents and fight at close range.
// With personalities on (JinglePopPersonality.cs, the default) the goal after the zone and a flight comes from the bot's style, home ground and its own
// prey and box choices, which share the rivals and boxes out between the bots.
public partial class JinglePop
{
    private int[] _botQueue = [];

    private float BotSkillOf(int i, BotSkill level)
    {
        float t = Trait(i, 0x5C11);
        return level switch { BotSkill.Easy => 0.15f + 0.35f * t, BotSkill.Normal => 0.4f + 0.4f * t, BotSkill.Hard => 0.8f + 0.15f * t, _ => 1f };
    }

    public override PlayerInput BotInput(int playerId, Random rng, BotSkill level)
    {
        if (!Index.TryGetValue(playerId, out int i)) return PlayerInput.Idle;
        var k = _k[i];
        if (Gone[i] || k.State is not (KS.Alive or KS.Gremlin)) return PlayerInput.Idle;
        float skill = BotSkillOf(i, level);
        var nav = _m.Nav;
        if (_botQueue.Length < nav.Count) _botQueue = new int[nav.Count];
        float fx = MathF.Sin(k.Psi), fz = -MathF.Cos(k.Psi);
        float speed = MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz);

        if (k.State == KS.Gremlin) return GremlinBot(i, k, level, skill, rng);

        // ----- stuck recovery -----
        if (k.BotMode > 0)
        {
            k.BotMode--;
            return Drive(k.BotPhase, false, true, 0);
        }
        if (TickNo > 240 && k.Grounded && k.SpinTicks == 0 && speed < 1.6f && k.GhostTicks == 0) k.BotStuck++; else k.BotStuck = Math.Max(0, k.BotStuck - 2);
        if (k.BotStuck > 60) { k.BotStuck = 0; k.BotMode = 50; k.BotPhase = (TickNo / 60 + i) % 2 == 0 ? -1 : 1; }

        // lapses of attention for the weak
        if (k.BotLapse > 0) { k.BotLapse--; return Drive(0, true, false, 0); }
        if (level == BotSkill.Easy && rng.NextDouble() < 0.0015) { k.BotLapse = 25 + rng.Next(40); }

        // ----- goal -----
        int me = nav.NodeAt(k.X, k.Z, k.Y);
        float closed = ClosedRadiusAt(TickNo);
        float nextR; float tnext = NextCloseSeconds(out nextR);
        float safeR = (tnext >= 0 && tnext < 14f ? MathF.Min(closed, nextR) : closed) - 6f;
        float rho = MathF.Sqrt(k.X * k.X + k.Z * k.Z);
        int threat = -1; float threatD = float.MaxValue; int prey = -1; float preyScore = float.MaxValue;
        for (int j = 0; j < N; j++)
        {
            if (j == i) continue;
            var o = _k[j];
            if (o.State == KS.Alive && o.GhostTicks == 0)
            {
                float dx = o.X - k.X, dz = o.Z - k.Z, d = MathF.Sqrt(dx * dx + dz * dz);
                if (MathF.Abs(o.Y - k.Y) < 2f)
                {
                    if (d < threatD && (o.RamTicks > 0 || o.Balloons >= 2)) { threatD = d; threat = j; }
                    float score = d + o.Balloons * 12f + (o.Invuln > 0 ? 40f : 0f) + (o.Shield > 0 ? 25f : 0f) + (o.Holly > 0 ? 60f : 0f) - (o.Balloons == 1 ? 15f : 0f);
                    if (d < 70f && score < preyScore) { preyScore = score; prey = j; }
                }
            }
        }
        // cap the number of bots after one person to keep it fair: skip the prey that the lower bot indexes are already after (every 4th)
        bool flee = k.Balloons <= 1 && threat >= 0 && threatD < 32f && level != BotSkill.Easy;
        if (!DebugPlainBots && level != BotSkill.Easy)        // the cautious flee from farther, an evader already with two balloons left
            flee = threat >= 0 && threatD < 32f * (1.3f - 0.6f * k.Pers.Risk) && (k.Balloons <= 1 || (k.Pers.Style == PopBotStyle.Evader && k.Balloons <= 2));
        int goalNode = -1; float aimX = 0, aimZ = 0; bool direct = false; string mode = "hunt";

        if (rho > safeR && !Practice) { mode = "zone"; goalNode = nav.NodeAt(-k.X / MathF.Max(rho, 1f) * MathF.Max(safeR - 6f, 6f), -k.Z / MathF.Max(rho, 1f) * MathF.Max(safeR - 6f, 6f), k.Y); }
        else if (flee)
        {
            mode = "flee";
            var o = _k[threat];
            float ax = k.X - o.X, az = k.Z - o.Z, l = MathF.Sqrt(ax * ax + az * az) + 1e-3f;
            float fr = MathF.Max(8f, MathF.Min(safeR - 4f, 40f));
            float gx = Math.Clamp(k.X + ax / l * 30f, -fr, fr), gz = Math.Clamp(k.Z + az / l * 30f, -fr, fr);
            goalNode = nav.NodeAt(gx, gz, k.Y);
        }
        // (the item play-test's current tester hunts plainly: the item or talent it was handed wants a rival in front)
        else if (!DebugPlainBots && !(_itOn && i == _itKart)) PersonalGoal(i, k, level, me, safeR, threat, threatD, ref goalNode, ref aimX, ref aimZ, ref direct, ref mode, ref prey);
        else if (EmptyHanded(k) && BestBox(i, k, out int bx))
        {
            mode = "box";
            var (px, pz) = _m.BoxPos(_m.Boxes[bx], _clock);
            goalNode = nav.NodeAt(px, pz, _m.Boxes[bx].Y);
            aimX = px; aimZ = pz;
        }
        else if (prey >= 0)
        {
            var o = _k[prey];
            float dx = o.X - k.X, dz = o.Z - k.Z, d = MathF.Sqrt(dx * dx + dz * dz);
            aimX = o.X + o.Vx * 0.35f; aimZ = o.Z + o.Vz * 0.35f;
            goalNode = nav.NodeAt(o.X, o.Z, o.Y);
            direct = d < 24f && MathF.Abs(o.Y - k.Y) < 1.2f && SafeLine(k, aimX, aimZ);
            k.BotTarget = prey;
        }
        else { mode = "centre"; goalNode = nav.NodeAt(0, 0, _m.Data.SpawnY); if (goalNode < 0) goalNode = me; }

        k.BotGoal = mode;
        // ----- path -----
        if (!direct && goalNode >= 0 && me >= 0)
        {
            if (k.BotDist == null || k.BotDist.Length != nav.Count) { k.BotDist = new int[nav.Count]; k.BotDistGoal = -2; }
            bool need = k.BotDistGoal != goalNode || TickNo - k.BotDistTick > 30;
            if (need && (k.BotDistGoal != goalNode || (TickNo + i) % 30 == 0))
            {
                nav.Distances(goalNode, k.BotDist, _botQueue, avoidDanger: true);
                if (k.BotDist[me] == int.MaxValue) nav.Distances(goalNode, k.BotDist, _botQueue, avoidDanger: false);
                k.BotDistGoal = goalNode; k.BotDistTick = TickNo;
            }
            int cur = me;
            if (k.BotDist[cur] == int.MaxValue)
            {
                // off the grid (a ramp, a platform): drive at the goal
                aimX = nav.NodeX[goalNode]; aimZ = nav.NodeZ[goalNode];
            }
            else
            {
                int steps = k.BotDist[cur] <= 2 ? 0 : 2;
                for (int s = 0; s < steps; s++) { int nx = nav.Downhill(cur, k.BotDist); if (nx < 0) break; cur = nx; }
                if (cur == me && k.BotDist[me] > 0) { int nx = nav.Downhill(me, k.BotDist); if (nx >= 0) cur = nx; }
                if (k.BotDist[me] <= 1 && mode != "box" && prey >= 0 && mode == "hunt") { aimX = _k[prey].X; aimZ = _k[prey].Z; }
                else if (k.BotDist[me] <= 1 && mode == "box") { }
                else { aimX = nav.NodeX[cur]; aimZ = nav.NodeZ[cur]; }
            }
        }
        else if (goalNode >= 0 && !direct) { aimX = nav.NodeX[goalNode]; aimZ = nav.NodeZ[goalNode]; }
        if (!DebugPlainBots && !direct && mode is "hunt" or "roam" or "guard" or "box"
            && (mode != "box" || Dist2(aimX, aimZ, k.X, k.Z) > 12f * 12f) && (mode != "hunt" || prey < 0 || Dist2(_k[prey].X, _k[prey].Z, k.X, k.Z) > 15f * 15f))
            SideStep(i, k, ref aimX, ref aimZ);

        float err = RallyTrackModel.Wrap(MathF.Atan2(aimX - k.X, -(aimZ - k.Z)) - k.Psi);
        float noiseAmp = level switch { BotSkill.Easy => 0.25f, BotSkill.Normal => 0.1f, BotSkill.Hard => 0.03f, _ => 0f };
        k.BotNoise = k.BotNoise * 0.93f + ((float)rng.NextDouble() - 0.5f) * noiseAmp;
        float steer = Math.Clamp(err * 2.4f - k.Om * 0.06f + k.BotNoise, -1f, 1f);

        bool brake = false, acc = true;
        float topFrac = level switch { BotSkill.Easy => 0.7f, BotSkill.Normal => 0.88f, _ => 1f };
        if (speed > k.Car.Top * topFrac && !(k.BoostTicks > 0)) acc = false;
        if (MathF.Abs(err) > 1.3f && speed > 7f) { acc = false; brake = speed > 11f; }
        if (!k.Grounded) { acc = false; steer *= 0.3f; }
        // never drive off an edge that the path does not ask for: look ahead
        if (k.Grounded && speed > 4f && !SafeLine(k, k.X + fx * (3f + speed * 0.28f), k.Z + fz * (3f + speed * 0.28f)) && mode != "box")
        { acc = false; brake = speed > 6f; steer = Math.Clamp(err * 2.4f, -1f, 1f); if (MathF.Abs(err) < 0.4f) steer = (k.BotPhase == 0 ? 1f : k.BotPhase) * 0.8f; }
        else k.BotPhase = (TickNo / 90 + i) % 2 == 0 ? -1 : 1;
        // standstill facing away: the brake spins the kart round
        if (speed < 1f && MathF.Abs(err) > 2.4f && k.Grounded) { acc = false; brake = true; steer = 0; }

        // ----- items and talents -----
        Buttons btn = (acc ? Buttons.A : Buttons.None) | (brake ? Buttons.B : Buttons.None);
        if (k.BotUseCd > 0) k.BotUseCd--;
        else if (!_itOn && WantsItem(i, k, level, skill, prey, rng, out bool back))
        {
            btn |= Buttons.C;
            // a snowball at a chaser: brake (B without A) on the throw tick, so it flies backward
            if (back) btn = (btn & ~Buttons.A) | Buttons.B;
            bool snow = ReadyItem(k) is PopItems.Snowball or PopItems.TripleSnowball;
            k.BotUseCd = snow ? 70 + rng.Next(40) + (DebugPlainBots ? 0 : (int)(40 * k.Pers.Patience))
                : 40 + rng.Next(20) + (DebugPlainBots ? 0 : (int)(40 * k.Pers.Patience));
        }
        else if (!_itOn && level != BotSkill.Easy && k.TalentCd == 0 && WantsTalent(i, k, prey, threat, threatD)) { btn |= Buttons.D; k.BotUseCd = 40; }
        return new PlayerInput(steer, 0f, btn, 0f, 0f, 0f, TickNo + 1);
    }

    private PlayerInput Drive(float steer, bool accel, bool brake, Buttons extra) =>
        new(Math.Clamp(steer, -1f, 1f), 0f, (accel ? Buttons.A : Buttons.None) | (brake ? Buttons.B : Buttons.None) | extra, 0, 0, 0, TickNo + 1);

    private bool EmptyHanded(Kart k) => k.Item[0] < 0 || k.Item[1] < 0;

    private bool BestBox(int i, Kart k, out int best)
    {
        best = -1; float bd = 55f * 55f;
        for (int b = 0; b < _m.Boxes.Length; b++)
        {
            if (_boxReady[b] > TickNo + 60) continue;
            var box = _m.Boxes[b];
            if (box.Risky && k.Balloons <= 1) continue;
            var (bx, bz) = _m.BoxPos(box, _clock);
            if (bx * bx + bz * bz > MathF.Pow(ClosedRadiusAt(TickNo) - 5f, 2) && !Practice) continue;
            float dx = bx - k.X, dz = bz - k.Z, d = dx * dx + dz * dz + MathF.Abs(box.Y - k.Y) * 20f;
            if (d < bd) { bd = d; best = b; }
        }
        return best >= 0;
    }

    /// <summary>Sample spacing (m) of <see cref="SafeLine"/>.</summary>
    public const float SafeLineStep = 1.5f;

    /// <summary>True when the straight line to the point stays on ground (samples every <see cref="SafeLineStep"/> m, following the ground up a ramp),
    /// so a hunt does not run off an edge, and meets no wall: no solid, no step or bank too steep to drive up (the side of a hill, a ramp or a ledge).</summary>
    private bool SafeLine(Kart k, float x, float z)
    {
        float dx = x - k.X, dz = z - k.Z, y = k.Y;
        int n = Math.Max(4, (int)MathF.Ceiling(MathF.Sqrt(dx * dx + dz * dz) / SafeLineStep));
        for (int s = 1; s <= n; s++)
        {
            float px = k.X + dx * s / n, pz = k.Z + dz * s / n;
            var g = _m.GroundAt(px, pz, y + PopArenaModel.StepUp, _dyn);
            if (!g.Has || g.Y < y - 1.2f) return false;
            if (_m.Data.Rim.Kind == "wall" && px * px + pz * pz > MathF.Pow(_m.RimRadius - 1.5f, 2)) return false;
            if (HitsSolid(px, pz, g.Y + 0.3f)) return false;
            if (!float.IsNaN(_m.SurfaceIn(px, pz, g.Y + PopArenaModel.StepUp, g.Y + PopArenaModel.KartRoof, _dyn)) || _m.Scenery.Blocked(px, pz, g.Y, 0.5f)) return false;
            y = g.Y;
        }
        return true;
    }

    /// <summary>The item button C would use (slot 1 when ready, else slot 2), or -1.</summary>
    private static int ReadyItem(Kart k) => k.Item[0] >= 0 && k.Roulette[0] == 0 ? k.Item[0] : k.Item[1] >= 0 && k.Roulette[1] == 0 ? k.Item[1] : -1;

    private bool WantsItem(int i, Kart k, BotSkill level, float skill, int prey, Random rng, out bool back)
    {
        back = false;
        int item = ReadyItem(k);
        if (item < 0) return false;
        if (level == BotSkill.Easy && rng.NextDouble() > 0.35) return false;
        if (item is PopItems.Snowball or PopItems.TripleSnowball)
        {
            // throw often: at a rival in the aim assist's cone ahead, backward at a chaser close behind, and (the plain snowball) now and then at
            // anyone roughly ahead; the Triple Snowball keeps its orbit as a guard unless a shot is good
            bool single = item == PopItems.Snowball;
            int fwd = FindTargetDir(i, k.Psi, SnowballAssist * 1.2f, single ? 36f : 30f);
            if (fwd >= 0) return true;
            int chaser = FindTargetDir(i, k.Psi + MathF.PI, SnowballAssist * 1.4f, single ? 22f : 14f);
            if (chaser >= 0 && k.Grounded) { back = true; return true; }
            return single && FindTargetDir(i, k.Psi, 0.4f, 24f) >= 0 && rng.NextDouble() < 0.1;
        }
        float fx = MathF.Sin(k.Psi), fz = -MathF.Cos(k.Psi);
        int ahead = FindTarget(i, 0.3f, 40f), wide = FindTarget(i, 0.6f, 70f);
        float r = ItemReach(k), guard = DebugPlainBots ? 1f : k.Pers.Style == PopBotStyle.Evader ? 1.35f : k.Pers.Style == PopBotStyle.Hunter ? 0.8f : 1f;
        float nearest = float.MaxValue; int behind = -1;
        for (int j = 0; j < N; j++)
        {
            var o = _k[j];
            if (j == i || o.State != KS.Alive) continue;
            float dx = o.X - k.X, dz = o.Z - k.Z, d = MathF.Sqrt(dx * dx + dz * dz);
            if (d < nearest) nearest = d;
            if (d < 14f && dx * fx + dz * fz < 0 && MathF.Abs(o.Y - k.Y) < 2f) behind = j;
        }
        switch (item)
        {
            case PopItems.CocoaTurbo:
            case PopItems.TripleCocoa: return ahead >= 0 && DistTo(k, ahead) < 24f * r;
            case PopItems.Robin: return wide >= 0;
            case PopItems.SnowCannon: return ahead >= 0 && DistTo(k, ahead) < MathF.Min(34f * r, 40f);
            case PopItems.Fruitcake: return ahead >= 0 && DistTo(k, ahead) < 20f * r;
            case PopItems.Firecrackers: return ahead >= 0 && DistTo(k, ahead) is > 6f and < 16f;
            case PopItems.PresentBomb:
            case PopItems.EggnogSlick:
            case PopItems.JackInBox: return behind >= 0;
            case PopItems.BaubleShield: return nearest < 22f * guard && (k.Balloons <= 2 || skill > 0.6f) || IncomingRobin(i);
            case PopItems.MirrorStar: return nearest < 26f * guard && k.Balloons <= 3 || IncomingRobin(i);
            case PopItems.HollyWreath: return nearest < 9f;
            case PopItems.SpareBalloon: return nearest > 28f && k.Balloons < MaxBalloons;
            case PopItems.MistletoeMagnet: return true;
            case PopItems.WindUpKey: return GremlinCount > 0 && NearGremlin(k, 30f);
        }
        return false;
    }

    private float DistTo(Kart k, int j) { float dx = _k[j].X - k.X, dz = _k[j].Z - k.Z; return MathF.Sqrt(dx * dx + dz * dz); }
    private bool IncomingRobin(int i) { foreach (var p in _projs) if (p.Type == TyRobin && p.Owner != i && p.Target == i) return true; return false; }
    private bool NearGremlin(Kart k, float r)
    {
        foreach (var g in _k) if (g.State == KS.Gremlin) { float dx = g.X - k.X, dz = g.Z - k.Z; if (dx * dx + dz * dz < r * r) return true; }
        return false;
    }

    private bool WantsTalent(int i, Kart k, int prey, int threat, float threatD)
    {
        switch (PopTalents.Ids[k.Talent])
        {
            case "sugarRush": return prey >= 0 && DistTo(k, prey) < 22f && FindTarget(i, 0.3f, 24f) >= 0;
            case "groupHug": { int c = 0; for (int j = 0; j < N; j++) if (j != i && _k[j].State == KS.Alive && _k[j].GhostTicks == 0 && DistTo(k, j) < KartTalents.HugRange - 1f) c++; return c >= 2; }   // two or more rivals to bump into each other
            case "iceRink": return threat >= 0 && threatD < 8f;
            case "towHook": return FindTarget(i, 0.4f, 40f) >= 0 && DistTo(k, FindTarget(i, 0.4f, 40f)) > 12f;
            case "sootCloud": { int c = 0; for (int j = 0; j < N; j++) if (j != i && _k[j].State == KS.Alive && DistTo(k, j) < 11f) c++; return c >= 2; }
            case "switcheroo": return k.ZoneTicks > 0 && FindTarget(i, 0.6f, 35f) >= 0;
        }
        return false;
    }

    // ---------------- gremlins ----------------

    private PlayerInput GremlinBot(int i, Kart k, BotSkill level, float skill, Random rng)
    {
        if (k.Wound > 0) return Drive(0, true, false, 0);
        // target: the rival with the fewest balloons that has fewer than three gremlins on it
        if ((TickNo + i) % 30 == 0 || k.GremTarget < 0 || k.GremTarget >= N || _k[k.GremTarget].State != KS.Alive)
        {
            int best = -1; float bs = float.MaxValue;
            for (int j = 0; j < N; j++)
            {
                var o = _k[j];
                if (j == i || o.State != KS.Alive || o.GhostTicks > 0) continue;
                int on = 0; for (int g = 0; g < N; g++) if (g != i && _k[g].State == KS.Gremlin && _k[g].GremTarget == j) on++;
                if (on >= 3) continue;
                float dx = o.X - k.X, dz = o.Z - k.Z;
                float sc = MathF.Sqrt(dx * dx + dz * dz) * 0.4f + o.Balloons * 10f + on * 14f + (o.Holly > 0 ? 80f : 0f) + (o.Shield > 0 ? 25f : 0f)
                    + (DebugPlainBots ? 0f : 12f * Trait(i, 0x6C00 + (uint)j));             // gremlins have favourites too
                if (sc < bs) { bs = sc; best = j; }
            }
            k.GremTarget = best;
        }
        if (k.GremTarget < 0) return Drive(0.4f, true, false, 0);
        var t = _k[k.GremTarget];
        float tx = t.X + t.Vx * 0.3f, tz = t.Z + t.Vz * 0.3f;
        float err = RallyTrackModel.Wrap(MathF.Atan2(tx - k.X, -(tz - k.Z)) - k.Psi);
        float d2 = (t.X - k.X) * (t.X - k.X) + (t.Z - k.Z) * (t.Z - k.Z);
        float steer = Math.Clamp(err * 2.6f, -1f, 1f);
        Buttons b = Buttons.A;
        if (d2 < 14f * 14f && k.DashCd == 0 && MathF.Abs(err) < 0.35f && level != BotSkill.Easy) b |= Buttons.C;
        // keep off the edge
        float fx = MathF.Sin(k.Psi), fz = -MathF.Cos(k.Psi);
        var g2 = _m.GroundAt(k.X + fx * 5f, k.Z + fz * 5f, k.Y + PopArenaModel.StepUp, _dyn);
        if (!g2.Has) steer = Math.Clamp(-k.X * fz + k.Z * fx > 0 ? 1f : -1f, -1f, 1f);
        else
        {
            // and round a wall (the side of a hill, a ramp or a ledge) rather than into it
            float ax = k.X + fx * 4f, az = k.Z + fz * 4f;
            if (_m.Scenery.Blocked(ax, az, k.Y, 0.3f) || !float.IsNaN(_m.SurfaceIn(ax, az, k.Y + PopArenaModel.StepUp, k.Y + PopArenaModel.KartRoof, _dyn))) steer = steer >= 0f ? 1f : -1f;
        }
        return new PlayerInput(steer, 0f, b, 0f, 0f, 0f, TickNo + 1);
    }
}
