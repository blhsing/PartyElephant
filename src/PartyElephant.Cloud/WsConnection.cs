using System.Buffers;
using System.Net.WebSockets;
using System.Threading.Channels;

namespace PartyElephant.Cloud;

/// <summary>A WebSocket with a bounded outgoing queue drained by one send loop, a size-limited receive, and a
/// close that carries a code. Sending never blocks; a socket whose queue overflows is closed.</summary>
public sealed class WsConnection
{
    private readonly WebSocket _ws;
    private readonly Channel<byte[]> _out;
    private readonly long _maxQueueBytes;
    private long _queuedBytes;
    private int _closeRequested;
    private WebSocketCloseStatus _closeCode = WebSocketCloseStatus.NormalClosure;
    private string _closeReason = "";
    private readonly CancellationTokenSource _cts = new();

    public WsConnection(WebSocket ws, int maxQueueMessages, long maxQueueBytes)
    {
        _ws = ws;
        _maxQueueBytes = maxQueueBytes;
        _out = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(maxQueueMessages)
        {
            SingleReader = true,
            FullMode = BoundedChannelFullMode.Wait, // TryWrite fails instead of waiting
        });
    }

    public DateTime LastReceiveUtc { get; private set; } = DateTime.UtcNow;
    public CancellationToken Aborted => _cts.Token;
    public bool IsClosing => Volatile.Read(ref _closeRequested) != 0;

    /// <summary>Queues a UTF-8 JSON text frame. Returns false (and closes the socket) when the queue is full.</summary>
    public bool TrySend(byte[] utf8)
    {
        if (IsClosing) return false;
        if (Interlocked.Add(ref _queuedBytes, utf8.Length) > _maxQueueBytes || !_out.Writer.TryWrite(utf8))
        {
            Close((WebSocketCloseStatus)CloseCodes.Overloaded, "overloaded");
            return false;
        }
        return true;
    }

    /// <summary>Sends what is already queued, then closes with the code. Idempotent.</summary>
    public void Close(WebSocketCloseStatus code, string reason)
    {
        if (Interlocked.Exchange(ref _closeRequested, 1) != 0) return;
        _closeCode = code;
        _closeReason = reason;
        _out.Writer.TryComplete();
    }

    public void Abort()
    {
        Interlocked.Exchange(ref _closeRequested, 1);
        _out.Writer.TryComplete();
        try { _cts.Cancel(); } catch (ObjectDisposedException) { }
        _ws.Abort();
    }

    public async Task RunSendLoopAsync()
    {
        try
        {
            await foreach (var frame in _out.Reader.ReadAllAsync(_cts.Token))
            {
                await _ws.SendAsync(frame, WebSocketMessageType.Text, true, _cts.Token);
                Interlocked.Add(ref _queuedBytes, -frame.Length);
            }
            if (_ws.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                using var t = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
                t.CancelAfter(TimeSpan.FromSeconds(5));
                await _ws.CloseOutputAsync(_closeCode, _closeReason, t.Token);
            }
        }
        catch (Exception) when (_cts.IsCancellationRequested || _ws.State != WebSocketState.Open) { }
        catch (WebSocketException) { }
        finally
        {
            // Give the peer a moment to answer the close, then make sure the receive loop ends.
            _ = Task.Delay(TimeSpan.FromSeconds(5)).ContinueWith(_ => Abort(), TaskScheduler.Default);
        }
    }

    /// <summary>Receives one whole text message. Null when the socket closed. Throws <see cref="MessageTooBigException"/>.</summary>
    public async Task<byte[]?> ReceiveAsync(int maxBytes)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(8192);
        var acc = new ArrayBufferWriter<byte>(1024);
        try
        {
            while (true)
            {
                ValueWebSocketReceiveResult r;
                try { r = await _ws.ReceiveAsync(buffer.AsMemory(), _cts.Token); }
                catch (OperationCanceledException) { return null; }
                catch (WebSocketException) { return null; }
                LastReceiveUtc = DateTime.UtcNow;
                if (r.MessageType == WebSocketMessageType.Close) { Close(WebSocketCloseStatus.NormalClosure, ""); return null; }
                if (acc.WrittenCount + r.Count > maxBytes) throw new MessageTooBigException();
                acc.Write(buffer.AsSpan(0, r.Count));
                if (r.EndOfMessage)
                {
                    if (r.MessageType == WebSocketMessageType.Binary) { acc.Clear(); continue; } // text only
                    return acc.WrittenSpan.ToArray();
                }
            }
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
    }
}

public sealed class MessageTooBigException : Exception;

/// <summary>WebSocket close codes used by the Azure app (PROTOCOL §4–§5).</summary>
public static class CloseCodes
{
    public const int ClosedByGame = 4000;   // the laptop closed this phone (kick); phone does not retry by itself
    public const int BadRequest = 4400;     // bad room code / bad message
    public const int HostKey = 4401;        // wrong or missing host key
    public const int NoHost = 4404;         // no laptop is hosting this room right now
    public const int Idle = 4408;           // nothing received for too long
    public const int Replaced = 4409;       // host replaced by a newer connection with the same room secret / room taken
    public const int HostLeft = 4410;       // the laptop disconnected; phone retries
    public const int TooBig = 4413;         // message over the size limit
    public const int RateLimited = 4429;    // too many messages or bytes
    public const int Offline = 4502;        // online paths (/online/ws): the online service is not connected through the tunnel; retry later
    public const int Overloaded = 4503;     // queue overflow or server/room full
}
