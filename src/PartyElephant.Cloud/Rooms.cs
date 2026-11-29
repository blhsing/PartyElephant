using System.Buffers;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PartyElephant.Cloud;

/// <summary>Token bucket (messages and bytes). Not thread-safe: one per receive loop.</summary>
public sealed class RateLimiter(double msgPerSec, double msgBurst, double bytesPerSec, double bytesBurst)
{
    private readonly double _msgBurst = msgBurst, _bytesBurst = bytesBurst;
    private double _msgs = msgBurst, _bytes = bytesBurst;
    private long _last = Stopwatch.GetTimestamp();

    public bool Allow(int size)
    {
        var now = Stopwatch.GetTimestamp();
        var dt = (now - _last) / (double)Stopwatch.Frequency;
        _last = now;
        _msgs = Math.Min(_msgBurst, _msgs + dt * msgPerSec);
        _bytes = Math.Min(_bytesBurst, _bytes + dt * bytesPerSec);
        if (_msgs < 1 || _bytes < size) return false;
        _msgs -= 1;
        _bytes -= size;
        return true;
    }
}

public sealed class PhoneEntry(string peer, WsConnection conn, string ip)
{
    public string Peer { get; } = peer;
    public WsConnection Conn { get; } = conn;
    public string Ip { get; } = ip;
}

public sealed class Room(string code)
{
    public string Code { get; } = code;
    public readonly object Gate = new();
    public WsConnection? Host;          // guarded by Gate
    public byte[]? SecretHash;          // guarded by Gate
    public readonly Dictionary<string, PhoneEntry> Phones = new(); // guarded by Gate
}

/// <summary>In-memory rooms: one live host per room, its phones, and envelope routing. Stores nothing else.</summary>
public sealed partial class RoomRegistry(CloudOptions options, ILogger<RoomRegistry> log)
{
    private readonly ConcurrentDictionary<string, Room> _rooms = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, int> _phonesPerIp = new(StringComparer.Ordinal);

    [GeneratedRegex("^[A-Z0-9]{4,12}$")]
    private static partial Regex RoomPattern();

    public static string? NormalizeRoom(string? room)
    {
        var r = room?.Trim().ToUpperInvariant();
        return r is not null && RoomPattern().IsMatch(r) ? r : null;
    }

    /// <summary>For logs: never the whole room code.</summary>
    public static string Mask(string room) => room.Length <= 2 ? "**" : room[..2] + new string('*', room.Length - 2);

    public int RoomCount => _rooms.Count;
    public int PhoneCount => _rooms.Values.Sum(r => { lock (r.Gate) return r.Phones.Count; });

    public bool IsLive(string room) => _rooms.TryGetValue(room, out var r) && Volatile.Read(ref r.Host) is { IsClosing: false };

    public static byte[] HashSecret(string? secret) =>
        string.IsNullOrEmpty(secret) ? [] : SHA256.HashData(Encoding.UTF8.GetBytes(secret));

    public enum HostCheck { Ok, Conflict, Full }

    /// <summary>Quick pre-accept check: a live host with a different (or no) room secret blocks the room.</summary>
    public HostCheck CheckHost(string room, byte[] secretHash)
    {
        if (!_rooms.TryGetValue(room, out var r)) return _rooms.Count >= options.MaxRooms ? HostCheck.Full : HostCheck.Ok;
        lock (r.Gate)
        {
            if (r.Host is null || r.Host.IsClosing) return HostCheck.Ok;
            return SameSecret(r.SecretHash, secretHash) ? HostCheck.Ok : HostCheck.Conflict;
        }
    }

    private static bool SameSecret(byte[]? a, byte[] b) =>
        a is { Length: > 0 } && b.Length > 0 && CryptographicOperations.FixedTimeEquals(a, b);

    /// <summary>Makes <paramref name="host"/> the room's host. A previous live host is replaced only if it used the
    /// same room secret; its phones are closed (they reconnect to the new host).</summary>
    public Room? AttachHost(string room, byte[] secretHash, WsConnection host)
    {
        while (true)
        {
            var r = _rooms.GetOrAdd(room, c => new Room(c));
            List<PhoneEntry>? dropped = null;
            WsConnection? old;
            lock (r.Gate)
            {
                if (!_rooms.TryGetValue(room, out var cur) || !ReferenceEquals(cur, r)) continue; // removed meanwhile
                old = r.Host;
                if (old is { IsClosing: false } && !SameSecret(r.SecretHash, secretHash)) return null;
                r.Host = host;
                r.SecretHash = secretHash;
                if (old is not null && r.Phones.Count > 0) { dropped = [.. r.Phones.Values]; r.Phones.Clear(); }
            }
            old?.Close((WebSocketCloseStatus)CloseCodes.Replaced, "replaced");
            if (dropped is not null)
                foreach (var p in dropped) { ReleaseIp(p.Ip); p.Conn.Close((WebSocketCloseStatus)CloseCodes.HostLeft, "hostLeft"); }
            if (old is not null) log.LogInformation("room {Room}: host replaced", Mask(room));
            return r;
        }
    }

