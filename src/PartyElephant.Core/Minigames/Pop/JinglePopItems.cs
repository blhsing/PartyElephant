using PartyElephant.Core.Contracts;
namespace PartyElephant.Core.Minigames;

/// <summary>The six talents of Jingle Pop (one per player, recharged every 40 s; button D). The same list as <see cref="KartTalents"/> (shared with Jingle Rally).</summary>
public static class PopTalents
{
    public static readonly string[] Ids = KartTalents.Ids;
}

/// <summary>The 17 battle items (ids are the wire numbers It0/It1; docs/POP.md).</summary>
public static class PopItems
{
    public const int CocoaTurbo = 0, TripleCocoa = 1, TripleSnowball = 2, Robin = 3, PresentBomb = 4, EggnogSlick = 5, Fruitcake = 6, BaubleShield = 7, MirrorStar = 8, JackInBox = 9,
        HollyWreath = 10, SpareBalloon = 11, Firecrackers = 12, MistletoeMagnet = 13, WindUpKey = 14, SnowCannon = 15, Snowball = 16;

    public static readonly string[] Names =
    [
        "cocoaTurbo", "tripleCocoa", "tripleSnowball", "robin", "presentBomb", "eggnogSlick", "fruitcake", "baubleShield", "mirrorStar", "jackInBox", "hollyWreath", "spareBalloon",
        "firecrackers", "mistletoeMagnet", "windUpKey", "snowCannon", "snowball",
    ];

    /// <summary>Weights per item for a kart with 3-4 balloons, 2 balloons, 1 balloon (trailing karts get defence and comeback items, leaders get attack items).
    /// The single Snowball is the staple: about a third of all draws in every column, with or without the Wind-Up Key (tests: MinigamePopSnowballTests).</summary>
    public static readonly int[][] Odds =
    [
        [14, 12, 8],    // cocoaTurbo
        [4, 8, 12],     // tripleCocoa
        [14, 10, 6],    // tripleSnowball (three orbit and guard; less common for trailing karts)
        [6, 10, 14],    // robin
        [10, 10, 8],    // presentBomb
        [10, 8, 6],     // eggnogSlick
        [8, 6, 4],      // fruitcake
        [3, 8, 16],     // baubleShield
        [2, 5, 12],     // mirrorStar
        [8, 8, 10],     // jackInBox
        [5, 8, 12],     // hollyWreath
        [0, 6, 10],     // spareBalloon
        [6, 8, 8],      // firecrackers
        [5, 6, 8],      // mistletoeMagnet
        [4, 5, 6],      // windUpKey (only while a gremlin is out)
        [3, 7, 12],     // snowCannon
        [50, 60, 72],   // snowball (single throw; the staple)
    ];
}

public partial class JinglePop
{
    private sealed class Proj
    {
        public int Id, Type, Owner, Target = -1, Age, Life, Bounces;
        public float X, Y, Z, Vx, Vz, Vy, X2, Z2, Aux;
        /// <summary>Its loose body (JinglePop.Loose.cs: a spill's bottle, an unarmed bomb or jack-in-the-box), -1 none.</summary>
        public int Body = -1;
    }

    private readonly List<Proj> _projs = new();
    private int _nextProjId = 1, _pickupSeq;

    private const int TySnowball = 1, TyRobin = 2, TyBomb = 3, TySlick = 4, TyFruitcake = 5, TyFirecracker = 6, TyCannon = 7, TyRink = 9, TyJack = 10;

    public static string ItemName(int item) => item >= 0 && item < PopItems.Names.Length ? PopItems.Names[item] : "";
    public static int ItemIndex(string? name) => name == null ? -1 : Array.IndexOf(PopItems.Names, name);

    // ---------------- picking up ----------------

    /// <summary>An item box comes back this long after it is taken (3 s).</summary>
    public const int BoxRespawnTicks = 2 * Hz;   // a taken box is back after 2 s
    /// <summary>A box is taken when the kart's footprint comes this close to its centre: the 1.5 m carton's half size (0.75 m, as the TV draws it) and a few centimetres.</summary>
    public const float BoxTouchRadius = 0.8f;

    /// <summary>Charges an item comes with.</summary>
    public static int ItemCharges(int item) => item is PopItems.TripleCocoa or PopItems.TripleSnowball or PopItems.SnowCannon ? 3 : 1;

    private void PickUp(int i, int box, int slot)
    {
        var k = _k[i];
        if (box >= 0) _boxReady[box] = TickNo + BoxRespawnTicks;
        int col = k.Balloons >= 3 ? 0 : k.Balloons == 2 ? 1 : 2;
        bool grem = GremlinCount > 0;
        int total = 0;
        for (int it = 0; it < PopItems.Odds.Length; it++) total += Weight(it, col, grem);
        float r = Trait(i, (uint)(0x17E3 + _pickupSeq * 977)) * total;
        _pickupSeq++;
        int pick = 0;
        for (int it = 0; it < PopItems.Odds.Length; it++)
        {
            int w = Weight(it, col, grem);
            if (w <= 0) continue;
            pick = it;
            if (r < w) break;
            r -= w;
        }
        k.Item[slot] = pick; k.Charges[slot] = ItemCharges(pick);
        k.Roulette[slot] = Hz;
        Emit("item", i, pick);
        Haptic(i, Haptics.Tap, 0.6f);
    }

    /// <summary>Odds weight of an item for a kart (used by the pick and by tests).</summary>
    public static int Weight(int item, int column, bool gremlinsOut) => item == PopItems.WindUpKey && !gremlinsOut ? 0 : PopItems.Odds[item][Math.Clamp(column, 0, 2)];

