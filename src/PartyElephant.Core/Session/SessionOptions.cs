using PartyElephant.Core.Contracts;

namespace PartyElephant.Core;

/// <summary>Tunables and dependencies of a <see cref="Session"/> (tests shorten timings and inject minigames).</summary>
public sealed record SessionOptions
{
    public const int TickRate = 60;

    public int MaxPlayers { get; init; } = 36;
    public double CountdownSeconds { get; init; } = 3;
    public double ResumeSeconds { get; init; } = 3;
    /// <summary>A phone's settings sheet holds a running minigame at most this long per opening; then the game resumes
    /// (the sheet may stay open) and the player is told.</summary>
    public double SettingsPauseSeconds { get; init; } = 60;
    /// <summary>After this long in settings the other players may skip the wait (the host can always resume).</summary>
    public double SettingsSkipSeconds { get; init; } = 15;
    /// <summary>Total settings pause one player may cause per round (several short openings add up); once spent,
    /// opening settings no longer pauses that round.</summary>
    public double SettingsBudgetSeconds { get; init; } = 120;
    /// <summary>Graphics adjustments during a pause of a kart game (PauseReason.GraphicsAdjust) hold the game at most this
    /// long, counted from the first graphics change of that pause; then every such hold drops.</summary>
    public double GraphicsAdjustSeconds { get; init; } = 60;
    /// <summary>Finale at the start of round results: the TV keeps the finished minigame on screen this long (winners
    /// celebrate, nearby losers grieve) before the ranking board appears.</summary>
    public const double RoundFinaleSeconds = 4;
    /// <summary>How long the ranking board itself stays up after the finale.</summary>
    public const double RoundBoardSeconds = 10;
    /// <summary>Round results auto-advance after this long (the host can skip with `next`): finale + board.</summary>
    public double RoundResultsSeconds { get; init; } = RoundFinaleSeconds + RoundBoardSeconds;
    /// <summary>Bots toggle Ready after this long in practice.</summary>
    public double BotReadySeconds { get; init; } = 2;
    /// <summary>Kart pick (phase <c>pick</c>, before a kart game's practice): practice starts when everyone is ready or after this long (the
    /// players who did not choose keep the colour and talent they were given).</summary>
    public double PickSeconds { get; init; } = 40;
    /// <summary>Podium advances only on the host's `next` when null; otherwise after this many seconds.</summary>
    public double? PodiumSeconds { get; init; }
    /// <summary>Demo mode: the podium advances on its own after this long.</summary>
    public double DemoPodiumSeconds { get; init; } = 8;

    /// <summary>Creates minigame instances by id. Default: MinigameRegistry.Create.</summary>
    public Func<string, IMinigame> MinigameFactory { get; init; } = MinigameRegistry.Create;
    /// <summary>Valid minigame ids for settings. Default: registered ids, or every minigame id if none registered.</summary>
    public Func<IReadOnlyCollection<string>> KnownMinigames { get; init; } =
        () => MinigameRegistry.Ids.Count > 0 ? MinigameRegistry.Ids : MinigameRegistry.All;
    /// <summary>Minigame metadata by id (for views). Default: create an instance and read Info.</summary>
    public Func<string, MinigameInfo?>? InfoLookup { get; init; }
    public Func<DateTimeOffset> Clock { get; init; } = () => DateTimeOffset.Now;
    /// <summary>Real avatar ids (data/avatars.json) bots pick from. Empty: bots get "bot:N".</summary>
    public Func<IReadOnlyList<string>> AvatarIds { get; init; } = () => [];
    /// <summary>Perpetual mode (the online game); null = off, today's party game. Change at runtime with
    /// <see cref="Session.SetPerpetual"/> (this property then shows the current options).</summary>
    public PerpetualOptions? Perpetual { get; init; }

    public static int Ticks(double seconds) => (int)Math.Round(seconds * TickRate);
}
