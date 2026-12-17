using PartyElephant.Core.Broadcast;
using PartyElephant.Core.Minigames;

namespace PartyElephant.Online.Hosts;

/// <summary>
/// The online game's two hosts (docs/ONLINE_SERVICE_PLAN.md item 7, docs/ONLINE_CONTRACT.md). The 60 Hz loop of
/// <c>OnlineGameHost</c> feeds it what happens (all calls on the loop thread, <c>now</c> = seconds on a steady
/// clock); it picks lines with the party's <c>Director</c> pacing and raises <see cref="Say"/> once a line's clip is ready,
/// which the transport sends as <c>{t:'say', seat, clip, text, ms, lang}</c> to the players and TV views whose commentary
/// language is <see cref="HostsSay.Lang"/>. Clips are served from <see cref="TryGetClip"/> at
/// <c>GET /api/online/speech/{clipId}.ogg</c>.
/// </summary>
public interface IOnlineHosts : IDisposable
{
    /// <summary>A line to broadcast (raised on the loop thread, from <see cref="Tick"/>).</summary>
    event Action<HostsSay>? Say;

    /// <summary>The admin settings: voice on or off, the paid writer on or off (default off), the commentary languages.</summary>
    void Configure(HostsSettings settings);

    HostsSettings Settings { get; }

    /// <summary>Who is in the room now (names as shown; filler bots flagged). Call when it changes.</summary>
    void Roster(IReadOnlyList<HostsPlayer> players, double now);

    /// <summary>The screen the room is on; for <see cref="HostsPhase.Countdown"/> <paramref name="gameId"/> names the minigame (the "up next" lines).</summary>
    void Phase(HostsPhase phase, double now, string? gameId = null);

    /// <summary>A minigame round starts being played for real (not the practice): the start call.</summary>
    void RoundStarted(string gameId, double now);

    /// <summary>The frame events of the round being played (the sims' <see cref="FrameEvent"/>s; repeats are ignored by tick).</summary>
    void Frame(string gameId, int tick, IReadOnlyList<FrameEvent> events, double now);

    /// <summary>A round was scored: the ranking screen's lines (the winner, the standings).</summary>
    void RoundFinished(HostsRound round, double now);

    /// <summary>A rotation ended: the podium lines for its top three.</summary>
    void RotationFinished(IReadOnlyList<HostsStanding> ranking, double now);

    /// <summary>Every loop tick (cheap when nothing is due).</summary>
    void Tick(double now);

    /// <summary>The cached clip with this id (64 hex characters), or null.</summary>
    ClipRef? TryGetClip(string clipId);

    /// <summary>For the admin's health view (no keys in it).</summary>
    HostsHealth Health();

    /// <summary>Checks the speech service (and ends a failure back-off when it answers).</summary>
    Task<bool> CheckSpeechAsync(CancellationToken ct);
}

/// <param name="VoiceEnabled">The admin's voice switch (contract <c>voiceEnabled</c>): off = no lines, nothing sent to the speech service.</param>
/// <param name="WriterEnabled">The paid writer (contract <c>writerEnabled</c>, default false): generated banter and player-record talk.</param>
/// <param name="Languages">The commentary languages ("zh-TW", "en"); each runs its own pair of hosts. Default zh-TW only.</param>
/// <param name="BanterQuietSeconds">During a round, banter (the canned exchanges and the writer's) only after this many seconds without a notable event (0 = off).</param>
/// <param name="BanterGapSeconds">During a round, at most one banter exchange per this many seconds (0 = off).</param>
/// <param name="LobbyChatGapSeconds">In the lobby and practice, chatter (banter, trivia, a player's record) at most once per this many seconds (0 = off).</param>
/// <param name="TriviaGapSeconds">Evergreen trivia at most once per this many seconds (never the same fact twice while people are online).</param>
public sealed record HostsSettings(bool VoiceEnabled = true, bool WriterEnabled = false, IReadOnlyList<string>? Languages = null,
    double BanterQuietSeconds = HostsSettings.DefaultBanterQuiet, double BanterGapSeconds = HostsSettings.DefaultBanterGap,
    double LobbyChatGapSeconds = HostsSettings.DefaultLobbyChatGap, double TriviaGapSeconds = HostsSettings.DefaultTriviaGap)
{
    public const double DefaultBanterQuiet = 15, DefaultBanterGap = 55, DefaultLobbyChatGap = 45, DefaultTriviaGap = 240;

    /// <summary>Routine events (overtakes in the pack, item hits) within ten seconds that make a busy stretch: no banter over it (see <see cref="BanterCaps.BurstEvents"/>).</summary>
    public int BurstEvents { get; init; } = 15;

    /// <summary>The "busy stretch" summary lines (a handful of canned phrases) at most once per this many seconds.</summary>
    public double SummaryGapSeconds { get; init; } = 80;

    public IReadOnlyList<string> Langs => Languages is { Count: > 0 } l
        ? l.Select(x => x == "en" ? "en" : "zh-TW").Distinct().ToList()
        : ["zh-TW"];

    /// <summary>The director's caps (a major event always cuts banter online).</summary>
    public BanterCaps Caps => new()
    {
        PlayQuietSeconds = Math.Max(0, BanterQuietSeconds), PlayGapSeconds = Math.Max(0, BanterGapSeconds),
        BetweenGapSeconds = Math.Max(0, LobbyChatGapSeconds), MajorCutsBanter = true, BurstEvents = BurstEvents, SummaryGapSeconds = SummaryGapSeconds,
    };
}

