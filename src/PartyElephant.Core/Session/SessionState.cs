namespace PartyElephant.Core;

// Mutable, serializable session state. This whole object graph is the save file (SessionSave.State).
// Logic lives in Session / WhiteElephantRules; views (read-only DTOs) are built from it.

public sealed class PlayerState
{
    public int Id { get; set; }
    /// <summary>Private keys that identify this player's phone(s) (portal popup + browser after a claim).</summary>
    public List<string> Keys { get; set; } = [];
    public string? Name { get; set; }
    public string? AvatarId { get; set; }
    public string Lang { get; set; } = "zh-TW";
    /// <summary>Phone preference: vibrate on haptic cues (default on).</summary>
    public bool Vibration { get; set; } = true;
    public bool IsBot { get; set; }
    /// <summary>Stable 0..35 seat for colours/numbers, assigned at registration (lowest free), kept for the whole
    /// game (also while away or after quitting); freed by leaving in the lobby; re-packed by newGame. -1 = none.</summary>
    public int Slot { get; set; } = -1;
    /// <summary>Bots only: per-bot skill override (null = the global setting).</summary>
    public PartyElephant.Core.Contracts.BotSkill? BotSkillOverride { get; set; }
    /// <summary>Monotonic join sequence (ranking tie-break: earlier join ranks higher).</summary>
    public long JoinSeq { get; set; }
    public DateTimeOffset JoinedAt { get; set; }

    public bool Left { get; set; }
    public bool Kicked { get; set; }
    /// <summary>Joined (or came back) after the game started; waits for the next minigame.</summary>
    public bool Late { get; set; }
    public bool Ready { get; set; }
    /// <summary>Kart paint picked for the kart games (KartPaints index 0..35; null = never picked: the slot colour). Kept between rounds.</summary>
    public int? Paint { get; set; }
    /// <summary>Kart talent picked for the kart games (KartTalents id; null = never picked). Kept between rounds.</summary>
    public string? Talent { get; set; }
    /// <summary>The car (RallyCars id) this player races in the current kart round: chosen with the colours at the start of the kart pick (the
    /// garage, else the Dasher for humans and a seeded car for bots), so the pick screens show the kart the race will use. Null before.</summary>
    public string? Car { get; set; }
    public bool IsProvider { get; set; }
    /// <summary>Perpetual mode: a filler bot (added to reach PerpetualOptions.MinPlayers, swapped for humans at minigame
    /// boundaries). Never recorded in the player store. Not written when false.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Filler { get; set; }

    /// <summary>The key the player store knows this player by: the TMC key ("tmc:…") when there is one, else the first key.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string PlayerKey => Keys.FirstOrDefault(k => k.StartsWith("tmc:", StringComparison.Ordinal)) ?? Keys.FirstOrDefault() ?? "";

    /// <summary>Points per round index (absent = did not take part in that round).</summary>
    public Dictionary<int, int> RoundPoints { get; set; } = new();

