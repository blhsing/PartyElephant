using System.Buffers;
using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace PartyElephant.Server.Transport;

public enum CloudLinkState
{
    /// <summary>No room set, or the cloud is disabled in settings.</summary>
    Idle,
    Connecting,
    /// <summary>Azure accepted this laptop as the room's host; phones can join.</summary>
    Online,
    /// <summary>Not reachable (no internet, Azure down); retrying with backoff.</summary>
    Offline,
    /// <summary>Azure refused: wrong host key (401) or the room is hosted by another laptop (409). Retrying slowly.</summary>
    Rejected,
}

public sealed record CloudLinkStatus(CloudLinkState State, string? Room, string? Error, DateTimeOffset Since);

/// <summary>Keeps the laptop's host socket to Azure (wss …/api/host?room=CODE, PROTOCOL §4) connected, with
/// exponential backoff. It is the uplink for relayed phones and for WebRTC signaling.</summary>
public sealed class CloudHostLink : BackgroundService, IPeerUplink
{
    public const string HostKeyHeader = "X-PE-Host-Key";
    public const string RoomSecretHeader = "X-PE-Room-Secret";

    private readonly PhoneTransportOptions _opt;
    private readonly PeerRouter _router;
    private readonly ILogger<CloudHostLink> _log;
    private readonly string _roomSecret;
    private readonly SemaphoreSlim _wake = new(0, int.MaxValue);
    private string? _room;
    private Channel<byte[]>? _out;          // current connection's send queue
    private CancellationTokenSource? _connCts;
    private CloudLinkStatus _status;

    public CloudHostLink(PhoneTransportOptions opt, PeerRouter router, ILogger<CloudHostLink> log)
    {
        _opt = opt;
        _router = router;
        _log = log;
        _room = Normalize(opt.Room);
        _roomSecret = opt.RoomSecret is { Length: > 0 } s ? s : LoadOrCreateSecret();
        _status = new CloudLinkStatus(CloudLinkState.Idle, _room, null, DateTimeOffset.UtcNow);
        // The laptop changes upstream during a game (joins the provider phone's hotspot): retry at once instead of
        // waiting out the backoff.
        System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged += (_, _) =>
        {
            if (_status.State is CloudLinkState.Offline or CloudLinkState.Connecting) _wake.Release();
        };
    }

    public string Kind => "cloud";
    public CloudLinkStatus Status => _status;
    public string? Room => _room;

    /// <summary>Raised on every state change (thread pool). Use it for the lobby's offline warning.</summary>
    public event Action<CloudLinkStatus>? StatusChanged;

    /// <summary>The phone page address for this room (shown on the TV, used by the captive portal).</summary>
    public string PhoneUrl(string? room = null) =>
        _opt.CloudUrl.Replace("wss://", "https://").Replace("ws://", "http://").TrimEnd('/') + "/?room=" + (room ?? _room);

    /// <summary>Hosts <paramref name="room"/> (reconnects if it changed); null stops hosting.</summary>
    public void SetRoom(string? room)
    {
        room = Normalize(room);
        if (room == _room) return;
        _room = room;
        _connCts?.Cancel();
        _wake.Release();
    }

    private static string? Normalize(string? r) => string.IsNullOrWhiteSpace(r) ? null : r.Trim().ToUpperInvariant();

