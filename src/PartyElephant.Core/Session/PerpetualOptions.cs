using System.Text.Json.Serialization;
using PartyElephant.Core.Contracts;

namespace PartyElephant.Core;

/// <summary>
/// Perpetual mode (docs/ONLINE_SERVICE_PLAN.md item 2, docs/ONLINE_CONTRACT.md "Core"): the always-on online game. Set
/// <see cref="SessionOptions.Perpetual"/> (null = off: today's party game, unchanged) and change it at runtime with
/// <see cref="Session.SetPerpetual"/>. A rotation is one pass of the enabled minigames, then a timed podium, then a new
/// rotation with the scores reset; it starts by itself with at least one human online and idles in the lobby with none.
/// Nothing pauses but a phone's settings sheet and a graphics adjustment (with their usual limits). Easy filler bots top
/// the field up to <see cref="MinPlayers"/>; they are swapped for (or by) humans at minigame boundaries.
/// </summary>
public sealed record PerpetualOptions
{
    /// <summary>Seats filled with bots when fewer humans play (0..36; 0 = no filler bots).</summary>
    public int MinPlayers { get; init; } = 8;
    /// <summary>Practice ends when everyone is Ready or after this many seconds (0..600).</summary>
    public double PracticeCapSeconds { get; init; } = 60;
    /// <summary>The podium at the end of a rotation stays up this long (1..600 s), then a new rotation starts.</summary>
    public double PodiumSeconds { get; init; } = 20;
    /// <summary>Skill of the filler bots.</summary>
    public BotSkill FillSkill { get; init; } = BotSkill.Easy;
    /// <summary>The rotation's minigames (ids); null = all registered and allowed (<see cref="SessionOptions.KnownMinigames"/>).
    /// Unknown ids are dropped; an empty result means all.</summary>
    public IReadOnlyList<string>? Minigames { get; init; }
    /// <summary>With no human online for this long (0..600 s) a running rotation stops and the game idles in the lobby (a phone
    /// that drops for a moment does not end the rotation).</summary>
    public double IdleGraceSeconds { get; init; } = 15;

    /// <summary>Values clamped into range, minigames filtered to <paramref name="known"/> (null when none or all remain).</summary>
    public PerpetualOptions Normalized(IReadOnlyCollection<string> known, int maxPlayers)
    {
        IReadOnlyList<string>? games = Minigames?.Where(g => g is not null && known.Contains(g)).Distinct().ToArray();
        if (games is { Count: 0 }) games = null;
        return this with
        {
            MinPlayers = Math.Clamp(MinPlayers, 0, maxPlayers),
            PracticeCapSeconds = Clamp(PracticeCapSeconds, 0, 600, 60),
            PodiumSeconds = Clamp(PodiumSeconds, 1, 600, 20),
            FillSkill = Enum.IsDefined(FillSkill) ? FillSkill : BotSkill.Easy,
            Minigames = games,
            IdleGraceSeconds = Clamp(IdleGraceSeconds, 0, 600, 15),
        };
    }

    private static double Clamp(double v, double min, double max, double fallback) => double.IsFinite(v) ? Math.Clamp(v, min, max) : fallback;
}

/// <summary>One scored participant of a round (<see cref="RoundRecord.Participants"/>). <see cref="PlayerKey"/> identifies the
/// player in the store ("tmc:&lt;employeeId&gt;" in TMC mode); bots have IsBot set (filler bots also <see cref="Filler"/>) and are never
/// recorded in the player store.</summary>
public sealed record RoundParticipant(
    int PlayerId, string PlayerKey, string Name, string AvatarId, bool IsBot, bool Filler, int Place, int Points);

/// <summary>A player's line in a rotation's ranking. Everyone who was scored in at least one round of the rotation has one,
/// also after leaving (players are found again by their key when they come back in the same rotation).</summary>
public sealed class RotationStanding
{
    public string PlayerKey { get; set; } = "";
    /// <summary>The player's current id (a player who left and came back gets a new one); the player may be gone.</summary>
    public int PlayerId { get; set; }
    public string Name { get; set; } = "";
    public string AvatarId { get; set; } = "";
    public bool IsBot { get; set; }
    public bool Filler { get; set; }
    /// <summary>Order of the first scored appearance in the rotation (the last tie-break: earlier ranks higher).</summary>
    public long FirstSeq { get; set; }
    /// <summary>Points per round index of the rotation.</summary>
    public Dictionary<int, int> RoundPoints { get; set; } = new();

    public int TotalPoints => RoundPoints.Values.Sum();
    public long SquaredPoints => RoundPoints.Values.Sum(p => (long)p * p);
    public int RoundsPlayed => RoundPoints.Count;
}

/// <summary>A rotation's final ranking entry (<see cref="RotationRecord.Ranking"/>): 1-based <see cref="Place"/> (unique, best first).</summary>
public sealed record RotationRank(
    int Place, int PlayerId, string PlayerKey, string Name, string AvatarId, bool IsBot, bool Filler,
    int Points, long SquaredPoints, int RoundsPlayed);

/// <summary>A finished rotation (<see cref="Session.RotationFinished"/>, raised when its podium begins).</summary>
public sealed record RotationRecord(
    /// <summary>1-based rotation number since the session was created.</summary>
    int Rotation,
    string GameId,
    DateTimeOffset StartedAt,
    DateTimeOffset FinishedAt,
    /// <summary>The minigames in the order played.</summary>
    IReadOnlyList<string> Minigames,
    IReadOnlyList<RoundRecord> Rounds,
    /// <summary>Everyone scored in at least one round, best first (bots included, flagged).</summary>
    IReadOnlyList<RotationRank> Ranking);

/// <summary>Perpetual bookkeeping kept in the save (<see cref="SessionState.Perpetual"/>; null for a party game).</summary>
public sealed class PerpetualState
{
    /// <summary>1-based number of the current (or last) rotation; 0 before the first.</summary>
    public int Rotation { get; set; }
    public DateTimeOffset? RotationStartedAt { get; set; }
    /// <summary>The current rotation's ranking lines (see <see cref="RotationStanding"/>).</summary>
    public List<RotationStanding> Standings { get; set; } = [];
    public long NextStandingSeq { get; set; } = 1;
    /// <summary>Players who dropped out (disconnect or quit) of the current round after it started: they are not scored.</summary>
    public List<int> Dropped { get; set; } = [];
    /// <summary>The last minigame of the previous rotation (the next one does not open with it).</summary>
    public string? LastMinigame { get; set; }
}

/// <summary>The perpetual part of the session view (<see cref="SessionView.Perpetual"/>; null for a party game). No player keys.</summary>
public sealed record PerpetualView(
    int Rotation,
    /// <summary>The lobby with no human online: nothing runs until someone joins.</summary>
    bool Idle,
    int MinPlayers,
    double PracticeCapSeconds,
    double PodiumSeconds,
    IReadOnlyList<string> Minigames,
    /// <summary>The rotation's ranking so far (players who left included).</summary>
    IReadOnlyList<PerpetualStandingView> Standings);

/// <summary>A ranking line of <see cref="PerpetualView.Standings"/>. <see cref="PlayerId"/> is null for a player who is gone.</summary>
public sealed record PerpetualStandingView(
    int Place, int? PlayerId, string Name, string AvatarId, bool IsBot, int Points, int RoundsPlayed);