    public void DetachHost(Room r, WsConnection host)
    {
        List<PhoneEntry> dropped;
        lock (r.Gate)
        {
            if (!ReferenceEquals(r.Host, host)) return; // already replaced
            r.Host = null;
            dropped = [.. r.Phones.Values];
            r.Phones.Clear();
            _rooms.TryRemove(new KeyValuePair<string, Room>(r.Code, r));
        }
        foreach (var p in dropped) { ReleaseIp(p.Ip); p.Conn.Close((WebSocketCloseStatus)CloseCodes.HostLeft, "hostLeft"); }
    }

    public enum JoinResult { Ok, NoHost, RoomFull, IpLimit }

    public JoinResult AddPhone(string room, PhoneEntry phone, string ua, out Room? joined)
    {
        joined = null;
        if (!_rooms.TryGetValue(room, out var r)) return JoinResult.NoHost;
        var perIp = _phonesPerIp.AddOrUpdate(phone.Ip, 1, (_, n) => n + 1);
        if (perIp > options.MaxPhonesPerIp) { ReleaseIp(phone.Ip); return JoinResult.IpLimit; }
        WsConnection host;
        lock (r.Gate)
        {
            if (r.Host is not { IsClosing: false } h) { ReleaseIp(phone.Ip); return JoinResult.NoHost; }
            if (r.Phones.Count >= options.MaxPhonesPerRoom) { ReleaseIp(phone.Ip); return JoinResult.RoomFull; }
            r.Phones[phone.Peer] = phone;
            host = h;
        }
        joined = r;
        host.TrySend(Envelope.Write(w =>
        {
            w.WriteString("t", "open");
            w.WriteString("peer", phone.Peer);
            w.WriteString("ip", phone.Ip);
            w.WriteString("ua", ua.Length > 300 ? ua[..300] : ua);
        }));
        return JoinResult.Ok;
    }

    public void RemovePhone(Room r, PhoneEntry phone)
    {
        WsConnection? host;
        lock (r.Gate)
        {
            if (!r.Phones.TryGetValue(phone.Peer, out var cur) || !ReferenceEquals(cur, phone)) return;
            r.Phones.Remove(phone.Peer);
            host = r.Host;
        }
        ReleaseIp(phone.Ip);
        host?.TrySend(Envelope.Write(w => { w.WriteString("t", "close"); w.WriteString("peer", phone.Peer); }));
    }

    private void ReleaseIp(string ip)
    {
        while (_phonesPerIp.TryGetValue(ip, out var n))
        {
            if (n <= 1 ? _phonesPerIp.TryRemove(new KeyValuePair<string, int>(ip, n)) : _phonesPerIp.TryUpdate(ip, n - 1, n)) return;
        }
    }

    /// <summary>Phone → host: wraps the phone's envelope with its peer id.</summary>
    public bool ToHost(Room r, string peer, string type, string? payloadName, JsonElement payload)
    {
        WsConnection? host;
        lock (r.Gate) host = r.Host;
        if (host is null) return false;
        return host.TrySend(Envelope.Write(w =>
        {
            w.WriteString("t", type);
            w.WriteString("peer", peer);
            if (payloadName is not null) { w.WritePropertyName(payloadName); payload.WriteTo(w); }
        }));
    }

    public PhoneEntry? FindPhone(Room r, string peer)
    {
        lock (r.Gate) return r.Phones.GetValueOrDefault(peer);
    }
}

public static class Envelope
{
    public static byte[] Write(Action<Utf8JsonWriter> body)
    {
        var buf = new ArrayBufferWriter<byte>(256);
        using (var w = new Utf8JsonWriter(buf))
        {
            w.WriteStartObject();
            body(w);
            w.WriteEndObject();
        }
        return buf.WrittenSpan.ToArray();
    }

    public static string NewPeerId()
    {
        Span<byte> b = stackalloc byte[9];
        RandomNumberGenerator.Fill(b);
        return Convert.ToBase64String(b).Replace('+', '-').Replace('/', '_');
    }
}