    private void SetStatus(CloudLinkState state, string? error = null)
    {
        if (_status.State == state && _status.Room == _room && _status.Error == error) return;
        _status = new CloudLinkStatus(state, _room, error, DateTimeOffset.UtcNow);
        _log.LogInformation("cloud link: {State} {Error}", state, error);
        try { StatusChanged?.Invoke(_status); } catch (Exception ex) { _log.LogWarning(ex, "StatusChanged handler failed"); }
    }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        var attempt = 0;
        while (!stop.IsCancellationRequested)
        {
            var room = _room;
            if (room is null || !_opt.EnableCloud)
            {
                SetStatus(CloudLinkState.Idle);
                await WaitAsync(Timeout.InfiniteTimeSpan, stop);
                continue;
            }
            SetStatus(CloudLinkState.Connecting);
            var started = DateTime.UtcNow;
            TimeSpan delay;
            try
            {
                await RunOnceAsync(room, stop);
                delay = TimeSpan.FromSeconds(1);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { break; }
            catch (CloudRejectedException ex)
            {
                SetStatus(CloudLinkState.Rejected, ex.Message);
                delay = TimeSpan.FromSeconds(30);
            }
            catch (Exception ex)
            {
                SetStatus(CloudLinkState.Offline, ex is OperationCanceledException ? "connection reset" : ex.Message);
                delay = TimeSpan.Zero;
            }
            if (DateTime.UtcNow - started > TimeSpan.FromSeconds(60)) attempt = 0;
            if (delay == TimeSpan.Zero)
                delay = TimeSpan.FromSeconds(Math.Min(30, Math.Pow(2, attempt++))) * (0.75 + Random.Shared.NextDouble() * 0.5);
            if (_room != room) continue; // room changed: reconnect at once
            await WaitAsync(delay, stop);
        }
        SetStatus(CloudLinkState.Idle);
    }

    private async Task WaitAsync(TimeSpan delay, CancellationToken stop)
    {
        try { await _wake.WaitAsync(delay, stop); } catch (OperationCanceledException) { }
        while (_wake.CurrentCount > 0) _wake.Wait(0); // a burst of address-change events wakes us once
    }

    private async Task RunOnceAsync(string room, CancellationToken stop)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(stop);
        _connCts = cts;
        using var ws = new ClientWebSocket();
        ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(15);
        ws.Options.CollectHttpResponseDetails = true;
        var hostKey = _opt.HostKey ?? Environment.GetEnvironmentVariable("PE_HOST_KEY");
        if (!string.IsNullOrEmpty(hostKey)) ws.Options.SetRequestHeader(HostKeyHeader, hostKey);
        ws.Options.SetRequestHeader(RoomSecretHeader, _roomSecret);
        var baseUrl = _opt.CloudUrl.TrimEnd('/').Replace("https://", "wss://").Replace("http://", "ws://");
        var uri = new Uri(baseUrl + "/api/host?room=" + Uri.EscapeDataString(room));
        using (var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(cts.Token))
        {
            connectTimeout.CancelAfter(TimeSpan.FromSeconds(20));
            try { await ws.ConnectAsync(uri, connectTimeout.Token); }
            catch (WebSocketException) when (ws.HttpStatusCode is HttpStatusCode.Unauthorized)
            { throw new CloudRejectedException("host key rejected (401)"); }
            catch (WebSocketException) when (ws.HttpStatusCode is HttpStatusCode.Conflict)
            { throw new CloudRejectedException("room is hosted by another laptop (409)"); }
            catch (WebSocketException ex) when (ws.HttpStatusCode is not 0)
            { throw new IOException($"Azure answered {(int)ws.HttpStatusCode}", ex); }
        }

