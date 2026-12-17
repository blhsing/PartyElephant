using System.Buffers;
using System.Net.WebSockets;
using System.Text;
using System.Threading.Channels;

namespace PartyElephant.Online.Transport;

/// <summary>
/// A text WebSocket with an unbounded ordered outbound queue (Send never blocks) and a receive loop.
/// A copy of the party server's Hosting/WsPipe (that project is Windows-only); used by the online WebSocket.
/// </summary>
public sealed class WsPipe
{
    public const int MaxMessageBytes = 1 << 20;

    private readonly WebSocket _ws;
    private readonly Channel<string> _out = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true });
    private readonly CancellationTokenSource _cts = new();
    private string? _closeReason;
    private int _closeCode = 1000;

    public WsPipe(WebSocket ws) => _ws = ws;

    public bool IsOpen => _ws.State == WebSocketState.Open && !_cts.IsCancellationRequested;

    /// <summary>A client this far behind (a stalled phone on a tunnel) is dropped instead of growing the queue without end.</summary>
    public const int MaxPending = 3000;
    private int _pending;

    public void Send(string text)
    {
        if (Interlocked.Increment(ref _pending) > MaxPending) { Close("slow"); return; }
        if (!_out.Writer.TryWrite(text)) Interlocked.Decrement(ref _pending);
    }

    public void Close(string reason, int code = 1000)
    {
        _closeReason = reason;
        _closeCode = code;
        _out.Writer.TryComplete();
    }

    /// <summary>Runs until the socket closes. onMessage is called for every complete text message.</summary>
    public async Task RunAsync(Action<string> onMessage, CancellationToken ct)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _cts.Token);
        var writer = WriteLoop(linked.Token);
        var buffer = new byte[16 * 1024];
        var ms = new MemoryStream();
        try
        {
            while (_ws.State == WebSocketState.Open && !linked.IsCancellationRequested)
            {
                var r = await _ws.ReceiveAsync(buffer, linked.Token);
                if (r.MessageType == WebSocketMessageType.Close) break;
                ms.Write(buffer, 0, r.Count);
                if (ms.Length > MaxMessageBytes) break;
                if (!r.EndOfMessage) continue;
                if (r.MessageType == WebSocketMessageType.Text)
                    onMessage(Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length));
                ms.SetLength(0);
            }
        }
        catch (OperationCanceledException) { }
        catch (WebSocketException) { }
        finally
        {
            _out.Writer.TryComplete();
            _cts.Cancel();
            try { await writer; } catch { }
            try
            {
                if (_ws.State is WebSocketState.Open or WebSocketState.CloseReceived)
                    await _ws.CloseOutputAsync((WebSocketCloseStatus)_closeCode, _closeReason ?? "bye", CancellationToken.None);
            }
            catch { }
        }
    }

    private async Task WriteLoop(CancellationToken ct)
    {
        try
        {
            await foreach (var text in _out.Reader.ReadAllAsync(ct))
            {
                if (_ws.State != WebSocketState.Open) break;
                Interlocked.Decrement(ref _pending);
                // a pooled buffer: TV frames and views are ~5-50 kB, 20-30 a second per watcher
                var bytes = ArrayPool<byte>.Shared.Rent(Encoding.UTF8.GetMaxByteCount(text.Length));
                try
                {
                    int n = Encoding.UTF8.GetBytes(text, bytes);
                    await _ws.SendAsync(bytes.AsMemory(0, n), WebSocketMessageType.Text, true, ct);
                }
                finally { ArrayPool<byte>.Shared.Return(bytes); }
            }
            // Writer completed by Close(): close the socket so the receive loop ends.
            if (_closeReason is not null && _ws.State == WebSocketState.Open)
            {
                await _ws.CloseOutputAsync((WebSocketCloseStatus)_closeCode, _closeReason, CancellationToken.None);
                // the receive loop ends with the peer's answering close; cancelling it at once aborts the socket, and the
                // close frame (its code) could be lost on the way
                _cts.CancelAfter(TimeSpan.FromSeconds(2));
            }
        }
        catch (OperationCanceledException) { }
        catch (WebSocketException) { }
        catch (ObjectDisposedException) { }
    }
}
