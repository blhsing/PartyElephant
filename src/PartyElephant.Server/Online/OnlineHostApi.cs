using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using PartyElephant.Core.Broadcast;

namespace PartyElephant.Server.Online;

/// <summary>Outcome of a TMC sign-in check through the online service.</summary>
public enum TmcVerifyStatus
{
    Ok,
    /// <summary>Wrong account or password.</summary>
    BadLogin,
    /// <summary>The service did not answer (network, timeout, 5xx).</summary>
    Unreachable,
    /// <summary>No host key entered on this laptop.</summary>
    NotConfigured,
    /// <summary>Too many attempts (the service's or ours).</summary>
    Throttled,
    /// <summary>The service refused the laptop (wrong host key: 401/403).</summary>
    Rejected,
}

public sealed record TmcVerifyResult(TmcVerifyStatus Status, string? EmployeeId = null, string? Name = null);

/// <summary>A player's remembered choices on the online service (PUT /api/online/me/prefs).</summary>
public sealed record OnlinePrefs(string? Avatar, string? Car, int? Paint, string? Talent, string? Lang);

/// <summary>One player from <c>GET /api/online/host/players</c>: prefs and the history counted into an <see cref="OnlineRecord"/>.</summary>
public sealed record OnlineProfile(string EmployeeId, string? Name, OnlinePrefs? Prefs, OnlineRecord? Record);

public enum OnlineUploadStatus
{
    Ok,
    /// <summary>Try again later (network, timeout, 5xx, 401/403/408/429).</summary>
    Retry,
    /// <summary>The service refused the body for good (another 4xx): keep it aside, never resend.</summary>
    Drop,
}

/// <summary>
/// The party laptop's side of the online service's host API (docs/ONLINE_CONTRACT.md "Host", docs/TMC_LAPTOP_MODE.md), header
/// <c>X-PE-Host-Key</c>. Only used in TMC mode; with <see cref="PartyElephant.Core.GameSettings.RequireTmcAuth"/> off nothing calls it.
/// </summary>
public interface IOnlineHostApi
{
    Task<TmcVerifyResult> VerifyAsync(string account, string password, CancellationToken ct);
    /// <summary>The profiles of these employees (missing ones are left out); null when the call failed.</summary>
    Task<IReadOnlyList<OnlineProfile>?> PlayersAsync(IReadOnlyCollection<string> employeeIds, CancellationToken ct);
    /// <summary>Uploads one results body (<c>POST /api/online/host/results</c>).</summary>
    Task<OnlineUploadStatus> UploadResultsAsync(string json, CancellationToken ct);
}

/// <summary>Parses the host API's answers. Tolerant: unknown fields are ignored, missing ones are null.</summary>
public static class OnlineHostJson
{
    private static string? S(JsonElement e, params string[] names)
    {
        if (e.ValueKind != JsonValueKind.Object) return null;
        foreach (var n in names)
            if (e.TryGetProperty(n, out var v))
            {
                if (v.ValueKind == JsonValueKind.String) return v.GetString();
                if (v.ValueKind == JsonValueKind.Number) return v.GetRawText();
            }
        return null;
    }

    private static int? I(JsonElement e, params string[] names)
    {
        if (e.ValueKind != JsonValueKind.Object) return null;
        foreach (var n in names)
            if (e.TryGetProperty(n, out var v))
            {
                if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i)) return i;
                if (v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), out var j)) return j;
            }
        return null;
    }

    /// <summary><c>{ok, employeeId, name}</c> of the verify call.</summary>
    public static TmcVerifyResult ParseVerify(JsonElement e)
    {
        bool ok = e.ValueKind == JsonValueKind.Object && e.TryGetProperty("ok", out var o) && o.ValueKind == JsonValueKind.True;
        var id = S(e, "employeeId", "id");
        if (!ok || string.IsNullOrWhiteSpace(id)) return new(TmcVerifyStatus.BadLogin);
        return new(TmcVerifyStatus.Ok, id.Trim(), S(e, "name", "displayName")?.Trim());
    }

    /// <summary>
    /// <c>{players:[{employeeId, name, prefs:{avatar, car, paint, talent, lang}, history:[{game, place, points, field, at, source}]}]}</c>
    /// (also a bare array, and <c>history:{rounds:[...]}</c>).
    /// </summary>
    public static List<OnlineProfile> ParsePlayers(JsonElement root, DateTimeOffset now)
    {
        var list = new List<OnlineProfile>();
        var arr = root.ValueKind == JsonValueKind.Array ? root
            : root.ValueKind == JsonValueKind.Object && root.TryGetProperty("players", out var ps) && ps.ValueKind == JsonValueKind.Array ? ps : default;
        if (arr.ValueKind != JsonValueKind.Array) return list;
        foreach (var p in arr.EnumerateArray())
        {
            var id = S(p, "employeeId", "id")?.Trim();
            if (string.IsNullOrEmpty(id)) continue;
            var name = S(p, "name", "displayName");
            OnlinePrefs? prefs = null;
            if (p.TryGetProperty("prefs", out var pr) && pr.ValueKind == JsonValueKind.Object)
                prefs = new OnlinePrefs(S(pr, "avatar", "avatarId"), S(pr, "car"), I(pr, "paint"), S(pr, "talent"), S(pr, "lang"));
            OnlineRecord? record = null;
            if (p.TryGetProperty("history", out var h))
            {
                var rounds = h.ValueKind == JsonValueKind.Array ? h
                    : h.ValueKind == JsonValueKind.Object && h.TryGetProperty("rounds", out var hr) && hr.ValueKind == JsonValueKind.Array ? hr : default;
                if (rounds.ValueKind == JsonValueKind.Array)
                    record = OnlineRecord.FromRounds(id, name, rounds.EnumerateArray().Select(ParseRound).OfType<OnlineRound>(), now);
            }
            list.Add(new OnlineProfile(id, name, prefs, record));
        }
        return list;
    }

    private static OnlineRound? ParseRound(JsonElement r)
    {
        var game = S(r, "game", "minigame", "minigameId");
        int place = I(r, "place", "rank") ?? 0;
        if (string.IsNullOrEmpty(game) || place < 1) return null;
        var when = S(r, "at", "date", "finishedAt");
        var at = DateTimeOffset.TryParse(when, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var d) ? d : DateTimeOffset.MinValue;
        return new OnlineRound(game, place, I(r, "points") ?? 0, I(r, "field", "players") ?? 0, at, S(r, "source") ?? "online");
    }
}

