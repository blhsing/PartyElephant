namespace PartyElephant.Core.Broadcast;

/// <summary>
/// The hosts' own banter when no writer is on (or it failed): short two-person exchanges, one host sets up and the other
/// answers (sometimes the first one comes back). They talk about the game in general, never about an event, so they suit
/// any quiet stretch: a tip asked and answered, a joke, chat about the race, or between rounds about the standings in
/// general. Roles: <see cref="Role.A"/> opens (the host who has talked less, <see cref="Airtime.Lead"/>), <see cref="Role.B"/>
/// answers. Chinese lines hold no Latin letters or digits (the voice misreads them).
/// </summary>
public static class BanterPool
{
    public enum Role { A, B }

    public sealed record Line(Role Role, string Text, bool Laugh = false);

    /// <summary>Where the exchange is used: during a round, or in the party framing between rounds (lobby, results).</summary>
    public enum Setting { Round, Between }

    private static Line A(string t, bool laugh = false) => new(Role.A, t, laugh);
    private static Line B(string t, bool laugh = false) => new(Role.B, t, laugh);

    // ---- zh-TW ----

    private static readonly string[] AskTipZh =
    [
        "欸，有沒有什麼小撇步可以教大家？", "你是老手，給電視前的朋友一點建議吧？", "說真的，怎麼樣才玩得好？", "來，專家時間，有什麼祕訣？",
    ];

    private static readonly Line[][] JokesZh =
    [
        [A("你知道聖誕老公公為什麼不玩這個遊戲嗎？"), B("因為他的雪橇只會倒車入庫啦！", true)],
        [A("聽說馴鹿最怕什麼考試？"), B("駕照考試，因為牠們只會飛不會停！", true), A("好冷，跟外面的天氣一樣冷。")],
        [A("我今天出門前做了一個重大決定。"), B("什麼決定？"), A("今晚誰贏，我就跟誰合照！", true)],
        [A("雪人跟雪人見面會說什麼？"), B("你有沒有聞到紅蘿蔔的味道？", true)],
        [A("你覺得薑餅人比賽會緊張嗎？"), B("會啊，一緊張就碎掉了！", true)],
        [A("我跟你說，今晚我只是來看熱鬧的。"), B("你明明比選手還激動，手都在抖！", true)],
        [A("如果我下去比賽，你覺得我能拿第幾？"), B("我覺得你可以拿到最佳加油獎。", true)],
        [A("聖誕老公公送禮物要跑幾個地方？"), B("全世界啊，比我們這場比賽還累！"), A("那他應該來當選手，體力一定很好。")],
        [A("你有沒有發現大家玩起來都好認真？"), B("對啊，連沙發上的人都坐直了！", true)],
        [A("今年聖誕節你想要什麼禮物？"), B("一個會自己贏比賽的遙控器！", true)],
        [A("我剛剛看到有人偷偷在練習。"), B("練習是好事，偷偷就有點可愛了。", true)],
        [A("如果麋鹿也來比賽，會發生什麼事？"), B("牠一定第一個衝出去，然後忘記要轉彎！", true)],
    ];

    private static readonly Line[][] ChatZh =
    [
        [A("這場比賽的氣氛真的好熱鬧。"), B("對啊，客廳裡的歡呼聲我在這裡都聽得到！")],
        [A("你覺得現在誰最有機會？"), B("說不準，這個遊戲最後幾秒都可能翻盤。")],
        [A("我最喜歡這種大家都有機會的比賽。"), B("對，誰都不能太早放心。")],
        [A("看大家的手指動得好快。"), B("今晚手機應該也是很累的一晚。", true)],
        [A("有沒有覺得這一局特別刺激？"), B("每一局都說特別刺激，但這一局真的是！")],
    ];

    private static readonly Dictionary<string, Line[][]> GameChatZh = new()
    {
        ["rally"] =
        [
            [A("這條賽道的彎道真的很考驗技術。"), B("漂移抓得好，彎道就是你的超車點。")],
            [A("雪地開車，我自己一定會一直打滑。"), B("你連停車場都會打滑吧！", true)],
            [A("後面的車陣看起來好熱鬧。"), B("對啊，前面跑得順，後面在打仗！")],
            [A("道具丟來丟去，賽道上好像在下雪仗。"), B("這是聖誕節限定的交通狀況。", true)],
        ],
        ["pop"] =
        [
            [A("雪花球裡面大家撞來撞去好熱鬧。"), B("氣球顧好，比什麼都重要。")],
            [A("你覺得躲起來是好策略嗎？"), B("躲是可以啦，但道具箱不會自己走過來喔。")],
            [A("看到熱可可我都想喝一杯了。"), B("這杯熱可可會吃掉你的氣球，小心！", true)],
        ],
        ["bumper"] = [[A("這個擂台看起來越來越小了。"), B("不是擂台變小，是大家越來越敢撞！")]],
        ["trapdoor"] = [[A("站在轉盤上一定頭很暈。"), B("所以要挑好位置，別跟著轉到昏頭。")]],
        ["sizzle"] = [[A("看這些骰子牛排，我都餓了。"), B("比賽結束我們來點宵夜吧！", true)]],
        ["glide"] = [[A("飛這麼高，你會怕嗎？"), B("我在旁邊看就腿軟了！", true)]],
    };

    private static readonly Line[][] BetweenZh =
    [
        [A("這一局打完，排名有點意思了。"), B("對，接下來每一分都很重要。")],
        [A("下一局你看好誰？"), B("我不猜了，每次猜都失準！", true)],
        [A("大家趁空檔喝口水休息一下。"), B("等等還有更刺激的！")],
        [A("今晚到目前為止，你最喜歡哪一刻？"), B("太多了，每一局都有驚喜。")],
    ];

    // ---- en ----

