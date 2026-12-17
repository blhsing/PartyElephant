using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace PartyElephant.Online.Auth;

/// <summary>A signed-in TMC employee (from the <c>pe_auth</c> token).</summary>
public sealed record TmcIdentity(string EmployeeId, string Name)
{
    /// <summary>The session's player key in TMC mode (contract "Identity").</summary>
    public string PlayerKey => "tmc:" + EmployeeId;
}

/// <summary>
/// The TMC sign-in session (contract "Auth"): a signed token, kept in the HttpOnly cookie <c>pe_auth</c> (60 days, path
/// <c>/PartyElephant</c>) and also accepted as <c>hello.auth</c> or the WebSocket's <c>?auth=</c>. Token =
/// <c>v1.&lt;base64url payload&gt;.&lt;base64url HMAC-SHA256&gt;</c> with the secret <c>Cookie:Key</c> (an ephemeral random key when it is not
/// configured: sign-ins then last until a restart).
/// </summary>
public sealed class TmcAuth
{
    public const string CookieName = "pe_auth";
    private readonly byte[] _key;
    private readonly OnlineOptions _options;
    private readonly TimeProvider _time;

    public TmcAuth(IConfiguration config, IOptions<OnlineOptions> options, ILogger<TmcAuth> log, TimeProvider? time = null)
    {
        _options = options.Value;
        _time = time ?? TimeProvider.System;
        var k = config["Cookie:Key"];
        if (string.IsNullOrEmpty(k))
        {
            _key = RandomNumberGenerator.GetBytes(32);
            log.LogWarning("Cookie:Key is not configured: sign-ins will not survive a restart");
        }
        else _key = SHA256.HashData(Encoding.UTF8.GetBytes(k));
    }

    public TimeSpan Lifetime => TimeSpan.FromDays(Math.Max(1, _options.CookieDays));

    private sealed record Payload(string E, string N, long Iat, long Exp);

    public string Issue(TmcIdentity id)
    {
        var now = _time.GetUtcNow();
        var payload = JsonSerializer.SerializeToUtf8Bytes(new Payload(id.EmployeeId, id.Name, now.ToUnixTimeSeconds(), (now + Lifetime).ToUnixTimeSeconds()),
            JsonSerializerOptions.Web);
        var body = "v1." + B64(payload);
        return body + "." + B64(HMACSHA256.HashData(_key, Encoding.ASCII.GetBytes(body)));
    }

    public TmcIdentity? Validate(string? token)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 2048) return null;
        var parts = token.Split('.');
        if (parts.Length != 3 || parts[0] != "v1") return null;
        byte[] sig, payload;
        try { sig = FromB64(parts[2]); payload = FromB64(parts[1]); }
        catch (FormatException) { return null; }
        var expected = HMACSHA256.HashData(_key, Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]));
        if (!CryptographicOperations.FixedTimeEquals(sig, expected)) return null;
        try
        {
            var p = JsonSerializer.Deserialize<Payload>(payload, JsonSerializerOptions.Web);
            if (p is null || string.IsNullOrEmpty(p.E) || p.Exp < _time.GetUtcNow().ToUnixTimeSeconds()) return null;
            return new TmcIdentity(p.E, p.N ?? p.E);
        }
        catch (JsonException) { return null; }
    }

    /// <summary>The identity of a request: the cookie, else <c>?auth=</c> (browsers that drop cookies on WebSockets).</summary>
    public TmcIdentity? FromRequest(HttpContext ctx) =>
        Validate(ctx.Request.Cookies[CookieName]) ?? Validate(ctx.Request.Query["auth"].FirstOrDefault());

    public string? TokenFromRequest(HttpContext ctx) =>
        Validate(ctx.Request.Cookies[CookieName]) is not null ? ctx.Request.Cookies[CookieName] : ctx.Request.Query["auth"].FirstOrDefault();

    public void WriteCookie(HttpContext ctx, string token) =>
        ctx.Response.Cookies.Append(CookieName, token, CookieOptions(ctx, Lifetime));

    public void ClearCookie(HttpContext ctx) => ctx.Response.Cookies.Delete(CookieName, CookieOptions(ctx, null));

    private CookieOptions CookieOptions(HttpContext ctx, TimeSpan? life) => new()
    {
        HttpOnly = true,
        Secure = IsHttps(ctx),
        SameSite = SameSiteMode.Lax,
        Path = string.IsNullOrEmpty(_options.PathBase) ? "/" : _options.PathBase,
        MaxAge = life,
        IsEssential = true,
    };

    /// <summary>https at the client: directly, or behind the Azure front / IIS (X-Forwarded-Proto).</summary>
    public static bool IsHttps(HttpContext ctx) =>
        ctx.Request.IsHttps || string.Equals(ctx.Request.Headers["X-Forwarded-Proto"].FirstOrDefault()?.Split(',')[0].Trim(), "https", StringComparison.OrdinalIgnoreCase);

    /// <summary>The client's address (the first X-Forwarded-For hop when the request came through a local proxy).</summary>
    public static string ClientAddress(HttpContext ctx)
    {
        var remote = ctx.Connection.RemoteIpAddress;
        if (remote is null || System.Net.IPAddress.IsLoopback(remote))
        {
            // Azure App Service: the front end's X-Client-IP (Online:ClientIpHeader), which a browser cannot set, unlike the first
            // X-Forwarded-For hop; "ip:port" and "[v6]:port" lose the port
            if (ctx.RequestServices?.GetService<IOptions<OnlineOptions>>()?.Value.ClientIpHeader is { Length: > 0 } h
                && ctx.Request.Headers[h].FirstOrDefault()?.Trim() is { Length: > 0 } raw)
            {
                if (System.Net.IPAddress.TryParse(raw, out var ip)) return ip.ToString();
                if (System.Net.IPEndPoint.TryParse(raw, out var ep)) return ep.Address.ToString();
                return raw;
            }
            var fwd = ctx.Request.Headers["X-Forwarded-For"].FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(fwd)) return fwd.Split(',')[0].Trim();
        }
        return remote?.ToString() ?? "";
    }

    private static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] FromB64(string s)
    {
        s = s.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '='));
    }
}

/// <summary>
/// Failed sign-ins, as ImageEditor's SignInThrottle: per address and account (5) and per address (20) in a ten-minute window.
/// In memory (one service instance). Successful sign-ins clear the account's count.
/// </summary>
public sealed class SignInThrottle(TimeProvider? time = null)
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(10);
    public const int PerAccount = 5, PerAddress = 20;
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, (int Count, DateTimeOffset Since)> _fails = new();

    private int Count(string key)
    {
        if (!_fails.TryGetValue(key, out var v)) return 0;
        if (_time.GetUtcNow() - v.Since > Window) { _fails.TryRemove(key, out _); return 0; }
        return v.Count;
    }

    private static string AccountKey(string client, string account) => client + "|" + account.Trim().ToLowerInvariant();

    public bool Blocked(string client, string account) =>
        Count(AccountKey(client, account)) >= PerAccount || Count(client + "|*") >= PerAddress;

    public void Fail(string client, string account)
    {
        var now = _time.GetUtcNow();
        foreach (var key in new[] { AccountKey(client, account), client + "|*" })
            _fails.AddOrUpdate(key, _ => (1, now), (_, v) => now - v.Since > Window ? (1, now) : (v.Count + 1, v.Since));
        if (_fails.Count > 50_000) // never grows without bound
            foreach (var (k, v) in _fails) if (now - v.Since > Window) _fails.TryRemove(k, out _);
    }

    public void Clear(string client, string account) => _fails.TryRemove(AccountKey(client, account), out _);
}
