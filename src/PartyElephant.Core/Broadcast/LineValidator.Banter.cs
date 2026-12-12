using System.Text.RegularExpressions;

namespace PartyElephant.Core.Broadcast;

/// <summary>
/// The extra checks for lines a model wrote (plan 4.8), used only by the banter writer; template lines are checked by
/// <see cref="Check"/> alone. On top of the base rules a banter line must: use roster names exactly (no nicknames, no
/// invented people), name no exact date, carry only numbers the facts hold, use a claim word (win, fall, steal, ...) only
/// when an event or fact backs it, avoid appearance, age, family and mainland wording, tease about names only when the
/// host allowed it, and not repeat anything said recently.
/// </summary>
public sealed partial class LineValidator
{
    private HashSet<string> _evidence = [];
    private string _facts = "";
    private HashSet<int> _factInts = [];
    private readonly List<string> _said = [];
    private bool _nameJokes = true;

    /// <summary>The facts the writer was given (as text) and the evidence categories they support (<see cref="ClaimWords"/>).</summary>
    public void SetFacts(string factsText, IEnumerable<string> evidence)
    {
        _facts = factsText ?? "";
        _evidence = new HashSet<string>(evidence ?? [], StringComparer.Ordinal);
        _factInts = NumberWords.IntsIn(_facts);
    }

    /// <summary>What was said or written recently; a banter line too close to any of it is rejected.</summary>
    public void SetMemory(IEnumerable<string> said)
    {
        _said.Clear();
        _said.AddRange((said ?? []).Where(s => !string.IsNullOrWhiteSpace(s)));
    }

    /// <summary>"Hosts joke about names": off rejects lines that play on a name's sound or meaning.</summary>
    public void SetNameJokes(bool on) => _nameJokes = on;

    private static readonly string[] DecoysZh = ["小明", "小華", "小美", "阿強", "阿明", "大雄", "小剛", "小王", "小李", "阿香", "阿花", "選手A"];
    private static readonly string[] DecoysEn = ["John", "Mike", "Sarah", "Emma", "Tom", "Jack", "Anna", "Lucy", "David", "Mary", "Alex", "Sam", "Bob", "Lisa"];