    private void ClearItems(Kart k)
    {
        k.Item[0] = k.Item[1] = -1; k.Charges[0] = k.Charges[1] = 0; k.Roulette[0] = k.Roulette[1] = 0; k.Inflate = 0; k.InflateProg = 0;
    }

    private int OrbitCount(Kart k)
    {
        int n = 0;
        for (int s = 0; s < 2; s++) if (k.Item[s] == PopItems.TripleSnowball && k.Roulette[s] == 0) n += k.Charges[s];
        return n;
    }

    private void ConsumeOrbit(Kart k)
    {
        for (int s = 0; s < 2; s++)
            if (k.Item[s] == PopItems.TripleSnowball && k.Roulette[s] == 0 && k.Charges[s] > 0)
            {
                if (--k.Charges[s] <= 0) { k.Item[s] = -1; }
                return;
            }
    }

    // ---------------- using ----------------

    /// <summary>Uses an item. `want` -1 (button C, bots, the item test): slot 1 if it holds a ready item, else slot 2; 1 (button E): slot 2 only.</summary>
    private void OnItemPressed(int i, int want = -1)
    {
        var k = _k[i];
        if (k.State != KS.Alive) return;
        int slot = want == 1 ? (k.Item[1] >= 0 && k.Roulette[1] == 0 ? 1 : -1)
            : k.Item[0] >= 0 && k.Roulette[0] == 0 ? 0 : k.Item[1] >= 0 && k.Roulette[1] == 0 ? 1 : -1;
        if (slot < 0) return;
        int item = k.Item[slot];
        if (item == PopItems.SpareBalloon && k.Inflate > 0) return;
        bool used = Use(i, k, item);
        if (!used) return;
        Emit("itemUse", i, item);
        if (item == PopItems.SpareBalloon) { k.Charges[slot] = 0; }
        else if (--k.Charges[slot] > 0) return;
        k.Item[slot] = -1; k.Charges[slot] = 0;
        if (k.Item[0] < 0 && k.Item[1] >= 0) { k.Item[0] = k.Item[1]; k.Charges[0] = k.Charges[1]; k.Roulette[0] = k.Roulette[1]; k.Item[1] = -1; k.Charges[1] = 0; k.Roulette[1] = 0; }
    }

    private bool Use(int i, Kart k, int item)
    {
        float fx = MathF.Sin(k.Psi), fz = -MathF.Cos(k.Psi);
        switch (item)
        {
            case PopItems.CocoaTurbo: Boost(k, 1.2f, 0.9f); k.RamTicks = Math.Max(k.RamTicks, (int)(1.2f * Hz)); Haptic(i, Haptics.Boost, 0.8f); return true;
            case PopItems.TripleCocoa: Boost(k, 0.8f, 0.8f); k.RamTicks = Math.Max(k.RamTicks, (int)(0.8f * Hz)); Haptic(i, Haptics.Boost, 0.6f); return true;
            case PopItems.Snowball:
            case PopItems.TripleSnowball:
                ThrowSnowball(i, k);
                return true;
            case PopItems.Robin:
                {
                    int t = FindTarget(i, 0.7f, 70f);
                    var p = Spawn(TyRobin, i, k.X + fx * 1.4f, k.Y + 1.4f, k.Z + fz * 1.4f, fx * 26f, fz * 26f, 5 * Hz, t);
                    p.Aux = 26f;
                    return true;
                }
            case PopItems.PresentBomb: { var p = Spawn(TyBomb, i, k.X - fx * 1.8f, k.Y, k.Z - fz * 1.8f, 0, 0, 2 * Hz, -1); p.Aux = 0; return true; }
            case PopItems.EggnogSlick: Spawn(TySlick, i, k.X - fx * 2f, k.Y, k.Z - fz * 2f, 0, 0, 10 * Hz, -1); return true;
            case PopItems.Fruitcake: Spawn(TyFruitcake, i, k.X + fx * 1.8f, k.Y + 0.5f, k.Z + fz * 1.8f, fx * 17f, fz * 17f, 6 * Hz, -1); return true;
            case PopItems.BaubleShield: k.Shield = 8 * Hz; Haptic(i, Haptics.Tap, 0.5f); return true;
            case PopItems.MirrorStar: k.Mirror = 6 * Hz; Haptic(i, Haptics.Tap, 0.5f); return true;
            case PopItems.JackInBox: Spawn(TyJack, i, k.X - fx * 2f, k.Y, k.Z - fz * 2f, 0, 0, 25 * Hz, -1); return true;
            case PopItems.HollyWreath: k.Holly = 6 * Hz; Haptic(i, Haptics.Tap, 0.5f); return true;
            case PopItems.SpareBalloon: k.Inflate = 1; k.InflateProg = 0; return true;
            case PopItems.Firecrackers:
                {
                    var p = Spawn(TyFirecracker, i, k.X + fx * 2.5f, k.Y, k.Z + fz * 2.5f, 0, 0, 50, -1);
                    p.X2 = k.X + fx * 16f; p.Z2 = k.Z + fz * 16f;
                    return true;
                }
            case PopItems.MistletoeMagnet: k.Magnet = 8 * Hz; return true;
            case PopItems.WindUpKey:
                {
                    bool any = false;
                    for (int g = 0; g < N; g++)
                        if (_k[g].State == KS.Gremlin) { _k[g].Wound = 4 * Hz; any = true; Emit2("wound", g, i); }
                    // no gremlin out any more (it rolled while one was): the key winds up the user's own kart, a dash forward
                    if (!any) { Boost(k, TalentDashSeconds, TalentDashStrength); Haptic(i, Haptics.Boost, 0.7f); }
                    return true;
                }
            case PopItems.SnowCannon:
                Spawn(TyCannon, i, k.X + fx * 1.8f, k.Y + 0.9f, k.Z + fz * 1.8f, fx * 42f, fz * 42f, 80, -1);
                k.Vx -= fx * 2f; k.Vz -= fz * 2f;
                return true;
        }
        return false;
    }

