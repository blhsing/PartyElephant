// Lead-owned contract. Do not rename or remove members; additive changes go through the lead.
namespace PartyElephant.Core.Contracts;

/// <summary>Buttons on the phone controller (bit flags).</summary>
[Flags]
public enum Buttons : uint
{
    None = 0,
    A = 1,      // primary action: dash (bumper), flap/boost (glide), drop/serve (sizzle)
    B = 2,      // secondary action
    C = 4,      // drive: item slot 1 (falls back to slot 2 when slot 1 has no ready item)
    D = 8,      // drive: talent button
    E = 16,     // drive: item slot 2 (additive: the phones' two item slots)
}

/// <summary>
/// One phone's latest controls, sampled by the phone and sent up to 60 times per second.
/// Stick: -1..1 (x right, y up). Tilt: calibrated device tilt -1..1 (x = roll right, y = pitch nose-up),
/// 0,0 is the pose captured at calibration. Flick: strongest upward flick impulse since the previous packet,
/// in g above rest (0 when none). Seq increases by one per packet.
/// </summary>
public readonly record struct PlayerInput(
    float StickX, float StickY, Buttons Buttons, float TiltX, float TiltY, float Flick, int Seq)
{
    public static readonly PlayerInput Idle = default;
    public bool Has(Buttons b) => (Buttons & b) == b;
}

public enum ScreenLayout { Split, Shared }

/// <summary>Drive (additive): landscape phone, tilt steers, A = accelerate, B = brake, A+B while steering = drift, C = item slot 1, E = item slot 2, D = talent.</summary>
public enum ControlScheme { Stick, StickDash, Tilt, PanFlick, Drive }

public sealed record MinigameInfo(
    string Id,
    string NameZh,
    string NameEn,
    ScreenLayout Layout,
    ControlScheme Controls,
    bool NeedsMotion,
    int MinPlayers,
    int MaxPlayers);

/// <summary>Place 1 is best. Players who tie share the same place.</summary>
public readonly record struct Placement(int PlayerId, int Place);

/// <summary>
/// A participant handed to a minigame. Slot is the player's stable session slot 0..35 (PlayerView.Slot): it picks
/// the player's colour, pattern and number everywhere. Slots can have gaps (quits, late joiners), so split-screen
/// cell positions must use the participant's index in the list, not the slot.
/// </summary>
public sealed record MinigamePlayer(int PlayerId, int Slot, string Name, string AvatarId, bool IsBot);

/// <summary>Per-phone cue produced by a minigame each tick (null fields mean "no change").</summary>
public sealed record PhoneFeedback(
    string? State = null,       // short machine state for the phone UI, e.g. "cooking", "flipNow", "out", "spectate"
    float? Progress = null,     // 0..1 personal progress bar
    int? Lives = null,
    bool Vibrate = false,       // one short buzz this tick (Android; iPhone shows a visual cue instead)
    string? Hint = null,        // i18n key of a short hint to show
    string? Haptic = null,      // named haptic this tick (see Haptics); takes precedence over Vibrate
    float HapticStrength = 1f,  // 0..1, scales duration/intensity (e.g. by collision impulse)
    float? Level = null,        // game-specific live level for phone audio/visuals (sizzle: cook of the face on the
                                // pan, 0 raw … 1 done … 2 burnt; null when not applicable)
    IReadOnlyList<float>? Detail = null);  // game-specific values for the phone's picture (sizzle: cook 0..2 of the
                                           // cube's faces as seen by the player: [down, up, front, right, back, left])

/// <summary>
/// Named haptic effects. The phone maps each to a vibration pattern (Android Vibration API) or to the strongest
/// substitute the device offers (iPhone: a light system tap where available, else a visual/sound cue).
/// </summary>
public static class Haptics
{
    public const string Tap = "tap";            // light confirmation
    public const string Tick = "tick";          // countdown tick
    public const string Go = "go";              // start / GO
    public const string Bump = "bump";          // collision (scaled by strength)
    public const string Hit = "hit";            // took damage / lost a life
    public const string Out = "out";            // eliminated
    public const string Win = "win";            // won / celebration
    public const string Cooking = "cooking";    // repeating soft rumble while a face cooks (send each ~0.4 s)
    public const string FlipNow = "flipNow";    // face is done: flip!
    public const string Land = "land";          // cube landed
    public const string Dash = "dash";          // own dash
    public const string Warning = "warning";    // danger nearby / about to fall
    public const string Boost = "boost";        // kart boost started (strength = tier/size)
    public const string Drift = "drift";        // kart drift charge reached a new tier (strength rises with the tier)
    public const string Bell = "bell";          // final-lap bell
}

