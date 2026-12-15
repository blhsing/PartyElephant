using PartyElephant.Core.Minigames;

namespace PartyElephant.Core.Broadcast;

/// <summary>Where a player is when the judge looks (from the TV frame or the sim): position, heading (0 = -Z, + clockwise), place (1 = leading, 0 = unknown), balloons (-1 = none in this game), and whether it is still in play.</summary>
public readonly record struct PlayState(float X, float Z, float Heading, int Place, int Balloons, bool Active = true);

/// <summary>
/// A play worth a word from the hosts (<see cref="PlayJudge"/>). <see cref="Kind"/>: far (an item hit from range), leader (an item
/// hit on the leader), finish (an item takes the last balloon), multi (one item pops two or more), save (a guard used just in time
/// blocks a hit), reflect, talent (a talent leads to a pop, a steal or a pass), ram (a boost item rams a balloon away), escape (an
/// item or talent gets clear of a chaser), or waste (a thrown item that hit nothing: light teasing only).
/// <see cref="ItemId"/> indexes the game's item ids (<see cref="IsTalent"/>: its talent ids), -1 when unknown. <see cref="OtherId"/>: the victim, attacker or chaser.
/// </summary>
public sealed record GoodPlay(string Kind, int PlayerId, int OtherId, int Tick, float Score, int ItemId, bool IsTalent, float? Range = null, int Victims = 1)
{
    public bool Waste => Kind == "waste";

    /// <summary>The play kinds, waste last (each has <c>*.play.kind</c> templates; all but waste a <c>*.review.play.kind</c>).</summary>
    public static readonly string[] Kinds = ["far", "leader", "finish", "multi", "save", "reflect", "talent", "ram", "escape", "waste"];
}

/// <summary>
/// Judges good use of items and talents from a minigame's frame events (docs/BROADCAST_HIGHLIGHTS.md "Good plays"). Generic: it
/// keys on event kinds and fields, never on a fixed list of items, so new items (and Rally talents) feed it as long as the sim emits
/// <c>itemUse</c> (p user, v item id), <c>talent</c> (p user, v talent index) and the outcome events: <c>pop</c>/<c>elim</c> (Pop) or <c>itemHit</c> (Rally: p victim, q attacker, v item, r range)
/// (p victim, q attacker, v cause), <c>steal</c>/<c>overtake</c> (p the one gaining), <c>block</c>/<c>shield</c>/<c>reflect</c>
/// (p defender, q attacker). Positions (<see cref="PlayState"/>) are optional: without them range, leader and escape are not judged.
/// <para>A play is returned when its score reaches <see cref="MinScore"/>; a waste comes back with a low score and is the director's to tease or ignore.</para>
/// </summary>
public sealed class PlayJudge
{
    public const float MinScore = 0.5f;
    public const float FarRange = 25f, VeryFarRange = 40f;
    /// <summary>Seconds: a guard used this recently that blocks counts as a save; a talent is credited with what follows this soon; and so on.</summary>
    public const double SaveWindow = 3.0, TalentWindow = 4.0, RamWindow = 2.5, ShotWindow = 3.0, EscapeAfter = 3.0, WasteAfter = 6.0, UseMemory = 30.0;
    /// <summary>A chaser is a rival this close behind at the use; it is shaken off when it is this far away <see cref="EscapeAfter"/> seconds later.</summary>
    public const float ChaseRadius = 12f, ClearRadius = 22f;

    // Pop cause codes (PopCause) that are not items: hazard, zone, fall, gremlin, ram, stomp
    private static readonly HashSet<int> NonItemCauses = [PopCause.Hazard, PopCause.Zone, PopCause.Fall, PopCause.Gremlin, PopCause.Ram, PopCause.Stomp];
    // cause -> words of the item ids it can come from (the first names the default item); matched by name, so a Triple Snowball counts as a snowball
    private static readonly Dictionary<int, string[]> CauseWords = new()
    {
        [PopCause.Snowball] = ["snowball"], [PopCause.Robin] = ["robin"], [PopCause.Bomb] = ["presentBomb", "bomb", "jack"],
        [PopCause.Firecracker] = ["firecracker"], [PopCause.Holly] = ["holly"], [PopCause.Fruitcake] = ["fruitcake"], [PopCause.Cannon] = ["cannon"],
    };
    // items thrown at someone: a miss is a waste
    private static readonly string[] ThrownWords = ["snowball", "robin", "cannon", "fruitcake", "firecracker", "curling", "candyCane"];

