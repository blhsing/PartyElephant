namespace PartyElephant.Core.Broadcast;

/// <summary>The moments of a party the hosts mark (plan 4.6).</summary>
public enum MomentKind { LobbyGreeting, Welcome, BeforeGame, RoundResult, GiftPicker, GiftSteal, PodiumThird, PodiumSecond, PodiumFirst, SignOff }

/// <summary>
/// A moment as the game saw it: who is involved (names in the lobby language, exactly as on the roster) and, for a game
/// moment, which minigame.
/// </summary>
public sealed record Moment(MomentKind Kind, IReadOnlyList<string> Names, string? GameId = null, string? GameName = null, string? Other = null, int Place = 0)
{
    public string Who => Names.Count > 0 ? Names[0] : "";
}

/// <summary>
/// What to say for a moment: <see cref="Key"/> lines are checked templates, spoken at once (the start, the finish, the winner,
/// the picker, the podium call are too important to leave to a model, plan 4.8). Then, when <see cref="Writer"/> is set and
/// a banter writer is available, its exchange follows if it arrives within <see cref="WaitSeconds"/>; otherwise
/// <see cref="Fallback"/> is spoken. Everything expires after <see cref="ExpiresIn"/> seconds.
/// </summary>
public sealed record MomentPlan(
    MomentKind Kind,
    IReadOnlyList<BanterLine> Key,
    IReadOnlyList<BanterLine> Fallback,
    bool Writer,
    double WaitSeconds,
    double ExpiresIn,
    string FactsName,
    IReadOnlyDictionary<string, object?> Facts);