    private static readonly string[] AskTipEn =
    [
        "So, any tips for the folks at home?", "You're the expert, what's the secret here?", "Quick one, how do you actually get good at this?", "Give us your best advice, coach.",
    ];

    private static readonly Line[][] JokesEn =
    [
        [A("Why doesn't Santa play this game?"), B("His sleigh only knows how to reverse park!", true)],
        [A("What do snowmen say when they meet?"), B("Do you smell carrots?", true)],
        [A("I made a big decision before the show tonight."), B("Go on."), A("Whoever wins, I'm taking a selfie with them.", true)],
        [A("Do you think gingerbread men get nervous?"), B("Only when someone says snack time.", true)],
        [A("I'm only here to watch, I'm totally calm."), B("You've been on your feet for five minutes!", true)],
        [A("If I joined in, where would I finish?"), B("Best supporting cheerleader, easily.", true)],
        [A("Have you noticed how serious everyone looks?"), B("Even the people on the sofa are sitting up straight!", true)],
        [A("What do you want for Christmas this year?"), B("A controller that wins by itself.", true)],
        [A("How many stops does Santa make in one night?"), B("All of them, and he still beats our race times."), A("Sign him up next year.")],
        [A("What would happen if a reindeer joined this?"), B("First off the line, and then it forgets how to turn.", true)],
        [A("I just saw someone practising on the sly."), B("Practice is great. On the sly is adorable.", true)],
    ];

    private static readonly Line[][] ChatEn =
    [
        [A("The atmosphere tonight is something else."), B("I can hear the living room from up here!")],
        [A("Who do you think has the edge right now?"), B("Too close to call, it can all turn in the last seconds.")],
        [A("I love a game where anyone can win."), B("Nobody gets to relax too early.")],
        [A("Look at those thumbs go."), B("It's a big night for the phones too.", true)],
        [A("Is it me, or is this one extra spicy?"), B("You say that every round, but this time you're right!")],
    ];

    private static readonly Dictionary<string, Line[][]> GameChatEn = new()
    {
        ["rally"] =
        [
            [A("These corners really sort out who can drive."), B("Nail the drift and every corner is a chance to pass.")],
            [A("I'd be sliding all over the place on that snow."), B("You slide all over the car park!", true)],
            [A("It's busy back in the pack."), B("Calm at the front, total chaos behind!")],
            [A("Items flying everywhere, it's like a snowball fight on wheels."), B("Christmas traffic, special edition.", true)],
        ],
        ["pop"] =
        [
            [A("So much bumping inside that snow globe."), B("Look after your balloons, that's the whole game.")],
            [A("Is hiding a good strategy?"), B("Sure, but item boxes don't come to you.")],
            [A("All that hot cocoa is making me thirsty."), B("That cocoa eats balloons, careful!", true)],
        ],
        ["bumper"] = [[A("Is that ring getting smaller?"), B("No, everyone's just getting braver!")]],
        ["trapdoor"] = [[A("Standing on that wheel must be dizzying."), B("Pick your spot early and don't spin with it.")]],
        ["sizzle"] = [[A("Watching those steaks is making me hungry."), B("Midnight snack after the show?", true)]],
        ["glide"] = [[A("Would you be scared up that high?"), B("My knees are shaking just watching!", true)]],
    };

    private static readonly Line[][] BetweenEn =
    [
        [A("That round has made the standings interesting."), B("Every point counts from here.")],
        [A("Who do you fancy for the next one?"), B("I've stopped predicting, I'm always wrong!", true)],
        [A("Grab a drink while you can, everyone."), B("There's plenty more to come!")],
        [A("Favourite moment of the night so far?"), B("Too many to pick, every round has had a surprise.")],
    ];

    /// <summary>
    /// Every exchange that suits the game and setting, as line lists. During a round: the game's own chat, a tip asked and
    /// answered (the game's <c>idle</c> tips), the general chat and the jokes; between rounds: standings chat and the jokes.
    /// </summary>
    public static IReadOnlyList<Line[]> Exchanges(string lang, string gameId, Setting setting)
    {
        bool en = lang == "en";
        var list = new List<Line[]>();
        if (setting == Setting.Round)
        {
            if ((en ? GameChatEn : GameChatZh).TryGetValue(gameId, out var own)) list.AddRange(own);
            var tips = TemplateLines.Candidates(en ? "en" : "zh-TW", gameId, "idle");
            var asks = en ? AskTipEn : AskTipZh;
            for (int i = 0; i < tips.Length; i++) list.Add([A(asks[i % asks.Length]), B(StripTipLabel(tips[i], en))]);
            list.AddRange(en ? ChatEn : ChatZh);
        }
        else list.AddRange(en ? BetweenEn : BetweenZh);
        list.AddRange(en ? JokesEn : JokesZh);
        return list;
    }

    /// <summary>A tip says "Tip:" when one host reads it alone; answered to a question it does not.</summary>
    private static string StripTipLabel(string tip, bool en)
    {
        if (en) return tip.StartsWith("Tip: ", StringComparison.Ordinal) ? char.ToUpperInvariant(tip[5]) + tip[6..] : tip;
        return tip.StartsWith("小提醒：", StringComparison.Ordinal) ? tip[4..] : tip;
    }

    /// <summary>Every line of every exchange in both languages (for the validator test and the prefetch).</summary>
    public static IEnumerable<(string Lang, string Text)> All(IEnumerable<string> games)
    {
        foreach (var lang in new[] { "zh-TW", "en" })
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var g in games.Append(""))
                foreach (var s in new[] { Setting.Round, Setting.Between })
                    foreach (var ex in Exchanges(lang, g, s))
                        foreach (var l in ex)
                            if (seen.Add(l.Text)) yield return (lang, l.Text);
        }
    }
}
