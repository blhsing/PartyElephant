using PartyElephant.Core.Contracts;

namespace PartyElephant.Core.Minigames;

/// <summary>The 18 race items of Jingle Rally (ids are the wire numbers in <c>It</c> and the event values; docs/RALLY.md "Items").</summary>
public static class RallyItems
{
    public const int Snowball = 0, CurlingStone = 1, SnowballTrio = 2, Robin = 3, SnowOwl = 4, CandyCane = 5, CocoaTurbo = 6, TripleCocoa = 7,
        EggnogSlick = 8, PrankPresent = 9, JackInBox = 10, PuddingSplat = 11, Blizzard = 12, ShootingStar = 13, GoldenBell = 14, GiftSwap = 15,
        Mistletoe = 16, BaubleShield = 17;
    public const int Count = 18;

    public static readonly string[] Names =
    [
        "snowball", "curlingStone", "snowballTrio", "robin", "snowOwl", "candyCane", "cocoaTurbo", "tripleCocoa",
        "eggnogSlick", "prankPresent", "jackInBox", "puddingSplat", "blizzard", "shootingStar", "goldenBell", "giftSwap",
        "mistletoe", "baubleShield",
    ];

    /// <summary>Weights per item by place: front quarter, second quarter, third quarter, back quarter of the field. Leaders get traps and
    /// shields, the back gets the catch-up items (the big ones only in the back half); the Snow Owl (hunts the leader) is rare and never
    /// for the top four (<see cref="Weight"/>).</summary>
    public static readonly int[][] Odds =
    [
        [16, 14, 9, 5],     // snowball
        [8, 10, 8, 5],      // curlingStone
        [6, 8, 7, 4],       // snowballTrio
        [0, 7, 10, 10],     // robin
        [0, 0, 2, 4],       // snowOwl (5th place or lower)
        [6, 8, 8, 6],       // candyCane
        [10, 12, 10, 8],    // cocoaTurbo
        [0, 5, 10, 12],     // tripleCocoa
        [16, 10, 5, 2],     // eggnogSlick
        [12, 8, 4, 2],      // prankPresent
        [10, 7, 4, 2],      // jackInBox
        [0, 4, 7, 7],       // puddingSplat
        [0, 0, 3, 5],       // blizzard
        [0, 0, 4, 11],      // shootingStar
        [0, 0, 4, 8],       // goldenBell
        [0, 0, 2, 3],       // giftSwap
        [0, 4, 8, 8],       // mistletoe
        [14, 8, 3, 2],      // baubleShield
    ];

    /// <summary>Odds column for a place in a field of <paramref name="n"/> (0 front quarter .. 3 back quarter; a lone kart is column 1).</summary>
    public static int Column(int place, int n)
    {
        if (n <= 1) return 1;
        float f = (place - 1) / (float)(n - 1);
        return f < 0.25f ? 0 : f < 0.5f ? 1 : f < 0.75f ? 2 : 3;
    }

    /// <summary>Weight of an item for a kart in <paramref name="place"/> of <paramref name="n"/>.</summary>
    public static int Weight(int item, int place, int n)
    {
        if (item == SnowOwl && (place <= 4 || n < 5)) return 0;
        if (item is GiftSwap or Mistletoe or Robin && place <= 1) return 0;          // nobody ahead to aim at
        return Odds[item][Column(place, n)];
    }

    /// <summary>Uses per item (Triple Cocoa and the Snowball Trio have three).</summary>
    public static int Charges(int item) => item is TripleCocoa or SnowballTrio ? 3 : 1;

    /// <summary>Projectile and trap types on the wire (<see cref="RallyProj.Ty"/>).</summary>
    public const int PjSnowball = 1, PjCurling = 2, PjRobin = 3, PjOwl = 4, PjCandyCane = 5, PjSlick = 6, PjPrank = 7, PjJack = 8;

    /// <summary>Item effect bits (<see cref="RallyKart.Ix"/>, <see cref="RallyOwn.Ix"/>, <see cref="RallyNear.Ix"/>; Fx carries the talent bits); bits 8-9 = orbiting snowballs (0..3).</summary>
    public const int FxShield = 1, FxBell = 2, FxStar = 4, FxFrost = 8, FxSplat = 16, FxTow = 32, FxInvuln = 64, FxDizzy = 128, FxLaunched = 1024, FxBoostItem = 2048;
    public const int FxOrbitShift = 8;
}

/// <summary>An item in play (TV frame and phone view): type (<see cref="RallyItems"/> Pj*), owner player id, position, heading, age 0..1 of
/// its life, and for homing items the player id it chases (Tg).</summary>
public readonly record struct RallyProj(int Ty, int O, float X, float Y, float Z, float H, float A, int? Tg = null);

public partial class JingleRally
{
    // ---------------- tuning ----------------
    public const int RouletteTicks = 60;
    public const int BoxRespawnTicks = 1 * Hz;   // a taken box is back after 1 s (the user's call: rows refill fast enough for the pack behind)
    /// <summary>A box is taken only when the kart's body touches it: the kart's footprint (its car's half length and half width, turned
    /// with the kart) within this distance of the box centre: the 0.88 m carton's half size plus a few centimetres. (A 1.9 m circle round
    /// the kart's centre used to take both boxes of a pair a kart drove between.)</summary>
    public const float BoxTouchRadius = 0.5f;
    /// <summary>Blinking invulnerability after an item hit, on top of the hit itself.</summary>
    public const int InvulnTicks = 75;
    private const int MaxTraps = 30;

    private sealed class KItems
    {
        public readonly int[] Item = [-1, -1], Ch = new int[2], Rl = new int[2];
        public int Shield, Bell, Star, Splat, Frost, Tow, TowT = -1, Invuln, Dizzy, Launched, ItemBoost;
        public int BotCd, BotHeld, BotSeq;
    }

    private sealed class Proj
    {
        public int Id, Type, Item, Owner, Target = -1, Age, Life, Bounces, Hits, Seg = -1, Phase;
        public float X, Y, Z, Vx, Vz, Vy, Speed, Tot;
        public RallyTrackModel M = null!;
        public ulong HitMask;
    }

    private KItems[] _ki = [];
    private readonly List<Proj> _projs = new();
    private int _nextProjId = 1, _pickSeq;
    private (float X, float Y, float Z, int Piece)[] _boxes = [];
    private int[] _boxReady = [];
    /// <summary>Each box's place on its piece (arc length, metres right of the centre line), and the rows: boxes of one piece at one place along it.</summary>
    private (float S, float D)[] _boxSd = [];
    private (int Piece, float S, int First, int Count)[] _boxRows = [];

    /// <summary>Items are on (RallyOptions.Items) and the race is running (not the victory lap).</summary>
    private bool ItemsOn => Options.Items;

    public static string ItemName(int item) => item >= 0 && item < RallyItems.Names.Length ? RallyItems.Names[item] : "";

    /// <summary>The item boxes of the race: the main loop's first, then each shortcut's (the order of <see cref="RallyFrame.Ib"/>).</summary>
    public IReadOnlyList<(float X, float Y, float Z, int Piece)> ItemBoxes => _boxes;

