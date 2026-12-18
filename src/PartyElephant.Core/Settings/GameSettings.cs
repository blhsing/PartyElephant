using System.Security.Cryptography;
using PartyElephant.Core.Contracts;

namespace PartyElephant.Core;

/// <summary>
/// Every host setting (PLAN §3). Persisted as settings.json on every change and carried in saves.
/// Plain record: serialize with <see cref="CoreJson.Options"/>.
/// </summary>
public sealed record GameSettings
{
    // ---- game ----
    /// <summary>Minigame ids to play (subset of MinigameRegistry ids). Never empty.</summary>
    public string[] Minigames { get; init; } = [.. MinigameRegistry.All];
    public int Rounds { get; init; } = 8;
    /// <summary>Optional time limit in minutes of play (paused time does not count). Null = none.</summary>
    public int? TimeLimitMinutes { get; init; }
    public TimeLimitMode TimeLimitMode { get; init; } = TimeLimitMode.Finish;
    /// <summary>Jingle Rally (id "rally"): laps of the race, 1..5. Takes effect once the minigame is in <see cref="Minigames"/>.</summary>
    public int RallyLaps { get; init; } = 3;
    /// <summary>Jingle Rally track id (RallyTracks.Ids): "santa-workshop-run" (default) or "toyland-circuit". Unknown ids fall back to the default.</summary>
    public string RallyTrack { get; init; } = "santa-workshop-run";
    /// <summary>Jingle Rally on the TV: with 1 to 4 human players show their chase cameras in a split screen (true, default); false = always the
    /// broadcast director camera. Bots are never split. More than 4 humans always get the broadcast.</summary>
    public bool RallySplitScreen { get; init; } = true;
    /// <summary>Jingle Rally's time of day: Random (default: Day, Sunset run or Night with equal odds from the race seed), Day, Sunset (the light
    /// follows the race into the night) or Night. The mirrored track stays its own 50/50 pick.</summary>
    public RallyTimeOfDay RallyTimeOfDay { get; init; } = RallyTimeOfDay.Random;
    /// <summary>Jingle Pop (id "pop"): minutes of the match, 2..5 (the time limit is minutes x 60 s; default 3.5 min is the arena own 210 s via 0).</summary>
    public int PopMinutes { get; init; } = 0;
    /// <summary>Jingle Pop arena id (PopArenas.Ids): "snow-globe" (default).</summary>
    public string PopArena { get; init; } = "snow-globe";
    public bool WhiteElephant { get; init; } = true;
    public int StealLimit { get; init; } = 2;
    public StealLimitScope StealLimitScope { get; init; } = StealLimitScope.PerOwner;
    /// <summary>White elephant jump-in countdown before each fresh turn, in seconds (0 = off).</summary>
    public int JumpInSeconds { get; init; } = 5;
    /// <summary>Santa's Bonus Sack: extra gifts (e.g. from the boss) given away by weighted draw during the
    /// white elephant exchange, on top of the exchanged gifts. 0 = off (default). One per player at most;
    /// the odds favour worse-ranked players and cheaper current gifts. Host menu setting.</summary>
    public int BonusGifts { get; init; }
    /// <summary>How bonus gifts are given away (BonusModes): "weighted" (default) draws during the exchange
    /// with odds favouring worse rank / cheaper gift; "lowest" waits until the exchange ends, then the
    /// holders of the cheapest exchanged gifts (AI estimate) take them in order, cheapest first.
    /// Host menu setting.</summary>
    public string BonusMode { get; init; } = BonusModes.Weighted;
    /// <summary>White elephant: AI price estimates of the unwrapped gifts on the TV and the phones (on by default; docs/GIFT_PRICE_PLAN.md).</summary>
    public bool GiftPrices { get; init; } = true;
    /// <summary>Codex model of the price lookups (this laptop's preference).</summary>
    public string GiftPriceModel { get; init; } = DefaultGiftPriceModel;
    /// <summary>Reasoning effort of the price lookups: minimal, low, medium, high.</summary>
    public string GiftPriceEffort { get; init; } = DefaultGiftPriceEffort;
    public const string DefaultGiftPriceModel = "gpt-6.1-terra"; // docs/GIFT_PRICE_BENCHMARK.md: the only setting that passed (luna low / medium timed out)
    public const string DefaultGiftPriceEffort = "low";
    /// <summary>Total number of players bots fill up to (off when null; at most 36). PLAN §3 "Bots".</summary>
    public int? TotalPlayers { get; init; }
    /// <summary>Global bot skill (each bot may override it).</summary>
    public BotSkill BotSkill { get; init; } = BotSkill.Normal;