        var outQ = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(16384) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });
        _out = outQ;
        var lastRx = DateTime.UtcNow;
        var sendTask = Task.Run(async () =>
        {
            try
            {
                await foreach (var frame in outQ.Reader.ReadAllAsync(cts.Token))
                    await ws.SendAsync(frame, WebSocketMessageType.Text, true, cts.Token);
            }
            finally { cts.Cancel(); }
        }, CancellationToken.None);
        var pingTask = Task.Run(async () =>
        {
            var ping = MessageCodec.Envelope("ping", null, null, default);
            while (!cts.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(20), cts.Token);
                if (DateTime.UtcNow - lastRx > TimeSpan.FromSeconds(65)) { _log.LogInformation("cloud link: no traffic, reconnecting"); cts.Cancel(); break; }
                outQ.Writer.TryWrite(ping);
            }
        }, CancellationToken.None);

        var buffer = new byte[16 * 1024];
        var acc = new ArrayBufferWriter<byte>(16 * 1024);
        try
        {
            while (!cts.IsCancellationRequested)
            {
                var r = await ws.ReceiveAsync(buffer.AsMemory(), cts.Token);
                lastRx = DateTime.UtcNow;
                if (r.MessageType == WebSocketMessageType.Close)
                {
                    var code = (int?)ws.CloseStatus;
                    if (code == 4409) throw new CloudRejectedException("room taken over or hosted elsewhere (4409)");
                    if (code == 4401) throw new CloudRejectedException("host key rejected (4401)");
                    throw new IOException($"Azure closed the host socket ({code} {ws.CloseStatusDescription})");
                }
                if (acc.WrittenCount + r.Count > 1024 * 1024) throw new IOException("message from Azure too big");
                acc.Write(buffer.AsSpan(0, r.Count));
                if (!r.EndOfMessage) continue;
                Dispatch(acc.WrittenSpan);
                acc.ResetWrittenCount();
            }
            throw new OperationCanceledException();
        }
        finally
        {
            _out = null;
            outQ.Writer.TryComplete();
            cts.Cancel();
            _router.UplinkDown(this);
            try { await Task.WhenAll(sendTask, pingTask).WaitAsync(TimeSpan.FromSeconds(3), CancellationToken.None); } catch { }
            if (ws.State == WebSocketState.Open)
                try { await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", new CancellationTokenSource(2000).Token); } catch { }
            _connCts = null;
        }
    }

    private void Dispatch(ReadOnlySpan<byte> frame)
    {
        JsonElement root;
        try
        {
            var reader = new Utf8JsonReader(frame);
            if (!JsonElement.TryParseValue(ref reader, out var el) || el is not { ValueKind: JsonValueKind.Object } e) return;
            root = e;
        }
        catch (JsonException) { return; }
        var t = root.TryGetProperty("t", out var tEl) ? tEl.GetString() : null;
        var peer = root.TryGetProperty("peer", out var pEl) && pEl.ValueKind == JsonValueKind.String ? pEl.GetString() : null;
        switch (t)
        {
            case "ready":
                SetStatus(CloudLinkState.Online);
                break;
            case "pong":
                break;
            case "open" when peer is not null:
                _router.PeerOpened(this, peer,
                    root.TryGetProperty("ip", out var ip) ? ip.GetString() : null,
                    root.TryGetProperty("ua", out var ua) ? ua.GetString() : null);
                break;
            case "close" when peer is not null:
                _router.PeerClosed(this, peer);
                break;
            case "link" when peer is not null:
                _router.Link(this, peer, true);
                break;
            case "unlink" when peer is not null:
                _router.Link(this, peer, false);
                break;
            case "msg" when peer is not null && root.TryGetProperty("m", out var m):
                _router.Message(this, peer, m);
                break;
            case "sig" when peer is not null && root.TryGetProperty("s", out var s):
                _router.Signal(this, peer, s);
                break;
        }
    }

    public bool SendToPeer(string peer, string type, string payloadName, ReadOnlySpan<byte> payloadJson)
    {
        var q = _out;
        if (q is null) return false;
        if (q.Writer.TryWrite(MessageCodec.Envelope(type, peer, payloadName, payloadJson))) return true;
        _log.LogWarning("cloud link: send queue full, reconnecting");
        _connCts?.Cancel(); // relayed phones reconnect; ordering is never silently broken
        return false;
    }

    public void Kick(string peer, string reason)
    {
        var q = _out;
        if (q is null) return;
        q.Writer.TryWrite(JsonSerializer.SerializeToUtf8Bytes(new { t = "kick", peer, reason }, MessageCodec.SerializerOptions));
    }

    private string LoadOrCreateSecret()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PartyElephant");
        var file = Path.Combine(dir, "transport.json");
        try
        {
            if (File.Exists(file) && JsonDocument.Parse(File.ReadAllText(file)).RootElement.TryGetProperty("roomSecret", out var s)
                && s.GetString() is { Length: >= 16 } existing)
                return existing;
            Directory.CreateDirectory(dir);
            var secret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)).Replace('+', '-').Replace('/', '_');
            File.WriteAllText(file, JsonSerializer.Serialize(new { roomSecret = secret }));
            return secret;
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "could not persist the room secret; using a temporary one");
            return Convert.ToBase64String(RandomNumberGenerator.GetBytes(24));
        }
    }
}

public sealed class CloudRejectedException(string message) : Exception(message);