/// <summary>
/// Deterministic fixed-step minigame simulation. The server calls Tick 60 times per second while playing.
/// Practice: when practice is true the game never finishes on its own; eliminated players respawn
/// after a short delay and nothing is scored.
/// </summary>
public interface IMinigame
{
    MinigameInfo Info { get; }

    void Start(IReadOnlyList<MinigamePlayer> players, int seed, bool practice);

    /// <summary>Advance one fixed step (1/60 s). Inputs contains every participant (Idle when unknown).</summary>
    void Tick(IReadOnlyDictionary<int, PlayerInput> inputs);

    /// <summary>Remove a player at once (quit or kick). They rank as eliminated at this moment.</summary>
    void Eliminate(int playerId);

    bool IsFinished { get; }

    /// <summary>Valid once IsFinished: one entry per participant, place 1 best, ties share a place.</summary>
    IReadOnlyList<Placement> Results { get; }

    /// <summary>Display frame for the TV (serialized with System.Text.Json, camelCase). Small: sent at 30–60 Hz.</summary>
    object Snapshot();

    PhoneFeedback PhoneFeedback(int playerId);

    /// <summary>
    /// Optional live picture of one player's own part of the scene for that player's phone (PROTOCOL "Phone views"),
    /// sent at 20–30 Hz to that phone only. Null = this game has none. <paramref name="full"/>: the first message to a
    /// phone (after it connected or the game started) also carries the constant data (e.g. geometry).
    /// </summary>
    object? PhoneView(int playerId, bool full) => null;

    /// <summary>Input a reasonable bot would send this tick (used by --bots and tests). Must be deterministic per rng.</summary>
    PlayerInput BotInput(int playerId, Random rng);

    /// <summary>
    /// Input for a bot of the given skill. Implementations should vary reaction time, aim error, mistakes and
    /// risk-taking by skill so Easy bots lose to casual players and Expert bots win often. Default: Normal behaviour.
    /// </summary>
    PlayerInput BotInput(int playerId, Random rng, BotSkill skill) => BotInput(playerId, rng);

    /// <summary>
    /// Extra seconds the TV keeps this game on screen after it ended, before the ranking board shows (the finale; the round-results phase is as
    /// much longer). Jingle Rally uses it for the "top moments" slow-motion reel. Only applied with the default round-results timing.
    /// </summary>
    double ExtraFinaleSeconds => 0;
}

public enum BotSkill { Easy, Normal, Hard, Expert }

public static class MinigameRegistry
{
    private static readonly Dictionary<string, Func<IMinigame>> Factories = new();

    public static void Register(string id, Func<IMinigame> factory) => Factories[id] = factory;

    public static IMinigame Create(string id) =>
        Factories.TryGetValue(id, out var f) ? f() : throw new KeyNotFoundException($"Unknown minigame '{id}'");

    public static IReadOnlyCollection<string> Ids => Factories.Keys;

    /// <summary>Ids of the first build, in menu order.</summary>
    public static readonly string[] Builtin = ["sizzle", "glide", "trapdoor", "bumper"];

    /// <summary>The kart games, added after the first build. Like every minigame they are on by default
    /// (see <see cref="All"/>); <see cref="Builtin"/> keeps the first four for tests that sweep the classic games.</summary>
    public static readonly string[] OptIn = ["rally", "pop"];

    /// <summary>Every minigame in menu order: the default set of new settings.</summary>
    public static readonly string[] All = [.. Builtin, .. OptIn];

    /// <summary>Menu order of every minigame the settings can offer: the built-in ones, then the opt-in ones.</summary>
    public static IEnumerable<string> Menu(bool includeOptIn) => includeOptIn ? Builtin.Concat(OptIn) : Builtin;
}
