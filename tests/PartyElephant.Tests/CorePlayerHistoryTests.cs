using PartyElephant.Core;
using PartyElephant.Core.Broadcast;
using PartyElephant.Server.Persistence;

namespace PartyElephant.Tests;

public class CorePlayerHistoryTests
{
    private static HistoryPlayer P(string name, int rank, int points, string avatar = "cat", bool bot = false, bool kicked = false) =>
        new(rank, name, avatar, rank, points, 0, false, kicked, bot, DateTimeOffset.UnixEpoch, []);

    private static HistoryRecord Game(string id, DateTimeOffset at, params HistoryPlayer[] ranking) =>
        new(id, at, at, GameSettings.Default(), [], ranking, [], [], [], [], false);

    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 20, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Counts_games_wins_podiums_best_result_and_last_seen_by_exact_name()
    {
        var b = new PlayerHistoryBook();
        Assert.True(b.Apply(Game("g1", T0, P("Ann", 1, 20), P("Bob", 2, 15), P("Cy", 3, 9), P("Di", 4, 3))));
        Assert.True(b.Apply(Game("g2", T0.AddDays(7), P("Bob", 1, 22, "dog"), P("Ann", 4, 4))));
        var ann = b.Lookup("Ann")!;
        Assert.Equal((2, 1, 1), (ann.GamesPlayed, ann.Wins, ann.Podiums));
        Assert.Equal((1, 4), (ann.BestRank, ann.BestRankField));
        Assert.Equal(20, ann.BestPoints);
        Assert.Equal(T0.AddDays(7), ann.LastSeen);
        var bob = b.Lookup("Bob")!;
        Assert.Equal((2, 1, 2), (bob.GamesPlayed, bob.Wins, bob.Podiums));
        Assert.Null(b.Lookup("ann"));          // names match exactly
        Assert.Null(b.Lookup("Nobody"));
    }

    [Fact]
    public void Favourite_avatar_is_the_most_used_one()
    {
        var b = new PlayerHistoryBook();
        b.Apply(Game("g1", T0, P("Ann", 1, 5, "cat"), P("Bob", 2, 4)));
        b.Apply(Game("g2", T0.AddDays(1), P("Ann", 1, 5, "dog"), P("Bob", 2, 4)));
        b.Apply(Game("g3", T0.AddDays(2), P("Ann", 1, 5, "dog"), P("Bob", 2, 4)));
        Assert.Equal("dog", b.Lookup("Ann")!.FavouriteAvatar);
        Assert.Equal("cat", b.Lookup("Bob")!.FavouriteAvatar);
    }

    [Fact]
    public void A_game_counts_once_and_bots_kicked_and_solo_games_do_not_win()
    {
        var b = new PlayerHistoryBook();
        var g = Game("g1", T0, P("Ann", 1, 9), P("Robo", 2, 5, bot: true), P("Rude", 3, 1, kicked: true));
        Assert.True(b.Apply(g));
        Assert.False(b.Apply(g));                    // the same finished game again (history rewritten after a late crop)
        Assert.Equal(1, b.Lookup("Ann")!.GamesPlayed);
        Assert.Null(b.Lookup("Robo"));
        Assert.Null(b.Lookup("Rude"));
        Assert.Equal(1, b.Lookup("Ann")!.Wins);      // a bot made it a contest
        b.Apply(Game("g2", T0.AddDays(1), P("Ann", 1, 9)));
        Assert.Equal(1, b.Lookup("Ann")!.Wins);      // alone: played, not won
        Assert.Equal(2, b.Lookup("Ann")!.GamesPlayed);
    }

    [Fact]
    public void Second_of_two_is_not_a_podium_and_clear_forgets_everything()
    {
        var b = new PlayerHistoryBook();
        b.Apply(Game("g1", T0, P("Ann", 1, 9), P("Bob", 2, 5)));
        Assert.Equal(0, b.Lookup("Bob")!.Podiums);
        Assert.Equal(1, b.Lookup("Ann")!.Podiums);
        b.Clear();
        Assert.Equal(0, b.Count);
        Assert.False(b.HasApplied("g1"));
        Assert.True(b.Apply(Game("g1", T0, P("Ann", 1, 9), P("Bob", 2, 5))));
    }

    [Fact]
    public void Json_round_trip_and_a_broken_file_gives_an_empty_book()
    {
        var b = new PlayerHistoryBook();
        b.Apply(Game("g1", T0, P("小艾", 1, 9, "fox"), P("Bob", 2, 5)));
        var back = PlayerHistoryBook.FromJson(b.ToJson());
        Assert.Equal(b.Lookup("小艾"), back.Lookup("小艾")! with { Avatars = b.Lookup("小艾")!.Avatars });
        Assert.Equal("fox", back.Lookup("小艾")!.FavouriteAvatar);
        Assert.True(back.HasApplied("g1"));
        Assert.Equal(0, PlayerHistoryBook.FromJson("{ not json").Count);
        Assert.Equal(0, PlayerHistoryBook.FromJson(null).Count);
    }

    [Fact]
    public void Store_writes_a_local_file_atomically_reloads_it_and_clears_it()
    {
        var dir = Path.Combine(Path.GetTempPath(), "pe_history_tests", Guid.NewGuid().ToString("N"));
        try
        {
            var data = new DataStore(dir);
            var store = new PlayerHistoryStore(data);
            Assert.Equal(Path.Combine(dir, "playerhistory.json"), store.Path);
            Assert.True(store.Apply(Game("g1", T0, P("Ann", 1, 9), P("Bob", 2, 5))));
            Assert.False(store.Apply(Game("g1", T0, P("Ann", 1, 9), P("Bob", 2, 5))));
            Assert.False(File.Exists(store.Path + ".tmp"));
            var again = new PlayerHistoryStore(data);                        // a new run of the game reads it back
            Assert.Equal(["Ann"], again.Lookup(["Ann", "Zed"]).Select(r => r.Name));
            again.Clear();
            Assert.False(File.Exists(store.Path));
            Assert.Equal(0, new PlayerHistoryStore(data).Count);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }
}
