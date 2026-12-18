using PartyElephant.Core.Contracts;

namespace PartyElephant.Core;

// Read-only view DTOs sent to the Godot display (and, trimmed, to phones). Plain records,
// System.Text.Json camelCase via CoreJson.Options. Never contain playerKeys.

/// <summary>PROTOCOL §2.2 PlayerView, plus extras the TV uses.</summary>
public sealed record PlayerView(
    int Id,
    string Name,
    string AvatarId,
    int Points,
    /// <summary>1-based position in the current ranking (unique; 0 in the lobby).</summary>
    int Rank,
    bool Connected,
    bool Ready,
    /// <summary>Quit (or kicked). Stays in the ranking.</summary>
    bool Left,
    /// <summary>Waits for the next minigame.</summary>
    bool Late,
    bool IsProvider,
    bool IsBot,
    bool Hidden,
    bool Kicked,
    /// <summary>Takes part in the current minigame (practice/countdown/playing/results).</summary>
    bool Playing,
    long SquaredPoints,
    long JoinSeq,
    /// <summary>Stable 0..35 seat (colours, numbers, split cells); same as MinigamePlayer.Slot.</summary>
    int Slot,
    /// <summary>Points for each round index; null where the player did not take part.</summary>
    int?[] RoundPoints,
    string Lang,
    /// <summary>Phone preference: vibration on/off.</summary>
    bool Vibration,
    /// <summary>Bots: effective skill (global setting or the override); null for humans.</summary>
    PartyElephant.Core.Contracts.BotSkill? BotSkill = null,
    /// <summary>Bots: per-bot override, null when following the global setting.</summary>
    PartyElephant.Core.Contracts.BotSkill? BotSkillOverride = null,
    /// <summary>Kart games: the kart paint picked (KartPaints index 0..35 into the 36 player colours; null = never picked, the slot colour).</summary>
    int? Paint = null,
    /// <summary>Kart games: the talent picked (KartTalents id: sugarRush, groupHug, iceRink, towHook, sootCloud, switcheroo; null = never picked).</summary>
    string? Talent = null,
    /// <summary>Kart games: the car (RallyCars id: dasher, gingersnap, snowplow, cometsled, windup, bigstocking) this player races this round; null outside a kart round.</summary>
    string? Car = null);

/// <summary>One reason the game is paused. PhoneSettings also carries the seconds until the wait ends by itself
/// (<paramref name="SecondsLeft"/>) and whether the other players may skip it now (<paramref name="CanSkip"/>).</summary>
public sealed record PauseInfo(PauseReason Reason, int? PlayerId = null, int? SecondsLeft = null, bool CanSkip = false);

public sealed record RoundResultView(int Round, string MinigameId, IReadOnlyList<RoundPlacement> Placements);

public sealed record GiftView(
    string GiftId,
    /// <summary>1-based unwrap order.</summary>
    int Number,
    int? OwnerId,
    int UnwrappedBy,
    int StealCount,
    /// <summary>Cannot be stolen any more (steal limit reached for this gift / its owner).</summary>
    bool Locked,
    /// <summary>Changes when the photo is retaken; append ?v= to photo URLs to bypass caches.</summary>
    int PhotoVersion,
    IReadOnlyList<int> OwnerHistory,
    /// <summary>The auto-crop is shown (photo URLs serve the cropped variant).</summary>
    bool Cropped = false,
    /// <summary>Auto-crop rectangle on the original (null: none / no clear object); the host can toggle when set.</summary>
    CropRect? Crop = null,
    /// <summary>AI price estimate state (None when prices are off).</summary>
    PriceStatus PriceStatus = PriceStatus.None,
    /// <summary>The estimate to show (null: none yet, nothing recognised, hidden by the host, or prices off).</summary>
    GiftPrice? Price = null,
    /// <summary>The host hid this gift's price.</summary>
    bool PriceHidden = false,
    /// <summary>A Santa's Bonus Sack gift (never stealable, on top of the exchange).</summary>
    bool Bonus = false);