    private sealed class Use(int player, int item, bool talent, int tick, PlayState? at, int[] chasers)
    {
        public readonly int Player = player, Item = item, Tick = tick;
        public readonly bool Talent = talent;
        public readonly PlayState? At = at;
        public readonly int[] Chasers = chasers;
        public bool Credited, EscapeChecked, WasteChecked;
    }

    private readonly int _hz;
    private readonly List<Use> _uses = [];
    private readonly List<(int Tick, int Player, int Other, string Kind)> _recent = [];
    private string _game;

    public PlayJudge(string gameId, int hz = SimBase.Hz) { _game = gameId; _hz = hz; }

    public string GameId => _game;

    public void Reset(string gameId) { _game = gameId; _uses.Clear(); _recent.Clear(); }

    /// <summary>A use still waits for a later verdict (an escape or a waste): feed frames even without new events.</summary>
    public bool Waiting => _uses.Any(u => !u.Credited && (!u.EscapeChecked || (!u.Talent && !u.WasteChecked)));

    /// <summary>The item ids of a game (the <c>itemUse</c> value indexes them); empty when it has none.</summary>
    public static IReadOnlyList<string> ItemIds(string gameId) => gameId switch { "pop" => PopItems.Names, "rally" => RallyItems.Names, _ => [] };

    /// <summary>The talent ids of a game (the <c>talent</c> value indexes them): Jingle Pop and Jingle Rally share the kart talents.</summary>
    public static IReadOnlyList<string> TalentIds(string gameId) => gameId is "pop" or "rally" ? KartTalents.Ids : [];

    public static string? IdOf(string gameId, int itemId, bool talent)
    {
        var ids = talent ? TalentIds(gameId) : ItemIds(gameId);
        return itemId >= 0 && itemId < ids.Count ? ids[itemId] : null;
    }

    private int W(double seconds) => (int)Math.Round(seconds * _hz);

