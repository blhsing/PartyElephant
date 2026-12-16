using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PartyElephant.Server.Online;

/// <summary>A signed-in TMC player as the laptop's token says.</summary>
public sealed record TmcIdentity(string EmployeeId, string Name, DateTimeOffset IssuedAt);

/// <summary>
/// The laptop's own sign-in token for TMC mode: after the online service verified a phone's account once, the phone keeps this token
/// (localStorage) and sends it in every <c>hello</c> (<c>auth</c>), so a reconnect or a reload never asks for the password again. HMAC-SHA256
/// with a random per-install secret (<c>tmctoken.key</c> in the data folder); valid <see cref="Lifetime"/>. The password is never kept.
/// </summary>
public sealed class TmcTokens
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(60);

    private readonly byte[] _secret;
    private readonly Func<DateTimeOffset> _clock;

    public TmcTokens(byte[] secret, Func<DateTimeOffset>? clock = null)
    {
        if (secret.Length < 16) throw new ArgumentException("secret too short", nameof(secret));
        _secret = secret;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    /// <summary>The install's secret from <c>tmctoken.key</c> (made on first use).</summary>
    public static TmcTokens ForDataDir(string dataDir, Func<DateTimeOffset>? clock = null)
    {
        var path = Path.Combine(dataDir, "tmctoken.key");
        byte[]? secret = null;
        try { if (File.Exists(path)) secret = Convert.FromBase64String(File.ReadAllText(path).Trim()); }
        catch (Exception) { secret = null; }
        if (secret is not { Length: >= 32 })
        {
            secret = RandomNumberGenerator.GetBytes(32);
            try { Directory.CreateDirectory(dataDir); File.WriteAllText(path, Convert.ToBase64String(secret)); } catch (Exception) { /* this run only */ }
        }
        return new TmcTokens(secret, clock);
    }

    private sealed record Payload(string E, string N, long T);

    public string Issue(string employeeId, string name)
    {
        var body = B64(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new Payload(employeeId, name, _clock().ToUnixTimeSeconds()))));
        return body + "." + B64(Sign(body));
    }

    /// <summary>The identity of a valid, unexpired token; null otherwise.</summary>
    public TmcIdentity? Verify(string? token)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 2048) return null;
        int dot = token.IndexOf('.');
        if (dot <= 0 || dot == token.Length - 1) return null;
        var body = token[..dot];
        byte[] sig;
        try { sig = UnB64(token[(dot + 1)..]); } catch (FormatException) { return null; }
        if (!CryptographicOperations.FixedTimeEquals(sig, Sign(body))) return null;
        try
        {
            var p = JsonSerializer.Deserialize<Payload>(UnB64(body));
            if (p is null || string.IsNullOrWhiteSpace(p.E)) return null;
            var at = DateTimeOffset.FromUnixTimeSeconds(p.T);
            var now = _clock();
            if (now - at > Lifetime || at - now > TimeSpan.FromHours(1)) return null;
            return new TmcIdentity(p.E, p.N ?? "", at);
        }
        catch (Exception) { return null; }
    }

    private byte[] Sign(string body) => HMACSHA256.HashData(_secret, Encoding.ASCII.GetBytes(body));

    private static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] UnB64(string s)
    {
        s = s.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(s + new string('=', (4 - s.Length % 4) % 4));
    }
}
