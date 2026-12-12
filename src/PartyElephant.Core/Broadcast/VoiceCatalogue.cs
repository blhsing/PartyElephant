using System.Text.Json;

namespace PartyElephant.Core.Broadcast;

/// <summary>One host voice from <c>voices.json</c> (plan 4.9).</summary>
public sealed record HostVoice(
    string Id, HostSeat Seat, bool IsDefault, bool Approved, string Gender,
    string LabelZh, string LabelEn, string BlurbZh, string BlurbEn,
    string DescriptionZh, string DescriptionEn,
    IReadOnlyDictionary<Delivery, string> DeliveryZh, IReadOnlyDictionary<Delivery, string> DeliveryEn)
{
    public string Label(string lang) => lang == "en" ? LabelEn : LabelZh;
    public string Blurb(string lang) => lang == "en" ? BlurbEn : BlurbZh;

    /// <summary>The text the VoiceDesign model is sent: description, a comma, then the delivery phrase of the level.</summary>
    public string Instructions(Delivery level, string lang)
    {
        var (desc, del) = lang == "en" ? (DescriptionEn, DeliveryEn) : (DescriptionZh, DeliveryZh);
        return del.TryGetValue(level, out var phrase) ? desc + (lang == "en" ? ", " : "，") + phrase : desc;
    }
}

/// <summary>
/// The catalogue of host voices: about 8 per seat, loaded from <c>voices.json</c>. Any voice may be picked for either
/// seat, the two seats may not hold the same voice, and a voice that is gone falls back to the seat's default.
/// </summary>
public sealed class VoiceCatalogue
{
    public IReadOnlyList<HostVoice> Voices { get; }
    public string DefaultPlayByPlay { get; }
    public string DefaultColour { get; }
    /// <summary>The "version" of voices.json (bumped when descriptions change; part of every cached clip key).</summary>
    public int Version { get; private init; }

    private VoiceCatalogue(List<HostVoice> voices, string pbp, string colour)
    {
        Voices = voices;
        DefaultPlayByPlay = pbp;
        DefaultColour = colour;
    }

    public static VoiceCatalogue Parse(string json)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var root = doc.RootElement;
        var list = new List<HostVoice>();
        foreach (var v in root.GetProperty("voices").EnumerateArray())
        {
            string id = v.GetProperty("id").GetString()!;
            var seat = v.GetProperty("seat").GetString() == "colour" ? HostSeat.Colour : HostSeat.PlayByPlay;
            list.Add(new HostVoice(
                id, seat,
                v.TryGetProperty("default", out var d) && d.GetBoolean(),
                !v.TryGetProperty("approved", out var ap) || ap.GetBoolean(),
                v.TryGetProperty("gender", out var g) ? g.GetString() ?? "" : "",
                Str(v, "label", "zh"), Str(v, "label", "en"), Str(v, "blurb", "zh"), Str(v, "blurb", "en"),
                Str(v, "description", "zh"), Str(v, "description", "en"),
                Levels(v, "zh"), Levels(v, "en")));
        }
        var defaults = root.GetProperty("defaults");
        string pbp = defaults.GetProperty("playByPlay").GetString()!;
        string col = defaults.GetProperty("colour").GetString()!;
        if (list.All(x => x.Id != pbp)) throw new FormatException($"default voice '{pbp}' is not in the catalogue");
        if (list.All(x => x.Id != col)) throw new FormatException($"default voice '{col}' is not in the catalogue");
        return new VoiceCatalogue(list, pbp, col) { Version = root.TryGetProperty("version", out var ver) && ver.ValueKind == JsonValueKind.Number ? ver.GetInt32() : 0 };
    }

    public static VoiceCatalogue Load(string path) => Parse(File.ReadAllText(path));

    public HostVoice? Find(string? id) => id is null ? null : Voices.FirstOrDefault(v => v.Id == id);

    public string DefaultFor(HostSeat seat) => seat == HostSeat.PlayByPlay ? DefaultPlayByPlay : DefaultColour;

    /// <summary>The voice a seat will use: its choice when it exists and the other seat does not hold it, else the seat's default.</summary>
    public HostVoice Resolve(HostSeat seat, string? chosen, string? otherSeatChoice)
    {
        var v = Find(chosen);
        if (v is null || v.Id == otherSeatChoice) v = Find(DefaultFor(seat))!;
        if (v.Id == otherSeatChoice) v = Voices.First(x => x.Id != otherSeatChoice && x.Approved);
        return v;
    }

    /// <summary>Voices shown in a seat's picker: the seat's own voices first, then the other seat's, minus the other seat's pick.</summary>
    public IReadOnlyList<HostVoice> PickerFor(HostSeat seat, string? otherSeatChoice) =>
        Voices.Where(v => v.Id != otherSeatChoice)
              .OrderByDescending(v => v.Approved).ThenBy(v => v.Seat == seat ? 0 : 1).ToList();

    private static string Str(JsonElement v, string a, string b) =>
        v.TryGetProperty(a, out var x) && x.TryGetProperty(b, out var y) ? y.GetString() ?? "" : "";

    private static Dictionary<Delivery, string> Levels(JsonElement v, string lang)
    {
        var map = new Dictionary<Delivery, string>();
        if (!v.TryGetProperty("delivery", out var d) || !d.TryGetProperty(lang, out var l)) return map;
        foreach (var level in Enum.GetValues<Delivery>())
            if (l.TryGetProperty(level.ToString().ToLowerInvariant(), out var s)) map[level] = s.GetString() ?? "";
        return map;
    }
}