    /// <summary>
    /// Takes one frame's new events (in tick order) and the frame's tick; <paramref name="states"/> holds every player's state now by
    /// player id (null = unknown). Returns the plays judged now: hits, saves and finishes at once, escapes and wastes a few seconds after the use.
    /// </summary>
    public List<GoodPlay> Feed(IReadOnlyList<FrameEvent> events, int tick, IReadOnlyDictionary<int, PlayState>? states = null)
    {
        var plays = new List<GoodPlay>();
        PlayState? S(int id) => id >= 0 && states is not null && states.TryGetValue(id, out var s) ? s : null;
        bool Same(FrameEvent x, FrameEvent e) => Math.Abs(x.T - e.T) <= 1;

        // item pops of this batch, grouped by attacker, so one bomb that pops three is one play
        var itemPops = new Dictionary<int, List<(FrameEvent E, bool Elim)>>();
        // Rally item hits (p victim, q attacker, v item, r range from the user at the hit), grouped by attacker like the pops
        var itemHits = new Dictionary<int, List<FrameEvent>>();
        foreach (var e in events)
        {
            if (e.P < 0) continue;
            _recent.Add((e.T, e.P, e.Q ?? -1, e.K));
            switch (e.K)
            {
                case "itemUse" or "talent":
                    _uses.Add(new Use(e.P, (int)MathF.Round(e.V ?? -1), e.K == "talent", e.T, S(e.P), Chasers(e.P, states)));
                    break;
                case "pop" when e.Q is int a && a >= 0 && a != e.P:
                {
                    if (NonItemCauses.Contains((int)MathF.Round(e.V ?? 0))) break;
                    // a reflected shot pops its own thrower: that is the mirror's play, not a throw by the defender
                    if (events.Any(x => x.K == "reflect" && x.P == a && x.Q == e.P && Same(x, e))) break;
                    bool elim = events.Any(x => x.K == "elim" && x.P == e.P && Same(x, e));
                    if (!itemPops.TryGetValue(a, out var l)) itemPops[a] = l = [];
                    if (l.All(x => x.E.P != e.P)) l.Add((e, elim));
                    break;
                }
                case "itemHit" when e.Q is int h && h >= 0 && h != e.P:
                {
                    if (!itemHits.TryGetValue(h, out var l)) itemHits[h] = l = [];
                    if (l.All(x => x.P != e.P)) l.Add(e);
                    break;
                }
                case "block" or "shield":
                {
                    // a guard put up just before the hit: a save (an old guard that happens to be up is not a play)
                    if (LastUse(e.P, e.T, W(SaveWindow), talent: false) is { } u)
                    {
                        plays.Add(new GoodPlay("save", e.P, e.Q ?? -1, e.T, 0.55f, u.Item, u.Talent));
                        u.Credited = true;
                    }
                    break;
                }
                case "reflect":
                {
                    int att = e.Q ?? -1;
                    bool popped = events.Any(x => x.K == "pop" && x.P == att && x.Q == e.P && Same(x, e));
                    var u = LastUse(e.P, e.T, W(10), talent: false);
                    if (u is not null) u.Credited = true;
                    plays.Add(new GoodPlay("reflect", e.P, att, e.T, popped ? 0.7f : 0.5f, u?.Item ?? FirstItem("mirror"), false));
                    break;
                }
            }
        }

        foreach (var (attacker, pops) in itemPops)
        {
            var first = pops[0].E;
            int item = ItemFor(attacker, (int)MathF.Round(first.V ?? 0), first.T);
            foreach (var u in _uses.Where(u => u.Player == attacker && !u.Talent)) u.Credited = true;      // the throw found someone
            if (pops.Count >= 2)
            {
                float s = Math.Min(0.95f, 0.62f + 0.1f * (pops.Count - 2) + (pops.Any(p => p.Elim) ? 0.1f : 0f));
                plays.Add(new GoodPlay("multi", attacker, first.P, first.T, s, item, false, Victims: pops.Count));
                continue;
            }
            var (pe, elim) = pops[0];
            var me = S(attacker); var them = S(pe.P);
            // range only counts for a shot in flight (used moments ago), not for a trap someone drove into later
            float? range = null;
            if (me is { } m && them is { } t && LastUse(attacker, pe.T, W(ShotWindow), talent: false) is not null)
                range = MathF.Sqrt((m.X - t.X) * (m.X - t.X) + (m.Z - t.Z) * (m.Z - t.Z));
            bool leader = them is { Place: 1 } && me is not { Place: 1 };
            float score = 0.42f;
            if (range >= FarRange) score += 0.18f;
            if (range >= VeryFarRange) score += 0.1f;
            if (leader) score += 0.15f;
            if (elim) score += 0.2f;
            string kind = elim ? "finish" : leader ? "leader" : "far";
            if (score >= MinScore) plays.Add(new GoodPlay(kind, attacker, pe.P, pe.T, Math.Min(0.95f, score), item, false, range));
        }

        // Rally: the hit names its item and range itself; one item that hits two or more is a multi, a hit on the leader or from far a play
        foreach (var (attacker, hits) in itemHits)
        {
            var first = hits[0];
            int item = first.V is float v ? (int)MathF.Round(v) : -1;
            foreach (var u in _uses.Where(u => u.Player == attacker && !u.Talent)) u.Credited = true;
            if (hits.Count >= 2)
            {
                plays.Add(new GoodPlay("multi", attacker, first.P, first.T, Math.Min(0.95f, 0.62f + 0.1f * (hits.Count - 2)), item, false, Victims: hits.Count));
                continue;
            }
            var me = S(attacker); var them = S(first.P);
            // range only counts for a shot in flight (a throw or a homing item used moments ago), not for a trap someone drove into later
            float? range = Thrown(item) && LastUse(attacker, first.T, W(ShotWindow), talent: false) is not null ? first.R : null;
            bool leader = them is { Place: 1 } && me is not { Place: 1 };
            float score = 0.42f;
            if (range >= FarRange) score += 0.18f;
            if (range >= VeryFarRange) score += 0.1f;
            if (leader) score += 0.15f;
            if (score >= MinScore) plays.Add(new GoodPlay(leader ? "leader" : "far", attacker, first.P, first.T, Math.Min(0.95f, score), item, false, range));
        }

        // a talent (or a boost item) that leads to a pop, a steal or a pass a moment later
        foreach (var e in events)
        {
            bool gain = e.K is "steal" or "overtake" && e.P >= 0;
            bool hurt = e.K == "pop" && e.Q is int q && q >= 0 && q != e.P;
            if (!gain && !hurt) continue;
            int who = gain ? e.P : e.Q!.Value;
            if (LastUse(who, e.T, W(TalentWindow), talent: true) is { Credited: false } tal)
            {
                bool elim = hurt && events.Any(x => x.K == "elim" && x.P == e.P && Same(x, e));
                plays.Add(new GoodPlay("talent", who, gain ? e.Q ?? -1 : e.P, e.T, elim ? 0.7f : 0.55f, tal.Item, true));
                tal.Credited = true;
                continue;
            }
            if (e.K == "steal" && LastUse(who, e.T, W(RamWindow), talent: false) is { Credited: false } u && !Thrown(u.Item))
            {
                plays.Add(new GoodPlay("ram", who, e.Q ?? -1, e.T, 0.52f, u.Item, false));
                u.Credited = true;
            }
        }

        // later verdicts: an escape (a chaser shaken off) and a waste (a throw that found nobody)
        foreach (var u in _uses)
        {
            int age = tick - u.Tick;
            if (u.Credited) continue;
            if (!u.EscapeChecked && age >= W(EscapeAfter))
            {
                u.EscapeChecked = true;
                if (!Thrown(u.Item) || u.Talent)
                    if (Escaped(u, states) is { } chaser)
                    {
                        plays.Add(new GoodPlay("escape", u.Player, chaser, tick, u.At?.Balloons == 1 ? 0.6f : 0.5f, u.Item, u.Talent));
                        u.Credited = true;
                        continue;
                    }
            }
            if (!u.Talent && !u.WasteChecked && age >= W(WasteAfter))
            {
                u.WasteChecked = true;
                if (Thrown(u.Item) && !Involved(u.Player, u.Tick, tick) && S(u.Player) is not { Active: false })
                    plays.Add(new GoodPlay("waste", u.Player, -1, tick, 0.4f, u.Item, false));
            }
        }
        _uses.RemoveAll(u => tick - u.Tick > W(UseMemory));
        _recent.RemoveAll(r => tick - r.Tick > W(UseMemory));
        return plays;
    }