    // ---- language / audio (TV) ----
    /// <summary>"zh-TW" or "en".</summary>
    public string Language { get; init; } = DefaultLanguage();
    /// <summary>Floating player labels above avatars and karts in the minigames (TV and phones): the name alone (default) or the badge plus the name.</summary>
    public LabelStyle LabelStyle { get; init; } = LabelStyle.Name;
    public bool MusicOn { get; init; } = true;
    /// <summary>0..1</summary>
    public double MusicVolume { get; init; } = 0.8;
    public bool SfxOn { get; init; } = true;
    /// <summary>0..1</summary>
    public double SfxVolume { get; init; } = 0.8;
    /// <summary>Live commentary (hosts speaking, crowd noise) on/off. The commentary itself is built later; the switch exists first.</summary>
    public bool CommentaryOn { get; init; } = true;
    /// <summary>0..1</summary>
    /// <summary>Hosts' voices, 0..1</summary>
    public double CommentaryVolume { get; init; } = 0.8;
    /// <summary>Crowd noise (cheers, boos, laughs) of the live commentary, 0..1; 0 = no crowd. Muted too when <see cref="CommentaryOn"/> is off.</summary>
    public double CrowdVolume { get; init; } = 0.8;
    /// <summary>While a host speaks, the music and the sound effects step back so the voice is clear (default on).</summary>
    public bool DuckUnderHosts { get; init; } = true;
    /// <summary>Voice of the play-by-play host: an id from game/data/voices.json (an unknown id falls back to the seat's default).</summary>
    public string HostVoicePlayByPlay { get; init; } = "pbp_hotblood";
    /// <summary>Voice of the colour host (the second voice).</summary>
    public string HostVoiceColour { get; init; } = "col_cheery";
    /// <summary>Address of the broadcast speech service on the LAN (for example "http://aiml03:8700"); empty = none, so the hosts use the shipped lines.</summary>
    public string? BroadcastUrl { get; init; }

    // ---- party setup (plan 4.7 item 6): remembered between parties, edited in the host menu ----
    /// <summary>City the hosts may name in greetings and seasonal chat, and the research search place. Never defaulted: empty = the hosts do not mention a place.</summary>
    public string? PartyCity { get; init; }
    /// <summary>Group, company, school or family name the hosts greet by (optional; empty = "everyone").</summary>
    public string? PartyGroup { get; init; }
    /// <summary>How the speech model should read the group name when the written form is misread (spoken instead of the name; the caption keeps the name).</summary>
    public string? PartyGroupSpelling { get; init; }
    /// <summary>Hosts may make gentle jokes about names (puns, rhymes, compliments, playful predictions); off = none.</summary>
    public bool NameJokes { get; init; } = true;
    /// <summary>The first-time party-setup step was answered (or skipped); it is not shown again unprompted.</summary>
    public bool PartySetupDone { get; init; }

    // ---- network ----
    public string HotspotName { get; init; } = "PartyElephant";
    public string HotspotPassword { get; init; } = RandomPassword();
    /// <summary>6-character room code (A–Z without I/O, 2–9), PROTOCOL §1.</summary>
    public string RoomCode { get; init; } = RandomRoomCode();
    /// <summary>Last internet-sharing choice (free text owned by the network module, e.g. "usb:Ethernet 3").</summary>
    public string? Uplink { get; init; }

    // ---- TMC sign-in (docs/TMC_LAPTOP_MODE.md): off by default, so a party without it behaves exactly as before ----
    /// <summary>Phones joining this laptop sign in with their TMC account (verified by the online service), play under their AD name, and get
    /// their online profile and history; round results are uploaded. Off (default) = today's join with a typed name.</summary>
    public bool RequireTmcAuth { get; init; }
    /// <summary>The one-time seed of <see cref="RequireTmcAuth"/> from the install marker (<see cref="SettingsSeeds"/>) has been applied; it is
    /// never applied again, so the host can switch TMC sign-in off for good.</summary>
    public bool TmcAuthSeeded { get; init; }
    /// <summary>Base address of the Party Elephant online service (host API); null = <see cref="DefaultOnlineServiceUrl"/>.</summary>
    public string? OnlineServiceUrl { get; init; }

    public const string DefaultOnlineServiceUrl = "https://test-officialwebsite.azurewebsites.net/PartyElephant/";

    /// <summary>The online service base address in effect (always ends with a slash).</summary>
    public string EffectiveOnlineServiceUrl => OnlineServiceUrl is { Length: > 0 } u ? (u.EndsWith('/') ? u : u + "/") : DefaultOnlineServiceUrl;

