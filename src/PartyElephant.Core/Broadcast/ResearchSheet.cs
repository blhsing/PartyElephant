using System.Globalization;
using System.Text.RegularExpressions;

namespace PartyElephant.Core.Broadcast;

/// <summary>Topic keys of research facts. The live topics are light and seasonal (plan 4.7 item 5).</summary>
public static class ResearchTopics
{
    public const string Christmas = "christmas", Season = "season", Local = "local", Weather = "weather", Trivia = "trivia", Evergreen = "evergreen";
    public static readonly string[] Live = [Christmas, Season, Local, Weather, Trivia];
    public static string Clean(string? t) => t is not null && Live.Contains(t.Trim().ToLowerInvariant()) ? t.Trim().ToLowerInvariant() : Trivia;
}

/// <summary>
/// One short fact of the research sheet. A live fact carries the page it came from and the day it was fetched; an evergreen
/// fact (shipped with the game) has no source and the topic <see cref="ResearchTopics.Evergreen"/>.
/// <paramref name="SourceDate"/> is the date text the source gave (often an event's date range), kept for the stale check.
/// </summary>
public sealed record ResearchFact(string Text, string? SourceUrl, string Topic, DateTimeOffset Fetched, string? SourceDate = null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsLive => SourceUrl is not null;
}

public enum SheetOrigin { Evergreen, Live }

/// <summary>
/// The research sheet (layer C): <see cref="Facts"/> are the verified sourced facts for the host's city and the season (empty for an
/// evergreen-only sheet; the shipped evergreen trivia lives in <see cref="EvergreenBank"/>). The season and the days to
/// Christmas are not stored: they are worked out from the clock when the sheet is used.
/// </summary>
public sealed record ResearchSheet(string Lang, string? City, SheetOrigin Origin, IReadOnlyList<ResearchFact> Facts, DateTimeOffset UpdatedAt, DateTimeOffset ExpiresAt)
{
    public static ResearchSheet EvergreenOnly(string lang, string? city, DateTimeOffset now) =>
        new(lang, city, SheetOrigin.Evergreen, [], now, now);

    public bool IsLive => Origin == SheetOrigin.Live && Facts.Count > 0;
    public bool Expired(DateTimeOffset now) => now >= ExpiresAt;

    /// <summary>"winter", "冬天": the season of the date, never the date itself (decision 25).</summary>
    public static string SeasonName(DateTimeOffset now, string lang)
    {
        bool en = lang == "en";
        return now.Month switch
        {
            12 or 1 or 2 => en ? "winter" : "冬天",
            3 or 4 or 5 => en ? "spring" : "春天",
            6 or 7 or 8 => en ? "summer" : "夏天",
            _ => en ? "autumn" : "秋天",
        };
    }
}

/// <summary>Why a candidate fact was dropped, or a step of the research failed (the Detail of the status; never a provider's text).</summary>
public enum ResearchFailure { None, Off, NoCity, Unsafe, NoModel, Model, BadReply, TooFew, NotVerified }

/// <summary>
/// The tone filter and the plain checks of plan 4.7 item 5: a fact is dropped when it is about deaths, disasters, crime, politics,
/// illness or war, when it is hearsay, when its source is not a real https page, or when it is the wrong length or (zh-TW) has
/// Latin letters the voice would spell out. The research prompt asks for the same, but the code does not trust the model.
/// </summary>
public static class ToneFilter
{
    private static readonly string[] BlockedZh =
    [
        "死亡", "身亡", "喪生", "過世", "逝世", "病逝", "死者", "遺體", "命案", "兇手", "凶手", "殺人", "犯罪", "詐騙", "詐欺", "搶劫", "竊盜", "毒品", "吸毒", "槍擊", "逮捕", "起訴", "判刑", "判決",
        "警方", "地震", "海嘯", "颱風", "豪雨", "淹水", "水災", "土石流", "火災", "火警", "爆炸", "車禍", "事故", "災害", "災情", "災難", "傷亡", "受傷", "墜落", "溺水",
        "政治", "選舉", "投票", "候選人", "政黨", "國民黨", "民進黨", "民眾黨", "總統", "立委", "議員", "市長", "縣長", "抗議", "示威", "罷免", "公投", "戰爭", "軍事", "飛彈", "衝突", "恐攻",
        "疫情", "疫苗", "確診", "病毒", "流感", "感染", "癌", "疾病", "生病", "醫院", "住院", "憂鬱", "自殺", "霸凌", "性侵", "騷擾", "爭議", "醜聞", "罷工", "裁員", "倒閉", "特報", "警報", "停電",
    ];

