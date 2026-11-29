using System.Text.Json;

namespace PartyElephant.Game;

/// <summary>Display protocol `hello` (PROTOCOL §3): first message from the server.</summary>
public sealed record ServerHello(string Server, int Protocol, bool Dev, string? DevUrl, string? DataDir, string? PhotoUrl);

/// <summary>Answer to a host command (`reply`). <see cref="Data"/> is the raw `data` (Undefined when absent).</summary>
public sealed record HostReply(string Cmd, bool Ok, JsonElement Data, string? Error)
{
    /// <summary>Deserializes <see cref="Data"/> with CoreJson options (null when absent or not convertible).</summary>
    public T? As<T>()
    {
        if (Data.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null) return default;
        try { return Data.Deserialize<T>(PartyElephant.Core.CoreJson.Options); }
        catch (JsonException) { return default; }
    }

    public static HostReply Failed(string cmd, string error) => new(cmd, false, default, error);
}

/// <summary>Connection state of the display socket.</summary>
public enum LinkState { Connecting, Connected, Disconnected }