    // Not saved: transport state, reset on restore.
    [System.Text.Json.Serialization.JsonIgnore] public bool Connected { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public bool Hidden { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public bool PauseWaived { get; set; }
    /// <summary>The phone's settings sheet is open (`settings {open}`).</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool InSettings { get; set; }
    /// <summary>Ticks the current settings opening has held the game.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public int SettingsTicks { get; set; }
    /// <summary>Ticks this player's settings held the game in the current round (all openings).</summary>
    [System.Text.Json.Serialization.JsonIgnore] public int SettingsRoundTicks { get; set; }
    /// <summary>The open settings sheet no longer holds the game (timed out, skipped, host resumed or budget spent).</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool SettingsWaived { get; set; }

    /// <summary>Changed Graphics or Resolution during a pause of a kart game and has not pressed Ready (`gfxAdjust` / `gfxReady`).</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool GfxAdjusting { get; set; }

    /// <summary>A dropped or restored phone: its settings sheet is closed and its graphics hold is gone.</summary>
    internal void ClearSettings() { InSettings = false; SettingsTicks = 0; SettingsWaived = false; GfxAdjusting = false; }

    public bool Registered => Name is not null && AvatarId is not null;
    public int TotalPoints => RoundPoints.Values.Sum();
    public long SquaredPoints => RoundPoints.Values.Sum(p => (long)p * p);
}

public sealed class RoundRecord
{
    public int Index { get; set; }
    public string MinigameId { get; set; } = "";
    public List<RoundPlacement> Placements { get; set; } = [];
    public DateTimeOffset FinishedAt { get; set; }

    // Filled when the round is scored, for Session.RoundFinished (the player store). Never saved or sent (player keys).
    /// <summary>The scored participants with their player keys and bot tags (place order).</summary>
    [System.Text.Json.Serialization.JsonIgnore] public IReadOnlyList<RoundParticipant> Participants { get; set; } = [];
    /// <summary>Perpetual mode: the 1-based rotation this round belongs to (0 in a party game).</summary>
    [System.Text.Json.Serialization.JsonIgnore] public int Rotation { get; set; }
    /// <summary>The session's game id (a rotation's own id in perpetual mode).</summary>
    [System.Text.Json.Serialization.JsonIgnore] public string GameId { get; set; } = "";
}

public sealed record RoundPlacement(int PlayerId, int Place, int Points);

public sealed record SettingsChange(
    DateTimeOffset At, int Round, Phase Phase, string Key, string? OldValue, string? NewValue);

public sealed class GiftState
{
    /// <summary>Globally unique (also the photo id: photos/{Id}.jpg).</summary>
    public string Id { get; set; } = "";
    public int Number { get; set; }
    public int? OwnerId { get; set; }
    public int UnwrappedBy { get; set; }
    public int StealCount { get; set; }
    /// <summary>A Santa's Bonus Sack gift: on top of the exchange, never stealable, does not count as the
    /// owner's exchanged gift.</summary>
    public bool Bonus { get; set; }
    public int PhotoVersion { get; set; }
    public List<int> OwnerHistory { get; set; } = [];
    /// <summary>Auto-crop found for the current photo (null: none yet, or no clear object).</summary>
    public CropRect? Crop { get; set; }
    /// <summary>Show the crop (host can revert to the original).</summary>
    public bool Cropped { get; set; }
    /// <summary>Photo take (1 = the unwrap photo, +1 per retake; a crop does not change it). A price result for an
    /// older take is ignored.</summary>
    public int PriceShot { get; set; } = 1;
    /// <summary>AI price estimate state (docs/GIFT_PRICE_PLAN.md).</summary>
    public PriceStatus PriceStatus { get; set; }
    /// <summary>The estimate (null: none yet, or nothing recognised).</summary>
    public GiftPrice? Price { get; set; }
    /// <summary>Host: this gift's price is hidden everywhere.</summary>
    public bool PriceHidden { get; set; }
}

public sealed record WeLogEntry(string Act, int PlayerId, string GiftId, int? FromPlayerId);

public sealed class WhiteElephantState
{
    /// <summary>Turn order fixed at the start (worst-ranked first; late arrivals appended).</summary>
    public List<int> Order { get; set; } = [];
    /// <summary>Players still waiting for their fresh turn, in order.</summary>
    public List<int> Queue { get; set; } = [];
    public int? Current { get; set; }
    public WeTurnState Turn { get; set; } = WeTurnState.Choosing;
    /// <summary>Within the current chain: player → the gift most recently taken from them.</summary>
    public Dictionary<int, string> TakenFrom { get; set; } = new();
    public List<GiftState> Gifts { get; set; } = [];
    /// <summary>Times each player has been robbed (per-owner steal limit).</summary>
    public Dictionary<int, int> TimesRobbed { get; set; } = new();
    /// <summary>Gift whose photo the host asked to retake; the next photo replaces it.</summary>
    public string? RetakeGiftId { get; set; }
    /// <summary>Jump-in window: the player next in rank order (stays next if someone jumps in).</summary>
    public int? NextInLine { get; set; }
    /// <summary>Ticks left in the jump-in window.</summary>
    public int JumpTicks { get; set; }
    /// <summary>Who jumped in for the current turn, and over whom (cleared at the next hand-off).</summary>
    public int? JumpedBy { get; set; }
    public int? JumpedOver { get; set; }
    public List<WeLogEntry> Log { get; set; } = [];
    /// <summary>Santa's Bonus Sack gifts still to give away (starts at the BonusGifts setting).</summary>
    public int BonusRemaining { get; set; }
    /// <summary>Bonus draws started so far (the one being revealed / photographed counts).</summary>
    public int BonusDropsDone { get; set; }
    /// <summary>Players who already won a bonus gift (one per player).</summary>
    public List<int> BonusWinners { get; set; } = [];
    /// <summary>Winner of the draw being revealed / photographed (null otherwise).</summary>
    public int? BonusWinnerId { get; set; }
    /// <summary>Ticks left in the draw reveal.</summary>
    public int BonusTicks { get; set; }
    /// <summary>The photo being awaited is the bonus gift's (the winner keeps it on top of the exchange).</summary>
    public bool BonusPending { get; set; }
    /// <summary>After a host-cancelled bonus, no new draw until this many exchanged gifts are unwrapped.</summary>
    public int BonusHoldUntilUnwraps { get; set; }
    /// <summary>The weights the current draw was made with (shown as odds during the reveal; the winner is
    /// already out of BonusEligible by then, so they are kept here).</summary>
    public Dictionary<int, double> BonusDrawWeights { get; set; } = new();
    /// <summary>Lowest mode: exchanged-gift price midpoints the current pick was made with (-1 = no usable
    /// estimate), shown as the ranking during the reveal.</summary>
    public Dictionary<int, double> BonusDrawPrices { get; set; } = new();
    /// <summary>Lowest mode: players the host passed over (cancelled their bonus photo); not picked again.</summary>
    public List<int> BonusPassed { get; set; } = [];
    /// <summary>Gift prices are off for this game although the setting is on (the start-up self-test failed:
    /// "selfTest"); the host retries with `giftPriceRetry` or by switching the setting off and on.</summary>
    public string? PriceOff { get; set; }
}

public sealed class SessionState
{
    public int Version { get; set; } = 1;
    public string GameId { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public int Seed { get; set; }
    public int RngCounter { get; set; }

    public Phase Phase { get; set; } = Phase.Lobby;
    public GameSettings Settings { get; set; } = new();
    public List<PlayerState> Players { get; set; } = [];
    public int NextPlayerId { get; set; } = 1;
    public long NextJoinSeq { get; set; } = 1;
    public List<string> BannedKeys { get; set; } = [];
    /// <summary>Who was kicked (shown to the host, who can unblock them one by one).</summary>
    public List<KickedRecord> KickedList { get; set; } = [];
    public int NextKickId { get; set; } = 1;

    /// <summary>Minigame order, one id per round, fixed at start and kept in saves.</summary>
    public List<string> Order { get; set; } = [];
    /// <summary>Index in Order where the current shuffle (after the last reshuffle) began.</summary>
    public int OrderAnchor { get; set; }
    /// <summary>Round in progress or last finished (0-based); -1 before the first.</summary>
    public int RoundIndex { get; set; } = -1;
    /// <summary>Participants of the current round (fixed at practice start).</summary>
    public List<int> Participants { get; set; } = [];
    public int MinigameSeed { get; set; }
    public List<RoundRecord> Rounds { get; set; } = [];
    /// <summary>Ticks (1/60 s) of unpaused play since the game started (time limit).</summary>
    public long PlayTicks { get; set; }
    /// <summary>Ticks left in the current timed phase (countdown, round results).</summary>
    public int PhaseTicks { get; set; }
    /// <summary>Ticks since the current phase began (unpaused).</summary>
    public int PhaseElapsed { get; set; }
    public bool ManualPause { get; set; }
    public bool HostUnfocused { get; set; }
    public int ResumeTicks { get; set; }
    /// <summary>The round in progress was aborted by the time limit.</summary>
    public bool EndedByTimeLimit { get; set; }
    /// <summary>Demo game: every player was a bot at the start (plays itself, loops, never goes to history).</summary>
    public bool Demo { get; set; }
    /// <summary>The player total was turned off during the game: remove all bots at the next round break.</summary>
    public bool TrimBotsToZero { get; set; }

    public WhiteElephantState? WhiteElephant { get; set; }
    public List<SettingsChange> SettingsLog { get; set; } = [];
    /// <summary>Perpetual mode bookkeeping (rotation, standings); null for a party game (not written then).</summary>
    public PerpetualState? Perpetual { get; set; }
}

/// <summary>The save file: whole session (PLAN §3 save/restore).</summary>
public sealed class SessionSave
{
    public int Format { get; set; } = 1;
    public string? Name { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public SessionState State { get; set; } = new();
}

/// <summary>Auto-crop rectangle in pixels of the stored full photo (ImageWidth × ImageHeight).</summary>
public sealed record CropRect(int X, int Y, int Width, int Height, int ImageWidth, int ImageHeight);

/// <summary>A kicked player, kept so the host can unblock them: their phone keys are banned until then.</summary>
public sealed class KickedRecord
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string AvatarId { get; set; } = "";
    public List<string> Keys { get; set; } = [];
    /// <summary>The player record kept in the game (kicked mid-game, keeps their points); null when removed (lobby).</summary>
    public int? PlayerId { get; set; }
    public DateTimeOffset At { get; set; }
}