    private static readonly string[] HearsayZh = ["據傳", "傳聞", "聽說", "疑似", "據說", "未證實", "網傳", "有人說", "謠傳", "尚未確定", "待確認"];

    private static readonly Regex BlockedEn = new(
        @"\b(dead|death|deaths|die|dies|died|dying|killed|killing|murder\w*|crime|criminal|police|arrest\w*|scam\w*|fraud|theft|robbery|shooting|earthquake|tsunami|typhoon|hurricane|flood\w*|wildfire|explosion|accident|tragedy|tragic|disaster\w*|injur\w+|election\w*|vote|votes|voting|candidate\w*|politic\w*|president\w*|senator|protest\w*|riot\w*|war|wars|military|missile\w*|attack\w*|epidemic|pandemic|virus|flu|covid|cancer|disease\w*|illness\w*|sick|hospital\w*|suicide|bullying|scandal|strike|layoffs?|bankrupt\w*|blackout|warning|alert)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex HearsayEn = new(@"\b(rumou?rs?|rumou?red|allegedly|reportedly|unconfirmed|supposedly|might be|may be)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Latin = new(@"[A-Za-z]", RegexOptions.Compiled);
    /// <summary>"Today", "tomorrow", "tonight": true when the sheet was fetched, wrong a few hours later (the sheet is cached for eight hours).</summary>
    private static readonly Regex RelativeDay = new(@"今天|明天|昨天|今晚|明晚|昨晚|今日|明日|\b(today|tomorrow|yesterday|tonight)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    /// <summary>A month, a day of the month or a weekday: the hosts never recite dates (decision 25), and the validator would reject the line.</summary>
    private static readonly Regex ExactDate = new(
        @"[0-9一二三四五六七八九十]+月|[0-9一二三四五六七八九十]+[日號号]|星期[一二三四五六日天]|禮拜[一二三四五六日天]|週[一二三四五六日]|\b(january|february|march|april|may \d|june|july|august|september|october|november|december|monday|tuesday|wednesday|thursday|friday|saturday|sunday)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>True when the text is about something the hosts must not bring up (death, disaster, crime, politics, illness, war, scandal).</summary>
    public static bool IsHeavy(string text, string lang)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        if (lang == "en") return BlockedEn.IsMatch(text);
        foreach (var w in BlockedZh) if (text.Contains(w, StringComparison.Ordinal)) return true;
        return BlockedEn.IsMatch(text);         // English words inside a Chinese text count as well
    }

    public static bool IsHearsay(string text, string lang) =>
        HearsayZh.Any(w => text.Contains(w, StringComparison.Ordinal)) || (lang == "en" && HearsayEn.IsMatch(text));

    /// <summary>A real, public https address (no password, no bare IP or local name).</summary>
    public static bool IsPublicHttps(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u)) return false;
        if (u.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(u.UserInfo) || !u.Host.Contains('.')) return false;
        return !System.Net.IPAddress.TryParse(u.Host, out _) && !u.Host.EndsWith(".local", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The reason a candidate fact must be dropped, or null when it passes every check (the verification pass comes after).</summary>
    public static string? Reject(ResearchFact f, string lang, DateTimeOffset now)
    {
        bool en = lang == "en";
        string t = f.Text?.Trim() ?? "";
        if (t.Length == 0) return "empty";
        if (en ? (t.Length < 15 || t.Length > 220) : (t.Length < 6 || t.Length > 70)) return "length";
        if (!IsPublicHttps(f.SourceUrl)) return "no source";
        if (IsHeavy(t, lang) || IsHeavy(f.SourceDate ?? "", lang)) return "tone";
        if (IsHearsay(t, lang)) return "unverifiable";
        if (!en && Latin.IsMatch(t)) return "latin letters";
        if (ExactDate.IsMatch(t)) return "exact date";
        if (RelativeDay.IsMatch(t)) return "relative day";
        if (StaleDate.IsStale(f.SourceDate, now)) return "stale";
        return null;
    }
}

/// <summary>The stale check on the date text a source gave: an event that has ended is not news ("2026/12/3～12/6" on December 10).</summary>
public static class StaleDate
{
    private static readonly Regex Full = new(@"(?<![\d])(\d{4})\s*[/\-.年]\s*(\d{1,2})\s*[/\-.月]\s*(\d{1,2})", RegexOptions.Compiled);
    private static readonly Regex Tail = new(@"\G\s*日?\s*[~～〜–—\-至到]\s*(?:(\d{4})\s*[/\-.年]\s*)?(\d{1,2})\s*[/.\-月]\s*(\d{1,2})(?![\d/])", RegexOptions.Compiled);

    /// <summary>The last date named in the text (the end of a range), or null when it names none.</summary>
    public static DateTime? LastDate(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        DateTime? last = null;
        foreach (Match m in Full.Matches(text))
        {
            if (!TryDate(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture), out var start)) continue;
            var d = start;
            var t = Tail.Match(text, m.Index + m.Length);
            if (t.Success && t.Index == m.Index + m.Length)
            {
                int year = t.Groups[1].Success ? int.Parse(t.Groups[1].Value, CultureInfo.InvariantCulture) : start.Year;
                int mo = int.Parse(t.Groups[2].Value, CultureInfo.InvariantCulture), da = int.Parse(t.Groups[3].Value, CultureInfo.InvariantCulture);
                if (!t.Groups[1].Success && mo < start.Month) year++;
                if (TryDate(year, mo, da, out var end) && end >= start) d = end;
            }
            if (last is null || d > last) last = d;
        }
        return last;
    }

    private static bool TryDate(int y, int m, int d, out DateTime date)
    {
        date = default;
        if (y < 2000 || y > 2100 || m is < 1 or > 12 || d is < 1 or > 31) return false;
        try { date = new DateTime(y, m, d); return true; } catch (ArgumentOutOfRangeException) { return false; }
    }

    public static bool IsStale(string? dateText, DateTimeOffset now) => LastDate(dateText) is { } d && d.Date < now.Date;
}

/// <summary>
/// Digits spelled out in Chinese characters (the voice reads digits badly, and the validator rejects them in zh-TW lines):
/// 12月3日 → 十二月三日, 2026年 → 二〇二六年, 7.6天 → 七點六天, 80處 → 八十處.
/// </summary>
public static class ChineseDigits
{
    private const string D = "〇一二三四五六七八九";
    private static readonly Regex Number = new(@"\d[\d,]*(?:\.\d+)?", RegexOptions.Compiled);