public static class MomentPlans
{
    private static string Join(IReadOnlyList<string> names, bool en) => names.Count switch
    {
        0 => en ? "everyone" : "大家",
        1 => names[0],
        2 => en ? $"{names[0]} and {names[1]}" : $"{names[0]}和{names[1]}",
        _ => en ? string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1] : string.Join("、", names.Take(names.Count - 1)) + "和" + names[^1],
    };

    private static T Pick<T>(IReadOnlyList<T> list, Random rng) => list[rng.Next(list.Count)];

    private static BanterLine P(string text, Delivery? d = null) => new(HostSeat.PlayByPlay, text, d);
    private static BanterLine C(string text, Delivery? d = null) => new(HostSeat.Colour, text, d);

    public static bool UsesWriter(MomentKind k) => k is not MomentKind.GiftPicker;

    /// <summary>
    /// The same plan with the hosts' seats swapped when needed so that <paramref name="lead"/> (the host whose turn it is,
    /// <see cref="Airtime.Lead"/>) speaks its first line: either host may open a moment, and the other answers.
    /// </summary>
    public static MomentPlan Orient(MomentPlan plan, HostSeat lead)
    {
        var first = plan.Key.Count > 0 ? plan.Key[0] : plan.Fallback.Count > 0 ? plan.Fallback[0] : null;
        if (first is null || first.Seat == lead) return plan;
        static IReadOnlyList<BanterLine> Swap(IReadOnlyList<BanterLine> lines) => lines.Select(l => l with { Seat = Airtime.Other(l.Seat) }).ToList();
        return plan with { Key = Swap(plan.Key), Fallback = Swap(plan.Fallback) };
    }

    /// <summary>
    /// The plan for one moment. <paramref name="daysToChristmas"/> comes from <see cref="FactsSheet.DaysToChristmas"/>; <paramref name="seasonalFact"/>
    /// is a fact of the research sheet (never a date) that the lobby greeting mentions, in the writer's exchange and in the template fallback.
    /// </summary>
    public static MomentPlan Plan(Moment m, string lang, PartySetup setup, int? daysToChristmas, Random rng, string? seasonalFact = null)
    {
        bool en = lang == "en";
        string who = m.Who, names = Join(m.Names, en);
        string game = m.GameName ?? (en ? "the next game" : "下一個遊戲");
        string group = setup.Group ?? "";
        var facts = new Dictionary<string, object?>();
        Dictionary<string, object?> F(params (string, object?)[] kv) { foreach (var (k, v) in kv) facts[k] = v; return facts; }
        string K(string zh, string e) => en ? e : zh;

        switch (m.Kind)
        {
            case MomentKind.LobbyGreeting:
            {
                string greet = en
                    ? (group.Length > 0 ? $"Good evening everyone, welcome {group} to Party Elephant!" : "Good evening everyone, welcome to Party Elephant!")
                    : (group.Length > 0 ? $"歡迎來到{group}的聖誕派對！" : "各位觀眾晚安，歡迎來到叮噹派對！");
                string join = en ? "Scan the code on the screen with your phone to join in!" : "拿出手機，掃描螢幕上的條碼加入吧！";
                if (daysToChristmas is { } d and > 0)
                    join = en ? $"Only {d} days to Christmas. {join}" : $"離聖誕節只剩{ChineseNumber.From(d)}天，{join}";
                var greeting = new List<BanterLine> { P(greet, Delivery.Lively) };
                if (!string.IsNullOrWhiteSpace(seasonalFact))
                {
                    greeting.Add(C(en ? "Fun fact to start the night: " + seasonalFact.Trim() : "先送大家一個小知識：" + seasonalFact.Trim(), Delivery.Lively));
                    greeting.Add(P(join, Delivery.Lively));
                }
                else greeting.Add(C(join, Delivery.Lively));
                return new(m.Kind, [], greeting, true, 6, 40, "lobby greeting",
                    F((K("說明", "note"), K("電視剛打開，還沒有人加入；打招呼、提一則在地或季節小資料，並說明用手機掃條碼加入", "the TV just opened, nobody has joined; greet the room, mention one local or seasonal note, and say players join by scanning the code with their phone"))));
            }
            case MomentKind.Welcome:
            {
                var key = new List<BanterLine>
                {
                    P(Pick(en ? new[] { $"Welcome {names}!", $"{names} just joined the party!" } : new[] { $"歡迎{names}加入派對！", $"{names}來了！大家掌聲鼓勵！" }, rng), Delivery.Lively),
                };
                var fallback = new List<BanterLine>
                {
                    C(Pick(en ? new[] { "Glad to have you, make yourselves at home!", "The more the merrier tonight!" } : new[] { "歡迎歡迎，今晚請多指教！", "又多了新朋友，越來越熱鬧了！" }, rng), Delivery.Lively),
                };
                return new(m.Kind, key, fallback, true, 8, 25, "player joins",
                    F((K("新加入", "just_joined"), m.Names), (K("說明", "note"), K("歡迎新玩家，可以提他們過去的紀錄，名字的玩笑要溫和", "welcome the new players; mention their record if they have one; any name joke must be gentle"))));
            }
            case MomentKind.BeforeGame:
            {
                var fallback = new List<BanterLine>
                {
                    P(en ? $"Up next: {game}! Warm up your thumbs!" : $"接下來是{game}！先練習一下手感吧！", Delivery.Lively),
                };
                if (m.GameId is not null && TemplateLines.Pick(lang, m.GameId, "idle", null, rng) is { } tip) fallback.Add(C(tip, Delivery.Lively));
                return new(m.Kind, [], fallback, true, 6, 35, "before a minigame",
                    F((K("說明", "note"), K("介紹這個遊戲、誰擅長、一件要注意的事", "introduce the game, who is good at it, one thing to watch"))));
            }
            case MomentKind.RoundResult:
            {
                var fallback = new List<BanterLine>
                {
                    C(en ? $"{who} takes this round, and the standings are shaking up!" : $"{who}拿下這一局，排名也跟著大洗牌！", Delivery.Lively),
                };
                return new(m.Kind, [], fallback, true, 7, 20, "round result",
                    F((K("說明", "note"), K("回顧這一局：誰贏、有沒有逆轉或意外、排名變化", "recap the round: who took it, any comeback or surprise, how the standings moved"))));
            }
            case MomentKind.GiftPicker:
            {
                // every turn of a long exchange gets its call, the other host's answer only now and then (not wall-to-wall)
                string call = Pick(en ? new[] { $"{who}, you're up to pick a gift!", $"Over to {who}, which gift will it be?", $"{who}'s turn! Unwrap or steal?" }
                                      : new[] { $"輪到{who}挑禮物了！", $"換{who}上場，要選哪一份？", $"{who}的回合！要拆新的還是搶別人的？" }, rng);
                string answer = Pick(en ? new[] { $"Take your time {who}, and watch out for thieves!", "Ooh, I've had my eye on that big box all night.", "Choose wisely, everyone is watching!" }
                                        : new[] { $"{who}慢慢選，小心被偷喔！", "我從剛剛就一直在偷看那個大盒子。", "選好一點，大家都在看喔！" }, rng);
                return new(m.Kind, [P(call, Delivery.Lively)], rng.NextDouble() < 0.5 ? [C(answer, Delivery.Lively)] : [], false, 0, 15, "gift picker", facts);
            }
            case MomentKind.GiftSteal:
            {
                string other = m.Other ?? (en ? "a player" : "某位玩家");
                var key = new List<BanterLine>
                {
                    P(en ? $"{who} steals a gift from {other}!" : $"{who}從{other}那裡拿走了禮物！", Delivery.Shouting),
                };
                var fallback = new List<BanterLine>
                {
                    C(en ? $"Don't worry {other}, you might get it back!" : $"{other}別難過，說不定還能搶回來！", Delivery.Lively),
                };
                return new(m.Kind, key, fallback, true, 6, 20, "gift steal",
                    F((K("偷的人", "thief"), who), (K("被偷的人", "victim"), other),
                      (K("說明", "note"), K("交換禮物裡的偷禮物；溫和地逗一下被偷的人", "a steal in the gift exchange; tease the victim gently"))));
            }
            case MomentKind.PodiumThird or MomentKind.PodiumSecond or MomentKind.PodiumFirst:
            {
                int place = m.Kind == MomentKind.PodiumThird ? 3 : m.Kind == MomentKind.PodiumSecond ? 2 : 1;
                BanterLine call = place switch
                {
                    3 => P(en ? $"Third place goes to {who}!" : $"第三名是{who}！", Delivery.Shouting),
                    2 => P(en ? $"Second place goes to {who}!" : $"第二名是{who}！", Delivery.Shouting),
                    _ => P(en ? $"And the winner of the night: {who}!" : $"今晚的第一名，就是{who}！", Delivery.Dramatic),
                };
                var fallback = new List<BanterLine>
                {
                    C(place switch
                    {
                        3 => en ? "A solid spot on the podium, congratulations!" : "穩穩站上頒獎台，恭喜！",
                        2 => en ? "So close to the top, what a night!" : "只差一步就是第一名，太精彩了！",
                        _ => en ? $"What a night, everyone give {who} a big round of applause!" : $"今晚太精彩了，大家為{who}鼓掌！",
                    }, place == 1 ? Delivery.Dramatic : Delivery.Lively),
                };
                return new(m.Kind, [call], fallback, place != 1, 5, 25, $"podium place {place}",
                    F((K("名次", "place"), place), (K("說明", "note"), K("頒獎台上的這一位：用他們今晚的亮點和過去的紀錄做結尾", "this podium spot: close with their highlight of the night and their record"))));
            }
            default:        // SignOff
            {
                string bye = en
                    ? (group.Length > 0 ? $"That's the night, thank you {group} for watching!" : "That's the night, thank you all for watching!")
                    : (group.Length > 0 ? $"今晚的派對就到這裡，謝謝{group}的各位！" : "今晚的派對就到這裡，感謝大家收看！");
                var fallback = new List<BanterLine> { P(bye, Delivery.Lively), C(en ? "Merry Christmas, see you next time!" : "聖誕快樂，下次再見！", Delivery.Lively) };
                return new(m.Kind, [], fallback, true, 6, 40, "sign-off",
                    F((K("說明", "note"), K("結尾：感謝大家、提一下今晚的亮點、道別；團體名稱只用來道別", "close the show: thank everyone, mention a highlight of the night, say goodbye; the group name only for the farewell"))));
            }
        }
    }
}
