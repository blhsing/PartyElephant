using System;
using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace PartyElephant.Game;

/// <summary>
/// A scripted phone on the server's dev transport (<c>ws://127.0.0.1:47801/ws</c>, only with <c>--dev</c>;
/// PROTOCOL §2). Used by <see cref="Autoplay"/> as the "camera phone" that photographs unwrapped gifts. Speaks the
/// real phone protocol: <c>hello</c>, then any phone message. Not for production code.
/// </summary>
public sealed class DevPhone : IDisposable
{
    private readonly ClientWebSocket _ws = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    public string Url { get; }
    public string Key { get; }
    public bool Open => _ws.State == WebSocketState.Open;
    /// <summary>Received messages (raw JSON), for the caller to inspect on its own thread.</summary>
    public readonly ConcurrentQueue<JsonElement> Inbox = new();

    public DevPhone(string url, string playerKey)
    {
        Url = url;
        Key = playerKey;
    }

    public async Task<bool> ConnectAsync(object hello)
    {
        try
        {
            await _ws.ConnectAsync(new Uri(Url), _cts.Token);
            _ = Task.Run(ReceiveLoop);
            await SendAsync(hello);
            return true;
        }
        catch (Exception e)
        {
            Log.Warn("autoplay", $"dev phone {Url}: {e.Message}");
            return false;
        }
    }

    public async Task SendAsync(object message)
    {
        var json = JsonSerializer.Serialize(message, message.GetType(), PartyElephant.Core.CoreJson.Options);
        await _sendLock.WaitAsync();
        try { await _ws.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, _cts.Token); }
        finally { _sendLock.Release(); }
    }

    /// <summary>Uploads a JPEG as `photo` chunks (≤ 48 KB of base64 each).</summary>
    public async Task SendPhotoAsync(byte[] jpeg)
    {
        string b64 = Convert.ToBase64String(jpeg);
        string upId = Guid.NewGuid().ToString("N")[..12];
        const int chunk = 48 * 1024;
        int n = (b64.Length + chunk - 1) / chunk;
        for (int i = 0; i < n; i++)
        {
            string part = b64.Substring(i * chunk, Math.Min(chunk, b64.Length - i * chunk));
            await SendAsync(new { t = "photo", upId, seq = i, last = i == n - 1, data = part });
        }
    }

    private async Task ReceiveLoop()
    {
        var buf = new byte[256 * 1024];
        var sb = new StringBuilder();
        try
        {
            while (_ws.State == WebSocketState.Open)
            {
                var r = await _ws.ReceiveAsync(buf, _cts.Token);
                if (r.MessageType == WebSocketMessageType.Close) break;
                sb.Append(Encoding.UTF8.GetString(buf, 0, r.Count));
                if (!r.EndOfMessage) continue;
                try { Inbox.Enqueue(JsonDocument.Parse(sb.ToString()).RootElement.Clone()); } catch { }
                sb.Clear();
                while (Inbox.Count > 200) Inbox.TryDequeue(out _);
            }
        }
        catch { }
    }

    public void Dispose()
    {
        try { _cts.Cancel(); } catch { }
        try { _ws.Dispose(); } catch { }
    }
}