    private Use? LastUse(int player, int tick, int window, bool? talent) =>
        _uses.LastOrDefault(u => u.Player == player && tick - u.Tick >= 0 && tick - u.Tick <= window && (talent is null || u.Talent == talent));

    /// <summary>Rivals in play within <see cref="ChaseRadius"/> and behind the user (not ahead of its nose).</summary>
    private static int[] Chasers(int player, IReadOnlyDictionary<int, PlayState>? states)
    {
        if (states is null || !states.TryGetValue(player, out var me) || !me.Active) return [];
        float fx = MathF.Sin(me.Heading), fz = -MathF.Cos(me.Heading);
        var list = new List<int>();
        foreach (var (id, s) in states)
        {
            if (id == player || !s.Active) continue;
            float dx = s.X - me.X, dz = s.Z - me.Z, d = MathF.Sqrt(dx * dx + dz * dz);
            if (d <= ChaseRadius && dx * fx + dz * fz < 0.3f * d) list.Add(id);
        }
        return list.ToArray();
    }

    /// <summary>The item behind an item pop: the attacker's latest use whose id fits the cause (a Triple Snowball for a snowball), else the cause's own item; -1 when unknown.</summary>
    private int ItemFor(int attacker, int cause, int tick)
    {
        var ids = ItemIds(_game);
        var words = CauseWords.GetValueOrDefault(cause) ?? [];
        var u = _uses.LastOrDefault(u => u.Player == attacker && !u.Talent && tick - u.Tick <= W(UseMemory) && u.Item >= 0 && u.Item < ids.Count
            && words.Any(w => ids[u.Item].Contains(w, StringComparison.OrdinalIgnoreCase)));
        if (u is not null) return u.Item;
        // the plain item of that cause (snowball before tripleSnowball), else any item with the word
        foreach (var w in words)
            for (int i = 0; i < ids.Count; i++)
                if (ids[i].Equals(w, StringComparison.OrdinalIgnoreCase) || ids[i].Equals(w + "s", StringComparison.OrdinalIgnoreCase)) return i;
        foreach (var w in words) if (FirstItem(w) is var i and >= 0) return i;
        return -1;
    }

