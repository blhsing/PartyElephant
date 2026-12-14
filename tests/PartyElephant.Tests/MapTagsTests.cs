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
    public void Names_without_usable_characters_get_their_seat_number_and_every_tag_is_unique()
    {
        var names = Enumerable.Range(0, 24).Select(i => i % 3 == 0 ? "Bot " + i : i % 3 == 1 ? "🎄🎄" : "AA").ToArray();
        var t = MapTags.Build(names, Enumerable.Range(1, 24).ToArray());
        Assert.Equal(24, t.Distinct().Count());
        Assert.Equal("🎄", t[1]);              // an emoji is a tag; the other 🎄🎄 names fall back to their seat numbers
        Assert.Equal("5", t[4]);
        Assert.All(t, s => Assert.InRange(s.Length, 1, 2));
    }

    [Fact]
    public void Chinese_names_prefer_their_last_character_then_earlier_ones()
    {
        Assert.Equal(["明", "華", "小"], MapTags.Build(["小明", "小華", "明小"]));
        Assert.Equal(["明", "陳"], MapTags.Build(["小明", "陳明"]));     // the second 明 falls back to its earlier character
    }

    [Fact]
    public void Accented_letters_count_as_plain_letters_and_camel_case_splits_words()
    {
        Assert.Equal("JO", MapTags.Candidates("José").First());
        Assert.Equal(["ZO", "ZE"], MapTags.Candidates("Zoë").Take(2));
        Assert.Equal("EV", MapTags.Candidates("Ève").First());
        Assert.Equal("OY", MapTags.Candidates("Øyvind").First());
        Assert.Equal("ST", MapTags.Candidates("Straße").First());
        Assert.Equal(["STRASSE"], MapTags.Words("Straße"));
        Assert.Equal("TH", MapTags.Candidates("Þór").First());
        Assert.Equal("MM", MapTags.Candidates("MotorMo").First());
        Assert.Equal("TC", MapTags.Candidates("TinCan").First());
        Assert.Equal("MQ", MapTags.Candidates("McQueen").First());
        Assert.Equal(["AB", "AC", "BC"], MapTags.Candidates("ABC"));
        Assert.Equal("DK", MapTags.Candidates("DJ Kat").First());
    }

    private static System.Text.Json.JsonElement Vectors()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "web", "test", "maptags-vectors.json"))) dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        return System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(dir!, "web", "test", "maptags-vectors.json"))).RootElement;
    }

    /// <summary>The golden cases the phone's port (web/play/js/maptags.js) is checked against by web/test/maptags-test.mjs: both pass = same tags.</summary>
    [Fact]
    public void Golden_cases_shared_with_the_phone_port()
    {
        var v = Vectors();
        int n = 0;
        foreach (var c in v.GetProperty("build").EnumerateArray())
        {
            var names = c.GetProperty("names").EnumerateArray().Select(x => x.GetString()!).ToArray();
            int[]? seats = c.TryGetProperty("seats", out var s) ? s.EnumerateArray().Select(x => x.GetInt32()).ToArray() : null;
            var want = c.GetProperty("tags").EnumerateArray().Select(x => x.GetString()!).ToArray();
            Assert.True(want.SequenceEqual(MapTags.Build(names, seats)), c.GetProperty("why").GetString() + ": " + string.Join(",", MapTags.Build(names, seats)));
            n++;
        }
        foreach (var c in v.GetProperty("players").EnumerateArray())
        {
            var players = c.GetProperty("players").EnumerateArray().Select((p, i) => new PlayerView(
                Id: i + 1, Name: p.GetProperty("name").GetString()!, AvatarId: "a", Points: 0, Rank: 0, Connected: true, Ready: false, Left: false, Late: false,
                IsProvider: false, IsBot: false, Hidden: false, Kicked: false, Playing: true, SquaredPoints: 0, JoinSeq: p.GetProperty("joinSeq").GetInt64(),
                Slot: p.GetProperty("slot").GetInt32(), RoundPoints: [], Lang: "en", Vibration: true)).ToList();
            var want = c.GetProperty("bySeat").EnumerateObject().ToDictionary(x => int.Parse(x.Name), x => x.Value.GetString()!);
            var got = MapTags.ForPlayers(players);
            Assert.Equal(want.OrderBy(x => x.Key), got.OrderBy(x => x.Key));
            n++;
        }
        Assert.True(n >= 10);
    }

    /// <summary>The phone's SYMBOL_TABLE is the same string as MapTags.SymbolTable (the symbols both TV fonts draw).</summary>
    [Fact]
    public void Symbol_table_matches_the_phone_port()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "web", "play", "js", "maptags.js"))) dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        var js = File.ReadAllText(Path.Combine(dir!, "web", "play", "js", "maptags.js"));
        var m = System.Text.RegularExpressions.Regex.Match(js, @"export const SYMBOL_TABLE =((?:\s*'[^']*'\s*\+?)+);");
        Assert.True(m.Success);
        var table = string.Concat(System.Text.RegularExpressions.Regex.Matches(m.Groups[1].Value, "'([^']*)'").Select(x => x.Groups[1].Value));
        Assert.Equal(MapTags.SymbolTable, table);
        Assert.True(MapTags.DrawableSymbol('!') && MapTags.DrawableSymbol(0x25EF) && MapTags.DrawableSymbol(0x2190));
        Assert.False(MapTags.DrawableSymbol(0x203D) || MapTags.DrawableSymbol(0x20) || MapTags.DrawableSymbol(0x25F0) || MapTags.DrawableSymbol(0x1D11E));
    }

    [Fact]
    public void Cjk_range_edges()
    {
        Assert.False(MapTags.IsCjk('\u33FF')); Assert.True(MapTags.IsCjk('\u3400')); Assert.True(MapTags.IsCjk('\u9FFF')); Assert.False(MapTags.IsCjk('\uA000'));
        Assert.False(MapTags.IsCjk('\uF8FF')); Assert.True(MapTags.IsCjk('\uF900')); Assert.True(MapTags.IsCjk('\uFAFF')); Assert.False(MapTags.IsCjk('\uFB00'));
    }
}
