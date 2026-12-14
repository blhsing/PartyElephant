using System;
using System.Numerics;
using PartyElephant.Game.Highlights;

namespace PartyElephant.Game.Pop;

/// <summary>A Jingle Pop sim event as the view sees it. <paramref name="V"/> = the event value (cause code for pop/elim/fall/itemHit, item id for item/itemUse, how for steal, <see cref="PopHighlightMap.SnowBits"/> for snowHit);
/// <paramref name="P"/> and <paramref name="Q"/> are player ids (pop: P victim, Q attacker; steal: P thief, Q victim; itemHit and snowHit: P victim, Q owner; itemUse and fall: P the kart);
/// <paramref name="BalloonsLeft"/> = the main kart's balloons after the event; <paramref name="Place"/> its place; <paramref name="Alive"/> karts alive.</summary>
public readonly record struct PopEv(string Kind, int V, int P, int Q, Vector3 Pos, int BalloonsLeft = 0, int Place = 0, int Alive = 0);

/// <summary>What the broadcast shows about an event in text: a template key under mgScenes.pop, the kart ids to name, an item id and a tone.</summary>
public readonly record struct PopCallout(string Key, int A, int B, int Item, PopTone Tone);
public enum PopTone { Neutral, Good, Bad, Gold }

/// <summary>Maps sim events onto the shared highlight vocabulary (docs/BROADCAST_HIGHLIGHTS.md, docs/POP.md "Highlight mapping").</summary>
public static class PopHighlightMap
{
    public static class Cause { public const int Snowball = 1, Robin = 2, Bomb = 3, Firecracker = 4, Holly = 5, Fruitcake = 6, Hazard = 7, Zone = 8, Fall = 9, Gremlin = 10, Ram = 11, Stomp = 12, Cannon = 13; }
    public static class Item { public const int TripleSnowball = 2, ShieldBauble = 7, MirrorStar = 8, HollyWreath = 10, SpareBalloon = 11, MistletoeMagnet = 13, WindUpKey = 14, Snowball = 16; }

    /// <summary>Bits of a <c>snowHit</c> event's V: thrown backward and after a wall bounce come from the sim; <see cref="Long"/> is added by the view
    /// when the throw covered at least <see cref="LongShotMetres"/> (the sim does not send the distance).</summary>
    public static class SnowBits { public const int Back = 1, Bank = 2, Long = 4; }
    public const float LongShotMetres = 25f;

    /// <summary>The snowHit bits with the long-range bit from the throw distance (m) added.</summary>
    public static int SnowHitBits(int simBits, float throwMetres) => (simBits & (SnowBits.Back | SnowBits.Bank)) | (throwMetres >= LongShotMetres ? SnowBits.Long : 0);

    /// <summary>True for items that launch or place something worth a camera; the defensive ones only matter when they hit. The single Snowball is the
    /// staple (about a third of all draws, thrown constantly): its throws are not worth a camera, its hits are (snowHit).</summary>
    public static bool LaunchingItem(int item) => item is not (Item.ShieldBauble or Item.MirrorStar or Item.HollyWreath or Item.SpareBalloon or Item.MistletoeMagnet or Item.WindUpKey or Item.Snowball or < 0);

    /// <summary>Highlight value of a thrown snowball's hit (ItemHit: above 9 raises the priority): a plain hit is a little worth, a long shot more,
    /// over the shoulder or off the wall a lot, both the most.</summary>
    public static float SnowHitValue(int bits)
    {
        bool back = (bits & SnowBits.Back) != 0, bank = (bits & SnowBits.Bank) != 0;
        return back && bank ? 20f : back || bank ? 17f : (bits & SnowBits.Long) != 0 ? 14f : 11f;
    }

    /// <summary>The callout key of a trick snowball hit (null for a plain one: the pop callout covers it).</summary>
    public static string? SnowHitKey(int bits)
    {
        bool back = (bits & SnowBits.Back) != 0, bank = (bits & SnowBits.Bank) != 0;
        return back && bank ? "snowTrick" : back ? "snowBack" : bank ? "snowBank" : (bits & SnowBits.Long) != 0 ? "snowLong" : null;
    }

    public static bool BigCause(int cause) => cause is Cause.Bomb or Cause.Cannon or Cause.Stomp;

