using PartyElephant.Core;
using PartyElephant.Core.Broadcast;

namespace PartyElephant.Tests;

public class CorePartySetupTests
{
    [Fact]
    public void City_is_never_defaulted_and_name_jokes_default_on()
    {
        var s = GameSettings.Default();
        Assert.Null(s.PartyCity);
        Assert.Null(s.PartyGroup);
        Assert.Null(s.PartyGroupSpelling);
        Assert.True(s.NameJokes);
        Assert.False(s.PartySetupDone);
        var p = PartySetup.From(s);
        Assert.Empty(p.AllowedTerms());
    }

    [Fact]
    public void Texts_are_cleaned_on_normalizing_and_survive_json()
    {
        var s = (GameSettings.Default() with { PartyCity = "  新竹 \n", PartyGroup = "Acme {Corp}  <b>", PartyGroupSpelling = "   ", NameJokes = false, PartySetupDone = true }).Normalized();
        Assert.Equal("新竹", s.PartyCity);
        Assert.Equal("Acme Corp b", s.PartyGroup);
        Assert.Null(s.PartyGroupSpelling);
        var back = CoreJson.Deserialize<GameSettings>(CoreJson.Serialize(s))!;
        Assert.Equal("新竹", back.PartyCity);
        Assert.False(back.NameJokes);
        Assert.True(back.PartySetupDone);
        Assert.Equal(GameSettings.MaxPartyText, GameSettings.CleanText(new string('字', 100))!.Length);
    }

    [Fact]
    public void City_and_group_become_allowed_terms_so_a_Latin_group_name_passes_the_validator()
    {
        var setup = PartySetup.From(GameSettings.Default() with { PartyCity = "新竹", PartyGroup = "Acme" });
        var v = new LineValidator("zh-TW");
        v.SetRoster(["小艾"], setup.AllowedTerms());
        Assert.True(v.Check("歡迎來到Acme的聖誕派對，新竹的朋友們！", playByPlay: false).Ok);
        var plain = new LineValidator("zh-TW");
        plain.SetRoster(["小艾"]);
        Assert.False(plain.Check("歡迎來到Acme的聖誕派對", playByPlay: false).Ok);
    }

    [Fact]
    public void Spelling_hint_is_spoken_but_the_caption_keeps_the_name()
    {
        var setup = PartySetup.From(GameSettings.Default() with { PartyGroup = "ACME", PartyGroupSpelling = "艾克米" });
        Assert.Equal("歡迎來到艾克米的派對", setup.ForSpeech("歡迎來到ACME的派對"));
        var none = PartySetup.From(GameSettings.Default() with { PartyGroup = "ACME" });
        Assert.Equal("歡迎來到ACME的派對", none.ForSpeech("歡迎來到ACME的派對"));
        Assert.Equal("hello", PartySetup.None.ForSpeech("hello"));
    }
}