    private Proj Spawn(int type, int owner, float x, float y, float z, float vx, float vz, int life, int target)
    {
        var p = new Proj { Id = _nextProjId++, Type = type, Owner = owner, X = x, Y = y, Z = z, Vx = vx, Vz = vz, Life = life, Target = target, X2 = x, Z2 = z };
        _projs.Add(p);
        LooseSpawn(p);
        return p;
    }

    // ---------------- the thrown snowball ----------------

    /// <summary>A thrown snowball (the Snowball item, and each ball fired from the Triple Snowball's orbit): speed (m/s, plus 0.3 of the kart's own speed
    /// along the throw), reach (m, its life), the aim assist cone (half-angle, rad: 12 degrees) and its range, the hit radius (m, plus the kart's).</summary>
    public const float SnowballSpeed = 38f, SnowballRange = 40f, SnowballAssist = 0.21f, SnowballHitRadius = 1.0f;
    public const int SnowballLifeTicks = (int)(SnowballRange / SnowballSpeed * Hz);

    /// <summary>Throws one snowball forward, or backward while the kart brakes (B held without A). The aim assist nudges it toward the nearest
    /// rival inside a 12 degree cone of the throw (leading a moving one). Event <c>throw</c> (P thrower, Q the assisted target or -1, V 1 backward / 0 forward).</summary>
    private void ThrowSnowball(int i, Kart k)
    {
        bool back = k.Brake && !k.Accel;
        float h = k.Psi + (back ? MathF.PI : 0f);
        float dx = MathF.Sin(h), dz = -MathF.Cos(h);
        float along = MathF.Max(SnowballSpeed * 0.6f, SnowballSpeed + 0.3f * (k.Vx * dx + k.Vz * dz));
        int t = FindTargetDir(i, h, SnowballAssist, SnowballRange);
        float sx = k.X + dx * 1.5f, sz = k.Z + dz * 1.5f;
        if (t >= 0)
        {
            // lead the target: where it will be when the ball gets there (two passes), the turn kept inside the cone and a little more
            var o = _k[t];
            float ax = o.X, az = o.Z;
            for (int it = 0; it < 2; it++)
            {
                float tt = MathF.Sqrt((ax - sx) * (ax - sx) + (az - sz) * (az - sz)) / along;
                ax = o.X + o.Vx * tt; az = o.Z + o.Vz * tt;
            }
            float want = MathF.Atan2(ax - sx, -(az - sz));
            h += Math.Clamp(PopGeom.Wrap(want - h), -SnowballAssist * 1.5f, SnowballAssist * 1.5f);
            dx = MathF.Sin(h); dz = -MathF.Cos(h);
        }
        var p = Spawn(TySnowball, i, sx, k.Y + 0.7f, sz, dx * along, dz * along, SnowballLifeTicks, t);
        p.Aux = back ? 1f : 0f;
        Emit2("throw", i, t, back ? 1 : 0);
    }

    /// <summary>The nearest standing rival inside the cone (half-angle <paramref name="cone"/>) round the heading <paramref name="h"/> and within <paramref name="range"/> m.</summary>
    private int FindTargetDir(int i, float h, float cone, float range)
    {
        var k = _k[i];
        float fx = MathF.Sin(h), fz = -MathF.Cos(h), cmin = MathF.Cos(cone);
        int best = -1; float bd = float.MaxValue;
        for (int j = 0; j < N; j++)
        {
            var o = _k[j];
            if (j == i || !Standing(o) || o.State != KS.Alive || MathF.Abs(o.Y - k.Y) > 2.4f) continue;
            float dx = o.X - k.X, dz = o.Z - k.Z, d = MathF.Sqrt(dx * dx + dz * dz);
            if (d > range || d < 1f || (dx * fx + dz * fz) / d < cmin) continue;
            if (d < bd) { bd = d; best = j; }
        }
        return best;
    }

    /// <summary>One tick of a thrown snowball: two half steps against the walls (the glass rim, the solids and everything else that stops a kart:
    /// raised ground, landmarks, the dressing). The first wall bounces it (mirrored about the wall's normal, event <c>snowBounce</c>), the second ends it.
    /// A kart touched on the way (swept, so a fast closing chaser is not skipped) is hit: Hit applies the guards; the ball is gone either way.</summary>
    private bool StepSnowball(Proj p)
    {
        float x0 = p.X, z0 = p.Z;
        for (int s = 0; s < 2; s++)
        {
            float nx = p.X + p.Vx * Dt * 0.5f, nz = p.Z + p.Vz * Dt * 0.5f;
            if (SnowWall(nx, nz, p.Y, out float wx, out float wz))
            {
                if (p.Bounces > 0) { Emit2("snowSplat", p.Owner, -1, p.Id); return false; }
                p.Bounces = 1;
                float vn = p.Vx * wx + p.Vz * wz;
                if (vn < 0f) { p.Vx -= 2f * vn * wx; p.Vz -= 2f * vn * wz; }
                else { p.Vx = -p.Vx; p.Vz = -p.Vz; }
                Emit2("snowBounce", p.Owner, -1, p.Id);
                continue;
            }
            p.X = nx; p.Z = nz;
        }
        // follow the ground up a ramp (never down: off a ledge it flies level), gone after a while over the void
        var g = _m.GroundAt(p.X, p.Z, p.Y + 0.2f, _dyn);
        if (g.Has && g.Y + 0.7f > p.Y) p.Y = g.Y + 0.7f;
        if (!g.Has && p.Age > 20) return false;
        for (int j = 0; j < N; j++)
        {
            if (j == p.Owner) continue;
            var o = _k[j];
            if (MathF.Abs(o.Y + 0.6f - p.Y) > 2.4f) continue;
            bool grem = o.State == KS.Gremlin;
            if (!grem && o.State != KS.Alive) continue;
            float reach = SnowballHitRadius + (grem ? GremlinRadius : KartRadius);
            if (RallyElementRt.DistPointSegment(o.X, o.Z, x0, z0, p.X, p.Z) >= reach) continue;
            if (grem) { DestroyGremlin(j, p.Owner); return false; }
            if (Hit(j, p.Owner, PopCause.Snowball))
            {
                o.Vx += p.Vx * 0.12f; o.Vz += p.Vz * 0.12f;
                Emit2("itemHit", j, p.Owner, PopCause.Snowball);
                Emit2("snowHit", j, p.Owner, (p.Aux > 0.5f ? 1 : 0) | (p.Bounces > 0 ? 2 : 0));
            }
            return false;
        }
        return true;
    }

