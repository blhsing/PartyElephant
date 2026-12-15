using System;
using System.Numerics;
using PartyElephant.Core.Minigames;
using PartyElephant.Game.Highlights;

// Plain logic of the Jingle Rally item broadcast (no Godot types: the unit tests compile this folder too).
namespace PartyElephant.Game.Rally;

/// <summary>A Jingle Rally item event as the TV sees it: the sim kind ("item", "itemUse", "itemHit", "owlDive", "swap", "block", "splat", "frost",
/// "slingshot", "catch", "smashTrap"), <paramref name="P"/> and <paramref name="Q"/> player ids (-1 none; see JingleRally.Items.cs for who is who),
/// the item id (<see cref="RallyItems"/>), the position, the place of P and the field size.</summary>
public readonly record struct RallyItemEv(string Kind, int P, int Q, int Item, Vector3 Pos, int Place = 0, int Players = 8);

/// <summary>A highlight for an item event and where it goes: the live event director, the replay buffer.</summary>
public readonly record struct RallyItemHl(HlEvent Ev, bool Live, bool Replay);

/// <summary>A line for the ticker: a key under <c>mgScenes.rally.items</c>, the kart ids to name ({a}, {b}), the item ({item}) and a tone.</summary>
public readonly record struct RallyItemCall(string Key, int A, int B, int Item, RallyItemTone Tone);
public enum RallyItemTone { Neutral, Good, Bad, Gold }

/// <summary>Maps the Rally item events onto the shared highlight vocabulary (docs/BROADCAST_HIGHLIGHTS.md), the ticker and the sounds.</summary>
public static class RallyItemMap
{
    /// <summary>Items whose use is worth a camera: throws, the homing birds, the candy cane, the pudding, the blizzard, the star, the bell and the
    /// magnet. Cocoa, the shield and the traps (dropped behind) only matter when something happens; the Gift Swap has its own "swap" event.</summary>
    public static bool Launching(int item) => item is RallyItems.Snowball or RallyItems.CurlingStone or RallyItems.SnowballTrio or RallyItems.Robin
        or RallyItems.SnowOwl or RallyItems.CandyCane or RallyItems.PuddingSplat or RallyItems.Blizzard or RallyItems.ShootingStar or RallyItems.GoldenBell
        or RallyItems.Mistletoe;

    /// <summary>The field-wide or rare items: always called in the ticker, whatever the place.</summary>
    public static bool Big(int item) => item is RallyItems.SnowOwl or RallyItems.Blizzard or RallyItems.ShootingStar or RallyItems.GoldenBell or RallyItems.GiftSwap or RallyItems.PuddingSplat;

    /// <summary>How hard an item hits (the highlight value, impact-like: 9 = no bonus, 21 = the most).</summary>
    public static float HitSize(int item) => item switch
    {
        RallyItems.JackInBox => 18f, RallyItems.SnowOwl => 15f, RallyItems.PrankPresent => 16f, RallyItems.CurlingStone or RallyItems.Robin => 14f,
        RallyItems.ShootingStar or RallyItems.GoldenBell => 15f, RallyItems.EggnogSlick => 11f, _ => 12f,
    };

    /// <summary>The highlight for an item event, or null when another event covers it (the Gift Swap's hit is the swap; a frost or a splat is the
    /// blizzard's or the pudding's use) or it is not worth a camera.</summary>
    public static RallyItemHl? Map(in RallyItemEv e, double time)
    {
        int place = Math.Max(1, e.Place);
        switch (e.Kind)
        {
            case "item": return new(new HlEvent(HlKind.ItemPickup, time, e.P, -1, e.Pos, e.Item, place), true, false);
            case "itemUse":
                if (!Launching(e.Item)) return null;
                return new(new HlEvent(HlKind.ItemUse, time, e.P, e.Q >= 0 && e.Q != e.P ? e.Q : -1, e.Pos, e.Item, place), true, false);
            case "itemHit":
                if (e.Item == RallyItems.GiftSwap) return null;
                return new(new HlEvent(HlKind.ItemHit, time, e.P, e.Q != e.P ? e.Q : -1, e.Pos, HitSize(e.Item), place), true, true);
            case "owlDive": return new(new HlEvent(HlKind.BigHit, time, e.P, e.Q, e.Pos, 21f, place), true, true);
            case "swap": return new(new HlEvent(HlKind.Steal, time, e.P, e.Q, e.Pos, 1, place), true, true);
            case "block": return new(new HlEvent(HlKind.ItemHit, time, e.P, e.Q, e.Pos, 9f, place), true, false);
        }
        return null;
    }

