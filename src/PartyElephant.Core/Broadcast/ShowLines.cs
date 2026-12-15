namespace PartyElephant.Core.Broadcast;

/// <summary>A player in the standings as the hosts see them (name exactly as on the roster).</summary>
public sealed record StandingRow(int Id, string Name, int Rank, int Points);

/// <summary>
/// The ranking screen between minigames (Phase.RoundResults, about ten seconds before its countdown runs out): a quick
/// exchange, one host calls the round's winner and the other reacts to the overall standings (a lead change, someone
/// climbing, a close race, the leader pulling away). Planned by estimated speech length so the lines start at once and end
/// well before the countdown does; a line that would not fit is left out, never cut off.
/// </summary>
public static class RankingLines
{
    /// <summary>Seconds before the first audio of a line (the speech service), and the margin left before the screen ends.</summary>
    public const double Latency = 1.0, Margin = 1.0, Gap = LineQueue.LineGap;

    private static string N(int n, bool en) => en ? EnglishNumber(n) : CountZh(n);

    /// <summary>A count in Chinese words (兩, not 二, before a measure word).</summary>
    public static string CountZh(int n) => n == 2 ? "兩" : ChineseNumber.From(n);

    public static string EnglishNumber(int n) => n switch
    {
        0 => "zero", 1 => "one", 2 => "two", 3 => "three", 4 => "four", 5 => "five", 6 => "six", 7 => "seven", 8 => "eight", 9 => "nine",
        10 => "ten", 11 => "eleven", 12 => "twelve", _ => n.ToString(System.Globalization.CultureInfo.InvariantCulture),
    };

    /// <summary>
    /// The lines for one ranking screen, opened by <paramref name="lead"/>, that fit in <paramref name="seconds"/> (the time left on
    /// the screen). <paramref name="before"/>: each player's rank before this round (null for the first round).
    /// </summary>
    public static List<BanterLine> Plan(string lang, string winner, string? gameName, IReadOnlyList<StandingRow> standings,
        IReadOnlyDictionary<int, int>? before, double seconds, HostSeat lead, Random rng)
    {
        bool en = lang == "en";
        string svc = en ? "en" : "zh";
        string game = gameName ?? (en ? "this round" : "這一局");
        T Pick<T>(params T[] a) => a[rng.Next(a.Length)];
        var lines = new List<BanterLine>();
        string win = en
            ? Pick($"{winner} wins {game}!", $"{game} goes to {winner}!", $"That round belongs to {winner}!")
            : Pick($"{winner}拿下{game}！", $"這一局的贏家是{winner}！", $"{game}由{winner}奪下！");
        lines.Add(new BanterLine(lead, win, Delivery.Shouting));

        var ranked = standings.Where(r => r.Rank > 0).OrderBy(r => r.Rank).ToList();
        if (ranked.Count >= 2)
        {
            var top = ranked[0];
            var second = ranked[1];
            int prevTop = before?.Where(kv => kv.Value == 1).Select(kv => kv.Key).DefaultIfEmpty(-1).First() ?? -1;
            var climber = before is null ? null : ranked
                .Where(r => before.TryGetValue(r.Id, out int was) && was - r.Rank >= 2)
                .OrderByDescending(r => before[r.Id] - r.Rank).ThenBy(r => r.Rank).FirstOrDefault();
            bool close = top.Points - second.Points <= Math.Max(1, top.Points / 10);
            string note;
            if (before is not null && prevTop >= 0 && prevTop != top.Id)
                note = en ? Pick($"And that puts {top.Name} on top of the standings!", $"New leader! {top.Name} takes over at the top!")
                          : Pick($"總排名換人了！{top.Name}登上第一！", $"這一局打完，{top.Name}衝上總排名第一！");
            else if (climber is not null)
            {
                int k = before![climber.Id] - climber.Rank;
                note = en ? $"{climber.Name} climbs {N(k, true)} places in the standings!" : $"{climber.Name}在總排名往前衝了{N(k, false)}名！";
            }
            else if (close)
                note = en ? $"{top.Name} leads, but {second.Name} is right behind!" : $"{top.Name}領先，但{second.Name}緊追在後！";
            else
                note = en ? Pick($"{top.Name} is still out in front.", $"{top.Name} keeps the lead, and it's growing.")
                          : Pick($"{top.Name}還是穩坐第一。", $"{top.Name}繼續領先，差距越拉越大。");
            lines.Add(new BanterLine(Airtime.Other(lead), note, Delivery.Lively));
        }

        // keep only what fits: the first line starts after the latency, each next one after a short gap
        double t = Latency;
        var fit = new List<BanterLine>();
        foreach (var l in lines)
        {
            double end = t + SpeechCacheMath.EstimateSeconds(svc, l.Text);
            if (end > seconds - Margin) break;
            fit.Add(l);
            t = end + Gap + Latency;
        }
        return fit;
    }
}