    /// <summary>True when a snowball at (x, z), flying at height y, meets a wall; (nx, nz) = the wall's outward normal (unit).</summary>
    private bool SnowWall(float x, float z, float y, out float nx, out float nz)
    {
        nx = nz = 0f;
        if (_m.Data.Rim.Kind == "wall" && y < 3.5f + 0.7f)
        {
            float rim = _m.RimRadius - 0.4f, l2 = x * x + z * z;
            if (l2 > rim * rim) { float l = MathF.Sqrt(l2); nx = -x / l; nz = -z / l; return true; }
        }
        if (!SnowBlocked(x, z, y)) return false;
        // the normal: away from the blocked probes round the point
        const int probes = 8; const float r = 0.6f;
        for (int d = 0; d < probes; d++)
        {
            float a = MathF.Tau * d / probes, sx = MathF.Sin(a), sz = -MathF.Cos(a);
            if (SnowBlocked(x + sx * r, z + sz * r, y)) { nx -= sx; nz -= sz; }
        }
        float n = MathF.Sqrt(nx * nx + nz * nz);
        if (n < 1e-3f) return true;          // buried in it: the caller reverses the ball
        nx /= n; nz /= n;
        return true;
    }

    private bool SnowBlocked(float x, float z, float y)
    {
        if (HitsSolid(x, z, y)) return true;
        float gy = y - 0.7f;
        var items = _m.Scenery.Items;
        foreach (int n in _m.Scenery.Near(x, z))
        {
            var it = items[n];
            if (it.Solid >= 0) continue;                         // the solids move: HitsSolid has their pose
            float dx = x - it.X, dz = z - it.Z;
            if (dx * dx + dz * dz > (it.Bound + 0.3f) * (it.Bound + 0.3f)) continue;
            if (it.Hl == 0f && it.Hw == 0f) { if (dx * dx + dz * dz > (it.R + 0.3f) * (it.R + 0.3f)) continue; }
            else
            {
                float sn = MathF.Sin(it.Psi), c = MathF.Cos(it.Psi);
                if (MathF.Abs(dx * sn - dz * c) > it.Hl + 0.3f || MathF.Abs(dx * c + dz * sn) > it.Hw + 0.3f) continue;
            }
            if (_m.Scenery.Stops(it, gy, x, z, x, z)) return true;
        }
        return false;
    }

    /// <summary>The rival the item is aimed at: inside a forward cone (half-angle <paramref name="cone"/> rad) and <paramref name="range"/> m, best score = closeness and alignment.</summary>
    private int FindTarget(int i, float cone, float range)
    {
        var k = _k[i];
        float fx = MathF.Sin(k.Psi), fz = -MathF.Cos(k.Psi);
        int best = -1; float bs = float.MaxValue;
        for (int j = 0; j < N; j++)
        {
            if (j == i || !Standing(_k[j]) || _k[j].State != KS.Alive) continue;
            float dx = _k[j].X - k.X, dz = _k[j].Z - k.Z, d = MathF.Sqrt(dx * dx + dz * dz);
            if (d > range || d < 1f) continue;
            float cos = (dx * fx + dz * fz) / d;
            if (cos < MathF.Cos(cone)) continue;
            float score = d * (2f - cos);
            if (score < bs) { bs = score; best = j; }
        }
        return best;
    }

    /// <summary>The nearest rival standing on the floor within <paramref name="range"/> m in any direction (not one already on a tow line
    /// when <paramref name="untowed"/>); -1 none.</summary>
    private int ClosestRival(int i, float range, bool untowed)
    {
        var k = _k[i];
        int best = -1; float bd = range * range;
        for (int j = 0; j < N; j++)
        {
            var o = _k[j];
            if (j == i || !Standing(o) || o.State != KS.Alive || (untowed && o.TowedBy >= 0)) continue;
            float dx = o.X - k.X, dz = o.Z - k.Z, d = dx * dx + dz * dz;
            if (d < 1f || d > bd) continue;
            bd = d; best = j;
        }
        return best;
    }

    // ---------------- talents ----------------

    /// <summary>Tow Hook with nobody within reach, Switcheroo with nobody left: a dash forward instead (boost seconds, strength).</summary>
    public const float TalentDashSeconds = 1f, TalentDashStrength = 0.9f;
    /// <summary>A talent press while the kart is off the floor (falling, carried back) is kept this long and used when it is back (1 s).</summary>
    public const int TalentQueueTicks = 60;

