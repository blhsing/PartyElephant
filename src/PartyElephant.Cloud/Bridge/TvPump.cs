using System.Net.WebSockets;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using PartyElephant.Online.Bridge;

namespace PartyElephant.Cloud.Bridge;

/// <summary>
/// Feeds the intranet TV relay on aiservices (Online/Bridge/TvRelay.cs) over the bridge link. While the link is up it keeps the
/// control socket (<see cref="BridgeProtocol.TvControl"/>) open; for every language the relay asks for, it subscribes ONCE to the
/// game's own TV socket (<c>/online/ws?role=tv&amp;lang=..&amp;relay=1</c>, no sign-in) and streams every message to the agent
/// (<see cref="BridgeProtocol.TvFeed"/>). Languages no longer asked for are closed. Failures retry with a growing pause.
/// </summary>
public sealed class TvPump(IntranetBridge bridge, IntranetBridgeOptions options, IServer server, IConfiguration config) : BackgroundService
{
    private readonly Dictionary<string, (CancellationTokenSource Stop, Task Run)> _pumps = new(StringComparer.Ordinal);
    private int _sources;
    /// <summary>Subscriptions to the game's TV socket open now (tests: one per language, however many TVs watch).</summary>
    public int Sources => Volatile.Read(ref _sources);

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        var backoff = TimeSpan.FromSeconds(1);
        while (!stop.IsCancellationRequested)
        {
            if (!bridge.LinkUp)
            {
                StopAll();
                try { await Task.Delay(500, stop); } catch (OperationCanceledException) { break; }
                continue;
            }
            try
            {
                using var control = await bridge.ConnectWebSocketAsync(BridgeProtocol.TvControl, stop);
                backoff = TimeSpan.FromSeconds(1);
                var buffer = new byte[16 * 1024];
                while (control.State == WebSocketState.Open && !stop.IsCancellationRequested)
                {
                    var r = await control.ReceiveAsync(buffer, stop);
                    if (r.MessageType == WebSocketMessageType.Close || !r.EndOfMessage) break;
                    Reconcile(ParseLangs(buffer.AsSpan(0, r.Count)), stop);
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                bridge.Log.Write($"TV pump: control socket failed: {ex.Message}");
            }
            StopAll();
            // the link itself gone: the top of the loop waits for it; otherwise (the agent refusing) a growing pause
            if (!bridge.LinkUp) continue;
            try { await Task.Delay(backoff, stop); } catch (OperationCanceledException) { break; }
            backoff = TimeSpan.FromSeconds(Math.Min(10, backoff.TotalSeconds * 2));
        }
        StopAll();
    }

