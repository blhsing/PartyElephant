using System.Globalization;
using System.Text.Json;
using PartyElephant.Online.Store;

namespace PartyElephant.Online.Api;

/// <summary>One round of a party game's results upload.</summary>
public sealed record PartyRound(string GameId, int Round, string Game, int Field, DateTimeOffset At, IReadOnlyList<RoundEntry> Players);

/// <summary>
/// The party laptop's results body (<c>POST /api/online/host/results</c>, docs/TMC_LAPTOP_MODE.md "Results upload"):
/// <c>{source:"party", gameId, rounds:[{key, round, game, at, field, players:[{employeeId, name, place, points}]}]}</c>. Tolerant like the
/// laptop's own parser: numbers as strings, <c>index</c>/<c>minigame</c>/<c>results</c>/<c>id</c> aliases. A round is identified by the
/// game id and round number (the laptop's <c>key</c> is "{gameId}-r{round}"), so a re-sent round is recognised.
/// </summary>
public static class PartyResults
{
    /// <summary>The rounds of the body (players without a valid employee id left out); null when the body is not a results object.</summary>
    public static List<PartyRound>? Parse(JsonElement body)
    {
        if (body.ValueKind != JsonValueKind.Object) return null;
        var gameId = S(body, "gameId")?.Trim();
        if (!body.TryGetProperty("rounds", out var rounds) || rounds.ValueKind != JsonValueKind.Array) return null;
        var list = new List<PartyRound>();
        foreach (var r in rounds.EnumerateArray())
        {
            if (r.ValueKind != JsonValueKind.Object) continue;
            var key = S(r, "key")?.Trim();
            int? round = I(r, "round", "index");
            var game = S(r, "game", "minigame")?.Trim();
            var gid = gameId;
            if (string.IsNullOrEmpty(gid) && key is not null && key.LastIndexOf("-r", StringComparison.Ordinal) is var k and > 0) gid = key[..k];
            if (round is null && key is not null && key.LastIndexOf("-r", StringComparison.Ordinal) is var k2 and > 0
                && int.TryParse(key[(k2 + 2)..], out var kr)) round = kr;
            if (string.IsNullOrEmpty(gid) || gid.Length > 64 || round is null || string.IsNullOrEmpty(game) || game.Length > 32) continue;
            var players = new List<RoundEntry>();
            if ((r.TryGetProperty("players", out var ps) || r.TryGetProperty("results", out ps)) && ps.ValueKind == JsonValueKind.Array)
                foreach (var p in ps.EnumerateArray())
                {
                    var id = S(p, "employeeId", "id")?.Trim();
                    if (!OnlineApi.IsEmployeeId(id) || I(p, "place", "rank") is not { } place) continue;
                    players.Add(new RoundEntry(id!, place, I(p, "points") ?? 0, S(p, "name", "displayName")));
                }
            var at = S(r, "at", "date") is { } a && DateTimeOffset.TryParse(a, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : DateTimeOffset.UtcNow;
            list.Add(new PartyRound(gid, round.Value, game, I(r, "field") ?? players.Count, at, players));
        }
        return list;
    }

    private static string? S(JsonElement e, params string[] names)
    {
        foreach (var n in names)
            if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty(n, out var v))
                return v.ValueKind switch { JsonValueKind.String => v.GetString(), JsonValueKind.Number => v.GetRawText(), _ => null };
        return null;
    }

    private static int? I(JsonElement e, params string[] names)
    {
        foreach (var n in names)
            if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty(n, out var v))
            {
                if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i)) return i;
                if (v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var j)) return j;
            }
        return null;
    }
}
