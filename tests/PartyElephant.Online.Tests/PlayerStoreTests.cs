using PartyElephant.Online.Store;

namespace PartyElephant.Online.Tests;

public class PlayerStoreTests : IDisposable
{
    private readonly string _dir = TestPaths.NewDataDir();
    private PlayerStore NewStore() => new(Path.Combine(_dir, "players.db"));

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, true); } catch { }
    }

    [Fact]
    public void Players_and_prefs_round_trip_and_survive_reopening()
    {
        var s = NewStore();
        s.UpsertPlayer("902216", "Ben Hsing", "ben@example.test", "MIS");
        Assert.Equal(PlayerPrefs.Empty, s.GetPrefs("902216"));
        s.UpdatePrefs("902216", new PlayerPrefs(Avatar: "elf_03", Paint: 5, Lang: "en"));
        s.UpdatePrefs("902216", new PlayerPrefs(Car: "snowplow", Gfx: "high", VoiceMute: true, Paint: 99 /* out of range: ignored */));
        s.UpsertPlayer("902216", "Ben H.");   // a later sign-in keeps mail and department

        var again = NewStore().GetPlayer("902216")!;
        Assert.Equal("Ben H.", again.Name);
        Assert.Equal("ben@example.test", again.Mail);
        Assert.Equal("MIS", again.Department);
        Assert.Equal(new PlayerPrefs("elf_03", "snowplow", 5, null, "en", "high", true), again.Prefs);
        Assert.Null(s.UpdatePrefs("nobody", new PlayerPrefs(Avatar: "x")));
    }

    [Fact]
    public void Rounds_are_recorded_once_and_summarised()
    {
        var s = NewStore();
        var t0 = new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero);
        Assert.Equal(2, s.RecordRound("online", "g1", 0, 1, "sizzle", 8, t0, [new("A1", 1, 10), new("B2", 2, 7)]));
        Assert.Equal(0, s.RecordRound("online", "g1", 0, 1, "sizzle", 8, t0, [new("A1", 1, 10)]));   // the same round again
        Assert.Equal(1, s.RecordRound("online", "g1", 1, 1, "rally", 8, t0.AddMinutes(5), [new("A1", 3, 5)]));
        Assert.Equal(1, s.RecordRound("party", "g1", 0, 0, "sizzle", 20, t0.AddDays(2), [new("A1", 2, 15)])); // another source

        var rounds = s.Rounds("A1");
        Assert.Equal(3, rounds.Count);
        Assert.Equal("party", rounds[0].Source);   // newest first
        var sum = s.Summary("A1");
        Assert.Equal(3, sum.Rounds);
        Assert.Equal(1, sum.Wins);
        Assert.Equal(3, sum.Podiums);
        Assert.Equal(30, sum.Points);
        Assert.Equal(2, sum.Minigames.Single(m => m.Minigame == "sizzle").Played);
        Assert.Equal(1, sum.Minigames.Single(m => m.Minigame == "sizzle").BestPlace);

        Assert.True(s.RecordRotation("g1", 1, t0, t0.AddMinutes(10), ["sizzle", "rally"], 8, [new("A1", 1, 15, 2), new("B2", 4, 7, 1)]));
        Assert.False(s.RecordRotation("g1", 1, t0, t0.AddMinutes(10), ["sizzle", "rally"], 8, [new("A1", 1, 15, 2)]));
        sum = s.Summary("A1");
        Assert.Equal(1, sum.Rotations);
        Assert.Equal(1, sum.RotationWins);
        Assert.Equal(4, s.Summary("B2").BestRotationPlace);
        // results may name someone who never signed in: a placeholder row
        Assert.NotNull(s.GetPlayer("B2"));
        Assert.Equal((2, 4, 1), s.Counts());
    }

    [Fact]
    public void Bans_search_and_csv_export()
    {
        var s = NewStore();
        s.UpsertPlayer("100001", "王小明", department: "R&D");
        s.UpsertPlayer("100002", "=HYPERLINK(\"x\")", department: "Sales, North");
        Assert.False(s.IsBanned("100001"));
        s.SetBanned("100001", true);
        Assert.True(s.IsBanned("100001"));
        s.SetBanned("555", true);                     // before the first sign-in
        Assert.True(s.IsBanned("555"));
        s.SetBanned("100001", false);
        Assert.False(s.IsBanned("100001"));

        Assert.Single(s.SearchPlayers("小明"));
        Assert.Single(s.SearchPlayers("sales"));
        Assert.Empty(s.SearchPlayers("%"));           // LIKE wildcards are literal
        Assert.Equal(3, s.SearchPlayers(null).Count);

        s.RecordRound("online", "g", 0, 1, "pop", 4, DateTimeOffset.UtcNow, [new("100002", 1, 9)]);
        var w = new StringWriter();
        s.ExportCsv(w);
        var lines = w.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.StartsWith("date,source,rotation,game,employeeId,name,place,of,points", lines[0]);
        Assert.Contains(",online,1,pop,100002,\"'=HYPERLINK(\"\"x\"\")\",1,4,9", lines[1]);   // formula defused and quoted
    }

    [Theory]
    [InlineData("tmc:902216", "902216")]
    [InlineData("tmc:", null)]
    [InlineData("abc123", null)]
    [InlineData(null, null)]
    public void Employee_id_of_key(string? key, string? id) => Assert.Equal(id, PlayerStore.EmployeeIdOfKey(key));
}