    private void ItemsInit()
    {
        _ki = new KItems[N];
        for (int i = 0; i < N; i++) _ki[i] = new KItems { BotCd = 60 + (int)(Trait(i, 0xB07C) * 60) };
        _projs.Clear(); _nextProjId = 1; _pickSeq = 0;
        var list = new List<(float, float, float, int)>();
        var sd = new List<(float, float)>();
        if (ItemsOn)
            foreach (var p in _pieces)
                foreach (var b in p.Data.ItemBoxes)
                {
                    float s = p.SAtU(b.U);
                    float half = p.PositionAt(s, 0).Half;
                    var pl = p.PositionAt(s, b.Lateral * half);
                    list.Add((pl.X, pl.Y, pl.Z, p.PieceIndex));
                    sd.Add((s, b.Lateral * half));
                }
        _boxes = list.ToArray();
        _boxReady = new int[_boxes.Length];
        _boxSd = sd.ToArray();
        var rows = new List<(int, float, int, int)>();
        for (int b = 0; b < _boxes.Length; b++)
        {
            if (rows.Count > 0 && rows[^1].Item1 == _boxes[b].Piece && MathF.Abs(rows[^1].Item2 - _boxSd[b].S) < 0.5f) { var r = rows[^1]; rows[^1] = (r.Item1, r.Item2, r.Item3, r.Item4 + 1); }
            else rows.Add((_boxes[b].Piece, _boxSd[b].S, b, 1));
        }
        _boxRows = rows.ToArray();
    }

    // ---------------- public read-outs (tests, tools) ----------------

    /// <summary>Items held by a player: (slot 1 item, charges, roulette ticks left, slot 2 item, charges, roulette ticks left); -1 = empty.</summary>
    public (int Slot0, int Ch0, int Rl0, int Slot1, int Ch1, int Rl1) ItemsOf(int playerId)
    {
        var q = _ki[Index[playerId]];
        return (q.Item[0], q.Ch[0], q.Rl[0], q.Item[1], q.Ch[1], q.Rl[1]);
    }

    /// <summary>Effect bits of a kart (<see cref="RallyItems"/> Fx*).</summary>
    public int ItemFxOf(int playerId) => FxBits(Index[playerId]);

    /// <summary>Number of items and traps in play.</summary>
    public int ProjectileCount => _projs.Count;

    /// <summary>Dev/test only: put <paramref name="item"/> in a slot, ready to use (no roulette).</summary>
    public void DebugGiveItem(int playerId, int item, int slot = 0)
    {
        var q = _ki[Index[playerId]];
        q.Item[slot] = item; q.Ch[slot] = RallyItems.Charges(item); q.Rl[slot] = 0;
    }

    /// <summary>Dev/test only: use the item in a slot now (as if its button was pressed).</summary>
    public void DebugUseItem(int playerId, int slot = 0) => UseItemSlot(Index[playerId], slot);

    // ---------------- picking up ----------------

    private void PickUp(int i, int slot)
    {
        var k = _k[i]; var q = _ki[i];
        int total = 0;
        for (int it = 0; it < RallyItems.Count; it++) total += RallyItems.Weight(it, k.Place, N);
        float r = Trait(i, (uint)(0x17E3 + _pickSeq * 977 + TickNo * 31)) * total;
        _pickSeq++;
        int pick = RallyItems.Snowball;
        for (int it = 0; it < RallyItems.Count; it++)
        {
            int w = RallyItems.Weight(it, k.Place, N);
            if (w <= 0) continue;
            pick = it;
            if (r < w) break;
            r -= w;
        }
        q.Item[slot] = pick; q.Ch[slot] = RallyItems.Charges(pick); q.Rl[slot] = RouletteTicks;
        Emit("item", i, pick);
        Haptic(i, Haptics.Tap, 0.6f);
    }

    private void TouchBoxes(int i)
    {
        var k = _k[i]; var q = _ki[i];
        if (k.State != KS.Racing || _boxes.Length == 0) return;
        for (int b = 0; b < _boxes.Length; b++)
        {
            if (_boxReady[b] > TickNo) continue;
            var (bx, by, bz, _) = _boxes[b];
            float dx = k.X - bx, dz = k.Z - bz;
            if (MathF.Abs(k.Y - by) > 2.2f || !KartTouch.Footprint(k.B.Shape, k.X, k.Z, k.Psi, bx, bz, BoxTouchRadius)) continue;
            _boxReady[b] = TickNo + BoxRespawnTicks;
            int slot = q.Item[0] < 0 ? 0 : q.Item[1] < 0 ? 1 : -1;
            if (slot >= 0) PickUp(i, slot);
        }
    }

    // ---------------- using ----------------

    /// <summary>Button C (slot 0): the first slot holding a ready item; button E (slot 1): slot 2 only.</summary>
    private void UseItemSlot(int i, int button)
    {
        if (!ItemsOn) return;
        var k = _k[i]; var q = _ki[i];
        if (k.State != KS.Racing || _celebEnd >= 0) return;
        int slot = button == 1 ? (q.Item[1] >= 0 && q.Rl[1] == 0 ? 1 : -1)
            : q.Item[0] >= 0 && q.Rl[0] == 0 ? 0 : q.Item[1] >= 0 && q.Rl[1] == 0 ? 1 : -1;
        if (slot < 0) return;
        int item = q.Item[slot];
        if (!Use(i, k, q, item, out int target)) return;
        float? range = target >= 0 ? R2(Dist(k, _k[target])) : null;
        Emit2("itemUse", i, target, item, range);
        Haptic(i, Haptics.Tap, 0.5f);
        q.BotHeld = 0;
        if (--q.Ch[slot] > 0) return;
        q.Item[slot] = -1; q.Ch[slot] = 0;
        if (q.Item[0] < 0 && q.Item[1] >= 0) { q.Item[0] = q.Item[1]; q.Ch[0] = q.Ch[1]; q.Rl[0] = q.Rl[1]; q.Item[1] = -1; q.Ch[1] = 0; q.Rl[1] = 0; }
    }

    private static float Dist(Kart a, Kart b) { float dx = a.X - b.X, dz = a.Z - b.Z; return MathF.Sqrt(dx * dx + dz * dz); }

