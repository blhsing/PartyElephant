using PartyElephant.Core;
using Xunit;

namespace PartyElephant.Tests;

/// <summary>Minimap driver tags (MapTags): a Chinese character or two letters, unique in the field.</summary>
public class MapTagsTests
{
    [Fact]
    public void Chinese_names_get_a_character_and_latin_names_two_letters()
    {
        var t = MapTags.Build(["小明", "Ada Lovelace", "Ben", "王大同"]);
        Assert.Equal(["明", "AL", "BE", "同"], t);
    }

    [Fact]
    public void Clashes_fall_back_to_other_characters_and_letters()
    {
        var t = MapTags.Build(["王小明", "王大同", "Benny", "Bella", "Be"]);
        Assert.Equal(t.Length, t.Distinct().Count());
        Assert.Equal("BE", t[4]);              // the name with the fewest options chooses first
        Assert.All(t.Take(2), s => Assert.Single(s));
        Assert.All(t.Skip(2), s => Assert.Equal(2, s.Length));
    }

    [Fact]
    public void Names_without_letters_get_their_seat_number_and_every_tag_is_unique()
    {
        var names = Enumerable.Range(0, 24).Select(i => i % 3 == 0 ? "Bot " + i : i % 3 == 1 ? "🎄🎄" : "AA").ToArray();
        var t = MapTags.Build(names, Enumerable.Range(1, 24).ToArray());
        Assert.Equal(24, t.Distinct().Count());
        Assert.Equal("2", t[1]);
        Assert.All(t, s => Assert.InRange(s.Length, 1, 2));
    }

    [Fact]
    public void Chinese_names_prefer_their_last_character_then_earlier_ones()
    {
        Assert.Equal(["明", "華", "小"], MapTags.Build(["小明", "小華", "明小"]));
        Assert.Equal(["明", "陳"], MapTags.Build(["小明", "陳明"]));     // the second 明 falls back to its earlier character
    }
}
