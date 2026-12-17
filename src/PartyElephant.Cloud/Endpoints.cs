using System.Net.WebSockets;
using System.Text.Json;

namespace PartyElephant.Cloud;

/// <summary>wss /api/host (laptop) and wss /api/play (phones). Envelopes are specified in docs/PROTOCOL.md §4–§5.
/// Message contents are never logged.</summary>
public static class Endpoints
{
    public const string HostKeyHeader = "X-PE-Host-Key";
    public const string RoomSecretHeader = "X-PE-Room-Secret";

    public static void MapPartyElephantApi(this WebApplication app)
    {
        app.Map("/api/host", HostAsync);
        app.Map("/api/play", PlayAsync);
        app.MapGet("/api/health", (RoomRegistry rooms, CloudOptions opt) => Results.Json(new
        {
            ok = true,
            app = "PartyElephant.Cloud",
            version = typeof(Endpoints).Assembly.GetName().Version?.ToString(),
            online = opt.OnlineMode,
            rooms = rooms.RoomCount,
            phones = rooms.PhoneCount,
        }));
        app.MapGet("/api/room/{code}", (string code, RoomRegistry rooms) =>
        {
            var room = RoomRegistry.NormalizeRoom(code);
            return room is null ? Results.BadRequest(new { live = false, error = "badRoom" }) : Results.Json(new { live = rooms.IsLive(room) });
        });
    }

    private static string ClientIp(HttpContext ctx)
    {
        // App Service front ends put the client address (with port) in X-Client-IP / X-Forwarded-For.
        string? raw = ctx.Request.Headers["X-Client-IP"].FirstOrDefault()
                      ?? ctx.Request.Headers["X-Forwarded-For"].FirstOrDefault()?.Split(',')[0];
        raw = raw?.Trim();
        if (string.IsNullOrEmpty(raw)) return ctx.Connection.RemoteIpAddress?.ToString() ?? "?";
        if (raw.StartsWith('[')) { var end = raw.IndexOf(']'); return end > 0 ? raw[1..end] : raw; } // [v6]:port
        var colon = raw.LastIndexOf(':');
        return colon > 0 && raw.IndexOf(':') == colon ? raw[..colon] : raw; // v4:port → v4
    }

    private static async Task HostAsync(HttpContext ctx, RoomRegistry rooms, CloudOptions opt, ILoggerFactory lf)
    {
        var log = lf.CreateLogger("PartyElephant.Cloud.Host");
        if (!ctx.WebSockets.IsWebSocketRequest) { ctx.Response.StatusCode = 400; return; }
        var room = RoomRegistry.NormalizeRoom(ctx.Request.Query["room"]);
        if (room is null) { ctx.Response.StatusCode = 400; return; }
        if (!string.IsNullOrEmpty(opt.HostKey))
        {
            var key = ctx.Request.Headers[HostKeyHeader].FirstOrDefault() ?? "";
            if (!System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                    System.Text.Encoding.UTF8.GetBytes(key), System.Text.Encoding.UTF8.GetBytes(opt.HostKey)))
            { ctx.Response.StatusCode = 401; return; }
        }
        var secret = RoomRegistry.HashSecret(ctx.Request.Headers[RoomSecretHeader].FirstOrDefault());
        switch (rooms.CheckHost(room, secret))
        {
            case RoomRegistry.HostCheck.Conflict: ctx.Response.StatusCode = 409; return;
            case RoomRegistry.HostCheck.Full: ctx.Response.StatusCode = 503; return;
        }