    private bool Use(int i, Kart k, KItems q, int item, out int target)
    {
        target = -1;
        float fx = MathF.Sin(k.Psi), fz = -MathF.Cos(k.Psi);
        float vf = MathF.Max(0f, k.Vx * fx + k.Vz * fz);
        switch (item)
        {
            case RallyItems.Snowball:
            case RallyItems.SnowballTrio:
                {
                    target = AimTarget(i, 0.35f, 60f);
                    var p = Spawn(RallyItems.PjSnowball, item, i, k.X + fx * 1.8f, k.Y + 0.8f, k.Z + fz * 1.8f, vf + 32f, k.Psi, (int)(1.8f * Hz));
                    p.Target = target;
                    return true;
                }
            case RallyItems.CurlingStone:
                {
                    target = AimTarget(i, 0.3f, 60f);
                    Spawn(RallyItems.PjCurling, item, i, k.X + fx * 2f, k.Y + 0.3f, k.Z + fz * 2f, MathF.Max(30f, vf + 20f), k.Psi, 5 * Hz);
                    return true;
                }
            case RallyItems.Robin:
                {
                    // the kart one place ahead when it is within reach; otherwise (the leader's robin, a rival far ahead or already over the
                    // line) the robin still goes: it flies on along the road and homes in on the first rival it sees ahead (RobinSeek)
                    target = AheadByPlace(i, 1, 200f);
                    var p = Spawn(RallyItems.PjRobin, item, i, k.X + fx * 1.5f, k.Y + 1.6f, k.Z + fz * 1.5f, MathF.Max(44f, vf + 14f), k.Psi, 7 * Hz);
                    p.Target = target;
                    p.Phase = target >= 0 ? 0 : RobinSeeking;
                    return true;
                }
            case RallyItems.SnowOwl:
                {
                    // the leader; thrown by the leader itself, the best placed rival (it dives back down the road)
                    target = OwlTarget(i);
                    if (target < 0) return false;          // nobody else racing: nothing to dive on (the slot keeps it)
                    var p = Spawn(RallyItems.PjOwl, item, i, k.X, k.Y + 3f, k.Z, 62f, k.Psi, 25 * Hz);
                    p.Target = target; p.Tot = k.Tot;
                    return true;
                }
            case RallyItems.CandyCane:
                {
                    target = AimTarget(i, 0.4f, 40f);
                    Spawn(RallyItems.PjCandyCane, item, i, k.X + fx * 1.8f, k.Y + 1f, k.Z + fz * 1.8f, vf + 24f, k.Psi, 4 * Hz);
                    return true;
                }
            case RallyItems.CocoaTurbo:
                Boost(k, 1.6f, 1f); q.ItemBoost = (int)(1.6f * Hz); Haptic(i, Haptics.Boost, 0.8f); return true;
            case RallyItems.TripleCocoa:
                Boost(k, 1.0f, 0.9f); q.ItemBoost = Hz; Haptic(i, Haptics.Boost, 0.6f); return true;
            case RallyItems.EggnogSlick: DropTrap(i, k, RallyItems.PjSlick, item); return true;
            case RallyItems.PrankPresent: DropTrap(i, k, RallyItems.PjPrank, item); return true;
            case RallyItems.JackInBox: DropTrap(i, k, RallyItems.PjJack, item); return true;
            case RallyItems.PuddingSplat:
                {
                    int any = 0;
                    for (int j = 0; j < N; j++)
                    {
                        var o = _k[j];
                        if (j == i || o.State != KS.Racing || o.Place >= k.Place || o.Tot - k.Tot > 300f) continue;
                        if (Immune(j)) continue;
                        if (Block(j, i, item)) continue;
                        _ki[j].Splat = 4 * Hz; any++;
                        Emit2("splat", j, i, item, R2(Dist(k, o)));
                        Haptic(j, Haptics.Hit, 0.5f);
                    }
                    target = AheadByPlace(i, 1, 300f);
                    return true;
                }
            case RallyItems.Blizzard:
                for (int j = 0; j < N; j++)
                {
                    var o = _k[j];
                    if (j == i || o.State != KS.Racing || Immune(j)) continue;
                    if (Block(j, i, item)) continue;
                    _ki[j].Frost = (int)(2.6f * Hz);
                    if (!NearJump(o, 220f)) o.StickyTicks = Math.Max(o.StickyTicks, (int)(1.8f * Hz));
                    if (o.Grounded && o.SpinTicks == 0 && !NearJump(o)) { o.SpinTicks = 20; o.SpinRate = o.Om >= 0 ? 6f : -6f; _ki[j].Dizzy = 20; }
                    if (o.Drifting) EndDrift(j, false);
                    Emit2("frost", j, i, item, R2(Dist(k, o)));
                    Haptic(j, Haptics.Hit, 0.6f);
                }
                return true;
            case RallyItems.ShootingStar:
                q.Star = 5 * Hz; q.Invuln = 0; Haptic(i, Haptics.Boost, 1f); return true;
            case RallyItems.GoldenBell:
                q.Bell = 6 * Hz; Haptic(i, Haptics.Boost, 0.9f); return true;
            case RallyItems.GiftSwap:
                {
                    target = -1;
                    for (int d = 3; d >= 1 && target < 0; d--) target = AheadByPlace(i, d, 90f);
                    if (target < 0)
                    {
                        // nobody within reach ahead (the leader, or the next karts too far): the gift is a dash forward instead
                        Boost(k, ItemDashSeconds, ItemDashStrength); q.ItemBoost = (int)(ItemDashSeconds * Hz); Haptic(i, Haptics.Boost, 0.7f);
                        return true;
                    }
                    SwapKarts(i, target);
                    Emit2("swap", i, target, item);
                    Emit2("itemHit", target, i, item, R2(Dist(k, _k[target])));
                    return true;
                }
            case RallyItems.Mistletoe:
                {
                    target = AheadByPlace(i, 1, 90f);
                    if (target < 0 || Dist(k, _k[target]) < 4f)
                    {
                        // nobody to tow toward (the leader, the next kart too far, or already alongside): the slingshot at once
                        Boost(k, 1.1f, 1f); q.ItemBoost = (int)(1.1f * Hz);
                        Emit2("slingshot", i, target, RallyItems.Mistletoe);
                        Haptic(i, Haptics.Boost, 0.7f);
                        return true;
                    }
                    q.Tow = (int)(2.4f * Hz); q.TowT = target;
                    return true;
                }
            case RallyItems.BaubleShield:
                q.Shield = 12 * Hz; return true;
        }
        return false;
    }

    private Proj Spawn(int type, int item, int owner, float x, float y, float z, float speed, float heading, int life)
    {
        var k = _k[owner];
        var p = new Proj
        {
            Id = _nextProjId++, Type = type, Item = item, Owner = owner, X = x, Y = y, Z = z, Speed = speed,
            Vx = MathF.Sin(heading) * speed, Vz = -MathF.Cos(heading) * speed, Life = life, M = k.M, Seg = k.Seg,
        };
        _projs.Add(p);
        return p;
    }

    private void DropTrap(int i, Kart k, int type, int item)
    {
        float fx = MathF.Sin(k.Psi), fz = -MathF.Cos(k.Psi);
        float x = k.X - fx * 3f, z = k.Z - fz * 3f, y = k.Y;
        var tp = k.M.Project(x, z, k.Seg);
        if (k.M.HasGroundAt(tp, _t)) y = k.M.GroundHeight(tp);
        var p = Spawn(type, item, i, x, y, z, 0f, k.Psi, 45 * Hz);
        p.Seg = tp.Seg;
        int traps = 0, oldest = -1;
        for (int n = 0; n < _projs.Count; n++) if (_projs[n].Type is RallyItems.PjSlick or RallyItems.PjPrank or RallyItems.PjJack) { traps++; if (oldest < 0) oldest = n; }
        if (traps > MaxTraps && oldest >= 0) _projs.RemoveAt(oldest);
    }

