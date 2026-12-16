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
public sealed record HostsSettings(bool VoiceEnabled = true, bool WriterEnabled = false, IReadOnlyList<string>? Languages = null)
{
    public IReadOnlyList<string> Langs => Languages is { Count: > 0 } l
        ? l.Select(x => x == "en" ? "en" : "zh-TW").Distinct().ToList()
        : ["zh-TW"];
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
/// <paramref name="Name"/>: the speaking host's display name in <paramref name="Lang"/> (its voice's label in voices.json), for the TV view's caption chip.</summary>
public sealed record HostsSay(string Lang, string Seat, string Clip, string Text, int Ms, bool Cut = false, string? Name = null)
{
    /// <summary>The wire message (the transport serialises it as is).</summary>
    public object Message => new { t = "say", seat = Seat, clip = Clip, text = Text, ms = Ms, lang = Lang, cut = Cut ? true : (bool?)null, name = Name };
}

public sealed record HostsHealth(
    bool VoiceEnabled, bool WriterEnabled, IReadOnlyList<string> Languages,
    string Tts, bool TtsKey, int CachedClips, long CachedBytes, int Rendered, int RenderFailures, int PrefetchWaiting,
    string Writer, int LinesSaid, int LinesSkipped, string? LastRenderError = null);
