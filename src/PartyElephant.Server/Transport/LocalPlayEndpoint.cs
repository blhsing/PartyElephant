using System.Buffers;
using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace PartyElephant.Server.Transport;

/// <summary>Development stand-in for Azure's phone endpoint, hosted by the laptop server itself
/// (ws://localhost:47801/api/play?room=ANY). Same envelopes as PROTOCOL §5, so connection.js works unchanged:
/// relayed messages become "relay:local:…" connections (PhoneLinkInfo.Kind "dev"), and WebRTC offers are
/// answered by the same WebRTC transport.</summary>
public sealed class LocalPlayEndpoint(PeerRouter router, PhoneTransportOptions opt, ILogger<LocalPlayEndpoint> log) : IPeerUplink
{
    private readonly ConcurrentDictionary<string, Channel<byte[]>> _phones = new(StringComparer.Ordinal);

    public string Kind => "local";

    public bool SendToPeer(string peer, string type, string payloadName, ReadOnlySpan<byte> payloadJson) =>
        _phones.TryGetValue(peer, out var q) && q.Writer.TryWrite(MessageCodec.Envelope(type, null, payloadName, payloadJson));

    public void Kick(string peer, string reason)
    {
        if (!_phones.TryGetValue(peer, out var q)) return;
        q.Writer.TryWrite(JsonSerializer.SerializeToUtf8Bytes(new { t = "bye", reason }, MessageCodec.SerializerOptions));
        q.Writer.TryComplete(new KickedException(reason));
    }

    private sealed class KickedException(string reason) : Exception(reason);

    public async Task HandleAsync(HttpContext ctx)
    {
        if (!ctx.WebSockets.IsWebSocketRequest) { ctx.Response.StatusCode = 400; return; }
        using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
        var peer = "l" + Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();
        var q = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(1024) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });
        _phones[peer] = q;
        router.PeerOpened(this, peer, ctx.Connection.RemoteIpAddress?.ToString(), ctx.Request.Headers.UserAgent.ToString());
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted);
        q.Writer.TryWrite(JsonSerializer.SerializeToUtf8Bytes(
            new { t = "ready", peer, ice = new[] { new { urls = opt.IceServers } } }, MessageCodec.SerializerOptions));

        var send = Task.Run(async () =>
        {
            var closeCode = WebSocketCloseStatus.NormalClosure;
            var closeReason = "";
            try
            {
                await foreach (var f in q.Reader.ReadAllAsync(cts.Token)) await ws.SendAsync(f, WebSocketMessageType.Text, true, cts.Token);
                await q.Reader.Completion;
            }
            catch (KickedException k) { closeCode = (WebSocketCloseStatus)4000; closeReason = k.Message; }
            catch { }
            try
            {
                if (ws.State == WebSocketState.Open) await ws.CloseOutputAsync(closeCode, closeReason, CancellationToken.None);
            }
            catch { }
            cts.Cancel();
        });

        var buffer = new byte[16 * 1024];
        var acc = new ArrayBufferWriter<byte>();
        try
        {
            while (!cts.IsCancellationRequested)
            {
                var r = await ws.ReceiveAsync(buffer.AsMemory(), cts.Token);
                if (r.MessageType == WebSocketMessageType.Close) break;
                if (acc.WrittenCount + r.Count > opt.MaxMessageBytes) break;
                acc.Write(buffer.AsSpan(0, r.Count));
                if (!r.EndOfMessage) continue;
                Handle(peer, q, acc.WrittenSpan);
                acc.ResetWrittenCount();
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or WebSocketException) { }
        finally
        {
            _phones.TryRemove(peer, out _);
            q.Writer.TryComplete();
            router.PeerClosed(this, peer);
            await send;
            log.LogDebug("local phone socket {Peer} closed", peer);
        }
    }

    private void Handle(string peer, Channel<byte[]> q, ReadOnlySpan<byte> data)
    {
        if (!MessageCodec.TryParse(data, out var root)) return;
        switch (root.GetProperty("t").GetString())
        {
            case "ping": q.Writer.TryWrite("{\"t\":\"pong\"}"u8.ToArray()); break;
            case "msg" when root.TryGetProperty("m", out var m) && m.ValueKind == JsonValueKind.Object: router.Message(this, peer, m); break;
            case "sig" when root.TryGetProperty("s", out var s) && s.ValueKind == JsonValueKind.Object: router.Signal(this, peer, s); break;
            case "link" when root.TryGetProperty("on", out var on): router.Link(this, peer, on.ValueKind == JsonValueKind.True); break;
        }
    }
}