    /// <summary>The rival a throw is aimed at: inside a forward cone and range, nearest and best aligned (-1 none).</summary>
    private int AimTarget(int i, float cone, float range)
    {
        var k = _k[i];
        float fx = MathF.Sin(k.Psi), fz = -MathF.Cos(k.Psi), cc = MathF.Cos(cone);
        int best = -1; float bs = float.MaxValue;
        for (int j = 0; j < N; j++)
        {
            var o = _k[j];
            if (j == i || o.State != KS.Racing) continue;
            float dx = o.X - k.X, dz = o.Z - k.Z, d = MathF.Sqrt(dx * dx + dz * dz);
            if (d > range || d < 1.5f || MathF.Abs(o.Y - k.Y) > 4f) continue;
            float cos = (dx * fx + dz * fz) / d;
            if (cos < cc) continue;
            float score = d * (2f - cos);
            if (score < bs) { bs = score; best = j; }
        }
        return best;
    }

    /// <summary>The racing kart <paramref name="places"/> places ahead, if it is at most <paramref name="maxGap"/> m of track ahead (-1 none).</summary>
    private int AheadByPlace(int i, int places, float maxGap)
    {
        var k = _k[i];
        int want = k.Place - places;
        if (want < 1) return -1;
        int j = _order[want - 1];
        var o = _k[j];
        if (j == i || o.State != KS.Racing || o.Tot - k.Tot > maxGap || o.Tot < k.Tot) return -1;
        return j;
    }

    /// <summary>The best placed kart still racing (-1 none).</summary>
    private int Leader()
    {
        foreach (int j in _order) if (_k[j].State == KS.Racing) return j;
        return -1;
    }

    /// <summary>The Snow Owl's prey for a thrower: the best placed kart still racing other than the thrower (the leader, or for the
    /// leader's own owl the kart behind it); -1 when nobody else is racing.</summary>
    private int OwlTarget(int owner)
    {
        foreach (int j in _order) if (j != owner && _k[j].State == KS.Racing) return j;
        return -1;
    }

    /// <summary>A Gift Swap with nobody within reach ahead: a dash forward instead (boost seconds, strength).</summary>
    public const float ItemDashSeconds = 1f, ItemDashStrength = 0.9f;

    private void SwapKarts(int a, int b)
    {
        var ka = _k[a]; var kb = _k[b];
        if (ka.Drifting) EndDrift(a, false);
        if (kb.Drifting) EndDrift(b, false);
        (ka.X, kb.X) = (kb.X, ka.X); (ka.Y, kb.Y) = (kb.Y, ka.Y); (ka.Z, kb.Z) = (kb.Z, ka.Z);
        (ka.Vx, kb.Vx) = (kb.Vx, ka.Vx); (ka.Vz, kb.Vz) = (kb.Vz, ka.Vz); (ka.Vy, kb.Vy) = (kb.Vy, ka.Vy);
        (ka.Psi, kb.Psi) = (kb.Psi, ka.Psi); (ka.Om, kb.Om) = (kb.Om, ka.Om);
        (ka.M, kb.M) = (kb.M, ka.M); (ka.Seg, kb.Seg) = (kb.Seg, ka.Seg); (ka.Tp, kb.Tp) = (kb.Tp, ka.Tp); (ka.PrevS, kb.PrevS) = (kb.PrevS, ka.PrevS);
        (ka.Tot, kb.Tot) = (kb.Tot, ka.Tot); (ka.LapsDone, kb.LapsDone) = (kb.LapsDone, ka.LapsDone); (ka.NextCp, kb.NextCp) = (kb.NextCp, ka.NextCp);
        (ka.Grounded, kb.Grounded) = (kb.Grounded, ka.Grounded); (ka.VyG, kb.VyG) = (kb.VyG, ka.VyG); (ka.AirTicks, kb.AirTicks) = (kb.AirTicks, ka.AirTicks);
        ka.B.Reset(); kb.B.Reset();
        ka.StuckRef = ka.Tot; kb.StuckRef = kb.Tot; ka.StuckTicks = kb.StuckTicks = 0;
        ka.GhostTicks = Math.Max(ka.GhostTicks, 30); kb.GhostTicks = Math.Max(kb.GhostTicks, 30);
        Haptic(a, Haptics.Dash, 0.8f); Haptic(b, Haptics.Hit, 0.8f);
    }

    // ---------------- hits ----------------

    /// <summary>Untouchable now: a ghost, blinking after a hit, a Shooting Star or a Golden Bell, or not racing.</summary>
    private bool Immune(int j)
    {
        var o = _k[j]; var q = _ki[j];
        return o.State != KS.Racing || o.GhostTicks > 0 || q.Invuln > 0 || q.Star > 0 || q.Bell > 0;
    }

    /// <summary>A Bauble Shield or an orbiting snowball takes the hit (true = blocked, the shield is gone).</summary>
    private bool Block(int j, int attacker, int item)
    {
        var q = _ki[j];
        if (q.Shield > 0) { q.Shield = 0; Emit2("block", j, attacker, item); Haptic(j, Haptics.Bump, 0.6f); return true; }
        for (int s = 0; s < 2; s++)
            if (q.Item[s] == RallyItems.SnowballTrio && q.Rl[s] == 0 && q.Ch[s] > 0)
            {
                if (--q.Ch[s] <= 0) { q.Item[s] = -1; q.Ch[s] = 0; if (s == 0 && q.Item[1] >= 0) { q.Item[0] = q.Item[1]; q.Ch[0] = q.Ch[1]; q.Rl[0] = q.Rl[1]; q.Item[1] = -1; q.Ch[1] = 0; q.Rl[1] = 0; } }
                Emit2("block", j, attacker, item);
                Haptic(j, Haptics.Bump, 0.5f);
                return true;
            }
        return false;
    }

    /// <summary>An item reaches kart <paramref name="j"/>: blocked, or the kart spins out (<paramref name="spin"/> s), loses speed and maybe
    /// is launched (<paramref name="launch"/> m/s up). Brief invulnerability follows. True = it hit.</summary>
    private bool ItemHit(int j, int owner, int item, float spin, float keep, float launch, float rx, float ry)
    {
        if (Immune(j)) return false;
        if (Block(j, owner, item)) return true;
        var o = _k[j]; var q = _ki[j];
        // in the air, or on the run-up to a jump: a short wobble that keeps the speed (a full spin-out there would drop the kart into the gap)
        if (!o.Grounded || NearJump(o)) { spin = 0f; keep = MathF.Max(keep, 0.96f); launch = 0f; }
        if (o.Drifting) EndDrift(j, false);
        o.SpinTicks = Math.Max(o.SpinTicks, (int)(spin * Hz)); o.SpinRate = (o.Om >= 0 ? 1f : -1f) * 10f;
        o.Vx *= keep; o.Vz *= keep;
        o.BoostTicks = 0; o.BoostStr = 0;
        if (launch > 0f && !o.B.Tumbling)
        {
            o.Grounded = false; o.Vy = launch; o.AirTicks = 0; o.TrickCharge = 0; o.B.TakeOff();
            q.Launched = (int)(1.2f * Hz);
        }
        q.Invuln = (int)(spin * Hz) + InvulnTicks; q.Dizzy = (int)(spin * Hz);
        q.Tow = 0; q.Star = 0;
        float range = owner >= 0 ? MathF.Sqrt((_k[owner].X - rx) * (_k[owner].X - rx) + (_k[owner].Z - ry) * (_k[owner].Z - ry)) : 0f;
        Emit2("itemHit", j, owner, item, owner >= 0 ? R2(range) : null);
        Haptic(j, Haptics.Hit, 0.9f);
        return true;
    }

