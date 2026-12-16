using PartyElephant.Core;
using PartyElephant.Online.Store;

namespace PartyElephant.Online.Hosting;

public sealed partial class OnlineGameHost
{
    /// <summary>
    /// The admin's live view (<c>GET /api/online/admin/state</c>, the shape of tools/online-admin-mock.mjs): <c>{now, rotation, idle,
    /// minigames, index, minigame, phase, secondsLeft, minPlayers, players:[{employeeId, name, ping, status, lastMessageMs}],
    /// bots:[{name, skill}], standings:[{place, name, employeeId, isBot, gone, points, rounds}]}</c>. <c>phase</c> uses Core's Phase
    /// names; <c>status</c> is connected | late | spectating | disconnected; <c>ping</c> is null (the phone protocol has no
    /// server-side round trip), <c>lastMessageMs</c> is the time since the phone last spoke. Any thread.
    /// </summary>
    public Task<object> AdminStateAsync() => Query(s =>
    {
        var view = s.GetView();
        long now = NowMs;
        var st = s.State;
        bool idle = view.Perpetual?.Idle ?? (s.Phase == Phase.Lobby && s.HumansOnline == 0);
        bool inRotation = st.Order.Count > 0 && s.Phase != Phase.Lobby;
        var players = new List<object>();
        foreach (var p in s.Players.Where(p => !p.IsBot && p.Registered && !p.Left))
        {
            var c = _connByPlayer.TryGetValue(p.Id, out var cid) ? _conns.GetValueOrDefault(cid) : null;
            players.Add(new
            {
                employeeId = PlayerStore.EmployeeIdOfKey(p.PlayerKey),
                name = p.Name,
                ping = (int?)null,
                status = !p.Connected ? "disconnected" : p.Late ? "late" : "connected",
                lastMessageMs = c is null ? (long?)null : now - c.LastMessageMs,
            });
        }
        foreach (var c in _conns.Values.Where(c => c.Watching && c.Identity is not null))
            players.Add(new { employeeId = c.Identity!.EmployeeId, name = c.Identity.Name, ping = (int?)null, status = "spectating", lastMessageMs = (long?)(now - c.LastMessageMs) });
        var bots = s.Players.Where(p => p.IsBot && !p.Left).Select(p => new { name = p.Name, skill = s.EffectiveSkill(p).ToString() }).ToList();
        var standings = s.RotationStandings().Select((r, i) => new
        {
            place = i + 1,
            name = r.Name,
            employeeId = r.IsBot ? null : PlayerStore.EmployeeIdOfKey(r.PlayerKey),
            isBot = r.IsBot,
            gone = s.Player(r.PlayerId) is not { Left: false } pl || (!pl.IsBot && !pl.Connected),
            points = r.TotalPoints,
            rounds = r.RoundsPlayed,
        }).ToList();
        string? minigame = inRotation && Session.IsRoundPhase(s.Phase) && st.RoundIndex >= 0 && st.RoundIndex < st.Order.Count ? st.Order[st.RoundIndex] : null;
        return (object)new
        {
            now = DateTimeOffset.UtcNow,
            rotation = view.Perpetual?.Rotation ?? 0,
            idle,
            minigames = inRotation ? st.Order.ToList() : s.RotationMinigames().ToList(),
            index = inRotation ? st.RoundIndex : -1,
            minigame,
            phase = s.Phase.ToString(),
            secondsLeft = view.PhaseEndsIn is { } e ? Math.Ceiling(e) : (double?)null,
            minPlayers = Settings.MinPlayers,
            players,
            bots,
            standings,
            humansOnline = s.HumansOnline,
            connections = _conns.Count,
            tvViewers = _tvCount,
        };
    });

    /// <summary>Known minigames with their names (the admin's settings form).</summary>
    public Task<List<object>> KnownMinigamesAsync() => Query(s =>
        s.Options.KnownMinigames().Select(id => (object)new { id, nameEn = s.InfoFor(id)?.NameEn ?? id, nameZh = s.InfoFor(id)?.NameZh ?? id }).ToList());

    /// <summary>A signed-in player changed their preferences on the page: live connections use them from now on. Any thread.</summary>
    public void PrefsChanged(string employeeId, PlayerPrefs prefs) => Post(() =>
    {
        foreach (var c in _conns.Values)
            if (c.Identity?.EmployeeId == employeeId) c.Prefs = prefs;
    });
}
