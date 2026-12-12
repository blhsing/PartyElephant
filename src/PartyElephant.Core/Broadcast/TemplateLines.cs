namespace PartyElephant.Core.Broadcast;

/// <summary>
/// Checked template lines (plan 4.8): the start, finish and every play-by-play call are too important to leave to a
/// model, so they use these with the name filled in. Also the fallback bank when no server is reachable.
/// Keys are <c>game.kind</c> or <c>*.kind</c>. Chinese lines hold no Latin letters or digits; {name} is the player.
/// Kinds used by the director besides event kinds: start, winner, idle (a tip in quiet moments), react (the colour
/// host's one-clause answer to a big moment) and interrupt (said when play-by-play cuts banter).
/// </summary>
public static class TemplateLines
{
    private static readonly Dictionary<string, string[]> Zh = new()
    {
        ["sizzle.start"] = ["骰子牛排開煎！看誰先六面全熟！", "鍋子燒熱了！大家準備翻面！"],
        ["sizzle.done"] = ["{name}六面全熟，這塊牛排完美收工！", "太強了！{name}的骰子牛出爐啦！", "{name}煎好了！香到我都餓了！"],
        ["sizzle.lost"] = ["哎呀！{name}的骰子牛飛出去了！", "{name}翻車啦！牛排掉出鍋外！"],
        ["sizzle.cooked"] = ["{name}又熟一面，繼續翻！", "漂亮！{name}這一面剛剛好！"],
        ["sizzle.hit"] = ["{name}落得有點重喔！", "咚！{name}的骰子牛用力一摔！"],
        ["sizzle.land"] = ["{name}穩穩落地！", "咚的一聲，{name}翻好了！"],
        ["sizzle.idle"] = ["小提醒：骰子牛要翻面，每一面都熟才算數喔！", "翻太用力會飛出鍋子，輕輕甩就好！"],

        ["glide.start"] = ["滑翔學院起飛！躲開障礙，別撞啊！", "起飛囉！看誰飛得最久！"],
        ["glide.out"] = ["{name}撞上了！退場啦！", "啊！{name}飛不下去了，太可惜了！"],
        ["glide.hit"] = ["{name}被擦到了！還撐得住嗎？", "危險！{name}差一點就完蛋！"],
        ["glide.bump"] = ["{name}撞到旁邊的人了！", "小心！{name}擠到別人了！"],
        ["glide.idle"] = ["小提醒：穿過縫隙最安全，別貼著邊邊飛！", "撞到三次就掉下去，保命要緊！"],

        ["trapdoor.start"] = ["活板門轉盤開轉！站穩別掉下去！", "轉盤開始轉了！誰是最後站著的人？"],
        ["trapdoor.fell"] = ["{name}掉下去了！好慘！", "活板門打開，{name}直接墜落！"],
        ["trapdoor.flung"] = ["{name}被彈飛啦！飛得好高！", "哇！{name}飛起來了！"],
        ["trapdoor.shoved"] = ["{name}被推了一把！站穩啊！", "{name}被撞得晃了一下！"],
        ["trapdoor.freeze"] = ["停！活板門開了，大家站穩！", "轉盤停住，地板要打開了！"],
        ["trapdoor.count"] = ["倒數開始，轉盤要停了！", "準備！轉盤快停了！"],
        ["trapdoor.brake"] = ["轉盤在減速了，準備！", "慢下來了，快找安全的位置！"],
        ["trapdoor.shove"] = ["有人出手推人了！", "推推推！這招好狠！"],
        ["trapdoor.land"] = ["{name}落地了！", "{name}站穩了！"],
        ["trapdoor.idle"] = ["小提醒：轉盤停下前，找一塊沒開的地板站好！", "想贏就推人，不過小心被反推喔！"],

        ["bumper.start"] = ["撞撞大賽開始！把對手撞出場外！", "擂台開打！誰是最後的撞王？"],
        ["bumper.fell"] = ["{name}被撞出場外！", "再見啦{name}！飛出擂台了！"],
        ["bumper.pop"] = ["{name}被撞上天了！飛好高！", "哇！{name}騰空飛起來！"],
        ["bumper.hit"] = ["{name}被狠狠撞了一下！", "好大力！{name}挨了一記！"],
        ["bumper.dash"] = ["{name}衝出去啦！", "{name}猛力一衝！"],
        ["bumper.land"] = ["{name}穩穩著地！", "{name}落地了，繼續撞！"],
        ["bumper.idle"] = ["小提醒：衝撞有冷卻時間，別一直亂衝喔！", "站在邊邊最危險，往中間靠一點！"],

        ["rally.start"] = ["叮噹飆車開跑！三圈比賽，誰先衝過終點？", "引擎轟隆隆！看誰第一個衝出去！"],
        ["rally.overtake"] = ["{name}超車了！一路往前衝！", "漂亮！{name}從旁邊殺出來！", "{name}一個彎就把對手甩在後面！"],
        ["rally.crash"] = ["{name}撞上牆了！好大一聲！", "哎呀！{name}撞得不輕！", "砰！{name}擦到護欄了！"],
        ["rally.boost"] = ["{name}漂移加速！噴出火花！", "{name}一個漂亮的甩尾，加速衝出去！"],
        ["rally.lap"] = ["{name}又跑完一圈了！", "{name}過線，繼續往前衝！"],
        ["rally.lastLap"] = ["最後一圈了！{name}衝進最後一圈！", "最後一圈！大家拚了！"],
        ["rally.finish"] = ["{name}衝過終點線了！", "{name}完賽！太精彩了！", "終點線到了，{name}跑完全程！"],
        ["rally.lastCall"] = ["有人衝過終點了！倒數開始，大家快追！", "第一名衝線！其他人還剩三十秒！"],
        ["rally.fell"] = ["{name}飛出賽道了！等小精靈接回來！", "啊！{name}掉下去了！好可惜！", "{name}衝過頭掉出去了！"],
        ["rally.idle"] = ["小提醒：轉彎時同時按油門和煞車，就會漂移喔！", "漂移放開的時候會加速，記得抓時機！", "別貼著邊邊跑，掉下去會浪費好幾秒！"],

        ["*.winner"] = ["恭喜{name}拿下這一局！太猛了！", "{name}奪冠！掌聲在哪裡！", "第一名是{name}！太精彩了！"],
        ["*.react"] = ["哈哈，這也太精彩了吧！", "哇，我看得都緊張了！", "好可惜喔，但是好好看！", "這波真的太扯了！"],
        // instant replays (highlight layer): the call that starts one, and the colour host's short review right after it
        ["*.replay"] = ["來，我們看一下重播！", "別走開，馬上重播！", "這一幕太精彩了，看重播！", "慢動作重播來了！"],
        ["*.review.overtake"] = ["這個切入角度抓得真準，晚一點就過不去了。", "出彎的速度比對手快一截，這就是差別。", "看，煞車點晚了一點點，位置就換了。"],
        ["*.review.crash"] = ["衝太快了，這個彎真的很難。", "撞上去的角度太直，難怪停得這麼突然。", "慢動作看就知道，方向盤晚了半拍。"],
        ["*.review.jump"] = ["起跳的時機剛剛好，飛得又遠又穩。", "落地很漂亮，一點速度都沒掉。", "這一跳至少省下好幾秒。"],
        ["*.review.fell"] = ["太貼邊了，一腳油門就衝出去了。", "只差一點點，可惜了。", "掉下去很可惜，但小精靈很快就接回來。"],
        ["*.review.item"] = ["這個道具用得真是時候。", "對準之後再放，命中率就不一樣。", "好時機，對手完全沒有反應。"],
        ["*.review.boost"] = ["漂移放開的時機抓得很準。", "連續漂移，火花一路噴到底。", "這樣的加速一出，後面的人只能看車尾燈。"],
        ["*.review.steal"] = ["這一搶來得又快又準。", "下手很俐落，對手根本來不及反應。"],
        ["*.review.pop"] = ["氣球一個接一個，真的是防不勝防。", "這個爆破的位置抓得太好了。"],
        ["*.review.finish"] = ["這個衝線真的是差一點點。", "最後的直線全力衝刺，值得掌聲。"],
        ["*.interrupt"] = ["等等！", "哇！", "快看！"],
        ["*.idle"] = ["各位加油喔，好戲還在後面！", "大家玩得開心嗎？"],
    };