    /// <summary>Button D: a charged talent always does something (the Tow Hook and the Switcheroo take the nearest rival when none is
    /// aimed, and dash the kart forward when there is nobody at all), so a press is never lost.</summary>
    private void OnTalentPressed(int i)
    {
        var k = _k[i];
        if (k.State != KS.Alive || k.TalentCd > 0) return;
        k.TalentQueue = 0;
        string id = PopTalents.Ids[k.Talent];
        switch (id)
        {
            case "sugarRush": Boost(k, KartTalents.SugarRushSeconds, 1f); k.RamTicks = Math.Max(k.RamTicks, (int)(KartTalents.SugarRushSeconds * Hz)); break;
            case "groupHug":
                // the rivals in range steer into each other (HugPartner), never toward the caster, who stays free
                for (int j = 0; j < N; j++)
                {
                    var o = _k[j];
                    if (j == i || o.State != KS.Alive || o.GhostTicks > 0) continue;
                    float dx = o.X - k.X, dz = o.Z - k.Z;
                    if (dx * dx + dz * dz > KartTalents.HugRange * KartTalents.HugRange) continue;
                    o.Love = (int)(KartTalents.HugSeconds * Hz); o.HugBy = i; o.Wobble = 0;
                }
                break;
            case "iceRink": { var p = Spawn(TyRink, i, k.X, k.Y, k.Z, 0, 0, 6 * Hz, -1); p.Aux = 7.5f; break; }
            case "towHook":
                {
                    // an attack: the aimed rival is reeled in toward the tower, who keeps driving; when they meet it is a ram by the tower (TowConnect)
                    // the aimed rival; else the nearest rival within reach in any direction (it is reeled in from wherever it is)
                    int t = FindTarget(i, 0.5f, 40f);
                    if (t < 0 || _k[t].TowedBy >= 0) t = ClosestRival(i, 40f, untowed: true);
                    if (t < 0)
                    {
                        // nobody to hook: the hook bites the snow ahead and slings the kart on
                        Boost(k, TalentDashSeconds, TalentDashStrength);
                        Haptic(i, Haptics.Boost, 0.7f);
                        break;
                    }
                    k.TalentTarget = t; k.TowTicks = (int)(KartTalents.TowSeconds * Hz);
                    _k[t].TowedBy = i;
                    Emit2("tow", i, t);
                    Haptic(t, Haptics.Hit, 0.6f);
                    break;
                }
            case "sootCloud":
                for (int j = 0; j < N; j++)
                {
                    var o = _k[j];
                    if (j == i || o.State != KS.Alive) continue;
                    float dx = o.X - k.X, dz = o.Z - k.Z;
                    if (dx * dx + dz * dz <= KartTalents.SootRange * KartTalents.SootRange) o.Soot = (int)(KartTalents.SootSeconds * Hz);
                }
                break;
            case "switcheroo":
                {
                    // the aimed rival; else the nearest rival standing anywhere in the arena
                    int t = FindTarget(i, 0.6f, 35f);
                    if (t < 0) t = ClosestRival(i, float.MaxValue, untowed: false);
                    if (t < 0)
                    {
                        // nobody left to swap with (a lone kart in practice): a dash forward instead
                        Boost(k, TalentDashSeconds, TalentDashStrength);
                        Haptic(i, Haptics.Boost, 0.7f);
                        break;
                    }
                    var o = _k[t];
                    (k.X, o.X) = (o.X, k.X); (k.Y, o.Y) = (o.Y, k.Y); (k.Z, o.Z) = (o.Z, k.Z); (k.Psi, o.Psi) = (o.Psi, k.Psi);
                    (k.Vx, o.Vx) = (o.Vx, k.Vx); (k.Vz, o.Vz) = (o.Vz, k.Vz);
                    k.Grounded = o.Grounded = true; k.VyG = o.VyG = 0;
                    Emit2("switch", i, t);
                    break;
                }
        }
        k.TalentCd = TalentCooldownTicks;
        Emit2("talent", i, -1, k.Talent);   // V = the talent (PopTalents)
        Haptic(i, Haptics.Dash, 0.6f);
    }

    // ---------------- per tick ----------------

    private float ZoneGrip(int i, Kart k)
    {
        float f = 1f;
        foreach (var p in _projs)
            if (p.Type == TyRink && p.Owner != i && k.Grounded && MathF.Abs(k.Y - p.Y) < 1f)
            {
                float dx = k.X - p.X, dz = k.Z - p.Z;
                if (dx * dx + dz * dz < p.Aux * p.Aux) f = MathF.Min(f, 0.25f);
            }
        return f;
    }

    private void UpdateItems()
    {
        for (int i = 0; i < N; i++)
        {
            var k = _k[i];
            // spare balloon: slow while it inflates
            if (k.Inflate > 0)
            {
                if (k.State != KS.Alive) { k.Inflate = 0; k.InflateProg = 0; }
                else
                {
                    k.Strip.Touch(0.6f);
                    if (++k.InflateProg >= 3 * Hz)
                    {
                        k.Inflate = 0; k.InflateProg = 0;
                        if (k.Balloons < MaxBalloons) { k.Balloons++; Emit("inflate", i, k.Balloons); Haptic(i, Haptics.Tap, 0.7f); }
                    }
                }
            }
            // tow hook: the rival on the line is reeled in toward the tower (the tower keeps its own control)
            if (k.TowTicks > 0)
            {
                int t = k.TalentTarget;
                if (--k.TowTicks > 0 && t >= 0 && t < N && _k[t].State == KS.Alive && k.State == KS.Alive && _k[t].TowedBy == i)
                {
                    var o = _k[t];
                    float dx = k.X - o.X, dz = k.Z - o.Z, d = MathF.Sqrt(dx * dx + dz * dz);
                    if (d > 1.2f && !o.B.Tumbling)
                    {
                        // pulled up to a closing speed of TowReelMax (fast enough to meet within the second, not so fast that it flies past)
                        float ux = dx / d, uz = dz / d, vc = o.Vx * ux + o.Vz * uz;
                        float add = MathF.Min(TowReel * Dt, MathF.Max(0f, TowReelMax - vc));
                        // the rope keeps it on the line to the tower: its sideways drift dies away
                        float px = o.Vx - ux * vc, pz = o.Vz - uz * vc;
                        o.Vx += ux * add - px * 0.15f; o.Vz += uz * add - pz * 0.15f;
                    }
                }
                else EndTow(i);
            }
        }

        for (int n = _projs.Count - 1; n >= 0; n--)
        {
            var p = _projs[n];
            p.Age++;
            if (!StepProj(p) || p.Age >= p.Life) { if (p.Type is TyBomb) Explode(p); LooseDespawn(p); _projs.RemoveAt(n); }
        }
    }

