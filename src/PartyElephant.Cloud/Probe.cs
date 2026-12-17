using System.Net.WebSockets;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using PartyElephant.Cloud.Tunnel;

namespace PartyElephant.Cloud;

/// <summary>
/// The network probe (docs/AZURE_NETWORK_MEASUREMENTS.md, work item 0 of docs/AZURE_GAME_SERVER_PLAN.md): a page at
/// <c>/_probe/</c> that pings this app for 30 s over a WebSocket (<c>/_probe/ws</c>, echo) or, when the upgrade fails, over
/// plain HTTP (<c>/_probe/http</c>, echo), and posts its anonymous results to <c>/_probe/report</c>; the last 200 are at
/// <c>/_probe/reports</c>. Cheap by design: tiny echoes, a cap on open probe sockets and their lifetime, a cap on report
/// size and rate, and nothing runs unless someone has the page open. Separate from the rooms' relay.
/// </summary>
public static class Probe
{
    private const int MaxSockets = 30;               // open probe WebSockets at once
    private const int MaxMessageBytes = 512;
    private const int MaxReportBytes = 8 * 1024;
    private const int KeepReports = 200;
    private const int ReportsPerMinute = 60;
    private static readonly TimeSpan SocketLifetime = TimeSpan.FromSeconds(90);

    private static int _sockets;
    private static readonly object Gate = new();
    private static readonly LinkedList<JsonObject> Reports = new();
    private static readonly Queue<DateTime> RecentReports = new();
    private static string? _page;

    public static void MapProbe(this WebApplication app)
    {
        // routing matches "/_probe" and "/_probe/" alike; the page's relative URLs need the slash
        app.MapGet("/_probe", (HttpContext ctx) =>
        {
            if (ctx.Request.Path.Value?.EndsWith('/') != true) return Results.Redirect(ctx.Request.PathBase + "/_probe/");
            ctx.Response.Headers.CacheControl = "no-cache";
            return Results.Content(Page(), "text/html; charset=utf-8");
        });
        app.Map("/_probe/ws", EchoSocketAsync);
        app.MapMethods("/_probe/http", ["GET", "POST"], HttpEchoAsync);
        app.MapPost("/_probe/report", (Delegate)ReportAsync);
        app.MapGet("/_probe/reports", (HttpContext ctx) =>
        {
            ctx.Response.Headers.CacheControl = "no-store";
            JsonArray list;
            lock (Gate) list = new JsonArray(Reports.Select(r => (JsonNode)r.DeepClone()).ToArray());
            return Results.Json(new { count = list.Count, reports = list });
        });
    }

    private static string Page()
    {
        if (_page is not null) return _page;
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("PartyElephant.Cloud.probe.html")
                      ?? throw new InvalidOperationException("probe.html is not embedded");
        using var r = new StreamReader(s);
        return _page = r.ReadToEnd();
    }