    // ---------------- per tick ----------------

    /// <summary>Before the inputs are read: the Shooting Star's autopilot and the pudding on a bot's windscreen.</summary>
    private void ItemsBeforeInput(PlayerInput[] inputs)
    {
        if (!ItemsOn) return;
        for (int i = 0; i < N; i++)
        {
            var k = _k[i]; var q = _ki[i];
            if (k.State != KS.Racing) continue;
            var inp = inputs[i];
            if (q.Star > 0 && k.Grounded)
            {
                var (tx, tz) = AimOnPlan(k, 16f);
                float err = RallyTrackModel.Wrap(MathF.Atan2(tx - k.X, -(tz - k.Z)) - k.Psi);
                var keep = inp.Buttons & (Buttons.C | Buttons.D | Buttons.E);
                inputs[i] = new PlayerInput(Math.Clamp(err * 2.2f, -1f, 1f), 0f, Buttons.A | keep, 0f, 0f, 0f, inp.Seq);
            }
            else if (q.Splat > 0 && P[i].IsBot)
            {
                // a bot cannot see well: it lifts now and then (a small wobble only on wide, straight road, so it does not drive off an edge)
                float wob = MathF.Abs(k.Tp.D) < k.Tp.Half - 3f ? MathF.Sin(TickNo * 0.09f + i) * 0.06f : 0f;
                var b = inp.Buttons;
                if (TickNo % 4 == 0 && !NearJump(k)) b &= ~Buttons.A;
                inputs[i] = inp with { StickX = Math.Clamp(inp.StickX + wob, -1f, 1f), Buttons = b };
            }
        }
    }

    /// <summary>After the karts moved: boxes, roulettes, timed effects, contacts of the invincible, and everything in play.</summary>
    private void ItemsTick()
    {
        if (!ItemsOn) return;
        for (int i = 0; i < N; i++)
        {
            var k = _k[i]; var q = _ki[i];
            for (int s = 0; s < 2; s++) if (q.Rl[s] > 0) q.Rl[s]--;
            if (q.Invuln > 0) q.Invuln--;
            if (q.Dizzy > 0) q.Dizzy--;
            if (q.Launched > 0) q.Launched--;
            if (q.Splat > 0) q.Splat--;
            if (q.Frost > 0) q.Frost--;
            if (q.ItemBoost > 0) q.ItemBoost--;
            if (q.Shield > 0) q.Shield--;
            if (k.State != KS.Racing) { q.Star = q.Bell = q.Tow = 0; continue; }
            TouchBoxes(i);
            if (q.Frost > 0 && k.StickyTicks > 0 && NearJump(k, 220f)) k.StickyTicks = 0;     // the frost thaws on a jump's run-up (it would drop the kart into the gap)
            if (q.Dizzy > 0 && k.Grounded && !k.B.Tumbling)
            {
                KeepOnRoad(k);
                // the spin ends facing down the road (a kart left pointing sideways or backwards would have to turn round by an edge)
                if (q.Dizzy <= 18 && !KartWithin(i, 3.4f))
                {
                    k.SpinTicks = 0;
                    float want = MathF.Atan2(k.Tp.Tx, -k.Tp.Tz);
                    k.Psi += RallyTrackModel.Wrap(want - k.Psi) * 0.22f; k.Om *= 0.5f;
                }
            }
            if (q.Star > 0)
            {
                q.Star--;
                Boost(k, 0.25f, 1f);
                k.SpinTicks = 0; k.StickyTicks = 0;
                Bowl(i, RallyItems.ShootingStar);
            }
            if (q.Bell > 0)
            {
                q.Bell--;
                Boost(k, 0.25f, 0.85f);
                k.StickyTicks = 0;
                Bowl(i, RallyItems.GoldenBell);
            }
            if (q.Tow > 0)
            {
                q.Tow--;
                int t = q.TowT;
                if (t >= 0 && _k[t].State == KS.Racing)
                {
                    var o = _k[t];
                    float dx = o.X - k.X, dz = o.Z - k.Z, d = MathF.Sqrt(dx * dx + dz * dz);
                    bool close = d <= 4f;
                    if (!close)
                    {
                        // reeled in along the road (a straight pull would drag the kart across a bend and off an edge), a little toward the target's
                        // side; the pull stops adding once the kart is a quarter over its top speed, and eases off where the road bends
                        var tp = k.Tp;
                        float sg = k.Vx * tp.Tx + k.Vz * tp.Tz >= 0f ? 1f : -1f;
                        float sp = MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz);
                        float bend = Math.Clamp(1f - MathF.Max(MathF.Abs(k.M.LineCurvature(tp.S + 10f)), MathF.Abs(k.M.LineCurvature(tp.S + 25f))) * 90f, 0f, 1f);
                        float pull = sp < k.Car.RallyTop * 1.12f ? 40f * bend : 0f;
                        float side = Math.Clamp((o.Tp.D - tp.D) * 0.3f, -1f, 1f) * (MathF.Abs(tp.D) < tp.Half - 1.5f ? 1f : 0f);
                        k.Vx += (tp.Tx * sg * pull + tp.Nx * side * 6f) * Dt; k.Vz += (tp.Tz * sg * pull + tp.Nz * side * 6f) * Dt;
                        Boost(k, 0.2f, 1f);
                    }
                    if (close || q.Tow == 0)
                    {
                        q.Tow = 0;
                        Boost(k, 1.1f, 1f); q.ItemBoost = (int)(1.1f * Hz);
                        Emit2("slingshot", i, t, RallyItems.Mistletoe);
                    }
                }
                else q.Tow = 0;
            }
        }

