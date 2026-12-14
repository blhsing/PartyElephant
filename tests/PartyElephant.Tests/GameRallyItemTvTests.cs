using System.Numerics;
using System.Text.Json;
using PartyElephant.Core.Minigames;
using PartyElephant.Game.Highlights;
using PartyElephant.Game.Rally;

namespace PartyElephant.Tests;

/// <summary>The Godot-free logic of the Jingle Rally item broadcast (game/src/Minigames/Rally/Logic/RallyItemMap.cs): highlights, ticker lines, i18n keys.</summary>
public class GameRallyItemTvTests
{
    private static RallyItemEv Ev(string kind, int item, int p = 1, int q = 2, int place = 4, int players = 8) => new(kind, p, q, item, new Vector3(1, 2, 3), place, players);

    [Fact]
    public void Highlight_MapsTheItemEvents()
    {
        var use = RallyItemMap.Map(Ev("itemUse", RallyItems.Robin), 5)!.Value;
        Assert.Equal(HlKind.ItemUse, use.Ev.Kind);
        Assert.Equal(1, use.Ev.Actor);
        Assert.Equal(2, use.Ev.Other);
        Assert.True(use.Live); Assert.False(use.Replay);

        var hit = RallyItemMap.Map(Ev("itemHit", RallyItems.CurlingStone), 5)!.Value;
        Assert.Equal(HlKind.ItemHit, hit.Ev.Kind);
        Assert.Equal(1, hit.Ev.Actor);          // the victim is filmed
        Assert.Equal(2, hit.Ev.Other);
        Assert.True(hit.Replay);

        var dive = RallyItemMap.Map(Ev("owlDive", RallyItems.SnowOwl, place: 1), 5)!.Value;
        Assert.Equal(HlKind.BigHit, dive.Ev.Kind);
        Assert.True(HlTable.Priority(dive.Ev) >= 85);      // the leader taken out by the owl is one of the biggest moments

        Assert.Equal(HlKind.Steal, RallyItemMap.Map(Ev("swap", RallyItems.GiftSwap), 5)!.Value.Ev.Kind);
        Assert.Equal(HlKind.ItemHit, RallyItemMap.Map(Ev("block", RallyItems.Snowball), 5)!.Value.Ev.Kind);
        Assert.Equal(HlKind.ItemPickup, RallyItemMap.Map(Ev("item", RallyItems.Snowball), 5)!.Value.Ev.Kind);
    }

    [Fact]
    public void Highlight_SkipsCoveredAndQuietEvents()
    {
        Assert.Null(RallyItemMap.Map(Ev("itemHit", RallyItems.GiftSwap), 1));        // the swap covers it
        Assert.Null(RallyItemMap.Map(Ev("itemUse", RallyItems.GiftSwap), 1));
        Assert.Null(RallyItemMap.Map(Ev("itemUse", RallyItems.CocoaTurbo), 1));
        Assert.Null(RallyItemMap.Map(Ev("itemUse", RallyItems.BaubleShield), 1));
        Assert.Null(RallyItemMap.Map(Ev("itemUse", RallyItems.EggnogSlick), 1));     // a trap only matters when it catches someone
        Assert.Null(RallyItemMap.Map(Ev("frost", RallyItems.Blizzard), 1));          // the Blizzard's use covers the field
        Assert.Null(RallyItemMap.Map(Ev("splat", RallyItems.PuddingSplat), 1));
        Assert.Null(RallyItemMap.Map(Ev("catch", RallyItems.CandyCane), 1));
    }

    [Fact]
    public void Highlight_EveryLaunchingItemIsFilmed()
    {
        foreach (int it in new[] { RallyItems.Snowball, RallyItems.CurlingStone, RallyItems.SnowballTrio, RallyItems.Robin, RallyItems.SnowOwl, RallyItems.CandyCane,
                     RallyItems.PuddingSplat, RallyItems.Blizzard, RallyItems.ShootingStar, RallyItems.GoldenBell, RallyItems.Mistletoe })
            Assert.Equal(HlKind.ItemUse, RallyItemMap.Map(Ev("itemUse", it, q: -1), 1)!.Value.Ev.Kind);
        // a hard hit outranks a soft one
        Assert.True(HlTable.Priority(RallyItemMap.Map(Ev("itemHit", RallyItems.JackInBox), 1)!.Value.Ev) > HlTable.Priority(RallyItemMap.Map(Ev("itemHit", RallyItems.EggnogSlick), 1)!.Value.Ev));
    }

    [Fact]
    public void Callout_BigItemsAlwaysTheRestAtTheFront()
    {
        Assert.Equal("owl", RallyItemMap.Callout(Ev("itemUse", RallyItems.SnowOwl, place: 20, players: 30))!.Value.Key);
        Assert.Equal("blizzard", RallyItemMap.Callout(Ev("itemUse", RallyItems.Blizzard, place: 20, players: 30))!.Value.Key);
        Assert.Null(RallyItemMap.Callout(Ev("itemUse", RallyItems.Snowball, place: 9, players: 20)));
        Assert.Equal("usesAt", RallyItemMap.Callout(Ev("itemUse", RallyItems.Snowball, place: 2, players: 12))!.Value.Key);
        var hit = RallyItemMap.Callout(Ev("itemHit", RallyItems.Robin, p: 5, q: 7, place: 2, players: 12))!.Value;
        Assert.Equal("hit", hit.Key);
        Assert.Equal(7, hit.A);         // "{a} hits {b}": the owner first
        Assert.Equal(5, hit.B);
        Assert.Equal("caught", RallyItemMap.Callout(Ev("itemHit", RallyItems.EggnogSlick, p: 5, q: -1, place: 2))!.Value.Key);
        Assert.Equal("owlDive", RallyItemMap.Callout(Ev("owlDive", RallyItems.SnowOwl, place: 1, players: 30))!.Value.Key);
        Assert.Null(RallyItemMap.Callout(Ev("itemHit", RallyItems.SnowOwl)));       // the dive has its own line
        Assert.Equal("swap", RallyItemMap.Callout(Ev("swap", RallyItems.GiftSwap, place: 15, players: 30))!.Value.Key);
    }

    [Fact]
    public void I18n_HasEveryItemAndLineInBothLanguages()
    {
        string dir = Path.Combine(FindRoot(), "game", "i18n");
        foreach (var lang in new[] { "en.json", "zh-TW.json" })
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, lang)));
            var rally = doc.RootElement.GetProperty("mgScenes").GetProperty("rally");
            foreach (var name in RallyItems.Names) Assert.True(rally.GetProperty("item").TryGetProperty(name, out _), $"{lang}: mgScenes.rally.item.{name}");
            var keys = new HashSet<string>();
            foreach (var kind in new[] { "itemUse", "itemHit", "owlDive", "swap", "block", "slingshot" })
                for (int it = 0; it < RallyItems.Count; it++)
                    foreach (var (place, players) in new[] { (1, 4), (2, 30), (20, 30) })
                        if (RallyItemMap.Callout(Ev(kind, it, place: place, players: players)) is { } c) keys.Add(c.Key);
            foreach (var k in keys) Assert.True(rally.GetProperty("items").TryGetProperty(k, out _), $"{lang}: mgScenes.rally.items.{k}");
        }
    }

    private static string FindRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "game", "i18n"))) d = d.Parent;
        return d?.FullName ?? throw new DirectoryNotFoundException("repo root");
    }
}
