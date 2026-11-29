// Lead-owned contract between the server (game logic) and phone transports (WebRTC, Azure relay, dev WebSocket).
using System.Text.Json;

namespace PartyElephant.Server.Contracts;

public sealed record PhoneLinkInfo(string Kind /* "webrtc" | "relay" | "dev" */, string? RemoteIp, string? UserAgent);

/// <summary>Implemented by the server's game hub; every transport delivers into it.</summary>
public interface IPhoneLinkSink
{
    void OnConnected(string connId, PhoneLinkInfo info);
    void OnMessage(string connId, JsonElement message);
    void OnDisconnected(string connId);
}

/// <summary>Implemented by each transport. ConnIds are globally unique (prefix with the transport kind).</summary>
public interface IPhoneTransport
{
    string Kind { get; }
    bool Owns(string connId);
    /// <summary>Thread-safe, non-blocking; messages to one connId keep their order.</summary>
    void Send(string connId, object message);
    /// <summary>Optional unreliable/unordered path for high-rate data; may fall back to Send.</summary>
    void SendUnreliable(string connId, object message) => Send(connId, message);
    void Close(string connId, string reason);
}