/// <summary>One of the top three on the podium and the stat the hosts mention about them.</summary>
public sealed record PodiumEntry(int Place, string Name, string Stat);

/// <summary>
/// The final podium with both hosts (the screen reveals third, second and the winner): a build-up before each reveal (the
/// screen holds its reveal until the build-up has been said, at most <see cref="MaxHold"/> s), a reaction to each place with the
/// player's name and a stat from the session, then a short exchange between the hosts and a celebration. Pauses sit between
/// the steps, so it is not wall-to-wall; the hosts take turns. Pure logic on the caller's clock.
/// </summary>
public sealed class PodiumShow
{
    /// <summary>A reveal waits at most <see cref="MaxHold"/> s for its build-up once that is due, and <see cref="MaxWait"/> s in all.</summary>
    public const double MaxHold = 7, MaxWait = 25, AfterReveal = 0.6, StepGap = 0.7, BeforeBanter = 1.6;

    private enum StepKind { Build, React, Banter, Celebrate }
    private sealed record Step(StepKind Kind, int Place, HostSeat Seat, string Text, Delivery Delivery);

    private readonly List<Step> _steps = [];
    private int _next;
    private bool _speakingOwn, _wasSpeaking;
    private double _endedAt = double.NegativeInfinity;
    private readonly Dictionary<int, double> _revealedAt = [];
    private readonly Dictionary<int, double> _holdSince = [], _firstAsk = [];

    public bool Done => _next >= _steps.Count && !_speakingOwn;

    public PodiumShow(string lang, IReadOnlyList<PodiumEntry> top, HostSeat lead, Random rng)
    {
        bool en = lang == "en";
        T Pick<T>(params T[] a) => a[rng.Next(a.Length)];
        var a = lead; var b = Airtime.Other(lead);
        var places = top.Where(e => e.Place is >= 1 and <= 3).OrderByDescending(e => e.Place).ToList();
        foreach (var e in places)
        {
            // the winner's build-up and reaction swap hosts, so both get a big moment
            var (builder, reactor) = e.Place == 1 ? (b, a) : (a, b);
            string build = e.Place switch
            {
                3 => en ? Pick("Time for the podium! Who takes third place tonight?", "Here we go, the podium! First up, third place...")
                        : Pick("頒獎時間到了！今晚的第三名是誰呢？", "來吧，頒獎台！先揭曉第三名……"),
                2 => en ? Pick("And now, second place...", "Second place, so close to the top...")
                        : Pick("接下來，第二名是……", "第二名，只差一步就登頂……"),
                _ => en ? Pick("And the champion of the night is... drum roll please!", "The moment we've been waiting for. First place goes to...")
                        : Pick("今晚的冠軍是……請給我們一點鼓聲！", "大家等待的這一刻，第一名是……"),
            };
            string call = e.Place switch
            {
                3 => en ? $"Third place, {e.Name}!" : $"第三名是{e.Name}！",
                2 => en ? $"Second place, {e.Name}!" : $"第二名，{e.Name}！",
                _ => en ? $"Your champion, {e.Name}!" : $"冠軍就是{e.Name}！",
            };
            string react = string.IsNullOrWhiteSpace(e.Stat) ? call : call + (en ? " " : "") + e.Stat;
            _steps.Add(new Step(StepKind.Build, e.Place, builder, build, e.Place == 1 ? Delivery.Dramatic : Delivery.Lively));
            _steps.Add(new Step(StepKind.React, e.Place, reactor, react, e.Place == 1 ? Delivery.Dramatic : Delivery.Shouting));
        }
        if (places.Any(e => e.Place == 1))
        {
            var (set, answer) = en
                ? Pick(("What a night of games!", "And what a champion, every point well earned!"), ("I need a lie down after all that.", "Same here, my voice is gone!"),
                       ("Did you see that coming at the start?", "Not a chance, this party had twists all night!"))
                : Pick(("今晚的比賽真的太精彩了！", "冠軍實至名歸，每一分都是拚來的！"), ("看完我需要躺一下。", "我也是，喉嚨都喊啞了！"),
                       ("一開始你有猜到會是這個結果嗎？", "完全沒有，今晚真的一路高潮迭起！"));
            _steps.Add(new Step(StepKind.Banter, 0, b, set, Delivery.Lively));
            _steps.Add(new Step(StepKind.Banter, 0, a, answer, Delivery.Lively));
            _steps.Add(new Step(StepKind.Celebrate, 0, b, en
                ? Pick("Give it up for all our players, what a show!", "Congratulations everyone, that was a party to remember!")
                : Pick("給今晚所有的玩家一個熱烈的掌聲！", "恭喜大家，這真是一場難忘的派對！"), Delivery.Shouting));
        }
    }

