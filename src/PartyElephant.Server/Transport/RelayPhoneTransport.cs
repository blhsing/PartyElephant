using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using PartyElephant.Server.Contracts;

namespace PartyElephant.Server.Transport;

/// <summary>Phones whose game messages travel through their signaling socket (Azure relay, or the local dev
/// endpoint). A phone attaches with <c>{"t":"link","on":true}</c> and detaches once its direct channel works.
/// ConnIds: "relay:&lt;uplink&gt;:&lt;peer&gt;". PhoneLinkInfo.Kind is "relay" (Azure) or "dev" (local endpoint).</summary>
public sealed class RelayPhoneTransport(SinkAccessor sink, ILogger<RelayPhoneTransport> log) : IPhoneTransport
{
    public const string Prefix = "relay:";
    private readonly ConcurrentDictionary<string, PeerInfo> _links = new(StringComparer.Ordinal);

    public string Kind => "relay";
    public bool Owns(string connId) => connId.StartsWith(Prefix, StringComparison.Ordinal);
    public int Count => _links.Count;

    private static string ConnId(PeerInfo p) => Prefix + p.Uplink.Kind + ":" + p.Peer;

    internal void Link(PeerInfo peer, bool on)
    {
        var id = ConnId(peer);
        if (on)
        {
            if (_links.TryAdd(id, peer))
                sink.Sink.OnConnected(id, new PhoneLinkInfo(peer.Uplink.Kind == "local" ? "dev" : "relay", peer.Ip, peer.UserAgent));
        }
        else if (_links.TryRemove(id, out _))
            sink.Sink.OnDisconnected(id);
    }

    internal void Message(PeerInfo peer, JsonElement m)
    {
        if (m.ValueKind != JsonValueKind.Object || !m.TryGetProperty("t", out var t) || t.ValueKind != JsonValueKind.String) return;
        var id = ConnId(peer);
        if (!_links.ContainsKey(id)) Link(peer, true); // a message implies the link (robust against a lost "link")
        sink.Sink.OnMessage(id, m);
    }

    internal void PeerGone(PeerInfo peer)
    {
        if (_links.TryRemove(ConnId(peer), out _)) sink.Sink.OnDisconnected(ConnId(peer));
    }

    public void Send(string connId, object message)
    {
        if (!_links.TryGetValue(connId, out var peer)) return;
        if (!peer.Uplink.SendToPeer(peer.Peer, "msg", "m", MessageCodec.Serialize(message)))
            log.LogDebug("relay send to {ConnId} dropped", connId);
    }

    /// <summary>Ends this relay connection. The phone's socket stays open (it may carry the phone's direct-path
    /// signaling, and the server closes a superseded path with reason "replaced" right after the phone moved to
    /// direct): the phone gets <c>{"t":"_bye","reason":…}</c> on this path and stops only if it is still its
    /// active path (PROTOCOL §5.4).</summary>
    public void Close(string connId, string reason)
    {
        if (!_links.TryRemove(connId, out var peer)) return;
        peer.Uplink.SendToPeer(peer.Peer, "msg", "m",
            System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new { t = "_bye", reason }, MessageCodec.SerializerOptions));
        sink.Sink.OnDisconnected(connId);
    }
}
