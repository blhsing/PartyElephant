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
        _players.Clear(); _moments.Clear(); _evidence.Clear(); _round = 0; _game = "";
    }

    /// <summary>A new round of <paramref name="gameId"/> begins: per-round counts start again, the night's story stays.</summary>
    public void StartRound(int round, string gameId)
    {
        _round = round; _game = gameId;
        foreach (var s in _players.Values) s.RoundCounts.Clear();
    }

    public void Push(BroadcastEvent e)
    {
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
        foreach (var (kind, n) in s.RoundCounts.OrderByDescending(c => c.Value).Take(2))
        {
            var k = Kinds[kind];
            string phrase = en ? k.En : k.Zh;
            list.Add(en ? (n > 1 ? $"this round: {phrase} {n} times" : $"this round: {phrase}") : (n > 1 ? $"這一局{phrase}{n}次" : $"這一局{phrase}"));
        }
        return list.Take(3).ToList();
    }

    /// <summary>The biggest moments of the night, best first, as short facts for the podium talk.</summary>
    public IReadOnlyList<string> Highlights(string lang, Func<string, string> gameName, int max = 5)
    {
        bool en = lang == "en";
        var seen = new HashSet<string>();
        var result = new List<string>();
        foreach (var m in _moments.OrderByDescending(m => m.Sig).ThenByDescending(m => m.Round))
        {
            if (!seen.Add($"{m.Round}|{m.Kind}|{m.Name}")) continue;
            string game = m.Game == "gift" ? (en ? "gift exchange" : "交換禮物") : gameName(m.Game);
            string what = m.Kind switch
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
