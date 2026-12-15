namespace PartyElephant.Core.Broadcast;

/// <summary>
/// Checked template lines (plan 4.8): the start, finish and every play-by-play call are too important to leave to a
/// model, so they use these with the name filled in. Also the fallback bank when no server is reachable.
/// Keys are <c>game.kind</c> or <c>*.kind</c>. Chinese lines hold no Latin letters or digits; {name} is the player, {item} the item or
/// talent of a good play (<c>play.*</c>, <see cref="PlayJudge"/>; every play kind also has lines without {item}, used when the name is unknown).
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
        ["rally.lightsOn"] = ["太陽下山，路燈都亮了！最後一圈變成夜間賽！", "燈亮了！{name}領頭衝進夜色裡！", "天黑了，最後一圈在燈光下決勝負！"],
        ["rally.finish"] = ["{name}衝過終點線了！", "{name}完賽！太精彩了！", "終點線到了，{name}跑完全程！"],
        ["rally.lastCall"] = ["有人衝過終點了！倒數開始，大家快追！", "第一名衝線！其他人還剩三十秒！"],
        ["rally.fell"] = ["{name}飛出賽道了！等小精靈接回來！", "啊！{name}掉下去了！好可惜！", "{name}衝過頭掉出去了！"],
        ["rally.santaStart"] = ["呵呵呵！聖誕老公公駕著雪橇飛過來了！", "抬頭看！馴鹿拉著雪橇從天上飛過，禮物要掉下來囉！"],
        ["rally.santaGift"] = ["{name}撿到聖誕老公公的禮物，加速衝出去！", "{name}接住天上掉下來的禮物！"],
        ["rally.hazard"] = ["{name}撞上小動物了！轉了好幾圈！", "哎呀！{name}被擋路的傢伙撞個正著！", "{name}沒躲開，在路中間打轉了！"],
        ["rally.dodge"] = ["好險！{name}從牠們旁邊鑽過去了！", "{name}一個閃身，完美躲開！", "差一點點！{name}擦身而過！"],
        ["rally.critter"] = ["注意！前面有東西要過馬路了！", "小心！路上的傢伙們要出動了！", "{name}前面有狀況，快看路！"],
        ["rally.roar"] = ["吼！雪怪站起來了，雪崩要來了！", "雪怪在大吼！{name}快閃開那片雪！"],
        ["rally.itemHit"] = ["{name}被道具打中，原地轉圈圈！", "砰！{name}中招了！", "{name}被打個正著，速度掉下來了！"],
        ["rally.itemUse"] = ["{name}出招了！大絕招來囉！", "{name}放出秘密武器！"],
        ["rally.owlDive"] = ["雪鴞俯衝！領先的{name}被擊中了！", "小心頭上！雪鴞一口氣撲向{name}！"],
        ["rally.swap"] = ["交換禮物！{name}瞬間換到別的位置！", "{name}用交換禮物，名次大洗牌！"],
        ["rally.block"] = ["{name}的護盾擋下來了！", "擋住了！{name}毫髮無傷！"],
        ["rally.switch"] = ["{name}用了大風吹，一眨眼就換到前面去了！", "咻！{name}跟前面的車交換位置！"],
        ["rally.tow"] = ["{name}丟出拖鉤，勾住前面的車！", "{name}勾住對手，準備彈射超車！"],
        ["rally.shove"] = ["{name}被糖果衝刺撞到一邊去了！", "砰！{name}被撞開了！"],
        ["rally.idle"] = ["小提醒：轉彎時同時按油門和煞車，就會漂移喔！", "漂移放開的時候會加速，記得抓時機！", "別貼著邊邊跑，掉下去會浪費好幾秒！"],

        ["pop.start"] = ["叮噹爆爆樂開打！守好你的三顆氣球！", "氣球大戰開始！戳破別人，保護自己！"],
        ["pop.pop"] = ["{name}的氣球被戳破一顆！", "啪！{name}少了一顆氣球！", "{name}挨了一下，氣球破掉了！"],
        ["pop.steal"] = ["{name}搶走了別人的氣球！", "漂亮！{name}一撞就把氣球搶過來！"],
        ["pop.elim"] = ["{name}的氣球全破了，淘汰！", "{name}出局了！變成發條小怪獸去報仇！", "再見啦{name}！最後一顆也破了！"],
        ["pop.fall"] = ["{name}掉下平台了！氣球也破了一顆！", "啊！{name}摔出去了！", "{name}踩空掉下去，小精靈把他接回來！"],
        ["pop.zone"] = ["熱可可漲上來了！大家往中間靠！", "外圈要被淹沒了，快往裡面跑！"],
        ["pop.shake"] = ["暴風雪捲進場了！大家抓穩！", "雪龍捲來了！一切都在飄！"],
        ["pop.gremlin"] = ["{name}變成發條小怪獸，專門來找麻煩！", "小怪獸{name}出動了！大家小心！"],
        ["pop.reflect"] = ["{name}的鏡子星星把攻擊彈回去了！", "反彈！{name}原封不動奉還！"],
        ["pop.bang"] = ["禮物炸彈爆炸了！", "轟！{name}的禮物炸彈開花了！"],
        ["pop.santaStart"] = ["呵呵呵！聖誕老公公飛過雪花球，禮物撒下來了！", "馴鹿雪橇來了！快去搶天上掉下來的禮物！"],
        ["pop.santaGift"] = ["{name}搶到聖誕老公公的禮物！", "{name}撿走一份天降禮物！"],
        ["pop.snowHit"] = ["好球！一顆雪球從意想不到的角度打中{name}！", "{name}被一記花式雪球打破氣球了！"],
        ["pop.idle"] = ["小提醒：從上面跳下去踩人，也能搶氣球喔！", "只剩一顆氣球的時候，躲起來撿道具箱！", "掉進外圈的熱可可會被扣氣球，往中間靠！"],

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
        // good use of items and talents (PlayJudge): the play-by-play call names the player and the item; the colour host may review it; a waste is teased lightly
        ["*.play.far"] = ["{name}的{item}從老遠丟過來，正中目標！", "超遠距離！{name}這發{item}神準！", "{name}隔著半個雪花球，{item}直接命中！", "哇！{name}遠遠一發{item}，打中了！", "{name}超遠距離狙擊成功！準到不行！"],
        ["*.play.leader"] = ["{name}的{item}直接打中第一名！", "瞄準龍頭！{name}這發{item}打得好！", "{name}專挑老大下手，{item}命中！", "第一名也躲不掉！{name}出手命中！"],
        ["*.play.finish"] = ["{name}一發{item}，戳破最後一顆氣球！", "收尾！{name}用{item}送對手出局！", "{name}的{item}補上最後一擊！", "最後一顆也破了！{name}漂亮收掉！"],
        ["*.play.multi"] = ["一石二鳥！{name}的{item}一次爆好幾顆！", "{name}的{item}連中好幾個，賺翻了！", "{name}一次戳破好幾顆！氣球啪啪啪！", "全中！{name}這個{item}太划算了！"],
        ["*.play.save"] = ["{name}的{item}剛好擋下來！好險！", "時機超準！{name}一開{item}就擋掉攻擊！", "差一點點！{name}用{item}及時保住氣球！", "{name}擋下來了！反應超快！"],
        ["*.play.reflect"] = ["{name}的{item}把攻擊原封不動彈回去！", "反彈成功！{name}讓對手自己吃下去！", "{name}借力使力，彈回去打中了！", "鏡子一照，{name}把攻擊還給你！"],
        ["*.play.talent"] = ["{name}的{item}用得太漂亮，馬上有收穫！", "{name}一開{item}就得手！", "好時機！{name}的{item}立刻見效！", "{name}的絕招一出，馬上就賺到！"],
        ["*.play.ram"] = ["{name}開了{item}直接撞過去，搶到氣球！", "{name}的{item}衝刺一撞，氣球到手！", "加速撞人！{name}一口氣搶過來！"],
        ["*.play.escape"] = ["{name}一開{item}就甩掉追兵！", "追不到啦！{name}靠{item}溜走了！", "{name}腳底抹油，{item}一開就跑遠了！", "漂亮脫身！{name}把後面的人甩開了！"],
        ["*.play.waste"] = ["{name}的{item}飛去哪了？寄給聖誕老公公喔？", "{name}這發{item}，只有空氣受傷。", "沒關係啦{name}，就當放煙火慶祝！", "{name}，下次瞄準一點，禮物才送得到！", "{name}的{item}打到雪花，雪人也嚇一跳！"],
        ["*.review.play.far"] = ["這個距離還打得中，手感真的燙。", "出手前先看準路線，難怪丟得這麼準。", "距離這麼遠，對手根本沒想到。"],
        ["*.review.play.leader"] = ["打第一名最划算，排名馬上洗牌。", "專挑老大下手，這個戰術很聰明。", "龍頭被打，後面的人都在偷笑。"],
        ["*.review.play.finish"] = ["最後一顆最難打，他一發就收掉。", "看準對手只剩一顆才出手，很冷靜。", "收尾收得乾淨俐落。"],
        ["*.review.play.multi"] = ["大家擠在一起，就是道具最好的目標。", "一個道具賺好幾顆，這筆生意太划算。", "人多的地方丟下去，準沒錯。"],
        ["*.review.play.save"] = ["晚一秒就來不及了，反應真快。", "等攻擊來了才出手，這個判斷很老練。", "防守也是一門學問，這下學到了。"],
        ["*.review.play.reflect"] = ["對手大概還搞不清楚發生什麼事。", "反彈的時機抓得剛剛好，太高明了。", "自己丟出去的自己吃回來，好尷尬。"],
        ["*.review.play.talent"] = ["絕招不是亂開，要等對的時機。", "這個絕招配這個時機，剛剛好。", "算準了才出手，這次用得很值得。"],
        ["*.review.play.ram"] = ["加速撞人最直接，氣球就這樣搶來了。", "看準對手才加速，不是亂衝。"],
        ["*.review.play.escape"] = ["被追的時候加速最有用，聰明。", "追的人只能在後面乾瞪眼了。", "逃得好，保住氣球比什麼都重要。"],
        // a busy stretch summed up in one line (the routine events are not called one by one)
        ["rally.summary"] = ["後面的車陣好熱鬧，一直有人在換位置！", "道具滿天飛，整條賽道都在打雪仗！", "大家你來我往，每個彎都有人在拚！"],
        ["pop.summary"] = ["雪花球裡亂成一團，氣球一顆接一顆破！", "到處都在撞來撞去，大家都殺紅眼了！", "道具滿場飛，誰都不安全！"],
        ["*.summary"] = ["場上亂成一團，大家都在互相找麻煩！", "好熱鬧，每個人都拚得好認真！", "你來我往，誰都不讓誰！"],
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
        ["rally.lightsOn"] = ["The sun is down and the lamps are on, the final lap is a night race!", "Lights on! {name} leads the way into the dark!", "Night falls on the track, it's the final lap under the lights!"],
        ["rally.finish"] = ["{name} crosses the finish line!", "{name} is home! What a race!", "The flag falls for {name}!"],
        ["rally.lastCall"] = ["Someone is over the line! The countdown is on, chase!", "First across! Everyone else has thirty seconds!"],
        ["rally.fell"] = ["{name} flies off the track! The elves are coming!", "Oh! {name} has fallen off! So close!", "{name} overcooks it and drops off the edge!"],
        ["rally.santaStart"] = ["Ho ho ho! Santa's sleigh is flying over the track!", "Look up! The reindeer are pulling Santa across the sky, and the presents are coming down!"],
        ["rally.santaGift"] = ["{name} grabs one of Santa's presents and rockets away!", "{name} catches a present straight from the sky!"],
        ["rally.hazard"] = ["{name} runs into the locals and spins out!", "Oops! {name} gets bowled over in the middle of the road!", "{name} couldn't dodge that one and goes round and round!"],
        ["rally.dodge"] = ["Close one! {name} slips right past them!", "{name} jinks round it, a perfect dodge!", "Inches to spare! {name} squeezes by!"],
        ["rally.critter"] = ["Heads up! Something is about to cross the road!", "Careful, the locals are on the move!", "Watch the road ahead, {name}!"],
        ["rally.roar"] = ["ROAR! The yeti is up, and here comes the snow!", "The yeti roars! {name}, keep out of that snow slide!"],
        ["rally.itemHit"] = ["{name} gets hit and spins out!", "Bang! {name} takes an item!", "Direct hit on {name}, the speed is gone!"],
        ["rally.itemUse"] = ["{name} unleashes a big one!", "{name} fires off the secret weapon!"],
        ["rally.owlDive"] = ["The Snow Owl dives! The leader {name} is hit!", "Look out above! The owl swoops onto {name}!"],
        ["rally.swap"] = ["Gift Swap! {name} trades places in a flash!", "{name} swaps a gift and the order is shuffled!"],
        ["rally.block"] = ["{name}'s shield takes it!", "Blocked! {name} is untouched!"],
        ["rally.switch"] = ["{name} pulls a Switcheroo and swaps into the place ahead!", "Whoosh! {name} trades places with the kart in front!"],
        ["rally.tow"] = ["{name} throws the Tow Hook and catches the kart ahead!", "{name} hooks a rival, the slingshot is coming!"],
        ["rally.shove"] = ["{name} gets knocked aside by a Sugar Rush!", "Bang! {name} is shoved out of the way!"],
        ["rally.idle"] = ["Tip: hold gas and brake while turning to drift!", "Let go of a drift to get a boost, so time it well!", "Keep off the edges, a fall costs you seconds!"],

        ["pop.start"] = ["Jingle Pop is on! Guard your three balloons!", "Balloon battle begins! Pop theirs, protect yours!"],
        ["pop.pop"] = ["{name} loses a balloon!", "Pop! {name} is down a balloon!", "{name} takes a hit and a balloon bursts!"],
        ["pop.steal"] = ["{name} steals a balloon!", "Lovely! {name} rams in and takes one!"],
        ["pop.elim"] = ["{name} is out of balloons!", "{name} is knocked out and comes back as a clockwork gremlin!", "Goodbye {name}! That was the last one!"],
        ["pop.fall"] = ["{name} drops off the platform and loses a balloon!", "Oh! {name} tumbles off the edge!", "{name} misses the ground and the elves carry them back!"],
        ["pop.zone"] = ["The hot cocoa is rising! Everybody toward the middle!", "The outer ring is flooding, run inwards!"],
        ["pop.shake"] = ["A blizzard whirlwind sweeps in, hold on!", "Snow devil over the arena, everything floats!"],
        ["pop.gremlin"] = ["{name} is a clockwork gremlin now, looking for trouble!", "Gremlin {name} is on the loose, watch out!"],
        ["pop.reflect"] = ["{name} bounces the attack straight back with a mirror star!", "Reflected! {name} sends it right back!"],
        ["pop.bang"] = ["The present bomb goes off!", "Boom! {name}'s present bomb blows!"],
        ["pop.santaStart"] = ["Ho ho ho! Santa flies over the snow globe and the presents rain down!", "Here comes the reindeer sleigh! Grab the presents falling from the sky!"],
        ["pop.santaGift"] = ["{name} snaps up one of Santa's presents!", "{name} picks up a present from the sky!"],
        ["pop.snowHit"] = ["What a throw! A trick snowball catches {name}!", "{name} never saw that snowball coming!"],
        ["pop.idle"] = ["Tip: land on top of a rival to steal a balloon!", "Down to one balloon? Hide and grab an item box!", "The cocoa in the outer ring costs balloons, stay inside!"],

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
        ["*.play.far"] = ["{name} lands the {item} from way downtown!", "What a shot! {name}'s {item} from distance!", "{name} picks them off from across the globe with the {item}!", "Long range, dead on target! Brilliant from {name}!"],
        ["*.play.leader"] = ["{name} hits the leader with the {item}!", "Straight at the top! {name}'s {item} connects!", "{name} takes aim at first place, and the {item} lands!", "Nobody is safe up front! {name} tags the leader!"],
        ["*.play.finish"] = ["{name} pops the last balloon with the {item}!", "That's the finisher! {name}'s {item} knocks them out!", "{name} seals it with the {item}!", "Last balloon gone! {name} finishes the job!"],
        ["*.play.multi"] = ["Two for one! {name}'s {item} pops a whole bunch!", "{name} catches a crowd with the {item}!", "Pop, pop, pop! {name} hits several at once!", "What a haul! {name}'s {item} takes out a cluster!"],
        ["*.play.save"] = ["{name}'s {item} goes up just in time!", "Saved! {name} blocks it with the {item}!", "Perfect timing! The {item} saves {name}'s balloons!", "Blocked! {name} saw that one coming!"],
        ["*.play.reflect"] = ["{name}'s {item} sends it straight back!", "Return to sender! {name} bounces it with the {item}!", "{name} turns the attack around, beautiful!", "Reflected! A taste of their own medicine from {name}!"],
        ["*.play.talent"] = ["{name} uses {item} and it pays off right away!", "Great call! {name}'s {item} does the trick!", "{name} fires off {item} and cashes in!", "{name}'s talent comes good at once!"],
        ["*.play.ram"] = ["{name} hits the {item} and rams a balloon away!", "Boost and bash! {name}'s {item} grabs a balloon!", "{name} charges in and snatches one!"],
        ["*.play.escape"] = ["{name} hits the {item} and leaves the chaser behind!", "Catch me if you can! {name} escapes with the {item}!", "{name} slips away with the {item}, so long!", "Clean getaway! {name} shakes off the pursuit!"],
        ["*.play.waste"] = ["Where did {name}'s {item} go? Special delivery to the North Pole.", "{name}'s {item} only hit thin air. The air is fine, thanks.", "Don't worry {name}, call it a festive warning shot.", "{name}, aim a little closer, those presents need delivering!", "{name}'s {item} hit a snowflake. The snowman is shaken."],
        ["*.review.play.far"] = ["From that distance? That's a proper throwing arm.", "Lined it up early, and the range did not matter.", "The target never expected it from that far out."],
        ["*.review.play.leader"] = ["Hitting the leader is the smartest shot there is.", "Shake up the top, and everyone else gains.", "The leader's balloons are the prize, and they know it."],
        ["*.review.play.finish"] = ["Saved it for the last balloon, ice cool.", "Waited for the right moment and closed it out.", "A clean finish, no hesitation at all."],
        ["*.review.play.multi"] = ["Never bunch up when items are flying around.", "One item, several balloons, that's good business.", "Aim for the crowd and something always pops."],
        ["*.review.play.save"] = ["A second later and that balloon was gone.", "Waited for the attack, then defended, very calm.", "Defence wins games, and that was textbook."],
        ["*.review.play.reflect"] = ["The thrower is still wondering what just happened.", "Perfect timing on the bounce back.", "Throw it at a mirror and that's what you get."],
        ["*.review.play.talent"] = ["Talents are all about timing, and that was spot on.", "Right talent, right moment.", "Saved it for the right chance, and it paid off."],
        ["*.review.play.ram"] = ["Boost straight into them, the simplest plan works.", "Picked the target first, then hit the gas."],
        ["*.review.play.escape"] = ["Using it to get away was the smart move.", "The chaser is left in a cloud of snow.", "Keeping your balloons is half the game."],
        ["rally.summary"] = ["It's busy back in the pack, places changing all the time!", "Items flying everywhere, it's a snowball fight out there!", "Every corner has a battle going on!"],
        ["pop.summary"] = ["It's chaos in the snow globe, balloons going pop pop pop!", "Bumping everywhere, nobody is holding back!", "Items all over the arena, nobody is safe!"],
        ["*.summary"] = ["It's all kicking off out there!", "So much going on, everyone is giving it everything!", "Back and forth, nobody is giving an inch!"],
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
