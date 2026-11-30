using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;

namespace PartyElephant.Server.Portal;

/// <summary>Thread-safe joined-phone registry. When a MAC lookup is available, a joined IP that now belongs to a
/// different MAC (address reused by DHCP) counts as not joined.</summary>
public sealed class CaptiveClients(Func<string, string?>? macLookup = null) : ICaptiveClients
{
    private readonly record struct Join(string? Mac, bool Popup);
    private readonly ConcurrentDictionary<string, Join> _joined = new();   // ip → mac at join time, popup client
    private readonly ConcurrentDictionary<string, string> _tokenToIp = new();
    private readonly ConcurrentDictionary<string, string> _ipToToken = new();

    private string? _room;

    /// <summary>Explicitly set code, else <see cref="RoomCodeProvider"/>.</summary>
    public string? RoomCode
    {
        get => _room ?? Safe(RoomCodeProvider);
        set => _room = value;
    }

    /// <summary>Reads the current room code from the game (set by the server module).</summary>
    public Func<string?>? RoomCodeProvider { get; set; }

    private static string? Safe(Func<string?>? f)
    {
        try { return f?.Invoke(); } catch { return null; }
    }
    public string? Problem { get; internal set; }

    public void MarkJoined(string ip, bool popup = false)
    {
        ip = Normalize(ip);
        _joined[ip] = new Join(Lookup(ip), popup);
    }

    public void MarkLeft(string ip) => _joined.TryRemove(Normalize(ip), out _);

    public bool MarkJoinedByToken(string token)
    {
        if (!_tokenToIp.TryGetValue(token, out var ip)) return false;
        MarkJoined(ip);
        return true;
    }

    public bool IsJoined(string ip) => Current(ip) is not null;

    public bool IsJoinedInPopup(string ip) => Current(ip) is { Popup: true };

    private Join? Current(string ip)
    {
        ip = Normalize(ip);
        if (!_joined.TryGetValue(ip, out var j)) return null;
        if (j.Mac is not null && Lookup(ip) is { } now && now != j.Mac)
        {
            _joined.TryRemove(ip, out _);
            return null;
        }
        return j;
    }

    public void Clear()
    {
        _joined.Clear();
        _tokenToIp.Clear();
        _ipToToken.Clear();
    }

    public IReadOnlyCollection<string> JoinedIps => _joined.Keys.ToList();

    /// <summary>Stable token for a phone IP (handed out in redirects when enabled).</summary>
    public string TokenFor(string ip)
    {
        ip = Normalize(ip);
        return _ipToToken.GetOrAdd(ip, i =>
        {
            var t = Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();
            _tokenToIp[t] = i;
            return t;
        });
    }

    private string? Lookup(string ip)
    {
        try { return macLookup?.Invoke(ip); } catch { return null; }
    }

    public static string Normalize(string ip) =>
        IPAddress.TryParse(ip, out var a) ? (a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : a).ToString() : ip;
}