public sealed record WhiteElephantView(
    IReadOnlyList<int> Order,
    IReadOnlyList<int> Queue,
    int? CurrentPlayerId,
    WeTurnState Turn,
    /// <summary>Gift the current player may not take back in this chain (just taken from them).</summary>
    string? ForbiddenGiftId,
    /// <summary>Gift ids the current player may steal right now.</summary>
    IReadOnlyList<string> Stealable,
    bool CanUnwrap,
    IReadOnlyList<GiftView> Gifts,
    int StealLimit,
    StealLimitScope StealLimitScope,
    IReadOnlyDictionary<int, int> TimesRobbed,
    string? RetakeGiftId,
    /// <summary>Gifts still wrapped (players in the exchange without a gift).</summary>
    int Wrapped,
    IReadOnlyList<WeLogEntry> Log,
    /// <summary>Jump-in countdown setting (seconds, 0 = off).</summary>
    int JumpInSeconds,
    /// <summary>During the jump-in window (turn = jumpWindow): the player next in rank order.</summary>
    int? NextInLineId,
    /// <summary>Seconds left in the jump-in window.</summary>
    double? JumpSecondsLeft,
    /// <summary>Players who may jump in ("I'll go next!") right now.</summary>
    IReadOnlyList<int> JumpEligible,
    /// <summary>Who jumped in for the current turn, and over whom.</summary>
    int? JumpedBy,
    int? JumpedOver,
    /// <summary>Gift prices are shown and looked up (the setting is on and the start-up check passed).</summary>
    bool GiftPrices = false,
    /// <summary>Host-only note: prices are off for this game although the setting is on ("selfTest": the check failed).</summary>
    string? PriceOff = null,
    /// <summary>Santa's Bonus Sack gifts still to give away.</summary>
    int BonusRemaining = 0,
    /// <summary>Players who already won a bonus gift.</summary>
    IReadOnlyList<int>? BonusWinners = null,
    /// <summary>Winner of the draw being revealed / photographed.</summary>
    int? BonusWinnerId = null,
    /// <summary>The photo being awaited is the bonus gift's.</summary>
    bool BonusPending = false,
    /// <summary>Seconds left in the draw reveal.</summary>
    double? BonusSecondsLeft = null,
    /// <summary>Draw weights by player id (during the reveal: the odds everyone had).</summary>
    IReadOnlyDictionary<int, double>? BonusWeights = null,
    /// <summary>Bonus distribution mode (BonusModes): "weighted" or "lowest".</summary>
    string BonusMode = BonusModes.Weighted,
    /// <summary>Lowest mode, during the reveal: exchanged-gift price midpoints by player id (-1 = none).</summary>
    IReadOnlyDictionary<int, double>? BonusPrices = null);

public sealed record SessionView(
    /// <summary>Increments on every state change.</summary>
    long Version,
    string GameId,
    Phase Phase,
    bool Paused,
    IReadOnlyList<PauseInfo> PauseReasons,
    /// <summary>Seconds left in the 3-s resume countdown (null when not counting down).</summary>
    double? ResumeIn,
    /// <summary>1-based current (or last finished) round; 0 before the first.</summary>
    int Round,
    int Rounds,
    int RoundsPlayed,
    IReadOnlyList<string> MinigameOrder,
    MinigameInfo? Minigame,
    /// <summary>i18n key of the current minigame's rules text: "mg.{id}.rules".</summary>
    string? RulesKey,
    /// <summary>Seconds left in a timed phase (kart pick, countdown, round results).</summary>
    double? PhaseEndsIn,
    /// <summary>This round is the last one (rounds reached or time limit with "finish").</summary>
    bool LastRound,
    double PlaySeconds,
    double? TimeLeftSeconds,
    IReadOnlyList<PlayerView> Players,
    RoundResultView? LastResults,
    WhiteElephantView? WhiteElephant,
    GameSettings Settings,
    IReadOnlyList<string> TakenAvatars,
    bool EndedByTimeLimit,
    /// <summary>Demo game (every player a bot): plays itself and loops; nothing goes to history.</summary>
    bool Demo,
    /// <summary>Kicked players the host can unblock (KickedRecord ids).</summary>
    IReadOnlyList<KickedView>? Kicked = null,
    /// <summary>Perpetual mode (the online game): rotation and its ranking; null (not sent) for a party game.</summary>
    PerpetualView? Perpetual = null);

/// <summary>A kicked player in the host menu: unblock with the display command <c>unkick { kickId }</c>.</summary>
public sealed record KickedView(int Id, string Name, string AvatarId);

public sealed record HistoryPlayer(
    int Id, string Name, string AvatarId, int Rank, int Points, long SquaredPoints,
    bool Left, bool Kicked, bool IsBot, DateTimeOffset JoinedAt, int?[] RoundPoints);

public sealed record HistoryGift(
    string GiftId, string PhotoId, int Number, int? FinalOwnerId, int UnwrappedBy, int StealCount,
    IReadOnlyList<int> OwnerHistory,
    bool Cropped = false,
    CropRect? Crop = null,
    /// <summary>AI price estimate (null: none or nothing recognised); a late result is written in after the game.</summary>
    GiftPrice? Price = null,
    bool PriceHidden = false,
    /// <summary>A Santa's Bonus Sack gift.</summary>
    bool Bonus = false);

/// <summary>One finished game (history\&lt;gameId&gt;.json).</summary>
public sealed record HistoryRecord(
    string GameId,
    DateTimeOffset StartedAt,
    DateTimeOffset FinishedAt,
    GameSettings Settings,
    IReadOnlyList<string> MinigameOrder,
    IReadOnlyList<HistoryPlayer> Ranking,
    IReadOnlyList<RoundRecord> Rounds,
    IReadOnlyList<SettingsChange> SettingsChanges,
    IReadOnlyList<HistoryGift> Gifts,
    IReadOnlyList<WeLogEntry> WhiteElephantLog,
    bool EndedByTimeLimit);

/// <summary>Short listing entry for the history browser.</summary>
public sealed record HistorySummary(string GameId, DateTimeOffset FinishedAt, int Players, int Rounds, string? Winner);

/// <summary>Short listing entry for saves.</summary>
public sealed record SaveSummary(string Name, DateTimeOffset SavedAt, Phase Phase, int Players, int Round, int Rounds);

/// <summary>Something that happened, for the display `event` message (PROTOCOL §3).</summary>
public sealed record SessionEvent(string Name, object? Data = null);