    /// <summary>Moves one projectile and applies its hits. False = gone.</summary>
    private bool StepProj(Proj p)
    {
        float dt = Dt;
        switch (p.Type)
        {
            case TySnowball:
                return StepSnowball(p);
            case TyCannon:
            case TyFruitcake:
                {
                    p.X += p.Vx * dt; p.Z += p.Vz * dt;
                    float rad = p.Type == TyCannon ? 1.5f : 1.3f;
                    if (HitsSolid(p.X, p.Z, p.Y)) return false;
                    var g = _m.GroundAt(p.X, p.Z, p.Y + 1.2f, _dyn);
                    if (!g.Has && p.Age > 30) return false;
                    if (g.Has) p.Y = g.Y + (p.Type == TyCannon ? 0.9f : 0.5f);
                    int cause = p.Type == TyCannon ? PopCause.Cannon : PopCause.Fruitcake;
                    for (int j = 0; j < N; j++)
                    {
                        if (j == p.Owner || p.Age < 4) continue;
                        var o = _k[j];
                        if (o.State == KS.Gremlin && Near(p, o, rad + GremlinRadius)) { DestroyGremlin(j, p.Owner); continue; }
                        if (o.State != KS.Alive || !Near(p, o, rad + KartRadius)) continue;
                        if (Hit(j, p.Owner, cause)) { o.Vx += p.Vx * 0.12f; o.Vz += p.Vz * 0.12f; Emit2("itemHit", j, p.Owner, cause); }
                        if (p.Type != TyFruitcake) return false;
                    }
                    return true;
                }
            case TyRobin:
                {
                    // homing, dodged by a hop, flies over low walls
                    int t = p.Target;
                    if (t < 0 || _k[t].State != KS.Alive) { t = p.Target = FindTargetFrom(p, 0.9f, 60f); }
                    if (t >= 0)
                    {
                        var o = _k[t];
                        float dx = o.X - p.X, dz = o.Z - p.Z, d = MathF.Sqrt(dx * dx + dz * dz);
                        if (d > 0.01f)
                        {
                            float want = MathF.Atan2(dx, -dz), cur = MathF.Atan2(p.Vx, -p.Vz);
                            float turn = Math.Clamp(PopGeom.Wrap(want - cur), -3.4f * dt, 3.4f * dt);
                            cur += turn;
                            p.Vx = MathF.Sin(cur) * p.Aux; p.Vz = -MathF.Cos(cur) * p.Aux;
                        }
                        p.Y += (o.Y + 1.4f - p.Y) * 0.1f;
                    }
                    p.X += p.Vx * dt; p.Z += p.Vz * dt;
                    for (int j = 0; j < N; j++)
                    {
                        if (j == p.Owner || p.Age < 10) continue;
                        var o = _k[j];
                        if (o.State != KS.Alive || !Near(p, o, 1.6f)) continue;
                        if (!o.Grounded || o.HopTicks > 0) continue;                     // jumped over it
                        if (Hit(j, p.Owner, PopCause.Robin)) Emit2("itemHit", j, p.Owner, PopCause.Robin);
                        return false;
                    }
                    return true;
                }
            case TyBomb:
                {
                    if (p.Age > 36)
                        for (int j = 0; j < N; j++)
                        {
                            var o = _k[j];
                            if (o.State == KS.Alive && j != p.Owner && Near(p, o, 1.7f)) return false;       // stepped on it: bang
                        }
                    return true;
                }
            case TySlick:
                {
                    for (int j = 0; j < N; j++)
                    {
                        var o = _k[j];
                        if (j == p.Owner && p.Age < 90) continue;                          // dropped 2 m behind: the owner gets 1.5 s to drive clear
                        if (o.State != KS.Alive || !o.Grounded || !Near(p, o, 3.0f) || o.HazardCd > 0) continue;
                        o.SpinTicks = Math.Max(o.SpinTicks, 45); o.SpinRate = o.Om >= 0 ? 8f : -8f; o.HazardCd = 90; o.Vx *= 0.8f; o.Vz *= 0.8f;
                        if (o.Drifting) EndDrift(j, false);
                        Emit2("itemHit", j, p.Owner, 5);
                    }
                    return true;
                }
            case TyJack:
                {
                    if (p.Age < 60) return true;
                    for (int j = 0; j < N; j++)
                    {
                        var o = _k[j];
                        if (o.State != KS.Alive || !Near(p, o, 2.3f)) continue;
                        if (j == p.Owner && p.Age < 180) continue;
                        if (Hit(j, p.Owner, PopCause.Bomb)) { o.Vy = 8f; o.Grounded = false; o.AirTicks = 0; o.AirStartY = o.Y; Emit2("itemHit", j, p.Owner, 9); }
                        return false;
                    }
                    return true;
                }
            case TyFirecracker:
                {
                    if (p.Age < 30) return true;
                    if (p.Age == 30)
                    {
                        for (int j = 0; j < N; j++)
                        {
                            var o = _k[j];
                            if (j == p.Owner) continue;
                            if (o.State == KS.Gremlin && RallyElementRt.DistPointSegment(o.X, o.Z, p.X, p.Z, p.X2, p.Z2) < 2f) { DestroyGremlin(j, p.Owner); continue; }
                            if (o.State != KS.Alive || MathF.Abs(o.Y - p.Y) > 1.8f) continue;
                            if (RallyElementRt.DistPointSegment(o.X, o.Z, p.X, p.Z, p.X2, p.Z2) < 2.1f && Hit(j, p.Owner, PopCause.Firecracker)) Emit2("itemHit", j, p.Owner, PopCause.Firecracker);
                        }
                    }
                    return true;
                }
            case TyRink:
                return true;
        }
        return false;
    }