    private static readonly Dictionary<string, string[]> En = new()
    {
        ["sizzle.start"] = ["Sizzle Cube is on! First to cook all six sides wins!", "The pan is hot! Get ready to flip!"],
        ["sizzle.done"] = ["{name} cooked all six sides, perfect steak!", "Incredible! {name}'s cube is done!", "{name} is finished! I'm getting hungry!"],
        ["sizzle.lost"] = ["Oh no! {name}'s cube flew out of the pan!", "{name} flipped too hard! The steak is gone!"],
        ["sizzle.cooked"] = ["Another side done for {name}, keep flipping!", "Nice! That side is just right, {name}!"],
        ["sizzle.hit"] = ["{name} landed that one hard!", "Thud! {name}'s cube takes a bump!"],
        ["sizzle.land"] = ["{name} lands it safely!", "Thump! {name} has flipped!"],
        ["sizzle.idle"] = ["Tip: flip the cube so every side gets cooked!", "Flip too hard and it flies out of the pan, so go gently!"],

        ["glide.start"] = ["Glide Academy takes off! Dodge everything, don't crash!", "And we're off! Who flies the longest?"],
        ["glide.out"] = ["{name} is hit! They're out!", "Oh! {name} can't stay up, what a shame!"],
        ["glide.hit"] = ["{name} got clipped! Can they hang on?", "Danger! {name} nearly went down!"],
        ["glide.bump"] = ["{name} bumps into a neighbour!", "Careful! {name} is crowding someone!"],
        ["glide.idle"] = ["Tip: the gaps are the safest, don't hug the edges!", "Three hits and you fall, so stay safe!"],

        ["trapdoor.start"] = ["Trapdoor Twirl is spinning! Stay on your feet!", "The wheel is turning! Who is the last one standing?"],
        ["trapdoor.fell"] = ["{name} falls through! Ouch!", "The trapdoor opens and {name} drops!"],
        ["trapdoor.flung"] = ["{name} gets flung! So high!", "Wow! {name} is flying!"],
        ["trapdoor.shoved"] = ["{name} takes a shove! Hold on!", "{name} gets knocked about!"],
        ["trapdoor.freeze"] = ["Stop! The trapdoors open, hold steady!", "The wheel stops, the floor is about to go!"],
        ["trapdoor.count"] = ["The countdown starts, the wheel is slowing!", "Get ready! The wheel stops soon!"],
        ["trapdoor.brake"] = ["The wheel is slowing, find a spot!", "Slowing down! Find safe ground!"],
        ["trapdoor.shove"] = ["Somebody is pushing!", "Shove, shove! That's a mean move!"],
        ["trapdoor.land"] = ["{name} lands!", "{name} stands firm!"],
        ["trapdoor.idle"] = ["Tip: before the wheel stops, find a flap that is still shut!", "Want to win? Push people, but watch for a push back!"],

        ["bumper.start"] = ["Bumper Bash is on! Knock them off the ring!", "The ring is open! Who is the last bumper standing?"],
        ["bumper.fell"] = ["{name} is knocked off the ring!", "Bye bye {name}! Out of the arena!"],
        ["bumper.pop"] = ["{name} gets popped into the air!", "Wow! {name} is airborne!"],
        ["bumper.hit"] = ["{name} takes a huge hit!", "That was a big one on {name}!"],
        ["bumper.dash"] = ["{name} charges!", "{name} dashes in hard!"],
        ["bumper.land"] = ["{name} sticks the landing!", "{name} is down, back to bashing!"],
        ["bumper.idle"] = ["Tip: dashing has a cooldown, so don't spam it!", "The edges are the most dangerous spot, move toward the middle!"],

        ["rally.start"] = ["Jingle Rally is on! Three laps, who crosses the line first?", "Engines roaring! Who gets away first?"],
        ["rally.overtake"] = ["{name} makes the pass and charges ahead!", "Lovely move! {name} comes up the inside!", "{name} dives past in one corner!"],
        ["rally.crash"] = ["{name} slams into the wall! Ouch!", "Oh no! {name} hit that hard!", "Bang! {name} scrapes the barrier!"],
        ["rally.boost"] = ["{name} drifts and the sparks fly!", "A beautiful slide, and {name} rockets out of the corner!"],
        ["rally.lap"] = ["{name} finishes another lap!", "{name} crosses the line and keeps going!"],
        ["rally.lastLap"] = ["Final lap! {name} starts it now!", "Last lap, everyone, give it all!"],
        ["rally.finish"] = ["{name} crosses the finish line!", "{name} is home! What a race!", "The flag falls for {name}!"],
        ["rally.lastCall"] = ["Someone is over the line! The countdown is on, chase!", "First across! Everyone else has thirty seconds!"],
        ["rally.fell"] = ["{name} flies off the track! The elves are coming!", "Oh! {name} has fallen off! So close!", "{name} overcooks it and drops off the edge!"],
        ["rally.idle"] = ["Tip: hold gas and brake while turning to drift!", "Let go of a drift to get a boost, so time it well!", "Keep off the edges, a fall costs you seconds!"],

        ["*.winner"] = ["Congratulations {name} for winning this round! Superb!", "{name} takes the crown! Where is the applause!", "First place goes to {name}! What a show!"],
        ["*.react"] = ["Ha, that was amazing!", "Wow, I'm on the edge of my seat!", "What a pity, but so good to watch!", "That one was wild!"],
        ["*.replay"] = ["Let's take a look at that again!", "Stay with us, here comes the replay!", "What a moment, let's see it again!", "Slow motion replay, coming up!"],
        ["*.review.overtake"] = ["Great line there, a bit later and the gap would have closed.", "Faster out of the corner, and that is the whole difference.", "See the late braking? That is how the place changed hands."],
        ["*.review.crash"] = ["Too much speed for that corner, it is a tricky one.", "A straight-on angle, no wonder it stopped so suddenly.", "In slow motion you can see the wheel was half a beat late."],
        ["*.review.jump"] = ["The take-off timing was just right, long and steady.", "A lovely landing, and no speed lost at all.", "That jump saved a few good seconds."],
        ["*.review.fell"] = ["Too close to the edge, one touch of the throttle too many.", "So close to staying on, what a shame.", "A pity, but the elves will have them back soon."],
        ["*.review.item"] = ["That item came at just the right time.", "Aim first, then fire, and the hit rate is different.", "Great timing, no chance to react."],
        ["*.review.boost"] = ["The release of that drift was perfectly timed.", "Drift after drift, sparks all the way round.", "With a boost like that, the rest only see tail lights."],
        ["*.review.steal"] = ["A quick and clean steal.", "Neat work, and nobody had time to react."],
        ["*.review.pop"] = ["Balloon after balloon, hard to defend against.", "Great position for that pop."],
        ["*.review.finish"] = ["That finish really was close.", "A full-on sprint to the line, well worth the applause."],
        ["*.interrupt"] = ["Hold on!", "Wow!", "Look!"],
        ["*.idle"] = ["Keep going everyone, the best is yet to come!", "Everyone having fun?"],
    };