    /// <summary>The highlight event for a sim event, or null when it is covered elsewhere or not worth one (a steal also sends a pop, an elimination also sends a pop,
    /// a fall sends its own event, hazards are ignored).</summary>
    public static HlEvent? Map(in PopEv e, double time)
    {
        int place = EffectivePlace(e);
        switch (e.Kind)
        {
            case "pop":
                if (e.BalloonsLeft <= 0) return null;                                        // the elimination covers it
                if (e.V is Cause.Ram or Cause.Stomp or Cause.Fall or Cause.Hazard) return null;   // steal, fall and hazard cover those
                if (e.V == Cause.Bomb || e.V == Cause.Cannon) return new HlEvent(HlKind.BigHit, time, e.P, e.Q, e.Pos, 14, place);
                return new HlEvent(HlKind.BalloonPop, time, e.P, e.Q, e.Pos, 1 + (e.BalloonsLeft == 1 ? 1 : 0), place);
            case "elim": return new HlEvent(HlKind.Elimination, time, e.P, e.Q, e.Pos, e.V, place);
            case "steal": return new HlEvent(e.V == 2 ? HlKind.BigHit : HlKind.Steal, time, e.P, e.Q, e.Pos, e.V == 2 ? 14 : e.V, place);
            case "itemUse": return LaunchingItem(e.V) ? new HlEvent(HlKind.ItemUse, time, e.P, -1, e.Pos, e.V, place) : null;
            case "itemHit": return e.V == Cause.Snowball ? null : new HlEvent(HlKind.ItemHit, time, e.P, e.Q, e.Pos, 14, place);   // a thrown snowball: snowHit covers it
            case "snowHit": return new HlEvent(HlKind.ItemHit, time, e.P, e.Q, e.Pos, SnowHitValue(e.V), place);
            case "fall": return new HlEvent(HlKind.Fall, time, e.P, -1, e.Pos, e.V, place);
        }
        return null;
    }

    /// <summary>The place used for the priority bonus: the front of the field gets more airtime, and in the last three every event counts as the front.</summary>
    public static int EffectivePlace(in PopEv e)
    {
        int place = Math.Max(1, e.Place);
        if (e.Alive is > 0 and <= 3) place = 1;
        return place;
    }

    /// <summary>Priority of the mapped event after the shared table (null when it maps to nothing).</summary>
    public static int? Priority(in PopEv e)
    {
        if (Map(e, 0) is not { } h) return null;
        return HlTable.Priority(h);
    }

    /// <summary>Which events earn a text callout in the ticker. At 36 players only the knock-outs, steals, last balloons, gremlin bursts and the match events.</summary>
    public static PopCallout? Callout(in PopEv e, int players)
    {
        bool big = players > 12;
        switch (e.Kind)
        {
            case "elim": return e.Q >= 0 && e.Q != e.P ? new("outBy", e.Q, e.P, 0, PopTone.Bad) : new("out1", -1, e.P, 0, PopTone.Bad);
            case "steal": return new("steals", e.P, e.Q, 0, PopTone.Gold);
            case "pop":
                if (e.BalloonsLeft <= 0) return null;
                if (e.BalloonsLeft == 1) return new("lastBalloon", e.P, -1, 0, PopTone.Bad);
                if (big || e.V is Cause.Ram or Cause.Stomp) return null;
                return e.Q >= 0 && e.Q != e.P ? new("popBy", e.Q, e.P, 0, PopTone.Neutral) : new("popLoses", -1, e.P, 0, PopTone.Neutral);
            case "burst": return new("burst", e.P, e.Q, 0, PopTone.Bad);
            case "gremlin": return new("gremlinNow", e.P, -1, 0, PopTone.Bad);
            case "gremKill": return big ? null : new("gremKill", e.Q >= 0 ? e.Q : e.P, -1, 0, PopTone.Good);
            case "fall": return big && e.Place > 6 ? null : new("fell", e.P, -1, 0, PopTone.Neutral);
            case "zoneWarn": return new("zoneWarn", -1, -1, 0, PopTone.Bad);
            case "shake": return new("shake", -1, -1, 0, PopTone.Gold);
            case "itemUse": return !big && LaunchingItem(e.V) && e.Place is > 0 and <= 3 ? new("itemUse", e.P, -1, e.V, PopTone.Neutral) : null;
            case "talent": return !big && e.Place is > 0 and <= 3 ? new("itemUse", e.P, -1, 100 + e.V, PopTone.Neutral) : null;   // Item 100+ = a talent
            case "snowHit":
            {
                // trick shots only (a plain snowball pop has its pop callout); at 36 players only over the shoulder / off the wall on the front three
                if (SnowHitKey(e.V) is not { } key || e.Q < 0 || e.Q == e.P) return null;
                if (big && (key == "snowLong" || EffectivePlace(e) > 3)) return null;
                return new(key, e.Q, e.P, 0, key == "snowLong" ? PopTone.Good : PopTone.Gold);
            }
        }
        return null;
    }

    /// <summary>0..1 weight of an event for the crowd and the replay review (an elimination of a leader is the top).</summary>
    public static float Significance(in PopEv e) => e.Kind switch
    {
        "elim" => e.Alive is > 0 and <= 3 ? 1f : 0.85f,
        "steal" => 0.7f,
        "itemHit" => e.V == Cause.Snowball ? 0.45f : 0.6f,
        "snowHit" => SnowHitValue(e.V) switch { >= 20f => 0.8f, >= 17f => 0.7f, >= 14f => 0.6f, _ => 0.45f },
        "pop" => e.BalloonsLeft == 1 ? 0.6f : BigCause(e.V) ? 0.65f : 0.4f,
        "burst" => 0.6f,
        "fall" => 0.35f,
        _ => 0.2f,
    };
}
