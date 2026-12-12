using System.Text.RegularExpressions;
using PartyElephant.Core.Broadcast;

namespace PartyElephant.Tests;

public class CoreEvergreenTests
{
    private static readonly DateTimeOffset Dec = new(2026, 12, 12, 19, 0, 0, TimeSpan.FromHours(8));
    private static readonly DateTimeOffset Jul = new(2026, 7, 12, 19, 0, 0, TimeSpan.FromHours(8));

    private static string DataFile()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "game", "data", "evergreen.json"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, "game", "data", "evergreen.json");
    }

    private static EvergreenBank Bank() => EvergreenBank.Load(DataFile());

    [Fact]
    public void Ships_forty_facts_per_language_with_unique_ids_and_texts()
    {
        var b = Bank();
        Assert.Equal(40, b.Count("zh-TW"));
        Assert.Equal(40, b.Count("en"));
        foreach (var lang in new[] { "zh-TW", "en" })
        {
            var all = b.All(lang).ToList();
            Assert.Equal(all.Count, all.Select(f => f.Id).Distinct().Count());
            Assert.Equal(all.Count, all.Select(f => f.Text).Distinct().Count());
            Assert.All(all, f => Assert.Contains(f.Tag, new[] { "christmas", "winter", "any" }));
        }
    }

    [Fact]
    public void Chinese_facts_are_short_with_no_latin_letters_or_digits()
    {
        foreach (var f in Bank().All("zh-TW"))
        {
            Assert.DoesNotMatch(@"[A-Za-z0-9]", f.Text);
            Assert.InRange(f.Text.Length, 8, 40);
            Assert.EndsWith("。", f.Text);
        }
    }

    [Fact]
    public void English_facts_are_short_with_no_chinese()
    {
        foreach (var f in Bank().All("en"))
        {
            Assert.DoesNotMatch(@"[\u3000-\u9fff]", f.Text);
            Assert.InRange(f.Text.Split(' ').Length, 5, 25);
        }
    }

    [Fact]
    public void Every_fact_passes_the_tone_filter_and_recites_no_date()
    {
        var b = Bank();
        foreach (var lang in new[] { "zh-TW", "en" })
            foreach (var f in b.All(lang))
            {
                Assert.False(ToneFilter.IsHeavy(f.Text, lang), f.Text);
                Assert.False(ToneFilter.IsHearsay(f.Text, lang), f.Text);
                Assert.DoesNotMatch(@"January|February|March|April|May |June|July|August|September|October|November|December|Monday|Tuesday|Friday|Sunday|[一二三四五六七八九十]+月[一二三四五六七八九十]+[日號]|星期|週[一二三四五六日]", f.Text);
            }
    }

    [Fact]
    public void Tags_follow_the_season()
    {
        var b = Bank();
        Assert.Equal(40, b.Eligible("zh-TW", Dec).Count);
        var summer = b.Eligible("en", Jul);
        Assert.True(summer.Count is > 15 and < 40);
        Assert.All(summer, f => Assert.DoesNotContain("Christmas", f.Text));
        Assert.True(EvergreenBank.TagFits("christmas", new DateTimeOffset(2026, 11, 15, 0, 0, 0, TimeSpan.Zero)));
        Assert.False(EvergreenBank.TagFits("christmas", new DateTimeOffset(2026, 11, 14, 0, 0, 0, TimeSpan.Zero)));
        Assert.False(EvergreenBank.TagFits("christmas", new DateTimeOffset(2027, 1, 6, 0, 0, 0, TimeSpan.Zero)));
        Assert.True(EvergreenBank.TagFits("winter", new DateTimeOffset(2027, 2, 20, 0, 0, 0, TimeSpan.Zero)));
        Assert.False(EvergreenBank.TagFits("winter", new DateTimeOffset(2027, 3, 1, 0, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void Evergreen_sheet_holds_no_live_facts_only_the_season()
    {
        var sheet = ResearchSheet.EvergreenOnly("zh-TW", "新竹", Dec);
        Assert.False(sheet.IsLive);
        Assert.Empty(sheet.Facts);
        Assert.Equal("冬天", ResearchSheet.SeasonName(Dec, "zh-TW"));
        Assert.Equal("summer", ResearchSheet.SeasonName(Jul, "en"));
        Assert.Equal(13, FactsSheet.DaysToChristmas(Dec));
    }

    [Fact]
    public void Picker_never_repeats_until_the_pool_is_used_up()
    {
        var b = Bank();
        var sheet = ResearchSheet.EvergreenOnly("en", null, Dec);
        var p = new ResearchPicker();
        var rng = new Random(3);
        var seen = new List<string>();
        for (int i = 0; i < 40; i++) seen.AddRange(p.Next(sheet, b, Dec, 1, rng).Select(f => f.Text));
        Assert.Equal(40, seen.Distinct().Count());
        Assert.NotEmpty(p.Next(sheet, b, Dec, 1, rng));       // the pool starts over instead of running dry
    }

    [Fact]
    public void Picker_puts_live_news_first_and_one_evergreen_beside_it()
    {
        var live = new[]
        {
            new ResearchFact("新竹聖誕市集到年底天天開放", "https://a.example.com/1", "local", Dec),
            new ResearchFact("這幾天天氣暖和適合散步", "https://b.example.com/2", "weather", Dec),
            new ResearchFact("冬季燈飾在公園點亮到十點", "https://c.example.com/3", "christmas", Dec),
        };
        var sheet = new ResearchSheet("zh-TW", "新竹", SheetOrigin.Live, live, Dec, Dec.AddHours(8));
        var p = new ResearchPicker();
        var first = p.Next(sheet, Bank(), Dec, 2, new Random(1), ResearchTopics.Christmas, ResearchTopics.Local);
        Assert.Equal(["冬季燈飾在公園點亮到十點", "新竹聖誕市集到年底天天開放"], first.Select(f => f.Text));
        var second = p.Next(sheet, Bank(), Dec, 3, new Random(1));
        Assert.Equal(1, second.Count(f => f.IsLive));
        Assert.Equal(1, second.Count(f => !f.IsLive));
    }

    [Fact]
    public void Empty_bank_and_empty_sheet_give_nothing()
    {
        Assert.Empty(new ResearchPicker().Next(ResearchSheet.EvergreenOnly("en", null, Dec), EvergreenBank.Empty, Dec, 2, new Random(1)));
    }
}