    private static readonly Regex MainlandZh = new("牛逼|牛B|給力|靠譜|老鐵|小姐姐|小哥哥|絕絕子|內卷|視頻|質量|信息|軟件|網絡|激動人心|土豆|打call|鍵盤俠|整活|嗨皮|很燃|吃瓜|小夥伴|盤它|懂的都懂|真香|太香了|不明覺厲|奧利給", RegexOptions.Compiled);
    private static readonly Regex BodyZh = new("胖|瘦|矮|身高|個子|身材|長相|外貌|外表|長得|皮膚|頭髮|年紀|年齡|老人|老了|年輕|爸爸|媽媽|爸|媽|爺爺|奶奶|哥哥|姊姊|姐姐|弟弟|妹妹|家人|全家人|父母|孩子|種族|民族|膚色|口音|醜|美女|身體", RegexOptions.Compiled);
    private static readonly Regex UnkindZh = new("笨|蠢|爛|廢|垃圾|白痴|白癡|討厭|活該|輸家|沒用|無能|丟臉|倒楣鬼|智障|去死|閉嘴", RegexOptions.Compiled);
    private static readonly Regex BodyEn = new(@"\b(fat|skinny|ugly|bald|wrinkly|mom|mother|dad|father|grandma|grandpa|family|accent|race|skin colou?r|weight|how old|your age|wrinkles)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex UnkindEn = new(@"\b(loser|stupid|idiot|dumb|moron|pathetic|useless|worthless|hopeless|shut up|hate)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex NameJokeZh = new("名字|諧音|聽起來像|唸起來像|念起來像|同音|押韻|像.{0,6}的名字", RegexOptions.Compiled);
    private static readonly Regex NameJokeEn = new(@"\b(name sounds?|sounds like|rhymes? with|pun on|your name|their name|his name|her name)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex DateZh = new(@"[0-9一二三四五六七八九十]+月|[0-9一二三四五六七八九十]+[日號号]|星期[一二三四五六日天]|禮拜[一二三四五六日天]|週[一二三四五六日]", RegexOptions.Compiled);
    private static readonly Regex DateEn = new(@"\b(january|february|march|april|may \d|june|july|august|september|october|november|december|monday|tuesday|wednesday|thursday|friday|saturday|sunday)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex UnitNumberZh = new(@"([一二兩三四五六七八九十]+)(?=場|勝|次|天|週|周|個星期|星期|名|分|輪|局|位|人|年|月|號|日|顆|件|張|圈|秒|連|倍)", RegexOptions.Compiled);
    private static readonly Regex CjkInEn = new(@"[㐀-鿿]", RegexOptions.Compiled);

    /// <summary>The base checks plus the banter rules above.</summary>
    public ValidationResult CheckBanter(string? text)
    {
        var basic = Check(text, playByPlay: false);
        if (!basic.Ok) return basic;
        string t = text!;

        // names: exactly as written, and nobody else
        if (!_en)
        {
            foreach (var d in DecoysZh) if (t.Contains(d, StringComparison.Ordinal) && !IsKnown(d)) return new(false, $"invented name '{d}'");
            foreach (var n in _names)
                foreach (var v in NameVariants(n))
                    if (t.Contains(v, StringComparison.Ordinal) && !IsKnown(v)) return new(false, $"altered name '{v}' for '{n}'");
        }
        else
        {
            foreach (var d in DecoysEn)
                if (Regex.IsMatch(t, $@"\b{d}\b") && !IsKnown(d)) return new(false, $"invented name '{d}'");
            if (CjkInEn.IsMatch(t)) return new(false, "Chinese characters in an English line");
        }

        // no exact date (decision 25), mainland wording, appearance / age / family, unkind
        if ((_en ? DateEn : DateZh).Match(t) is { Success: true } dm) return new(false, $"exact date '{dm.Value}'");
        if (!_en && MainlandZh.Match(t) is { Success: true } mw) return new(false, $"mainland wording '{mw.Value}'");
        if ((_en ? BodyEn : BodyZh).Match(t) is { Success: true } bm) return new(false, $"not about looks, age or family: '{bm.Value}'");
        if ((_en ? UnkindEn : UnkindZh).Match(t) is { Success: true } um) return new(false, $"unkind: '{um.Value}'");
        if (!_nameJokes && (_en ? NameJokeEn : NameJokeZh).Match(t) is { Success: true } nj) return new(false, $"name joke while switched off: '{nj.Value}'");

        // numbers must come from the facts
        if (!_en)
        {
            foreach (Match m in UnitNumberZh.Matches(t))
            {
                int v = NumberWords.FromChinese(m.Groups[1].Value);
                if (v > 0 && !_factInts.Contains(v) && v > 7) return new(false, $"number {m.Value} not in the facts");
            }
        }
        else
        {
            foreach (Match m in Regex.Matches(t, @"\b\d+\b"))
                if (int.TryParse(m.Value, out int v) && !_factInts.Contains(v) && v > 7) return new(false, $"number {v} not in the facts");
        }

        // claim words need an event or fact behind them
        foreach (var (category, words) in ClaimWords.For(_en))
        {
            if (_evidence.Contains(category)) continue;
            foreach (var w in words)
                if (ClaimWords.Present(t, w, _en) && !_facts.Contains(w, StringComparison.OrdinalIgnoreCase))
                    return new(false, $"claim '{w}' not backed by an event");
        }

        // repeats
        foreach (var s in _said)
            if (Similarity.Same(t, s, _en)) return new(false, "repeats an earlier line");
        return ValidationResult.Pass;
    }

    private bool IsKnown(string word) =>
        _names.Any(n => n.Contains(word, StringComparison.Ordinal) || n.Equals(word, StringComparison.Ordinal))
        || _terms.Any(n => n.Contains(word, StringComparison.Ordinal));

    /// <summary>Nicknames and respellings a model tends to make of a Chinese name (小艾 → 阿艾, 艾艾, 小艾艾).</summary>
    internal static IEnumerable<string> NameVariants(string name)
    {
        if (name.Length < 2 || name.Any(c => c < 0x3400)) yield break;      // Chinese names only
        string[] prefixes = ["小", "阿", "大"];
        string stem = prefixes.Any(p => name.StartsWith(p, StringComparison.Ordinal)) ? name[1..] : name;
        if (name.Length == 2 && name[0] == name[1])
        {
            foreach (var p in prefixes) yield return p + name[0];
        }
        else
        {
            foreach (var p in prefixes) if (p + stem != name) yield return p + stem;
            if (stem.Length == 1) yield return stem + stem;
            yield return name + name[^1];
        }
    }
}

/// <summary>Reads numbers out of text (digits and Chinese numerals) for the "only numbers from the facts" rule.</summary>
public static class NumberWords
{
    private const string Digits = "零一二三四五六七八九十";

    public static int FromChinese(string s)
    {
        s = s.Replace("兩", "二");
        if (s == "十") return 10;
        int ten = s.IndexOf('十');
        if (ten >= 0)
        {
            string a = s[..ten], b = s[(ten + 1)..];
            int hi = a.Length == 0 ? 1 : Digits.IndexOf(a[0]);
            int lo = b.Length == 0 ? 0 : Digits.IndexOf(b[0]);
            return hi < 0 || lo < 0 ? -1 : hi * 10 + lo;
        }
        return s.Length == 1 ? Digits.IndexOf(s[0]) : -1;
    }

    public static HashSet<int> IntsIn(string text)
    {
        var set = new HashSet<int>();
        foreach (Match m in Regex.Matches(text, @"\d+")) if (int.TryParse(m.Value, out int v)) set.Add(v);
        foreach (Match m in Regex.Matches(text, @"[一二兩三四五六七八九十]+")) { int v = FromChinese(m.Value); if (v > 0) set.Add(v); }
        return set;
    }
}

/// <summary>Claim words by category (plan 4.8): a line may use them only when the facts back the category.</summary>
public static class ClaimWords
{
    public static readonly string[] Categories = ["win", "fall", "hit", "steal", "finish", "podium"];

    private static readonly (string Category, string[] Words)[] Zh =
    [
        ("win", ["贏", "奪冠", "冠軍", "獲勝", "勝利", "拿下"]),
        ("fall", ["掉下去", "掉出", "墜落", "摔", "出局", "淘汰", "撞飛", "彈飛"]),
        ("hit", ["撞到", "被撞", "擊中", "打中", "撞上"]),
        ("steal", ["偷", "搶走", "搶了", "拿走"]),
        ("finish", ["衝線", "完成了", "煎好", "通關"]),
        ("podium", ["亞軍", "季軍", "第二名", "第三名", "頒獎台"]),
    ];

    private static readonly (string Category, string[] Words)[] En =
    [
        ("win", ["won", "wins", "winner", "champion", "victory"]),
        ("fall", ["fell", "falls", "dropped out", "eliminated", "knocked out", "knocked off", "launched"]),
        ("hit", ["bumped", "smashed", "rammed", "clipped"]),
        ("steal", ["stole", "steals", "steal", "swiped", "snatched"]),
        ("finish", ["finished", "finish line", "crossed the line", "cooked all"]),
        ("podium", ["second place", "third place", "runner-up", "podium"]),
    ];

    public static IEnumerable<(string Category, string[] Words)> For(bool en) => en ? En : Zh;

    public static bool Present(string text, string word, bool en) =>
        en ? Regex.IsMatch(text, $@"\b{Regex.Escape(word)}\b", RegexOptions.IgnoreCase) : text.Contains(word, StringComparison.Ordinal);
}

/// <summary>"Is this line the same joke as one said before?": near-duplicate text, not only identical text.</summary>
public static class Similarity
{
    public static bool Same(string a, string b, bool en)
    {
        string x = Norm(a), y = Norm(b);
        if (x.Length == 0 || y.Length == 0) return false;
        if (x == y) return true;
        if (!en && x.Length >= 8 && y.Length >= 8 && (x.Contains(y, StringComparison.Ordinal) || y.Contains(x, StringComparison.Ordinal))) return true;
        var sa = en ? Words(a) : Grams(x);
        var sb = en ? Words(b) : Grams(y);
        if (sa.Count < 3 || sb.Count < 3) return false;
        int common = sa.Count(sb.Contains);
        double jaccard = common / (double)(sa.Count + sb.Count - common);
        return jaccard >= (en ? 0.6 : 0.55);
    }

    private static string Norm(string s) => Regex.Replace(s.ToLowerInvariant(), @"[\p{P}\p{S}\s]+", "");

    private static HashSet<string> Grams(string s)
    {
        var set = new HashSet<string>();
        for (int i = 0; i + 1 < s.Length; i++) set.Add(s.Substring(i, 2));
        return set;
    }

    private static HashSet<string> Words(string s) =>
        Regex.Matches(s.ToLowerInvariant(), @"[a-z']+").Select(m => m.Value).Where(w => w.Length > 2).ToHashSet();
}