    /// <summary>Echoes every text message back at once, untouched (the page puts its own sequence number and clock in it).
    /// One socket lives at most 90 s.</summary>
    private static async Task EchoSocketAsync(HttpContext ctx)
    {
        if (!ctx.WebSockets.IsWebSocketRequest) { ctx.Response.StatusCode = 400; return; }
        if (Interlocked.Increment(ref _sockets) > MaxSockets)
        {
            Interlocked.Decrement(ref _sockets);
            ctx.Response.StatusCode = 503;
            return;
        }
        try
        {
            using var ws = await ctx.WebSockets.AcceptWebSocketAsync(new WebSocketAcceptContext { KeepAliveInterval = TimeSpan.FromSeconds(20) });
            using var life = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted);
            life.CancelAfter(SocketLifetime);
            var buffer = new byte[MaxMessageBytes];
            try
            {
                while (true)
                {
                    var r = await ws.ReceiveAsync(buffer, life.Token);
                    if (r.MessageType == WebSocketMessageType.Close)
                    {
                        await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None);
                        return;
                    }
                    if (!r.EndOfMessage) { await ws.CloseOutputAsync(WebSocketCloseStatus.MessageTooBig, "tooBig", CancellationToken.None); return; }
                    await ws.SendAsync(buffer.AsMemory(0, r.Count), r.MessageType, true, life.Token);
                }
            }
            catch (OperationCanceledException) when (!ctx.RequestAborted.IsCancellationRequested)
            {
                try { await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "time", CancellationToken.None); } catch (Exception) { }
            }
            catch (Exception) { ws.Abort(); }
        }
        finally { Interlocked.Decrement(ref _sockets); }
    }

    /// <summary>Echoes the request body (POST) or the <c>q</c> query value (GET), at most 512 bytes, never cached.</summary>
    private static async Task HttpEchoAsync(HttpContext ctx)
    {
        ctx.Response.Headers.CacheControl = "no-store";
        string body;
        if (HttpMethods.IsPost(ctx.Request.Method))
        {
            var buffer = new byte[MaxMessageBytes];
            var n = 0;
            while (n < buffer.Length)
            {
                var read = await ctx.Request.Body.ReadAsync(buffer.AsMemory(n), ctx.RequestAborted);
                if (read == 0) break;
                n += read;
            }
            body = System.Text.Encoding.UTF8.GetString(buffer, 0, n);
        }
        else body = ctx.Request.Query["q"].ToString();
        if (body.Length > MaxMessageBytes) body = body[..MaxMessageBytes];
        ctx.Response.ContentType = "text/plain; charset=utf-8";
        await ctx.Response.WriteAsync(body);
    }

    /// <summary>Keeps an anonymous report: the page's numbers and network choice, plus what this end saw (user agent, the
    /// client address masked to its network, proxy headers, the HTTP version, and how frozen this instance was lately).</summary>
    private static async Task<IResult> ReportAsync(HttpContext ctx)
    {
        if (ctx.Request.ContentLength is > MaxReportBytes) return Results.StatusCode(413);
        lock (Gate)
        {
            var now = DateTime.UtcNow;
            while (RecentReports.Count > 0 && now - RecentReports.Peek() > TimeSpan.FromMinutes(1)) RecentReports.Dequeue();
            if (RecentReports.Count >= ReportsPerMinute) return Results.StatusCode(429);
            RecentReports.Enqueue(now);
        }
        var buffer = new byte[MaxReportBytes + 1];
        var n = 0;
        while (n < buffer.Length)
        {
            var read = await ctx.Request.Body.ReadAsync(buffer.AsMemory(n), ctx.RequestAborted);
            if (read == 0) break;
            n += read;
        }
        if (n > MaxReportBytes) return Results.StatusCode(413);
        JsonObject? posted;
        try { posted = JsonNode.Parse(buffer.AsSpan(0, n)) as JsonObject; }
        catch (JsonException) { return Results.BadRequest(new { error = "json" }); }
        if (posted is null) return Results.BadRequest(new { error = "json" });
        // keep only the page's own fields (no free text beyond the user agent)
        var report = new JsonObject
        {
            ["at"] = DateTime.UtcNow.ToString("O"),
            ["network"] = Clip(posted["network"]?.ToString(), 20),
            ["ua"] = Clip(ctx.Request.Headers.UserAgent.ToString(), 300),
            ["results"] = posted["results"]?.DeepClone(),
            ["server"] = new JsonObject
            {
                ["clientNet"] = MaskAddress(TunnelFront.ClientAddress(ctx)),
                ["via"] = Clip(ctx.Request.Headers.Via.ToString(), 200),
                ["xffHops"] = ctx.Request.Headers["X-Forwarded-For"].ToString().Split(',', StringSplitOptions.RemoveEmptyEntries).Length,
                ["protocol"] = ctx.Request.Protocol,
                ["hostLag"] = JsonSerializer.SerializeToNode(HostLagMonitor.Instance.Snapshot()),
            },
        };
        lock (Gate)
        {
            Reports.AddLast(report);
            while (Reports.Count > KeepReports) Reports.RemoveFirst();
        }
        return Results.Json(new { ok = true });
    }

    private static string? Clip(string? s, int max) => s is null ? null : s.Length > max ? s[..max] : s;

    /// <summary>"203.0.113.x" / "2001:db8:1:2::x": enough to tell the company's egress from a home or mobile network, not a person.</summary>
    internal static string MaskAddress(string address)
    {
        if (!System.Net.IPAddress.TryParse(address, out var ip)) return "?";
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        var b = ip.GetAddressBytes();
        if (b.Length == 4) return $"{b[0]}.{b[1]}.{b[2]}.x";
        return $"{b[0] << 8 | b[1]:x}:{b[2] << 8 | b[3]:x}:{b[4] << 8 | b[5]:x}:{b[6] << 8 | b[7]:x}::x";
    }
}
