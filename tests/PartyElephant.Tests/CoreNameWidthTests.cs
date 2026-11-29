using PartyElephant.Core;

namespace PartyElephant.Tests;

public class CoreNameWidthTests
{
    [Theory]
    [InlineData("小明明", true)]        // 3 CJK = 7.5
    [InlineData("小明明明", false)]     // 4 CJK = 10
    [InlineData("Ｂｅｎ", true)]        // full-width counts wide (3 × 2.5)
    [InlineData("Jennifer", true)]
    [InlineData("Benjamin", true)]
    [InlineData("Margaret", true)]
    [InlineData("Samantha", true)]      // exactly 8.0
    [InlineData("Alexander", false)]
    [InlineData("Christopher", false)]
    [InlineData("ROBERT", true)]        // ~6 capitals fit
    [InlineData("JENNIFER", false)]     // 8 capitals do not
    [InlineData("小明Bo", true)]         // mixed names share the budget
    [InlineData("小明Ben", false)]
    [InlineData("🎅🎄🎁", true)]         // emoji count as wide
    [InlineData("🎅🎄🎁🎉", false)]
    [InlineData("iiiiiiiiiiiiiiii", true)] // 16 narrow letters = 8.0
    [InlineData("José Luis", false)]
    [InlineData("Zoë", true)]
    public void Width_budget(string name, bool fits) => Assert.Equal(fits, NameRules.FitsBudget(name));

    [Fact]
    public void Width_table_values()
    {
        Assert.Equal(8.0, NameRules.Budget);
        Assert.Equal(7.5, NameRules.Width("小明明"));
        Assert.Equal(6.85, NameRules.Width("Jennifer"));
        Assert.Equal(NameRules.Width("Jennifer"), NameRules.Width("  Jennifer "));  // trimmed like the stored name
        Assert.Equal(2 * 0.95 + 0.5 + 0.95, NameRules.Width("ab c"), 2);
        Assert.Equal(NameRules.Width("e"), NameRules.Width("é"));                  // accents count as the base letter
    }

    [Fact]
    public void Too_long_names_are_rejected_on_hello_and_rename()
    {
        var s = CoreKit.NewSession();
        var r = s.Hello("k1", "Christopher", "a1");
        Assert.Contains(RejectReason.NameTooLong, r.Rejects);
        Assert.Null(r.Player!.Name);
        Assert.Null(s.SetName(r.Player.Id, "Chris"));
        Assert.Equal(RejectReason.NameTooLong, s.SetName(r.Player.Id, "小明明明"));
        Assert.Equal("Chris", r.Player.Name);
    }

    [Fact]
    public void Every_bot_name_fits_the_budget()
    {
        foreach (var (zh, en) in Session.BotNames)
        {
            Assert.True(NameRules.FitsBudget(zh), $"{zh} = {NameRules.Width(zh)}");
            Assert.True(NameRules.FitsBudget(en), $"{en} = {NameRules.Width(en)}");
        }
        var s = CoreKit.NewSession();
        for (int i = 0; i < 36; i++) s.AddBot();
        Assert.All(s.Players, p => Assert.True(NameRules.FitsBudget(p.Name)));
    }
}