    private int FindTargetFrom(Proj p, float cone, float range)
    {
        float h = MathF.Atan2(p.Vx, -p.Vz);
        int best = -1; float bs = float.MaxValue;
        for (int j = 0; j < N; j++)
        {
            var o = _k[j];
            if (j == p.Owner || o.State != KS.Alive) continue;
            float dx = o.X - p.X, dz = o.Z - p.Z, d = MathF.Sqrt(dx * dx + dz * dz);
            if (d > range || MathF.Abs(PopGeom.Wrap(MathF.Atan2(dx, -dz) - h)) > cone) continue;
            if (d < bs) { bs = d; best = j; }
        }
        return best;
    }

    private static bool Near(Proj p, Kart o, float r)
    {
        float dx = o.X - p.X, dz = o.Z - p.Z;
        return dx * dx + dz * dz < r * r && MathF.Abs(o.Y + 0.6f - p.Y) < 2.4f;
    }

    private bool HitsSolid(float x, float z, float y)
    {
        var sols = _m.Solids;
        for (int n = 0; n < sols.Length; n++)
        {
            var s = sols[n];
            if (_dyn.SolidGone[n] || y + 0.5f < s.Y0 || y > s.Y1) continue;
            if (s.Gate != "" && !_dyn.GateShut[Array.IndexOf(_m.Gates, s.Gate)]) continue;
            var (px, pz, ph) = _m.SolidPose(s, _clock);
            if (PopGeom.Contains(s with { X = px, Z = pz, Heading = ph }, x, z)) return true;
        }
        return false;
    }

    private void Explode(Proj p)
    {
        Emit2("bang", p.Owner, -1, p.Id);
        for (int j = 0; j < N; j++)
        {
            var o = _k[j];
            float dx = o.X - p.X, dz = o.Z - p.Z, d2 = dx * dx + dz * dz;
            if (d2 > 6f * 6f || MathF.Abs(o.Y - p.Y) > 3f) continue;
            if (o.State == KS.Gremlin) { DestroyGremlin(j, p.Owner); continue; }
            if (o.State != KS.Alive) continue;
            if (Hit(j, p.Owner, PopCause.Bomb)) { float d = MathF.Max(0.5f, MathF.Sqrt(d2)); o.Vx += dx / d * 9f; o.Vz += dz / d * 9f; o.Vy = 6f; o.Grounded = false; o.AirTicks = 0; o.AirStartY = o.Y; Emit2("itemHit", j, p.Owner, PopCause.Bomb); }
        }
    }

    private PopProj[] ProjSnapshot()
    {
        var a = new PopProj[_projs.Count];
        for (int n = 0; n < a.Length; n++)
        {
            var p = _projs[n];
            a[n] = WithBody(p, new PopProj(p.Type, p.Owner < 0 ? -1 : P[p.Owner].PlayerId, R2(p.X), R2(p.Y), R2(p.Z), R2(Math.Clamp(p.Age / (float)Math.Max(1, p.Life), 0f, 1f)), R2(p.X2), R2(p.Z2)));
        }
        return a;
    }

    // ---------------- phone view ----------------

