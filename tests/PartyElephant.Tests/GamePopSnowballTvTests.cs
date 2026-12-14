using System.Numerics;
using System.Text.Json;
using PartyElephant.Game.Highlights;
using PartyElephant.Game.Pop;

namespace PartyElephant.Tests;

/// <summary>The TV mapping of the thrown snowball (PopHighlightMap: snowHit bits, highlight value, callouts, the staple's throws kept off the item camera).</summary>
public class GamePopSnowballTvTests
{
    private static PopEv Ev(string kind, int v = 0, int p = 1, int q = 2, int left = 2, int place = 5, int alive = 10) => new(kind, v, p, q, new Vector3(1, 2, 3), left, place, alive);

    private const int Back = PopHighlightMap.SnowBits.Back, Bank = PopHighlightMap.SnowBits.Bank, Long = PopHighlightMap.SnowBits.Long;

    [Fact]
    public void SnowHitBits_AddsTheLongBitFromTheThrowDistance()
    {
        Assert.Equal(0, PopHighlightMap.SnowHitBits(0, 10f));
        Assert.Equal(Long, PopHighlightMap.SnowHitBits(0, PopHighlightMap.LongShotMetres));
        Assert.Equal(Back | Bank, PopHighlightMap.SnowHitBits(Back | Bank, 3f));
        Assert.Equal(Back | Long, PopHighlightMap.SnowHitBits(Back, 30f));
        Assert.Equal(Bank, PopHighlightMap.SnowHitBits(Bank | Long, 5f));     // a stray long bit from the sim is not trusted
    }

    [Fact]
    public void SnowballItemHit_IsCoveredBySnowHit()
    {
        Assert.Null(PopHighlightMap.Map(Ev("itemHit", PopHighlightMap.Cause.Snowball), 1));
        var h = PopHighlightMap.Map(Ev("snowHit", 0, p: 7, q: 8), 1)!.Value;
        Assert.Equal(HlKind.ItemHit, h.Kind);
        Assert.Equal(7, h.Actor); Assert.Equal(8, h.Other);
        Assert.NotNull(PopHighlightMap.Map(Ev("itemHit", PopHighlightMap.Cause.Robin), 1));   // other items keep their itemHit
    }

    [Fact]
    public void TrickShots_OutrankPlainHits()
    {
        int plain = PopHighlightMap.Priority(Ev("snowHit", 0))!.Value;
        int longShot = PopHighlightMap.Priority(Ev("snowHit", Long))!.Value;
        int back = PopHighlightMap.Priority(Ev("snowHit", Back))!.Value;
        int bank = PopHighlightMap.Priority(Ev("snowHit", Bank))!.Value;
        int both = PopHighlightMap.Priority(Ev("snowHit", Back | Bank))!.Value;
        Assert.True(longShot > plain);
        Assert.True(back > longShot && bank > longShot);
        Assert.True(both > back);
        // a trick shot beats a plain balloon pop and the old flat itemHit (value 14); a plain snowball hit does not outrank a robin's
        Assert.True(back > PopHighlightMap.Priority(Ev("itemHit", PopHighlightMap.Cause.Robin))!.Value);
        Assert.True(plain < PopHighlightMap.Priority(Ev("itemHit", PopHighlightMap.Cause.Robin))!.Value);
        Assert.True(plain > PopHighlightMap.Priority(Ev("pop", PopHighlightMap.Cause.Snowball))!.Value);
        Assert.True(PopHighlightMap.Significance(Ev("snowHit", Back | Bank)) > PopHighlightMap.Significance(Ev("snowHit", Back)));
        Assert.True(PopHighlightMap.Significance(Ev("snowHit", Back)) > PopHighlightMap.Significance(Ev("snowHit", 0)));
    }

    [Fact]
    public void Callouts_NameTheThrowerThenTheVictim()
    {
        var c = PopHighlightMap.Callout(Ev("snowHit", Back, p: 7, q: 8), 8)!.Value;
        Assert.Equal("snowBack", c.Key);
        Assert.Equal(8, c.A); Assert.Equal(7, c.B);
        Assert.Equal(PopTone.Gold, c.Tone);
        Assert.Equal("snowBank", PopHighlightMap.Callout(Ev("snowHit", Bank), 8)!.Value.Key);
        Assert.Equal("snowTrick", PopHighlightMap.Callout(Ev("snowHit", Back | Bank | Long), 8)!.Value.Key);
        Assert.Equal("snowLong", PopHighlightMap.Callout(Ev("snowHit", Long), 8)!.Value.Key);
        Assert.Null(PopHighlightMap.Callout(Ev("snowHit", 0), 8));                   // a plain hit: the pop callout covers it
        Assert.Null(PopHighlightMap.Callout(Ev("snowHit", Back, p: 3, q: 3), 8));     // no thrower to name
        Assert.Null(PopHighlightMap.Callout(Ev("snowHit", Back, q: -1), 8));
    }

    [Fact]
    public void Callouts_AreThinnedAtThirtySixPlayers()
    {
        Assert.Null(PopHighlightMap.Callout(Ev("snowHit", Back, place: 12, alive: 30), 36));
        Assert.Null(PopHighlightMap.Callout(Ev("snowHit", Long, place: 1, alive: 30), 36));   // long shots only in small games
        Assert.Equal("snowBank", PopHighlightMap.Callout(Ev("snowHit", Bank, place: 2, alive: 30), 36)!.Value.Key);
        Assert.Equal("snowBack", PopHighlightMap.Callout(Ev("snowHit", Back, place: 20, alive: 3), 36)!.Value.Key);   // the final three count as the front
    }

    [Fact]
    public void TheStapleSnowball_IsNotALaunchingItem()
    {
        Assert.False(PopHighlightMap.LaunchingItem(PopHighlightMap.Item.Snowball));
        Assert.True(PopHighlightMap.LaunchingItem(PopHighlightMap.Item.TripleSnowball));
        Assert.Null(PopHighlightMap.Map(Ev("itemUse", PopHighlightMap.Item.Snowball), 1));
        Assert.Null(PopHighlightMap.Callout(Ev("itemUse", PopHighlightMap.Item.Snowball, place: 1), 8));
        Assert.NotNull(PopHighlightMap.Callout(Ev("itemUse", PopHighlightMap.Item.TripleSnowball, place: 1), 8));
    }

    [Fact]
    public void I18n_HasTheSnowballNamesAndLines()
    {
        foreach (var (file, triple, single) in new[] { ("en.json", "Triple Snowball", "Snowball"), ("zh-TW.json", "三連雪球", "雪球") })
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoRoot(), "game", "i18n", file)));
            var pop = doc.RootElement.GetProperty("mgScenes").GetProperty("pop");
            Assert.Equal(triple, pop.GetProperty("item").GetProperty("2").GetString());
            Assert.Equal(single, pop.GetProperty("item").GetProperty("16").GetString());
            foreach (var key in new[] { "snowBack", "snowBank", "snowTrick", "snowLong" })
            {
                string line = pop.GetProperty(key).GetString()!;
                Assert.Contains("{a}", line); Assert.Contains("{b}", line);
            }
        }
    }

    private static string RepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "game", "i18n"))) d = d.Parent;
        return d!.FullName;
    }
}
