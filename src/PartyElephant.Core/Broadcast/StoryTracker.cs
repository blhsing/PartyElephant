namespace PartyElephant.Core.Broadcast;

/// <summary>
/// "Story so far" per player and the highlights of the night (plan 4.7 items 2 and 3), kept by the game, not by a model:
/// counts of what happened to each player (from the event feed) and their placements, turned into a few short facts. Also
/// the evidence categories the validator needs (<see cref="ClaimWords"/>): a claim about a fall is only allowed once a fall
/// happened.
/// </summary>
public sealed class StoryTracker
{
    private sealed class Story
    {
        public string Name = "";
        public readonly Dictionary<string, int> RoundCounts = new();      // category -> count in the round being played
        public readonly List<(int Round, string Game, int Place)> Results = [];
    }

    private readonly Dictionary<int, Story> _players = new();
    private readonly List<(float Sig, int Round, string Game, string Kind, string Name, string? Other)> _moments = [];
    private readonly HashSet<string> _evidence = new(StringComparer.Ordinal);
    private int _round;
    private string _game = "";

    // event kind -> (evidence category, phrase in zh, phrase in en)
    private static readonly Dictionary<string, (string Cat, string Zh, string En)> Kinds = new()
    {
        ["fell"] = ("fall", "掉出場外", "fell out"), ["out"] = ("fall", "被淘汰", "was knocked out"),
        ["pop"] = ("fall", "被撞飛", "got launched"), ["flung"] = ("fall", "被彈飛", "got flung"),
        ["lost"] = ("fall", "骰子牛掉出鍋外", "lost the cube out of the pan"),
        ["hit"] = ("hit", "被撞到", "took a hit"), ["shoved"] = ("hit", "被推了一把", "got shoved"),
        ["done"] = ("finish", "完成了骰子牛", "finished the cube"),
    };

    public IReadOnlySet<string> Evidence => _evidence;

    public void Reset()
    {
        _players.Clear(); _moments.Clear(); _evidence.Clear(); _plays.Clear(); _round = 0; _game = "";
    }

    /// <summary>A new round of <paramref name="gameId"/> begins: per-round counts start again, the night's story stays.</summary>
    public void StartRound(int round, string gameId)
    {
        _round = round; _game = gameId;
        foreach (var s in _players.Values) s.RoundCounts.Clear();
    }

    // good plays (PlayJudge) of the night: the writer may mention a clever play (or tease a wasted item)
    private readonly List<(int Round, string Game, BroadcastEvent E)> _plays = [];

    public void Push(BroadcastEvent e)
    {
        if (e.IsPlay && e.Play is { } play && e.PlayerId >= 0 && e.Name is not null)
        {
            Of(e.PlayerId, e.Name);
            _plays.Add((_round, e.GameId, e));
            if (_plays.Count > 120) _plays.RemoveRange(0, 40);
            if (play.Kind is "far" or "leader" or "finish" or "multi" or "reflect") _evidence.Add("hit");
            if (play.Kind is "finish") _evidence.Add("fall");
            if (play.Kind is "ram") _evidence.Add("steal");
            return;
        }
        if (e.PlayerId < 0 || e.Name is null || !Kinds.TryGetValue(e.Kind, out var k)) return;
        if (e.Significance < 0.3f) return;
        var s = Of(e.PlayerId, e.Name);
        s.RoundCounts[e.Kind] = s.RoundCounts.GetValueOrDefault(e.Kind) + 1;
        _evidence.Add(k.Cat);
        _moments.Add((e.Significance, _round, e.GameId, e.Kind, e.Name, e.OtherName));
        if (_moments.Count > 200) _moments.RemoveRange(0, 50);
    }

    /// <summary>The round is over: placements (1 = best) in a game with <paramref name="field"/> players.</summary>
    public void RoundDone(int round, string gameId, IEnumerable<(int PlayerId, string? Name, int Place)> placements, int field)
    {
        foreach (var (id, name, place) in placements)
        {
            if (name is null) continue;
            Of(id, name).Results.Add((round, gameId, place));
            if (place == 1 && field >= 2) { _evidence.Add("win"); _evidence.Add("podium"); }
            else if (place <= 3 && field >= 3) _evidence.Add("podium");
            if (place == 1 && field >= 2) _moments.Add((0.95f, round, gameId, "win", name, null));
        }
    }

    /// <summary>A gift was taken: the hosts may now say "steal".</summary>
    public void Stolen(string thief, string victim)
    {
        _evidence.Add("steal");
        _moments.Add((0.9f, _round, "gift", "steal", thief, victim));
    }

    private Story Of(int id, string name)
    {
        if (!_players.TryGetValue(id, out var s)) _players[id] = s = new Story();
        s.Name = name;
        return s;
    }

    /// <summary>Up to three short facts about one player's night so far.</summary>
    public IReadOnlyList<string> Lines(int playerId, string lang, Func<string, string> gameName)
    {
        var list = new List<string>();
        if (!_players.TryGetValue(playerId, out var s)) return list;
        bool en = lang == "en";
        if (s.Results.Count > 0)
        {
            var (round, game, place) = s.Results[^1];
            list.Add(en ? $"round {round}, {gameName(game)}: finished place {place}" : $"第{round}局{gameName(game)}：第{place}名");
        }
        // the best play of this round (a waste only when there is nothing better)
        if (_plays.Where(p => p.Round == _round && p.Game == _game && p.E.PlayerId == playerId)
                .OrderBy(p => p.E.Play!.Waste).ThenByDescending(p => p.E.Significance).FirstOrDefault() is { E: not null } best)
            list.Add((en ? "this round: " : "這一局") + PlayPhrase(best.E, en));
        foreach (var (kind, n) in s.RoundCounts.OrderByDescending(c => c.Value).Take(2))
        {
            var k = Kinds[kind];
            string phrase = en ? k.En : k.Zh;
            list.Add(en ? (n > 1 ? $"this round: {phrase} {n} times" : $"this round: {phrase}") : (n > 1 ? $"這一局{phrase}{n}次" : $"這一局{phrase}"));
        }
        return list.Take(3).ToList();
    }