    public override object? PhoneView(int playerId, bool full)
    {
        if (!Index.TryGetValue(playerId, out int i)) return null;
        var k = _k[i];
        float zt = NextCloseSeconds(out _);
        float closed = ClosedRadiusAt(TickNo);
        float zw = k.ZoneTicks > 0 ? R2((ZoneDamageTicks - k.ZoneTicks) * Dt) : -1f;
        int wn = 0;
        foreach (var p in _projs) if (p.Type == TyRobin && p.Owner != i && p.Target == i) { wn |= 1; break; }
        for (int j = 0; j < N; j++)
        {
            var o = _k[j]; if (j == i) continue;
            float dx = o.X - k.X, dz = o.Z - k.Z, d2 = dx * dx + dz * dz;
            if (o.State == KS.Gremlin && d2 < 14f * 14f) wn |= 2;
            if (o.State == KS.Alive && o.RamTicks > 0 && d2 < 12f * 12f) wn |= 4;
        }
        if (zw >= 0) wn |= 8;
        // the ringed target: for a snowball in hand the one its aim assist would take (behind while braking), else the item cone ahead
        int ready = k.Item[0] >= 0 && k.Roulette[0] == 0 ? k.Item[0] : k.Item[1] >= 0 && k.Roulette[1] == 0 ? k.Item[1] : -1;
        int tg = k.State != KS.Alive ? -1
            : ready is PopItems.Snowball or PopItems.TripleSnowball ? FindTargetDir(i, k.Psi + (k.Brake && !k.Accel ? MathF.PI : 0f), SnowballAssist, SnowballRange)
            : FindTarget(i, 0.45f, 45f);
        var me = new PopOwn(R2(k.X), R2(k.Y), R2(k.Z), R3(k.Psi), R2(k.Vx), R2(k.Vy), R2(k.Vz), R2(k.Om), k.Grounded ? 1 : 0, k.Drifting ? k.DriftTier * k.DriftDir : 0, R2(k.BoostTicks * Dt),
            (int)k.Surface, StateCode(k), k.Balloons, R2(k.Invuln * Dt), k.GhostTicks > 0 ? 1 : 0,
            [k.Item[0], k.Charges[0], R2(k.Roulette[0] * Dt), k.Item[1], k.Charges[1], R2(k.Roulette[1] * Dt)],
            R2(closed), zt, zw, R2(_shakeTicks * Dt), tg < 0 ? -1 : P[tg].PlayerId, k.Talent, R2(k.TalentCd * Dt), R2(k.Shield * Dt), R2(k.Mirror * Dt), R2(k.Holly * Dt), R2(k.Love * Dt), R2(k.Soot * Dt),
            wn, R2(k.InflateProg / (3f * Hz)), k.Place, _aliveCount, R2(MathF.Max(0, (_limitTicks - TickNo) * Dt)), OrbitCount(k), k.Strip.Code, k.GiftCount,
            Opt(R3(k.B.Pitch)), Opt(R3(k.B.Roll)), Opt(R2(k.B.SPitchV + k.B.LPitchV)), Opt(R2(k.B.SRollV + k.B.LRollV)), Opt(R2(k.B.Yk)), k.B.Tumbling ? 1 : null, FxBits(k, true),
            _celebEnd >= 0 ? 1 : null);       // Ap: the victory cruise's autopilot drives (the phone leaves the kart to the server)

        var cand = new List<(float D, int J)>(N);
        for (int j = 0; j < N; j++)
        {
            if (j == i) continue;
            float dx = _k[j].X - k.X, dz = _k[j].Z - k.Z;
            cand.Add((dx * dx + dz * dz, j));
        }
        cand.Sort((a, b) => a.D != b.D ? a.D.CompareTo(b.D) : a.J.CompareTo(b.J));
        int nn = Math.Min(12, cand.Count);
        // the victory cruise: every phone follows the winner, so the winner's kart is always in the near list
        if (_celebEnd >= 0 && _winner >= 0 && _winner != i)
        {
            int at = cand.FindIndex(c => c.J == _winner);
            if (at >= nn) { var wc = cand[at]; cand.RemoveAt(at); cand.Insert(nn - 1, wc); }
        }
        var near = new PopNear[nn];
        for (int c = 0; c < nn; c++)
        {
            var o = _k[cand[c].J];
            near[c] = new PopNear(P[cand[c].J].PlayerId, R2(o.X), R2(o.Y), R2(o.Z), R3(o.Psi), R2(MathF.Sqrt(o.Vx * o.Vx + o.Vz * o.Vz)), StateCode(o), o.Balloons, o.CarIndex,
                o.GhostTicks > 0 ? 1 : 0, o.Invuln > 0 ? 1 : 0, o.Shield > 0 ? 1 : 0, o.Holly > 0 ? 1 : 0, Opt(R2(o.B.Pitch)), Opt(R2(o.B.Roll)), FxBits(o, true));
        }
        PopFar[]? far = null;
        if (full || TickNo % 12 == 0)
        {
            far = new PopFar[cand.Count - nn];
            for (int c = nn; c < cand.Count; c++) { var o = _k[cand[c].J]; far[c - nn] = new PopFar(P[cand[c].J].PlayerId, R2(o.X), R2(o.Z), o.Balloons, StateCode(o)); }
        }
        var pj = new List<PopProj>();
        foreach (var p in _projs)
        {
            float dx = p.X - k.X, dz = p.Z - k.Z;
            if (dx * dx + dz * dz < 60f * 60f) pj.Add(WithBody(p, new PopProj(p.Type, p.Owner < 0 ? -1 : P[p.Owner].PlayerId, R2(p.X), R2(p.Y), R2(p.Z), R2(Math.Clamp(p.Age / (float)Math.Max(1, p.Life), 0f, 1f)), R2(p.X2), R2(p.Z2))));
        }
        return new PopView(me, near, far, pj.ToArray(), full ? _m.Data.Id : null, full ? TimeLimit : null, full ? Seed : null, full ? N : null,
            BoxesDownWords(), IndexList(_dyn.PlateBroken), IndexList(_dyn.SolidGone), IndexList(_dyn.GateShut), _santa.PhoneWire(TickNo, full, 0f, 0f, 0f),
            _celebEnd >= 0 && _winner >= 0 ? P[_winner].PlayerId : null, _celebEnd >= 0 ? CelebLeft : null);
    }

    /// <summary>Item boxes that are down as 30-bit words (null when every box is up).</summary>
    private int[]? BoxesDownWords()
    {
        int[]? w = null;
        for (int b = 0; b < _boxReady.Length; b++)
            if (_boxReady[b] > TickNo) { w ??= new int[(_boxReady.Length + 29) / 30]; w[b / 30] |= 1 << (b % 30); }
        return w;
    }

    private static int[]? IndexList(bool[] flags)
    {
        int n = 0; foreach (var f in flags) if (f) n++;
        if (n == 0) return null;
        var a = new int[n]; n = 0;
        for (int i = 0; i < flags.Length; i++) if (flags[i]) a[n++] = i;
        return a;
    }
}
