using PartyElephant.Core;

namespace PartyElephant.Online.Hosting;

/// <summary>A host line for phones and the TV view (contract: <c>{t:'say', seat:'pbp'|'col', clip, text, ms, lang, name}</c>).
/// <see cref="Clip"/> is served at <c>/api/online/speech/{clip}.ogg</c> (null: caption only). <see cref="Lang"/> (<c>zh-TW</c> |
/// <c>en</c>; null = everyone): only listeners with that language get the line. <see cref="Cut"/>: the line cuts the one
/// playing (clients stop it). <see cref="Name"/>: the host's display name (its voice's label; null: the TV shows the seat).</summary>
public sealed record SayLine(string Seat, string? Clip, string Text, int Ms, string? Lang = null, bool Cut = false, string? Name = null);

/// <summary>What the game host gives the hosts bridge.</summary>
public interface IHostsBridgeContext
{
    /// <summary>Send a line to the phones and TV views of its language (any thread).</summary>
    void Say(SayLine line);
    /// <summary>Run work on the game loop thread, with the session (any thread). Keep it quick.</summary>
    void Post(Action<Session> action);
}

/// <summary>
/// The game host's hook for the online hosts and their speech. The hosts themselves are the <c>Hosts/</c> component (another
/// helper's project, <c>PartyElephant.Online.Hosts</c>); an adapter implementing this interface feeds it from the 60 Hz loop and
/// is registered instead of <see cref="NullHostsBridge"/> (the default when that project is not present). Every call but
/// <see cref="OpenClipAsync"/> and <see cref="HealthAsync"/> comes from the loop thread and must be quick.
/// </summary>
public interface IHostsBridge
{
    /// <summary>Once, at startup.</summary>
    void Attach(IHostsBridgeContext context);
    /// <summary>A session event (round starting, phase, round results, rotation finished, ...). Don't keep the session.</summary>
    void OnEvent(SessionEvent e, Session session);
    /// <summary>After each publish of the loop (~60/s while ticking): the current frame is <c>session.CurrentFrame()</c>.</summary>
    void OnTick(Session session, long nowMs);
    /// <summary>A round was scored (<see cref="Session.RoundFinished"/>).</summary>
    void OnRoundFinished(RoundRecord round, Session session) { }
    /// <summary>A rotation ended (<see cref="Session.RotationFinished"/>).</summary>
    void OnRotationFinished(RotationRecord rotation, Session session) { }
    /// <summary>The admin switches (online settings <c>voiceEnabled</c> / <c>writerEnabled</c> / <c>hostLanguages</c>); also at startup.</summary>
    void Configure(bool voiceEnabled, bool writerEnabled, IReadOnlyList<string>? languages = null);
    /// <summary>A cached clip (Opus in Ogg) for <c>GET /api/online/speech/{clipId}.ogg</c>; null = not found.</summary>
    Task<Stream?> OpenClipAsync(string clipId, CancellationToken ct);
    /// <summary>Health lines for the admin (TTS, the writer, ...): name → status object.</summary>
    Task<IReadOnlyDictionary<string, HealthCheck>> HealthAsync(CancellationToken ct);
}

/// <summary>No hosts: silence, no clips.</summary>
public sealed class NullHostsBridge : IHostsBridge
{
    public void Attach(IHostsBridgeContext context) { }
    public void OnEvent(SessionEvent e, Session session) { }
    public void OnTick(Session session, long nowMs) { }
    public void Configure(bool voiceEnabled, bool writerEnabled, IReadOnlyList<string>? languages = null) { }
    public Task<Stream?> OpenClipAsync(string clipId, CancellationToken ct) => Task.FromResult<Stream?>(null);
    public Task<IReadOnlyDictionary<string, HealthCheck>> HealthAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<string, HealthCheck>>(new Dictionary<string, HealthCheck>
        {
            ["tts"] = HealthCheck.Disabled("no hosts"),
            ["writer"] = HealthCheck.Disabled("no hosts"),
        });
}

/// <summary>Extra admin health lines (the deploy helper's tunnel, ...). Register any number as singletons.</summary>
public interface IOnlineHealthProbe
{
    string Name { get; }
    Task<HealthCheck> CheckAsync(CancellationToken ct);
}

/// <summary>One line of the admin health view (<c>{state:'ok'|'degraded'|'down'|'disabled', ms, detail, checkedAt}</c>).</summary>
public sealed record HealthCheck(string State, long? Ms, string? Detail, DateTimeOffset CheckedAt)
{
    public static HealthCheck Ok(long? ms = null, string? detail = null) => new("ok", ms, detail, DateTimeOffset.UtcNow);
    public static HealthCheck Degraded(string? detail, long? ms = null) => new("degraded", ms, detail, DateTimeOffset.UtcNow);
    public static HealthCheck Down(string? detail, long? ms = null) => new("down", ms, detail, DateTimeOffset.UtcNow);
    public static HealthCheck Disabled(string? detail) => new("disabled", null, detail, DateTimeOffset.UtcNow);
}
