using PartyElephant.Core.Minigames;
using Xunit.Abstractions;

namespace PartyElephant.Tests;

/// <summary>Jingle Pop arena data: loader, validator, ground queries (docs/POP_ARENA.md).</summary>
public class PopArenaTests
{
    private readonly ITestOutputHelper _out;
    public PopArenaTests(ITestOutputHelper o) => _out = o;

    [Fact]
    public void Snow_globe_is_valid()
    {
        var a = System.Text.Json.JsonSerializer.Deserialize<PopArena>(PopArenas.GlobeJson(), PopArenaLoader.ReadOptions)!;
        var errs = PopArenaValidator.Validate(a);
        foreach (var e in errs) _out.WriteLine(e);
        Assert.Empty(errs);
    }
}
