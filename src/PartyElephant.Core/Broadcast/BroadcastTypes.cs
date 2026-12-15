namespace PartyElephant.Core.Broadcast;

/// <summary>The two host seats of the live broadcast (plan 4.3).</summary>
public enum HostSeat { PlayByPlay, Colour }

/// <summary>How a line is delivered; the voice catalogue holds one phrase per level (plan 4.9).</summary>
public enum Delivery { Calm, Lively, Shouting, Dramatic }

/// <summary>
/// A moment in a minigame, in the lobby language's terms (names resolved by the caller).
/// <paramref name="Significance"/> 0..1 lets the director filter; at 0.8 or more it counts as a big moment.
/// </summary>
public sealed record BroadcastEvent(
    string GameId, string Kind, int Tick, int PlayerId, string? Name, string? OtherName, float Significance)
{
    public const float BigAt = 0.8f;
    public bool Big => Significance >= BigAt;

    /// <summary>The item or talent a good play used, as spoken (fills <c>{item}</c>); null when none or unknown.</summary>
    public string? Item { get; init; }

    /// <summary>The judged play behind a <c>play.*</c> event (<see cref="PlayJudge"/>).</summary>
    public GoodPlay? Play { get; init; }

    public bool IsPlay => Kind.StartsWith("play.", StringComparison.Ordinal);
}

/// <summary>One thing for the speech client to say.</summary>
/// <param name="Interrupt">Cut the banter being spoken now (say <paramref name="InterruptPhrase"/> first).</param>
public sealed record SpeechRequest(
    HostSeat Seat, string Text, Delivery Delivery, bool IsPlayByPlay, bool Interrupt = false, string? InterruptPhrase = null)
{
    /// <summary>Game time in seconds the line was created for; the client drops play-by-play that starts too late.</summary>
    public double CreatedAt { get; init; }

    /// <summary>The writer marked this line as a joke: the crowd laughs once it has been spoken (plan 4.10).</summary>
    public bool Laugh { get; init; }

    /// <summary>What kind of line this is (a canned call, a reaction, banter, a moment), for the airtime budget and the stats.</summary>
    public LineKind Kind { get; init; } = LineKind.Call;
}