        using var ws = await ctx.WebSockets.AcceptWebSocketAsync(new WebSocketAcceptContext { KeepAliveInterval = opt.KeepAlive });
        var conn = new WsConnection(ws, opt.HostQueueMessages, opt.HostQueueBytes);
        var sendLoop = conn.RunSendLoopAsync();
        var r = rooms.AttachHost(room, secret, conn);
        if (r is null)
        {
            conn.Close((WebSocketCloseStatus)CloseCodes.Replaced, "roomTaken");
            await sendLoop;
            return;
        }
        log.LogInformation("room {Room}: host connected", RoomRegistry.Mask(room));
        conn.TrySend(Envelope.Write(w => { w.WriteString("t", "ready"); w.WriteString("room", room); }));
        using var idle = StartIdleWatch(conn, opt.IdleTimeout);
        var limiter = new RateLimiter(opt.HostMsgPerSec, opt.HostMsgBurst, opt.HostBytesPerSec, opt.HostBytesBurst);
        try
        {
            while (true)
            {
                byte[]? data;
                try { data = await conn.ReceiveAsync(opt.HostMaxMessageBytes); }
                catch (MessageTooBigException) { conn.Close((WebSocketCloseStatus)CloseCodes.TooBig, "tooBig"); break; }
                if (data is null) break;
                if (!limiter.Allow(data.Length)) { conn.Close((WebSocketCloseStatus)CloseCodes.RateLimited, "rate"); break; }
                HandleHostMessage(rooms, r, conn, data);
            }
        }
        finally
        {
            rooms.DetachHost(r, conn);
            conn.Close(WebSocketCloseStatus.NormalClosure, "");
            await sendLoop;
            log.LogInformation("room {Room}: host disconnected", RoomRegistry.Mask(room));
        }
    }

    private static void HandleHostMessage(RoomRegistry rooms, Room r, WsConnection host, byte[] data)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(data); } catch (JsonException) { return; }
        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("t", out var tEl) || tEl.ValueKind != JsonValueKind.String) return;
            var t = tEl.GetString();
            if (t == "ping") { host.TrySend(PongFrame); return; }
            if (!root.TryGetProperty("peer", out var peerEl) || peerEl.ValueKind != JsonValueKind.String) return;
            var phone = rooms.FindPhone(r, peerEl.GetString()!);
            if (phone is null) return; // phone already gone; the host learns from "close"
            switch (t)
            {
                case "msg" when root.TryGetProperty("m", out var m) && m.ValueKind == JsonValueKind.Object:
                    phone.Conn.TrySend(Envelope.Write(w => { w.WriteString("t", "msg"); w.WritePropertyName("m"); m.WriteTo(w); }));
                    break;
                case "sig" when root.TryGetProperty("s", out var s) && s.ValueKind == JsonValueKind.Object:
                    phone.Conn.TrySend(Envelope.Write(w => { w.WriteString("t", "sig"); w.WritePropertyName("s"); s.WriteTo(w); }));
                    break;
                case "kick":
                    var reason = root.TryGetProperty("reason", out var rs) && rs.ValueKind == JsonValueKind.String ? rs.GetString()! : "closed";
                    if (reason.Length > 60) reason = reason[..60];
                    phone.Conn.TrySend(Envelope.Write(w => { w.WriteString("t", "bye"); w.WriteString("reason", reason); }));
                    phone.Conn.Close((WebSocketCloseStatus)CloseCodes.ClosedByGame, reason);
                    break;
            }
        }
    }

    private static readonly byte[] PongFrame = Envelope.Write(w => w.WriteString("t", "pong"));

    private static async Task PlayAsync(HttpContext ctx, RoomRegistry rooms, CloudOptions opt)
    {
        if (!ctx.WebSockets.IsWebSocketRequest) { ctx.Response.StatusCode = 400; return; }
        using var ws = await ctx.WebSockets.AcceptWebSocketAsync(new WebSocketAcceptContext { KeepAliveInterval = opt.KeepAlive });
        var conn = new WsConnection(ws, opt.PhoneQueueMessages, opt.PhoneQueueBytes);
        var sendLoop = conn.RunSendLoopAsync();

        // Browsers cannot read an HTTP status of a refused WebSocket, so refusals are a "bye" + close code.
        void Refuse(int code, string reason)
        {
            conn.TrySend(Envelope.Write(w => { w.WriteString("t", "bye"); w.WriteString("reason", reason); }));
            conn.Close((WebSocketCloseStatus)code, reason);
        }

        var room = RoomRegistry.NormalizeRoom(ctx.Request.Query["room"]);
        if (room is null) { Refuse(CloseCodes.BadRequest, "badRoom"); await sendLoop; return; }
        var phone = new PhoneEntry(Envelope.NewPeerId(), conn, ClientIp(ctx));
        var ua = ctx.Request.Headers.UserAgent.ToString();
        switch (rooms.AddPhone(room, phone, ua, out var r))
        {
            case RoomRegistry.JoinResult.NoHost: Refuse(CloseCodes.NoHost, "noHost"); await sendLoop; return;
            case RoomRegistry.JoinResult.RoomFull: Refuse(CloseCodes.Overloaded, "full"); await sendLoop; return;
            case RoomRegistry.JoinResult.IpLimit: Refuse(CloseCodes.Overloaded, "full"); await sendLoop; return;
        }
        conn.TrySend(Envelope.Write(w =>
        {
            w.WriteString("t", "ready");
            w.WriteString("peer", phone.Peer);
            w.WriteStartArray("ice");
            w.WriteStartObject();
            w.WriteStartArray("urls");
            foreach (var u in opt.IceServers) w.WriteStringValue(u);
            w.WriteEndArray();
            w.WriteEndObject();
            w.WriteEndArray();
        }));
        using var idle = StartIdleWatch(conn, opt.IdleTimeout);
        var limiter = new RateLimiter(opt.PhoneMsgPerSec, opt.PhoneMsgBurst, opt.PhoneBytesPerSec, opt.PhoneBytesBurst);
        try
        {
            while (true)
            {
                byte[]? data;
                try { data = await conn.ReceiveAsync(opt.PhoneMaxMessageBytes); }
                catch (MessageTooBigException) { Refuse(CloseCodes.TooBig, "tooBig"); break; }
                if (data is null) break;
                if (!limiter.Allow(data.Length)) { Refuse(CloseCodes.RateLimited, "rate"); break; }
                if (!HandlePhoneMessage(rooms, r!, phone, data)) { Refuse(CloseCodes.Overloaded, "hostBusy"); break; }
            }
        }
        finally
        {
            rooms.RemovePhone(r!, phone);
            conn.Close(WebSocketCloseStatus.NormalClosure, "");
            await sendLoop;
        }
    }

    /// <summary>False when the host could not take the message (gone or overloaded).</summary>
    private static bool HandlePhoneMessage(RoomRegistry rooms, Room r, PhoneEntry phone, byte[] data)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(data); } catch (JsonException) { return true; }
        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("t", out var tEl) || tEl.ValueKind != JsonValueKind.String) return true;
            switch (tEl.GetString())
            {
                case "ping":
                    phone.Conn.TrySend(PongFrame);
                    return true;
                case "msg" when root.TryGetProperty("m", out var m) && m.ValueKind == JsonValueKind.Object:
                    return rooms.ToHost(r, phone.Peer, "msg", "m", m);
                case "sig" when root.TryGetProperty("s", out var s) && s.ValueKind == JsonValueKind.Object:
                    return rooms.ToHost(r, phone.Peer, "sig", "s", s);
                case "link" when root.TryGetProperty("on", out var on) && on.ValueKind is JsonValueKind.True or JsonValueKind.False:
                    return rooms.ToHost(r, phone.Peer, on.ValueKind == JsonValueKind.True ? "link" : "unlink", null, default);
                default:
                    return true;
            }
        }
    }

    private static Timer StartIdleWatch(WsConnection conn, TimeSpan idle) =>
        new(_ =>
        {
            if (DateTime.UtcNow - conn.LastReceiveUtc > idle) conn.Close((WebSocketCloseStatus)CloseCodes.Idle, "idle");
        }, null, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10));
}