    /// <summary>Free-form host-shell preferences (window/display, …) owned by the Godot game. Persisted as-is.</summary>
    public Dictionary<string, string> Display { get; init; } = new();

    public const int MaxRounds = 99;
    public const int MaxStealLimit = 99;
    public const int MaxBonusGifts = 99;

    public static GameSettings Default() => new();

    /// <summary>
    /// These settings with this computer's own preferences taken from <paramref name="machine"/> (settings.json): language,
    /// player labels, sound and commentary, host voices, the speech server, the party setup (city, group, name jokes),
    /// hotspot, uplink and display. The game's rules and the room code stay as they are. Used when an autosaved game is resumed: its settings date from
    /// when it was saved and must not undo preferences changed since (the speech server address, for one).
    /// </summary>
    public GameSettings WithMachinePreferencesFrom(GameSettings machine) => this with
    {
        Language = machine.Language,
        LabelStyle = machine.LabelStyle,
        MusicOn = machine.MusicOn,
        MusicVolume = machine.MusicVolume,
        SfxOn = machine.SfxOn,
        SfxVolume = machine.SfxVolume,
        CommentaryOn = machine.CommentaryOn,
        CommentaryVolume = machine.CommentaryVolume,
        CrowdVolume = machine.CrowdVolume,
        DuckUnderHosts = machine.DuckUnderHosts,
        HostVoicePlayByPlay = machine.HostVoicePlayByPlay,
        HostVoiceColour = machine.HostVoiceColour,
        BroadcastUrl = machine.BroadcastUrl,
        PartyCity = machine.PartyCity,
        PartyGroup = machine.PartyGroup,
        PartyGroupSpelling = machine.PartyGroupSpelling,
        NameJokes = machine.NameJokes,
        PartySetupDone = machine.PartySetupDone,
        HotspotName = machine.HotspotName,
        HotspotPassword = machine.HotspotPassword,
        Uplink = machine.Uplink,
        RequireTmcAuth = machine.RequireTmcAuth,
        TmcAuthSeeded = machine.TmcAuthSeeded,
        OnlineServiceUrl = machine.OnlineServiceUrl,
        GiftPriceModel = machine.GiftPriceModel,
        GiftPriceEffort = machine.GiftPriceEffort,
        Display = new Dictionary<string, string>(machine.Display ?? []),
    };