/// <summary>One player in the room. <paramref name="PlayerKey"/> is the store's key (<c>tmc:&lt;employeeId&gt;</c>).</summary>
public sealed record HostsPlayer(int Id, string Name, string PlayerKey = "", bool IsBot = false, bool Filler = false);

public enum HostsPhase { Idle, Lobby, Countdown, Playing, Results, Podium }

/// <param name="Placements">This round's places (1 = winner).</param>
/// <param name="Standings">The rotation's standings after the round (rank 1 = leader).</param>
/// <param name="ScreenSeconds">How long the ranking screen stays (the lines that would not fit are left out).</param>
public sealed record HostsRound(string GameId, int Round, IReadOnlyList<HostsStanding> Placements, IReadOnlyList<HostsStanding> Standings, double ScreenSeconds = 10);

public sealed record HostsStanding(int PlayerId, string Name, int Rank, int Points, bool IsBot = false, bool Filler = false);

/// <summary>A line to send: <c>{t:'say', seat:'pbp'|'col', clip, text, ms, lang, name}</c>. <paramref name="Cut"/>: it cuts the line before it.
/// <paramref name="Name"/>: the speaking host's display name in <paramref name="Lang"/> (its voice's label in voices.json), for the TV view's caption chip.
/// <paramref name="Source"/>: what the line is (<see cref="HostsLineSource"/>), for the stats and the pacing measurements; never sent.</summary>
public sealed record HostsSay(string Lang, string Seat, string Clip, string Text, int Ms, bool Cut = false, string? Name = null, string? Source = null)
{
    /// <summary>The wire message (the transport serialises it as is).</summary>
    public object Message => new { t = "say", seat = Seat, clip = Clip, text = Text, ms = Ms, lang = Lang, cut = Cut ? true : (bool?)null, name = Name };
}

/// <summary>What a line said by the hosts was (<see cref="HostsSay.Source"/>).</summary>
public static class HostsLineSource
{
    /// <summary>An event call (a lead change, a crash, the start, the winner ...).</summary>
    public const string Call = "call";
    /// <summary>The other host's answer to a call (a reaction, a play review, a tease of a wasted item).</summary>
    public const string Reaction = "reaction";
    /// <summary>A summary of a busy stretch of routine events.</summary>
    public const string Summary = "summary";
    /// <summary>The "up next" lines before a game (its name and a tip).</summary>
    public const string Intro = "intro";
    /// <summary>A player joined: the welcome, with their record when there is one.</summary>
    public const string Welcome = "welcome";
    /// <summary>A player's record from the store.</summary>
    public const string Record = "record";
    /// <summary>The ranking screen and the podium: the winner, the standings, the champions.</summary>
    public const string Standings = "standings";
    /// <summary>A canned banter exchange (tips, jokes, chat).</summary>
    public const string Banter = "banter";
    /// <summary>The paid writer's banter.</summary>
    public const string WriterBanter = "writer";
    /// <summary>A piece of evergreen trivia and the other host's answer.</summary>
    public const string Evergreen = "evergreen";

    /// <summary>Tied to the play: the events, the standings, the players and their records, the game coming up.</summary>
    public static bool IsGame(string? s) => s is Call or Reaction or Summary or Intro or Welcome or Record or Standings;
}

public sealed record HostsHealth(
    bool VoiceEnabled, bool WriterEnabled, IReadOnlyList<string> Languages,
    string Tts, bool TtsKey, int CachedClips, long CachedBytes, int Rendered, int RenderFailures, int PrefetchWaiting,
    string Writer, int LinesSaid, int LinesSkipped, string? LastRenderError = null);