    internal static List<string> ParseLangs(ReadOnlySpan<byte> json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json.ToArray());
            if (!doc.RootElement.TryGetProperty("langs", out var langs) || langs.ValueKind != JsonValueKind.Array) return [];
            return langs.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String)
                .Select(e => BridgeProtocol.NormalizeLang(e.GetString())).Distinct().Take(6).ToList();
        }
        catch (JsonException) { return []; }
    }

    private void Reconcile(List<string> wanted, CancellationToken stop)
    {
        lock (_pumps)
        {
            foreach (var lang in _pumps.Keys.Where(l => !wanted.Contains(l)).ToList())
            {
                _pumps[lang].Stop.Cancel();
                _pumps.Remove(lang);
            }
            foreach (var lang in wanted.Where(l => !_pumps.ContainsKey(l)))
            {
                var cts = CancellationTokenSource.CreateLinkedTokenSource(stop);
                _pumps[lang] = (cts, Task.Run(() => PumpAsync(lang, cts.Token)));
            }
        }
    }

    private void StopAll()
    {
        lock (_pumps)
        {
            foreach (var (_, p) in _pumps) p.Stop.Cancel();
            _pumps.Clear();
        }
    }

    /// <summary>The game's TV socket: Bridge:TvSourceUrl, else this app's own loopback address and path base.</summary>
    private Uri SourceUri(string lang)
    {
        var baseUrl = options.TvSourceUrl;
        if (string.IsNullOrEmpty(baseUrl))
        {
            var address = server.Features.Get<IServerAddressesFeature>()?.Addresses.FirstOrDefault(a => a.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("no http address to reach the game's TV socket (set Bridge:TvSourceUrl)");
            var u = new Uri(address.Replace("://+", "://127.0.0.1").Replace("://*", "://127.0.0.1").Replace("://0.0.0.0", "://127.0.0.1").Replace("://[::]", "://127.0.0.1"));
            var pathBase = config["PE_PATH_BASE"] ?? config["Cloud:PathBase"] ?? "/PartyElephant";
            baseUrl = $"ws://{(u.Host == "localhost" ? "127.0.0.1" : u.Host)}:{u.Port}{pathBase.TrimEnd('/')}/online/ws";
        }
        var sep = baseUrl.Contains('?') ? '&' : '?';
        return new Uri($"{baseUrl}{sep}role=tv&relay=1{(lang.Length > 0 ? "&lang=" + Uri.EscapeDataString(lang) : "")}");
    }

    private async Task PumpAsync(string lang, CancellationToken stop)
    {
        var backoff = TimeSpan.FromSeconds(1);
        while (!stop.IsCancellationRequested)
        {
            ClientWebSocket? source = null, sink = null;
            var counted = false;
            try
            {
                sink = await bridge.ConnectWebSocketAsync(BridgeProtocol.TvFeed + "?lang=" + Uri.EscapeDataString(lang), stop);
                source = new ClientWebSocket();
                source.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
                using (var t = CancellationTokenSource.CreateLinkedTokenSource(stop))
                {
                    t.CancelAfter(TimeSpan.FromSeconds(15));
                    await source.ConnectAsync(SourceUri(lang), t.Token);
                }
                Interlocked.Increment(ref _sources);
                counted = true;
                bridge.Log.Write($"TV pump '{lang}': streaming the game's TV feed to aiservices");
                backoff = TimeSpan.FromSeconds(1);
                using var both = CancellationTokenSource.CreateLinkedTokenSource(stop);
                var down = CopyAsync(source, sink, both.Token);
                var sinkWatch = WatchAsync(sink, both.Token);   // the agent closing its end (or the link dying) ends the pump too
                await Task.WhenAny(down, sinkWatch);
                both.Cancel();
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            catch (Exception ex) { bridge.Log.Write($"TV pump '{lang}': {ex.GetType().Name}: {ex.Message}"); }
            finally
            {
                if (counted) Interlocked.Decrement(ref _sources);
                await CloseQuietlyAsync(source);
                await CloseQuietlyAsync(sink);
            }
            if (stop.IsCancellationRequested) break;
            try { await Task.Delay(backoff, stop); } catch (OperationCanceledException) { break; }
            backoff = TimeSpan.FromSeconds(Math.Min(10, backoff.TotalSeconds * 2));
        }
    }

    private static async Task CopyAsync(WebSocket from, WebSocket to, CancellationToken ct)
    {
        var buffer = new byte[64 * 1024];
        try
        {
            while (from.State == WebSocketState.Open && to.State == WebSocketState.Open)
            {
                var r = await from.ReceiveAsync(buffer, ct);
                if (r.MessageType == WebSocketMessageType.Close) return;
                await to.SendAsync(buffer.AsMemory(0, r.Count), r.MessageType, r.EndOfMessage, ct);
            }
        }
        catch (Exception) { }
    }

    private static async Task WatchAsync(WebSocket ws, CancellationToken ct)
    {
        var buffer = new byte[1024];
        try
        {
            while (ws.State == WebSocketState.Open)
                if ((await ws.ReceiveAsync(buffer, ct)).MessageType == WebSocketMessageType.Close) return;
        }
        catch (Exception) { }
    }

    private static async Task CloseQuietlyAsync(ClientWebSocket? ws)
    {
        if (ws is null) return;
        try
        {
            if (ws.State == WebSocketState.Open)
            {
                using var t = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", t.Token);
            }
        }
        catch (Exception) { }
        ws.Abort();
        ws.Dispose();
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        StopAll();
        await base.StopAsync(cancellationToken);
    }
}
