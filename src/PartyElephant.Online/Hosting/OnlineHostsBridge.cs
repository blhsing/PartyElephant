using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using PartyElephant.Core;
using PartyElephant.Core.Minigames;
using PartyElephant.Online.Hosts;

namespace PartyElephant.Online.Hosting;

/// <summary>
/// Feeds the online hosts (<see cref="IOnlineHosts"/>, the <c>Hosts/</c> project) from the game loop: the roster when it changes,
/// the screen (<see cref="HostsPhase"/>), round start, the frame events of the round being played (~10/s; the sims keep events in
/// their snapshots for 20 ticks), scored rounds and finished rotations, and a tick. Their lines go out as <c>say</c>.
/// </summary>
public sealed class OnlineHostsBridge(IOnlineHosts hosts, Func<double>? clock = null) : IHostsBridge, IDisposable
{
    public const int FrameEveryMs = 100;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private bool _rosterDirty = true;
    private double _lastFrameAt = -1000;
    private Phase? _lastPhase;
    private static readonly ConcurrentDictionary<Type, PropertyInfo?> EvProps = new();

    public IOnlineHosts Hosts => hosts;
    /// <summary>Seconds on the hosts' steady clock (a test drives a simulated one).</summary>
    private double Now => clock?.Invoke() ?? _clock.Elapsed.TotalSeconds;

    public void Attach(IHostsBridgeContext context) =>
        hosts.Say += s => context.Say(new SayLine(s.Seat, s.Clip, s.Text, s.Ms, s.Lang, s.Cut, s.Name));

    public void Configure(HostsSettings settings) => hosts.Configure(settings);

    public void OnEvent(SessionEvent e, Session session)
    {
        switch (e.Name)
        {
            case "playerJoined" or "playerLeft" or "playerConnected" or "playerDisconnected" or "playerReturned" or "playerRenamed"
                or "botRenamed" or "playerKicked" or "rotationStarted" or "rotationReset" or "idle" or "newGame" or "restored":
                _rosterDirty = true;
                break;
        }
        if (e.Name is "phase" or "idle" or "rotationStarted" or "rotationReset") SyncPhase(session);
    }

    private void SyncPhase(Session s)
    {
        var phase = s.Phase;
        bool idle = s.Phase == Phase.Lobby && s.HumansOnline == 0;
        if (_lastPhase == phase && phase != Phase.Lobby) return;
        _lastPhase = phase;
        double now = Now;
        string? game = s.State.RoundIndex >= 0 && s.State.RoundIndex < s.State.Order.Count ? s.State.Order[s.State.RoundIndex] : null;
        switch (phase)
        {
            case Phase.Lobby or Phase.Finished:
                hosts.Phase(idle ? HostsPhase.Idle : HostsPhase.Lobby, now);
                break;
            case Phase.Pick or Phase.Practice:
                hosts.Phase(HostsPhase.Lobby, now, game);
                break;
            case Phase.Countdown:
                hosts.Phase(HostsPhase.Countdown, now, game);
                break;
            case Phase.Playing:
                if (game is not null) hosts.RoundStarted(game, now);
                hosts.Phase(HostsPhase.Playing, now, game);
                break;
            case Phase.RoundResults:
                hosts.Phase(HostsPhase.Results, now, game);
                break;
            case Phase.Podium:
                hosts.Phase(HostsPhase.Podium, now);
                break;
        }
    }

    public void OnTick(Session session, long nowMs)
    {
        double now = Now;
        if (_rosterDirty)
        {
            _rosterDirty = false;
            hosts.Roster(session.Players.Where(p => p.Registered && !p.Left)
                .Select(p => new HostsPlayer(p.Id, p.Name ?? "", p.PlayerKey, p.IsBot, p.Filler)).ToList(), now);
        }
        if (session.Phase == Phase.Playing && (now - _lastFrameAt) * 1000 >= FrameEveryMs && session.CurrentFrame() is { Practice: false } f)
        {
            _lastFrameAt = now;
            var events = EventsOf(f.Data);
            if (events.Count > 0) hosts.Frame(f.MinigameId, (int)f.Tick, events, now);
        }
        hosts.Tick(now);
    }

    /// <summary>The frame's <c>Ev</c> (every sim's frame record carries its recent <see cref="FrameEvent"/>s there).</summary>
    internal static IReadOnlyList<FrameEvent> EventsOf(object? frame)
    {
        if (frame is null) return [];
        var prop = EvProps.GetOrAdd(frame.GetType(), t => t.GetProperty("Ev") is { } p && typeof(IReadOnlyList<FrameEvent>).IsAssignableFrom(p.PropertyType) ? p : null);
        return prop?.GetValue(frame) as IReadOnlyList<FrameEvent> ?? [];
    }

    public void OnRoundFinished(RoundRecord round, Session session)
    {
        var placements = round.Participants
            .Select(p => new HostsStanding(p.PlayerId, p.Name, p.Place, p.Points, p.IsBot, p.Filler)).ToList();
        var standings = session.RotationStandings()
            .Select((s, i) => new HostsStanding(s.PlayerId, s.Name, i + 1, s.TotalPoints, s.IsBot, s.Filler)).ToList();
        hosts.RoundFinished(new HostsRound(round.MinigameId, round.Index + 1, placements, standings, PartyElephant.Core.SessionOptions.RoundBoardSeconds), Now);
    }

    public void OnRotationFinished(RotationRecord rotation, Session session) =>
        hosts.RotationFinished(rotation.Ranking.Select(r => new HostsStanding(r.PlayerId, r.Name, r.Place, r.Points, r.IsBot, r.Filler)).ToList(), Now);

    public async Task<Stream?> OpenClipAsync(string clipId, CancellationToken ct)
    {
        if (hosts.TryGetClip(clipId) is not { } clip || !File.Exists(clip.Path)) return null;
        await Task.CompletedTask;
        return new FileStream(clip.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 64 * 1024, useAsync: true);
    }

    public async Task<IReadOnlyDictionary<string, HealthCheck>> HealthAsync(CancellationToken ct)
    {
        var h = hosts.Health();
        HealthCheck tts;
        if (!h.VoiceEnabled) tts = HealthCheck.Disabled("voice off in settings");
        else if (!h.TtsKey) tts = HealthCheck.Down("no Tts:Key");
        else
        {
            var sw = Stopwatch.StartNew();
            bool speech;
            try { speech = await hosts.CheckSpeechAsync(ct).WaitAsync(TimeSpan.FromSeconds(5), ct); }
            catch (Exception) { speech = false; }
            string detail = $"{h.Tts}; {h.CachedClips} clips cached, {h.Rendered} rendered, {h.RenderFailures} failed, {h.LinesSaid} lines said"
                + (h.LastRenderError is { } err ? $"; last failure: {err}" : "");
            tts = speech ? (h.RenderFailures > 0 && h.RenderFailures * 4 > h.Rendered ? HealthCheck.Degraded(detail, sw.ElapsedMilliseconds) : HealthCheck.Ok(sw.ElapsedMilliseconds, detail))
                : HealthCheck.Down(detail, sw.ElapsedMilliseconds);
        }
        var writer = !h.WriterEnabled ? HealthCheck.Disabled("off in settings")
            : h.Writer.Contains("error", StringComparison.OrdinalIgnoreCase) || h.Writer.Contains("not configured", StringComparison.OrdinalIgnoreCase)
                ? HealthCheck.Degraded(h.Writer) : HealthCheck.Ok(null, h.Writer);
        return new Dictionary<string, HealthCheck> { ["tts"] = tts, ["writer"] = writer };
    }

    public void Dispose() => hosts.Dispose();
}