/// <summary>The real host API client: HTTPS to the online service (Azure front by default), 10 s per call, the host key from <see cref="HostKeyStore"/>.</summary>
public sealed class OnlineHostClient : IOnlineHostApi
{
    private static readonly HttpClient Http = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5), ConnectTimeout = TimeSpan.FromSeconds(6) })
    { Timeout = TimeSpan.FromSeconds(10) };

    private readonly Func<string> _baseUrl;
    private readonly Func<string?> _hostKey;
    private readonly Func<DateTimeOffset> _clock;

    public OnlineHostClient(Func<string> baseUrl, Func<string?> hostKey, Func<DateTimeOffset>? clock = null)
    {
        _baseUrl = baseUrl;
        _hostKey = hostKey;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    private HttpRequestMessage Request(HttpMethod method, string path, string? key, string? json = null)
    {
        var req = new HttpRequestMessage(method, new Uri(new Uri(_baseUrl()), path));
        req.Headers.Add("X-PE-Host-Key", key);
        req.Headers.Add("X-PE", "1");
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (json is not null) req.Content = new StringContent(json, Encoding.UTF8, "application/json");
        return req;
    }

    public async Task<TmcVerifyResult> VerifyAsync(string account, string password, CancellationToken ct)
    {
        if (_hostKey() is not { Length: > 0 } key) return new(TmcVerifyStatus.NotConfigured);
        try
        {
            var body = JsonSerializer.Serialize(new { account, password });
            using var req = Request(HttpMethod.Post, "api/online/host/auth/verify", key, body);
            using var res = await Http.SendAsync(req, ct).ConfigureAwait(false);
            if (res.StatusCode == HttpStatusCode.TooManyRequests) return new(TmcVerifyStatus.Throttled);
            if (res.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
                return new(await SaysBadLogin(res, ct).ConfigureAwait(false) ? TmcVerifyStatus.BadLogin : TmcVerifyStatus.Rejected);
            if (res.StatusCode == HttpStatusCode.BadRequest) return new(TmcVerifyStatus.BadLogin);
            if (!res.IsSuccessStatusCode) return new(TmcVerifyStatus.Unreachable);
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
            return OnlineHostJson.ParseVerify(doc.RootElement);
        }
        catch (Exception) { return new(TmcVerifyStatus.Unreachable); }   // network, timeout, HTML error page: never the password in a log
    }

    /// <summary>A 401/403 that is about the account (a JSON body with ok:false), not about the host key.</summary>
    private static async Task<bool> SaysBadLogin(HttpResponseMessage res, CancellationToken ct)
    {
        try
        {
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.False;
        }
        catch (Exception) { return false; }
    }

    public async Task<IReadOnlyList<OnlineProfile>?> PlayersAsync(IReadOnlyCollection<string> employeeIds, CancellationToken ct)
    {
        if (_hostKey() is not { Length: > 0 } key || employeeIds.Count == 0) return null;
        try
        {
            var ids = string.Join(",", employeeIds.Select(Uri.EscapeDataString));
            using var req = Request(HttpMethod.Get, "api/online/host/players?ids=" + ids, key);
            using var res = await Http.SendAsync(req, ct).ConfigureAwait(false);
            if (!res.IsSuccessStatusCode) return null;
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
            return OnlineHostJson.ParsePlayers(doc.RootElement, _clock());
        }
        catch (Exception) { return null; }
    }

    public async Task<OnlineUploadStatus> UploadResultsAsync(string json, CancellationToken ct)
    {
        if (_hostKey() is not { Length: > 0 } key) return OnlineUploadStatus.Retry;
        try
        {
            using var req = Request(HttpMethod.Post, "api/online/host/results", key, json);
            using var res = await Http.SendAsync(req, ct).ConfigureAwait(false);
            return Classify(res.StatusCode);
        }
        catch (Exception) { return OnlineUploadStatus.Retry; }
    }

    public static OnlineUploadStatus Classify(HttpStatusCode code)
    {
        int c = (int)code;
        if (c is >= 200 and < 300 or 409) return OnlineUploadStatus.Ok;   // 409: that round is there already
        if (c is 401 or 403 or 408 or 429 || c >= 500) return OnlineUploadStatus.Retry;
        return c is >= 400 and < 500 ? OnlineUploadStatus.Drop : OnlineUploadStatus.Retry;
    }
}
