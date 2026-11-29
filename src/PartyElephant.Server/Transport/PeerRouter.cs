using System.Buffers;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using PartyElephant.Server.Contracts;

namespace PartyElephant.Server.Transport;

/// <summary>Something that reaches phones' signaling sockets: the Azure host socket (<see cref="CloudHostLink"/>)
/// or the local dev endpoint. Peers are phone sockets; envelopes are PROTOCOL §4/§5.</summary>
public interface IPeerUplink
{
    /// <summary>"cloud" or "local".</summary>
    string Kind { get; }

    /// <summary>Sends <c>{"t":type, payloadName: payload}</c> to the phone (non-blocking).</summary>
    bool SendToPeer(string peer, string type, string payloadName, ReadOnlySpan<byte> payloadJson);

    /// <summary>Tells the phone it was closed by the game (<c>bye</c>) and closes its socket.</summary>
    void Kick(string peer, string reason);
}

public sealed record PeerInfo(IPeerUplink Uplink, string Peer, string? Ip, string? UserAgent)
{
    public string Key => Uplink.Kind + "/" + Peer;
}

/// <summary>Dispatches phone-socket events from the uplinks to the relay and WebRTC transports.</summary>
public sealed class PeerRouter(IServiceProvider services)
{
    private readonly ConcurrentDictionary<string, PeerInfo> _peers = new(StringComparer.Ordinal);
    private RelayPhoneTransport Relay => services.GetRequiredService<RelayPhoneTransport>();
    private WebRtcPhoneTransport WebRtc => services.GetRequiredService<WebRtcPhoneTransport>();

    public PeerInfo? Find(IPeerUplink up, string peer) => _peers.GetValueOrDefault(up.Kind + "/" + peer);

    public void PeerOpened(IPeerUplink up, string peer, string? ip, string? ua)
    {
        var info = new PeerInfo(up, peer, ip, ua);
        _peers[info.Key] = info;
    }

    public void PeerClosed(IPeerUplink up, string peer)
    {
        if (!_peers.TryRemove(up.Kind + "/" + peer, out var info)) return;
        Relay.PeerGone(info);
        WebRtc.PeerGone(info);
    }

    public void UplinkDown(IPeerUplink up)
    {
        foreach (var info in _peers.Values.Where(p => ReferenceEquals(p.Uplink, up)).ToList())
            PeerClosed(up, info.Peer);
    }

    private PeerInfo Get(IPeerUplink up, string peer) =>
        _peers.GetOrAdd(up.Kind + "/" + peer, _ => new PeerInfo(up, peer, null, null));

    public void Link(IPeerUplink up, string peer, bool on) => Relay.Link(Get(up, peer), on);
    public void Message(IPeerUplink up, string peer, JsonElement m) => Relay.Message(Get(up, peer), m);
    public void Signal(IPeerUplink up, string peer, JsonElement s) => WebRtc.Signal(Get(up, peer), s);
}

/// <summary>Game message (de)serialization shared by the transports.</summary>
public static class MessageCodec
{
    /// <summary>camelCase, Chinese text unescaped. The server may replace it before transports start.</summary>
    public static JsonSerializerOptions SerializerOptions { get; set; } = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>object → UTF-8 JSON. A <see cref="string"/> or byte[] is taken as already-serialized JSON.</summary>
    public static byte[] Serialize(object message) => message switch
    {
        byte[] b => b,
        ReadOnlyMemory<byte> m => m.ToArray(),
        string s => Encoding.UTF8.GetBytes(s),
        JsonElement e => Encoding.UTF8.GetBytes(e.GetRawText()), // the server pre-serializes (PROTOCOL §2): raw text as is
        JsonNode n => JsonSerializer.SerializeToUtf8Bytes(n, SerializerOptions),
        _ => JsonSerializer.SerializeToUtf8Bytes(message, message.GetType(), SerializerOptions),
    };

    /// <summary>Parses a phone message: a JSON object with a string "t". Returns a detached element.</summary>
    public static bool TryParse(ReadOnlySpan<byte> utf8, out JsonElement message)
    {
        message = default;
        try
        {
            var reader = new Utf8JsonReader(utf8);
            if (!JsonElement.TryParseValue(ref reader, out var el) || el is not { ValueKind: JsonValueKind.Object } e) return false;
            if (!e.TryGetProperty("t", out var t) || t.ValueKind != JsonValueKind.String) return false;
            message = e;
            return true;
        }
        catch (JsonException) { return false; }
    }

    /// <summary>Envelope helper: {"t":type, "peer":peer?, name: raw}.</summary>
    public static byte[] Envelope(string type, string? peer, string? payloadName, ReadOnlySpan<byte> payloadJson)
    {
        var buf = new ArrayBufferWriter<byte>(payloadJson.Length + 64);
        using (var w = new Utf8JsonWriter(buf))
        {
            w.WriteStartObject();
            w.WriteString("t", type);
            if (peer is not null) w.WriteString("peer", peer);
            if (payloadName is not null) { w.WritePropertyName(payloadName); w.WriteRawValue(payloadJson, skipInputValidation: true); }
            w.WriteEndObject();
        }
        return buf.WrittenSpan.ToArray();
    }
}

/// <summary>Token bucket for phone messages arriving over WebRTC. Not thread-safe; callers lock.</summary>
internal sealed class TokenBucket(double perSec, double burst)
{
    private readonly double _burst = burst;
    private double _tokens = burst;
    private long _last = Stopwatch.GetTimestamp();

    public bool Take()
    {
        var now = Stopwatch.GetTimestamp();
        _tokens = Math.Min(_burst, _tokens + (now - _last) / (double)Stopwatch.Frequency * perSec);
        _last = now;
        if (_tokens < 1) return false;
        _tokens -= 1;
        return true;
    }
}

/// <summary>Resolves the server's <see cref="IPhoneLinkSink"/> on first use (avoids a DI cycle with the hub,
/// which itself depends on the transports).</summary>
public sealed class SinkAccessor(IServiceProvider services)
{
    private IPhoneLinkSink? _sink;
    public IPhoneLinkSink Sink => _sink ??= services.GetRequiredService<IPhoneLinkSink>();
}
