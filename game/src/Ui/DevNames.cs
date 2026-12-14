using System.Linq;
using PartyElephant.Core;

namespace PartyElephant.Game.Ui;

/// <summary>
/// Test hook <c>--dev-names</c> (screenshots only): every player is shown with one of the widest names (by player
/// id), so each name slot can be checked at its worst case. "WWWWWW" and "MMMWWW" are a little over the server's
/// budget (8.4 units) on purpose, as a stress case for the shrink-to-fit. Only what the TV shows changes; the server
/// keeps the real names. <c>--dev-names=tags</c> uses names that exercise each kind of player tag instead (emoji,
/// Chinese, digits only, punctuation only, accents, Cyrillic).
/// </summary>
public static class DevNames
{
    public static readonly bool On = Args.Has("dev-names");

    private static string[] List => Args.Value("dev-names") == "tags" ? Tags : Wide;

    private static readonly string[] Tags = ["小明🐘", "👨‍🍳", "007", "!?", "Bot 12", "José", "R2D2", "微笑熊", "Zoë", "🇹🇼", "👍🏽", "Иван"];

    private static readonly string[] Wide = ["WWWWWW", "微笑熊", "Samantha", "MMMWWW", "Elizabeth", "Ann 安", "WOMBAT", "Wolfgang", "WWWWWo", "MMMMMa"];

    public static string For(int playerId) => List[((playerId % List.Length) + List.Length) % List.Length];

    public static SessionView Apply(SessionView v) =>
        !On ? v : v with { Players = v.Players.Select(p => p with { Name = For(p.Id) }).ToList() };

    public static HistoryRecord Apply(HistoryRecord h) =>
        !On ? h : h with { Ranking = h.Ranking.Select(p => p with { Name = For(p.Id) }).ToList() };
}
