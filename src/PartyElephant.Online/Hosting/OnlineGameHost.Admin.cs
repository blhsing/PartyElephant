using PartyElephant.Core;
using PartyElephant.Online.Store;

namespace PartyElephant.Online.Hosting;

public sealed partial class OnlineGameHost
{
    /// <summary>The admin's live view (contract <c>GET /api/online/admin/state</c>): minigame, phase, players with their
    /// connection age and the time since their phone last spoke ("ping"). Any thread.</summary>
    public Task<object> AdminStateAsync() => Query(s =>
    {
        var view = s.GetView();
        long now = NowMs;
        var connOf = _connByPlayer.ToDictionary(kv => kv.Key, kv => _conns.GetValueOrDefault(kv.Value));
        var players = s.Players.Select(p =>
        {
            var c = connOf.GetValueOrDefault(p.Id);
            var pv = view.Players.FirstOrDefault(x => x.Id == p.Id);
            return new
            {
                id = p.Id,
                name = p.Name,
                avatarId = p.AvatarId,
                employeeId = PlayerStore.EmployeeIdOfKey(p.PlayerKey),
                isBot = p.IsBot,
                filler = p.Filler,
                connected = p.Connected,
                late = p.Late,
                left = p.Left,
                ready = p.Ready,
                points = pv?.Points ?? p.TotalPoints,
                rank = pv?.Rank ?? 0,
                ip = c?.Info.RemoteIp,
                userAgent = c?.Info.UserAgent,
                connectedSeconds = c is null ? (double?)null : Math.Round((now - c.ConnectedMs) / 1000.0, 1),
                lastMessageMs = c is null ? (long?)null : now - c.LastMessageMs,
            };
        }).ToList();
        return (object)new
        {
            gameId = s.State.GameId,
            phase = s.Phase,
            minigame = view.Minigame?.Id,
            round = view.Round,
            rounds = view.Rounds,
            phaseEndsIn = view.PhaseEndsIn,
            paused = view.Paused,
            pauseReasons = view.PauseReasons,
            perpetual = view.Perpetual,
            humansOnline = s.HumansOnline,
            connections = _conns.Count,
            tvViewers = _tvCount,
            watchers = _conns.Values.Count(c => c.Watching),
            players,
            settings = Settings,
        };
    });

    /// <summary>A signed-in player changed their preferences on the page: live connections use them from now on. Any thread.</summary>
    public void PrefsChanged(string employeeId, PlayerPrefs prefs) => Post(() =>
    {
        foreach (var c in _conns.Values)
            if (c.Identity?.EmployeeId == employeeId) c.Prefs = prefs;
    });
}