        for (int n = _projs.Count - 1; n >= 0; n--)
        {
            var p = _projs[n];
            p.Age++;
            if (!StepProj(p) || p.Age >= p.Life) { _projs.RemoveAt(n); continue; }
            PushCritters(p.X, p.Z, p.Y, 0.6f, p.Vx, p.Vz, 0.35f, p.Owner);       // an item in play bowls the critters it runs into (JingleRally.CritterPhysics.cs)
        }
    }

    /// <summary>A kart spun out by an item slides on along the road while it spins (the tyres would otherwise pull its velocity round with the
    /// nose and fling it off the road in a random direction), losing speed, and is eased back from the edge.</summary>
    private void KeepOnRoad(Kart k)
    {
        var tp = k.Tp;
        float sp = MathF.Sqrt(k.Vx * k.Vx + k.Vz * k.Vz);
        if (sp < 0.5f) return;
        float sg = k.Vx * tp.Tx + k.Vz * tp.Tz >= 0f ? 1f : -1f;
        float wx = tp.Tx * sg, wz = tp.Tz * sg;
        float a = MathF.Min(1f, 10f * Dt);
        float nx = k.Vx / sp + (wx - k.Vx / sp) * a, nz = k.Vz / sp + (wz - k.Vz / sp) * a;
        float nl = MathF.Sqrt(nx * nx + nz * nz);
        if (nl < 1e-3f) return;
        sp *= 1f - 0.5f * Dt;
        k.Vx = nx / nl * sp; k.Vz = nz / nl * sp;
        float edge = tp.Half - 1.2f;
        if (MathF.Abs(tp.D) > edge) { float sgD = MathF.Sign(tp.D); k.Vx -= tp.Nx * sgD * 4f * Dt * 10f; k.Vz -= tp.Nz * sgD * 4f * Dt * 10f; }
    }

    /// <summary>Another solid kart is this close (turning the body there would push it into that kart; the contact solver owns that).</summary>
    private bool KartWithin(int i, float r)
    {
        var k = _k[i];
        for (int j = 0; j < N; j++)
        {
            if (j == i) continue;
            var o = _k[j];
            if (o.State != KS.Racing || o.GhostTicks > 0) continue;
            float dx = o.X - k.X, dz = o.Z - k.Z;
            if (dx * dx + dz * dz < r * r && MathF.Abs(o.Y - k.Y) < 1.5f) return true;
        }
        return false;
    }

    /// <summary>A Shooting Star or a Golden Bell bowls the karts it touches aside.</summary>
    private void Bowl(int i, int item)
    {
        var k = _k[i];
        for (int j = 0; j < N; j++)
        {
            if (j == i) continue;
            var o = _k[j];
            if (o.State != KS.Racing || MathF.Abs(o.Y - k.Y) > 1.6f) continue;
            float dx = o.X - k.X, dz = o.Z - k.Z, d2 = dx * dx + dz * dz;
            if (d2 > 2.6f * 2.6f) continue;
            float d = MathF.Max(0.3f, MathF.Sqrt(d2));
            if (ItemHit(j, i, item, 0.9f, 0.8f, 0f, o.X, o.Z) && !NearJump(o)) { o.Vx += dx / d * 5f; o.Vz += dz / d * 5f; }     // no shove on a jump run-up
        }
    }

    /// <summary>Moves one item in play and applies its hits. False = gone.</summary>
    private bool StepProj(Proj p)
    {
        float dt = Dt;
        switch (p.Type)
        {
            case RallyItems.PjSnowball:
                {
                    // flies straight; a gentle pull toward the kart it was aimed at (inside its cone) so a fair throw connects
                    if (p.Target >= 0 && _k[p.Target].State == KS.Racing) Steer(p, _k[p.Target], 0.9f);
                    p.X += p.Vx * dt; p.Z += p.Vz * dt;
                    if (!FollowGround(p, 0.8f, false)) return false;
                    if (HitsObstacle(p)) return false;
                    int j = KartAt(p, 1.5f, p.Age < 6 ? p.Owner : -2);
                    if (j >= 0) { ItemHit(j, p.Owner, p.Item, 0.9f, 0.7f, 0f, p.X, p.Z); return false; }
                    return true;
                }
            case RallyItems.PjCurling:
                {
                    p.X += p.Vx * dt; p.Z += p.Vz * dt;
                    var tp = p.M.Project(p.X, p.Z, p.Seg); p.Seg = tp.Seg;
                    if (!p.M.HasGroundAt(tp, _t)) return false;
                    p.Y = p.M.GroundHeight(tp) + 0.3f;
                    float lim = tp.Half - 0.6f;
                    if (MathF.Abs(tp.D) > lim)
                    {
                        float sg = MathF.Sign(tp.D), nx = -tp.Nx * sg, nz = -tp.Nz * sg;     // inward normal
                        float vn = p.Vx * nx + p.Vz * nz;
                        if (vn < 0) { p.Vx -= 2f * vn * nx; p.Vz -= 2f * vn * nz; if (++p.Bounces > 6) return false; }
                        float push = MathF.Abs(tp.D) - lim; p.X += nx * push; p.Z += nz * push;
                    }
                    if (HitsObstacle(p)) { p.Vx = -p.Vx; p.Vz = -p.Vz; if (++p.Bounces > 6) return false; }
                    int j = KartAt(p, 1.5f, p.Age < 40 ? p.Owner : -2);
                    if (j >= 0) { ItemHit(j, p.Owner, p.Item, 1.0f, 0.65f, 0f, p.X, p.Z); return false; }
                    return true;
                }
            case RallyItems.PjRobin:
                {
                    int t = p.Target;
                    if (p.Phase == RobinSeeking)
                    {
                        // no kart to chase yet: along the road, ahead of the thrower, until a rival comes into sight
                        t = RobinSeek(p);
                        if (t < 0)
                        {
                            var tp = p.M.Project(p.X, p.Z, p.Seg); p.Seg = tp.Seg;
                            var aim = p.M.PositionAt(tp.S + 14f, tp.D * 0.6f);
                            float want = MathF.Atan2(aim.X - p.X, -(aim.Z - p.Z)), cur = MathF.Atan2(p.Vx, -p.Vz);
                            cur += Math.Clamp(RallyTrackModel.Wrap(want - cur), -4f * dt, 4f * dt);
                            p.Vx = MathF.Sin(cur) * p.Speed; p.Vz = -MathF.Cos(cur) * p.Speed;
                            p.X += p.Vx * dt; p.Z += p.Vz * dt;
                            FollowGround(p, 1.6f, true);
                            return true;
                        }
                        p.Target = t; p.Phase = 0;
                    }
                    if (t < 0 || _k[t].State != KS.Racing) { p.Target = -1; p.X += p.Vx * dt; p.Z += p.Vz * dt; return ++p.Hits < 50; }     // lost its kart: flies on a little, then gone
                    var o = _k[t];
                    float sp = MathF.Sqrt(o.Vx * o.Vx + o.Vz * o.Vz);
                    p.Speed = MathF.Max(p.Speed, sp + 12f);
                    Steer(p, o, 5.5f);
                    p.X += p.Vx * dt; p.Z += p.Vz * dt;
                    p.Y += (o.Y + 1.3f - p.Y) * MathF.Min(1f, 3f * dt);
                    float dx = o.X - p.X, dz = o.Z - p.Z;
                    if (dx * dx + dz * dz < 1.8f * 1.8f)
                    {
                        if (!o.Grounded && o.Y > p.Y - 0.2f) return true;      // jumped over it: it keeps chasing
                        ItemHit(t, p.Owner, p.Item, 1.1f, 0.6f, 0f, p.X, p.Z);
                        return false;
                    }
                    return true;
                }
            case RallyItems.PjOwl:
                {
                    // flies along the road toward the leader, scattering anyone in its path; then dives onto the leader
                    int t = p.Target;
                    if (t < 0 || _k[t].State != KS.Racing) t = p.Target = OwlTarget(p.Owner);
                    if (t < 0 || t == p.Owner) return false;
                    var o = _k[t];
                    float L = _m.Length;
                    float gap = o.Tot - p.Tot;
                    float dxw = o.X - p.X, dzw = o.Z - p.Z, dw = MathF.Sqrt(dxw * dxw + dzw * dzw);
                    if (gap > 30f && dw > 30f)
                    {
                        p.Tot += p.Speed * dt;
                        float rel = ((p.Tot % L) + L) % L;
                        float s = _m.WrapS(_m.StartS + rel);
                        var pl = _m.PositionAt(s, 0f);
                        p.Vx = (pl.X - p.X) / dt; p.Vz = (pl.Z - p.Z) / dt;
                        p.X = pl.X; p.Z = pl.Z; p.Y += (pl.Y + 2.6f - p.Y) * 0.2f;
                        for (int j = 0; j < N && j < 64; j++)
                        {
                            if (j == p.Owner || j == t || (p.HitMask & (1UL << j)) != 0) continue;
                            var c = _k[j];
                            float dx = c.X - p.X, dz = c.Z - p.Z;
                            if (dx * dx + dz * dz < 3.2f * 3.2f && MathF.Abs(c.Y + 1f - p.Y) < 3f)
                            {
                                p.HitMask |= 1UL << j;
                                ItemHit(j, p.Owner, p.Item, 0.9f, 0.7f, 0f, p.X, p.Z);
                            }
                        }
                        return true;
                    }
                    // the dive
                    p.Speed = MathF.Max(70f, MathF.Sqrt(o.Vx * o.Vx + o.Vz * o.Vz) + 25f);
                    float step = p.Speed * dt;
                    if (dw <= step + 1.2f)
                    {
                        ItemHit(t, p.Owner, p.Item, 1.6f, 0.4f, 9f, p.X, p.Z);
                        Emit2("owlDive", t, p.Owner, p.Item);
                        return false;
                    }
                    p.Vx = dxw / dw * p.Speed; p.Vz = dzw / dw * p.Speed;
                    p.X += dxw / dw * step; p.Z += dzw / dw * step; p.Y += (o.Y + 1f - p.Y) * 0.15f;
                    p.Tot = o.Tot - dw;
                    return true;
                }
            case RallyItems.PjCandyCane:
                {
                    var owner = _k[p.Owner];
                    if (p.Phase == 0 && p.Age > 48) p.Phase = 1;
                    if (p.Phase == 1)
                    {
                        if (owner.State != KS.Racing) return false;
                        p.Speed = MathF.Max(p.Speed, MathF.Sqrt(owner.Vx * owner.Vx + owner.Vz * owner.Vz) + 18f);
                        Steer(p, owner, 4.5f);
                        float dx = owner.X - p.X, dz = owner.Z - p.Z;
                        if (dx * dx + dz * dz < 2.4f * 2.4f) { Emit("catch", p.Owner, p.Item); return false; }
                    }
                    p.X += p.Vx * dt; p.Z += p.Vz * dt;
                    FollowGround(p, 1.0f, true);
                    for (int j = 0; j < N && j < 64; j++)
                    {
                        if (j == p.Owner || (p.HitMask & (1UL << j)) != 0) continue;
                        var c = _k[j];
                        float dx = c.X - p.X, dz = c.Z - p.Z;
                        if (dx * dx + dz * dz < 1.6f * 1.6f && MathF.Abs(c.Y + 0.8f - p.Y) < 2.2f)
                        {
                            p.HitMask |= 1UL << j;
                            if (ItemHit(j, p.Owner, p.Item, 0.9f, 0.7f, 0f, p.X, p.Z) && ++p.Hits >= 3) return false;
                        }
                    }
                    return true;
                }
            case RallyItems.PjSlick:
            case RallyItems.PjPrank:
            case RallyItems.PjJack:
                {
                    float r = p.Type == RallyItems.PjSlick ? 2.3f : 1.4f;
                    for (int j = 0; j < N; j++)
                    {
                        var c = _k[j];
                        if (j == p.Owner && p.Age < 75) continue;
                        if (c.State != KS.Racing || !c.Grounded) continue;
                        float dx = c.X - p.X, dz = c.Z - p.Z;
                        if (dx * dx + dz * dz > r * r || MathF.Abs(c.Y - p.Y) > 1.5f) continue;
                        if (_ki[j].Star > 0 || _ki[j].Bell > 0) { if (p.Type != RallyItems.PjSlick) { Emit2("smashTrap", j, p.Owner, p.Item); return false; } continue; }
                        if (Immune(j)) continue;
                        switch (p.Type)
                        {
                            case RallyItems.PjSlick:
                                if (ItemHit(j, p.Owner, p.Item, 0.9f, 0.8f, 0f, p.X, p.Z) && ++p.Hits >= 3) return false;
                                break;
                            case RallyItems.PjPrank:
                                ItemHit(j, p.Owner, p.Item, 1.0f, 0.6f, 3.5f, p.X, p.Z); return false;
                            case RallyItems.PjJack:
                                ItemHit(j, p.Owner, p.Item, 0.9f, 0.65f, 10f, p.X, p.Z); return false;
                        }
                    }
                    return true;
                }
        }
        return false;
    }

    /// <summary><see cref="Proj.Phase"/> of a robin launched with no kart to chase: it flies along the road until it sees one (<see cref="RobinSeek"/>).</summary>
    private const int RobinSeeking = 1;

    /// <summary>The rival a seeking robin homes in on: a racing kart (not the thrower) within 45 m in front of it, at about its height; -1 none.</summary>
    private int RobinSeek(Proj p)
    {
        float sp = MathF.Sqrt(p.Vx * p.Vx + p.Vz * p.Vz);
        if (sp < 1e-3f) return -1;
        float fx = p.Vx / sp, fz = p.Vz / sp;
        int best = -1; float bd = float.MaxValue;
        for (int j = 0; j < N; j++)
        {
            if (j == p.Owner) continue;
            var o = _k[j];
            if (o.State != KS.Racing || MathF.Abs(o.Y + 1.3f - p.Y) > 5f) continue;
            float dx = o.X - p.X, dz = o.Z - p.Z, d = MathF.Sqrt(dx * dx + dz * dz);
            if (d > 45f || d < 0.5f || (dx * fx + dz * fz) < 0.5f * d) continue;
            if (d < bd) { bd = d; best = j; }
        }
        return best;
    }

    /// <summary>Turns a flying item toward a kart at most <paramref name="rate"/> rad/s, keeping its speed.</summary>
    private static void Steer(Proj p, Kart o, float rate)
    {
        float want = MathF.Atan2(o.X - p.X, -(o.Z - p.Z)), cur = MathF.Atan2(p.Vx, -p.Vz);
        cur += Math.Clamp(RallyTrackModel.Wrap(want - cur), -rate * Dt, rate * Dt);
        p.Vx = MathF.Sin(cur) * p.Speed; p.Vz = -MathF.Cos(cur) * p.Speed;
    }

    /// <summary>Keeps a flying item <paramref name="above"/> m over the road under it; false when it left the road (or the ground) for good.</summary>
    private bool FollowGround(Proj p, float above, bool flyOverGaps)
    {
        var tp = p.M.Project(p.X, p.Z, p.Seg); p.Seg = tp.Seg;
        if (MathF.Abs(tp.D) > tp.Half + 6f && !flyOverGaps) return false;
        if (!p.M.HasGroundAt(tp, _t)) return flyOverGaps;
        float gy = p.M.GroundHeight(tp) + above;
        p.Y += (gy - p.Y) * 0.35f;
        return true;
    }

    private bool HitsObstacle(Proj p)
    {
        foreach (int n in _obs.Near(p.X, p.Z))
        {
            var o = _obs.Items[n];
            if (p.Y < o.Y - 0.5f || p.Y > o.Top) continue;
            float dx = p.X - o.X, dz = p.Z - o.Z;
            if (dx * dx + dz * dz < (o.R + 0.3f) * (o.R + 0.3f)) return true;
        }
        return ItemHitsProp(p);      // a log, a stone or a present takes the hit (and a push)
    }

    /// <summary>The first racing kart within <paramref name="r"/> of the item (not <paramref name="skip"/>), -1 none.</summary>
    private int KartAt(Proj p, float r, int skip)
    {
        for (int j = 0; j < N; j++)
        {
            if (j == skip) continue;
            var c = _k[j];
            if (c.State != KS.Racing) continue;
            float dx = c.X - p.X, dz = c.Z - p.Z;
            if (dx * dx + dz * dz < r * r && MathF.Abs(c.Y + 0.6f - p.Y) < 2.2f) return j;
        }
        return -1;
    }

    // ---------------- wire ----------------

    private int FxBits(int i)
    {
        if (_ki.Length == 0) return 0;
        var q = _ki[i];
        int f = 0;
        if (q.Shield > 0) f |= RallyItems.FxShield;
        if (q.Bell > 0) f |= RallyItems.FxBell;
        if (q.Star > 0) f |= RallyItems.FxStar;
        if (q.Frost > 0) f |= RallyItems.FxFrost;
        if (q.Splat > 0) f |= RallyItems.FxSplat;
        if (q.Tow > 0) f |= RallyItems.FxTow;
        if (q.Invuln > 0 && q.Dizzy == 0) f |= RallyItems.FxInvuln;
        if (q.Dizzy > 0) f |= RallyItems.FxDizzy;
        if (q.Launched > 0) f |= RallyItems.FxLaunched;
        if (q.ItemBoost > 0) f |= RallyItems.FxBoostItem;
        int orbit = 0;
        for (int s = 0; s < 2; s++) if (q.Item[s] == RallyItems.SnowballTrio && q.Rl[s] == 0) orbit += q.Ch[s];
        f |= Math.Min(3, orbit) << RallyItems.FxOrbitShift;
        return f;
    }

    private RallyProj ProjWire(Proj p)
    {
        int? tg = p.Target >= 0 && p.Type is RallyItems.PjRobin or RallyItems.PjOwl ? P[p.Target].PlayerId : null;
        return new RallyProj(p.Type, P[p.Owner].PlayerId, R2(p.X), R2(p.Y), R2(p.Z), R3(MathF.Atan2(p.Vx, -p.Vz)),
            R2(Math.Clamp(p.Age / (float)Math.Max(1, p.Life), 0f, 1f)), tg);
    }

    /// <summary>Item boxes that are down as 30-bit words (null when every box is up).</summary>
    private int[]? BoxesDownWords()
    {
        int[]? w = null;
        for (int b = 0; b < _boxReady.Length; b++)
            if (_boxReady[b] > TickNo) { w ??= new int[(_boxReady.Length + 29) / 30]; w[b / 30] |= 1 << (b % 30); }
        return w;
    }

    /// <summary>The TV frame with the items: kart effects, held items, tow targets, boxes down, everything in play.</summary>
    private RallyFrame WithItems(RallyFrame f)
    {
        if (!ItemsOn) return f;
        var ks = f.K;
        for (int i = 0; i < ks.Length; i++)
        {
            var q = _ki[i];
            int fx = FxBits(i);
            ks[i] = ks[i] with
            {
                Ix = fx == 0 ? null : fx,
                It = q.Item[0] >= 0 ? q.Item[0] : null,
                Tg = q.Tow > 0 && q.TowT >= 0 ? P[q.TowT].PlayerId : null,
            };
        }
        RallyProj[]? pj = null;
        if (_projs.Count > 0) { pj = new RallyProj[_projs.Count]; for (int n = 0; n < pj.Length; n++) pj[n] = ProjWire(_projs[n]); }
        return f with { Ib = BoxesDownWords(), Pj = pj };
    }

    /// <summary>The phone view with the items: own slots, effects, splat, warnings; effects of the karts nearby, items within 90 m, boxes down.</summary>
    private RallyView WithItems(int i, RallyView v)
    {
        if (!ItemsOn) return v;
        var k = _k[i]; var q = _ki[i];
        int wn = 0;
        foreach (var p in _projs)
            if (p.Target == i && p.Owner != i && p.Type is RallyItems.PjRobin or RallyItems.PjOwl) wn |= p.Type == RallyItems.PjOwl ? 2 : 1;
        for (int j = 0; j < N; j++)
        {
            if (j == i) continue;
            var o = _k[j];
            if ((_ki[j].Star > 0 || _ki[j].Bell > 0) && MathF.Abs(o.Tot - k.Tot) < 25f) wn |= 4;
        }
        int fx = FxBits(i);
        var me = v.Me with
        {
            It = [q.Item[0], q.Ch[0], q.Rl[0], q.Item[1], q.Ch[1], q.Rl[1]],
            Ix = fx == 0 ? null : fx,
            Sx = q.Splat > 0 ? R2(q.Splat * Dt) : null,
            Wn = wn == 0 ? null : wn,
            Tg = q.Tow > 0 && q.TowT >= 0 ? P[q.TowT].PlayerId : null,
        };
        var near = v.Near;
        for (int c = 0; c < near.Length; c++)
        {
            int j = Index[near[c].Id];
            int f = FxBits(j);
            if (f != 0) near[c] = near[c] with { Ix = f, Tg = _ki[j].Tow > 0 && _ki[j].TowT >= 0 ? P[_ki[j].TowT].PlayerId : null };
        }
        List<RallyProj>? pj = null;
        foreach (var p in _projs)
        {
            float dx = p.X - k.X, dz = p.Z - k.Z;
            if (dx * dx + dz * dz < 90f * 90f) (pj ??= new()).Add(ProjWire(p));
        }
        return v with { Me = me, Pj = pj?.ToArray(), Ib = BoxesDownWords() };
    }
}

public partial class JingleRally
{
    /// <summary>On the run-up to a jump (a ramp or a gap up to 110 m ahead) or on its landing (45 m past its start): item hits there are softened.</summary>
    private bool NearJump(Kart k, float ahead = 110f)
    {
        var m = k.M; float s = k.Tp.S, L = m.Length;
        foreach (float js in JumpStarts(m))
        {
            float rel = js - s;
            if (!m.IsOpen) rel -= MathF.Round(rel / L) * L;
            if (rel > -45f && rel < ahead) return true;
        }
        return false;
    }
}