    public static string Spell(string text) => Number.Replace(text, m =>
    {
        string s = m.Value.Replace(",", "");
        int dot = s.IndexOf('.');
        if (dot > 0)
        {
            string ip = s[..dot], fp = s[(dot + 1)..];
            return Whole(ip, followedByYear: false) + "點" + string.Concat(fp.Select(c => D[c - '0']));
        }
        bool year = s.Length == 4 && m.Index + m.Length < text.Length && text[m.Index + m.Length] == '年';
        string spelled = Whole(s, year);
        // "兩" before a counter: 2天 → 兩天
        if (s == "2" && m.Index + m.Length < text.Length && "天個位場人週年次度公分間處座棟組檔盞".Contains(text[m.Index + m.Length])) return "兩";
        return spelled;
    });

    private static string Whole(string s, bool followedByYear)
    {
        if (followedByYear || s.Length > 8 || (s.Length > 1 && s[0] == '0')) return string.Concat(s.Select(c => D[c - '0']));
        long n = long.Parse(s, CultureInfo.InvariantCulture);
        return Big(n);
    }

    private static string Big(long n)
    {
        if (n == 0) return "〇";
        if (n < 1000) return ChineseNumber.From((int)n);
        if (n < 10000)
        {
            int th = (int)(n / 1000), r = (int)(n % 1000);
            return D[th] + "千" + (r == 0 ? "" : r < 100 ? "零" + ChineseNumber.From(r) : ChineseNumber.From(r));
        }
        long w = n / 10000, rest = n % 10000;
        return Big(w) + "萬" + (rest == 0 ? "" : rest < 1000 ? "零" + Big(rest) : Big(rest));
    }
}