    /// <summary>One player's placements of the night (round, game, place).</summary>
    public IReadOnlyList<(int Round, string Game, int Place)> ResultsOf(int playerId) =>
        _players.TryGetValue(playerId, out var s) ? s.Results : [];

    /// <summary>One player's best good play of the night as a short phrase without the name ("hit Tom with the Snowball from about 30 m away"), or null.</summary>
    public string? BestMoment(int playerId, string lang)
    {
        var best = _plays.Where(p => p.E.PlayerId == playerId && !p.E.Play!.Waste).OrderByDescending(p => p.E.Significance).FirstOrDefault();
        return best.E is null ? null : PlayPhrase(best.E, lang == "en");
    }

    /// <summary>The good plays of the round being played, latest first (a wasted item at most once), as short facts for the writer: "Ada: hit Tom with the Snowball from about 32 m".</summary>
    public IReadOnlyList<string> RecentPlays(string lang, int max = 3)
    {
        bool en = lang == "en";
        var result = new List<string>();
        bool waste = false;
        foreach (var (round, game, e) in Enumerable.Reverse(_plays))
        {
            if (round != _round || game != _game) break;
            if (e.Play!.Waste && waste) continue;
            waste |= e.Play.Waste;
            result.Add(en ? $"{e.Name}: {PlayPhrase(e, true)}" : $"{e.Name}{PlayPhrase(e, false)}");
            if (result.Count >= max) break;
        }
        return result;
    }

    /// <summary>What a good play was, in a few words (names and the item as the hosts say them; zh-TW numbers in words).</summary>
    public static string PlayPhrase(BroadcastEvent e, bool en)
    {
        var p = e.Play!;
        string item = e.Item ?? (en ? (p.IsTalent ? "a talent" : "an item") : (p.IsTalent ? "絕招" : "道具"));
        string the = e.Item is null ? item : (en ? "the " + item : item);
        string other = e.OtherName ?? (en ? "a rival" : "對手");
        int m = (int)MathF.Round(p.Range ?? 0);
        return p.Kind switch
        {
            "far" => en ? $"hit {other} with {the} from about {m} m away" : $"用{item}從大約{ChineseNumber.From(m)}公尺外打中{other}",
            "leader" => en ? $"hit the leader {other} with {the}" : $"用{item}打中第一名{other}",
            "finish" => en ? $"popped the last balloon of {other} with {the}" : $"用{item}戳破{other}的最後一顆氣球",
            "multi" => en ? $"hit {p.Victims} rivals at once with {the}" : $"用{item}一次打中{ChineseNumber.From(p.Victims)}個人",
            "save" => en ? $"blocked an attack by {other} with {the} just in time" : $"及時用{item}擋下{other}的攻擊",
            "reflect" => en ? $"bounced an attack by {other} straight back with {the}" : $"用{item}把{other}的攻擊彈回去",
            "talent" => en ? $"used {item} and it paid off at once" : $"一用{item}馬上得手",
            "ram" => en ? $"rammed a balloon away from {other} with {the}" : $"開{item}撞過去，搶走{other}的氣球",
            "escape" => en ? $"got away from {other} with {the}" : $"用{item}甩掉了{other}",
            "waste" => en ? $"threw {the} and hit nobody" : $"丟出的{item}沒打中任何人",
            _ => en ? $"made a clever play with {the}" : $"用{item}打出一個好球",
        };
    }

    /// <summary>The biggest moments of the night, best first, as short facts for the podium talk.</summary>
    public IReadOnlyList<string> Highlights(string lang, Func<string, string> gameName, int max = 5)
    {
        bool en = lang == "en";
        var seen = new HashSet<string>();
        var result = new List<string>();
        // the night's best plays count as moments too, a little below a round win
        var all = _moments.Select(m => (m.Sig, m.Round, m.Game, m.Kind, m.Name, m.Other, Play: (BroadcastEvent?)null))
            .Concat(_plays.Where(p => !p.E.Play!.Waste && p.E.Name is not null).Select(p => (Sig: Math.Min(0.9f, p.E.Significance + 0.1f), p.Round, p.Game, p.E.Kind, Name: p.E.Name!, Other: p.E.OtherName, Play: (BroadcastEvent?)p.E)));
        foreach (var m in all.OrderByDescending(m => m.Sig).ThenByDescending(m => m.Round))
        {
            if (!seen.Add($"{m.Round}|{m.Kind}|{m.Name}")) continue;
            string game = m.Game == "gift" ? (en ? "gift exchange" : "交換禮物") : gameName(m.Game);
            string what = m.Play is { } pe ? PlayPhrase(pe, en) : m.Kind switch
            {
                "win" => en ? "won the round" : "拿下這一局",
                "steal" => en ? $"took a gift from {m.Other}" : $"拿走了{m.Other}的禮物",
                _ => Kinds.TryGetValue(m.Kind, out var k) ? (en ? k.En : k.Zh) : m.Kind,
            };
            result.Add(en ? $"{game}: {m.Name} {what}" : $"{game}：{m.Name}{what}");
            if (result.Count >= max) break;
        }
        return result;
    }
}