    private int FirstItem(string word)
    {
        var ids = ItemIds(_game);
        for (int i = 0; i < ids.Count; i++) if (ids[i].Contains(word, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    private bool Thrown(int item) => IdOf(_game, item, false) is { } id && ThrownWords.Any(w => id.Contains(w, StringComparison.OrdinalIgnoreCase));

    /// <summary>The user took part in something since the use (hit, blocked, was hit or fell): the throw was not simply wasted.</summary>
    private bool Involved(int player, int from, int to) =>
        _recent.Any(r => r.Tick >= from && r.Tick <= to && (r.Other == player || (r.Player == player && r.Kind is "pop" or "elim" or "steal" or "fall")));

    /// <summary>A chaser that was close behind at the use is far away now, and the user was not popped and did not fall meanwhile: its id, else null.</summary>
    private int? Escaped(Use u, IReadOnlyDictionary<int, PlayState>? states)
    {
        if (states is null || u.At is not { Active: true } || u.Chasers.Length == 0) return null;
        if (!states.TryGetValue(u.Player, out var now) || !now.Active) return null;
        if (_recent.Any(r => r.Player == u.Player && r.Tick >= u.Tick && r.Kind is "pop" or "fall" or "elim" or "respawn")) return null;
        foreach (int id in u.Chasers)
        {
            if (!states.TryGetValue(id, out var c) || !c.Active) continue;
            // a chaser that was popped, fell or respawned moved for another reason
            if (_recent.Any(r => r.Player == id && r.Tick >= u.Tick && r.Kind is "pop" or "fall" or "elim" or "respawn" or "spin")) continue;
            float d = MathF.Sqrt((c.X - now.X) * (c.X - now.X) + (c.Z - now.Z) * (c.Z - now.Z));
            if (d >= ClearRadius) return id;
        }
        return null;
    }

    /// <summary>The broadcast event of a play (kind <c>play.kind</c>, significance = its score), with the item or talent name to call.</summary>
    public static BroadcastEvent ToEvent(string gameId, GoodPlay p, Func<int, string?> nameOf, string? itemName) =>
        new(gameId, "play." + p.Kind, p.Tick, p.PlayerId, p.PlayerId >= 0 ? nameOf(p.PlayerId) : null, p.OtherId >= 0 ? nameOf(p.OtherId) : null, p.Score)
        { Item = itemName, Play = p };
}

/// <summary>
/// The spoken names of items and talents, by id (the TV passes its own i18n names when it has them, so new items read right at once).
/// An unknown id reads as its words in English ("tripleSnowball" -> "Triple Snowball") and as null in Chinese (the hosts then use a line without the item).
/// </summary>
public static class PlayNames
{
    private static readonly Dictionary<string, (string Zh, string En)> Table = new()
    {
        ["cocoaTurbo"] = ("可可加速", "Cocoa Turbo"), ["tripleCocoa"] = ("三連可可", "Triple Cocoa"), ["snowball"] = ("雪球", "Snowball"),
        ["tripleSnowball"] = ("三連雪球", "Triple Snowball"), ["robin"] = ("知更鳥", "Robin"), ["presentBomb"] = ("禮物炸彈", "Present Bomb"),
        ["eggnogSlick"] = ("蛋酒滑溜", "Eggnog Slick"), ["fruitcake"] = ("水果蛋糕", "Fruitcake"), ["baubleShield"] = ("裝飾球護盾", "Bauble Shield"),
        ["mirrorStar"] = ("魔鏡星", "Mirror Star"), ["jackInBox"] = ("彈跳小丑盒", "Jack-in-the-Box"), ["hollyWreath"] = ("冬青花環", "Holly Wreath"),
        ["spareBalloon"] = ("備用氣球", "Spare Balloon"), ["firecrackers"] = ("鞭炮", "Firecrackers"), ["mistletoeMagnet"] = ("槲寄生磁鐵", "Mistletoe Magnet"),
        ["windUpKey"] = ("發條鑰匙", "Wind-Up Key"), ["snowCannon"] = ("雪球砲", "Snow Cannon"),
        ["sugarRush"] = ("糖果衝刺", "Sugar Rush"), ["groupHug"] = ("大擁抱", "Group Hug"), ["iceRink"] = ("溜冰場", "Ice Rink"),
        ["towHook"] = ("拖鉤", "Tow Hook"), ["sootCloud"] = ("煤灰雲", "Soot Cloud"), ["switcheroo"] = ("大風吹", "Switcheroo"),
    };

    // Jingle Rally's items (RallyItems.Names): some share an id with a Pop item but have their own Rally names
    private static readonly Dictionary<string, (string Zh, string En)> RallyTable = new()
    {
        ["snowball"] = ("雪球", "Snowball"), ["curlingStone"] = ("冰壺", "Curling Stone"), ["snowballTrio"] = ("三顆雪球", "Snowball Trio"),
        ["robin"] = ("追蹤知更鳥", "Homing Robin"), ["snowOwl"] = ("雪鴞", "Snow Owl"), ["candyCane"] = ("拐杖糖迴旋鏢", "Candy Cane Boomerang"),
        ["cocoaTurbo"] = ("熱可可噴射", "Cocoa Turbo"), ["tripleCocoa"] = ("三連熱可可", "Triple Cocoa"), ["eggnogSlick"] = ("蛋酒油漬", "Eggnog Slick"),
        ["prankPresent"] = ("惡作劇禮物", "Prank Present"), ["jackInBox"] = ("彈簧盒", "Jack-in-the-Box"), ["puddingSplat"] = ("布丁糊臉", "Pudding Splat"),
        ["blizzard"] = ("暴風雪", "Blizzard"), ["shootingStar"] = ("流星", "Shooting Star"), ["goldenBell"] = ("金鈴", "Golden Bell"),
        ["giftSwap"] = ("交換禮物", "Gift Swap"), ["mistletoe"] = ("槲寄生磁鐵", "Mistletoe Magnet"), ["baubleShield"] = ("彩球護盾", "Bauble Shield"),
    };

    public static string? Of(string lang, string gameId, int itemId, bool talent)
    {
        if (PlayJudge.IdOf(gameId, itemId, talent) is not { } id) return null;
        bool en = lang == "en";
        if (gameId == "rally" && !talent && RallyTable.TryGetValue(id, out var r)) return en ? r.En : r.Zh;
        if (Table.TryGetValue(id, out var n)) return en ? n.En : n.Zh;
        if (!en) return null;
        var sb = new System.Text.StringBuilder();
        foreach (char c in id)
        {
            if (char.IsUpper(c) && sb.Length > 0) sb.Append(' ');
            sb.Append(sb.Length == 0 ? char.ToUpperInvariant(c) : c);
        }
        return sb.ToString();
    }
}