    /// <summary>Which item events earn a ticker line. The big items always; the rest for the front of the field (or any kart in a small field).</summary>
    public static RallyItemCall? Callout(in RallyItemEv e)
    {
        bool small = e.Players <= 8;
        bool front = e.Place is > 0 and <= 3 || small;
        switch (e.Kind)
        {
            case "itemUse":
                switch (e.Item)
                {
                    case RallyItems.SnowOwl: return new("owl", e.P, -1, e.Item, RallyItemTone.Bad);
                    case RallyItems.Blizzard: return new("blizzard", e.P, -1, e.Item, RallyItemTone.Bad);
                    case RallyItems.ShootingStar: return new("star", e.P, -1, e.Item, RallyItemTone.Gold);
                    case RallyItems.GoldenBell: return new("bell", e.P, -1, e.Item, RallyItemTone.Gold);
                    case RallyItems.PuddingSplat: return new("pudding", e.P, -1, e.Item, RallyItemTone.Bad);
                    case RallyItems.GiftSwap: return null;      // the swap event names both
                }
                if (!front || e.Players > 12) return null;
                if (e.Q >= 0 && e.Q != e.P && Launching(e.Item)) return new("usesAt", e.P, e.Q, e.Item, RallyItemTone.Neutral);
                return Launching(e.Item) || e.Place is > 0 and <= 2 ? new("uses", e.P, -1, e.Item, RallyItemTone.Neutral) : null;
            case "itemHit":
                if (e.Item is RallyItems.GiftSwap or RallyItems.SnowOwl) return null;       // the swap and the dive have their own lines
                if (!(e.Place is > 0 and <= 5 || small)) return null;
                return e.Q >= 0 && e.Q != e.P ? new("hit", e.Q, e.P, e.Item, RallyItemTone.Bad) : new("caught", e.P, -1, e.Item, RallyItemTone.Bad);
            case "owlDive": return new("owlDive", e.P, e.Q, RallyItems.SnowOwl, RallyItemTone.Bad);
            case "swap": return new("swap", e.P, e.Q, RallyItems.GiftSwap, RallyItemTone.Gold);
            case "block": return front ? new("block", e.P, e.Q, e.Item, RallyItemTone.Good) : null;
            case "slingshot": return e.Place is > 0 and <= 3 ? new("slingshot", e.P, e.Q, RallyItems.Mistletoe, RallyItemTone.Good) : null;
        }
        return null;
    }

    /// <summary>The sound of an item when it is used (existing sfx ids: a thrown snowball, a sliding stone, a bird, a gust...).</summary>
    public static (string Id, float Db, float Pitch) UseSound(int item) => item switch
    {
        RallyItems.Snowball or RallyItems.SnowballTrio => ("dash_whoosh", -6f, 1.35f),
        RallyItems.CurlingStone => ("cube_land", -5f, 0.65f),
        RallyItems.Robin => ("glider_out", -6f, 1.4f),
        RallyItems.SnowOwl => ("glider_whoosh", -3f, 0.7f),
        RallyItems.CandyCane => ("glider_whoosh", -6f, 1.5f),
        RallyItems.CocoaTurbo or RallyItems.TripleCocoa => ("speed_up", -5f, 1f),
        RallyItems.EggnogSlick => ("sizzle_complete", -7f, 0.8f),
        RallyItems.PrankPresent => ("gift_ribbon", -6f, 0.8f),
        RallyItems.JackInBox => ("trapdoor_clunk", -6f, 1.2f),
        RallyItems.PuddingSplat => ("cube_flyoff", -5f, 0.8f),
        RallyItems.Blizzard => ("danger_freeze", -3f, 1f),
        RallyItems.ShootingStar => ("dash_ready", -4f, 1.3f),
        RallyItems.GoldenBell => ("santa_bells", -5f, 1.2f),
        RallyItems.GiftSwap => ("steal_whoosh", -4f, 1f),
        RallyItems.Mistletoe => ("ui_join_pop", -6f, 0.8f),
        RallyItems.BaubleShield => ("ui_toggle_on", -6f, 0.9f),
        _ => ("dash_whoosh", -6f, 1.2f),
    };

    /// <summary>The sound of an item hitting a kart.</summary>
    public static (string Id, float Db, float Pitch) HitSound(int item) => item switch
    {
        RallyItems.Snowball or RallyItems.SnowballTrio => ("bump", -4f, 0.8f),
        RallyItems.CurlingStone => ("obstacle_hit", -3f, 0.8f),
        RallyItems.JackInBox => ("boing", -3f, 0.9f),
        RallyItems.PrankPresent => ("gift_paper_rip", -3f, 1f),
        RallyItems.EggnogSlick => ("near_miss", -6f, 0.8f),
        RallyItems.ShootingStar or RallyItems.GoldenBell => ("bump_big", -3f, 1.2f),
        _ => ("bump_big", -4f, 1f),
    };
}
