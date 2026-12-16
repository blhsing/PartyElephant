using System.Collections;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace PartyElephant.Core.Broadcast;

/// <summary>One player in the facts: the game's own numbers and the history store's record, never anything a model said.</summary>
public sealed record FactsPlayer(string Name, string? AvatarStyle, int Points, int Rank, PlayerRecord? History, IReadOnlyList<string> Story);

/// <summary>Everything the banter writer is told (plan 4.7 and 4.8).</summary>
public sealed record FactsInput(
    string Lang,
    DateTimeOffset Now,
    PartySetup Setup,
    IReadOnlyList<FactsPlayer> Players,
    string Moment,
    string? GameName,
    string? Rules,
    int Round,
    int Rounds,
    IReadOnlyDictionary<string, object?>? MomentFacts,
    IReadOnlyCollection<string> Evidence,
    IReadOnlyList<string> UsedJokes,
    string? Task = null,
    IReadOnlyList<string>? Research = null);

/// <summary>
/// The compact JSON of facts sent to the writer: roster, standings, story so far, history, the party setup, the current game
/// and its rules, the season and the number of days to Christmas (never the date, decision 25), and a few research-sheet notes. Also the plain text of its values and the
/// evidence categories, which the validator uses to decide which claims are backed. Keys are in the game's language.
/// </summary>
public sealed record FactsSheet(string Json, string ValuesText, IReadOnlyList<string> Names, IReadOnlySet<string> Evidence)
{
    private static readonly JsonSerializerOptions Compact = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, WriteIndented = false };

    /// <summary>Days until Christmas when it is within 90 days (0 = today); null outside that stretch, so the hosts do not say "three hundred days".</summary>
    public static int? DaysToChristmas(DateTimeOffset now)
    {
        var today = now.Date;
        int n = (new DateTime(today.Year, 12, 25) - today).Days;
        return n is >= 0 and <= 90 ? n : null;
    }

    /// <summary>"yesterday", "two weeks ago": how long ago a player was last seen, in words, never a date.</summary>
    public static string Ago(DateTimeOffset last, DateTimeOffset now, string lang)
    {
        int days = Math.Max(0, (now.Date - last.Date).Days);
        bool en = lang == "en";
        if (days == 0) return en ? "earlier today" : "今天稍早";
        if (days == 1) return en ? "yesterday" : "昨天";
        if (days < 14) return en ? $"{days} days ago" : $"{days}天前";
        if (days < 60) return en ? $"{days / 7} weeks ago" : $"{days / 7}週前";
        return en ? $"{days / 30} months ago" : $"{days / 30}個月前";
    }

    public static FactsSheet Build(FactsInput f)
    {
        bool en = f.Lang == "en";
        string K(string zh, string e) => en ? e : zh;
        var evidence = new HashSet<string>(f.Evidence, StringComparer.Ordinal);

        var players = new List<object>();
        foreach (var p in f.Players)
        {
            var d = new Dictionary<string, object?> { [K("名字", "name")] = p.Name };
            if (p.AvatarStyle is not null) d[K("頭像風格", "avatar_style")] = p.AvatarStyle;
            if (p.Rank > 0) { d[K("名次", "rank")] = p.Rank; d[K("分數", "points")] = p.Points; }
            if (p.History is { GamesPlayed: > 0 } h)
            {
                var r = new Dictionary<string, object?> { [K("場數", "games_played")] = h.GamesPlayed };
                if (h.Wins > 0) { r[K("勝場", "firsts")] = h.Wins; evidence.Add("win"); evidence.Add("podium"); }
                if (h.Podiums > 0) { r[K("上台次數", "top_three")] = h.Podiums; evidence.Add("podium"); }
                if (h.BestRank > 0) r[K("最佳名次", "best_place")] = h.BestRank;
                r[K("上次出現", "last_seen")] = Ago(h.LastSeen, f.Now, f.Lang);
                if (h.FavouriteAvatar is { } fa) r[K("最愛頭像風格", "usual_avatar_style")] = AvatarStyleOf(fa);
                d[K("紀錄", "record")] = r;
            }
            else if (p.History?.Online is not { RoundsPlayed: > 0 }) d[K("紀錄", "record")] = K("第一次玩", "first time playing");
            // TMC mode: the online service's record of this employee (online practice rounds and earlier parties), counted by round
            if (p.History?.Online is { RoundsPlayed: > 0 } o)
            {
                var r = new Dictionary<string, object?> { [K("玩過局數", "rounds_played")] = o.RoundsPlayed };
                if (o.RoundsOnline > 0) r[K("線上局數", "rounds_online")] = o.RoundsOnline;
                if (o.RoundWins > 0) { r[K("單局第一", "round_wins")] = o.RoundWins; evidence.Add("win"); evidence.Add("podium"); }
                if (o.RoundPodiums > 0) { r[K("單局前三", "round_top_three")] = o.RoundPodiums; evidence.Add("podium"); }
                if (o.FavouriteGame is { } fg) r[K("最常玩", "most_played_game")] = OnlineRecord.GameName(fg, f.Lang);
                if (o.BestGame is { } bg) r[K("最拿手", "best_game")] = OnlineRecord.GameName(bg, f.Lang);
                if (o.LastPlayed is { } lp) r[K("上次線上", "last_played_online")] = Ago(lp, f.Now, f.Lang);
                d[K("線上紀錄", "online_record")] = r;
            }
            if (p.Story.Count > 0) d[K("近況", "story_so_far")] = p.Story;
            players.Add(d);
        }

        var party = new Dictionary<string, object?>();
        if (f.Setup.City is { } city) party[K("地點", "place")] = city;
        if (f.Setup.Group is { } group) party[K("團體", "group")] = group;
        if (FactsSheet.DaysToChristmas(f.Now) is { } days)
        {
            if (days == 0) party[K("今天", "today")] = K("就是聖誕節", "is Christmas");
            else party[K("離聖誕節還有幾天", "days_to_christmas")] = days;
        }
        party[K("季節", "season")] = ResearchSheet.SeasonName(f.Now, f.Lang);
        party[K("名字玩笑", "name_jokes")] = f.Setup.NameJokes ? K("可以（溫和）", "allowed, gently") : K("不可以", "not allowed");

        var root = new Dictionary<string, object?>
        {
            [K("情境", "moment")] = f.Moment,
            [K("派對", "party")] = party,
            [K("玩家", "players")] = players,
        };
        if (f.GameName is not null)
        {
            var g = new Dictionary<string, object?> { [K("名稱", "name")] = f.GameName };
            if (f.Rules is not null) g[K("規則", "rules")] = f.Rules;
            if (f.Round > 0) g[K("第幾局", "round")] = en ? $"{f.Round} of {f.Rounds}" : $"{f.Round}/{f.Rounds}";
            root[K("目前遊戲", "current_game")] = g;
        }
        if (f.MomentFacts is { Count: > 0 }) root[K("這一刻", "this_moment")] = f.MomentFacts;
        // the research sheet (layer C): a few short verified or evergreen facts, never a date; the writer may use at most one
        if (f.Research is { Count: > 0 }) root[K("在地與季節小資料", "local_and_seasonal_notes")] = f.Research;
        root[K("用過的笑話", "jokes_used")] = f.UsedJokes;
        root[K("要求", "task")] = f.Task ?? K("寫兩到四行主播與球評的對話", "write two to four lines of dialogue between the two hosts");

        // the values only: keys such as "wins" must not back a claim
        var values = new System.Text.StringBuilder();
        Collect(root, values, skipKeys: true);
        // the facts about the moment are evidence too: a podium moment backs podium words, and so on
        return new FactsSheet(JsonSerializer.Serialize(root, Compact), values.ToString(), f.Players.Select(p => p.Name).ToList(), evidence);
    }

    private static string AvatarStyleOf(string avatarId) =>
        avatarId.Split('-') is { Length: > 1 } p && p[1] is "cute" or "cool" or "evil" ? p[1] : "cute";

    private static void Collect(object? o, System.Text.StringBuilder sb, bool skipKeys)
    {
        switch (o)
        {
            case null: break;
            case string s: sb.Append(s).Append(' '); break;
            case IDictionary<string, object?> d: foreach (var (_, v) in d) Collect(v, sb, skipKeys); break;
            case IReadOnlyDictionary<string, object?> rd: foreach (var (_, v) in rd) Collect(v, sb, skipKeys); break;
            case IEnumerable e: foreach (var v in e) Collect(v, sb, skipKeys); break;
            default: sb.Append(Convert.ToString(o, System.Globalization.CultureInfo.InvariantCulture)).Append(' '); break;
        }
    }
}