    private static Dictionary<string, string[]> Bank(string lang) => lang == "en" ? En : Zh;

    public static string[] Candidates(string lang, string gameId, string kind)
    {
        var b = Bank(lang);
        if (b.TryGetValue($"{gameId}.{kind}", out var own)) return own;
        return b.TryGetValue($"*.{kind}", out var any) ? any : [];
    }

    /// <summary>
    /// A line for an event kind with the name filled in; lines in <paramref name="avoid"/> are skipped when another
    /// choice exists. Null when there is no template for this game and kind.
    /// </summary>
    public static string? Pick(string lang, string gameId, string kind, string? name, Random rng, ICollection<string>? avoid = null)
    {
        var pool = Candidates(lang, gameId, kind);
        if (pool.Length == 0) return null;
        string who = string.IsNullOrWhiteSpace(name) ? (lang == "en" ? "a player" : "某位玩家") : name;
        var texts = pool.Select(t => t.Replace("{name}", who)).ToArray();
        var fresh = avoid is null ? texts : texts.Where(t => !avoid.Contains(t)).ToArray();
        if (fresh.Length == 0) fresh = texts;
        return fresh[rng.Next(fresh.Length)];
    }

    /// <summary>Every template, for the validator test.</summary>
    public static IEnumerable<(string Lang, string Key, string Text)> All()
    {
        foreach (var (k, v) in Zh) foreach (var t in v) yield return ("zh-TW", k, t);
        foreach (var (k, v) in En) foreach (var t in v) yield return ("en", k, t);
    }
}