    /// <summary>The screen asks before revealing <paramref name="place"/>: true while its build-up has not been said yet (up to <see cref="MaxHold"/> s).</summary>
    public bool HoldsReveal(int place, double now)
    {
        int i = _steps.FindIndex(s => s.Kind == StepKind.Build && s.Place == place);
        if (i < 0) return false;
        _firstAsk.TryAdd(place, now);
        if (now - _firstAsk[place] > MaxWait) return false;              // never stuck
        if (_next < i || (_next == i && _speakingOwn)) return true;      // the reaction to the place before is still to come or being said
        _holdSince.TryAdd(place, now);                                   // the build-up is due: it gets MaxHold s
        if (now - _holdSince[place] > MaxHold) return false;
        return _next == i || (_next == i + 1 && _speakingOwn);           // not said yet, or still being said
    }

    /// <summary>The screen revealed <paramref name="place"/> now.</summary>
    public void Revealed(int place, double now) => _revealedAt.TryAdd(place, now);

    /// <summary>The next line to say now, or null. <paramref name="speaking"/>: any line is sounding (or still requested).</summary>
    public BanterLine? Next(double now, bool speaking)
    {
        if (speaking) { _wasSpeaking = true; return null; }
        if (_wasSpeaking) { _wasSpeaking = false; _endedAt = now; _speakingOwn = false; }
        while (_next < _steps.Count)
        {
            var s = _steps[_next];
            // a reveal that was skipped (the hold ran out) still gets its reaction; a build-up whose place is already out is dropped
            if (s.Kind == StepKind.Build && _revealedAt.ContainsKey(s.Place)) { _next++; continue; }
            double gap = s.Kind switch { StepKind.Banter when _steps[_next - 1].Kind == StepKind.React => BeforeBanter, StepKind.Build when _next == 0 => 0.3, _ => StepGap };
            if (now - _endedAt < gap) return null;
            if (s.Kind == StepKind.React)
            {
                if (!_revealedAt.TryGetValue(s.Place, out double at)) return null;            // waits for the screen
                if (now - at < AfterReveal) return null;                                     // let the drum hit and the cheer land
            }
            _next++;
            _speakingOwn = true;
            return new BanterLine(s.Seat, s.Text, s.Delivery);
        }
        return null;
    }

    /// <summary>Every line this show could say (for the validator test).</summary>
    public IEnumerable<string> Lines => _steps.Select(s => s.Text);

    /// <summary>
    /// The stat about one podium player, from the session: round wins (naming the last game won), a comeback after a rough start,
    /// their best moment of the night, or their points.
    /// </summary>
    public static string Stat(string lang, IReadOnlyList<(int Round, string Game, int Place)> results, int field, string? bestMoment, int points, Func<string, string> gameName)
    {
        bool en = lang == "en";
        var wins = results.Where(r => r.Place == 1).ToList();
        if (wins.Count >= 2)
            return en ? $"{RankingLines.EnglishNumber(wins.Count)} round wins tonight, including {gameName(wins[^1].Game)}." : $"今晚贏了{RankingLines.CountZh(wins.Count)}局，包括{gameName(wins[^1].Game)}。";
        var early = results.OrderBy(r => r.Round).FirstOrDefault();
        if (results.Count >= 2 && field >= 4 && early.Game is not null && early.Place > (field + 1) / 2)
            return en ? $"What a comeback after a tough start in {gameName(early.Game)}!" : $"在{gameName(early.Game)}開局不順，後來一路追上來！";
        if (wins.Count == 1)
            return en ? $"The winner of {gameName(wins[0].Game)} tonight." : $"今晚{gameName(wins[0].Game)}的贏家。";
        if (!string.IsNullOrWhiteSpace(bestMoment))
            return en ? $"Remember when they {bestMoment}?" : $"還記得{bestMoment}那一下嗎？";
        return en ? $"{RankingLines.EnglishNumber(points)} points in total." : $"總共{ChineseNumber.From(points)}分。";
    }
}