    /// <summary>Clamp values into valid ranges; unknown minigames are dropped (falls back to all if empty).</summary>
    public GameSettings Normalized(IReadOnlyCollection<string>? knownMinigames = null)
    {
        var known = knownMinigames is { Count: > 0 } ? knownMinigames : MinigameRegistry.All;
        var games = (Minigames ?? []).Where(known.Contains).Distinct().ToArray();
        if (games.Length == 0) games = [.. known];
        return this with
        {
            Minigames = games,
            Rounds = Math.Clamp(Rounds, 1, MaxRounds),
            RallyLaps = Math.Clamp(RallyLaps, 1, 5),
            RallyTimeOfDay = Enum.IsDefined(RallyTimeOfDay) ? RallyTimeOfDay : RallyTimeOfDay.Random,
            PopMinutes = PopMinutes <= 0 ? 0 : Math.Clamp(PopMinutes, 2, 5),
            PopArena = PartyElephant.Core.Minigames.PopArenas.IsKnown(PopArena) ? PopArena : "snow-globe",
            RallyTrack = PartyElephant.Core.Minigames.RallyTracks.IsKnown(RallyTrack) ? RallyTrack : "santa-workshop-run",
            TimeLimitMinutes = TimeLimitMinutes is { } t ? Math.Clamp(t, 1, 24 * 60) : null,
            StealLimit = Math.Clamp(StealLimit, 0, MaxStealLimit),
            JumpInSeconds = Math.Clamp(JumpInSeconds, 0, 60),
            BonusGifts = Math.Clamp(BonusGifts, 0, MaxBonusGifts),
            BonusMode = BonusModes.IsKnown(BonusMode) ? BonusMode : BonusModes.Weighted,
            GiftPriceModel = string.IsNullOrWhiteSpace(GiftPriceModel) || GiftPriceModel.Trim().Length > 64 || GiftPriceModel.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_'))
                ? DefaultGiftPriceModel : GiftPriceModel.Trim(),
            GiftPriceEffort = GiftPriceEffort is "minimal" or "low" or "medium" or "high" ? GiftPriceEffort : DefaultGiftPriceEffort,
            TotalPlayers = TotalPlayers is { } tp ? Math.Clamp(tp, 1, 36) : null,
            BotSkill = Enum.IsDefined(BotSkill) ? BotSkill : BotSkill.Normal,
            Language = Language is "en" ? "en" : "zh-TW",
            LabelStyle = Enum.IsDefined(LabelStyle) ? LabelStyle : LabelStyle.Name,
            MusicVolume = Math.Clamp(double.IsFinite(MusicVolume) ? MusicVolume : 0.8, 0, 1),
            SfxVolume = Math.Clamp(double.IsFinite(SfxVolume) ? SfxVolume : 0.8, 0, 1),
            CommentaryVolume = Math.Clamp(double.IsFinite(CommentaryVolume) ? CommentaryVolume : 0.8, 0, 1),
            CrowdVolume = Math.Clamp(double.IsFinite(CrowdVolume) ? CrowdVolume : 0.8, 0, 1),
            HostVoicePlayByPlay = string.IsNullOrWhiteSpace(HostVoicePlayByPlay) ? "pbp_hotblood" : HostVoicePlayByPlay.Trim(),
            HostVoiceColour = string.IsNullOrWhiteSpace(HostVoiceColour) ? "col_cheery" : HostVoiceColour.Trim(),
            BroadcastUrl = string.IsNullOrWhiteSpace(BroadcastUrl) ? null : BroadcastUrl.Trim(),
            PartyCity = CleanText(PartyCity),
            PartyGroup = CleanText(PartyGroup),
            PartyGroupSpelling = CleanText(PartyGroupSpelling),
            HotspotName = string.IsNullOrWhiteSpace(HotspotName) ? "PartyElephant" : HotspotName.Trim(),
            HotspotPassword = HotspotPassword is { Length: >= 8 and <= 63 } ? HotspotPassword : RandomPassword(),
            RoomCode = IsValidRoomCode(RoomCode) ? RoomCode : RandomRoomCode(),
            OnlineServiceUrl = CleanServiceUrl(OnlineServiceUrl),
            Display = Display ?? new(),
        };
    }

    public const int MaxPartyText = 40;

    /// <summary>Free text of the party setup: trimmed, one line, no control characters, braces or angle brackets, at most <see cref="MaxPartyText"/> characters; null when empty.</summary>
    public static string? CleanText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var sb = new System.Text.StringBuilder();
        foreach (var ch in text)
        {
            if (char.IsControl(ch) || ch is '{' or '}' or '<' or '>') sb.Append(' '); else sb.Append(ch);
        }
        var s = System.Text.RegularExpressions.Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
        if (s.Length > MaxPartyText) s = s[..MaxPartyText].Trim();
        return s.Length == 0 ? null : s;
    }

    /// <summary>An absolute http(s) address, trimmed; anything else (or the default itself) is null.</summary>
    public static string? CleanServiceUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        var u = url.Trim();
        if (!Uri.TryCreate(u, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")) return null;
        if (!u.EndsWith('/')) u += "/";
        return u == DefaultOnlineServiceUrl ? null : u;
    }

    private const string RoomAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private const string PasswordAlphabet = "abcdefghjkmnpqrstuvwxyz23456789";

    public static string RandomRoomCode() => RandomFrom(RoomAlphabet, 6);
    public static string RandomPassword() => RandomFrom(PasswordAlphabet, 8);

    public static bool IsValidRoomCode(string? code) =>
        code is { Length: 6 } && code.All(c => RoomAlphabet.Contains(c));

    private static string RandomFrom(string alphabet, int n)
    {
        Span<char> s = stackalloc char[n];
        for (int i = 0; i < n; i++) s[i] = alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
        return new string(s);
    }

    private static string DefaultLanguage() =>
        System.Globalization.CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase)
            ? "zh-TW" : "en";

    /// <summary>Value equality including the array/dictionary members.</summary>
    public bool SameAs(GameSettings? other) =>
        other is not null && CoreJson.Serialize(this) == CoreJson.Serialize(other);
}

/// <summary>Bonus gift distribution modes (GameSettings.BonusMode).</summary>
public static class BonusModes
{
    /// <summary>Weighted draw spread over the exchange (option 1, default).</summary>
    public const string Weighted = "weighted";
    /// <summary>After the exchange, cheapest exchanged gift first (option 4).</summary>
    public const string Lowest = "lowest";
    public static readonly string[] All = [Weighted, Lowest];
    public static bool IsKnown(string? mode) => mode is Weighted or Lowest;
}
